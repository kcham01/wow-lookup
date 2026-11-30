using WowLookup.Core.Lua;

namespace WowLookup.Core.ForeverDb;

/// <summary>An item's gear stats from ForeverDB (Gear.lua, the Forever client's numbers).</summary>
internal sealed record GearInfo(int Slot, int Class, int Subclass, int RequiredLevel, IReadOnlyList<(int Stat, double Value)> Stats, double Dps, int Armor);

/// <summary>Which armor and weapons a class can use, and from which level (Gear.lua ns.prof).</summary>
internal sealed record ClassGear(string Token, IReadOnlyDictionary<int, int> Armor, IReadOnlyDictionary<int, int> Weapons, int DualWield);

/// <summary>One way to get a gear item, from ForeverDB's gear finder (GearSources.lua). Flag: s seen in Forever, k known from Classic, f Forever data.</summary>
internal sealed record GearSource(char Kind, string[] Parts, string Flag)
{
    public string Part(int index) => index < Parts.Length ? Parts[index] : string.Empty;
}

internal sealed class GearFinderItem
{
    public string Groups = string.Empty;
    public bool Seen, New, Random, Unique;
    public string Side = string.Empty;
    public int Twin;
    public List<GearSource> Sources = new();
}

/// <summary>What foreverdb.net's quest guide adds about a quest (QuestGuide.lua).</summary>
internal sealed class QuestGuideData
{
    public string? Zone, Text, Objectives;
    public char TextFrom = '-', ObjectivesFrom = '-', MoneyFrom = '-', RewardsFrom = '-';
    public long Money;
    public int Xp, XpLevel;
    public List<(int Item, int Count)> Rewards = new();
    public List<(int Item, int Count)> Choices = new();
    public List<(string Faction, int Value)> Reputation = new();
    public List<(int Quest, bool Forever)> Before = new();
    public List<(int Quest, bool Forever)> After = new();
    public int GivesItem;
    public int GroupSize;

    /// <summary>Rewards players of a class saw when they differ by class: class token -> (items you get, items you choose from).</summary>
    public Dictionary<string, (List<int> Get, List<int> Choose)> ClassRewards = new();
}

internal sealed partial class ForeverDbIndex
{
    public readonly Dictionary<int, GearInfo> Gear = new();
    public readonly List<ClassGear> ClassGear = new();
    public readonly Dictionary<int, int> ItemQuality = new();

    /// <summary>Items whose quality is Classic's, because the Forever client hides them.</summary>
    public readonly HashSet<int> ClassicQuality = new();
    public readonly Dictionary<int, GearFinderItem> GearItems = new();
    public readonly Dictionary<int, QuestGuideData> QuestGuides = new();

    /// <summary>Quest -> items it rewards (you get or choose from), from the quest guide and the gear finder.</summary>
    public readonly Dictionary<int, List<int>> QuestRewardItems = new();

    /// <summary>Item -> quests that reward it.</summary>
    public readonly Dictionary<int, List<int>> RewardedBy = new();

    // ---------------------------------------------------------------- gear

