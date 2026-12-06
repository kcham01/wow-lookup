using System.Globalization;
using WowLookup.Core.Pages;

namespace WowLookup.Core.ForeverDb;

/// <summary>Class and profession pages, and the lists to browse (all zones, all dungeons, all classes, all professions).</summary>
public static partial class ForeverDbImporter
{
    /// <summary>Directory page numbers.</summary>
    public const int ZonesDirectory = 1, DungeonsDirectory = 2, ClassesDirectory = 3, ProfessionsDirectory = 4, RaidsDirectory = 5;

    /// <summary>Professions by the game's skill line number, with what kind they are.</summary>
    private static readonly (int Id, string Name, string Kind)[] ProfessionList =
    {
        (171, "Alchemy", "Crafting"), (164, "Blacksmithing", "Crafting"), (333, "Enchanting", "Crafting"),
        (202, "Engineering", "Crafting"), (165, "Leatherworking", "Crafting"), (197, "Tailoring", "Crafting"),
        (182, "Herbalism", "Gathering"), (186, "Mining", "Gathering"), (393, "Skinning", "Gathering"),
        (185, "Cooking", "Secondary"), (129, "First Aid", "Secondary"), (356, "Fishing", "Secondary"),
    };

    /// <summary>The game's class number (1 Warrior ... 11 Druid) is its place in <see cref="ItemTypes.Classes"/> plus one.</summary>
    private static IEnumerable<(int Id, string Token, string Name)> ClassList() =>
        ItemTypes.Classes.Select((c, i) => (Id: i + 1, c.Token, c.Name)).Where(c => c.Token.Length > 0);

    private static IEnumerable<EntityRecord> BuildClasses(ForeverDbIndex x)
    {
        foreach (var (id, _, name) in ClassList())
        {
            var spells = x.ClassSpells.Values.Count(s => s.Classes.Contains(name));
            if (spells == 0 && !x.ClassGear.Any(g => ItemTypes.ClassName(g.Token) == name)) continue;
            yield return new EntityRecord(EntityKind.Class, id, name, spells > 0 ? $"Class · {spells} spells and ranks" : "Class");
        }
    }

    private static IEnumerable<EntityRecord> BuildProfessions(ForeverDbIndex x)
    {
        foreach (var (id, name, kind) in ProfessionList)
        {
            var recipes = x.Recipes.Values.Count(r => r.Profession == name);
            yield return new EntityRecord(EntityKind.Profession, id, name, recipes > 0 ? $"{kind} profession · {recipes} recipes" : $"{kind} profession");
        }
    }

    // ---------------------------------------------------------------- class pages

