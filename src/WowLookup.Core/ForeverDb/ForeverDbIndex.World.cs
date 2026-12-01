using System.Globalization;
using WowLookup.Core.Lua;

namespace WowLookup.Core.ForeverDb;

/// <summary>Factions and spawn points, from forever-db's tables (Data/Spawns.tsv.gz) checked against ForeverDB's own.</summary>
internal sealed partial class ForeverDbIndex
{
    /// <summary>
    /// Entries in the game's encounter list that aren't dungeons or raids, checked by hand:
    /// 2921 "Naxxramas" is the one-player fight with the Spirit of Mograine at the end of Season of Discovery's
    /// Ashbringer quests (one encounter, size 1); 2720 "The Searing Basin" is a test map whose only encounter is "Testwerk".
    /// </summary>
    private static readonly Dictionary<int, string> NotInstances = new()
    {
        [2921] = "the one-player Spirit of Mograine fight from the Ashbringer quests",
        [2720] = "a test map (its only boss is \"Testwerk\")",
        // Season of Discovery instances left in the client's lists. None has an entrance in Forever's data or a level
        // range, and Blizzard's launch and raid articles (Nov 4 and Dec 9, 2026) don't include them.
        [2784] = "Season of Discovery's Demon Fall Canyon, which isn't in Forever",
        [2875] = "Season of Discovery's Karazhan Crypts, which isn't in Forever",
        [2789] = "Season of Discovery's Tainted Scar raid, which isn't in Forever",
        [2791] = "Season of Discovery's Storm Cliffs raid, which isn't in Forever",
        [2804] = "Season of Discovery's Crystal Vale raid, which isn't in Forever",
        [2832] = "Season of Discovery's Nightmare Grove raid, which isn't in Forever",
        [2856] = "Season of Discovery's Scarlet Enclave raid, which isn't in Forever",
    };

    /// <summary>
    /// Classic raids that are in the client but not open in Forever: Blizzard's raid overview (Dec 9, 2026) opens only
    /// Barrow Deeps, Hyjal Summit and Onyxia's Lair. Their pages stay (the loot is Classic's) under their own heading.
    /// </summary>
    private static readonly HashSet<int> NotInForeverYet = new() { 409, 469, 309, 509, 531, 533 };

    /// <summary>
    /// Forever's new dungeons that ForeverDB has no entry for yet, from Blizzard's launch article (levels, place) and
    /// forever-db's area and entrance tables (map id, entrance). No bosses or loot are known for them yet.
    /// </summary>
    private static readonly (int Map, string Name, int Lo, int Hi, string Zone, int EntranceMap, double X, double Y)[] NewDungeons =
    {
        (2970, "The Drowned City", 35, 40, "Stranglethorn Vale", 1434, 21.2, 27.8),
        (3039, "Krol'dok Stronghold", 40, 45, "Riverglades", 2548, 37.4, 37.3),
        (2994, "Alcaz Prison", 48, 53, "Dustwallow Marsh", 1445, 75.3, 14.1),
        (2974, "Blackmaw Hold", 55, 60, "Azshara", 1447, 38.6, 33.2),
        (3001, "The Shaper's Terrace", 58, 60, "Un'Goro Crater", 1449, 48.0, 6.0),
    };

    /// <summary>Raids Blizzard has announced that aren't in the game's data yet (raid overview, Dec 9, 2026).</summary>
    public static readonly (string Name, int Size, int Bosses, string Where, string Zone)[] AnnouncedRaids =
    {
        ("Barrow Deeps", 10, 8, "Mount Hyjal, Winterspring and Blackmaw Hold", "Mount Hyjal"),
        ("Hyjal Summit", 20, 13, "Mount Hyjal", "Mount Hyjal"),
    };

    public static readonly DateTime RaidsOpen = new(2026, 12, 9);

