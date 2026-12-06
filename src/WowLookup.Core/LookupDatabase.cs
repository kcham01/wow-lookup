using Microsoft.Data.Sqlite;
using WowLookup.Core.Pages;
using WowLookup.Core.Search;

namespace WowLookup.Core;

/// <summary>
/// The app's own local database. Everything is stored in one SQLite file on the PC, so lookups need no internet.
/// Each call opens its own connection, so searches can run on a background thread while the window stays responsive.
/// </summary>
public sealed class LookupDatabase
{
    private const int SchemaVersion = 4;

    private readonly string _connectionString;

    public LookupDatabase(string connectionString)
    {
        _connectionString = connectionString;
    }

    /// <summary>Open (or create) the database file at the given path.</summary>
    public static LookupDatabase OpenFile(string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadWriteCreate,
        };
        var db = new LookupDatabase(builder.ToString());
        db.EnsureSchema();
        return db;
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    /// <summary>Create the tables if they are missing. Safe to call every time the app starts.</summary>
    public void EnsureSchema()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"""
            PRAGMA journal_mode = WAL;

            CREATE TABLE IF NOT EXISTS meta (
                key   TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS entity (
                kind        INTEGER NOT NULL,
                id          INTEGER NOT NULL,
                name        TEXT    NOT NULL,
                subtitle    TEXT,
                search_name TEXT    NOT NULL,
                PRIMARY KEY (kind, id)
            );

            CREATE INDEX IF NOT EXISTS entity_search_name ON entity (search_name);

            CREATE TABLE IF NOT EXISTS page (
                kind INTEGER NOT NULL,
                id   INTEGER NOT NULL,
                json TEXT    NOT NULL,
                PRIMARY KEY (kind, id)
            );

            CREATE VIRTUAL TABLE IF NOT EXISTS entity_fts USING fts5 (
                search_name,
                content = 'entity',
                content_rowid = 'rowid',
                tokenize = 'trigram'
            );

            -- The search index is rebuilt after each bulk write instead of row by row, which keeps a full
            -- import of tens of thousands of entries fast. Older databases had per-row triggers: remove them.
            DROP TRIGGER IF EXISTS entity_ai;
            DROP TRIGGER IF EXISTS entity_ad;
            DROP TRIGGER IF EXISTS entity_au;

            INSERT INTO meta (key, value) VALUES ('schema_version', '{SchemaVersion}')
                ON CONFLICT (key) DO UPDATE SET value = excluded.value;
            """;
        command.ExecuteNonQuery();

