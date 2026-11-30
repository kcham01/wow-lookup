using System.Globalization;

namespace WowLookup.Core.Lua;

/// <summary>
/// A Lua table read from a data file. Lua tables mix a list part (1, 2, 3, ...) and keyed entries;
/// here every entry is kept in one dictionary. Integer keys are stored as <see cref="long"/>.
/// Values are <see cref="string"/>, <see cref="long"/>, <see cref="double"/>, <see cref="bool"/> or another <see cref="LuaTable"/>.
/// </summary>
public sealed class LuaTable
{
    private readonly Dictionary<object, object> _entries = new();

    /// <summary>Number of consecutive entries starting at index 1 (Lua's length of a list).</summary>
    public int ListCount { get; private set; }

    public int Count => _entries.Count;

    public IEnumerable<KeyValuePair<object, object>> Entries => _entries;

    internal void Set(object key, object? value)
    {
        key = NormalizeKey(key);
        if (value is null)
        {
            _entries.Remove(key);
            return;
        }
        _entries[key] = value;
        while (_entries.ContainsKey((long)(ListCount + 1))) ListCount++;
    }

    public object? this[object key] => _entries.TryGetValue(NormalizeKey(key), out var v) ? v : null;

    /// <summary>The list part, in order: items 1, 2, 3, ...</summary>
    public IEnumerable<object> List()
    {
        for (long i = 1; i <= ListCount; i++) yield return _entries[i];
    }

    public LuaTable? Table(object key) => this[key] as LuaTable;

    public string? String(object key) => this[key] switch
    {
        string s => s,
        long l => l.ToString(CultureInfo.InvariantCulture),
        double d => d.ToString(CultureInfo.InvariantCulture),
        _ => null,
    };

    public long? Long(object key) => this[key] switch
    {
        long l => l,
        double d when d == Math.Floor(d) => (long)d,
        string s when long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) => v,
        _ => null,
    };

    public double? Double(object key) => this[key] switch
    {
        long l => l,
        double d => d,
        string s when double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) => v,
        _ => null,
    };

    /// <summary>Entries whose key is an integer, e.g. <c>[19019]="..."</c>.</summary>
    public IEnumerable<(long Key, object Value)> IntegerEntries()
    {
        foreach (var (k, v) in _entries)
        {
            if (k is long l) yield return (l, v);
        }
    }

    private static object NormalizeKey(object key) => key switch
    {
        int i => (long)i,
        double d when d == Math.Floor(d) && d >= long.MinValue && d <= long.MaxValue => (long)d,
        _ => key,
    };
}
