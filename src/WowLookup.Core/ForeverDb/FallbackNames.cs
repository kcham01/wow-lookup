using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace WowLookup.Core.ForeverDb;

/// <summary>
/// Item, NPC and object names from QuestieDB (GPL-3.0), built into the app by tools/build_fallback_names.py.
/// ForeverDB's addon asks the game for names while you play, so its files leave many out (raid loot, for example).
/// These names are only used for things ForeverDB refers to but doesn't name. Season of Discovery's names
/// (from QuestieDB's Season of Discovery tables) are kept apart: they're only used for Season of Discovery
/// leftovers in Forever's files, never for Forever's own new things, which may reuse nothing of Season of Discovery.
/// </summary>
internal sealed class FallbackNames
{
    private const string ResourceName = "WowLookup.Core.FallbackNames.tsv.gz";

    private static readonly Lazy<FallbackNames> Shared = new(Load);

    public static FallbackNames Instance => Shared.Value;

    public Dictionary<int, string> Items { get; } = new();
    public Dictionary<int, string> Npcs { get; } = new();
    public Dictionary<int, string> Objects { get; } = new();
    public Dictionary<int, string> SeasonOfDiscoveryItems { get; } = new();
    public Dictionary<int, string> SeasonOfDiscoveryNpcs { get; } = new();
    public Dictionary<int, string> SeasonOfDiscoveryObjects { get; } = new();

    /// <summary>An item's class, subclass and required level from QuestieDB (for items the gear data doesn't cover).</summary>
    public Dictionary<int, (int Class, int Subclass, int RequiredLevel)> ItemKinds { get; } = new();

    /// <summary>Which QuestieDB commit the names came from (the file's first line).</summary>
    public string Origin { get; private set; } = string.Empty;

    private static FallbackNames Load()
    {
        var names = new FallbackNames();
        using var stream = typeof(FallbackNames).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return names;

        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith('#'))
            {
                names.Origin = line.TrimStart('#', ' ');
                continue;
            }
            var parts = line.Split('\t');
            if (parts.Length != 3 || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) continue;
            if (parts[0] == "ic")
            {
                var k = parts[2].Split(':');
                if (k.Length == 3 && int.TryParse(k[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var cls))
                {
                    int.TryParse(k[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var sub);
                    int.TryParse(k[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var level);
                    names.ItemKinds.TryAdd(id, (cls, sub, level));
                }
                continue;
            }
            var target = parts[0] switch
            {
                "i" => names.Items,
                "n" => names.Npcs,
                "o" => names.Objects,
                "si" => names.SeasonOfDiscoveryItems,
                "sn" => names.SeasonOfDiscoveryNpcs,
                "so" => names.SeasonOfDiscoveryObjects,
                _ => null,
            };
            target?.TryAdd(id, parts[2]);
        }
        return names;
    }
}
