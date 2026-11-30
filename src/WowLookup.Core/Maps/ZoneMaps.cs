namespace WowLookup.Core.Maps;

/// <summary>
/// Which picture shows each zone: WoW Forever's own world map art, as Warcraft Wiki keeps it
/// (https://warcraft.wiki.gg/wiki/Forever_map_comparison). In-game coordinates are percentages of these pictures:
/// 48.8, 41.6 is 48.8% from the left edge and 41.6% from the top.
/// Keyed by the game's map number (uiMap), which ForeverDB uses for every spot.
/// </summary>
public static class ZoneMaps
{
    /// <summary>Where a wiki file can be downloaded from (the wiki redirects to the picture itself).</summary>
    public const string DownloadUrl = "https://warcraft.wiki.gg/wiki/Special:FilePath/";

    /// <summary>A zone's name and its picture's file names on the wiki, best first.</summary>
    public sealed record ZoneMap(int Map, string Name, IReadOnlyList<string> Files);

    private static readonly Dictionary<int, ZoneMap> ByMap = Build();

    public static IReadOnlyCollection<ZoneMap> All => ByMap.Values;

    public static ZoneMap? For(int map) => ByMap.GetValueOrDefault(map);

    private static Dictionary<int, ZoneMap> Build()
    {
        var maps = new Dictionary<int, ZoneMap>();

        // Forever's version of a Classic map is "<name>_c60.jpg"; the wiki doesn't list Burning Steppes,
        // so its Classic picture (Forever didn't change the zone) is the second choice for every zone.
        void Zone(int map, string name, string art) =>
            maps[map] = new ZoneMap(map, name, new[] { $"WorldMap-{art}_c60.jpg", $"WorldMap-{art}.jpg" });

        // Zones new in Forever have pictures of their own.
        void New(int map, string name, string file) => maps[map] = new ZoneMap(map, name, new[] { file });

        Zone(1411, "Durotar", "Durotar");
        Zone(1412, "Mulgore", "Mulgore");
        Zone(1413, "The Barrens", "Barrens");
        Zone(1414, "Kalimdor", "Kalimdor");
        Zone(1415, "Eastern Kingdoms", "EasternKingdoms");
        Zone(1416, "Alterac Mountains", "Alterac");
        Zone(1417, "Arathi Highlands", "Arathi");
        Zone(1418, "Badlands", "Badlands");
        Zone(1419, "Blasted Lands", "BlastedLands");
        Zone(1420, "Tirisfal Glades", "Tirisfal");
        Zone(1421, "Silverpine Forest", "Silverpine");
        Zone(1422, "Western Plaguelands", "WesternPlaguelands");
        Zone(1423, "Eastern Plaguelands", "EasternPlaguelands");
        Zone(1424, "Hillsbrad Foothills", "Hillsbrad");
        Zone(1425, "The Hinterlands", "Hinterlands");
        Zone(1426, "Dun Morogh", "DunMorogh");
        Zone(1427, "Searing Gorge", "SearingGorge");
        Zone(1428, "Burning Steppes", "BurningSteppes");
        Zone(1429, "Elwynn Forest", "Elwynn");
        Zone(1430, "Deadwind Pass", "DeadwindPass");
        Zone(1431, "Duskwood", "Duskwood");
        Zone(1432, "Loch Modan", "LochModan");
        Zone(1433, "Redridge Mountains", "Redridge");
        Zone(1434, "Stranglethorn Vale", "Stranglethorn");
        Zone(1435, "Swamp of Sorrows", "SwampofSorrows");
        Zone(1436, "Westfall", "Westfall");
        Zone(1437, "Wetlands", "Wetlands");
        Zone(1438, "Teldrassil", "Teldrassil");
        Zone(1439, "Darkshore", "Darkshore");
        Zone(1440, "Ashenvale", "Ashenvale");
        Zone(1441, "Thousand Needles", "ThousandNeedles");
        Zone(1442, "Stonetalon Mountains", "StonetalonMountain");
        Zone(1443, "Desolace", "Desolace");
        Zone(1444, "Feralas", "Feralas");
        Zone(1445, "Dustwallow Marsh", "DustwallowMarsh");
        Zone(1446, "Tanaris", "Tanaris");
        Zone(1447, "Azshara", "Azshara");
        Zone(1448, "Felwood", "Felwood");
        Zone(1449, "Un'Goro Crater", "UnGoroCrater");
        Zone(1450, "Moonglade", "Moonglade");
        Zone(1451, "Silithus", "Silithus");
        Zone(1452, "Winterspring", "Winterspring");
        Zone(1453, "Stormwind City", "StormwindCity");
        Zone(1454, "Orgrimmar", "Orgrimmar");
        Zone(1455, "Ironforge", "Ironforge");
        Zone(1456, "Thunder Bluff", "ThunderBluff");
        Zone(1457, "Darnassus", "Darnassus");
        Zone(1458, "Undercity", "Undercity");
        Zone(1459, "Alterac Valley", "AlteracValley");
        Zone(1460, "Warsong Gulch", "WarsongGulch");
        Zone(1461, "Arathi Basin", "ArathiBasin");
        Zone(1463, "Eastern Kingdoms", "EasternKingdoms");
        Zone(1464, "Kalimdor", "Kalimdor");
        Zone(947, "Azeroth", "World");

        New(2482, "Mount Hyjal", "WorldMap-Hyjal-forever.jpg");
        New(2521, "Zephras Isle", "WorldMap-ZephrasIsle.jpg");
        New(2665, "Zephras Isle", "WorldMap-ZephrasIsle.jpg");
        New(2524, "Darkspear Islands", "WorldMap-DarkspearIsland.jpg");
        New(2548, "Riverglades", "WorldMap-Riverlands.jpg");
        New(2652, "Shen'dralas", "WorldMap-Shendralas.jpg");
        return maps;
    }
}
