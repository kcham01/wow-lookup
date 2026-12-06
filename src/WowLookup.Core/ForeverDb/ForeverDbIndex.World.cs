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

    /// <summary>"Opens 9 December" until the first raids open (Blizzard: all three unlock on Dec 9), then nothing.</summary>
    public static string? RaidOpening => DateTime.Today < RaidsOpen ? "Opens 9 December" : null;

    /// <summary>What a raid asks before you can go in (Blizzard's raid overview).</summary>
    public static readonly Dictionary<int, string> RaidEntry = new()
    {
        [249] = "Drakefire Amulet in your bags (it doesn't need to be worn)",
    };

    /// <summary>The item a raid asks for (Onyxia's Lair: Drakefire Amulet), whose quest chain is the attunement.</summary>
    public static readonly Dictionary<int, int> RaidKeyItem = new()
    {
        [249] = 16309,
    };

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
        // Entrances checked by hand in the game (DonData); they also say which zone a dungeon is in when ForeverDB's
        // zone has none of its entrances (City of Dalaran: Alterac Mountains, not Silverpine Forest).
        static string Key(string name)
        {
            var n = name.ToLowerInvariant().Replace("the ", string.Empty).Replace(": wetlands", string.Empty).Trim();
            return n switch { "stormwind stockade" => "stockade", "sunken temple" => "temple of atal'hakkar", _ => n };
        }
        var entrances = Verified.Entrances.ToDictionary(kv => Key(kv.Key), kv => kv.Value);
        foreach (var inst in Instances.Values)
        {
            if (!entrances.TryGetValue(Key(inst.Name), out var points)) continue;
            inst.Entrances = points;
            var zoneMap = inst.ZoneName is { } zn ? Zones.FirstOrDefault(z => z.Name == zn).Id : 0;
            if (points.All(p => p.Map != zoneMap) && ZoneName(points[0].Map) is { } entranceZone && entranceZone != inst.ZoneName)
            {
                Checks.Add($"{inst.Name}: the entrance is in {entranceZone} (checked in the game), not {(string.IsNullOrEmpty(inst.ZoneName) ? "anywhere ForeverDB knows" : inst.ZoneName)}.");
                inst.ZoneName = entranceZone;
            }
        }

        // A battleground isn't a zone to quest in, but its map still has a name (Alterac Valley's quartermasters
        // read "Map 1459" without it).
        if (Table("battlegrounds") is { } bgs)
            foreach (var (_, value) in bgs.IntegerEntries())
            {
                if (value is not LuaTable bg || bg.Long(2L) is not long map || map <= 0) continue;
                if (bg.String(1L) is { Length: > 0 } bgName) ZoneNames.TryAdd((int)map, bgName);
                if (Zones.RemoveAll(z => z.Id == (int)map) > 0)
                    Checks.Add($"Left \"{bg.String(1L)}\" out of the zone list: it's a battleground.");
            }
    }

    /// <summary>
    /// Quests ForeverDB's by-map tables leave out (436, among them every "An Earnest Proposition" and most of Mount
    /// Hyjal's and Azshara's new ones) showed on no zone page. They go where their giver stands, from ForeverDB's spot
    /// or else Forever's spawn data. A quest started by an item stays off zone pages: the item says where it drops.
    /// </summary>
    private void PlaceQuestsByGiver()
    {
        var placed = 0;
        foreach (var q in Quests.Values)
        {
            if (q.Map is not null || string.IsNullOrWhiteSpace(q.Starts)) continue;
            foreach (var token in q.Starts.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (token.Length < 2 || !int.TryParse(token[1..], out var giver)) continue;
                var kind = token[0] switch { 'n' => EntityKind.Npc, 'o' => EntityKind.Object, _ => (EntityKind?)null };
                if (kind is null) continue;
                var spots = kind == EntityKind.Npc ? NpcSpots.GetValueOrDefault(giver) : ObjectSpots.GetValueOrDefault(giver);
                int? map = spots is { Count: > 0 } ? spots[0].Spot.Map : null;
                if (map is null && SpawnPoints(kind.Value, giver) is { Count: > 0 } points) map = points.OrderByDescending(kv => kv.Value.Count).First().Key;
                if (map is not int m || ZoneName(m) is not { } zone) continue;
                q.Map = m;
                q.ZoneName ??= zone;
                QuestsByMap.GetOrAdd(m).Add(q.Id);
                placed++;
                break;
            }
        }
        // The rest (started by an item, or given inside a dungeon by someone with no known spot) go under the zone or
        // dungeon their quest log names (QuestieDB, with the client's area names).
        int byLog = 0, toDungeons = 0;
        var instancesByName = Instances.Values.GroupBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        foreach (var q in Quests.Values)
        {
            if (q.Map is not null || !Verified.Quests.TryGetValue(q.Id, out var v) || v.ZoneName is not { Length: > 0 } logZone) continue;
            if (Zones.FirstOrDefault(z => string.Equals(z.Name, logZone, StringComparison.OrdinalIgnoreCase)) is { Id: > 0 } zone)
            {
                q.Map = zone.Id;
                q.ZoneName ??= zone.Name;
                QuestsByMap.GetOrAdd(zone.Id).Add(q.Id);
                byLog++;
            }
            else if (instancesByName.TryGetValue(logZone, out var inst) || instancesByName.TryGetValue("The " + logZone, out inst))
            {
                if (!inst.Quests.Contains(q.Id)) { inst.Quests.Add(q.Id); toDungeons++; }
                q.ZoneName ??= inst.ZoneName;
            }
        }
        if (placed + byLog + toDungeons > 0)
            Checks.Add($"Quests that were on no zone page: {placed} now in the zone where their giver stands, {byLog} in the zone " +
                       $"their quest log names, {toDungeons} on their dungeon's page.");
    }

    /// <summary>Boss names the client's encounter list spells differently from the NPC.</summary>
    private static readonly Dictionary<string, string> BossNpcNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Kirtonos"] = "Kirtonos the Herald",
        ["Ras Frostwhisperer"] = "Ras Frostwhisper",
    };

    /// <summary>
    /// 31 boss tabs had no NPC behind them (all of City of Dalaran's, the Excavation Site's, Ruins of Lordaeron's,
    /// C'Thun, Kirtonos), so they linked nowhere and the NPCs' pages didn't say they're bosses. They're matched by
    /// name; where several NPCs share it (Mana Elemental), the newest is taken, Forever's own.
    /// </summary>
    private void LinkBossesToNpcs()
    {
        // Candidates: ForeverDB's NPCs and Wowhead Forever's (QuestieDB); among NPCs sharing a name, an elite or boss
        // first, then the newest id (Forever's own).
        var names = NpcNames.Select(kv => (kv.Key, kv.Value))
            .Concat(Verified.Npcs.Where(kv => kv.Value.Name is { Length: > 0 }).Select(kv => (kv.Key, kv.Value.Name!)));
        var byName = names.GroupBy(n => n.Item2, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Select(n => n.Key).Distinct()
                .OrderByDescending(id => Verified.Npcs.GetValueOrDefault(id)?.Rank > 0).ThenByDescending(id => id).First(),
                StringComparer.OrdinalIgnoreCase);
        var linked = 0;
        foreach (var inst in Instances.Values)
        {
            for (var i = 0; i < inst.Bosses.Count; i++)
            {
                var (npc, name, loot) = inst.Bosses[i];
                if (npc > 0 && NpcNames.ContainsKey(npc)) { BossOf.TryAdd(npc, inst.Id); continue; }
                var lookFor = BossNpcNames.GetValueOrDefault(name, name);
                if (!byName.TryGetValue(lookFor, out var id)) continue;
                inst.Bosses[i] = (id, name, loot);
                if (!NpcNames.ContainsKey(id)) NpcNames[id] = Verified.Npcs[id].Name!;
                BossOf.TryAdd(id, inst.Id);
                linked++;
            }
        }
        if (linked > 0) Checks.Add($"{linked} bosses had no NPC behind them; they're linked by name.");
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

    internal readonly VerifiedData Verified = VerifiedData.Instance;

    /// <summary>
    /// Advice per quest, written by people: ForeverDB's notes on special quests (only steps players have seen in
    /// Forever), then All The Things', RestedXP's and DonData's (bundled, see tools/build_advice.py).
    /// </summary>
    public Dictionary<int, List<(string Text, string Source)>> QuestAdvice { get; } = new();

    private void IndexAdvice()
    {
        if (Table("specialQuests")?["chains"] is LuaTable chains)
            foreach (var (_, chainValue) in chains.IntegerEntries())
            {
                if (chainValue is not LuaTable chain || chain["steps"] is not LuaTable steps) continue;
                foreach (var (_, stepValue) in steps.IntegerEntries())
                {
                    if (stepValue is not LuaTable step || step.Long("q") is not long q || step.String("t") is not { Length: > 0 } text) continue;
                    // "seen = false": known only from Season of Discovery, may differ in Forever.
                    if (step["seen"] is false || (step["seen"] is null && chain["seen"] is false)) continue;
                    QuestAdvice.GetOrAdd((int)q).Add((text, "ForeverDB"));
                }
            }
        foreach (var (q, list) in AdviceData.Instance.Quests)
            foreach (var a in list)
                if (!QuestAdvice.GetOrAdd(q).Any(have => have.Text == a.Text)) QuestAdvice[q].Add(a);
    }
    private int NamesFromVerified, GoneButSeen;

    /// <summary>
    /// NPCs the data points at (quest givers, turn-ins, droppers, spawns in Forever) that ForeverDB has no name for,
    /// so they read "NPC 32333": their names from Wowhead Forever by way of QuestieDB. Others aren't added.
    /// </summary>
    private void NameUnnamedNpcs()
    {
        var wanted = new HashSet<int>(SpawnData.Instance.Npcs.Keys);
        foreach (var q in Quests.Values)
            foreach (var token in $"{q.Starts} {q.Ends}".Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (token.Length > 1 && token[0] == 'n' && int.TryParse(token[1..], out var npc)) wanted.Add(npc);
        foreach (var sources in QuestItemSources.Values)
            foreach (var s in sources)
                if (s.Kind == EntityKind.Npc) wanted.Add(s.Id);
        foreach (var id in wanted)
            if (!NpcNames.ContainsKey(id) && Verified.Npcs.TryGetValue(id, out var npc) && npc.Name is { Length: > 0 } name && !Junk.IsJunk(name))
            {
                NpcNames[id] = name;
                NamesFromVerified++;
            }
        if (NamesFromVerified > 0) Checks.Add($"{NamesFromVerified} NPCs had no name in ForeverDB; their names come from Wowhead Forever.");
    }

    /// <summary>
    /// Checks every quest against QuestieDB's Forever data (Wowhead Forever plus play-session traces) and fixes what
    /// disagrees, trusting what players saw in Forever first: the level they completed it at, names Wowhead Forever
    /// gives where ForeverDB only has a guide placeholder ("Toxic Soil (part 9)"), races, and who starts and ends it
    /// when ForeverDB has nobody. Each kind of fix is counted in the import's checks.
    /// </summary>
    private void CheckQuestsAgainstVerified()
    {
        int names = 0, levels = 0, minLevels = 0, givers = 0, enders = 0, sides = 0;
        foreach (var (id, v) in Verified.Quests)
        {
            if (!Quests.TryGetValue(id, out var q)) continue;
            if (v.Name is { Length: > 0 } name && name != q.Title
                && (q.Title is null || PartPlaceholder.IsMatch(q.Title) || !q.TitleFromForever))
            {
                q.Title = name;
                names++;
            }
            if (CheckedQuestNames.TryGetValue(id, out var checkedName) && q.Title != checkedName) { q.Title = checkedName; names++; }
            if (v.Level > 0 && v.Level != q.Level) { q.Level = v.Level; levels++; }
            if (v.RequiredLevel > 0 && v.RequiredLevel != q.MinLevel && v.RequiredLevel <= q.Level) { q.MinLevel = v.RequiredLevel; minLevels++; }
            if (SpawnData.Side(v.Races) is { } side && q.Side?.Trim().ToLowerInvariant() is not ("a" or "h"))
            {
                q.Side = side.ToLowerInvariant();
                sides++;
            }
            if (string.IsNullOrWhiteSpace(q.Starts) && v.Starts is { Length: > 0 }) { q.Starts = v.Starts; givers++; }
            if (string.IsNullOrWhiteSpace(q.Ends) && v.Ends is { Length: > 0 }) { q.Ends = v.Ends; enders++; }
        }
        Checks.Add($"Checked quests against QuestieDB's Forever data (Wowhead Forever and players' sessions): {names} names, " +
                   $"{levels} levels, {minLevels} required levels and {sides} sides fixed; {givers} givers and {enders} turn-ins added; " +
                   $"{GoneButSeen} quests ForeverDB calls gone are kept because players have done them in Forever.");
    }

    /// <summary>Quest names checked by hand on Wowhead Forever (3 Dec 2026) where ForeverDB has another.</summary>
    private static readonly Dictionary<int, string> CheckedQuestNames = new()
    {
        [5226] = "Return to Chillwind Camp",
    };

    private static readonly System.Text.RegularExpressions.Regex PartPlaceholder = new(@"\(part \d+\)\s*$");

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