    private void DropNotInstances()
    {
        foreach (var (id, why) in NotInstances)
        {
            if (Instances.Remove(id, out var inst))
                Checks.Add($"Left out \"{inst.Name}\" ({id}) from dungeons and raids: it's {why}.");
        }
        foreach (var id in NotInForeverYet)
            if (Instances.TryGetValue(id, out var inst)) inst.Status = "Not in Forever yet";
        foreach (var d in NewDungeons)
        {
            if (Instances.Values.Any(i => string.Equals(i.Name, d.Name, StringComparison.OrdinalIgnoreCase)
                                          || string.Equals(i.Name, d.Name.Replace("The ", string.Empty), StringComparison.OrdinalIgnoreCase))) continue;
            var inst = GetInstance(d.Map);
            if (inst.Name.Length > 0) continue;
            inst.Name = d.Name;
            inst.Kind = "dungeon";
            inst.Size = 5;
            inst.LevelLo = d.Lo;
            inst.LevelHi = d.Hi;
            inst.ZoneName = d.Zone;
            inst.Entrance = (d.EntranceMap, d.X, d.Y);
            Checks.Add($"Added \"{d.Name}\" ({d.Map}): a Forever dungeon ForeverDB doesn't list yet (no bosses or loot known).");
        }
        // A battleground isn't a zone to quest in.
        if (Table("battlegrounds") is { } bgs)
            foreach (var (_, value) in bgs.IntegerEntries())
                if (value is LuaTable bg && bg.Long(2L) is long map && Zones.RemoveAll(z => z.Id == (int)map) > 0)
                    Checks.Add($"Left \"{bg.String(1L)}\" out of the zone list: it's a battleground.");
    }

    /// <summary>
    /// Forever's new zones (Riverglades, Mount Hyjal, Shen'dralas) have no level range in ForeverDB. Theirs comes from
    /// the quests that start there: the 10th to the 90th percentile of their levels, the rule that comes closest to the
    /// ranges ForeverDB gives the other zones (checked against all 47 by hand). Cities keep none.
    /// </summary>
    private void FillZoneLevels()
    {
        for (var i = 0; i < Zones.Count; i++)
        {
            var z = Zones[i];
            if (z.Lo > 0 || z.Side?.Trim().ToUpperInvariant() is "A" or "H") continue;
            if (!QuestsByMap.TryGetValue(z.Id, out var ids)) continue;
            var levels = ids.Select(id => Quests[id].Level).Where(l => l > 0).OrderBy(l => l).ToList();
            if (levels.Count < 10) continue;
            int At(double p) => levels[(int)Math.Round(p * (levels.Count - 1))];
            Zones[i] = (z.Id, z.Name, At(0.1), At(0.9), z.Side);
            Checks.Add($"{z.Name} has no level range in ForeverDB: {At(0.1)}–{At(0.9)} from its {levels.Count} quests.");
        }
    }

    /// <summary>"A" or "H" for a creature friendly to only one faction.</summary>
    public static string? NpcSide(int npc) =>
        SpawnData.Instance.NpcFactions.TryGetValue(npc, out var f) && f is "A" or "H" ? f : null;

    /// <summary>"A" or "H" for an item only one faction's races can use.</summary>
    public static string? ItemSide(int item) =>
        ItemTooltips.Instance.Items.TryGetValue(item, out var t) && t.Faction is "A" or "H" ? t.Faction : null;

