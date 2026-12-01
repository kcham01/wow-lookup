using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WowLookup.Core.ForeverDb;

/// <summary>
/// Every place a creature or object stands on Forever's maps, which faction each creature is friendly to, and which
/// races can take each quest (Data/Spawns.tsv.gz, built by tools/build_spawns.py from forever-db).
/// </summary>
internal sealed class SpawnData
{
    private const string ResourceName = "WowLookup.Core.Spawns.tsv.gz";

    private static readonly Lazy<SpawnData> Shared = new(Load);

    public static SpawnData Instance => Shared.Value;

    /// <summary>Creature spawns: npc -> map -> points (0-100).</summary>
    public Dictionary<int, Dictionary<int, List<(double X, double Y)>>> Npcs { get; } = new();

    public Dictionary<int, Dictionary<int, List<(double X, double Y)>>> Objects { get; } = new();

    /// <summary>"A", "H" or "AH": who a creature is friendly to.</summary>
    public Dictionary<int, string> NpcFactions { get; } = new();

    /// <summary>The races that can take a quest, when not every race can (the game's race bits).</summary>
    public Dictionary<int, long> QuestRaces { get; } = new();

    public string Origin { get; private set; } = string.Empty;

    /// <summary>Human, Dwarf, Night Elf and Gnome; Orc, Undead, Tauren and Troll. Forever adds races above bit 31, each on one side.</summary>
    private const long AllianceRaces = 1 | 4 | 8 | 64, HordeRaces = 2 | 16 | 32 | 128;

    /// <summary>"A" or "H" when only one faction's races are in the mask.</summary>
    public static string? Side(long races)
    {
        if (races is 0 or -1) return null;
        var a = (races & AllianceRaces) != 0;
        var h = (races & HordeRaces) != 0;
        return a && !h ? "A" : h && !a ? "H" : null;
    }

    private static SpawnData Load()
    {
        var data = new SpawnData();
        using var stream = typeof(SpawnData).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return data;
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith('#'))
            {
                if (data.Origin.Length == 0) data.Origin = line.TrimStart('#', ' ');
                continue;
            }
            var f = line.Split('\t');
            if (f.Length < 3 || !int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) continue;
            switch (f[0])
            {
                case "c" or "o" when f.Length >= 4 && int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var map):
                    var nums = f[3].Split(',');
                    var points = new List<(double, double)>(nums.Length / 2);
                    for (var i = 0; i + 1 < nums.Length; i += 2)
                    {
                        if (int.TryParse(nums[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out var px)
                            && int.TryParse(nums[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var py))
                            points.Add((px / 10.0, py / 10.0));
                    }
                    var table = f[0] == "c" ? data.Npcs : data.Objects;
                    if (!table.TryGetValue(id, out var maps)) table[id] = maps = new Dictionary<int, List<(double, double)>>();
                    maps[map] = points;
                    break;
                case "f":
                    data.NpcFactions[id] = f[2];
                    break;
                case "q" when long.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var races):
                    data.QuestRaces[id] = races;
                    break;
            }
        }
        return data;
    }
}

/// <summary>What an item's in-game tooltip says that ForeverDB doesn't keep (Data/Tooltips.tsv.gz, built by tools/build_tooltips.py).</summary>
internal sealed class TooltipInfo
{
    [JsonPropertyName("b")] public string? Binds { get; set; }
    [JsonPropertyName("u")] public int Unique { get; set; }
    [JsonPropertyName("d")] public double[]? Damage { get; set; }
    [JsonPropertyName("sp")] public double? Speed { get; set; }
    [JsonPropertyName("e")] public List<string>? Effects { get; set; }
    [JsonPropertyName("f")] public string? Flavor { get; set; }
    [JsonPropertyName("set")] public string? Set { get; set; }
    [JsonPropertyName("$")] public long SellPrice { get; set; }
    [JsonPropertyName("rep")] public string? Reputation { get; set; }
    [JsonPropertyName("cls")] public string? Classes { get; set; }

    /// <summary>"A" or "H" when only one faction's races can use it.</summary>
    [JsonPropertyName("fa")] public string? Faction { get; set; }

    /// <summary>The values are Classic's (the Forever client still hides the item).</summary>
    [JsonPropertyName("c")] public int Classic { get; set; }

    /// <summary>Stats by the game's item mod number, for items ForeverDB's gear table lacks.</summary>
    [JsonPropertyName("st")] public Dictionary<string, double>? Stats { get; set; }

    [JsonPropertyName("ar")] public int Armor { get; set; }

    [JsonPropertyName("dps")] public double Dps { get; set; }
}

internal sealed class ItemTooltips
{
    private const string ResourceName = "WowLookup.Core.Tooltips.tsv.gz";

    private static readonly Lazy<ItemTooltips> Shared = new(Load);

    public static ItemTooltips Instance => Shared.Value;

    public Dictionary<int, TooltipInfo> Items { get; } = new();

    private static ItemTooltips Load()
    {
        var data = new ItemTooltips();
        using var stream = typeof(ItemTooltips).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return data;
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith('#')) continue;
            var tab = line.IndexOf('\t');
            if (tab <= 0 || !int.TryParse(line.AsSpan(0, tab), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) continue;
            try
            {
                if (JsonSerializer.Deserialize<TooltipInfo>(line.AsSpan(tab + 1)) is { } info) data.Items[id] = info;
            }
            catch (JsonException)
            {
                // A line that doesn't read is left out.
            }
        }
        return data;
    }
}
