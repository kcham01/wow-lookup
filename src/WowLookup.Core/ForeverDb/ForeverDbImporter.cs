using System.Text.RegularExpressions;
using System.Globalization;
using System.Text;
using WowLookup.Core.Lua;
using WowLookup.Core.Pages;

namespace WowLookup.Core.ForeverDb;

/// <summary>What an import produced.</summary>
public sealed record ImportResult(
    ForeverDbInfo Info,
    IReadOnlyList<EntityRecord> Records,
    IReadOnlyList<EntityPage> Pages,
    IReadOnlyList<string> Warnings,
    IReadOnlyList<string> Checks)
{
    public int Count(EntityKind kind) => Records.Count(r => r.Kind == kind);

    public EntityPage? Page(EntityKind kind, int id) => Pages.FirstOrDefault(p => p.Kind == kind && p.Id == id);
}

/// <summary>
/// Turns ForeverDB's data files into searchable entries, each with a short line of context, and a page for each.
/// </summary>
public static partial class ForeverDbImporter
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The data files read. All are plain data; none contain code.</summary>
    private static readonly string[] Files =
    {
        "Atlas", "Zones", "Dungeons", "Loot", "LootCommunity", "Items", "SearchNames", "NPCs", "Rares", "Recipes", "Spells",
        "QuestForever", "QuestQuestie", "QuestClassic", "QuestRates", "Quests", "Market", "Gear", "GearSources", "QuestGuide", "Battlegrounds", "SpecialQuests",
    };

    public static ImportResult Import(string folder, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        var info = ForeverDbFolder.ReadInfo(folder);
        var warnings = new List<string>();
        var data = new Dictionary<string, object>(StringComparer.Ordinal);

        foreach (var file in Files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = Path.Combine(folder, "Data", file + ".lua");
            if (!File.Exists(path))
            {
                warnings.Add($"{file}.lua is missing, so what it holds is left out.");
                continue;
            }

            progress?.Report($"Reading {file}.lua");
            try
            {
                foreach (var (name, value) in LuaDataReader.ReadFile(path)) data[name] = value;
            }
            catch (FormatException ex)
            {
                warnings.Add($"{file}.lua couldn't be read: {ex.Message}");
            }
        }

        progress?.Report("Building the search index");
        var index = new ForeverDbIndex(data);
        var records = new List<EntityRecord>();
        records.AddRange(BuildZones(index));
        records.AddRange(BuildInstances(index));
        records.AddRange(BuildItems(index));
        records.AddRange(BuildNpcs(index));
        records.AddRange(BuildObjects(index));
        records.AddRange(BuildQuests(index));
        records.AddRange(BuildSpells(index));
        records.AddRange(BuildClasses(index));
        records.AddRange(BuildProfessions(index));

        // Each entry's picture and quality, for search results and lists.
        for (var i = 0; i < records.Count; i++)
        {
            var (icon, tone) = RecordLook(index, records[i]);
            if (icon is not null || tone != 0) records[i] = records[i] with { Icon = icon, Tone = tone };
        }

        cancellationToken.ThrowIfCancellationRequested();
        progress?.Report("Building pages");
        var pages = BuildPages(index, records);

        return new ImportResult(info, records, pages, warnings, index.Checks);
    }

    // ---------------------------------------------------------------- search entries

    private static IEnumerable<EntityRecord> BuildZones(ForeverDbIndex x)
    {
        foreach (var (id, name, lo, hi, side) in x.Zones)
            yield return new EntityRecord(EntityKind.Zone, id, name, ZoneSubtitle(lo, hi, side));
    }

    internal static string ZoneSubtitle(int lo, int hi, string? side)
    {
        var parts = new List<string> { "Zone" };
        if (lo > 0 && hi > 0) parts.Add(lo == hi ? $"level {lo}" : $"levels {lo}-{hi}");
        if (ForeverDbIndex.SideName(side) is { } sideName) parts.Add(sideName);
        return string.Join(" · ", parts);
    }

    private static IEnumerable<EntityRecord> BuildInstances(ForeverDbIndex x)
    {
        foreach (var inst in x.Instances.Values)
            yield return new EntityRecord(EntityKind.Instance, inst.Id, inst.Name, InstanceSubtitle(inst));
    }

    /// <summary>The icon and quality an entry shows in search results: the same ones its page and rows use.</summary>
    private static (string? Icon, int Tone) RecordLook(ForeverDbIndex x, EntityRecord r) => r.Kind switch
    {
        EntityKind.Item => (ItemIcon(r.Id), (int)ItemTone(x, r.Id)),
        EntityKind.Npc => (PortraitData.IconFor(r.Id), 0),
        EntityKind.Spell => (SpellIcon(x, r.Id), 0),
        EntityKind.Class when ClassList().FirstOrDefault(c => c.Id == r.Id) is { Token.Length: > 0 } cls => (ClassIcon(cls.Token), 0),
        EntityKind.Profession when ProfessionList.FirstOrDefault(p => p.Id == r.Id) is { Name: not null } prof => (ProfessionIcon(prof.Name), 0),
        _ => (null, 0),
    };

    internal static string InstanceSubtitle(InstanceData inst)
    {
        var kind = inst.Kind == "raid" ? "Raid" : "Dungeon";
        var parts = new List<string> { inst.Size > 5 ? $"{kind} · {inst.Size} players" : kind };
        if (inst.LevelLo > 0 && inst.LevelHi > 0)
            parts.Add(inst.LevelLo == inst.LevelHi ? $"level {inst.LevelLo}" : $"levels {inst.LevelLo}-{inst.LevelHi}");
        if (!string.IsNullOrWhiteSpace(inst.ZoneName)) parts.Add(inst.ZoneName.Trim());
        return string.Join(" · ", parts);
    }

    private static IEnumerable<EntityRecord> BuildItems(ForeverDbIndex x)
    {
        // The boss each item drops most often from, measured in Forever: ForeverDB's own item line can still carry the
        // Classic rate (Meteor Shard: "20%, Classic rate" while 31 Forever kills of Arugal give 45.2%).
        var measured = new Dictionary<int, (string Boss, double Chance)>();
        foreach (var inst in x.Instances.Values)
            foreach (var (_, bossName, loot) in inst.Bosses)
                foreach (var e in ParseLoot(loot))
                    if (e.Kills > 0 && e.Chance > 0 && (!measured.TryGetValue(e.Item, out var best) || e.Chance > best.Chance))
                        measured[e.Item] = (bossName, e.Chance);

        foreach (var (id, name) in x.ItemNames)
        {
            var subtitle = ItemSubtitle(x.ItemFacts(id), x.Professions);
            // A reward of quests for both sides would name just one of them ("From the quest Catching Wind", an
            // Alliance quest, on a Horde player's Minor Troll's Blood Elixir): several are counted instead.
            if (subtitle is not null && subtitle.Contains("From the quest ", StringComparison.Ordinal)
                && x.RewardedBy.TryGetValue(id, out var rewardOf) && rewardOf.Distinct().Count() > 1)
                subtitle = Regex.Replace(subtitle, @"From the quest .*$", $"A reward from {rewardOf.Distinct().Count()} quests");
            if (measured.TryGetValue(id, out var boss) && ItemFactSet.Parse(x.ItemFacts(id), x.Professions) is { DropSources: < GenericDropSources } dropFacts
                && dropFacts.DropWithRate is not null)
                subtitle = (dropFacts.IsNew ? "New in Forever · " : string.Empty) + $"Drops from {boss.Boss} ({Percent(boss.Chance)})"
                           + (dropFacts.DropSources > 1 ? $" and {(dropFacts.DropSources - 1).ToString("N0", Inv)} more" : string.Empty);
            // A quest item's line names its likeliest dropper and counts the rest, the same as its page.
            var facts = ItemFactSet.Parse(x.ItemFacts(id), x.Professions);
            var droppers = IsQuestItem(x, id) ? QuestDroppers(x, id, facts.DropSources) : new List<ChanceSource>();
            var first = droppers.Count == 0 ? null
                : (droppers[0].Kind == EntityKind.Npc ? x.NpcNames.GetValueOrDefault(droppers[0].Id) : x.ObjectNames.GetValueOrDefault(droppers[0].Id)) ?? droppers[0].Name;
            if (first is not null)
            {
                var odds = droppers[0].Chance is > 0 ? $" ({Percent(droppers[0].Chance!.Value)})" : string.Empty;
                var more = droppers.Count > 1 ? $" and {(droppers.Count - 1).ToString("N0", Inv)} more" : string.Empty;
                subtitle = (facts.IsNew ? "New in Forever · " : string.Empty) + $"Quest item · drops from {first}{odds}{more}";
            }
            yield return new EntityRecord(EntityKind.Item, id, name, subtitle);
        }
    }

    /// <summary>
    /// One line on where an item comes from, from ForeverDB's item facts, e.g.
    /// "Drops from Dalaran Apprentice (27.3%) and 607 more" or "Sold by Barkeep Morag (Orgrimmar) and 53 more".
    /// </summary>
    internal static string? ItemSubtitle(string? facts, IReadOnlyList<string> professions)
    {
        var parsed = ItemFactSet.Parse(facts, professions);
        var parts = new List<string>();
        if (parsed.IsNew) parts.Add("New in Forever");
        var main = parsed.DropWithRate ?? parsed.Vendor ?? parsed.Quest ?? parsed.Made ?? parsed.DropWithoutRate;
        if (main is not null) parts.Add(main);
        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    private static IEnumerable<EntityRecord> BuildNpcs(ForeverDbIndex x)
    {
        foreach (var (id, name) in x.NpcNames)
            yield return new EntityRecord(EntityKind.Npc, id, name, NpcSubtitle(x, id));
    }

    internal static string? NpcSubtitle(ForeverDbIndex x, int id)
    {
        var parts = new List<string>();
        var rareKnown = x.Rares.TryGetValue(id, out var rare);
        // The level first, as the game's target frame shows it (Wowhead Forever's levels, by way of QuestieDB).
        if (!rareKnown && x.Verified.Npcs.TryGetValue(id, out var known) && known.MinLevel > 0)
            parts.Add(known.MaxLevel > known.MinLevel ? $"Level {known.MinLevel}–{known.MaxLevel}" : $"Level {known.MinLevel}");
        if (x.NpcTitles.TryGetValue(id, out var title)) parts.Add(title);
        if (rareKnown) parts.Add(RareLabel(rare!));
        if (x.BossOf.TryGetValue(id, out var inst) && x.Instances.TryGetValue(inst, out var instance)) parts.Add("Boss · " + instance.Name);
        else if (x.NpcSpots.TryGetValue(id, out var spots) && x.ZoneName(spots[0].Spot.Map) is { } zone) parts.Add(zone);
        if (ForeverDbIndex.SideName(ForeverDbIndex.NpcSide(id)) is { } side) parts.Add(side);
        return parts.Count > 0 ? string.Join(" · ", parts) : null;
    }

    internal static string RareLabel(string[] rare)
    {
        var lo = ForeverDbIndex.ParseInt(ForeverDbIndex.At(rare, 1));
        var hi = ForeverDbIndex.ParseInt(ForeverDbIndex.At(rare, 2));
        return lo > 0 ? (hi > lo ? $"Rare · levels {lo}-{hi}" : $"Rare · level {lo}") : "Rare";
    }

    private static IEnumerable<EntityRecord> BuildObjects(ForeverDbIndex x)
    {
        foreach (var (id, name) in x.ObjectNames)
        {
            var zone = x.ObjectSpots.TryGetValue(id, out var spots) ? x.ZoneName(spots[0].Spot.Map) : null;
            yield return new EntityRecord(EntityKind.Object, id, name, zone);
        }
    }

    private static IEnumerable<EntityRecord> BuildQuests(ForeverDbIndex x)
    {
        foreach (var q in x.Quests.Values)
            yield return new EntityRecord(EntityKind.Quest, q.Id, q.Title!.Trim(), QuestSubtitle(q));
    }

    internal static string? QuestSubtitle(QuestData q)
    {
        var parts = new List<string>();
        if (q.Level > 0) parts.Add($"Level {q.Level}");
        if (q.ZoneName is not null) parts.Add(q.ZoneName);
        if (ForeverDbIndex.SideName(q.Side) is { } side) parts.Add(side);
        if (ForeverDbIndex.ClassNames(q.Classes) is { } classes) parts.Add(classes);
        if (q.IsNew) parts.Add("New in Forever");
        return parts.Count > 0 ? string.Join(" · ", parts) : null;
    }

    private static IEnumerable<EntityRecord> BuildSpells(ForeverDbIndex x)
    {
        foreach (var (id, s) in x.ClassSpells)
            yield return new EntityRecord(EntityKind.Spell, id, s.Name, ClassSpellSubtitle(s.Classes, s.Level, s.Rank));
        foreach (var (id, r) in x.Recipes)
        {
            var subtitle = r.Skill > 0 ? $"{r.Profession} · skill {r.Skill}" : r.Profession;
            subtitle += StatusNote(r.Status) is { } note ? " · " + note : string.Empty;
            yield return new EntityRecord(EntityKind.Spell, id, r.Name, subtitle);
        }
    }

    internal static string ClassSpellSubtitle(List<string> classes, int level, string rank)
    {
        var parts = new List<string> { string.Join(", ", classes.OrderBy(c => c, StringComparer.Ordinal)) };
        if (level > 0) parts.Add($"level {level}");
        if (rank.Length > 0) parts.Add(rank);
        return string.Join(" · ", parts);
    }

    // ---------------------------------------------------------------- item facts

    /// <summary>ForeverDB's facts about an item, from its "|"-separated fact string.</summary>
    internal sealed class ItemFactSet
    {
        public bool IsNew, IsChanged;
        public string? DropWithRate, DropWithoutRate, Vendor, Quest, Made;
        public string? DropSource;
        public double DropChance;
        public bool DropClassic;
        public int DropSources;
        public string? MadeBy;
        public int DropsSeen, PlayersSeen;
        public string? Reputation;

        public static ItemFactSet Parse(string? facts, IReadOnlyList<string> professions, IReadOnlyList<string>? repRanks = null)
        {
            var set = new ItemFactSet();
            if (string.IsNullOrWhiteSpace(facts)) return set;

            foreach (var fact in facts.Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                var code = fact[0];
                var f = fact[1..].Split('~');
                switch (code)
                {
                    case 'n' when fact.Length == 1:
                        set.IsNew = true;
                        break;
                    case 'c' when fact.Length == 1:
                        set.IsChanged = true;
                        break;

                    // d<source>~<chance x10>~<classic>~<sources>~<chance x100>
                    case 'd' when f.Length >= 5:
                    {
                        set.DropSource = f[0];
                        set.DropSources = ForeverDbIndex.ParseInt(f[3]);
                        set.DropChance = ForeverDbIndex.ParseInt(f[4]) / 100.0;
                        set.DropClassic = f[2] == "1";
                        // The chance belongs to the named source, so it goes right after its name.
                        var text = new StringBuilder("Drops from ").Append(f[0]);
                        if (set.DropChance > 0)
                        {
                            text.Append(" (").Append(Percent(set.DropChance));
                            if (set.DropClassic) text.Append(", Classic rate");
                            text.Append(')');
                        }
                        if (set.DropSources > 1) text.Append(" and ").Append((set.DropSources - 1).ToString("N0", Inv)).Append(" more");
                        if (set.DropChance > 0) set.DropWithRate = text.ToString();
                        else set.DropWithoutRate = text.ToString();
                        break;
                    }

                    // v<vendors>~<first vendor>~<zone>~<seen in Forever>
                    case 'v' when f.Length >= 3:
                    {
                        var count = ForeverDbIndex.ParseInt(f[0]);
                        var text = new StringBuilder("Sold by ").Append(f[1]);
                        if (!string.IsNullOrWhiteSpace(f[2])) text.Append(" (").Append(f[2]).Append(')');
                        if (count > 1) text.Append(" and ").Append((count - 1).ToString("N0", Inv)).Append(" more");
                        set.Vendor = text.ToString();
                        break;
                    }

                    // q<quest>~<classic>. A quest whose name isn't known yet shows as "Quest 92109": not worth showing.
                    case 'q' when f[0].Length > 0 && !PlaceholderQuest(f[0]):
                        set.Quest = "From the quest " + f[0];
                        break;

                    // m<profession>~<number>: the profession is a 0-based position in ns.professions
                    // (m10 is First Aid, which in Forever also makes healing potions). The second number's
                    // meaning isn't documented clearly enough to show.
                    case 'm' when f[0].Length > 0:
                    {
                        var index = ForeverDbIndex.ParseInt(f[0]);
                        if (index >= 0 && index < professions.Count && professions[index].Length > 0)
                        {
                            set.MadeBy = professions[index];
                            set.Made = $"Made with {professions[index]}";
                        }
                        break;
                    }

                    // r<faction>~<standing>: the game's standing number, 0 Hated to 7 Exalted (the addon shows ns.repRanks[standing + 1])
                    case 'r' when f.Length >= 2 && repRanks is not null:
                    {
                        var standing = ForeverDbIndex.ParseInt(f[1]);
                        if (standing >= 0 && standing < repRanks.Count && f[1].Length > 0)
                            set.Reputation = f[0].Length > 0 ? $"{repRanks[standing]} with {f[0]}" : repRanks[standing];
                        break;
                    }

                    // s<drops seen>~<players>
                    case 's' when f.Length >= 2:
                        set.DropsSeen = ForeverDbIndex.ParseInt(f[0]);
                        set.PlayersSeen = ForeverDbIndex.ParseInt(f[1]);
                        break;
                }
            }
            return set;
        }
    }

    private static bool PlaceholderQuest(string title) =>
        title.StartsWith("Quest ", StringComparison.Ordinal) && title.Length > 6 && title[6..].All(char.IsDigit);

    internal static string Percent(double percent) =>
        percent >= 10 ? percent.ToString("0.#", Inv) + "%" : percent.ToString("0.##", Inv) + "%";

    /// <summary>Copper as gold, silver and copper, e.g. 12345 → "1g 23s 45c".</summary>
    /// <summary>A short note on a recipe that may not be in Forever, for lists and subtitles.</summary>
    internal static string? StatusNote(RecipeStatus status) => status switch
    {
        RecipeStatus.HiddenUntilFound => "hidden until found",
        RecipeStatus.Speculation => "probably not in Forever",
        RecipeStatus.NotConfirmed => "not confirmed in Forever",
        _ => null,
    };

    internal static string Money(long copper)
    {
        if (copper <= 0) return string.Empty;
        var parts = new List<string>();
        var gold = copper / 10000;
        var silver = copper / 100 % 100;
        var c = copper % 100;
        if (gold > 0) parts.Add(gold.ToString("N0", Inv) + "g");
        if (silver > 0) parts.Add($"{silver}s");
        if (c > 0) parts.Add($"{c}c");
        return string.Join(" ", parts);
    }
}