    /// <summary>
    /// Quests ForeverDB doesn't give a faction get one when only one faction can take them: QuestieDB's race mask
    /// allows only one side's races, or everyone who gives the quest is friendly to only one side. A quest open to
    /// every race and given in both factions' towns is for both, whatever ForeverDB says.
    /// </summary>
    private void FixQuestSides()
    {
        var spawns = SpawnData.Instance;
        int fromRaces = 0, fromGivers = 0, opened = 0;
        foreach (var q in Quests.Values)
        {
            var raceSide = spawns.QuestRaces.TryGetValue(q.Id, out var races) ? SpawnData.Side(races) : null;
            var everyRace = !spawns.QuestRaces.ContainsKey(q.Id) || raceSide is null;
            var givers = Givers(q.Starts).Select(NpcSide).ToList();
            var giverSides = givers.Where(s => s is not null).Distinct().ToList();
            var oneSidedGivers = givers.Count > 0 && givers.All(s => s is not null) && giverSides.Count == 1 ? giverSides[0] : null;

            if (string.IsNullOrEmpty(q.Side))
            {
                if (raceSide is not null && (giverSides.Count == 0 || giverSides.Contains(raceSide) || givers.Any(s => s is null)))
                {
                    q.Side = raceSide.ToLowerInvariant();
                    fromRaces++;
                }
                else if (raceSide is null && oneSidedGivers is not null)
                {
                    q.Side = oneSidedGivers.ToLowerInvariant();
                    fromGivers++;
                }
            }
            else if (everyRace && giverSides.Contains("A") && giverSides.Contains("H"))
            {
                q.Side = null;
                opened++;
            }
        }
        Checks.Add($"Quest factions: {fromRaces} quests ForeverDB left open are for one faction's races (QuestieDB), {fromGivers} more are only " +
                   $"given by one faction's NPCs, and {opened} given in both factions' towns are open to both.");
    }

    private static IEnumerable<int> Givers(string? codes)
    {
        if (string.IsNullOrWhiteSpace(codes)) yield break;
        foreach (var code in codes.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (code.Length > 1 && code[0] == 'n' && int.TryParse(code.AsSpan(1), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id))
                yield return id;
        }
    }

    /// <summary>How close (map units) one of ForeverDB's in-game spots must be to forever-db's spawns for the two to agree.</summary>
    private const double AgreeDistance = 4;

    /// <summary>
    /// Every place a creature or object stands, by map: forever-db's full spawn list where it has the map, else
    /// ForeverDB's own spots. When ForeverDB saw the creature in Forever somewhere none of forever-db's spawns on that
    /// map come near (it moved), ForeverDB's spots are used for that map.
    /// </summary>
    public Dictionary<int, List<Spot>> SpawnPoints(EntityKind kind, int id)
    {
        var result = new Dictionary<int, List<Spot>>();
        var full = kind switch
        {
            EntityKind.Npc => SpawnData.Instance.Npcs.GetValueOrDefault(id),
            EntityKind.Object => SpawnData.Instance.Objects.GetValueOrDefault(id),
            _ => null,
        };
        var ours = kind switch
        {
            EntityKind.Npc => NpcSpots.GetValueOrDefault(id),
            EntityKind.Object => ObjectSpots.GetValueOrDefault(id),
            _ => null,
        } ?? new List<SpotOf>();

        if (full is not null)
        {
            foreach (var (map, points) in full)
            {
                var seen = ours.Where(s => s.Spot.Map == map && s.Source == Source.Forever).ToList();
                var disagree = seen.Count > 0 && seen.All(s => points.All(p => Math.Sqrt(Math.Pow(p.X - s.Spot.X, 2) + Math.Pow(p.Y - s.Spot.Y, 2)) > AgreeDistance));
                // Something that stands in one to three places: ForeverDB's own spots, which say where each was seen,
                // so a quest giver's page and the quests' steps give the same coordinates.
                var few = points.Count <= 3 && ours.Any(s => s.Spot.Map == map);
                result[map] = disagree ? seen.Select(s => s.Spot).ToList()
                    : few ? ours.Where(s => s.Spot.Map == map).Select(s => s.Spot).Distinct().ToList()
                    : points.Select(p => new Spot(map, p.X, p.Y)).ToList();
            }
        }
        foreach (var group in ours.GroupBy(s => s.Spot.Map))
        {
            if (!result.ContainsKey(group.Key)) result[group.Key] = group.Select(s => s.Spot).Distinct().ToList();
        }
        return result;
    }

    /// <summary>The point with the most others near it: where to point at for "it's around here".</summary>
    public static Spot Busiest(IReadOnlyList<Spot> points)
    {
        var best = points[0];
        var bestCount = -1;
        foreach (var p in points)
        {
            var count = points.Count(o => Math.Abs(o.X - p.X) <= 5 && Math.Abs(o.Y - p.Y) <= 5);
            if (count > bestCount) (best, bestCount) = (p, count);
        }
        return best;
    }
}