    private static EntityPage ClassPage(PageContext c, EntityRecord r)
    {
        var x = c.X;
        var page = NewPage(r);
        var (_, token, name) = ClassList().First(cl => cl.Id == r.Id);
        var bit = 1 << (r.Id - 1);
        page.Icon = ClassIcon(token);
        page.ShowIcon = true;
        page.Tags.Add(new PageTag { Text = "Class", Tone = Tone.Accent });

        var spells = x.ClassSpells.Where(s => s.Value.Classes.Contains(name)).OrderBy(s => s.Value.Level).ThenBy(s => s.Value.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var quests = x.Quests.Values.Where(q => q.Classes != 0 && (q.Classes & bit) != 0 && (q.Classes & 0x5DF) != 0x5DF).OrderBy(q => q.Level).ToList();
        var distinctSpells = spells.Select(s => s.Value.Name).Distinct().Count();

        page.Summary = Sentence(
            spells.Count > 0 ? $"{Plural(distinctSpells, "spell")} ({Plural(spells.Count, "rank")} in all)" : "No spells recorded yet",
            quests.Count > 0 ? $", and {Plural(quests.Count, "quest")} only {Pluralize(name)} can do." : ".");

        // One row per spell, its ranks as dots at the level each is trained: the trainer visits read straight across
        // instead of 90 rows, one per rank.
        if (spells.Count > 0)
        {
            var ladder = new PageSection { Title = "Spells", Kind = SectionKind.Ladder, Aside = "each dot is a rank, at the level you can train it" };
            foreach (var group in spells.GroupBy(s => s.Value.Name).OrderBy(g => g.Min(s => s.Value.Level)).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
            {
                var ranks = group.OrderBy(s => s.Value.Level).ToList();
                var (firstId, first) = ranks[0];
                var levels = ranks.Select(s => s.Value.Level).Where(l => l > 0).ToList();
                var row = c.Row(EntityKind.Spell, ranks[^1].Key,
                    levels.Count switch { 0 => null, 1 => $"level {levels[0]}", _ => $"{Plural(ranks.Count, "rank")} · {levels[0]}–{levels[^1]}" });
                row.Text = group.Key;
                row.Marks = levels;
                row.Icon ??= c.Row(EntityKind.Spell, firstId).Icon;
                var quest = ranks.Select(s => s.Value.Quest).FirstOrDefault(q => q is not null);
                row.Sub = first.Rank == "Passive" ? "Passive" : quest is not null ? $"one rank from the quest {quest}" : null;
                // Forever's own spells have ids from 1,000,000 up (Classic's stop near 30,000, Season of Discovery's
                // near 500,000): Shank and Poised for rogues. ForeverDB's class spell list doesn't flag them.
                if (firstId >= ForeverSpellIds) row.Badge = "New";
                ladder.Rows.Add(row);
            }
            page.Sections.Add(ladder);
        }

        if (quests.Count > 0)
        {
            var section = new PageSection { Title = "Class quests", Aside = Plural(quests.Count, "quest"), ShowFirst = 10 };
            // Quests with one name, level and place are one row: parts of a chain ("The Deathstalkers", four in a
            // row, each needing the one before) read "4 parts" and open the first; copies for different races
            // read "2 versions".
            foreach (var copies in quests.GroupBy(q => (q.Title, q.Level, q.ZoneName, q.Side)))
            {
                var list = copies.ToList();
                var ids = list.Select(q => q.Id).ToHashSet();
                var chained = list.Any(q => q.NeedsAll.Concat(q.NeedsOne).Concat(q.ConfirmedPrevious).Any(ids.Contains));
                var q = chained ? list.FirstOrDefault(q => !q.NeedsAll.Concat(q.NeedsOne).Concat(q.ConfirmedPrevious).Any(ids.Contains)) ?? list[0] : list[0];
                var row = c.Row(EntityKind.Quest, q.Id, q.Level > 0 ? q.Level.ToString(CultureInfo.InvariantCulture) : null);
                var many = list.Count == 1 ? null : chained ? $"{list.Count} parts" : $"{list.Count} versions";
                row.Sub = string.Join(" · ", new[] { q.ZoneName, ForeverDbIndex.SideName(q.Side), many }.Where(s => s is not null));
                if (q.IsNew) row.Badge = "New";
                section.Rows.Add(row);
            }
            page.Sections.Add(section);
        }

        // What it can wear and wield.
        if (x.ClassGear.FirstOrDefault(g => g.Token == token) is { } gear)
        {
            var armor = new PageSection { Title = "Armor", Kind = SectionKind.Chips, Side = true };
            foreach (var (sub, from) in gear.Armor.OrderBy(a => a.Key))
                if (ItemTypes.Type(4, sub) is { } type) armor.Rows.Add(new PageRow { Text = type, Detail = from > 1 ? $"from level {from}" : null });
            var weapons = new PageSection { Title = "Weapons", Kind = SectionKind.Chips, Side = true };
            foreach (var (sub, from) in gear.Weapons.OrderBy(w => ItemTypes.Type(2, w.Key)))
                if (ItemTypes.Type(2, sub) is { } type) weapons.Rows.Add(new PageRow { Text = type, Detail = from > 1 ? $"from level {from}" : null });
            page.Sections.Add(armor);
            page.Sections.Add(weapons);
            if (gear.DualWield > 0) page.Facts.Add(new PageFact { Label = "Dual wield", Value = $"from level {gear.DualWield}" });
            var top = gear.Armor.Keys.Where(k => k is >= 1 and <= 4).DefaultIfEmpty(1).Max();
            page.Tags.Add(new PageTag { Text = ItemTypes.Type(4, top) + (gear.Armor.TryGetValue(top, out var at) && at > 1 ? $" from {at}" : string.Empty) });
        }

        page.Facts.Add(new PageFact { Label = "Spells", Value = distinctSpells.ToString(CultureInfo.InvariantCulture) });
        if (quests.Count > 0) page.Facts.Add(new PageFact { Label = "Class quests", Value = quests.Count.ToString(CultureInfo.InvariantCulture) });
        return page;
    }

    /// <summary>
    /// What a recipe makes, for recipes by type: weapons, armor by kind, cloaks, shields, rings and trinkets, and
    /// otherwise the kind of item (Potions, Bags, Explosives ...). Enchantments are grouped by what they go on.
    /// </summary>
    private static string RecipeGroup(ForeverDbIndex x, RecipeData rc)
    {
        if (rc.Makes <= 0)
        {
            if (rc.Name.StartsWith("Tinker:", StringComparison.OrdinalIgnoreCase)) return "Tinkers";
            var m = System.Text.RegularExpressions.Regex.Match(rc.Name, @"^Enchant (.+?) - ");
            if (!m.Success) return "Other";
            return m.Groups[1].Value.ToLowerInvariant() switch
            {
                "2h weapon" or "two-handed weapon" => "Two-hand weapon enchantments",
                "boots" => "Boot enchantments",
                "gloves" => "Glove enchantments",
                "off-hand" => "Off-hand enchantments",
                var slot => $"{char.ToUpperInvariant(slot[0])}{slot[1..]} enchantments",
            };
        }

        int cls, sub, inv;
        if (x.Gear.TryGetValue(rc.Makes, out var g)) (cls, sub, inv) = (g.Class, g.Subclass, g.Slot);
        else if (GameIcons.Instance.ItemKinds.TryGetValue(rc.Makes, out var k)) (cls, sub, inv) = k;
        else return "Other";

        if (cls == 2) return "Weapons";
        if (cls == 4)
        {
            return (sub, inv) switch
            {
                (6, _) => "Shields",
                (5, _) => "Cosmetic clothing",
                (_, 16) => "Cloaks",
                (_, 4) => "Shirts",
                (_, 19) => "Tabards",
                (_, 2 or 11 or 12) => "Rings, necklaces and trinkets",
                (_, 23) => "Held in off hand",
                (7 or 8 or 9, _) => "Relics (librams, idols, totems)",
                (>= 1 and <= 4, _) => $"{ItemTypes.Type(4, sub)} armor",
                _ => "Other",
            };
        }
        return ItemTypes.Type(cls, sub) switch
        {
            null => "Other",
            "Potion" => "Potions",
            "Elixir" => "Elixirs",
            "Flask" => "Flasks",
            "Scroll" => "Scrolls",
            "Bandage" => "Bandages",
            "Item enhancement" => "Item enhancements",
            "Consumable" => "Consumables",
            "Quest item" => "Quest items",
            "Key" => "Keys",
            "Holiday item" => "Holiday items",
            "Enchanting material" => "Enchanting materials",
            "Herb" => "Herbs",
            "Quiver" => "Quivers",
            "Ammo pouch" => "Ammo pouches",
            "Elemental" => "Elemental materials",
            var t when cls == 9 => "Recipes and plans",
            "Bag" or "Soul bag" or "Herb bag" or "Enchanting bag" => "Bags",
            "Explosive" => "Explosives",
            "Device" => "Devices",
            "Reagent" => "Reagents",
            "Mount" => "Mounts",
            "Companion pet" => "Pets",
            "Miscellaneous" or "Junk" => "Other",
            var type => type,
        };
    }

    /// <summary>Recipes by type: what's worn or wielded first (weapons, then armor heaviest first), then the rest A to Z, then "Other".</summary>
    private static int GroupOrder(string group) => group switch
    {
        "Weapons" => 0,
        "Plate armor" => 1,
        "Mail armor" => 2,
        "Leather armor" => 3,
        "Cloth armor" => 4,
        "Shields" => 5,
        "Cloaks" => 6,
        "Rings, necklaces and trinkets" => 7,
        "Held in off hand" => 8,
        "Relics (librams, idols, totems)" => 9,
        "Shirts" => 10,
        "Tabards" => 11,
        "Cosmetic clothing" => 12,
        _ when group.EndsWith(" enchantments", StringComparison.Ordinal) => 13,
        "Other" => 100,
        _ => 50,
    };

    /// <summary>Dungeons grouped by the level you can start them at.</summary>
    private static string DungeonBracket(int levelLo) => levelLo switch
    {
        <= 0 => "Level 60",
        < 30 => "Levels 10–29",
        < 45 => "Levels 30–44",
        < 60 => "Levels 45–59",
        _ => "Level 60",
    };

    private static string Pluralize(string className) => className switch
    {
        "Priest" or "Mage" or "Rogue" or "Warrior" or "Paladin" or "Hunter" or "Shaman" or "Warlock" or "Druid" => className + "s",
        _ => className,
    };

    // ---------------------------------------------------------------- profession pages

    /// <summary>The first spell id Forever gives its own new spells and recipes (First Aid's potions are 1,244,431 on).</summary>
    private const int ForeverSpellIds = 1_000_000;

    /// <summary>"150–215", or "300" when every recipe in the group is learned at the same skill.</summary>
    private static string SkillSpan(int lo, int hi) =>
        lo == hi ? lo.ToString(CultureInfo.InvariantCulture) : $"{lo.ToString(CultureInfo.InvariantCulture)}–{hi.ToString(CultureInfo.InvariantCulture)}";

    private static EntityPage ProfessionPage(PageContext c, EntityRecord r)
    {
        var x = c.X;
        var page = NewPage(r);
        var (_, name, kind) = ProfessionList.First(p => p.Id == r.Id);
        page.Icon = ProfessionIcon(name);
        page.ShowIcon = page.Icon is not null;
        page.Tags.Add(new PageTag { Text = $"{kind} profession", Tone = Tone.Accent });

        // A recipe ForeverDB has no learning skill for (Forever's new ones) is placed by where it turns yellow, which
        // is at or above the skill you learn it at, rather than at 0 among the first recipes.
        int SkillOf(RecipeData rc) =>
            rc.Skill > 0 ? rc.Skill : SkillUpData.Instance.Recipes.TryGetValue(rc.Spell, out var up) ? up.Yellow : 0;
        var recipes = x.Recipes.Values.Where(rc => rc.Profession == name).OrderBy(SkillOf).ThenBy(rc => rc.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var newCount = recipes.Count(rc => rc.IsNew);
        if (newCount > 0) page.Tags.Add(new PageTag { Text = $"{newCount} new in Forever", Tone = Tone.New });

        page.Summary = recipes.Count > 0
            ? Sentence($"{Plural(recipes.Count, "recipe")}, from skill {recipes.Where(rc => SkillOf(rc) > 0).Select(SkillOf).DefaultIfEmpty(0).Min()} to {recipes.Max(SkillOf)}.")
            : Sentence(kind == "Gathering" ? $"{name} gathers materials; it has no recipes of its own." : "No recipes recorded yet.");

        PageRow RecipeRow(RecipeData rc)
        {
            var row = c.Row(EntityKind.Spell, rc.Spell, rc.Skill > 0 ? rc.Skill.ToString(CultureInfo.InvariantCulture) : null);
            if (rc.Makes > 0)
            {
                row.Tone = ItemTone(x, rc.Makes);
                row.Sub = ItemKindText(x, rc.Makes);
                row.Icon = ItemIcon(rc.Makes) ?? row.Icon;
            }
            if (StatusNote(rc.Status) is { } status) row.Sub = row.Sub is null ? status : $"{row.Sub} · {status}";
            if (rc.IsNew) row.Badge = "New";
            row.Tag = SkillUpData.Text(rc.Spell);
            if (SkillUpData.Instance.Recipes.TryGetValue(rc.Spell, out var up) && up.Grey > 0)
                row.Marks = new List<int> { Math.Max(rc.Skill, 0), up.Yellow, (up.Yellow + up.Grey) / 2, up.Grey };
            if (rc.Skill <= 0 && row.Tag is not null) row.Sub = row.Sub is null ? "learning skill not known" : $"{row.Sub} · learning skill not known";
            return row;
        }

        // By skill rank: Apprentice to Master.
        var byRank = new PageTab { Title = "Skill rank" };
        foreach (var (title, lo, hi) in new[] { ("Apprentice", 0, 74), ("Journeyman", 75, 149), ("Expert", 150, 224), ("Artisan", 225, 299), ("Master", 300, int.MaxValue) })
        {
            var list = recipes.Where(rc => SkillOf(rc) >= lo && SkillOf(rc) <= hi).ToList();
            if (list.Count == 0) continue;
            var section = new PageSection
            {
                Title = title,
                Aside = $"{Plural(list.Count, "recipe")} · skill {SkillSpan(list.Min(SkillOf), list.Max(SkillOf))}",
                Kind = SectionKind.SkillBars,
                ShowFirst = 10,
            };
            foreach (var rc in list) section.Rows.Add(RecipeRow(rc));
            byRank.Sections.Add(section);
        }

        // By type: what it makes (plate armor, potions, bags ...), A to Z, each by skill.
        var byType = new PageTab { Title = "Type" };
        foreach (var group in recipes.GroupBy(rc => RecipeGroup(x, rc)).OrderBy(g => GroupOrder(g.Key)).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            var list = group.ToList();
            var section = new PageSection
            {
                Title = group.Key,
                Aside = $"{Plural(list.Count, "recipe")} · skill {SkillSpan(list.Min(SkillOf), list.Max(SkillOf))}",
                Kind = SectionKind.SkillBars,
                ShowFirst = 10,
            };
            foreach (var rc in list) section.Rows.Add(RecipeRow(rc));
            byType.Sections.Add(section);
        }

        if (recipes.Count > 0)
            page.Sections.Add(new PageSection { Title = "Recipes", Kind = SectionKind.Switch, Tabs = new List<PageTab> { byRank, byType } });

        page.Facts.Add(new PageFact { Label = "Kind", Value = kind });
        if (recipes.Count > 0)
        {
            page.Facts.Add(new PageFact { Label = "Recipes", Value = recipes.Count.ToString(CultureInfo.InvariantCulture) });
            var trainer = recipes.Count(rc => rc.LearnedFrom == "t");
            if (trainer > 0) page.Facts.Add(new PageFact { Label = "From a trainer", Value = trainer.ToString(CultureInfo.InvariantCulture) });
            var fromItems = recipes.Count(rc => rc.LearnedFrom.StartsWith('i'));
            if (fromItems > 0) page.Facts.Add(new PageFact { Label = "From recipe items", Value = fromItems.ToString(CultureInfo.InvariantCulture) });
        }
        return page;
    }

    // ---------------------------------------------------------------- lists to browse

    private static IEnumerable<EntityPage> DirectoryPages(PageContext c)
    {
        var x = c.X;

        // Zones by continent, lowest level first.
        var zones = new EntityPage { Kind = EntityKind.Directory, Id = ZonesDirectory, Title = "Zones" };
        var zoneData = x.Table("zoneData");
        string Continent(int map) => zoneData?.String((long)map)?.Split('|') is { } f ? ForeverDbIndex.At(f, 0) switch
        {
            "0" => "Eastern Kingdoms",
            "1" => "Kalimdor",
            _ => "Elsewhere",
        } : "Elsewhere";
        // Your faction's zones and the ones both use, by continent; the other faction's zones in a list of their own
        // at the end (each faction sees the other's).
        var zoneList = x.Zones.Where(z => c.Exists(EntityKind.Zone, z.Id)).ToList();
        zones.Summary = Sentence("Your faction's zones and the contested ones, by continent and level. Pick one to see its quests, rare spawns and dungeons.");
        static string? OneSide(string? side) => side?.Trim().ToUpperInvariant() switch { "A" => "A", "H" => "H", _ => null };
        PageRow ZoneRow((int Id, string Name, int Lo, int Hi, string? Side) z, bool showSide)
        {
            var row = c.Row(EntityKind.Zone, z.Id, z.Lo > 0 ? LevelRange(z.Lo, z.Hi) : null);
            var isCity = z.Lo <= 0 && OneSide(z.Side) is not null;
            row.Sub = isCity ? "City" : OneSide(z.Side) is null ? (string.Equals(z.Side, "C", StringComparison.OrdinalIgnoreCase) ? "Contested" : null) : null;
            if (showSide && ForeverDbIndex.SideName(z.Side) is { } name) row.Sub = isCity ? $"{name} city" : name;
            return row;
        }
        IEnumerable<(int Id, string Name, int Lo, int Hi, string? Side)> ByLevel(IEnumerable<(int Id, string Name, int Lo, int Hi, string? Side)> list) =>
            list.OrderBy(z => z.Lo <= 0 ? 999 : z.Lo).ThenBy(z => z.Name, StringComparer.OrdinalIgnoreCase);
        bool IsCity((int Id, string Name, int Lo, int Hi, string? Side) z) => z.Lo <= 0 && OneSide(z.Side) is not null;
        foreach (var group in zoneList.Where(z => !IsCity(z)).GroupBy(z => Continent(z.Id)).OrderBy(g => g.Key switch { "Eastern Kingdoms" => 0, "Kalimdor" => 1, _ => 2 }))
        {
            var section = new PageSection { Title = group.Key, CountNoun = "zone" };
            foreach (var z in ByLevel(group))
            {
                var row = ZoneRow(z, showSide: false);
                row.Side = OneSide(z.Side);
                section.Rows.Add(row);
            }
            zones.Sections.Add(section);
        }
        var cities = new PageSection { Title = "Cities", CountNoun = "city" };
        foreach (var z in zoneList.Where(IsCity).OrderBy(z => z.Name, StringComparer.OrdinalIgnoreCase))
        {
            var row = ZoneRow(z, showSide: false);
            row.Sub = null;
            row.Side = OneSide(z.Side);
            cities.Rows.Add(row);
        }
        if (cities.Rows.Count > 0) zones.Sections.Add(cities);
        foreach (var (side, title, showTo) in new[] { ("A", "Alliance zones", "H"), ("H", "Horde zones", "A") })
        {
            var section = new PageSection { Title = title, CountNoun = "zone", ShowTo = showTo, ShowFirst = 0 };
            foreach (var z in ByLevel(zoneList.Where(z => OneSide(z.Side) == side))) section.Rows.Add(ZoneRow(z, showSide: false));
            if (section.Rows.Count > 0) zones.Sections.Add(section);
        }
        yield return zones;

        // Dungeons and raids, each its own list, by level. Raids Forever hasn't opened go last, under their own heading.
        var instances = x.Instances.Values.Where(i => c.Exists(EntityKind.Instance, i.Id)).ToList();
        foreach (var (id, title, raid) in new[] { (DungeonsDirectory, "Dungeons", false), (RaidsDirectory, "Raids", true) })
        {
            var list = instances.Where(i => (i.Kind == "raid") == raid).OrderBy(i => i.LevelLo <= 0 ? 999 : i.LevelLo).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
            var open = list.Where(i => i.Status is null).ToList();
            var page = new EntityPage { Kind = EntityKind.Directory, Id = id, Title = title };
            PageRow InstanceRow(InstanceData inst)
            {
                var row = c.Row(EntityKind.Instance, inst.Id, inst.LevelLo > 0 ? LevelRange(inst.LevelLo, inst.LevelHi) : null);
                var bosses = inst.Bosses.Count > 0 ? inst.Bosses.Count : inst.BossNamesFromClient.Count;
                row.Sub = string.Join(" · ", new[] { inst.ZoneName, bosses > 0 ? Plural(bosses, "boss", "bosses") : "Bosses not known yet" }.Where(s => !string.IsNullOrWhiteSpace(s)));
                return row;
            }
            if (!raid)
            {
                page.Summary = Sentence($"{Plural(open.Count, "dungeon")} in Forever, by level. Pick one to see its bosses, what each drops and its quests.");
                foreach (var group in open.GroupBy(i => DungeonBracket(i.LevelLo)))
                {
                    var section = new PageSection { Title = group.Key, CountNoun = "dungeon" };
                    foreach (var inst in group) section.Rows.Add(InstanceRow(inst));
                    page.Sections.Add(section);
                }
            }
            else
            {
                var announced = ForeverDbIndex.AnnouncedRaids.Where(a => !list.Any(i => string.Equals(i.Name, a.Name, StringComparison.OrdinalIgnoreCase))).ToList();
                var opens = DateTime.Today < ForeverDbIndex.RaidsOpen ? "Opens 9 December" : "Not in the data yet";
                page.Summary = Sentence($"{Plural(open.Count + announced.Count, "raid")} in Forever. Pick one to see its bosses and what each drops.");
                var inForever = new PageSection { Title = "In Forever", CountNoun = "raid" };
                foreach (var a in announced)
                {
                    var row = new PageRow
                    {
                        Text = a.Name,
                        Sub = $"{a.Where} · {a.Size} players · {Plural(a.Bosses, "boss", "bosses")} · {opens}",
                        Detail = "60",
                        Link = c.ZoneByName.TryGetValue(a.Zone, out var zoneId) ? new PageLink(EntityKind.Zone, zoneId) : null,
                    };
                    inForever.Rows.Add(row);
                }
                foreach (var inst in open.OrderBy(i => i.Size).ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
                {
                    var row = InstanceRow(inst);
                    if (inst.Size > 0) row.Sub += $" · {inst.Size} players";
                    if (ForeverDbIndex.RaidOpening is { } opensOn) row.Sub += $" · {opensOn}";
                    inForever.Rows.Add(row);
                }
                if (inForever.Rows.Count > 0) page.Sections.Add(inForever);
                var later = new PageSection
                {
                    Title = "Not in Forever yet", CountNoun = "raid", ShowFirst = 0,
                    Note = "Classic raids that are in the game's files but not open in Forever. Their loot is Classic's.",
                };
                foreach (var inst in list.Where(i => i.Status is not null).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
                {
                    var row = InstanceRow(inst);
                    if (inst.Size > 0) row.Sub += $" · {inst.Size} players";
                    later.Rows.Add(row);
                }
                if (later.Rows.Count > 0) page.Sections.Add(later);
            }
            yield return page;
        }

        var classes = new EntityPage { Kind = EntityKind.Directory, Id = ClassesDirectory, Title = "Classes" };
        classes.Summary = Sentence("Each class's spells by level, its class quests, and the armor and weapons it can use.");
        var classSection = new PageSection { Title = "Classes" };
        foreach (var (id, _, _) in ClassList().OrderBy(cl => cl.Name, StringComparer.Ordinal))
            if (c.Exists(EntityKind.Class, id)) classSection.Rows.Add(c.Row(EntityKind.Class, id, null, null));
        foreach (var row in classSection.Rows) row.Sub = c.Records[(EntityKind.Class, row.Link!.Id)].Subtitle?.Replace("Class · ", string.Empty);
        classes.Sections.Add(classSection);
        yield return classes;

        var professions = new EntityPage { Kind = EntityKind.Directory, Id = ProfessionsDirectory, Title = "Professions" };
        professions.Summary = Sentence("Every recipe by skill, with what it makes, what it needs and where to learn it.");
        foreach (var kind in new[] { "Crafting", "Gathering", "Secondary" })
        {
            var section = new PageSection { Title = kind };
            foreach (var (id, _, k) in ProfessionList.Where(p => p.Kind == kind).OrderBy(p => p.Name, StringComparer.Ordinal))
            {
                var row = c.Row(EntityKind.Profession, id);
                row.Detail = x.Recipes.Values.Count(rc => rc.Profession == row.Text) is > 0 and var n ? Plural(n, "recipe") : null;
                section.Rows.Add(row);
            }
            professions.Sections.Add(section);
        }
        yield return professions;
    }
}
