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

    /// <summary>The level the Forever client (build 71139) says the item needs; null when the client doesn't list it.</summary>
    [JsonPropertyName("rl")] public int? RequiredLevel { get; set; }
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

/// <summary>
/// Facts from sources outside ForeverDB, used to check and fill it (tools/build_verified.py): QuestieDB's Forever data
/// (Wowhead Forever plus traces from about 3 million play sessions) and DonData's hand-checked dungeon entrances.
/// </summary>
internal sealed class VerifiedData
{
    private const string ResourceName = "WowLookup.Core.Verified.tsv.gz";

    private static readonly Lazy<VerifiedData> Shared = new(Load);

    public static VerifiedData Instance => Shared.Value;

    public sealed class Quest
    {
        /// <summary>The name from Wowhead Forever, when QuestieDB's Forever data has one.</summary>
        public string? Name { get; init; }
        /// <summary>Players have completed it in Forever.</summary>
        public bool Seen { get; init; }
        /// <summary>The quest level players saw in Forever, else Wowhead Forever's.</summary>
        public int Level { get; init; }
        public int RequiredLevel { get; init; }
        public int Xp { get; init; }
        public long Races { get; init; }
        public string? Starts { get; init; }
        public string? Ends { get; init; }
        /// <summary>Starts and ends come from Wowhead Forever or players, not Classic data.</summary>
        public bool StartsFromForever { get; init; }
        /// <summary>The zone or dungeon the quest log files it under.</summary>
        public string? ZoneName { get; init; }
    }

    public sealed class Npc
    {
        public string? Name { get; init; }
        public int MinLevel { get; init; }
        public int MaxLevel { get; init; }
        /// <summary>0 normal, 1 elite, 2 rare elite, 3 boss, 4 rare.</summary>
        public int Rank { get; init; }
        public int Health { get; init; }
        public string? Title { get; init; }
        public string? Friendly { get; init; }
    }

    public Dictionary<int, Quest> Quests { get; } = new();
    public Dictionary<int, Npc> Npcs { get; } = new();
    public Dictionary<int, List<int>> QuestItemDroppers { get; } = new();
    public Dictionary<string, List<(int Map, double X, double Y)>> Entrances { get; } = new(StringComparer.OrdinalIgnoreCase);

    private static VerifiedData Load()
    {
        var data = new VerifiedData();
        using var stream = typeof(VerifiedData).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return data;
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            var f = line.Split('\t');
            if (f.Length < 3) continue;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(f[2]);
                var j = doc.RootElement;
                if (f[0] == "e")
                {
                    data.Entrances[f[1]] = j.EnumerateArray().Select(p => (p[0].GetInt32(), p[1].GetDouble(), p[2].GetDouble())).ToList();
                    continue;
                }
                if (!int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) continue;
                string? S(string k) => j.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.String ? v.GetString() : null;
                int I(string k) => !j.TryGetProperty(k, out var v) ? 0
                    : v.ValueKind == System.Text.Json.JsonValueKind.Number && v.TryGetInt32(out var n) ? n
                    : v.ValueKind == System.Text.Json.JsonValueKind.String && int.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var m) ? m : 0;
                string? L(string k) => j.TryGetProperty(k, out var v) && v.ValueKind == System.Text.Json.JsonValueKind.Array ? string.Join(' ', v.EnumerateArray().Select(x => x.ToString())) : null;
                switch (f[0])
                {
                    case "q":
                        data.Quests[id] = new Quest
                        {
                            Name = S("n"), Seen = I("seen") == 1, Level = I("tl") > 0 ? I("tl") : I("l"), RequiredLevel = I("r"), Xp = I("xp"),
                            Races = j.TryGetProperty("rc", out var rc) && rc.ValueKind == System.Text.Json.JsonValueKind.Number && rc.TryGetInt64(out var races) ? races : 0, Starts = L("s"), Ends = L("e"), StartsFromForever = I("sf") == 1, ZoneName = S("z"),
                        };
                        break;
                    case "n":
                        data.Npcs[id] = new Npc
                        {
                            Name = S("n"), MinLevel = I("lo"), MaxLevel = I("hi"), Rank = I("rk"), Health = I("hp"), Title = S("t"), Friendly = S("f"),
                        };
                        break;
                    case "i":
                        data.QuestItemDroppers[id] = j.EnumerateArray().Where(x => x.ValueKind == System.Text.Json.JsonValueKind.Number).Select(x => x.GetInt32()).ToList();
                        break;
                }
            }
            catch (Exception e) when (e is System.Text.Json.JsonException or InvalidOperationException or FormatException)
            {
            }
        }
        return data;
    }
}

