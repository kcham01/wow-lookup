using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace WowLookup.Core.ForeverDb;

/// <summary>
/// Icons and qualities from the WoW Forever game client's own tables (Data/Icons.tsv.gz, built by
/// tools/build_icons.py): every item's icon and quality, every spell's icon, and names for items ForeverDB
/// doesn't name. Icons are the game's file names (e.g. "inv_sword_39"); the app downloads the pictures.
/// </summary>
internal sealed class GameIcons
{
    private const string ResourceName = "WowLookup.Core.Icons.tsv.gz";

    private static readonly Lazy<GameIcons> Shared = new(Load);

    public static GameIcons Instance => Shared.Value;

    public Dictionary<int, string> ItemIcons { get; } = new();

    /// <summary>Quality and where it comes from: c the client's search table, s its ItemSparse table, k Classic's (the client hides the item).</summary>
    public Dictionary<int, (int Quality, char Source)> ItemQualities { get; } = new();

    /// <summary>Class, subclass and inventory type from the client's Item table (every item it has).</summary>
    public Dictionary<int, (int Class, int Subclass, int Inventory)> ItemKinds { get; } = new();

    /// <summary>Names from the client's ItemSparse table.</summary>
    public Dictionary<int, string> ClientNames { get; } = new();

    /// <summary>Names from AllTheThings' and QuestieDB's Forever databases, for items the client doesn't name.</summary>
    public Dictionary<int, string> OtherNames { get; } = new();

    /// <summary>forever-db's creature and object names (AllTheThings, QuestieDB, pfQuest, MaNGOS).</summary>
    public Dictionary<int, string> NpcNames { get; } = new();
    public Dictionary<int, string> ObjectNames { get; } = new();

    /// <summary>Spell icons: f Wowhead's Forever tooltips, c its Classic tooltips.</summary>
    public Dictionary<int, (string Icon, char Source)> SpellIcons { get; } = new();

    /// <summary>The game build the tables come from (the file's first line).</summary>
    public string Origin { get; private set; } = string.Empty;

    private static GameIcons Load()
    {
        var icons = new GameIcons();
        using var stream = typeof(GameIcons).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null) return icons;
        using var gzip = new GZipStream(stream, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith('#'))
            {
                icons.Origin = line.TrimStart('#', ' ');
                continue;
            }
            var f = line.Split('\t');
            if (f.Length < 4 || !int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)) continue;
            switch (f[0])
            {
                case "i":
                    if (f[2].Length > 0) icons.ItemIcons[id] = f[2];
                    if (f.Length >= 5 && int.TryParse(f[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var q) && f[4].Length > 0)
                        icons.ItemQualities[id] = (q, f[4][0]);
                    if (f.Length >= 8 && int.TryParse(f[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out var cls)
                        && int.TryParse(f[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out var sub)
                        && int.TryParse(f[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out var inv))
                        icons.ItemKinds[id] = (cls, sub, inv);
                    break;
                case "n":
                    (f[3] == "s" ? icons.ClientNames : icons.OtherNames)[id] = f[2];
                    break;
                case "N":
                    icons.NpcNames[id] = f[2];
                    break;
                case "O":
                    icons.ObjectNames[id] = f[2];
                    break;
                case "s":
                    if (f[2].Length > 0) icons.SpellIcons[id] = (f[2], f[3].Length > 0 ? f[3][0] : 'c');
                    break;
            }
        }
        return icons;
    }
}