        // Version 4 adds each entry's picture and quality. Older files get the columns; the next import fills them.
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var info = connection.CreateCommand())
        {
            info.CommandText = "PRAGMA table_info(entity);";
            using var reader = info.ExecuteReader();
            while (reader.Read()) columns.Add(reader.GetString(1));
        }
        foreach (var (column, type) in new[] { ("icon", "TEXT"), ("tone", "INTEGER NOT NULL DEFAULT 0") })
        {
            if (columns.Contains(column)) continue;
            using var add = connection.CreateCommand();
            add.CommandText = $"ALTER TABLE entity ADD COLUMN {column} {type};";
            add.ExecuteNonQuery();
        }
    }

    /// <summary>Add new entries or update existing ones (matched by kind and id), all in one transaction.</summary>
    public int UpsertEntities(IEnumerable<EntityRecord> records) => Write(records, replaceAll: false);

    /// <summary>
    /// Replace everything with a fresh set of entries in one transaction. If anything fails,
    /// the old data stays exactly as it was.
    /// </summary>
    public int ReplaceAllEntities(IEnumerable<EntityRecord> records, IEnumerable<EntityPage>? pages = null) =>
        Write(records, replaceAll: true, pages);

    private int Write(IEnumerable<EntityRecord> records, bool replaceAll, IEnumerable<EntityPage>? pages = null)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        if (replaceAll)
        {
            using var clear = connection.CreateCommand();
            clear.Transaction = transaction;
            clear.CommandText = "DELETE FROM entity; DELETE FROM page;";
            clear.ExecuteNonQuery();
        }

        if (pages is not null)
        {
            using var pageCommand = connection.CreateCommand();
            pageCommand.Transaction = transaction;
            pageCommand.CommandText = """
                INSERT INTO page (kind, id, json) VALUES ($kind, $id, $json)
                ON CONFLICT (kind, id) DO UPDATE SET json = excluded.json;
                """;
            var pageKind = pageCommand.Parameters.Add("$kind", SqliteType.Integer);
            var pageId = pageCommand.Parameters.Add("$id", SqliteType.Integer);
            var json = pageCommand.Parameters.Add("$json", SqliteType.Text);
            pageCommand.Prepare();
            foreach (var page in pages)
            {
                pageKind.Value = (int)page.Kind;
                pageId.Value = page.Id;
                json.Value = page.ToJson();
                pageCommand.ExecuteNonQuery();
            }
        }

        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO entity (kind, id, name, subtitle, search_name, icon, tone)
            VALUES ($kind, $id, $name, $subtitle, $search, $icon, $tone)
            ON CONFLICT (kind, id) DO UPDATE SET
                name = excluded.name,
                subtitle = excluded.subtitle,
                search_name = excluded.search_name,
                icon = excluded.icon,
                tone = excluded.tone;
            """;
        var kind = command.Parameters.Add("$kind", SqliteType.Integer);
        var id = command.Parameters.Add("$id", SqliteType.Integer);
        var name = command.Parameters.Add("$name", SqliteType.Text);
        var subtitle = command.Parameters.Add("$subtitle", SqliteType.Text);
        var search = command.Parameters.Add("$search", SqliteType.Text);
        var icon = command.Parameters.Add("$icon", SqliteType.Text);
        var tone = command.Parameters.Add("$tone", SqliteType.Integer);
        command.Prepare();

        var count = 0;
        foreach (var record in records)
        {
            if (string.IsNullOrWhiteSpace(record.Name)) continue;
            kind.Value = (int)record.Kind;
            id.Value = record.Id;
            name.Value = record.Name;
            subtitle.Value = (object?)record.Subtitle ?? DBNull.Value;
            search.Value = SearchRanker.Normalize(record.Name);
            icon.Value = (object?)record.Icon ?? DBNull.Value;
            tone.Value = record.Tone;
            command.ExecuteNonQuery();
            count++;
        }

        // Rebuild the search index from the table in one pass.
        using var rebuild = connection.CreateCommand();
        rebuild.Transaction = transaction;
        rebuild.CommandText = "INSERT INTO entity_fts (entity_fts) VALUES ('rebuild');";
        rebuild.ExecuteNonQuery();

        transaction.Commit();
        return count;
    }

    /// <summary>The page for one entry, or null if there isn't one.</summary>
    public EntityPage? GetPage(EntityKind kind, int id)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT json FROM page WHERE kind = $kind AND id = $id;";
        command.Parameters.AddWithValue("$kind", (int)kind);
        command.Parameters.AddWithValue("$id", id);
        return command.ExecuteScalar() is string json ? EntityPage.FromJson(json) : null;
    }

    /// <summary>Every entry of one kind, sorted by name: used to list all zones, all dungeons and so on.</summary>
    public IReadOnlyList<EntityRecord> ListByKind(EntityKind kind)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, name, subtitle, icon, tone FROM entity WHERE kind = $kind ORDER BY search_name;";
        command.Parameters.AddWithValue("$kind", (int)kind);
        var list = new List<EntityRecord>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
            list.Add(new EntityRecord(kind, reader.GetInt32(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2))
            {
                Icon = reader.IsDBNull(3) ? null : reader.GetString(3),
                Tone = reader.IsDBNull(4) ? 0 : reader.GetInt32(4),
            });
        return list;
    }

    /// <summary>How many entries of each kind are stored.</summary>
    public IReadOnlyDictionary<EntityKind, long> CountByKind()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT kind, COUNT(*) FROM entity GROUP BY kind;";
        var result = new Dictionary<EntityKind, long>();
        using var reader = command.ExecuteReader();
        while (reader.Read()) result[(EntityKind)reader.GetInt32(0)] = reader.GetInt64(1);
        return result;
    }

    public long CountEntities() => CountByKind().Values.Sum();

    public string? GetMeta(string key)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT value FROM meta WHERE key = $key;";
        command.Parameters.AddWithValue("$key", key);
        return command.ExecuteScalar() as string;
    }

    public void SetMeta(string key, string value)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO meta (key, value) VALUES ($key, $value) ON CONFLICT (key) DO UPDATE SET value = excluded.value;";
        command.Parameters.AddWithValue("$key", key);
        command.Parameters.AddWithValue("$value", value);
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// Search every kind of entry at once. Exact names come first, then names starting with the query,
    /// then words starting with it, then names containing it anywhere, then close typos.
    /// </summary>
    public IReadOnlyList<SearchResult> Search(string query, int limit = 60, CancellationToken cancellationToken = default)
    {
        var q = SearchRanker.Normalize(query);
        if (q.Length == 0 || limit <= 0) return Array.Empty<SearchResult>();

        var candidates = new Dictionary<(EntityKind, int), (string Name, string? Subtitle, string? Icon, int Tone)>();
        using var connection = Open();

        // 1. Names that start with the query. Works for one- and two-letter queries too.
        AddCandidates(connection, candidates,
            "SELECT kind, id, name, subtitle, icon, tone FROM entity WHERE search_name >= $lo AND search_name < $hi ORDER BY length(search_name) LIMIT 400;",
            ("$lo", q), ("$hi", q + '￿'));
        cancellationToken.ThrowIfCancellationRequested();

        if (q.Length >= 3)
        {
            // 2. Names containing the query anywhere (trigram index).
            AddCandidates(connection, candidates,
                "SELECT e.kind, e.id, e.name, e.subtitle, e.icon, e.tone FROM entity_fts f JOIN entity e ON e.rowid = f.rowid WHERE entity_fts MATCH $match ORDER BY bm25(entity_fts) LIMIT 600;",
                ("$match", Phrase(q)));
            cancellationToken.ThrowIfCancellationRequested();

            // 3. Several words typed in any order: every word of 3+ letters must appear.
            var words = SearchRanker.Words(q).Where(w => w.Length >= 3).ToArray();
            if (words.Length > 1)
            {
                AddCandidates(connection, candidates,
                    "SELECT e.kind, e.id, e.name, e.subtitle, e.icon, e.tone FROM entity_fts f JOIN entity e ON e.rowid = f.rowid WHERE entity_fts MATCH $match ORDER BY bm25(entity_fts) LIMIT 600;",
                    ("$match", string.Join(" AND ", words.Select(Phrase))));
                cancellationToken.ThrowIfCancellationRequested();
            }
        }

        var ranked = Rank(q, candidates);

        // 4. Not enough good matches: look for typos using names that share pieces of the query.
        if (ranked.Count < limit && q.Length >= 4)
        {
            var trigrams = SearchRanker.Trigrams(q);
            if (trigrams.Count > 0)
            {
                AddCandidates(connection, candidates,
                    "SELECT e.kind, e.id, e.name, e.subtitle, e.icon, e.tone FROM entity_fts f JOIN entity e ON e.rowid = f.rowid WHERE entity_fts MATCH $match ORDER BY bm25(entity_fts) LIMIT 800;",
                    ("$match", string.Join(" OR ", trigrams.Select(Phrase))));
                cancellationToken.ThrowIfCancellationRequested();
                ranked = Rank(q, candidates);
            }
        }

        return ranked.Take(limit).ToList();
    }

    private static List<SearchResult> Rank(string q, Dictionary<(EntityKind, int), (string Name, string? Subtitle, string? Icon, int Tone)> candidates)
    {
        var results = new List<SearchResult>(candidates.Count);
        foreach (var ((kind, id), (name, subtitle, icon, tone)) in candidates)
        {
            var rating = SearchRanker.Rate(q, name);
            if (rating is null) continue;
            results.Add(new SearchResult(kind, id, name, subtitle, rating.Value.Match, rating.Value.Score) { Icon = icon, Tone = tone });
        }

        results.Sort((a, b) =>
        {
            var byScore = b.Score.CompareTo(a.Score);
            if (byScore != 0) return byScore;
            var byKind = a.Kind.SortOrder().CompareTo(b.Kind.SortOrder());
            if (byKind != 0) return byKind;
            var byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            return byName != 0 ? byName : a.Id.CompareTo(b.Id);
        });
        return results;
    }

    private static void AddCandidates(
        SqliteConnection connection,
        Dictionary<(EntityKind, int), (string Name, string? Subtitle, string? Icon, int Tone)> candidates,
        string sql,
        params (string Name, string Value)[] parameters)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var key = ((EntityKind)reader.GetInt32(0), reader.GetInt32(1));
            if (candidates.ContainsKey(key)) continue;
            candidates[key] = (reader.GetString(2), reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.FieldCount > 4 && !reader.IsDBNull(4) ? reader.GetString(4) : null,
                reader.FieldCount > 5 && !reader.IsDBNull(5) ? reader.GetInt32(5) : 0);
        }
    }

    /// <summary>Quote text as an FTS5 phrase so punctuation in names can't break the query.</summary>
    private static string Phrase(string text) => "\"" + text.Replace("\"", "\"\"") + "\"";
}