/// <summary>
/// Advice for quests written by people (tools/build_advice.py): All The Things' notes, RestedXP's guide warnings and
/// DonData's hints. ForeverDB's own notes on special quests come from the addon when it's imported.
/// </summary>
internal sealed class AdviceData
{
    private const string ResourceName = "WowLookup.Core.Advice.tsv.gz";

    private static readonly Lazy<AdviceData> Shared = new(Load);

    public static AdviceData Instance => Shared.Value;

    /// <summary>Each quest's advice in the order its sources give it, with who wrote it.</summary>
    public Dictionary<int, List<(string Text, string Source)>> Quests { get; } = new();

    /// <summary>The source names as the quest page shows them.</summary>
    public static string SourceName(string code) => code switch
    {
        "ATT" => "All The Things",
        "RestedXP" => "RestedXP guides",
        "DonData" => "DonData",
        "ForeverDB" => "ForeverDB",
        _ => code,
    };

    private static AdviceData Load()
    {
        var data = new AdviceData();
        using var stream = typeof(AdviceData).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return data;
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            var tab = line.IndexOf('\t');
            if (tab <= 0 || !int.TryParse(line.AsSpan(0, tab), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) continue;
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(line[(tab + 1)..]);
                var list = new List<(string, string)>();
                foreach (var a in doc.RootElement.EnumerateArray())
                    if (a.TryGetProperty("t", out var t) && t.GetString() is { Length: > 0 } text)
                        list.Add((text, a.TryGetProperty("s", out var s) ? s.GetString() ?? string.Empty : string.Empty));
                if (list.Count > 0) data.Quests[id] = list;
            }
            catch (System.Text.Json.JsonException)
            {
            }
        }
        return data;
    }
}

/// <summary>
/// Each NPC's model for its portrait (tools/build_portraits.py, from CMaNGOS's Classic database). The portrait's
/// "icon" name is "creature-display-&lt;model&gt;": the app downloads Blizzard's render of that model once and keeps it.
/// </summary>
internal sealed class PortraitData
{
    private const string ResourceName = "WowLookup.Core.Portraits.tsv.gz";

    private static readonly Lazy<PortraitData> Shared = new(Load);

    public static PortraitData Instance => Shared.Value;

    public Dictionary<int, int> Models { get; } = new();

    /// <summary>The creature type number (CMaNGOS creature_template.CreatureType).</summary>
    public Dictionary<int, int> Types { get; } = new();

    public static string? IconFor(int npc) => Instance.Models.TryGetValue(npc, out var model) && model > 0 ? $"creature-display-{model}" : null;

    /// <summary>"Beast", "Demon", "Undead" ...: the game's creature type, or null when it isn't known or says nothing.</summary>
    public static string? TypeOf(int npc) => Instance.Types.TryGetValue(npc, out var t) ? t switch
    {
        1 => "Beast",
        2 => "Dragonkin",
        3 => "Demon",
        4 => "Elemental",
        5 => "Giant",
        6 => "Undead",
        7 => "Humanoid",
        8 => "Critter",
        9 => "Mechanical",
        11 => "Totem",
        _ => null,
    } : null;

    private static PortraitData Load()
    {
        var data = new PortraitData();
        using var stream = typeof(PortraitData).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return data;
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            var f = line.Split('\t');
            if (f.Length < 2 || !int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var npc)) continue;
            if (int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var model) && model > 0) data.Models[npc] = model;
            if (f.Length > 2 && int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var type) && type > 0) data.Types[npc] = type;
        }
        return data;
    }
}

