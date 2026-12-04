using System.Globalization;
using WowLookup.Core.Lua;

namespace WowLookup.Core.ForeverDb;

/// <summary>Where a fact comes from, shown as a small label so you know how far to trust it.</summary>
internal static class Source
{
    public const string Forever = "Seen in Forever";
    public const string Players = "ForeverDB players";
    public const string DropTables = "Drop Tables players";
    public const string Questie = "QuestieDB";
    public const string Classic = "Classic data";
}

internal sealed record SpotOf(Spot Spot, string Source);

internal sealed class QuestData
{
    public int Id;
    public string? Title;
    /// <summary>The title is what Forever's own quest log showed ForeverDB's players.</summary>
    public bool TitleFromForever;
    public int Level;
    public int MinLevel;
    public string? Side;
    public bool IsNew;
    public string? ZoneName;
    public int? Map;
    public string? ObjectiveText;
    public string? Starts;
    public string? Ends;
    public string? Objectives;
    public string? ObjectivesSource;
    public List<int> NeedsAll = new();
    public List<int> NeedsOne = new();
    public int ExclusiveGroup;
    public int BreadcrumbFor;
    public List<int> ConfirmedPrevious = new();
    public int PlayersSaw;
    public string? Flags;

    /// <summary>The game's class mask (1 Warrior, 2 Paladin, 4 Hunter ...), 0 when any class can do it.</summary>
    public int Classes;
    public string Source = ForeverDb.Source.Classic;
}

internal sealed class InstanceData
{
    public int Id;
    public string Name = string.Empty;
    public string Kind = "dungeon";
    public int Size;
    public int LevelLo, LevelHi;
    public string? ZoneName;
    public List<(int Npc, string Name, string Loot)> Bosses = new();
    public List<string> BossNamesFromClient = new();
    public List<int> Quests = new();

    /// <summary>Set when it isn't open in Forever ("Not in Forever yet").</summary>
    public string? Status;

    /// <summary>Where the entrance is, for instances ForeverDB's gear finder doesn't list.</summary>
    public (int Map, double X, double Y)? Entrance;

    /// <summary>Where you walk in, checked by hand in the game (DonData); the first is the main one.</summary>
    public List<(int Map, double X, double Y)> Entrances = new();
}

/// <summary>How sure we are that a recipe can be made in Forever.</summary>
internal enum RecipeStatus
{
    /// <summary>Nothing suggests otherwise, or players have seen it in Forever.</summary>
    Confirmed,

    /// <summary>A Forever recipe whose item (or a reagent) the game hides until players find it.</summary>
    HiddenUntilFound,

    /// <summary>ForeverDB marks it as a Season of Discovery leftover (or a leftover copy) that Forever hasn't touched.</summary>
    Speculation,

    /// <summary>An item it makes or needs isn't in the Forever client or ForeverDB, and nobody has seen it in Forever.</summary>
    NotConfirmed,
}

internal sealed class RecipeData
{
    public RecipeStatus Status;
    public int Spell;
    public string Name = string.Empty;
    public string Profession = string.Empty;
    public int Skill, Yellow, Green, Grey;
    public int Makes;
    public double MakesCount;
    public List<(int Item, int Count)> Reagents = new();
    public string LearnedFrom = string.Empty;
    public bool IsNew;
    public long TrainerCost;

    // What ForeverDB's site adds about the recipe (ns.recipeInfo).
    public string[] ChangedFromClassic = Array.Empty<string>();
    public List<(int Item, int Count)> ClassicReagents = new();
    public (int Item, int Count)? ClassicMakes;
    public (int Yellow, int Grey)? ClassicColours;
    public string? ClassicProfession;
    public string? Effect, Tools, Station, Drops, QuestText;
    public int DropSources;
    public bool SeenAtForeverTrainer;
    public int ForeverVendors, ClassicVendors;
    public (int Alliance, int Horde)? Trainers;
    public int ReputationFaction;
    public int MerchantsFavor;
    public string[] SpeculationCodes = Array.Empty<string>();
    public bool ItemNotInClient;
    public int RequiresLevel, EffectiveLevel, ItemLevel;

    /// <summary>Signs that it's really in Forever.</summary>
    public List<string> SeenInForever = new();

    /// <summary>Why it may not be in Forever.</summary>
    public List<string> Doubts = new();

    /// <summary>Items it makes or needs that ForeverDB can't name (hidden or missing).</summary>
    public List<int> UnnamedItems = new();
}

internal sealed record VendorEntry(int Npc, long Price, int Stack, bool Limited);
internal sealed record SpecialVendorEntry(string VendorName, int Npc, string Standing, long Price);
internal sealed record ChanceSource(EntityKind Kind, int Id, string? Name, double? Chance, int Corpses, string Source);