    private void IndexGear()
    {
        // ns.gear[id] = "inv;class;subclass;required level;stat:value,...;dps x10;armor" (decoded as ForeverDB's Auto.lua does)
        if (Table("gear") is { } gear)
        {
            foreach (var (id, value) in gear.IntegerEntries())
            {
                if (value is not string row) continue;
                var f = row.Split(';');
                if (f.Length < 7) continue;
                var stats = new List<(int, double)>();
                foreach (var pair in f[4].Split(',', StringSplitOptions.RemoveEmptyEntries))
                {
                    var kv = pair.Split(':');
                    if (kv.Length == 2 && ParseDouble(kv[1]) is double v && v != 0) stats.Add((ParseInt(kv[0]), v));
                }
                Gear[(int)id] = new GearInfo(ParseInt(f[0]), ParseInt(f[1]), ParseInt(f[2]), ParseInt(f[3]), stats,
                    (ParseDouble(f[5]) ?? 0) / 10, ParseInt(f[6]));
            }
        }

        // ns.prof[CLASS] = {armor = {[subclass] = from level}, weapon = {...}, dw = level}
        if (Table("prof") is { } prof)
        {
            foreach (var (token, _) in ItemTypes.Classes)
            {
                if (token.Length == 0 || prof.Table(token) is not { } t) continue;
                ClassGear.Add(new ClassGear(token, Levels(t.Table("armor")), Levels(t.Table("weapon")), (int)(t.Long("dw") ?? 0)));
            }
        }

        // Quality: the Forever client's own tables first (its search table, then ItemSparse); then ForeverDB's
        // dungeon loot and quest rewards ("name|quality"; its dungeon list shows grey items as white, which the
        // client's tables correct); last, Classic's quality for items the client hides.
        foreach (var (id, (q, source)) in GameIcons.Instance.ItemQualities)
            if (source is 'c' or 's') ItemQuality[id] = q;
        foreach (var table in new[] { Table("dgItems"), Table("qgItems") })
        {
            if (table is null) continue;
            foreach (var (id, value) in table.IntegerEntries())
            {
                if (value is string s && s.LastIndexOf('|') is var bar and > 0 && int.TryParse(s.AsSpan(bar + 1), out var q))
                    ItemQuality.TryAdd((int)id, q);
            }
        }
        foreach (var (id, (q, source)) in GameIcons.Instance.ItemQualities)
            if (source == 'k' && ItemQuality.TryAdd(id, q)) ClassicQuality.Add(id);
        AddNames(ItemNames, Table("qgItems"), split: true);

        // The gear finder: "id (base 36)|name|groups|flags|side|twin|limit|sources" (GearFinder.lua GF.item)
        if (_data.GetValueOrDefault("gfItemText") is string text)
        {
            foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var f = line.TrimEnd('\r').Split('|');
                if (f.Length < 2 || Base36(f[0]) is not int id) continue;
                var item = new GearFinderItem { Groups = At(f, 2), Side = At(f, 4), Twin = ParseInt(At(f, 5)) };
                var flags = At(f, 3);
                item.Seen = flags.Contains('s');
                item.New = flags.Contains('n');
                item.Random = flags.Contains('r');
                item.Unique = flags.Contains('U');
                foreach (var src in At(f, 7).Split('~', StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = src.Split('^');
                    if (p[0].Length == 1) item.Sources.Add(new GearSource(p[0][0], p, p[^1]));
                }
                GearItems[id] = item;
                if (f[1].Length > 0) ItemNames.TryAdd(id, f[1]);
            }
        }
    }

    private static Dictionary<int, int> Levels(LuaTable? t)
    {
        var levels = new Dictionary<int, int>();
        if (t is null) return levels;
        foreach (var (key, value) in t.IntegerEntries())
            if (value is long level) levels[(int)key] = (int)level;
        return levels;
    }

    private static int? Base36(string text)
    {
        if (text.Length == 0) return null;
        long value = 0;
        foreach (var ch in text)
        {
            var d = ch is >= '0' and <= '9' ? ch - '0' : ch is >= 'a' and <= 'z' ? ch - 'a' + 10 : -1;
            if (d < 0) return null;
            value = value * 36 + d;
            if (value > int.MaxValue) return null;
        }
        return (int)value;
    }

    /// <summary>Who can use a gear item: the classes whose armor or weapon skills cover it, or null when anyone can.</summary>
    public List<(string Class, int FromLevel)>? UsableBy(GearInfo gear)
    {
        if (gear.Slot is 4 or 16 or 19) return null;   // shirts, cloaks and tabards: anyone
        var map = gear.Class switch
        {
            4 when gear.Subclass is >= 1 and not 5 => (Func<ClassGear, IReadOnlyDictionary<int, int>>)(c => c.Armor),
            2 => c => c.Weapons,
            _ => null,
        };
        if (map is null || ClassGear.Count == 0) return null;
        var list = ClassGear.Where(c => map(c).ContainsKey(gear.Subclass))
            .Select(c => (ItemTypes.ClassName(c.Token), map(c)[gear.Subclass])).ToList();
        return list.Count == ClassGear.Count && list.All(c => c.Item2 <= 1) ? null : list;
    }

    // ---------------------------------------------------------------- quest guide