/// <summary>
/// Which drops are world drops: items from the Classic game's shared world-drop loot tables rather than a creature's
/// own loot (tools/build_worlddrops.py, from CMaNGOS's classic-db). A boss page lists them apart, so a boss's own
/// loot isn't buried under the blues any creature of its level can drop. A creature the database knows is judged by
/// the tables it rolls; Forever's new ones by the items that are only ever world drops.
/// </summary>
internal sealed class WorldDropData
{
    private const string ResourceName = "WowLookup.Core.WorldDrops.tsv.gz";

    private static readonly Lazy<WorldDropData> Shared = new(Load);

    public static WorldDropData Instance => Shared.Value;

    private readonly Dictionary<int, int[]> tables = new();
    private readonly Dictionary<int, int[]> creatureTables = new();
    private readonly Dictionary<int, HashSet<int>> creatureOwn = new();
    private readonly Dictionary<int, HashSet<int>> creatureWorld = new();
    private readonly HashSet<int> onlyWorld = new();

    /// <summary>Is <paramref name="item"/>, dropped by <paramref name="npc"/>, a world drop rather than its own loot?</summary>
    public bool IsWorldDrop(int npc, int item)
    {
        if (!creatureTables.TryGetValue(npc, out var refs)) return onlyWorld.Contains(item);
        if (!creatureWorld.TryGetValue(npc, out var set))
        {
            set = new HashSet<int>(refs.SelectMany(r => tables.GetValueOrDefault(r) ?? Array.Empty<int>()));
            if (creatureOwn.TryGetValue(npc, out var own)) set.ExceptWith(own);
            creatureWorld[npc] = set;
        }
        return set.Contains(item);
    }

    private static int[] Ids(string text) =>
        text.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0).Where(v => v != 0).ToArray();

    private static WorldDropData Load()
    {
        var data = new WorldDropData();
        using var stream = typeof(WorldDropData).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return data;
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            var f = line.Split('\t');
            if (f.Length == 2 && f[0] == "w") data.onlyWorld.UnionWith(Ids(f[1]));
            if (f.Length != 3 || !int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var key)) continue;
            switch (f[0])
            {
                case "r": data.tables[key] = Ids(f[2]); break;
                case "c": data.creatureTables[key] = Ids(f[2]); break;
                case "x": data.creatureOwn[key] = new HashSet<int>(Ids(f[2])); break;
            }
        }
        return data;
    }
}

/// <summary>
/// Where each recipe turns yellow and grey in the trade skill window, from the Forever client's SkillLineAbility
/// table (tools/build_skillups.py); green is halfway between, as in the game. Classic's Runecloth Bandage: yellow
/// 260, green 290, grey 320, the same as Warcraft Wiki's recipe table.
/// </summary>
internal sealed class SkillUpData
{
    private const string ResourceName = "WowLookup.Core.SkillUps.tsv.gz";

    private static readonly Lazy<SkillUpData> Shared = new(Load);

    public static SkillUpData Instance => Shared.Value;

    public Dictionary<int, (int Yellow, int Grey)> Recipes { get; } = new();

    /// <summary>"yellow 260 · green 290 · grey 320", or null for a recipe the client doesn't color.</summary>
    public static string? Text(int spell) =>
        Instance.Recipes.TryGetValue(spell, out var s) && s.Grey > 0
            ? s.Grey > s.Yellow
                ? $"yellow {s.Yellow} · green {(s.Yellow + s.Grey) / 2} · grey {s.Grey}"
                : $"grey at {s.Grey}"
            : null;

    private static SkillUpData Load()
    {
        var data = new SkillUpData();
        using var stream = typeof(SkillUpData).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return data;
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            var f = line.Split('\t');
            if (f.Length == 3 && int.TryParse(f[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var spell)
                && int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var yellow)
                && int.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var grey))
                data.Recipes[spell] = (yellow, grey);
        }
        return data;
    }
}