/// <summary>
/// Everything read from ForeverDB, indexed so each page can be put together quickly.
/// When several files know the same thing, the most trustworthy wins:
/// what players saw in Forever, then QuestieDB's Forever data, then Classic data.
/// </summary>
internal sealed partial class ForeverDbIndex
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly Dictionary<string, object> _data;

    public readonly Dictionary<int, string> ZoneNames = new();
    public readonly List<(int Id, string Name, int Lo, int Hi, string? Side)> Zones = new();
    public readonly Dictionary<int, string> ItemNames = new();
    public readonly Dictionary<int, string> NpcNames = new();
    public readonly Dictionary<int, string> NpcTitles = new();
    public readonly Dictionary<int, List<SpotOf>> NpcSpots = new();
    public readonly Dictionary<int, string[]> Rares = new();
    public readonly Dictionary<int, int> BossOf = new();                  // npc -> instance
    public readonly Dictionary<int, string> ObjectNames = new();
    public readonly Dictionary<int, List<SpotOf>> ObjectSpots = new();
    public readonly Dictionary<int, QuestData> Quests = new();
    public readonly Dictionary<int, InstanceData> Instances = new();
    public readonly Dictionary<int, (string Name, List<string> Classes, int Level, string Rank, string? Quest, int QuestId)> ClassSpells = new();
    public readonly Dictionary<int, RecipeData> Recipes = new();
    public readonly Dictionary<int, List<VendorEntry>> SoldBy = new();     // item -> vendors
    public readonly Dictionary<int, List<(int Item, long Price, bool Limited)>> Sells = new(); // npc -> items
    public readonly Dictionary<int, int> SoldCount = new();
    public readonly Dictionary<int, List<SpecialVendorEntry>> SpecialVendors = new(); // item -> faction/PvP vendors
    public readonly Dictionary<int, List<ChanceSource>> QuestItemSources = new();
    public readonly Dictionary<int, List<(string Name, double Chance, int Corpses)>> CommunityDrops = new();
    public readonly Dictionary<int, List<string>> Trains = new();          // npc -> "Warrior", "Alchemy"
    public readonly Dictionary<int, List<int>> QuestsByMap = new();
    public readonly Dictionary<int, List<int>> RaresByMap = new();
    public readonly Dictionary<int, Dictionary<int, int>> ExclusiveGroups = new();
    public readonly Dictionary<int, List<int>> DuringQuests = new();
    /// <summary>Items the Forever client itself names (before QuestieDB's names fill the gaps).</summary>
    public readonly HashSet<int> ClientItemIds = new();

    /// <summary>Items whose client name marks them as placeholders or retired ([PH], DEP, OLD ...).</summary>
    public readonly HashSet<int> PlaceholderItems = new() { KnownPlaceholderReagent };

    /// <summary>Items a recipe made in Classic that it no longer makes: item -> recipes.</summary>
    public readonly Dictionary<int, List<int>> ClassicMadeBy = new();

    /// <summary>Items named only by Season of Discovery's data.</summary>
    public readonly HashSet<int> SeasonOfDiscoveryNamedItems = new();

    /// <summary>Items listed on Forever's auction houses when ForeverDB was built.</summary>
    public readonly HashSet<int> AuctionItems = new();

    /// <summary>What the import checked and decided, shown on the Home page so nothing is dropped silently.</summary>
    public readonly List<string> Checks = new();

    public string[] Professions = Array.Empty<string>();
    public string[] RepRanks = Array.Empty<string>();

    public ForeverDbIndex(Dictionary<string, object> data)
    {
        _data = data;
        IndexZones();
        IndexItems();
        IndexGear();
        IndexNpcs();
        IndexObjects();
        IndexInstances();
        DropNotInstances();
        IndexQuests();
        IndexQuestGuide();
        FixQuestSides();
        PlaceQuestsByGiver();
        FillZoneLevels();
        IndexSpells();
        IndexVendors();
        IndexDropSources();
        NameUnnamedNpcs();
        LinkBossesToNpcs();
        IndexAdvice();
        IndexTrainers();
        IndexAuctionHouse();
        ClassifyRecipes();
        FillMissingNames(FallbackNames.Instance);
    }

    public LuaTable? Table(string name) => _data.GetValueOrDefault(name) as LuaTable;

    public string? ZoneName(int map) => ZoneNames.GetValueOrDefault(map);

    public string? ItemFacts(int id) => Table("items")?.String((long)id);

    // ---------------------------------------------------------------- zones

    private void IndexZones()
    {
        var atlas = Table("atlasData");
        if (atlas?.Table("game") is { } game)
        {
            foreach (var (id, value) in game.IntegerEntries())
            {
                if (value is LuaTable t && t[(long)t.ListCount] is string name && name.Length > 0) ZoneNames[(int)id] = name;
            }
        }
        if (atlas?.Table("zones") is { } zones)
        {
            foreach (var z in zones.List().OfType<LuaTable>())
            {
                if (z.Long(1L) is not long id || z.String(2L) is not { Length: > 0 } name) continue;
                ZoneNames[(int)id] = name.Trim();
                Zones.Add(((int)id, name.Trim(), (int)(z.Long(5L) ?? 0), (int)(z.Long(6L) ?? 0), z.String(7L)));
            }
        }

        if (Table("rareByMap") is { } rareByMap)
        {
            foreach (var (map, value) in rareByMap.IntegerEntries())
                RaresByMap[(int)map] = Ids(value as string, ',');
        }
    }

    // ---------------------------------------------------------------- items

    private void IndexItems()
    {
        Professions = Table("professions")?.List().Select(o => o as string ?? string.Empty).ToArray() ?? Array.Empty<string>();
        RepRanks = Table("repRanks")?.List().Select(o => o as string ?? string.Empty).ToArray() ?? Array.Empty<string>();

        AddNames(ItemNames, Table("qfItems"));
        AddNames(ItemNames, Table("dgItems"), split: true);
        AddNames(ItemNames, Table("searchItemNames"));
        AddNames(ItemNames, Table("names"));
        AddNames(ItemNames, Table("soldNames"));
        ClientItemIds.UnionWith(ItemNames.Keys);
        foreach (var id in ItemNames.Where(kv => Junk.IsJunk(kv.Value)).Select(kv => kv.Key).ToList())
        {
            ItemNames.Remove(id);
            PlaceholderItems.Add(id);
        }
    }

    // ---------------------------------------------------------------- NPCs and objects

    private void IndexNpcs()
    {
        AddNames(NpcNames, Table("qfNpcNames"));
        if (Table("qfNpcSpots") is { } spots)
        {
            foreach (var (id, value) in spots.IntegerEntries())
                AddSpots(NpcSpots, (int)id, value as string, Source.Forever);
        }

        // Vendors and trainers: {name, title, map, x, y, side, seen in Forever}
        if (Table("npcs") is { } vendors)
        {
            foreach (var (id, value) in vendors.IntegerEntries())
            {
                if (value is not LuaTable v) continue;
                if (v.String(1L) is { Length: > 0 } name) NpcNames.TryAdd((int)id, name);
                if (v.String(2L) is { Length: > 0 } title) NpcTitles[(int)id] = title;
                if (v.Long(3L) is long map and > 0 && !NpcSpots.ContainsKey((int)id))
                {
                    var spot = new Spot((int)map, v.Double(4L) ?? 0, v.Double(5L) ?? 0);
                    NpcSpots[(int)id] = new List<SpotOf> { new(spot, v.Long(7L) == 1 ? Source.Forever : Source.Classic) };
                }
            }
        }

        // Rares: "name|lvLo|lvHi|lvSrc|rank|rankSrc|type|respawnLo|respawnHi|look|poolLimit|flags|spawns|seenSpots|seenInfo|loot|inst"
        if (Table("rareRows") is { } rareRows)
        {
            foreach (var (id, value) in rareRows.IntegerEntries())
            {
                if (value is not string row) continue;
                var f = row.Split('|');
                Rares[(int)id] = f;
                if (f[0].Length > 0) NpcNames.TryAdd((int)id, f[0]);
                if (!NpcSpots.ContainsKey((int)id))
                {
                    var list = new List<SpotOf>();
                    list.AddRange(ParseMapPoints(At(f, 13), Source.Forever));
                    list.AddRange(ParseMapPoints(At(f, 12), Source.Classic));
                    if (list.Count > 0) NpcSpots[(int)id] = list;
                }
            }
        }

        AddNameAndSpots(NpcNames, NpcSpots, Table("qqNpc"), Source.Questie);
        AddNameAndSpots(NpcNames, NpcSpots, Table("qcNpc"), Source.Classic);
        foreach (var id in NpcNames.Where(kv => Junk.IsJunk(kv.Value)).Select(kv => kv.Key).ToList()) NpcNames.Remove(id);
    }

    private void IndexObjects()
    {
        AddNameAndSpots(ObjectNames, ObjectSpots, Table("qqObj"), Source.Questie);
        AddNameAndSpots(ObjectNames, ObjectSpots, Table("qcObj"), Source.Classic);
        foreach (var id in ObjectNames.Where(kv => Junk.IsJunk(kv.Value)).Select(kv => kv.Key).ToList()) ObjectNames.Remove(id);
    }

    // ---------------------------------------------------------------- dungeons and raids

    private void IndexInstances()
    {
        if (Table("dungeons") is { } dungeons)
        {
            foreach (var (id, value) in dungeons.IntegerEntries())
            {
                if (value is not LuaTable d || d.String("n") is not { Length: > 0 } name) continue;
                var inst = GetInstance((int)id);
                inst.Name = name.Trim();
                inst.Kind = d.String("kind") ?? "dungeon";
                inst.Size = (int)(d.Long("size") ?? 0);
                var lv = (d.String("lv") ?? string.Empty).Split(':');
                if (lv.Length >= 2) { inst.LevelLo = ParseInt(lv[0]); inst.LevelHi = ParseInt(lv[1]); }
                inst.ZoneName = d.String("zone");
                // boss = "order:encounter:name|..."
                foreach (var b in (d.String("boss") ?? string.Empty).Split('|', StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = b.Split(':', 3);
                    if (parts.Length == 3 && parts[2].Length > 0) inst.BossNamesFromClient.Add(parts[2]);
                }
                inst.Quests.AddRange(Ids(d.String("q"), ' '));
            }
        }

        // The loot browser: {id, name, kind, lv, zone, bosses = {{npc, name, loot}, ...}}
        if (Table("lootDB")?.Table("inst") is { } lootInstances)
        {
            foreach (var t in lootInstances.List().OfType<LuaTable>())
            {
                if (t.Long("id") is not long id) continue;
                var inst = GetInstance((int)id);
                if (inst.Name.Length == 0) inst.Name = t.String("name") ?? string.Empty;
                if (inst.ZoneName is null && t.Long("zone") is long zoneMap) inst.ZoneName = ZoneName((int)zoneMap);
                if (inst.LevelLo == 0 && t.String("lv") is { } lv)
                {
                    var parts = lv.Split('-');
                    inst.LevelLo = ParseInt(parts[0]);
                    inst.LevelHi = parts.Length > 1 ? ParseInt(parts[1]) : inst.LevelLo;
                }
                if (t.String("kind") is { } kind && inst.Kind.Length == 0) inst.Kind = kind;
                if (t.Table("bosses") is not { } bosses) continue;
                foreach (var b in bosses.List().OfType<LuaTable>())
                {
                    var npc = (int)(b.Long("npc") ?? 0);
                    var bossName = b.String("name") ?? (npc > 0 ? NpcNames.GetValueOrDefault(npc) : null) ?? "Unknown boss";
                    inst.Bosses.Add((npc, bossName, b.String("loot") ?? string.Empty));
                    if (npc > 0)
                    {
                        BossOf.TryAdd(npc, (int)id);
                        NpcNames.TryAdd(npc, bossName);
                    }
                }
            }
        }

        foreach (var id in Instances.Where(kv => kv.Value.Name.Length == 0).Select(kv => kv.Key).ToList()) Instances.Remove(id);

        // An encounter named after the instance itself (Season of Discovery's "The Molten Core") isn't a boss.
        foreach (var inst in Instances.Values)
        {
            bool IsInstance(string name) => string.Equals(name, inst.Name, StringComparison.OrdinalIgnoreCase)
                                            || string.Equals(name, "The " + inst.Name, StringComparison.OrdinalIgnoreCase);
            if (inst.BossNamesFromClient.RemoveAll(IsInstance) + inst.Bosses.RemoveAll(b => IsInstance(b.Name)) > 0)
                Checks.Add($"{inst.Name}: left out the encounter named after the instance; it isn't a boss.");
        }
    }

    private InstanceData GetInstance(int id) =>
        Instances.TryGetValue(id, out var inst) ? inst : Instances[id] = new InstanceData { Id = id, Kind = string.Empty };

    // ---------------------------------------------------------------- quests

    private QuestData GetQuest(int id) => Quests.TryGetValue(id, out var q) ? q : Quests[id] = new QuestData { Id = id };

    private void IndexQuests()
    {
        // 1. WoW Forever's own data:
        // "title|level|min level|objective text|starts|ends|players who saw it|new|confirmed previous|lowest level|side|offered at|classes|earlier|offered nothing"
        foreach (var (id, f) in Rows(Table("qfQuests")))
        {
            var q = GetQuest(id);
            q.Title ??= NonEmpty(f, 0);
            q.TitleFromForever = q.Title is not null;
            if (q.Level == 0) q.Level = ParseInt(At(f, 1));
            if (q.MinLevel == 0) q.MinLevel = ParseInt(At(f, 2));
            q.ObjectiveText ??= NonEmpty(f, 3);
            q.Starts ??= NonEmpty(f, 4);
            q.Ends ??= NonEmpty(f, 5);
            q.PlayersSaw = ParseInt(At(f, 6));
            q.IsNew |= At(f, 7) == "1";
            q.ConfirmedPrevious.AddRange(Ids(NonEmpty(f, 8), ' ').Where(p => p > 0));
            q.Side ??= NonEmpty(f, 10);
            if (q.Classes == 0) q.Classes = ParseInt(At(f, 12));
            q.Source = Source.Forever;
        }

        // 2. QuestieDB's Forever data: "title|level|min level|races|starts|ends|objectives|layer|classes|overrides|side"
        foreach (var (id, f) in Rows(Table("qqQuests")))
        {
            var known = Quests.ContainsKey(id);
            var q = GetQuest(id);
            q.Title ??= NonEmpty(f, 0);
            if (q.Level == 0) q.Level = ParseInt(At(f, 1));
            if (q.MinLevel == 0) q.MinLevel = ParseInt(At(f, 2));
            q.Starts ??= NonEmpty(f, 4);
            q.Ends ??= NonEmpty(f, 5);
            if (q.Objectives is null && NonEmpty(f, 6) is { } objectives) { q.Objectives = objectives; q.ObjectivesSource = Source.Questie; }
            q.IsNew |= At(f, 7).StartsWith('n');
            q.Side ??= NonEmpty(f, 10);
            if (q.Classes == 0) q.Classes = ParseInt(At(f, 8));
            if (!known) q.Source = Source.Questie;
        }

        // 3. Classic data: "title|level|min level|side|classes|races|needs all|needs one of|exclusive group|starts|ends|objectives|skill|flags|reputation|breadcrumb for"
        var gone = Table("qcGone");
        foreach (var (id, f) in Rows(Table("qcQuests")))
        {
            var known = Quests.ContainsKey(id);
            // ForeverDB calls these Classic quests gone from Forever; players' traces show many still are (Sweet Amber...).
            if (gone?[(long)id] is not null && !known)
            {
                if (!(Verified.Quests.TryGetValue(id, out var seen) && seen.Seen)) continue;
                GoneButSeen++;
            }
            var q = GetQuest(id);
            q.Title ??= NonEmpty(f, 0);
            if (q.Level == 0) q.Level = ParseInt(At(f, 1));
            if (q.MinLevel == 0) q.MinLevel = ParseInt(At(f, 2));
            q.Side ??= NonEmpty(f, 3);
            if (q.Classes == 0) q.Classes = ParseInt(At(f, 4));
            q.NeedsAll.AddRange(Ids(NonEmpty(f, 6), ' ').Where(p => p > 0));
            q.NeedsOne.AddRange(Ids(NonEmpty(f, 7), ' ').Where(p => p > 0));
            q.ExclusiveGroup = ParseInt(At(f, 8));
            q.Starts ??= NonEmpty(f, 9);
            q.Ends ??= NonEmpty(f, 10);
            if (q.Objectives is null && NonEmpty(f, 11) is { } objectives) { q.Objectives = objectives; q.ObjectivesSource = Source.Classic; }
            q.Flags ??= NonEmpty(f, 13);
            q.BreadcrumbFor = ParseInt(At(f, 15));
        }

        // 4. New quests players found: {id, title, level, zone, map, x, y, giver}
        if (Table("newQuests") is { } newQuests)
        {
            foreach (var entry in newQuests.List().OfType<LuaTable>())
            {
                if (entry.Long(1L) is not long id) continue;
                var q = GetQuest((int)id);
                q.Title ??= entry.String(2L);
                if (q.Level == 0) q.Level = (int)(entry.Long(3L) ?? 0);
                q.IsNew = true;
                if (entry.String(4L) is { Length: > 0 } zone) q.ZoneName ??= zone;
            }
        }

        CheckQuestsAgainstVerified();

        // Where each quest starts: Forever's map first, then QuestieDB's, then Classic's.
        foreach (var byMap in new[] { Table("qfByMap"), Table("qqByMap"), Table("qcByMap") })
        {
            if (byMap is null) continue;
            foreach (var (map, value) in byMap.IntegerEntries())
            {
                foreach (var id in Ids(value as string, ' '))
                {
                    if (!Quests.TryGetValue(id, out var q) || q.Map is not null) continue;
                    q.Map = (int)map;
                    q.ZoneName ??= ZoneName((int)map);
                }
            }
        }

        foreach (var id in Quests.Where(kv => string.IsNullOrWhiteSpace(kv.Value.Title) || Junk.IsJunk(kv.Value.Title)).Select(kv => kv.Key).ToList())
            Quests.Remove(id);
        foreach (var q in Quests.Values)
        {
            if (q.Map is int map) QuestsByMap.GetOrAdd(map).Add(q.Id);
        }

        // [exclusive group] = "quest quest ...": you can only do one of them.
        if (Table("qcExcl") is { } excl)
        {
            foreach (var (group, value) in excl.IntegerEntries())
            {
                var members = new Dictionary<int, int>();
                foreach (var id in Ids(value as string, ' ')) members[id] = id;
                ExclusiveGroups[(int)group] = members;
            }
        }

        // [quest] = "helper[:item] ...": quests you can only do while this one is in your log.
        if (Table("qcDuring") is { } during)
        {
            foreach (var (id, value) in during.IntegerEntries())
            {
                var helpers = (value as string ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Select(h => ParseInt(h.Split(':')[0])).Where(h => h > 0).ToList();
                if (helpers.Count > 0) DuringQuests[(int)id] = helpers;
            }
        }
    }

    // ---------------------------------------------------------------- spells and recipes

    private void IndexSpells()
    {
        // Class spells: [CLASS] = {{level, name, rank, spell, races, faction, quest title, quest id, classic}, ...}
        if (Table("classSpells") is { } classSpells)
        {
            foreach (var (classKey, value) in classSpells.Entries)
            {
                if (classKey is not string className || value is not LuaTable list) continue;
                var classLabel = ClassName(className);
                foreach (var row in list.List().OfType<LuaTable>())
                {
                    if (row.Long(4L) is not long spellId || row.String(2L) is not { Length: > 0 } name || Junk.IsJunk(name)) continue;
                    if (ClassSpells.TryGetValue((int)spellId, out var existing))
                    {
                        if (!existing.Classes.Contains(classLabel)) existing.Classes.Add(classLabel);
                        continue;
                    }
                    var quest = row.String(7L);
                    ClassSpells[(int)spellId] = (name, new List<string> { classLabel }, (int)(row.Long(1L) ?? 0),
                        row.String(3L) ?? string.Empty, string.IsNullOrEmpty(quest) ? null : quest, (int)(row.Long(8L) ?? 0));
                }
            }
        }

        // Recipes: [profession] = {{spell, name, skill, yellow, green, grey, makes item, how many, reagents, learned from, camp tier, new, classic skill, fewest, most}, ...}
        var info = Table("recipeInfo");
        if (Table("recipes") is { } recipes)
        {
            foreach (var (professionKey, value) in recipes.Entries)
            {
                if (professionKey is not string profession || value is not LuaTable list) continue;
                foreach (var row in list.List().OfType<LuaTable>())
                {
                    if (row.Long(1L) is not long spell || row.String(2L) is not { Length: > 0 } name || Junk.IsJunk(name)) continue;
                    if (ClassSpells.ContainsKey((int)spell) || Recipes.ContainsKey((int)spell)) continue;
                    var recipe = new RecipeData
                    {
                        Spell = (int)spell,
                        Name = name,
                        Profession = profession,
                        Skill = (int)(row.Long(3L) ?? 0),
                        Yellow = (int)(row.Long(4L) ?? 0),
                        Green = (int)(row.Long(5L) ?? 0),
                        Grey = (int)(row.Long(6L) ?? 0),
                        Makes = (int)(row.Long(7L) ?? 0),
                        MakesCount = row.Double(8L) ?? 1,
                        LearnedFrom = row.String(10L) ?? string.Empty,
                        IsNew = row.Long(12L) == 1,
                    };
                    foreach (var part in (row.String(9L) ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries))
                    {
                        var p = part.Split(':');
                        if (p.Length == 2 && ParseInt(p[0]) > 0) recipe.Reagents.Add((ParseInt(p[0]), ParseInt(p[1])));
                    }

                    if (info?.Table(spell) is { } x) ReadRecipeInfo(recipe, x);
                    Recipes[(int)spell] = recipe;
                }
            }
        }
    }

    private static void ReadRecipeInfo(RecipeData recipe, LuaTable x)
    {
        static List<(int, int)> Pairs(string? text)
        {
            var list = new List<(int, int)>();
            foreach (var part in (text ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = part.Split(':');
                if (p.Length == 2 && ParseInt(p[0]) > 0) list.Add((ParseInt(p[0]), ParseInt(p[1])));
            }
            return list;
        }
        static string? Text(LuaTable t, string key) => t.String(key) is { Length: > 0 } v ? v.Trim() : null;

        recipe.TrainerCost = x.Long("tc") ?? 0;
        recipe.ChangedFromClassic = (x.String("c") ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries);
        recipe.ClassicReagents = Pairs(x.String("w"));
        if (x.Table("wm") is { } wm && wm.Long(1L) is > 0 and var classicItem) recipe.ClassicMakes = ((int)classicItem, (int)(wm.Long(2L) ?? 1));
        if (x.Table("ws") is { } ws) recipe.ClassicColours = ((int)(ws.Long(1L) ?? 0), (int)(ws.Long(2L) ?? 0));
        recipe.ClassicProfession = Text(x, "wp");
        recipe.Effect = Text(x, "fx");
        recipe.Tools = Text(x, "t");
        recipe.Station = Text(x, "fo");
        recipe.Drops = Text(x, "dr");
        recipe.DropSources = (int)(x.Long("dn") ?? 0);
        recipe.QuestText = Text(x, "q");
        recipe.SeenAtForeverTrainer = x.Long("tf") == 1;
        recipe.ForeverVendors = (int)(x.Long("vf") ?? 0);
        recipe.ClassicVendors = (int)(x.Long("v") ?? 0);
        if (x.Table("tn") is { } tn) recipe.Trainers = ((int)(tn.Long(1L) ?? 0), (int)(tn.Long(2L) ?? 0));
        recipe.ReputationFaction = (int)(x.Long("rp") ?? 0);
        recipe.MerchantsFavor = (int)(x.Long("fav") ?? 0);
        recipe.SpeculationCodes = (x.String("sp") ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries);
        recipe.ItemNotInClient = x.Long("mi") == 1;
        recipe.RequiresLevel = (int)(x.Long("rl") ?? 0);
        recipe.EffectiveLevel = (int)(x.Long("el") ?? 0);
        recipe.ItemLevel = (int)(x.Long("il") ?? 0);
    }

    private void IndexAuctionHouse()
    {
        // ns.ahMarket.regions[eu|us].items = ";item,price,houses,units;..." (Blizzard's Forever auction houses)
        if (Table("ahMarket")?.Table("regions") is not { } regions) return;
        foreach (var (_, value) in regions.Entries)
        {
            if (value is not LuaTable region) continue;
            foreach (var entry in (region.String("items") ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var comma = entry.IndexOf(',');
                if (ParseInt(comma > 0 ? entry[..comma] : entry) is > 0 and var item) AuctionItems.Add(item);
            }
        }
    }

    /// <summary>
    /// ForeverDB lists every recipe in the Forever client's tables, which still hold Classic's unfinished
    /// recipes and Season of Discovery's. ForeverDB flags doubtful ones itself (its "Speculation"), and some
    /// Season of Discovery recipes really are in Forever (Invoker's Mantle sells on its auction houses), so
    /// nothing is guessed from spell numbers: each recipe is judged on what's known about it, and its page says why.
    /// </summary>
    private void ClassifyRecipes()
    {
        var placeholders = new List<string>();
        foreach (var (spell, recipe) in Recipes.ToList())
        {
            // A recipe that makes or needs a developer placeholder can't be made by anyone.
            if (PlaceholderItems.Contains(recipe.Makes) || recipe.Reagents.Any(r => PlaceholderItems.Contains(r.Item)))
            {
                placeholders.Add($"{recipe.Name} ({recipe.Profession})");
                Recipes.Remove(spell);
                continue;
            }

            // Signs that it's really in Forever.
            if (recipe.SeenAtForeverTrainer) recipe.SeenInForever.Add("Players saw it at a Forever trainer");
            if (recipe.ForeverVendors > 0)
                recipe.SeenInForever.Add(recipe.ForeverVendors == 1 ? "Players saw a vendor sell it in Forever" : $"Players saw {recipe.ForeverVendors} vendors sell it in Forever");
            if (recipe.MerchantsFavor > 0) recipe.SeenInForever.Add("It's bought with Merchant's Favor, which only Forever has");
            var recipeItem = recipe.LearnedFrom.StartsWith('i') ? ParseInt(recipe.LearnedFrom[1..]) : 0;
            if (recipeItem > 0 && CommunityDrops.ContainsKey(recipeItem)) recipe.SeenInForever.Add("Players have looted the recipe in Forever");
            if (recipe.Makes > 0 && AuctionItems.Contains(recipe.Makes)) recipe.SeenInForever.Add("What it makes sells on Forever's auction houses");
            else if (recipeItem > 0 && AuctionItems.Contains(recipeItem)) recipe.SeenInForever.Add("The recipe sells on Forever's auction houses");

            if (recipe.Makes > 0 && !ClientItemIds.Contains(recipe.Makes)) recipe.UnnamedItems.Add(recipe.Makes);
            recipe.UnnamedItems.AddRange(recipe.Reagents.Select(r => r.Item).Where(i => !ClientItemIds.Contains(i)));
            var forever = recipe.IsNew || spell >= ForeverFirstSpell;

            foreach (var code in recipe.SpeculationCodes)
            {
                recipe.Doubts.Add(code switch
                {
                    "sod" => "It's a Season of Discovery recipe that's still in the game files but that Forever hasn't touched",
                    "dup" => "It's a leftover copy: another recipe has the same name, and this one can't be learned anywhere known",
                    "event" => "Its items came from the beta send-off event, which Blizzard said almost certainly won't be in Forever",
                    "old" => "The game names it as retired (OLD or Deprecated), so it's probably not in the game",
                    _ => "ForeverDB marks it as speculation",
                });
            }
            // ForeverDB's "mi": an item the recipe makes, needs or is learned from isn't in the Forever client yet.
            if (recipe.ItemNotInClient) recipe.Doubts.Add("An item it makes or needs isn't in the Forever client yet");

            // For a new Forever recipe that's expected: Forever only sends new items to the game once players find them.
            if (forever && recipe.SpeculationCodes.Length == 0 && recipe.ItemNotInClient) recipe.Doubts.Clear();

            if (recipe.ClassicMakes is { } classicMakes && classicMakes.Item != recipe.Makes)
                ClassicMadeBy.GetOrAdd(classicMakes.Item).Add(spell);

            // ForeverDB's own Season of Discovery verdict reads as "probably not"; a missing item alone only as "not confirmed"
            // (Forever's guides list some of those, like Enchanted Mushroom, with the missing items "undiscovered").
            if (recipe.Doubts.Count > 0)
                recipe.Status = recipe.SeenInForever.Count > 0 ? RecipeStatus.Confirmed
                    : recipe.SpeculationCodes.Length > 0 ? RecipeStatus.Speculation : RecipeStatus.NotConfirmed;
            else if (recipe.UnnamedItems.Count > 0 && forever)
                recipe.Status = RecipeStatus.HiddenUntilFound;
            else if (recipe.UnnamedItems.Count > 0 && recipe.SeenInForever.Count == 0)
            {
                recipe.Status = RecipeStatus.NotConfirmed;
                recipe.Doubts.Add(recipe.UnnamedItems.Contains(recipe.Makes)
                    ? "ForeverDB has no name for the item it makes, and nobody has seen that item in Forever"
                    : "ForeverDB has no name for one of its reagents, and nobody has seen that reagent in Forever");
            }
        }

        if (placeholders.Count > 0)
            Checks.Add($"Left out {placeholders.Count} recipe(s) that make or need a developer placeholder item: {string.Join(", ", placeholders)}.");
        var counts = Recipes.Values.GroupBy(r => r.Status).ToDictionary(g => g.Key, g => g.Count());
        Checks.Add($"Recipes: {counts.GetValueOrDefault(RecipeStatus.Confirmed)} with nothing against them, "
            + $"{counts.GetValueOrDefault(RecipeStatus.HiddenUntilFound)} new ones the game hides part of until players find it, "
            + $"{counts.GetValueOrDefault(RecipeStatus.Speculation)} Season of Discovery leftovers ForeverDB says Forever hasn't touched, and "
            + $"{counts.GetValueOrDefault(RecipeStatus.NotConfirmed)} not confirmed in Forever. Each recipe's page says why.");
    }

    /// <summary>
    /// Crystal Infused Bandage's reagent, "[PH] Silithus PvP Dust [DEP]" in the Classic Era client
    /// (guildorder.com's First Aid list, built from client build 69547). ForeverDB doesn't name it.
    /// </summary>
    private const int KnownPlaceholderReagent = 23567;

    /// <summary>Spell numbers from here on were added for Forever.</summary>
    private const long ForeverFirstSpell = 1_227_000;

    // ---------------------------------------------------------------- vendors

    private void IndexVendors()
    {
        // [item] = {npc, price (copper), stack, limited supply, npc, price, ...}
        if (Table("sold") is { } sold)
        {
            foreach (var (item, value) in sold.IntegerEntries())
            {
                if (value is not LuaTable t) continue;
                var list = new List<VendorEntry>();
                for (var i = 1; i + 3 <= t.ListCount; i += 4)
                {
                    var npc = (int)(t.Long((long)i) ?? 0);
                    if (npc <= 0) continue;
                    var entry = new VendorEntry(npc, t.Long((long)i + 1) ?? 0, (int)(t.Long((long)i + 2) ?? 1), (t.Long((long)i + 3) ?? 0) > 0);
                    list.Add(entry);
                    Sells.GetOrAdd(npc).Add(((int)item, entry.Price, entry.Limited));
                }
                if (list.Count > 0) SoldBy[(int)item] = list;
            }
        }
        if (Table("soldCount") is { } counts)
        {
            foreach (var (item, value) in counts.IntegerEntries())
                if (value is long n) SoldCount[(int)item] = (int)n;
        }

        // Faction and PvP vendors: {kind, name, npc, faction, side, items = "item:standing:copper[:h]"}
        var standing = Table("lootDB")?.Table("standing");
        if (Table("lootDB")?.Table("vend") is { } vend)
        {
            foreach (var v in vend.List().OfType<LuaTable>())
            {
                var vendorName = v.String("name") ?? "Vendor";
                var npc = (int)(v.Long("npc") ?? 0);
                foreach (var part in (v.String("items") ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = part.Split(':');
                    var item = ParseInt(At(p, 0));
                    if (item <= 0) continue;
                    var s = At(p, 1);
                    var standingText = s.StartsWith('r') ? $"PvP rank {s[1..]}" : standing?.String((long)ParseInt(s)) ?? string.Empty;
                    SpecialVendors.GetOrAdd(item).Add(new SpecialVendorEntry(vendorName, npc, standingText, ParseLong(At(p, 2))));
                }
            }
        }
    }

    // ---------------------------------------------------------------- drop sources for quest items and community counts

    private bool HasQuestItemSource(int item, EntityKind kind, int id) =>
        QuestItemSources.TryGetValue(item, out var list) && list.Any(s => s.Kind == kind && s.Id == id);

    private void IndexDropSources()
    {
        // Measured by ForeverDB players: [item] = "n<creature>:<chance in hundredths of a percent>:<corpses>;..."
        if (Table("qrItem") is { } qr)
        {
            foreach (var (item, value) in qr.IntegerEntries())
            {
                foreach (var part in (value as string ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = part.Split(':');
                    if (p.Length < 2 || p[0].Length < 2) continue;
                    var kind = p[0][0] == 'o' ? EntityKind.Object : EntityKind.Npc;
                    QuestItemSources.GetOrAdd((int)item).Add(new ChanceSource(kind, ParseInt(p[0][1..]), null,
                        ParseInt(p[1]) / 100.0, ParseInt(At(p, 2)), Source.Players));
                }
            }
        }

        // Classic quest-item sources: "n<creature>:<drop %> o<object>:<%> ..."
        if (Table("qcItem") is { } qc)
        {
            // Every source is kept, not only the item's first list: players measured Decrepit and Cursed Darkhounds
            // for Darkhound Blood, and Classic's Ravenous Darkhound still drops it.
            foreach (var (item, value) in qc.IntegerEntries())
            {
                var parts = (value as string ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                // A long Classic list is the game's shared loot table (cloth, water): players' counts are better.
                if (parts.Length > 8 && QuestItemSources.ContainsKey((int)item)) continue;
                foreach (var part in parts)
                {
                    var p = part.Split(':');
                    if (p[0].Length < 2) continue;
                    var kind = p[0][0] == 'o' ? EntityKind.Object : EntityKind.Npc;
                    var sourceId = ParseInt(p[0][1..]);
                    if (HasQuestItemSource((int)item, kind, sourceId)) continue;
                    double? chance = p.Length > 1 && double.TryParse(p[1], NumberStyles.Float, Inv, out var c) ? c : null;
                    QuestItemSources.GetOrAdd((int)item).Add(new ChanceSource(kind, sourceId, null, chance, 0, Source.Classic));
                }
            }
        }

        // QuestieDB, no chances: "n<creature> o<object> ..."
        if (Table("qqItem") is { } qq)
        {
            foreach (var (item, value) in qq.IntegerEntries())
            {
                foreach (var part in (value as string ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (part.Length < 2) continue;
                    var kind = part[0] == 'o' ? EntityKind.Object : EntityKind.Npc;
                    if (HasQuestItemSource((int)item, kind, ParseInt(part[1..]))) continue;
                    QuestItemSources.GetOrAdd((int)item).Add(new ChanceSource(kind, ParseInt(part[1..]), null, null, 0, Source.Questie));
                }
            }
        }

        // Today's QuestieDB (Wowhead Forever): droppers ForeverDB's copy doesn't list yet.
        foreach (var (item, npcs) in Verified.QuestItemDroppers)
            foreach (var npc in npcs)
                if (!HasQuestItemSource(item, EntityKind.Npc, npc))
                    QuestItemSources.GetOrAdd(item).Add(new ChanceSource(EntityKind.Npc, npc, null, null, 0, Source.Questie));

        // Other players' counts: [item] = "creature~chance (hundredths of a percent)~corpses;..."
        if (Table("lcItem") is { } lc)
        {
            foreach (var (item, value) in lc.IntegerEntries())
            {
                foreach (var part in (value as string ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = part.Split('~');
                    if (p.Length < 3 || p[0].Length == 0) continue;
                    CommunityDrops.GetOrAdd((int)item).Add((p[0], ParseInt(p[1]) / 100.0, ParseInt(p[2])));
                }
            }
        }
    }

    private void IndexTrainers()
    {
        if (Table("classTrainers") is { } classTrainers)
        {
            foreach (var (key, value) in classTrainers.Entries)
            {
                if (key is not string className || value is not LuaTable list) continue;
                foreach (var npc in list.List().OfType<long>()) Trains.GetOrAdd((int)npc).Add(ClassName(className));
            }
        }
        if (Table("profTrainers") is { } profTrainers)
        {
            foreach (var (key, value) in profTrainers.Entries)
            {
                if (key is not string profession || value is not LuaTable list) continue;
                foreach (var npc in list.List().OfType<long>()) Trains.GetOrAdd((int)npc).Add(profession);
            }
        }
    }

    // ---------------------------------------------------------------- names ForeverDB leaves out

    /// <summary>
    /// ForeverDB refers to many items, NPCs and objects it doesn't name, because its addon asks the game.
    /// Those get their name from QuestieDB so pages can show and link them. Only referenced ones are added,
    /// so Classic-only things that aren't in Forever don't appear in search.
    /// </summary>
    private void FillMissingNames(FallbackNames fallback)
    {
        var items = new HashSet<int>();
        var npcs = new HashSet<int>();
        var objects = new HashSet<int>();

        void AddRefs(string? codes)
        {
            if (string.IsNullOrWhiteSpace(codes)) return;
            foreach (var code in codes.Split(new[] { ' ', ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                if (code.Length < 2) continue;
                var id = ParseInt(code[1..].Split(':')[0]);
                if (id <= 0) continue;
                switch (code[0])
                {
                    case 'n': case 'c': npcs.Add(id); break;
                    case 'o': objects.Add(id); break;
                    case 'i': items.Add(id); break;
                }
            }
        }

        foreach (var inst in Instances.Values)
        {
            foreach (var (npc, _, loot) in inst.Bosses)
            {
                if (npc > 0) npcs.Add(npc);
                foreach (var entry in loot.Split(';', StringSplitOptions.RemoveEmptyEntries))
                    if (ParseInt(entry.Split(':')[0]) is > 0 and var item) items.Add(item);
            }
        }
        foreach (var rare in Rares.Values)
        {
            foreach (var entry in At(rare, 15).Split('~', StringSplitOptions.RemoveEmptyEntries))
                if (ParseInt(entry.Split(',')[0]) is > 0 and var item) items.Add(item);
        }
        foreach (var r in Recipes.Values)
        {
            if (r.Makes > 0) items.Add(r.Makes);
            foreach (var (item, _) in r.Reagents) items.Add(item);
            if (r.LearnedFrom.StartsWith('i') && ParseInt(r.LearnedFrom[1..]) is > 0 and var recipeItem) items.Add(recipeItem);
            if (r.ClassicMakes is { } classicMakes) items.Add(classicMakes.Item);
            foreach (var (item, _) in r.ClassicReagents) items.Add(item);
        }
        foreach (var (item, vendors) in SoldBy)
        {
            items.Add(item);
            foreach (var v in vendors) npcs.Add(v.Npc);
        }
        foreach (var (item, vendors) in SpecialVendors)
        {
            items.Add(item);
            foreach (var v in vendors.Where(v => v.Npc > 0)) npcs.Add(v.Npc);
        }
        foreach (var (item, sources) in QuestItemSources)
        {
            items.Add(item);
            foreach (var s in sources) (s.Kind == EntityKind.Object ? objects : npcs).Add(s.Id);
        }
        foreach (var q in Quests.Values)
        {
            AddRefs(q.Starts);
            AddRefs(q.Ends);
            AddRefs(q.Objectives);
        }
        if (Table("items") is { } facts)
        {
            foreach (var (item, _) in facts.IntegerEntries()) if (item is > 0 and <= int.MaxValue) items.Add((int)item);
        }
        npcs.UnionWith(Trains.Keys);
        items.UnionWith(RewardedBy.Keys);
        items.UnionWith(GearItems.Keys);

        // The Forever client's own names (its ItemSparse table) before QuestieDB's, which are often Classic's.
        Fill(ItemNames, items, GameIcons.Instance.ClientNames);
        Fill(ItemNames, items, fallback.Items);
        Fill(NpcNames, npcs, fallback.Npcs);
        Fill(ObjectNames, objects, fallback.Objects);
        Fill(NpcNames, npcs, GameIcons.Instance.NpcNames);
        Fill(ObjectNames, objects, GameIcons.Instance.ObjectNames);

        // Drop sources ForeverDB names without a number (its item facts and the Drop Tables data):
        // when exactly one creature or object in QuestieDB has the name, that's the one.
        var sourceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Table("items") is { } itemFacts)
        {
            foreach (var (_, value) in itemFacts.IntegerEntries())
            {
                foreach (var fact in (value as string ?? string.Empty).Split('|'))
                    if (fact.Length > 1 && fact[0] == 'd' && fact[1..].Split('~')[0] is { Length: > 0 } source) sourceNames.Add(source);
            }
        }
        foreach (var drops in CommunityDrops.Values) foreach (var (source, _, _) in drops) sourceNames.Add(source);
        var known = new HashSet<string>(NpcNames.Values.Concat(ObjectNames.Values), StringComparer.OrdinalIgnoreCase);
        var byName = new Dictionary<string, List<(bool IsObject, int Id)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, name) in fallback.Npcs) byName.GetOrAdd(name).Add((false, id));
        foreach (var (id, name) in fallback.Objects) byName.GetOrAdd(name).Add((true, id));
        foreach (var name in sourceNames)
        {
            if (known.Contains(name) || Junk.IsJunk(name) || !byName.TryGetValue(name, out var ids) || ids.Count != 1) continue;
            var (isObject, id) = ids[0];
            if (isObject) ObjectNames.TryAdd(id, name);
            else NpcNames.TryAdd(id, name);
        }

        // Season of Discovery's names, for the Season of Discovery leftovers ForeverDB lists without naming.
        // A new Forever recipe's unnamed item stays undiscovered: Forever may have given that number to something new.
        var hidden = Recipes.Values.Where(r => r.Status == RecipeStatus.HiddenUntilFound).SelectMany(r => r.UnnamedItems).ToHashSet();
        foreach (var id in items)
        {
            if (ItemNames.ContainsKey(id) || hidden.Contains(id)) continue;
            if (!fallback.SeasonOfDiscoveryItems.TryGetValue(id, out var name) || Junk.IsJunk(name)) continue;
            ItemNames[id] = name;
            SeasonOfDiscoveryNamedItems.Add(id);
        }

        // Then AllTheThings' and QuestieDB's Forever databases (via forever-db) for items nothing else names. These are
        // Forever databases, so they also name some items the game hides until found (the Tinker schematics a
        // few new engineering recipes use, which Forever's profession guides list by the same names).
        foreach (var id in items)
        {
            if (ItemNames.ContainsKey(id)) continue;
            if (!GameIcons.Instance.OtherNames.TryGetValue(id, out var name) || Junk.IsJunk(name)) continue;
            ItemNames[id] = name;
            NamedByOtherDatabases.Add(id);
        }

        // Last: armor or a weapon that a leftover recipe (not in Forever, or not confirmed) makes, when no table names
        // it, is named after the recipe: crafted gear has its recipe's name. Only gear, which the client's Item table
        // shows it is: other recipes are often named differently from what they make ("Transmute: Arcanite").
        foreach (var r in Recipes.Values)
        {
            if (r.Status is not (RecipeStatus.Speculation or RecipeStatus.NotConfirmed) || r.Makes <= 0
                || ItemNames.ContainsKey(r.Makes) || Junk.IsJunk(r.Name)
                || !GameIcons.Instance.ItemKinds.TryGetValue(r.Makes, out var kind) || kind.Class is not (2 or 4)) continue;
            ItemNames[r.Makes] = r.Name;
            NamedAfterRecipe.Add(r.Makes);
        }
    }

    /// <summary>Items named only by AllTheThings' or QuestieDB's Forever database (the item page says so).</summary>
    public readonly HashSet<int> NamedByOtherDatabases = new();

    /// <summary>Season of Discovery leftovers' products, named after the recipe that makes them (the item page says so).</summary>
    public readonly HashSet<int> NamedAfterRecipe = new();

    private static void Fill(Dictionary<int, string> names, HashSet<int> wanted, Dictionary<int, string> fallback)
    {
        foreach (var id in wanted)
        {
            if (names.ContainsKey(id) || !fallback.TryGetValue(id, out var name) || Junk.IsJunk(name)) continue;
            names[id] = name;
        }
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>Class names for a class mask, or null when the mask is empty or covers every class.</summary>
    public static string? ClassNames(int mask)
    {
        var names = new List<string>();
        foreach (var (bit, name) in ClassBits) if ((mask & bit) != 0) names.Add(name);
        return names.Count == 0 || names.Count >= 9 ? null : string.Join(", ", names);
    }

    private static readonly (int Bit, string Name)[] ClassBits =
    {
        (1, "Warrior"), (2, "Paladin"), (4, "Hunter"), (8, "Rogue"), (16, "Priest"),
        (64, "Shaman"), (128, "Mage"), (256, "Warlock"), (1024, "Druid"),
    };

    public static string ClassName(string key) => key switch
    {
        "DEATHKNIGHT" => "Death Knight",
        _ => key.Length == 0 ? key : char.ToUpperInvariant(key[0]) + key[1..].ToLowerInvariant(),
    };

    public static string? SideName(string? side) => side?.Trim().ToLowerInvariant() switch
    {
        "a" => "Alliance",
        "h" => "Horde",
        _ => null,
    };

    private static void AddNames(Dictionary<int, string> names, LuaTable? table, bool split = false)
    {
        if (table is null) return;
        foreach (var (id, value) in table.IntegerEntries())
        {
            if (value is not string name || id is <= 0 or > int.MaxValue) continue;
            if (split && name.IndexOf('|') is var bar and >= 0) name = name[..bar];
            name = name.Trim();
            if (name.Length > 0 && !Junk.IsJunk(name)) names.TryAdd((int)id, name);
        }
    }

    private static void AddSpots(Dictionary<int, List<SpotOf>> spots, int id, string? codes, string source)
    {
        if (spots.ContainsKey(id) || string.IsNullOrWhiteSpace(codes)) return;
        var list = new List<SpotOf>();
        foreach (var code in codes.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (Spot.TryDecode(code, out var spot)) list.Add(new SpotOf(spot, source));
        if (list.Count > 0) spots[id] = list;
    }

    /// <summary>Read "name|spots" rows: a name is only added if none is known; spots only if none are known.</summary>
    private static void AddNameAndSpots(Dictionary<int, string> names, Dictionary<int, List<SpotOf>> spots, LuaTable? table, string source)
    {
        if (table is null) return;
        foreach (var (id, value) in table.IntegerEntries())
        {
            if (value is not string row || id is <= 0 or > int.MaxValue) continue;
            var bar = row.IndexOf('|');
            var name = (bar >= 0 ? row[..bar] : row).Trim();
            if (name.Length > 0) names.TryAdd((int)id, name);
            if (bar >= 0) AddSpots(spots, (int)id, row[(bar + 1)..], source);
        }
    }

    /// <summary>Read "1429:52.7,58.9;28.6,59.9" (a map, then points on it).</summary>
    private static IEnumerable<SpotOf> ParseMapPoints(string text, string source)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        var colon = text.IndexOf(':');
        if (colon <= 0 || !int.TryParse(text[..colon], NumberStyles.Integer, Inv, out var map)) yield break;
        foreach (var point in text[(colon + 1)..].Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var xy = point.Split(',');
            if (xy.Length == 2 &&
                double.TryParse(xy[0], NumberStyles.Float, Inv, out var x) &&
                double.TryParse(xy[1], NumberStyles.Float, Inv, out var y))
                yield return new SpotOf(new Spot(map, x, y), source);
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

    public static List<int> Ids(string? text, char separator)
    {
        var list = new List<int>();
        if (string.IsNullOrWhiteSpace(text)) return list;
        foreach (var part in text.Split(separator, StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(part.Trim(), NumberStyles.Integer, Inv, out var id)) list.Add(id);
        return list;
    }

    public static string At(string[] fields, int index) => index < fields.Length ? fields[index] : string.Empty;

    private static string? NonEmpty(string[] fields, int index)
    {
        var value = At(fields, index).Trim();
        return value.Length > 0 ? value : null;
    }

    public static int ParseInt(string? text) => int.TryParse(text, NumberStyles.Integer, Inv, out var value) ? value : 0;

    public static long ParseLong(string? text) => long.TryParse(text, NumberStyles.Integer, Inv, out var value) ? value : 0;
}

internal static class DictionaryExtensions
{
    public static List<TValue> GetOrAdd<TKey, TValue>(this Dictionary<TKey, List<TValue>> dictionary, TKey key) where TKey : notnull
    {
        if (!dictionary.TryGetValue(key, out var list)) dictionary[key] = list = new List<TValue>();
        return list;
    }
}