    private void IndexQuestGuide()
    {
        var texts = Table("qgS")?.List().Select(o => o as string).ToArray() ?? Array.Empty<string?>();
        string? Text(string field) => int.TryParse(field, out var i) && i >= 1 && i <= texts.Length ? texts[i - 1] : null;

        // [quest] = "zone|text|objectives|sources|money|its source|xp:level|items you get|items you choose from|their source|
        //            reputation|quests before|quests after|tips|item it gives you|group size|rewards per class"
        if (Table("qgQuests") is { } quests)
        {
            foreach (var (id, value) in quests.IntegerEntries())
            {
                if (value is not string row) continue;
                var f = row.Split('|');
                var g = new QuestGuideData
                {
                    Zone = Text(At(f, 0)),
                    Text = Text(At(f, 1)),
                    Objectives = Text(At(f, 2)),
                    Money = ParseLong(At(f, 4)),
                    MoneyFrom = At(f, 5) is { Length: > 0 } ms ? ms[0] : '-',
                    Rewards = Counted(At(f, 7)),
                    Choices = Counted(At(f, 8)),
                    RewardsFrom = At(f, 9) is { Length: > 0 } rs ? rs[0] : '-',
                    Before = Linked(At(f, 11)),
                    After = Linked(At(f, 12)),
                    GivesItem = ParseInt(At(f, 14)),
                    GroupSize = ParseInt(At(f, 15)),
                };
                var from = At(f, 3);
                if (from.Length >= 2) (g.TextFrom, g.ObjectivesFrom) = (from[0], from[1]);
                var xp = At(f, 6).Split(':');
                g.Xp = ParseInt(At(xp, 0));
                g.XpLevel = ParseInt(At(xp, 1));
                foreach (var rep in At(f, 10).Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var kv = rep.Split(':');
                    if (kv.Length == 2 && Text(kv[0]) is { Length: > 0 } faction) g.Reputation.Add((faction, ParseInt(kv[1])));
                }
                foreach (var cls in At(f, 16).Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var eq = cls.IndexOf('=');
                    if (eq <= 0) continue;
                    var parts = cls[(eq + 1)..].Split('/');
                    g.ClassRewards[cls[..eq]] = (Ids(At(parts, 0), ' '), Ids(At(parts, 1), ' '));
                }
                QuestGuides[(int)id] = g;
                foreach (var (item, _) in g.Rewards.Concat(g.Choices)) AddReward((int)id, item);
                foreach (var (get, choose) in g.ClassRewards.Values) foreach (var item in get.Concat(choose)) AddReward((int)id, item);
            }
        }

        // Gear the finder says a quest gives, for quests the guide has no rewards for
        foreach (var (item, gi) in GearItems)
        {
            foreach (var s in gi.Sources.Where(s => s.Kind is 'q' or 'Q'))
                if (ParseInt(s.Part(1)) is > 0 and var quest && !(QuestGuides.TryGetValue(quest, out var g) && (g.Rewards.Count > 0 || g.Choices.Count > 0)))
                    AddReward(quest, item);
        }
    }

    private void AddReward(int quest, int item)
    {
        if (item <= 0) return;
        if (!QuestRewardItems.TryGetValue(quest, out var items)) QuestRewardItems[quest] = items = new List<int>();
        if (!items.Contains(item)) items.Add(item);
        if (!RewardedBy.TryGetValue(item, out var quests)) RewardedBy[item] = quests = new List<int>();
        if (!quests.Contains(quest)) quests.Add(quest);
    }

    /// <summary>"4604:5 159:5" -> (4604, 5), (159, 5); a missing count is 1.</summary>
    private static List<(int, int)> Counted(string text)
    {
        var list = new List<(int, int)>();
        foreach (var part in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split(':');
            if (ParseInt(kv[0]) is > 0 and var id) list.Add((id, kv.Length > 1 ? Math.Max(1, ParseInt(kv[1])) : 1));
        }
        return list;
    }

    /// <summary>"783f 15" -> (783, Forever link), (15, Classic link).</summary>
    private static List<(int, bool)> Linked(string text)
    {
        var list = new List<(int, bool)>();
        foreach (var part in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var forever = part.EndsWith('f');
            if (ParseInt(forever ? part[..^1] : part) is > 0 and var id) list.Add((id, forever));
        }
        return list;
    }

    private static double? ParseDouble(string text) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, Inv, out var v) ? v : null;
}
