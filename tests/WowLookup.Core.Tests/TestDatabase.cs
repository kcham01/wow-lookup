using Microsoft.Data.Sqlite;
using WowLookup.Core;

namespace WowLookup.Core.Tests;

/// <summary>
/// A private in-memory database for one test. SQLite deletes a shared in-memory database when its
/// last connection closes, so this keeps one "anchor" connection open for the life of the test.
/// </summary>
internal sealed class TestDatabase : IDisposable
{
    private readonly SqliteConnection _anchor;

    public LookupDatabase Db { get; }

    public TestDatabase(params EntityRecord[] records)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = "test-" + Guid.NewGuid().ToString("N"),
            Mode = SqliteOpenMode.Memory,
            Cache = SqliteCacheMode.Shared,
        }.ToString();

        _anchor = new SqliteConnection(connectionString);
        _anchor.Open();

        Db = new LookupDatabase(connectionString);
        Db.EnsureSchema();
        if (records.Length > 0) Db.UpsertEntities(records);
    }

    public void Dispose() => _anchor.Dispose();
}
