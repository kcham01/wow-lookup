using System.Globalization;
using System.Text;
using WowLookup.Core.Lua;

namespace WowLookup.Core.ForeverDb;

/// <summary>What an import produced.</summary>
public sealed record ImportResult(
    ForeverDbInfo Info,
    IReadOnlyList<EntityRecord> Records,
    IReadOnlyList<string> Warnings)
{
    public int Count(EntityKind kind) => Records.Count(r => r.Kind == kind);
}

/// <summary>
/// Turns ForeverDB's data files into searchable entries with a short line of context each.
/// Where several files know the same thing, the more trustworthy one wins:
/// WoW Forever's own data first, then QuestieDB's Forever data, then Classic data.
/// </summary>
public static class ForeverDbImporter
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static ImportResult Import(string folder, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        var info = ForeverDbFolder.ReadInfo(folder);
        var warnings = new List<string>();
        var data = new Dictionary<string, object>(StringComparer.Ordinal);

        // Only plain data files are read. Order doesn't matter; each file sets its own names.
        string[] files =
        {
            "Atlas", "Dungeons", "Loot", "Items", "SearchNames", "NPCs", "Rares", "Recipes", "Spells",
            "QuestForever", "QuestQuestie", "QuestClassic", "Quests",
        };

        foreach (var file in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = Path.Combine(folder, "Data", file + ".lua");
            if (!File.Exists(path))
            {
                warnings.Add($"{file}.lua is missing, so what it holds is left out.");
                continue;
            }

            progress?.Report($"Reading {file}.lua");
            try
            {
                foreach (var (name, value) in LuaDataReader.ReadFile(path)) data[name] = value;
            }
            catch (FormatException ex)
            {
                warnings.Add($"{file}.lua couldn't be read: {ex.Message}");
            }
        }

        progress?.Report("Building the search index");
        var context = new Context(data);
        var records = new List<EntityRecord>();
        records.AddRange(BuildZones(context));
        records.AddRange(BuildInstances(context));
        records.AddRange(BuildItems(context));
        records.AddRange(BuildNpcs(context));
        records.AddRange(BuildObjects(context));
        records.AddRange(BuildQuests(context));
        records.AddRange(BuildSpells(context));

        return new ImportResult(info, records, warnings);
    }

    // ---------------------------------------------------------------- zones and instances

    private static IEnumerable<EntityRecord> BuildZones(Context c)
    {
        var zones = c.Table("atlasData")?.Table("zones");
        if (zones is null) yield break;

        foreach (var entry in zones.List().OfType<LuaTable>())
        {
            var id = entry.Long(1L);
            var name = entry.String(2L);
            if (id is null || string.IsNullOrWhiteSpace(name)) continue;

            var parts = new List<string> { "Zone" };
            var lo = entry.Long(5L) ?? 0;
            var hi = entry.Long(6L) ?? 0;
            if (lo > 0 && hi > 0) parts.Add(lo == hi ? $"level {lo}" : $"levels {lo}-{hi}");
            var side = SideName(entry.String(7L));
            if (side is not null) parts.Add(side);

            yield return new EntityRecord(EntityKind.Zone, (int)id.Value, name.Trim(), string.Join(" · ", parts));
        }
    }

    private static IEnumerable<EntityRecord> BuildInstances(Context c)
    {
        var dungeons = c.Table("dungeons");
        if (dungeons is null) yield break;

        foreach (var (id, value) in dungeons.IntegerEntries())
        {
            if (value is not LuaTable d) continue;
            var name = d.String("n");
            if (string.IsNullOrWhiteSpace(name)) continue;

            var kind = d.String("kind") == "raid" ? "Raid" : "Dungeon";
            var parts = new List<string>();
            var size = d.Long("size");
            parts.Add(size is > 5 ? $"{kind} · {size} players" : kind);

            // lv = "min:max:..." levels.
            var lv = (d.String("lv") ?? string.Empty).Split(':');
            if (lv.Length >= 2 && int.TryParse(lv[0], out var lo) && int.TryParse(lv[1], out var hi) && lo > 0 && hi > 0)
                parts.Add(lo == hi ? $"level {lo}" : $"levels {lo}-{hi}");

            var zone = d.String("zone");
            if (!string.IsNullOrWhiteSpace(zone)) parts.Add(zone.Trim());

            yield return new EntityRecord(EntityKind.Instance, (int)id, name.Trim(), string.Join(" · ", parts));
        }
    }

    // ---------------------------------------------------------------- items

    private static IEnumerable<EntityRecord> BuildItems(Context c)
    {
        // Name sources, most trusted first.
        var names = new Dictionary<int, string>();
        AddNames(names, c.Table("qfItems"));                       // the Forever client
        AddNames(names, c.Table("dgItems"), split: true);          // the Forever client, "name|quality"
        AddNames(names, c.Table("searchItemNames"));
        AddNames(names, c.Table("names"));                         // recipe products and reagents
        AddNames(names, c.Table("soldNames"));                     // vendor goods

        var facts = c.Table("items");
        var professions = c.Table("professions")?.List().Select(o => o as string ?? string.Empty).ToArray() ?? Array.Empty<string>();

        foreach (var (id, name) in names)
        {
            if (Junk.IsJunk(name)) continue;
            var subtitle = ItemSubtitle(facts?.String((long)id), professions);
            yield return new EntityRecord(EntityKind.Item, id, name, subtitle);
        }
    }

    /// <summary>
    /// One line on where an item comes from, from ForeverDB's item facts, e.g.
    /// "Drops from Defias Thug and 205 more" or "Sold by Barkeep Morag (Orgrimmar) and 53 more".
    /// </summary>
    internal static string? ItemSubtitle(string? facts, IReadOnlyList<string> professions)
    {
        if (string.IsNullOrWhiteSpace(facts)) return null;

        string? dropWithRate = null, dropWithoutRate = null, vendor = null, quest = null, made = null;
        var isNew = false;

        foreach (var fact in facts.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            var code = fact[0];
            var f = fact[1..].Split('~');
            switch (code)
            {
                case 'n' when fact.Length == 1:
                    isNew = true;
                    break;

                // d<source>~<chance x10>~<classic>~<sources>~<chance x100>
                case 'd' when f.Length >= 5:
                {
                    var source = f[0];
                    var sources = ParseInt(f[3]);
                    var chance = ParseInt(f[4]) / 100.0;
                    var classic = f[2] == "1";
                    // The chance belongs to the named source, so it goes right after its name.
                    var text = new StringBuilder("Drops from ").Append(source);
                    if (chance > 0)
                    {
                        text.Append(" (").Append(FormatPercent(chance));
                        if (classic) text.Append(", Classic rate");
                        text.Append(')');
                    }
                    if (sources > 1) text.Append(" and ").Append((sources - 1).ToString("N0", Inv)).Append(" more");
                    if (chance > 0) dropWithRate = text.ToString();
                    else dropWithoutRate = text.ToString();
                    break;
                }

                // v<vendors>~<first vendor>~<zone>~<seen in Forever>
                case 'v' when f.Length >= 3:
                {
                    var count = ParseInt(f[0]);
                    var text = new StringBuilder("Sold by ").Append(f[1]);
                    if (!string.IsNullOrWhiteSpace(f[2])) text.Append(" (").Append(f[2]).Append(')');
                    if (count > 1) text.Append(" and ").Append((count - 1).ToString("N0", Inv)).Append(" more");
                    vendor = text.ToString();
                    break;
                }

                // q<quest>~<classic>
                // A quest whose name isn't known yet shows as "Quest 92109": not worth showing.
                case 'q' when f.Length >= 1 && f[0].Length > 0 && !PlaceholderQuest(f[0]):
                    quest = "From the quest " + f[0];
                    break;

                // m<profession>~<number>: the profession is a 0-based position in ns.professions
                // (m10 is First Aid, which in Forever also makes healing potions).
                case 'm' when f.Length >= 1 && f[0].Length > 0:
                {
                    var index = ParseInt(f[0]);
                    var profession = index >= 0 && index < professions.Count ? professions[index] : null;
                    // The second number's meaning isn't documented clearly enough to show, so only the profession is used.
                    if (!string.IsNullOrEmpty(profession)) made = $"Made with {profession}";
                    break;
                }
            }
        }

        var parts = new List<string>();
        if (isNew) parts.Add("New in Forever");
        var main = dropWithRate ?? vendor ?? quest ?? made ?? dropWithoutRate;
        if (main is not null) parts.Add(main);
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    // ---------------------------------------------------------------- NPCs and objects

    private static IEnumerable<EntityRecord> BuildNpcs(Context c)
    {
        var names = new Dictionary<int, string>();
        var places = new Dictionary<int, int>();   // npc -> map
        var titles = new Dictionary<int, string>();
        var rares = new Dictionary<int, string>();  // npc -> "Rare · level 11"

        AddNames(names, c.Table("qfNpcNames"));
        if (c.Table("qfNpcSpots") is { } spots)
        {
            foreach (var (id, value) in spots.IntegerEntries())
                if (Spot.First(value as string) is { } spot) places.TryAdd((int)id, spot.Map);
        }

        // Vendors and trainers: {name, title, map, x, y, side, seen in Forever}
        if (c.Table("npcs") is { } vendors)
        {
            foreach (var (id, value) in vendors.IntegerEntries())
            {
                if (value is not LuaTable v) continue;
                if (v.String(1L) is { Length: > 0 } name) names.TryAdd((int)id, name);
                if (v.String(2L) is { Length: > 0 } title) titles[(int)id] = title;
                if (v.Long(3L) is long map and > 0) places.TryAdd((int)id, (int)map);
            }
        }

        // Rares: "name|lvLo|lvHi|lvSrc|rank|rankSrc|type|respawnLo|respawnHi|look|poolLimit|flags|spawns|..."
        if (c.Table("rareRows") is { } rareRows)
        {
            foreach (var (id, value) in rareRows.IntegerEntries())
            {
                if (value is not string row) continue;
                var f = row.Split('|');
                if (f.Length > 0 && f[0].Length > 0) names.TryAdd((int)id, f[0]);
                var lo = f.Length > 1 ? ParseInt(f[1]) : 0;
                var hi = f.Length > 2 ? ParseInt(f[2]) : 0;
                rares[(int)id] = lo > 0 ? (hi > lo ? $"Rare · levels {lo}-{hi}" : $"Rare · level {lo}") : "Rare";
                if (f.Length > 12 && f[12].Length > 0)
                {
                    var mapText = f[12].Split(':', 2)[0];
                    if (int.TryParse(mapText, NumberStyles.Integer, Inv, out var map)) places.TryAdd((int)id, map);
                }
            }
        }

        AddNameAndSpots(names, places, c.Table("qqNpc"));   // QuestieDB's Forever data
        AddNameAndSpots(names, places, c.Table("qcNpc"));   // Classic data

        // Dungeon and raid bosses: "Boss · Molten Core". The loot browser lists each boss's creature.
        var bossOf = new Dictionary<int, string>();
        if (c.Table("lootDB")?.Table("inst") is { } instances)
        {
            foreach (var inst in instances.List().OfType<LuaTable>())
            {
                var instName = inst.String("name");
                if (string.IsNullOrWhiteSpace(instName) || inst.Table("bosses") is not { } bosses) continue;
                foreach (var boss in bosses.List().OfType<LuaTable>())
                {
                    if (boss.Long("npc") is not long npc || npc <= 0 || npc > int.MaxValue) continue;
                    bossOf.TryAdd((int)npc, instName);
                    if (boss.String("name") is { Length: > 0 } bossName) names.TryAdd((int)npc, bossName);
                }
            }
        }

        foreach (var (id, name) in names)
        {
            if (Junk.IsJunk(name)) continue;
            var parts = new List<string>();
            if (titles.TryGetValue(id, out var title)) parts.Add(title);
            if (rares.TryGetValue(id, out var rare)) parts.Add(rare);
            if (bossOf.TryGetValue(id, out var instance)) parts.Add("Boss · " + instance);
            else if (places.TryGetValue(id, out var map) && c.ZoneName(map) is { } zone) parts.Add(zone);
            yield return new EntityRecord(EntityKind.Npc, id, name, parts.Count > 0 ? string.Join(" · ", parts) : null);
        }
    }

    private static IEnumerable<EntityRecord> BuildObjects(Context c)
    {
        var names = new Dictionary<int, string>();
        var places = new Dictionary<int, int>();
        AddNameAndSpots(names, places, c.Table("qqObj"));
        AddNameAndSpots(names, places, c.Table("qcObj"));

        foreach (var (id, name) in names)
        {
            if (Junk.IsJunk(name)) continue;
            var zone = places.TryGetValue(id, out var map) ? c.ZoneName(map) : null;
            yield return new EntityRecord(EntityKind.Object, id, name, zone);
        }
    }

    /// <summary>Read "name|spots" rows. A name is only added if none is known yet; the first spot gives the zone.</summary>
    private static void AddNameAndSpots(Dictionary<int, string> names, Dictionary<int, int> places, LuaTable? table)
    {
        if (table is null) return;
        foreach (var (id, value) in table.IntegerEntries())
        {
            if (value is not string row) continue;
            var bar = row.IndexOf('|');
            var name = bar >= 0 ? row[..bar] : row;
            var spots = bar >= 0 ? row[(bar + 1)..] : null;
            if (name.Length > 0) names.TryAdd((int)id, name);
            if (Spot.First(spots) is { } spot) places.TryAdd((int)id, spot.Map);
        }
    }

    // ---------------------------------------------------------------- quests

    private sealed class QuestInfo
    {
        public string? Title;
        public int Level;
        public string? Side;
        public bool IsNew;
        public string? ZoneName;
    }

    private static IEnumerable<EntityRecord> BuildQuests(Context c)
    {
        var quests = new Dictionary<int, QuestInfo>();
        QuestInfo Get(int id) => quests.TryGetValue(id, out var q) ? q : quests[id] = new QuestInfo();

        // 1. WoW Forever's own data: "title|level|min level|objective|starts|ends|seen|new|prev|lowest|side|..."
        foreach (var (id, f) in Rows(c.Table("qfQuests")))
        {
            var q = Get(id);
            q.Title ??= NonEmpty(f, 0);
            if (q.Level == 0) q.Level = ParseInt(At(f, 1));
            q.IsNew |= At(f, 7) == "1";
            q.Side ??= NonEmpty(f, 10);
        }

        // 2. QuestieDB's Forever data: "title|level|min level|races|starts|ends|objectives|layer|classes|overrides|side"
        foreach (var (id, f) in Rows(c.Table("qqQuests")))
        {
            var q = Get(id);
            q.Title ??= NonEmpty(f, 0);
            if (q.Level == 0) q.Level = ParseInt(At(f, 1));
            q.IsNew |= At(f, 7).StartsWith('n');
            q.Side ??= NonEmpty(f, 10);
        }

        // 3. Classic data, except quests Forever players have most likely never been offered.
        var gone = c.Table("qcGone");
        foreach (var (id, f) in Rows(c.Table("qcQuests")))
        {
            if (gone?[(long)id] is not null && !quests.ContainsKey(id)) continue;
            var q = Get(id);
            q.Title ??= NonEmpty(f, 0);
            if (q.Level == 0) q.Level = ParseInt(At(f, 1));
            q.Side ??= NonEmpty(f, 3);
        }

        // 4. New quests players found: {id, title, level, zone, map, x, y, giver}
        if (c.Table("newQuests") is { } newQuests)
        {
            foreach (var entry in newQuests.List().OfType<LuaTable>())
            {
                if (entry.Long(1L) is not { } id) continue;
                var q = Get((int)id);
                q.Title ??= entry.String(2L);
                if (q.Level == 0) q.Level = (int)(entry.Long(3L) ?? 0);
                q.IsNew = true;
                if (entry.String(4L) is { Length: > 0 } zone) q.ZoneName ??= zone;
            }
        }

        // Where each quest starts: Forever's map first, then QuestieDB's, then Classic's.
        foreach (var byMap in new[] { c.Table("qfByMap"), c.Table("qqByMap"), c.Table("qcByMap") })
        {
            if (byMap is null) continue;
            foreach (var (map, value) in byMap.IntegerEntries())
            {
                if (value is not string list || c.ZoneName((int)map) is not { } zone) continue;
                foreach (var idText in list.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (int.TryParse(idText, NumberStyles.Integer, Inv, out var id) && quests.TryGetValue(id, out var q))
                        q.ZoneName ??= zone;
                }
            }
        }

        foreach (var (id, q) in quests)
        {
            if (string.IsNullOrWhiteSpace(q.Title) || Junk.IsJunk(q.Title)) continue;
            var parts = new List<string>();
            if (q.Level > 0) parts.Add($"Level {q.Level}");
            if (q.ZoneName is not null) parts.Add(q.ZoneName);
            if (SideName(q.Side) is { } side) parts.Add(side);
            if (q.IsNew) parts.Add("New in Forever");
            yield return new EntityRecord(EntityKind.Quest, id, q.Title.Trim(), parts.Count > 0 ? string.Join(" · ", parts) : null);
        }
    }

    // ---------------------------------------------------------------- spells

    private static IEnumerable<EntityRecord> BuildSpells(Context c)
    {
        var spells = new Dictionary<int, (string Name, List<string> Classes, int Level, string Rank)>();

        // Class spells: [CLASS] = {{level, name, rank, spell, ...}, ...}
        if (c.Table("classSpells") is { } classSpells)
        {
            foreach (var (classKey, value) in classSpells.Entries)
            {
                if (classKey is not string className || value is not LuaTable list) continue;
                var classLabel = ClassName(className);
                foreach (var row in list.List().OfType<LuaTable>())
                {
                    if (row.Long(4L) is not { } spellId || row.String(2L) is not { Length: > 0 } name) continue;
                    var level = (int)(row.Long(1L) ?? 0);
                    var rank = row.String(3L) ?? string.Empty;
                    if (spells.TryGetValue((int)spellId, out var existing))
                    {
                        if (!existing.Classes.Contains(classLabel)) existing.Classes.Add(classLabel);
                    }
                    else
                    {
                        spells[(int)spellId] = (name, new List<string> { classLabel }, level, rank);
                    }
                }
            }
        }

        foreach (var (id, s) in spells)
        {
            if (Junk.IsJunk(s.Name)) continue;
            var parts = new List<string> { string.Join(", ", s.Classes.OrderBy(x => x, StringComparer.Ordinal)) };
            if (s.Level > 0) parts.Add($"level {s.Level}");
            if (s.Rank.Length > 0) parts.Add(s.Rank);
            yield return new EntityRecord(EntityKind.Spell, id, s.Name, string.Join(" · ", parts));
        }

        // Recipes: [profession] = {{spell, name, skill needed, ...}, ...}
        if (c.Table("recipes") is not { } recipes) yield break;
        foreach (var (professionKey, value) in recipes.Entries)
        {
            if (professionKey is not string profession || value is not LuaTable list) continue;
            foreach (var row in list.List().OfType<LuaTable>())
            {
                if (row.Long(1L) is not { } spellId || row.String(2L) is not { Length: > 0 } name) continue;
                if (spells.ContainsKey((int)spellId) || Junk.IsJunk(name)) continue;
                var skill = row.Long(3L) ?? 0;
                var subtitle = skill > 0 ? $"{profession} · skill {skill}" : profession;
                spells[(int)spellId] = (name, new List<string>(), 0, string.Empty);
                yield return new EntityRecord(EntityKind.Spell, (int)spellId, name, subtitle);
            }
        }
    }

    // ---------------------------------------------------------------- helpers

    private sealed class Context
    {
        private readonly Dictionary<string, object> _data;
        private readonly Dictionary<int, string> _zoneNames = new();

        public Context(Dictionary<string, object> data)
        {
            _data = data;

            var atlas = Table("atlasData");
            // Every map the client knows: [uiMap] = {x1, y1, x2, y2, ?, ?, "Name"}
            if (atlas?.Table("game") is { } game)
            {
                foreach (var (id, value) in game.IntegerEntries())
                {
                    if (value is LuaTable t && t.String((long)t.ListCount) is { Length: > 0 } name && t[(long)t.ListCount] is string)
                        _zoneNames[(int)id] = name;
                }
            }
            // The zone list's names win: {uiMap, "Name", ...}
            if (atlas?.Table("zones") is { } zones)
            {
                foreach (var z in zones.List().OfType<LuaTable>())
                {
                    if (z.Long(1L) is { } id && z.String(2L) is { Length: > 0 } name) _zoneNames[(int)id] = name;
                }
            }
        }

        public LuaTable? Table(string name) => _data.GetValueOrDefault(name) as LuaTable;

        public string? ZoneName(int map) => _zoneNames.GetValueOrDefault(map);
    }

    private static void AddNames(Dictionary<int, string> names, LuaTable? table, bool split = false)
    {
        if (table is null) return;
        foreach (var (id, value) in table.IntegerEntries())
        {
            if (value is not string name) continue;
            if (split)
            {
                var bar = name.IndexOf('|');
                if (bar >= 0) name = name[..bar];
            }
            name = name.Trim();
            if (name.Length > 0 && id is > 0 and <= int.MaxValue) names.TryAdd((int)id, name);
        }
    }

    private static IEnumerable<(int Id, string[] Fields)> Rows(LuaTable? table)
    {
        if (table is null) yield break;
        foreach (var (id, value) in table.IntegerEntries())
        {
            if (value is string row && id is > 0 and <= int.MaxValue) yield return ((int)id, row.Split('|'));
        }
    }

    private static bool PlaceholderQuest(string title) =>
        title.StartsWith("Quest ", StringComparison.Ordinal) && title.Length > 6 && title[6..].All(char.IsDigit);

    private static string At(string[] fields, int index) => index < fields.Length ? fields[index] : string.Empty;

    private static string? NonEmpty(string[] fields, int index)
    {
        var value = At(fields, index).Trim();
        return value.Length > 0 ? value : null;
    }

    private static int ParseInt(string? text) =>
        int.TryParse(text, NumberStyles.Integer, Inv, out var value) ? value : 0;

    private static string FormatPercent(double percent) =>
        percent >= 10 ? percent.ToString("0.#", Inv) + "%" : percent.ToString("0.##", Inv) + "%";

    private static string? SideName(string? side) => side?.Trim().ToLowerInvariant() switch
    {
        "a" => "Alliance",
        "h" => "Horde",
        _ => null,
    };

    private static string ClassName(string key) => key switch
    {
        "DEATHKNIGHT" => "Death Knight",
        _ => key.Length == 0 ? key : char.ToUpperInvariant(key[0]) + key[1..].ToLowerInvariant(),
    };
}
