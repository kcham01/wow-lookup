using System.Globalization;
using System.Text.RegularExpressions;
using WowLookup.Core.Pages;

namespace WowLookup.Core.ForeverDb;

public static partial class ForeverDbImporter
{
    /// <summary>Most quests listed before and after a quest in its chain.</summary>
    private const int MaxChain = 30;

    /// <summary>An item players saw drop from this many sources or more is a common drop, not a quest item.</summary>
    private const int GenericDropSources = 100;

    private sealed record BossDrop(int Instance, int Npc, string BossName, double Chance, string Source, int Kills);

    /// <summary>Indexes built once and shared by every page.</summary>
    private sealed class PageContext
    {
        public required ForeverDbIndex X;
        public required Dictionary<(EntityKind, int), EntityRecord> Records;
        public readonly Dictionary<int, List<BossDrop>> BossDrops = new();                  // item -> bosses
        public readonly Dictionary<int, List<int>> MadeBy = new();                          // item -> recipes
        public readonly Dictionary<int, List<(int Recipe, int Count)>> UsedIn = new();       // item -> recipes
        public readonly Dictionary<(EntityKind, int), List<int>> Starts = new();             // npc/object/item -> quests
        public readonly Dictionary<(EntityKind, int), List<int>> Ends = new();
        public readonly Dictionary<(EntityKind, int), List<(int Quest, int Count)>> ObjectiveOf = new();
        public readonly Dictionary<(EntityKind, int), List<(int Item, double? Chance, string Source)>> QuestItemsFrom = new();
        public readonly Dictionary<int, List<(int Quest, string Relation)>> Next = new();    // quest -> later quests
        public readonly Dictionary<int, List<(int Quest, string Relation)>> Previous = new(); // quest -> earlier quests
        public readonly Dictionary<string, List<int>> QuestsByTitle = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<string, int> ZoneByName = new(StringComparer.OrdinalIgnoreCase);
        public readonly Dictionary<int, int> ChainLengths = new();

        /// <summary>NPCs by the last word of their name ("Darkhound"), for "Other darkhounds here".</summary>
        public readonly Dictionary<string, List<int>> NpcsByLastWord = new(StringComparer.Ordinal);

        /// <summary>Creatures and objects by name, for sources ForeverDB names without a number. Only names that belong to one thing.</summary>
        public readonly Dictionary<string, PageLink?> SourceByName = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Items players saw drop, by the source's name (ForeverDB names a drop's source but doesn't number it).</summary>
        public readonly Dictionary<string, List<(int Item, double Chance, int Corpses, string Source)>> DropsBySource = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>A link for a creature or object known only by name, when exactly one has that name.</summary>
        public PageLink? SourceLink(string name) => SourceByName.GetValueOrDefault(name);

        public string? Name(EntityKind kind, int id) => Records.TryGetValue((kind, id), out var r) ? r.Name : null;

        public bool Exists(EntityKind kind, int id) => Records.ContainsKey((kind, id));

        public PageRow Row(EntityKind kind, int id, string? detail = null, string? tag = null, int indent = 0)
        {
            var name = Name(kind, id);
            var row = new PageRow
            {
                Text = name ?? kind switch
                {
                    EntityKind.Object => $"An object no database names (ID {id})",
                    EntityKind.Npc => $"A creature no database names (ID {id})",
                    _ => $"Unknown {KindLabel(kind).ToLowerInvariant()} (ID {id})",
                },
                Link = name is null ? null : new PageLink(kind, id),
                Detail = detail,
                Tag = tag,
                Indent = indent,
            };
            switch (kind)
            {
                case EntityKind.Item:
                    row.Tone = ItemTone(X, id);
                    row.Sub = ItemKindText(X, id);
                    row.Icon = ItemIcon(id);
                    row.Side = ForeverDbIndex.ItemSide(id);
                    break;
                case EntityKind.Quest when X.Quests.TryGetValue(id, out var quest):
                    row.Side = QuestSide(quest);
                    row.Level = quest.Level;
                    row.Classes = quest.Classes;
                    break;
                case EntityKind.Npc:
                    row.Side = ForeverDbIndex.NpcSide(id);
                    row.Icon = PortraitData.IconFor(id);
                    if (NpcLevel(X, id) is { } level) row.Sub = $"Level {level}";
                    break;
                case EntityKind.Spell:
                    row.Icon = SpellIcon(X, id);
                    break;
                case EntityKind.Class when ClassList().FirstOrDefault(c => c.Id == id) is { Token.Length: > 0 } cls:
                    row.Icon = ClassIcon(cls.Token);
                    break;
                case EntityKind.Profession when ProfessionList.FirstOrDefault(p => p.Id == id) is { Name: not null } prof:
                    row.Icon = ProfessionIcon(prof.Name);
                    break;
            }
            return row;
        }

        public string? QuestLine(int id) =>
            X.Quests.TryGetValue(id, out var q) ? QuestSubtitle(q) : null;
    }

    /// <summary>"A" or "H" for a quest only one faction can take.</summary>
    private static string? QuestSide(QuestData q) => ForeverDbIndex.SideName(q.Side) switch
    {
        "Alliance" => "A",
        "Horde" => "H",
        _ => null,
    };

    private static string KindLabel(EntityKind kind) => kind switch
    {
        EntityKind.Npc => "NPC",
        EntityKind.Instance => "Instance",
        _ => kind.ToString(),
    };

    private static List<EntityPage> BuildPages(ForeverDbIndex x, List<EntityRecord> records)
    {
        var c = new PageContext { X = x, Records = records.ToDictionary(r => (r.Kind, r.Id)) };
        PrepareIndexes(c);

        var pages = new List<EntityPage>(records.Count);
        foreach (var record in records)
        {
            var page = record.Kind switch
            {
                EntityKind.Item => ItemPage(c, record),
                EntityKind.Npc => NpcPage(c, record),
                EntityKind.Object => ObjectPage(c, record),
                EntityKind.Quest => QuestPage(c, record),
                EntityKind.Zone => ZonePage(c, record),
                EntityKind.Instance => InstancePage(c, record),
                EntityKind.Spell => SpellPage(c, record),
                EntityKind.Class => ClassPage(c, record),
                EntityKind.Profession => ProfessionPage(c, record),
                _ => null,
            };
            if (page is null) continue;
            page.Sections.RemoveAll(s => s.Rows.Count == 0 && string.IsNullOrEmpty(s.Note) && s.Tabs is not { Count: > 0 });
            pages.Add(page);
        }
        pages.AddRange(DirectoryPages(c));
        return pages;
    }

    private static EntityPage NewPage(EntityRecord r) => new() { Kind = r.Kind, Id = r.Id, Title = r.Name, Subtitle = r.Subtitle };

    private static void PrepareIndexes(PageContext c)
    {
        var x = c.X;

        foreach (var (id, name, _, _, _) in x.Zones) c.ZoneByName.TryAdd(name, id);
        foreach (var (key, record) in c.Records)
            if (key.Item1 == EntityKind.Npc && LastWord(record.Name) is { } word) c.NpcsByLastWord.GetOrAdd(word).Add(key.Item2);

        // When several creatures or objects share a name, the one placed in the world is the one players meet;
        // if that still leaves more than one, the name is ambiguous and gets no link.
        var candidates = new Dictionary<string, List<(PageLink Link, bool Placed)>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (kind, names, spots) in new[] { (EntityKind.Npc, x.NpcNames, x.NpcSpots), (EntityKind.Object, x.ObjectNames, x.ObjectSpots) })
        {
            foreach (var (id, name) in names)
                if (c.Exists(kind, id)) candidates.GetOrAdd(name).Add((new PageLink(kind, id), spots.ContainsKey(id)));
        }
        foreach (var (name, list) in candidates)
        {
            var placed = list.Where(l => l.Placed).ToList();
            c.SourceByName[name] = list.Count == 1 ? list[0].Link : placed.Count == 1 ? placed[0].Link : null;
        }

        // Some things drop from items you open (Treat Bag, Sealed Craftsman's Writ): those count when no creature or object has the name.
        var itemByName = new Dictionary<string, PageLink?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, name) in x.ItemNames)
        {
            if (!c.Exists(EntityKind.Item, id) || c.SourceByName.ContainsKey(name)) continue;
            itemByName[name] = itemByName.ContainsKey(name) ? null : new PageLink(EntityKind.Item, id);
        }
        foreach (var (name, link) in itemByName) c.SourceByName[name] = link;

        // What each named source drops, for creature and object pages.
        if (x.Table("items") is { } itemFacts)
        {
            foreach (var (item, value) in itemFacts.IntegerEntries())
            {
                if (item is <= 0 or > int.MaxValue || !c.Exists(EntityKind.Item, (int)item)) continue;
                var facts = ItemFactSet.Parse(value as string, x.Professions);
                if (facts.DropSource is { Length: > 0 } source)
                    c.DropsBySource.GetOrAdd(source).Add(((int)item, facts.DropChance, 0, facts.DropClassic ? Source.Classic : Source.Players));
            }
        }
        foreach (var (item, drops) in x.CommunityDrops)
        {
            if (!c.Exists(EntityKind.Item, item)) continue;
            foreach (var (source, chance, corpses) in drops)
            {
                var list = c.DropsBySource.GetOrAdd(source);
                if (!list.Any(d => d.Item == item)) list.Add((item, chance, corpses, Source.DropTables));
            }
        }

        // Boss loot: "item:pct:src[:h[:kills[:seen]]]"; src f = seen in Forever, c = Classic data; pct 0 = unknown.
        foreach (var inst in x.Instances.Values)
        {
            foreach (var (npc, bossName, loot) in inst.Bosses)
            {
                foreach (var entry in ParseLoot(loot))
                    c.BossDrops.GetOrAdd(entry.Item).Add(new BossDrop(inst.Id, npc, bossName, entry.Chance, entry.Source, entry.Kills));
            }
        }

        foreach (var r in x.Recipes.Values)
        {
            if (r.Makes > 0) c.MadeBy.GetOrAdd(r.Makes).Add(r.Spell);
            foreach (var (item, count) in r.Reagents) c.UsedIn.GetOrAdd(item).Add((r.Spell, count));
        }

        foreach (var q in x.Quests.Values)
        {
            c.QuestsByTitle.GetOrAdd(q.Title!.Trim()).Add(q.Id);
            foreach (var who in Refs(q.Starts)) c.Starts.GetOrAdd(who).Add(q.Id);
            foreach (var who in Refs(q.Ends)) c.Ends.GetOrAdd(who).Add(q.Id);
            foreach (var (who, count) in Objectives(q.Objectives)) c.ObjectiveOf.GetOrAdd(who).Add((q.Id, count));
        }

        foreach (var (item, sources) in x.QuestItemSources)
        {
            foreach (var s in sources) c.QuestItemsFrom.GetOrAdd((s.Kind, s.Id)).Add((item, s.Chance, s.Source));
        }

        // Quest chain links, both ways. Each link remembers why it exists.
        void Link(int before, int after, string relation)
        {
            if (before == after || !x.Quests.ContainsKey(before) || !x.Quests.ContainsKey(after)) return;
            var next = c.Next.GetOrAdd(before);
            if (next.Any(n => n.Quest == after)) return;
            next.Add((after, relation));
            c.Previous.GetOrAdd(after).Add((before, relation));
        }

        foreach (var q in x.Quests.Values)
        {
            foreach (var p in q.ConfirmedPrevious) Link(p, q.Id, "confirmed in Forever");
            foreach (var p in q.NeedsAll) Link(p, q.Id, q.NeedsAll.Count > 1 ? "needs all of these" : "required");
            foreach (var p in q.NeedsOne) Link(p, q.Id, "either one");
            if (q.BreadcrumbFor > 0) Link(q.Id, q.BreadcrumbFor, "optional lead-in");
        }
        foreach (var (quest, helpers) in x.DuringQuests)
        {
            foreach (var h in helpers) Link(quest, h, "while the first is in your log");
        }
    }

    private static IEnumerable<(int Item, double Chance, string Source, int Kills)> ParseLoot(string loot)
    {
        foreach (var entry in loot.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = entry.Split(':');
            var item = ForeverDbIndex.ParseInt(ForeverDbIndex.At(p, 0));
            if (item <= 0) continue;
            double.TryParse(ForeverDbIndex.At(p, 1), NumberStyles.Float, CultureInfo.InvariantCulture, out var chance);
            var source = ForeverDbIndex.At(p, 2) == "f" ? Source.Forever : Source.Classic;
            yield return (item, chance, source, ForeverDbIndex.ParseInt(ForeverDbIndex.At(p, 4)));
        }
    }

    /// <summary>Read "n197 o123 i456" into links (n creature, o object, i item).</summary>
    private static IEnumerable<(EntityKind, int)> Refs(string? codes)
    {
        if (string.IsNullOrWhiteSpace(codes)) yield break;
        foreach (var code in codes.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (code.Length < 2) continue;
            var id = ForeverDbIndex.ParseInt(code[1..]);
            if (id <= 0) continue;
            switch (code[0])
            {
                case 'n': yield return (EntityKind.Npc, id); break;
                case 'o': yield return (EntityKind.Object, id); break;
                case 'i': yield return (EntityKind.Item, id); break;
            }
        }
    }

    /// <summary>Read objectives "c6:10;i182:1;o15885:1;a178" (c creature, i item, o object, a area).</summary>
    private static IEnumerable<((EntityKind, int) Ref, int Count)> Objectives(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.Length < 2) continue;
            var p = part[1..].Split(':');
            var id = ForeverDbIndex.ParseInt(p[0]);
            var count = p.Length > 1 ? ForeverDbIndex.ParseInt(p[1]) : 1;
            if (id <= 0) continue;
            switch (part[0])
            {
                case 'c': yield return ((EntityKind.Npc, id), count); break;
                case 'o': yield return ((EntityKind.Object, id), count); break;
                case 'i': yield return ((EntityKind.Item, id), count); break;
            }
        }
    }

    // ---------------------------------------------------------------- items

    private static EntityPage ItemPage(PageContext c, EntityRecord r)
    {
        var x = c.X;
        var page = NewPage(r);
        var facts = ItemFactSet.Parse(x.ItemFacts(r.Id), x.Professions, x.RepRanks);
        var gear = x.Gear.GetValueOrDefault(r.Id);
        var finder = x.GearItems.GetValueOrDefault(r.Id);

        page.ShowIcon = true;
        page.Icon = ItemIcon(r.Id);
        page.TitleTone = ItemTone(x, r.Id);
        if (x.ItemQuality.TryGetValue(r.Id, out var quality) && ItemTypes.Quality(quality) is { } qualityName)
            page.Tags.Add(new PageTag { Text = qualityName, Tone = QualityTone(quality) });
        if (ItemKindText(x, r.Id) is { } kindText) page.Tags.Add(new PageTag { Text = kindText });
        // ForeverDB's gear table (Forever's tooltips) first, then the Forever client's item table, which fills items
        // ForeverDB has no level for (Explosive Arrow 37). Where the two disagree it's logged in docs/data-audit.md.
        var requiredLevel = gear?.RequiredLevel
                            ?? ItemTooltips.Instance.Items.GetValueOrDefault(r.Id)?.RequiredLevel
                            ?? (FallbackNames.Instance.ItemKinds.TryGetValue(r.Id, out var k) ? k.RequiredLevel : 0);
        if (requiredLevel > 1) page.Tags.Add(new PageTag { Text = $"Requires level {requiredLevel}" });
        if (finder?.Unique == true) page.Tags.Add(new PageTag { Text = "Unique" });
        if (facts.IsNew || finder?.New == true) page.Tags.Add(new PageTag { Text = "New in Forever", Tone = Tone.New });
        else if (facts.IsChanged) page.Tags.Add(new PageTag { Text = "Changed in Forever", Tone = Tone.New });
        if ((finder?.Side is { Length: > 0 } fs ? fs : ForeverDbIndex.ItemSide(r.Id)) is { } itemSide && ForeverDbIndex.SideName(itemSide) is { } itemSideName)
            page.Tags.Add(new PageTag { Text = itemSideName, Tone = SideTone(itemSide) });

        // The in-game tooltip: armor, damage, stats and effects as the game lists them.
        page.Tooltip = ItemTooltip(x, r.Id, r.Name, page.TitleTone, gear, finder, requiredLevel);
        if (page.Tooltip is null && gear is not null)
        {
            if (gear.Dps > 0) page.Stats.Add(new PageStat { Label = "Damage per second", Value = gear.Dps.ToString("0.0", CultureInfo.InvariantCulture) });
            if (gear.Armor > 0) page.Stats.Add(new PageStat { Label = "Armor", Value = gear.Armor.ToString("N0", CultureInfo.InvariantCulture) });
        }
        if (gear is not null)
        {
            if (gear.Stats.Any(s => ItemTypes.Stat(s.Stat) is null))
                page.Facts.Add(new PageFact { Label = "Effects", Value = "It has effects this page doesn't list; see the tooltip in game" });

            if (x.UsableBy(gear) is { } usable)
            {
                var chips = new PageSection { Title = "Who can use it", Kind = SectionKind.Chips, Side = true };
                foreach (var (cls, from) in usable)
                    chips.Rows.Add(new PageRow { Text = cls, Detail = from > 1 ? $"from level {from}" : null });
                if (usable.Count == 0) chips.Note = "No class can use this type of item.";
                page.Sections.Add(chips);
            }
        }

        page.Summary = ItemSummary(c, r, facts);

        page.Facts.Add(new PageFact { Label = "Item ID", Value = r.Id.ToString(CultureInfo.InvariantCulture) });
        if (facts.IsNew) page.Facts.Add(new PageFact { Label = "Forever", Value = "New in Forever" });
        else if (facts.IsChanged) page.Facts.Add(new PageFact { Label = "Forever", Value = "Different from Classic" });
        if (x.SeasonOfDiscoveryNamedItems.Contains(r.Id))
            page.Facts.Add(new PageFact { Label = "Not confirmed in Forever", Value = "A Season of Discovery item: ForeverDB doesn't list it, so its name comes from Season of Discovery data" });
        if (x.NamedAfterRecipe.Contains(r.Id))
            page.Facts.Add(new PageFact { Label = "Name", Value = "From the recipe that makes it (a leftover from Season of Discovery): no game table or database names the item itself" });
        if (x.NamedByOtherDatabases.Contains(r.Id))
            page.Facts.Add(new PageFact { Label = "Name", Value = "From AllTheThings' and QuestieDB's Forever databases: neither ForeverDB nor the game's item tables name it" });
        if (x.ClassicQuality.Contains(r.Id))
            page.Facts.Add(new PageFact { Label = "Quality", Value = "From Classic: the game hides this item until players find it" });
        if (facts.Reputation is not null) page.Facts.Add(new PageFact { Label = "Reputation needed", Value = facts.Reputation });
        foreach (var s in finder?.Sources ?? new())
        {
            if (s.Kind == 'p' && ForeverDbIndex.ParseInt(s.Part(1)) is > 0 and var rank) page.Facts.Add(new PageFact { Label = "PvP", Value = $"Needs PvP rank {rank}" });
        }
        if (facts.DropsSeen > 0)
            page.Facts.Add(new PageFact
            {
                Label = "Seen dropping",
                Value = string.Create(CultureInfo.InvariantCulture, $"{facts.DropsSeen:N0} times by {facts.PlayersSeen:N0} players"),
            });

        // Quest rewards: the quest guide's and gear finder's lists, which number the quest.
        if (x.RewardedBy.TryGetValue(r.Id, out var rewardedBy))
        {
            var section = new PageSection { Title = "Quest reward" };
            foreach (var quest in rewardedBy.Where(q => c.Exists(EntityKind.Quest, q)).OrderBy(q => x.Quests[q].Level))
            {
                var row = c.Row(EntityKind.Quest, quest, c.QuestLine(quest));
                if (x.QuestGuides.TryGetValue(quest, out var g) && g.Choices.Any(ch => ch.Item == r.Id)) row.Tag = "one of a choice";
                section.Rows.Add(row);
            }
            if (section.Rows.Count > 0) page.Sections.Add(section);
        }

        // Where to get it: bosses, the world, vendors, crafting, quests.
        if (c.BossDrops.TryGetValue(r.Id, out var bossDrops))
        {
            var section = new PageSection { Title = "Dropped by bosses" };
            foreach (var d in bossDrops.OrderByDescending(d => d.Chance))
            {
                var row = d.Npc > 0 ? c.Row(EntityKind.Npc, d.Npc) : new PageRow { Text = d.BossName };
                row.Text = d.BossName;
                row.Detail = DropDetail(d.Chance, d.Kills);
                if (d.Chance > 0) row.Chance = d.Chance;
                if (x.Instances.TryGetValue(d.Instance, out var inst))
                    row.Sub = inst.LevelLo > 0 ? $"{inst.Name} · levels {LevelRange(inst.LevelLo, inst.LevelHi)}" : inst.Name;
                row.Tag = d.Source;
                section.Rows.Add(row);
            }
            page.Sections.Add(section);
        }

        // A quest item gets one list of what drops it (below), not this one as well.
        if ((facts.DropSource is not null || x.CommunityDrops.ContainsKey(r.Id)) && !x.QuestItemSources.ContainsKey(r.Id))
        {
            var section = new PageSection { Title = "Drops in the world" };
            // A boss drop listed above isn't repeated here with Classic's chance.
            var bossNames = bossDrops?.Select(b => b.BossName).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? new HashSet<string>();
            if (facts.DropSource is not null && !bossNames.Contains(facts.DropSource))
            {
                section.Rows.Add(new PageRow
                {
                    Text = SourceText(facts.DropSource),
                    Link = c.SourceLink(facts.DropSource),
                    Detail = facts.DropChance > 0 ? Percent(facts.DropChance) : "chance unknown",
                    Tag = facts.DropClassic ? Source.Classic : Source.Players,
                });
                if (facts.DropSources > 1)
                    section.Note = string.Create(CultureInfo.InvariantCulture, $"{facts.DropSources:N0} creatures and containers drop this. ForeverDB lists the likeliest one.");
            }
            if (x.CommunityDrops.TryGetValue(r.Id, out var community))
            {
                foreach (var (name, chance, corpses) in community.OrderByDescending(d => d.Chance).Take(10))
                {
                    if (facts.DropSource == name || bossNames.Contains(name)) continue;
                    section.Rows.Add(new PageRow { Text = SourceText(name), Link = c.SourceLink(name), Detail = DropDetail(chance, corpses, "corpses"), Tag = Source.DropTables });
                }
            }
            page.Sections.Add(section);
        }

        // Classic's quest-item sources for common drops (cloth, leather, water) come from the game's shared loot
        // tables, so they read "100%" for guards and footlockers. Players measured those drops in Forever: past
        // GenericDropSources sources an item is a common drop, and Classic's list is left out.
        if (x.QuestItemSources.TryGetValue(r.Id, out var questSources)
            && questSources.Where(s => s.Source != Source.Classic || facts.DropSources < GenericDropSources).ToList() is { Count: > 0 } shown)
        {
            var section = new PageSection { Title = "Drops from" };
            if (shown.Any(s => s.Source == Source.Classic))
                section.Note = "Chances marked Classic data are from the original game and may differ in Forever.";
            var droppers = shown.GroupBy(s => (s.Kind, s.Id)).Select(g => g.OrderByDescending(s => s.Chance ?? -1).First()).OrderByDescending(s => s.Chance ?? -1).ToList();
            foreach (var s in droppers)
                section.Rows.Add(c.Row(s.Kind, s.Id, s.Chance is > 0 ? DropDetail(s.Chance.Value, s.Corpses, "corpses") : null, s.Source));
            page.Sections.Add(section);

            // The map: where all of them are, each in its own colour, on the zone most of them share.
            var placed = droppers.Select(d => (Drop: d, Spawns: x.SpawnPoints(d.Kind, d.Id))).Where(t => t.Spawns.Count > 0).Take(MaxDroppers).ToList();
            if (page.Map is null && placed.Count > 0
                && placed.SelectMany(t => t.Spawns.Keys).Where(m => Maps.ZoneMaps.For(m) is not null).GroupBy(m => m).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key is int itemMap)
            {
                page.Map = new PageMap { Map = itemMap, Spawns = new List<PageSpawns>() };
                foreach (var (drop, spawns) in placed.Where(t => t.Spawns.ContainsKey(itemMap)))
                {
                    var sp = ToSpawns(c.Name(drop.Kind, drop.Id) ?? drop.Name ?? "a source", c.Exists(drop.Kind, drop.Id) ? new PageLink(drop.Kind, drop.Id) : null,
                        drop.Chance is > 0 ? $"{Percent(drop.Chance.Value)} drop chance" : null, itemMap, spawns[itemMap]);
                    if (drop.Kind == EntityKind.Npc) { sp.Icon = PortraitData.IconFor(drop.Id); sp.Level = NpcLevel(x, drop.Id); }
                    page.Map.Spawns.Add(sp);
                }
            }
        }

        if (x.SoldBy.TryGetValue(r.Id, out var vendors))
        {
            var section = new PageSection { Title = "Sold by" };
            foreach (var v in vendors.OrderBy(v => c.Name(EntityKind.Npc, v.Npc), StringComparer.OrdinalIgnoreCase))
            {
                var detail = Money(v.Price);
                if (v.Stack > 1) detail = $"{detail} for {v.Stack}".Trim();
                if (v.Limited) detail = $"{detail} · limited stock".Trim(' ', '·');
                var zone = x.NpcSpots.TryGetValue(v.Npc, out var spots) ? x.ZoneName(spots[0].Spot.Map) : null;
                section.Rows.Add(c.Row(EntityKind.Npc, v.Npc, detail, zone));
            }
            if (x.SoldCount.TryGetValue(r.Id, out var total) && total > vendors.Count)
                section.Note = string.Create(CultureInfo.InvariantCulture, $"Sold by {total:N0} vendors. ForeverDB lists {vendors.Count:N0} of them.");
            page.Sections.Add(section);
        }

        if (x.SpecialVendors.TryGetValue(r.Id, out var special))
        {
            var section = new PageSection { Title = "Faction and PvP vendors" };
            foreach (var v in special)
            {
                var row = v.Npc > 0 ? c.Row(EntityKind.Npc, v.Npc) : new PageRow();
                row.Text = v.VendorName;
                row.Detail = string.Join(" · ", new[] { v.Standing, Money(v.Price) }.Where(s => s.Length > 0));
                section.Rows.Add(row);
            }
            page.Sections.Add(section);
        }

        if (c.MadeBy.TryGetValue(r.Id, out var madeBy))
        {
            var section = new PageSection { Title = "Made with" };
            foreach (var spell in madeBy)
            {
                var recipe = x.Recipes[spell];
                var row = c.Row(EntityKind.Spell, spell, recipe.Skill > 0 ? $"{recipe.Profession} {recipe.Skill}" : recipe.Profession);
                row.Tag = StatusNote(recipe.Status);
                section.Rows.Add(row);
            }
            page.Sections.Add(section);
        }
        else if (facts.MadeBy is not null)
        {
            page.Sections.Add(new PageSection { Title = "Made with", Rows = { new PageRow { Text = facts.MadeBy } } });
        }

        if (x.ClassicMadeBy.TryGetValue(r.Id, out var classicMadeBy))
        {
            var section = new PageSection { Title = "Made in Classic with", Note = "These recipes made this item in Classic; in Forever they make something else." };
            foreach (var spell in classicMadeBy.Where(x.Recipes.ContainsKey))
                section.Rows.Add(c.Row(EntityKind.Spell, spell, x.Recipes[spell].Profession));
            if (section.Rows.Count > 0) page.Sections.Add(section);
        }

        if (facts.Quest is not null && !page.Sections.Any(s => s.Title == "Quest reward"))
        {
            var title = facts.Quest["From the quest ".Length..];
            var row = c.QuestsByTitle.TryGetValue(title, out var ids) && ids.Count == 1
                ? c.Row(EntityKind.Quest, ids[0], c.QuestLine(ids[0]))
                : new PageRow { Text = title };
            page.Sections.Add(new PageSection { Title = "Quest reward or quest item", Rows = { row } });
        }

        // What it's used for.
        if (c.UsedIn.TryGetValue(r.Id, out var usedIn))
        {
            var section = new PageSection { Title = "Used to make" };
            foreach (var (spell, count) in usedIn.OrderBy(u => x.Recipes[u.Recipe].Profession).ThenBy(u => x.Recipes[u.Recipe].Skill))
            {
                var recipe = x.Recipes[spell];
                var row = c.Row(EntityKind.Spell, spell, $"×{count}", recipe.Profession);
                row.Tag = StatusNote(recipe.Status) ?? row.Tag;
                section.Rows.Add(row);
            }
            page.Sections.Add(section);
        }

        if (c.ObjectiveOf.TryGetValue((EntityKind.Item, r.Id), out var neededFor))
        {
            var section = new PageSection { Title = "Needed for quests" };
            foreach (var (quest, count) in neededFor.Distinct())
                section.Rows.Add(c.Row(EntityKind.Quest, quest, count > 1 ? $"×{count}" : null, c.QuestLine(quest)));
            page.Sections.Add(section);
        }

        if (c.Starts.TryGetValue((EntityKind.Item, r.Id), out var starts))
            page.Sections.Add(QuestList(c, "Starts a quest", starts));

        // For a quest item, the quest it's for comes first: that's why you looked it up.
        if (page.Sections.FindIndex(s => s.Title == "Needed for quests") is var neededAt and > 0 && !page.Sections[neededAt].Side)
        {
            var needed = page.Sections[neededAt];
            page.Sections.RemoveAt(neededAt);
            page.Sections.Insert(page.Sections.FindIndex(s => !s.Side) is var firstMain and >= 0 ? firstMain : 0, needed);
        }
        return page;
    }

    /// <summary>One sentence on the easiest way to get an item, with its source linked.</summary>
    private static List<PageText> ItemSummary(PageContext c, EntityRecord r, ItemFactSet facts)
    {
        var x = c.X;
        PageText Link(EntityKind kind, int id, string? fallback = null) =>
            LinkText(c.Name(kind, id) ?? fallback ?? "unknown", c.Exists(kind, id) ? new PageLink(kind, id) : null);

        string Odds(double chance) => chance switch
        {
            <= 0 => string.Empty,
            >= 50 => $", {Percent(chance)} of the time",
            >= 1 => $", about 1 kill in {Math.Round(100 / chance).ToString(CultureInfo.InvariantCulture)}",
            _ => $", {Percent(chance)} of the time",
        };

        if (x.RewardedBy.TryGetValue(r.Id, out var quests) && quests.Where(q => c.Exists(EntityKind.Quest, q)).ToList() is { Count: > 0 } known)
        {
            var more = known.Count > 1 ? $" (and {Plural(known.Count - 1, "other quest")})" : string.Empty;
            return Sentence("A reward from ", Link(EntityKind.Quest, known[0]), more + ".");
        }
        // An item hundreds of creatures drop (cloth) isn't a boss's drop, even when a boss's loot table has it too.
        if (facts.DropSources < GenericDropSources
            && c.BossDrops.TryGetValue(r.Id, out var bosses) && bosses.OrderByDescending(b => b.Chance).First() is { } boss)
        {
            var bossText = boss.Npc > 0 ? Link(EntityKind.Npc, boss.Npc, boss.BossName) : LinkText(boss.BossName, null);
            bossText.Text = boss.BossName;
            return x.Instances.TryGetValue(boss.Instance, out var inst)
                ? Sentence("Drops from ", bossText, " in ", Link(EntityKind.Instance, inst.Id, inst.Name), Odds(boss.Chance) + ".")
                : Sentence("Drops from ", bossText, Odds(boss.Chance) + ".");
        }
        if (x.SoldBy.TryGetValue(r.Id, out var vendors) && vendors.Count > 0)
        {
            var v = vendors[0];
            var zone = x.NpcSpots.TryGetValue(v.Npc, out var spots) ? x.ZoneName(spots[0].Spot.Map) : null;
            var total = Math.Max(vendors.Count, x.SoldCount.GetValueOrDefault(r.Id));
            return Sentence("Sold by ", Link(EntityKind.Npc, v.Npc), zone is not null ? " in " : null,
                zone is not null ? LinkText(zone, c.ZoneByName.TryGetValue(zone, out var zid) ? new PageLink(EntityKind.Zone, zid) : null) : null,
                v.Price > 0 ? $" for {Money(v.Price)}" : null,
                total > 1 ? $", and by {Plural(total - 1, "other vendor")}." : ".");
        }
        if (c.MadeBy.TryGetValue(r.Id, out var recipes) && recipes.Count > 0)
        {
            var recipe = x.Recipes[recipes[0]];
            return Sentence("Made with ", Link(EntityKind.Spell, recipe.Spell), $", {Article(recipe.Profession)} {recipe.Profession} recipe" + (recipe.Skill > 0 ? $" (skill {recipe.Skill})." : "."));
        }
        // A quest item's own list has every creature that drops it, so its sentence counts those.
        if (IsQuestItem(x, r.Id) && QuestDroppers(x, r.Id, facts.DropSources) is { Count: > 0 } droppers)
        {
            var first = droppers[0];
            var odds = first.Chance is > 0 ? $" ({Percent(first.Chance.Value)})" : string.Empty;
            var more = droppers.Count > 1 ? $" and {Plural(droppers.Count - 1, "other creature")}" : string.Empty;
            if (c.ObjectiveOf.TryGetValue((EntityKind.Item, r.Id), out var forQuests) && forQuests.Distinct().ToList() is { Count: > 0 } needed
                && c.Exists(EntityKind.Quest, needed[0].Quest))
            {
                var (quest, count) = needed[0];
                return Sentence("Needed for ", Link(EntityKind.Quest, quest), (count > 1 ? $" (×{count})" : string.Empty)
                    + (needed.Count > 1 ? $" and {Plural(needed.Count - 1, "other quest")}" : string.Empty) + ". Drops from ",
                    Link(first.Kind, first.Id, first.Name), odds + more + ".");
            }
            return Sentence("A quest item that drops from ", Link(first.Kind, first.Id, first.Name), odds + more + ".");
        }
        if (facts.DropSource is { } source)
        {
            var link = c.SourceLink(source);
            var odds = facts.DropChance > 0 ? $" ({Percent(facts.DropChance)})" : string.Empty;
            var more = facts.DropSources > 1 ? $" and {Plural(facts.DropSources - 1, "other source")}" : string.Empty;
            return Sentence("Drops from ", LinkText(SourceText(source), link), odds + more + ".");
        }
        if (x.QuestItemSources.TryGetValue(r.Id, out var questSources) && questSources.OrderByDescending(s => s.Chance ?? -1).FirstOrDefault() is { } qs)
            return Sentence("A quest item that drops from ", Link(qs.Kind, qs.Id, qs.Name), qs.Chance is > 0 ? $" ({Percent(qs.Chance.Value)})." : ".");
        if (x.GearItems.TryGetValue(r.Id, out var finder))
        {
            foreach (var s in finder.Sources)
            {
                switch (s.Kind)
                {
                    case 'w': return Sentence("A random world drop.");
                    case 'x' when ForeverDbIndex.ParseInt(s.Part(1)) is > 0 and var box: return Sentence("Found in ", Link(EntityKind.Item, box, s.Part(2)), ".");
                    case 'o': return Sentence("Found in ", LinkText(s.Part(1), c.SourceLink(s.Part(1))), ".");
                    case 'r': return Sentence($"Bought with {s.Part(3)} reputation (needs {ReputationStanding(c, s)}).");
                    case 'p': return Sentence($"A PvP reward for rank {s.Part(1)}.");
                }
            }
        }
        if (facts.MadeBy is { } madeBy) return Sentence($"Made with {madeBy}.");
        return new List<PageText>();
    }

    private static string ReputationStanding(PageContext c, GearSource s)
    {
        var standing = ForeverDbIndex.ParseInt(s.Part(2));
        return standing >= 0 && standing < c.X.RepRanks.Length ? c.X.RepRanks[standing] : "enough standing";
    }

    private static string DropDetail(double chance, int count, string what = "kills")
    {
        if (chance <= 0) return "chance unknown";
        var text = Percent(chance);
        return count > 0 ? $"{text} over {count.ToString("N0", CultureInfo.InvariantCulture)} {what}" : text;
    }

    // ---------------------------------------------------------------- NPCs and objects

    /// <summary>
    /// Everything that drops a quest item, likeliest first, one entry per creature or object. Classic's lists are left
    /// out for items on the game's shared loot tables (cloth, water), as on the item page.
    /// </summary>
    internal static List<ChanceSource> QuestDroppers(ForeverDbIndex x, int item, int dropSources) =>
        x.QuestItemSources.TryGetValue(item, out var list)
            ? list.Where(s => s.Source != Source.Classic || dropSources < GenericDropSources)
                .GroupBy(s => (s.Kind, s.Id)).Select(g => g.OrderByDescending(s => s.Chance ?? -1).First())
                .OrderByDescending(s => s.Chance ?? -1).ToList()
            : new List<ChanceSource>();

    private static string Article(string word) => word.Length > 0 && "AEIOU".Contains(char.ToUpperInvariant(word[0])) ? "an" : "a";

    /// <summary>The game's creature ranks: 1 elite, 2 rare elite, 3 boss, 4 rare.</summary>
    /// <summary>"5–6" or "11": a creature's level, when it's known.</summary>
    private static string? NpcLevel(ForeverDbIndex x, int npc) =>
        x.Verified.Npcs.TryGetValue(npc, out var v) && v.MinLevel > 0 ? (v.MaxLevel > v.MinLevel ? $"{v.MinLevel}–{v.MaxLevel}" : $"{v.MinLevel}") : null;

    private static string? NpcRank(int rank) => rank switch { 1 => "Elite", 2 => "Rare elite", 3 => "Boss", 4 => "Rare", _ => null };

    private static EntityPage NpcPage(PageContext c, EntityRecord r)
    {
        var x = c.X;
        var page = NewPage(r);
        // A small portrait of the NPC's model, as the game's target frame shows it.
        if (PortraitData.IconFor(r.Id) is { } portrait)
        {
            page.Icon = portrait;
            page.ShowIcon = true;
        }
        x.Verified.Npcs.TryGetValue(r.Id, out var known);
        if (known is { MinLevel: > 0 })
        {
            var level = known.MaxLevel > known.MinLevel ? $"{known.MinLevel}–{known.MaxLevel}" : $"{known.MinLevel}";
            page.Facts.Add(new PageFact { Label = "Level", Value = level });
            page.Tags.Insert(0, new PageTag { Text = $"Level {level}" });
        }
        // The creature's type (Beast, Demon ...) from the Classic game database, and its rank (Elite, Rare, Boss).
        if (PortraitData.TypeOf(r.Id) is { } creatureType)
        {
            page.Facts.Add(new PageFact { Label = "Type", Value = creatureType });
            page.Tags.Insert(page.Tags.Count > 0 ? 1 : 0, new PageTag { Text = creatureType });
        }
        if (known is { Rank: > 0 } && NpcRank(known.Rank) is { } rank)
        {
            page.Facts.Add(new PageFact { Label = "Rank", Value = rank });
            if (rank is "Elite" or "Rare elite") page.Tags.Add(new PageTag { Text = rank, Tone = Tone.Accent });
        }
        if (known is { Health: > 0 }) page.Facts.Add(new PageFact { Label = "Health", Value = known.Health.ToString("N0", CultureInfo.InvariantCulture) });
        page.Facts.Add(new PageFact { Label = "NPC ID", Value = r.Id.ToString(CultureInfo.InvariantCulture) });
        if (!x.NpcTitles.TryGetValue(r.Id, out var title) && known?.Title is { Length: > 0 } knownTitle) title = knownTitle;
        if (title is not null) page.Facts.Add(new PageFact { Label = "Title", Value = title });
        if (x.Trains.TryGetValue(r.Id, out var trains)) page.Facts.Add(new PageFact { Label = "Trains", Value = string.Join(", ", trains.Distinct()) });

        if (x.Rares.TryGetValue(r.Id, out var rare))
        {
            var label = RareLabel(rare);
            // "Rank: Rare" and "Level: 8" already say what ForeverDB's rare label would ("Rare: level 8").
            if (!page.Facts.Any(f => f.Label == "Rank"))
                page.Facts.Add(new PageFact { Label = "Rare", Value = label.Length > "Rare · ".Length ? label["Rare · ".Length..] : "yes" });
            var lo = ForeverDbIndex.ParseInt(ForeverDbIndex.At(rare, 7));
            var hi = ForeverDbIndex.ParseInt(ForeverDbIndex.At(rare, 8));
            if (lo > 0) page.Facts.Add(new PageFact { Label = "Respawn", Value = hi > lo ? $"{Duration(lo)} to {Duration(hi)}" : Duration(lo) });
        }

        if (x.BossOf.TryGetValue(r.Id, out var instId) && x.Instances.TryGetValue(instId, out var inst))
            page.Facts.Add(new PageFact { Label = "Boss in", Value = inst.Name, Link = new PageLink(EntityKind.Instance, instId) });

        // Tags, a sentence on where it is, and its map.
        x.NpcSpots.TryGetValue(r.Id, out var spots);
        var spawns = x.SpawnPoints(EntityKind.Npc, r.Id);
        if (x.BossOf.TryGetValue(r.Id, out var bossOf) && x.Instances.TryGetValue(bossOf, out var bossInst))
        {
            page.Tags.Add(new PageTag { Text = "Boss", Tone = Tone.Accent });
            var index = bossInst.Bosses.FindIndex(b => b.Npc == r.Id);
            page.Summary = Sentence(index >= 0 ? $"Boss {index + 1} of {bossInst.Bosses.Count} in " : "A boss in ",
                LinkText(bossInst.Name, new PageLink(EntityKind.Instance, bossInst.Id)), ".");
        }
        else if (spawns.Count > 0)
        {
            page.Summary = PlaceSummary(c, spawns);
        }
        if (rare is not null) page.Tags.Add(new PageTag { Text = "Rare", Tone = Tone.Rare });
        if (title is not null) page.Tags.Add(new PageTag { Text = title, Tone = Tone.Muted });
        if (x.Sells.ContainsKey(r.Id)) page.Tags.Add(new PageTag { Text = "Vendor" });
        if (trains is not null) page.Tags.Add(new PageTag { Text = "Trainer" });
        if (spawns.Count > 0)
        {
            page.Map = SpawnMap(spawns, r.Name, new PageLink(EntityKind.Npc, r.Id));
            page.Sections.Add(PlacesSection(c, spawns, spots, r.Name, new PageLink(EntityKind.Npc, r.Id)));
        }
        if (ForeverDbIndex.NpcSide(r.Id) is { } friendly)
            page.Facts.Add(new PageFact { Label = "Friendly to", Value = friendly == "A" ? "Alliance" : "Horde" });

        // What it's wanted for: quest items it drops (with the quest each is for) and quests that name it.
        var wanted = WantedSection(c, EntityKind.Npc, r.Id);
        if (wanted.Section.Rows.Count > 0) page.Sections.Add(wanted.Section);

        if (x.BossOf.ContainsKey(r.Id))
        {
            var section = new PageSection { Title = wanted.Section.Rows.Count > 0 ? "Other drops" : "Drops", Kind = SectionKind.Loot };
            var world = new PageSection
            {
                Title = "World drops", Kind = SectionKind.Loot, ShowFirst = 0,
                Note = "Not its own loot: these can drop from many creatures of its level.",
            };
            foreach (var instance in x.Instances.Values)
            {
                foreach (var (npc, _, loot) in instance.Bosses.Where(b => b.Npc == r.Id))
                {
                    foreach (var drop in ParseLoot(loot).OrderByDescending(d => d.Chance))
                    {
                        if (wanted.Items.Contains(drop.Item)) continue;
                        var row = c.Row(EntityKind.Item, drop.Item, DropDetail(drop.Chance, drop.Kills), drop.Source);
                        if (drop.Chance > 0) row.Chance = drop.Chance;
                        (WorldDropData.Instance.IsWorldDrop(r.Id, drop.Item) ? world : section).Rows.Add(row);
                    }
                }
            }
            page.Sections.Add(section);
            if (world.Rows.Count > 0) page.Sections.Add(world);
        }

        // Rare loot: "item,?,?,src,name~..." (src s = seen in Forever, c = Classic data)
        if (rare is not null && ForeverDbIndex.At(rare, 15) is { Length: > 0 } rareLoot)
        {
            var section = new PageSection { Title = "Drops", Kind = SectionKind.Loot };
            foreach (var entry in rareLoot.Split('~', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = entry.Split(',');
                var item = ForeverDbIndex.ParseInt(ForeverDbIndex.At(p, 0));
                if (item <= 0) continue;
                if (wanted.Items.Contains(item)) continue;
                var row = c.Row(EntityKind.Item, item, null, ForeverDbIndex.At(p, 3) == "s" ? Source.Forever : Source.Classic);
                if (row.Link is null && ForeverDbIndex.At(p, 4) is { Length: > 0 } name) row.Text = name;
                section.Rows.Add(row);
            }
            page.Sections.Add(section);
        }

        AddSeenDrops(c, page, EntityKind.Npc, r, wanted.Items);

        if (x.Sells.TryGetValue(r.Id, out var sells))
        {
            var section = new PageSection { Title = "Sells", Kind = SectionKind.Loot, ShowFirst = 12 };
            foreach (var (item, price, limited) in sells.OrderBy(s => c.Name(EntityKind.Item, s.Item), StringComparer.OrdinalIgnoreCase))
                section.Rows.Add(c.Row(EntityKind.Item, item, Money(price), limited ? "limited stock" : null));
            page.Sections.Add(section);
        }

        AddQuestSections(c, page, EntityKind.Npc, r.Id);
        AddLookAlikes(c, page, r, spawns);
        return page;
    }

    private static EntityPage ObjectPage(PageContext c, EntityRecord r)
    {
        var page = NewPage(r);
        page.Facts.Add(new PageFact { Label = "Object ID", Value = r.Id.ToString(CultureInfo.InvariantCulture) });
        var spawns = c.X.SpawnPoints(EntityKind.Object, r.Id);
        if (spawns.Count > 0)
        {
            c.X.ObjectSpots.TryGetValue(r.Id, out var spots);
            page.Summary = PlaceSummary(c, spawns);
            page.Map = SpawnMap(spawns, r.Name, new PageLink(EntityKind.Object, r.Id));
            page.Sections.Add(PlacesSection(c, spawns, spots, r.Name, new PageLink(EntityKind.Object, r.Id)));
        }
        var wanted = WantedSection(c, EntityKind.Object, r.Id, "Gives");
        if (wanted.Section.Rows.Count > 0) page.Sections.Add(wanted.Section);
        AddSeenDrops(c, page, EntityKind.Object, r, wanted.Items);
        AddQuestSections(c, page, EntityKind.Object, r.Id);
        return page;
    }

    /// <summary>
    /// Items players saw drop from this creature or object. ForeverDB names a drop's source without numbering it,
    /// so this only shows when no other creature or object shares the name.
    /// </summary>
    private static void AddSeenDrops(PageContext c, EntityPage page, EntityKind kind, EntityRecord r, IReadOnlySet<int> wanted)
    {
        if (c.SourceLink(r.Name) != new PageLink(kind, r.Id) || !c.DropsBySource.TryGetValue(r.Name, out var drops)) return;
        var shown = page.Sections.Where(s => s.Kind == SectionKind.Loot).SelectMany(s => s.Rows).Select(row => row.Link).ToHashSet();
        var hasDrops = page.Sections.Any(s => s.Title is "Drops" or "Other drops");
        var section = new PageSection
        {
            Kind = SectionKind.Loot,
            ShowFirst = 10,
            Title = hasDrops ? "Also seen dropping" : wanted.Count > 0 ? "Other drops" : "Drops",
            Note = hasDrops ? "What players have looted from it in Forever that isn't on the list above." : null,
        };
        foreach (var d in drops.OrderByDescending(d => d.Chance))
        {
            if (wanted.Contains(d.Item) || shown.Contains(new PageLink(EntityKind.Item, d.Item))) continue;
            var row = c.Row(EntityKind.Item, d.Item, d.Chance > 0 ? DropDetail(d.Chance, d.Corpses, "corpses") : "chance unknown", d.Source);
            if (d.Chance > 0) row.Chance = d.Chance;
            section.Rows.Add(row);
        }
        if (section.Rows.Count > 0) page.Sections.Add(section);
    }

    /// <summary>"Found in Westfall, at 56.3, 47.5.", "Found in Westfall, in 40 places." or "Found in Westfall and 2 other zones."</summary>
    private static List<PageText> PlaceSummary(PageContext c, Dictionary<int, List<Spot>> spawns)
    {
        var zones = spawns.OrderByDescending(kv => kv.Value.Count)
            .Select(kv => c.X.ZoneName(kv.Key)).Where(z => z is not null).Distinct().ToList();
        if (zones.Count == 0) return new();
        var first = zones[0]!;
        var link = LinkText(first, c.ZoneByName.TryGetValue(first, out var id) ? new PageLink(EntityKind.Zone, id) : null);
        if (zones.Count > 1) return Sentence("Found in ", link, $" and {Plural(zones.Count - 1, "other zone")}.");
        var points = spawns.Values.SelectMany(p => p).ToList();
        return points.Count == 1
            ? Sentence("Found in ", link, string.Create(CultureInfo.InvariantCulture, $", at {points[0].X:0.0}, {points[0].Y:0.0}."))
            : Sentence("Found in ", link, $", in {Plural(points.Count, "place")}.");
    }

    /// <summary>The map at the top of an NPC's or object's page: the zone it's in most, with every place it stands.</summary>
    private static PageMap? SpawnMap(Dictionary<int, List<Spot>> spawns, string label, PageLink link)
    {
        if (PickMap(spawns, null) is not int map || Maps.ZoneMaps.For(map) is null) return null;
        var points = spawns[map];
        var page = new PageMap { Map = map };
        if (points.Count <= 3)
        {
            foreach (var p in points) page.Markers.Add(new PageMarker { X = p.X, Y = p.Y, Label = label, Primary = page.Markers.Count == 0 });
        }
        else
        {
            var at = ForeverDbIndex.Busiest(points);
            page.Markers.Add(new PageMarker { X = at.X, Y = at.Y, Label = label, Primary = true });
            page.Spawns = new List<PageSpawns> { ToSpawns(label, link, Plural(points.Count, "spawn"), map, points) };
        }
        return page;
    }

    /// <summary>
    /// "Where to find": a line per place for something that stands in a few places (with where each place comes from),
    /// a line per zone for something that stands in many (with every spawn, drawn on the map).
    /// </summary>
    private static PageSection PlacesSection(PageContext c, Dictionary<int, List<Spot>> spawns, List<SpotOf>? ours, string label, PageLink link)
    {
        var section = new PageSection { Title = "Where to find", ShowFirst = 6 };
        foreach (var (map, points) in spawns.OrderByDescending(kv => kv.Value.Count))
        {
            var zone = c.X.ZoneName(map) ?? $"Map {map}";
            PageLink? zoneLink = c.ZoneByName.TryGetValue(zone, out var zoneId) ? new PageLink(EntityKind.Zone, zoneId) : null;
            if (points.Count <= 3)
            {
                foreach (var p in points)
                {
                    var source = ours?.FirstOrDefault(o => o.Spot.Map == map && Math.Abs(o.Spot.X - p.X) < 0.5 && Math.Abs(o.Spot.Y - p.Y) < 0.5)?.Source;
                    section.Rows.Add(new PageRow
                    {
                        Text = zone,
                        Link = zoneLink,
                        Tag = source,
                        Spot = new PageSpot(map, p.X, p.Y),
                        Detail = string.Create(CultureInfo.InvariantCulture, $"{p.X:0.0}, {p.Y:0.0}"),
                    });
                }
                continue;
            }
            var at = ForeverDbIndex.Busiest(points);
            section.Rows.Add(new PageRow
            {
                Text = zone,
                Link = zoneLink,
                Sub = string.Create(CultureInfo.InvariantCulture, $"{Plural(points.Count, "spawn")} · most around {at.X:0.0}, {at.Y:0.0}"),
                Spot = new PageSpot(map, at.X, at.Y),
                Spawns = new List<PageSpawns> { ToSpawns(label, link, Plural(points.Count, "spawn"), map, points) },
            });
        }
        return section;
    }

    private static void AddQuestSections(PageContext c, EntityPage page, EntityKind kind, int id)
    {
        if (c.Starts.TryGetValue((kind, id), out var starts)) page.Sections.Add(QuestList(c, "Starts quests", starts));
        if (c.Ends.TryGetValue((kind, id), out var ends)) page.Sections.Add(QuestList(c, "Ends quests", ends));
    }

    /// <summary>
    /// What a creature or object is wanted for: each quest item it gives, with the quest that needs it and how many,
    /// then the quests that name it. One list, so the same Darkhound Blood isn't in "Drops" and "Drops quest items".
    /// </summary>
    private static (PageSection Section, IReadOnlySet<int> Items) WantedSection(PageContext c, EntityKind kind, int id, string? title = null)
    {
        var section = new PageSection { Title = title ?? "Wanted for quests", Kind = SectionKind.Loot };
        var items = new HashSet<int>();
        if (c.QuestItemsFrom.TryGetValue((kind, id), out var questItems))
        {
            foreach (var (item, chance, source) in questItems.OrderByDescending(q => q.Chance ?? 0))
            {
                if (!items.Add(item)) continue;
                var row = c.Row(EntityKind.Item, item, chance is > 0 ? Percent(chance.Value) : null, source);
                if (chance is > 0) row.Chance = chance;
                var quests = c.ObjectiveOf.TryGetValue((EntityKind.Item, item), out var q) ? q.Distinct().ToList() : new();
                if (quests.Count > 0 && c.Name(EntityKind.Quest, quests[0].Quest) is { } questName)
                {
                    var (quest, count) = quests[0];
                    row.Text = $"{row.Text}{(count > 1 ? $" ×{count}" : string.Empty)} for {questName}";
                    row.Sub = c.QuestLine(quest) + (quests.Count > 1 ? $" · and {Plural(quests.Count - 1, "other quest")}" : string.Empty);
                    row.Side ??= c.X.Quests.TryGetValue(quest, out var qd) ? QuestSide(qd) : null;
                }
                else if (c.Starts.TryGetValue((EntityKind.Item, item), out var starts) && starts.Count > 0 && c.Name(EntityKind.Quest, starts[0]) is { } startsName)
                {
                    row.Text = $"{row.Text}, which starts {startsName}";
                    row.Sub = c.QuestLine(starts[0]);
                }
                section.Rows.Add(row);
            }
        }
        if (c.ObjectiveOf.TryGetValue((kind, id), out var objectiveOf))
        {
            foreach (var (quest, count) in objectiveOf.Distinct())
                section.Rows.Add(c.Row(EntityKind.Quest, quest, count > 1 ? $"×{count}" : null, c.QuestLine(quest)));
        }
        return (section, items);
    }

    /// <summary>
    /// Creatures that share this one's kind ("… Darkhound") and live in the same zone, so the level of the one next to
    /// you is a click away: Decrepit, Cursed and Ravenous Darkhound.
    /// </summary>
    private static void AddLookAlikes(PageContext c, EntityPage page, EntityRecord r, Dictionary<int, List<Spot>> spawns)
    {
        var word = LastWord(r.Name);
        if (word is null || spawns.Count == 0 || !c.NpcsByLastWord.TryGetValue(word, out var same)) return;
        var maps = spawns.Keys.ToHashSet();
        var section = new PageSection { Title = $"Other {PluralNoun(word.ToLowerInvariant())} here", Side = true, ShowFirst = 6 };
        foreach (var npc in same.Where(n => n != r.Id).Distinct())
        {
            if (!c.X.SpawnPoints(EntityKind.Npc, npc).Keys.Any(maps.Contains)) continue;
            var row = c.Row(EntityKind.Npc, npc);
            if (c.X.Verified.Npcs.TryGetValue(npc, out var v) && v.MinLevel > 0)
            {
                row.Detail = v.MaxLevel > v.MinLevel ? $"{v.MinLevel}–{v.MaxLevel}" : $"{v.MinLevel}";
                row.Sub = null;   // the level is on the right already
            }
            section.Rows.Add(row);
        }
        if (section.Rows.Count > 0)
        {
            var levels = section.Rows.Select(row => int.TryParse(row.Detail?.Split('–')[0], out var l) ? l : 99).ToList();
            section.Rows = section.Rows.Zip(levels).OrderBy(t => t.Second).Select(t => t.First).ToList();
            page.Sections.Add(section);
        }
    }

    /// <summary>"darkhounds", "wolves", "harpies": a creature kind in the plural.</summary>
    private static string PluralNoun(string word) =>
        word.EndsWith("man", StringComparison.Ordinal) ? word[..^3] + "men"
        : word.EndsWith("f", StringComparison.Ordinal) ? word[..^1] + "ves"
        : word.EndsWith("y", StringComparison.Ordinal) && word.Length > 1 && !"aeiou".Contains(word[^2]) ? word[..^1] + "ies"
        : word.EndsWith("s", StringComparison.Ordinal) || word.EndsWith("x", StringComparison.Ordinal) || word.EndsWith("ch", StringComparison.Ordinal) || word.EndsWith("sh", StringComparison.Ordinal) ? word + "es"
        : word + "s";

    /// <summary>The last word of a creature's name, the kind of creature it is ("Darkhound"); null for one-word names.</summary>
    private static string? LastWord(string name)
    {
        var space = name.LastIndexOf(' ');
        if (space <= 0 || name.Contains('(')) return null;
        var word = name[(space + 1)..];
        return word.Length >= 4 && char.IsUpper(word[0]) ? word : null;
    }

    private static PageSection QuestList(PageContext c, string title, IEnumerable<int> quests)
    {
        var section = new PageSection { Title = title };
        foreach (var id in quests.Distinct().OrderBy(q => c.X.Quests.TryGetValue(q, out var d) ? d.Level : 0))
            section.Rows.Add(c.Row(EntityKind.Quest, id, null, c.QuestLine(id)));
        return section;
    }

    private static string Duration(int seconds)
    {
        if (seconds < 120) return $"{seconds} sec";
        if (seconds < 7200) return $"{seconds / 60} min";
        var hours = seconds / 3600.0;
        return hours.ToString("0.#", CultureInfo.InvariantCulture) + " h";
    }

    // ---------------------------------------------------------------- quests

    private static EntityPage QuestPage(PageContext c, EntityRecord r)
    {
        var x = c.X;
        var q = x.Quests[r.Id];
        var guide = x.QuestGuides.GetValueOrDefault(r.Id);
        var page = NewPage(r);

        if (q.Level > 0) page.Tags.Add(new PageTag { Text = $"Level {q.Level}" });
        if (ForeverDbIndex.SideName(q.Side) is { } sideName) page.Tags.Add(new PageTag { Text = sideName, Tone = SideTone(q.Side) });
        if (ForeverDbIndex.ClassNames(q.Classes) is { } classNames) page.Tags.Add(new PageTag { Text = classNames });
        if (QuestType(q.Flags) is { } questType) page.Tags.Add(new PageTag { Text = questType, Tone = Tone.Warning });
        if (q.IsNew) page.Tags.Add(new PageTag { Text = "New in Forever", Tone = Tone.New });

        // Who and what the quest mentions, so their names in the summary can be clicked.
        var mentioned = Refs(q.Starts).Concat(Refs(q.Ends)).Concat(Objectives(q.Objectives).Select(o => o.Ref))
            .Select(k => (Name: c.Name(k.Item1, k.Item2) ?? string.Empty, Link: c.Exists(k.Item1, k.Item2) ? new PageLink(k.Item1, k.Item2) : null))
            .Where(m => m.Name.Length > 0)
            .ToList();
        if (q.ZoneName is not null && c.ZoneByName.TryGetValue(q.ZoneName, out var questZone)) mentioned.Add((q.ZoneName, new PageLink(EntityKind.Zone, questZone)));
        var objectiveText = q.ObjectiveText ?? guide?.Objectives;
        if (objectiveText is { Length: > 0 }) page.Summary = Linkify(objectiveText.Trim(), mentioned);

        // What it gives besides items.
        if (guide is not null)
        {
            if (guide.Xp > 0)
                page.Stats.Add(new PageStat
                {
                    Label = guide.XpLevel > 0 ? $"Experience at level {guide.XpLevel}" : "Experience",
                    Value = guide.Xp.ToString("N0", CultureInfo.InvariantCulture) + " XP",
                });
            if (guide.Money > 0) page.Stats.Add(new PageStat { Label = "Money", Value = Money(guide.Money) });
            else if (guide.Money < 0) page.Stats.Add(new PageStat { Label = "You pay", Value = Money(-guide.Money), Tone = Tone.Warning });
            foreach (var (faction, value) in guide.Reputation)
                page.Stats.Add(new PageStat { Label = faction, Value = (value > 0 ? "+" : string.Empty) + value.ToString("N0", CultureInfo.InvariantCulture) + " reputation", Tone = value < 0 ? Tone.Warning : Tone.Default });
        }

        // The steps: pick it up, do each objective, hand it in.
        var steps = new PageSection { Title = "What to do", Kind = SectionKind.Steps };
        // Someone who gives the quest and takes it back is one step, not two with the same map.
        var ends = Refs(q.Ends).ToList();
        var starts = Refs(q.Starts).ToList();
        foreach (var (kind, id) in starts)
        {
            var both = kind != EntityKind.Item && ends.Contains((kind, id));
            steps.Rows.Add(PlaceRow(c, q, kind, id, kind == EntityKind.Item ? "Starts from an item" : both ? "Pick up from, and turn in to" : "Pick up from"));
        }
        foreach (var ((kind, id), count) in Objectives(q.Objectives))
            steps.Rows.Add(ObjectiveRow(c, q, objectiveText, kind, id, count));
        foreach (var (kind, id) in ends)
            if (kind == EntityKind.Item || !starts.Contains((kind, id)))
                steps.Rows.Add(PlaceRow(c, q, kind, id, "Turn in to"));
        for (var i = 0; i < steps.Rows.Count; i++) steps.Rows[i].Number = i + 1;
        if (q.ObjectivesSource is { } objectivesSource && Objectives(q.Objectives).Any())
            steps.Aside = objectivesSource;
        page.Sections.Add(steps);

        // Advice written by people who did the quest, each with its source. None is made up here.
        if (x.QuestAdvice.TryGetValue(r.Id, out var advice) && advice.Count > 0)
        {
            var section = new PageSection { Title = "Advice", Kind = SectionKind.Advice };
            foreach (var (text, source) in advice)
                section.Rows.Add(new PageRow { Text = text, Sub = AdviceData.SourceName(source) });
            page.Sections.Add(section);
        }

        if (guide?.Text is { Length: > 0 } story)
            page.Sections.Add(new PageSection { Title = "Quest text", Note = story, Aside = GuideSource(guide.TextFrom) });

        // Rewards come right under the summary, beside the experience and money, before the steps.
        var before = page.Sections.Count;
        AddRewardSections(c, page, r.Id, guide);
        var rewards = page.Sections.Skip(before).ToList();
        page.Sections.RemoveRange(before, rewards.Count);
        page.Sections.InsertRange(page.Sections.IndexOf(steps), rewards);

        var chain = ChainSections(c, q).ToList();
        if (chain.FirstOrDefault(s => s.Kind == SectionKind.Progress) is { } progress && progress.Rows.FindIndex(row => row.Highlight) is var at and >= 0)
            page.Tags.Insert(Math.Min(page.Tags.Count, q.Level > 0 ? 1 : 0), new PageTag { Text = $"Part {at + 1} of {progress.Rows.Count}", Tone = Tone.Accent });
        page.Sections.AddRange(chain);

        page.Facts.Add(new PageFact { Label = "Quest ID", Value = r.Id.ToString(CultureInfo.InvariantCulture) });
        if (q.Level > 0) page.Facts.Add(new PageFact { Label = "Level", Value = q.Level.ToString(CultureInfo.InvariantCulture) });
        if (q.MinLevel > 0) page.Facts.Add(new PageFact { Label = "Needs level", Value = q.MinLevel.ToString(CultureInfo.InvariantCulture) });
        if (ForeverDbIndex.SideName(q.Side) is { } side) page.Facts.Add(new PageFact { Label = "Side", Value = side });
        if (q.ZoneName is not null)
        {
            var fact = new PageFact { Label = "Zone", Value = q.ZoneName };
            if (c.ZoneByName.TryGetValue(q.ZoneName, out var zone)) fact.Link = new PageLink(EntityKind.Zone, zone);
            page.Facts.Add(fact);
        }
        if (QuestType(q.Flags) is { } type) page.Facts.Add(new PageFact { Label = "Type", Value = type });
        if (guide?.GroupSize > 1) page.Facts.Add(new PageFact { Label = "Group", Value = $"{guide.GroupSize} players suggested" });
        if (guide?.GivesItem > 0)
        {
            var fact = new PageFact { Label = "Gives you", Value = c.Name(EntityKind.Item, guide.GivesItem) ?? $"item {guide.GivesItem}" };
            if (c.Exists(EntityKind.Item, guide.GivesItem)) fact.Link = new PageLink(EntityKind.Item, guide.GivesItem);
            page.Facts.Add(fact);
        }
        if (q.IsNew) page.Facts.Add(new PageFact { Label = "Forever", Value = "New in Forever" });
        page.Facts.Add(q.PlayersSaw > 0
            ? new PageFact { Label = "In Forever", Value = $"Seen by {q.PlayersSaw.ToString("N0", CultureInfo.InvariantCulture)} players" }
            : new PageFact { Label = "Data", Value = q.Source });
        return page;
    }

    private static string? GuideSource(char from) => from switch
    {
        'f' => Source.Forever,
        'c' => Source.Classic,
        _ => null,
    };

    /// <summary>"Rewards" (you get all) and "Choose one reward", each item with its kind; class differences noted.</summary>
    private static void AddRewardSections(PageContext c, EntityPage page, int quest, QuestGuideData? guide)
    {
        var x = c.X;
        string? NotOfferedTo(int item, bool choice)
        {
            if (guide is null || guide.ClassRewards.Count == 0) return null;
            var missing = guide.ClassRewards.Where(kv => !(choice ? kv.Value.Choose : kv.Value.Get).Contains(item)).Select(kv => ItemTypes.ClassName(kv.Key)).ToList();
            return missing.Count == 0 ? null : "not offered to " + string.Join(", ", missing);
        }

        PageRow RewardRow(int item, int count, bool choice)
        {
            var row = c.Row(EntityKind.Item, item, count > 1 ? $"×{count}" : null);
            if (NotOfferedTo(item, choice) is { } note) row.Sub = row.Sub is null ? note : $"{row.Sub} · {note}";
            return row;
        }

        var classicNote = guide?.RewardsFrom == 'c' ? "From Classic data; Forever may differ." : null;
        if (guide is not null && (guide.Rewards.Count > 0 || guide.Choices.Count > 0))
        {
            if (guide.Rewards.Count > 0)
            {
                var get = new PageSection { Title = "Rewards", Kind = SectionKind.Loot, Note = classicNote };
                foreach (var (item, count) in guide.Rewards) get.Rows.Add(RewardRow(item, count, false));
                page.Sections.Add(get);
            }
            if (guide.Choices.Count > 0)
            {
                var choose = new PageSection { Title = "Choose one reward", Kind = SectionKind.Loot, Note = guide.Rewards.Count > 0 ? null : classicNote };
                foreach (var (item, count) in guide.Choices) choose.Rows.Add(RewardRow(item, count, true));
                page.Sections.Add(choose);
            }
        }
        else if (x.QuestRewardItems.TryGetValue(quest, out var gear))
        {
            var section = new PageSection { Title = "Rewards", Kind = SectionKind.Loot, Note = "Gear players saw this quest give. The full reward list isn't known." };
            foreach (var item in gear) section.Rows.Add(c.Row(EntityKind.Item, item));
            page.Sections.Add(section);
        }
    }

    /// <summary>The place to pick a quest up or hand it in, with where to find them.</summary>
    private static PageRow PlaceRow(PageContext c, QuestData q, EntityKind kind, int id, string lead)
    {
        var row = c.Row(kind, id);
        row.Lead = lead;
        if (BestSpot(c, kind, id, q.Map) is { } s)
        {
            row.Spot = new PageSpot(s.Spot.Map, s.Spot.X, s.Spot.Y);
            row.Sub = Where(c, s.Spot);
            row.Tag = s.Source;
        }
        else if (kind == EntityKind.Item)
        {
            row.Sub = row.Sub is null ? "An item that starts the quest" : $"{row.Sub} · starts the quest";
        }
        return row;
    }

    /// <summary>One objective: what to do, how many, and where (for an item, where it comes from).</summary>
    private static PageRow ObjectiveRow(PageContext c, QuestData q, string? objectiveText, EntityKind kind, int id, int count)
    {
        // A hidden "kill credit" creature the game uses to count an action ("[DNT] Kill Credit: Place Explosives"):
        // the step is the action itself.
        if (kind == EntityKind.Npc && c.Name(kind, id) is null && GameIcons.Instance.NpcNames.TryGetValue(id, out var credit)
            && Regex.Match(credit, @"^\[DNT\]\s*Kill Credit:?\s*(.+)$", RegexOptions.IgnoreCase) is { Success: true } m)
            return new PageRow { Text = m.Groups[1].Value.Trim(), Lead = "Do", Detail = count > 1 ? $"×{count}" : null };

        var row = c.Row(kind, id, count > 1 ? $"×{count}" : null);
        row.Lead = kind switch
        {
            EntityKind.Npc => NpcObjectiveVerb(objectiveText, count),
            EntityKind.Object => "Use",
            _ => "Collect",
        };

        if (kind != EntityKind.Item)
        {
            var spawns = c.X.SpawnPoints(kind, id);
            if (PickMap(spawns, q.Map) is int map)
            {
                var points = spawns[map];
                var at = ForeverDbIndex.Busiest(points);
                row.Spot = new PageSpot(map, at.X, at.Y);
                row.Spawns = new List<PageSpawns> { ToSpawns(row.Text, row.Link, null, map, points) };
                row.Sub = points.Count > 1 ? $"{c.X.ZoneName(map) ?? "Map " + map} · {Plural(points.Count, "spawn")}" : Where(c, at);
                row.Tag = BestSpot(c, kind, id, map)?.Source ?? Source.Questie;
            }
            return row;
        }

        // An item: every creature or object that drops it (the likeliest first), each with where it stands.
        if (c.X.QuestItemSources.TryGetValue(id, out var sources))
        {
            var ordered = sources.Where(s => s.Kind is EntityKind.Npc or EntityKind.Object)
                .GroupBy(s => (s.Kind, s.Id)).Select(g => g.OrderByDescending(s => s.Chance ?? -1).First())
                .OrderByDescending(s => s.Chance ?? -1).ToList();
            // Sources that hardly ever drop it are left off when better ones exist.
            if (ordered.FirstOrDefault()?.Chance is > 5) ordered.RemoveAll(s => s.Chance is < 1);
            var withPlaces = ordered.Select(s => (Source: s, Spawns: c.X.SpawnPoints(s.Kind, s.Id))).Where(t => t.Spawns.Count > 0).Take(MaxDroppers).ToList();
            if (withPlaces.Count > 0)
            {
                var map = withPlaces.Any(t => q.Map is int qm && t.Spawns.ContainsKey(qm)) ? q.Map!.Value : PickMap(withPlaces[0].Spawns, null)!.Value;
                row.Spawns = new List<PageSpawns>();
                foreach (var (source, spawns) in withPlaces)
                {
                    var on = spawns.ContainsKey(map) ? map : PickMap(spawns, null)!.Value;
                    var name = c.Name(source.Kind, source.Id) ?? source.Name ?? "a source";
                    var detail = source.Chance is > 0 ? $"{Percent(source.Chance.Value)} drop chance" : null;
                    var dropper = ToSpawns(name, c.Exists(source.Kind, source.Id) ? new PageLink(source.Kind, source.Id) : null, detail, on, spawns[on]);
                    if (source.Kind == EntityKind.Npc)
                    {
                        dropper.Icon = PortraitData.IconFor(source.Id);
                        dropper.Level = NpcLevel(c.X, source.Id);
                    }
                    row.Spawns.Add(dropper);
                }
                var first = row.Spawns.First(sp => sp.Map == map);
                var at = ForeverDbIndex.Busiest(PointsOf(first));
                row.Spot = new PageSpot(map, at.X, at.Y);
                row.Sub = "From " + DropperList(row.Spawns);
                row.Tag = withPlaces[0].Source.Source;
                return row;
            }
            if ((ordered.FirstOrDefault() ?? sources.OrderByDescending(s => s.Chance ?? -1).FirstOrDefault()) is { } top)
            {
                row.Sub = $"From {c.Name(top.Kind, top.Id) ?? top.Name ?? "a source"}";
                row.Tag = top.Source;
            }
        }
        return row;
    }

    /// <summary>Most creatures or objects shown for one quest item.</summary>
    private const int MaxDroppers = 6;

    /// <summary>The map to show: the quest's own if the thing is there, else the one with the most spawns.</summary>
    private static int? PickMap(Dictionary<int, List<Spot>> spawns, int? prefer)
    {
        if (spawns.Count == 0) return null;
        if (prefer is int p && spawns.ContainsKey(p)) return p;
        return spawns.OrderByDescending(kv => Maps.ZoneMaps.For(kv.Key) is not null).ThenByDescending(kv => kv.Value.Count).First().Key;
    }

    private static PageSpawns ToSpawns(string label, PageLink? link, string? detail, int map, IEnumerable<Spot> points) => new()
    {
        Label = label,
        Link = link,
        Detail = detail,
        Map = map,
        Points = points.SelectMany(p => new[] { Math.Round(p.X, 1), Math.Round(p.Y, 1) }).ToList(),
    };

    private static List<Spot> PointsOf(PageSpawns spawns)
    {
        var list = new List<Spot>(spawns.Points.Count / 2);
        for (var i = 0; i + 1 < spawns.Points.Count; i += 2) list.Add(new Spot(spawns.Map, spawns.Points[i], spawns.Points[i + 1]));
        return list;
    }

    /// <summary>"Decrepit Darkhound (55%) or Cursed Darkhound (52%)", or "A (55%), B (52%) and 2 more".</summary>
    private static string DropperList(List<PageSpawns> droppers)
    {
        static string One(PageSpawns d) => d.Detail is { } chance ? $"{d.Label} ({chance.Replace(" drop chance", string.Empty)})" : d.Label;
        return droppers.Count switch
        {
            1 => One(droppers[0]),
            2 => $"{One(droppers[0])} or {One(droppers[1])}",
            _ => $"{One(droppers[0])}, {One(droppers[1])} and {droppers.Count - 2} more",
        };
    }

    /// <summary>"Kill", "Talk to" or both, read from the objective's own words.</summary>
    private static string NpcObjectiveVerb(string? text, int count)
    {
        if (text is not null)
        {
            if (Regex.IsMatch(text, @"\b(kill|slay|destroy|defeat|hunt|slaughter|exterminate|eliminate)\b", RegexOptions.IgnoreCase)) return "Kill";
            if (Regex.IsMatch(text, @"\b(speak|talk)\b", RegexOptions.IgnoreCase)) return count > 1 ? "Kill or talk to" : "Talk to";
        }
        return count > 1 ? "Kill" : "Kill or talk to";
    }

    /// <summary>Where a creature or object is: a place in the quest's own zone if it has one, else its first known place.</summary>
    private static SpotOf? BestSpot(PageContext c, EntityKind kind, int id, int? preferMap)
    {
        var spots = kind switch
        {
            EntityKind.Npc => c.X.NpcSpots.GetValueOrDefault(id),
            EntityKind.Object => c.X.ObjectSpots.GetValueOrDefault(id),
            _ => null,
        };
        if (spots is not { Count: > 0 }) return null;
        return (preferMap is int map ? spots.FirstOrDefault(s => s.Spot.Map == map) : null) ?? spots[0];
    }

    private static string? QuestType(string? flags)
    {
        if (string.IsNullOrEmpty(flags)) return null;
        var parts = new List<string>();
        if (flags.Contains('g')) parts.Add("Group");
        if (flags.Contains('d')) parts.Add("Dungeon");
        if (flags.Contains('r')) parts.Add("Raid");
        if (flags.Contains('p')) parts.Add("Repeatable");
        if (flags.Contains('e')) parts.Add("Holiday");
        return parts.Count > 0 ? string.Join(", ", parts) : null;
    }

    /// <summary>
    /// The quest's chain: every quest before it (earliest first), this quest, then every quest after it.
    /// Each line says why it's linked: "required", "needs all of these", "either one", "optional lead-in" or
    /// "confirmed in Forever". Quests for the other faction, and other classes' quests on a class quest, are left out.
    /// </summary>
    private static IEnumerable<PageSection> ChainSections(PageContext c, QuestData q)
    {
        // Left out: quests for the other faction, and, on a class quest, quests only other classes can do.
        bool SameSide(int other)
        {
            if (!c.X.Quests.TryGetValue(other, out var o)) return true;
            if (q.Side is not null && o.Side is not null && !string.Equals(o.Side, q.Side, StringComparison.OrdinalIgnoreCase)) return false;
            return q.Classes == 0 || o.Classes == 0 || (o.Classes & q.Classes) != 0;
        }

        // Walk back: depth = how many steps before this quest.
        var before = new Dictionary<int, (int Depth, string Relation)>();
        var queue = new Queue<(int Quest, int Depth)>();
        queue.Enqueue((q.Id, 0));
        while (queue.Count > 0 && before.Count < MaxChain)
        {
            var (current, depth) = queue.Dequeue();
            if (!c.Previous.TryGetValue(current, out var previous)) continue;
            foreach (var (p, relation) in previous)
            {
                if (p == q.Id || !SameSide(p)) continue;
                if (before.TryGetValue(p, out var known) && known.Depth >= depth + 1) continue;
                before[p] = (depth + 1, relation);
                queue.Enqueue((p, depth + 1));
            }
        }

        // Walk forward.
        var after = new Dictionary<int, (int Depth, string Relation)>();
        var classQuests = new List<int>();
        queue.Enqueue((q.Id, 0));
        while (queue.Count > 0 && after.Count < MaxChain)
        {
            var (current, depth) = queue.Dequeue();
            if (!c.Next.TryGetValue(current, out var next)) continue;
            foreach (var (n, relation) in next)
            {
                if (n == q.Id || before.ContainsKey(n) || after.ContainsKey(n) || !SameSide(n)) continue;
                // On a quest anyone can do, quests for one class (the class letters after a starting quest) are
                // listed apart, so the chain's part count is the same for everyone.
                if (q.Classes == 0 && c.X.Quests[n].Classes != 0)
                {
                    if (!classQuests.Contains(n)) classQuests.Add(n);
                    continue;
                }
                after[n] = (depth + 1, relation);
                queue.Enqueue((n, depth + 1));
            }
        }

        var exclusive = q.ExclusiveGroup != 0 && c.X.ExclusiveGroups.TryGetValue(q.ExclusiveGroup, out var group)
            ? group.Keys.Where(k => k != q.Id && c.X.Quests.ContainsKey(k)).ToList()
            : new List<int>();

        if (before.Count == 0 && after.Count == 0 && exclusive.Count == 0 && classQuests.Count == 0) yield break;

        var chain = new PageSection { Title = "Quest chain", Kind = SectionKind.Progress };
        var classic = before.Values.Concat(after.Values).Any(v => v.Relation != "confirmed in Forever");
        if (classic)
            chain.Note = "Links come from Classic data unless marked \"confirmed in Forever\", so Forever may differ.";

        foreach (var (id, (depth, relation)) in before.OrderByDescending(b => b.Value.Depth).ThenBy(b => c.X.Quests[b.Key].Level))
            chain.Rows.Add(c.Row(EntityKind.Quest, id, c.QuestLine(id), relation));

        var self = c.Row(EntityKind.Quest, q.Id, c.QuestLine(q.Id), "this quest");
        self.Highlight = true;
        chain.Rows.Add(self);

        // Rows below this quest come after it, so their link reads the other way round.
        // A chain that runs straight (one quest at each step) is drawn straight; only where it branches are the
        // later quests indented under the one they follow.
        var branches = after.Values.GroupBy(v => v.Depth).Any(g => g.Count() > 1);
        foreach (var (id, (depth, relation)) in after.OrderBy(a => a.Value.Depth).ThenBy(a => c.X.Quests[a.Key].Level))
            chain.Rows.Add(c.Row(EntityKind.Quest, id, c.QuestLine(id), AfterRelation(relation, depth), indent: branches ? Math.Min(depth - 1, 3) : 0));

        for (var i = 0; i < chain.Rows.Count; i++)
        {
            var row = chain.Rows[i];
            row.Number = i + 1;
            // "New" as a badge; the side is the same for the whole chain, so it's left out.
            if (row.Link is { } link && c.X.Quests.TryGetValue(link.Id, out var data))
            {
                if (data.IsNew) row.Badge = "New";
                row.Detail = string.Join(" · ", new[] { data.Level > 0 ? $"Level {data.Level}" : null, data.ZoneName, ForeverDbIndex.ClassNames(data.Classes) }
                    .Where(p => !string.IsNullOrEmpty(p)));
            }
        }
        chain.Aside = $"Part {chain.Rows.FindIndex(row => row.Highlight) + 1} of {chain.Rows.Count}";
        if (chain.Rows.Count > 1) yield return chain;

        if (classQuests.Count > 0)
        {
            var section = new PageSection { Title = "Class quests that follow", Note = "Each class gets its own one of these after this quest." };
            foreach (var id in classQuests.OrderBy(id => c.X.Quests[id].Classes))
            {
                var row = c.Row(EntityKind.Quest, id, c.X.Quests[id].Level > 0 ? c.X.Quests[id].Level.ToString(CultureInfo.InvariantCulture) : null);
                row.Sub = ForeverDbIndex.ClassNames(c.X.Quests[id].Classes);
                section.Rows.Add(row);
            }
            yield return section;
        }

        if (exclusive.Count > 0)
        {
            var pick = new PageSection { Title = "Pick one", Note = "You can only do one of these quests." };
            foreach (var id in exclusive) pick.Rows.Add(c.Row(EntityKind.Quest, id, c.QuestLine(id)));
            yield return pick;
        }
    }

    /// <summary>ForeverDB says "a creature in Forever" or "an object" when players saw a drop but not its source's name.</summary>
    private static string SourceText(string name) => name switch
    {
        "a creature in Forever" => "A creature (name not recorded)",
        "an object" => "An object or container (name not recorded)",
        "Fishing Bobber" => "Fishing",
        _ => name,
    };

    /// <summary>How a quest after this one is linked to the quest before it in the chain.</summary>
    private static string AfterRelation(string relation, int depth)
    {
        var above = depth == 1 ? "this quest" : "the quest above";
        return relation switch
        {
            "required" => $"needs {above}",
            "needs all of these" => $"needs {above} and others",
            "either one" => $"needs {above} or another",
            "optional lead-in" => $"{above} leads to it",
            "confirmed in Forever" => "confirmed in Forever",
            "while the first is in your log" => $"while {above} is in your log",
            _ => relation,
        };
    }

    // ---------------------------------------------------------------- zones and instances

    /// <summary>
    /// Quests that are really one thing become one row: Forever's twelve "Camping 101: Alchemy" … quests (one per
    /// profession, same giver) read "Camping 101 · 12 quests", and copies with the same name and level ("A Rogue's
    /// Deal" for two races) read "2 versions". Class quests are left apart, since the class switch picks among them.
    /// </summary>
    private static List<PageRow> FoldQuestRows(List<PageRow> rows, ForeverDbIndex x)
    {
        static string Key(PageRow row)
        {
            var colon = row.Text.IndexOf(": ", StringComparison.Ordinal);
            return colon > 3 ? row.Text[..colon] : row.Text;
        }
        // Same-named quests where one needs another are parts of a chain, not copies for different races.
        bool Chained(List<PageRow> list)
        {
            var ids = list.Where(row => row.Link?.Kind == EntityKind.Quest).Select(row => row.Link!.Id).ToHashSet();
            return ids.Any(id => x.Quests.TryGetValue(id, out var q) && q.NeedsAll.Concat(q.NeedsOne).Concat(q.ConfirmedPrevious).Any(ids.Contains));
        }
        var result = new List<PageRow>();
        foreach (var group in rows.GroupBy(row => (Key(row), row.SpotLabel, row.Classes == 0 ? 0 : row.Classes)))
        {
            var list = group.ToList();
            if (list.Count == 1 || group.Key.Item3 != 0) { result.AddRange(list); continue; }
            var first = list[0];
            var named = list.Any(row => row.Text != first.Text);
            // Same name at different levels is a chain ("A New Plague" 6, 9, 11, 11): one row for its parts here,
            // opening the first, with the levels it runs through.
            if (!named && list.Select(row => row.Level).Distinct().Count() > 1)
            {
                var chain = list.Select(row => row.Sub).FirstOrDefault(sub => sub?.Contains("chain of", StringComparison.Ordinal) == true);
                if (chain is null || list.Any(row => row.Sub != chain)) { result.AddRange(list); continue; }
                var lv = list.Select(row => row.Level).Where(l => l > 0).OrderBy(l => l).ToList();
                result.Add(new PageRow
                {
                    Text = first.Text,
                    Link = first.Link,
                    Detail = lv.Count > 1 ? $"{lv[0]}–{lv[^1]}" : first.Detail,
                    Level = lv.Count > 0 ? lv[0] : first.Level,
                    Sub = $"{list.Count} parts · {chain}",
                    Badge = list.All(row => row.Badge == "New") ? "New" : null,
                    Spot = first.Spot,
                    SpotLabel = first.SpotLabel,
                    Side = list.Select(row => row.Side).Distinct().Count() == 1 ? first.Side : null,
                    Tone = first.Tone,
                });
                continue;
            }
            var levels = list.Select(row => row.Level).Where(l => l > 0).Distinct().OrderBy(l => l).ToList();
            var folded = new PageRow
            {
                Text = Key(first),
                Link = first.Link,
                Detail = levels.Count > 1 ? $"{levels[0]}–{levels[^1]}" : first.Detail,
                Level = levels.Count > 0 ? levels[0] : first.Level,
                Sub = named
                    ? $"{list.Count} quests: " + string.Join(", ", list.Select(row => row.Text[(row.Text.IndexOf(": ", StringComparison.Ordinal) + 2)..]).Take(4)) + (list.Count > 4 ? " …" : string.Empty)
                    : (Chained(list) ? $"{list.Count} parts" : $"{list.Count} versions") + (first.Sub is { } sub ? $" · {sub}" : string.Empty),
                Badge = list.All(row => row.Badge == "New") ? "New" : null,
                Spot = first.Spot,
                SpotLabel = first.SpotLabel,
                Side = list.Select(row => row.Side).Distinct().Count() == 1 ? first.Side : null,
                Tone = first.Tone,
            };
            result.Add(folded);
        }
        return result;
    }

    private static EntityPage ZonePage(PageContext c, EntityRecord r)
    {
        var x = c.X;
        var page = NewPage(r);
        var zone = x.Zones.First(z => z.Id == r.Id);

        // zoneData: "continent|side|src|lo-hi|loA-hiA,loH-hiH|new quests|quests A,H|flight nodes|dungeons|hubs|subzones"
        var zoneData = x.Table("zoneData")?.String((long)r.Id)?.Split('|');
        var newQuests = zoneData is null ? 0 : ForeverDbIndex.ParseInt(ForeverDbIndex.At(zoneData, 5));
        var sideName = ForeverDbIndex.SideName(zone.Side) ?? (string.Equals(zone.Side, "C", StringComparison.OrdinalIgnoreCase) ? "Contested" : null);

        if (zone.Lo > 0 && zone.Hi > 0) page.Tags.Add(new PageTag { Text = LevelsTag(zone.Lo, zone.Hi) });
        if (sideName is not null) page.Tags.Add(new PageTag { Text = sideName, Tone = SideTone(zone.Side) is Tone.Muted ? Tone.Warning : SideTone(zone.Side) });
        if (newQuests > 0) page.Tags.Add(new PageTag { Text = $"{newQuests} new in Forever", Tone = Tone.New });

        // Hubs: "Name~side~x~y~quests~lo~hi;..."
        var hubs = new List<(string Name, string Side, double X, double Y, int Count, int Lo, int Hi)>();
        if (zoneData is not null && ForeverDbIndex.At(zoneData, 9) is { Length: > 0 } hubText)
        {
            foreach (var hub in hubText.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = hub.Split('~');
                if (p.Length < 7) continue;
                double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var hx);
                double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var hy);
                hubs.Add((p[0], p[1], hx, hy, ForeverDbIndex.ParseInt(p[4]), ForeverDbIndex.ParseInt(p[5]), ForeverDbIndex.ParseInt(p[6])));
            }
        }

        // Each quest goes to the hub nearest the one who gives it, if that's close (HubRadius map units).
        var quests = x.QuestsByMap.TryGetValue(r.Id, out var q0)
            ? q0.Distinct().OrderBy(id => x.Quests[id].Level).ThenBy(id => x.Quests[id].Title, StringComparer.OrdinalIgnoreCase).ToList()
            : new List<int>();
        var byHub = hubs.Select(_ => new List<(int Quest, SpotOf? Spot)>()).ToList();
        var elsewhere = new List<(int Quest, SpotOf? Spot)>();
        var giverNames = new Dictionary<int, string>();
        foreach (var id in quests)
        {
            var giver = Refs(x.Quests[id].Starts).Select(s => (Ref: s, Spot: BestSpot(c, s.Item1, s.Item2, r.Id))).FirstOrDefault(t => t.Spot is not null && t.Spot.Spot.Map == r.Id);
            var start = giver.Spot;
            if (start is not null && c.Name(giver.Ref.Item1, giver.Ref.Item2) is { } giverName) giverNames[id] = giverName;
            var best = -1;
            var bestDistance = HubRadius;
            if (start is not null)
            {
                for (var i = 0; i < hubs.Count; i++)
                {
                    var d = Math.Sqrt(Math.Pow(hubs[i].X - start.Spot.X, 2) + Math.Pow(hubs[i].Y - start.Spot.Y, 2));
                    if (d <= bestDistance) (best, bestDistance) = (i, d);
                }
            }
            (best >= 0 ? byHub[best] : elsewhere).Add((id, start));
        }

        // ForeverDB names a hub with no subzone after the zone and its spot ("Elwynn Forest (76, 72)"); it reads
        // better as the person most of its quests come from ("Guard Thomas").
        for (var i = 0; i < hubs.Count; i++)
        {
            if (!hubs[i].Name.StartsWith(r.Name + " (", StringComparison.Ordinal)) continue;
            var who = byHub[i].Where(e => giverNames.TryGetValue(e.Quest, out var n) && !n.StartsWith("NPC ", StringComparison.Ordinal)).GroupBy(e => giverNames[e.Quest]).OrderByDescending(g => g.Count()).FirstOrDefault()?.Key;
            if (who is not null) hubs[i] = hubs[i] with { Name = who };
        }

        // Summary: how many quests, where most start, and the dungeons here; it reads differently for each faction
        // when they don't see the same quests.
        var instances = x.Instances.Values.Where(i => string.Equals(i.ZoneName, r.Name, StringComparison.OrdinalIgnoreCase)).OrderBy(i => i.LevelLo).ToList();
        bool Sees(string? side, int quest) => side is null || QuestSide(x.Quests[quest]) is not { } qs || qs == side;
        List<PageText> SummaryFor(string? side)
        {
            var parts = new List<object?>();
            var count = quests.Count(q => Sees(side, q));
            var hubCounts = byHub.Select((list, i) => (Count: list.Count(e => Sees(side, e.Quest)), i)).Where(t => t.Count > 0).ToList();
            if (count > 0)
            {
                parts.Add(hubCounts.Count > 0 ? $"{Plural(count, "quest")} from {Plural(hubCounts.Count, "hub")}." : $"{Plural(count, "quest")}.");
                if (hubCounts.Count > 1) parts.Add($" Most start at {hubs[hubCounts.OrderByDescending(t => t.Count).First().i].Name}.");
            }
            else if (zone.Lo > 0)
            {
                parts.Add($"A level {LevelRange(zone.Lo, zone.Hi)} zone.");
            }
            if (instances.Count > 0)
            {
                parts.Add(" ");
                for (var i = 0; i < instances.Count; i++)
                {
                    if (i > 0) parts.Add(i == instances.Count - 1 ? " and " : ", ");
                    parts.Add(LinkText(instances[i].Name, new PageLink(EntityKind.Instance, instances[i].Id)));
                }
                parts.Add(instances.Count == 1 ? " is here too." : " are here too.");
            }
            return Sentence(parts.ToArray());
        }
        var alliance = SummaryFor("A");
        var horde = SummaryFor("H");
        if (string.Concat(alliance.Select(t => t.Text)) == string.Concat(horde.Select(t => t.Text)))
        {
            page.Summary = alliance;
        }
        else
        {
            foreach (var t in alliance) t.Side = "A";
            foreach (var t in horde) t.Side = "H";
            page.Summary = alliance.Concat(horde).ToList();
        }

        if (hubs.Count > 0 && Maps.ZoneMaps.For(r.Id) is not null)
        {
            var biggest = hubs.Max(h => h.Count);
            page.Map = new PageMap { Map = r.Id };
            foreach (var h in hubs) page.Map.Markers.Add(new PageMarker { X = h.X, Y = h.Y, Label = h.Name, Primary = h.Count == biggest, Side = HubSide(h.Side) });
        }

        PageRow QuestRow(int id, SpotOf? spot)
        {
            var data = x.Quests[id];
            var row = c.Row(EntityKind.Quest, id, data.Level > 0 ? data.Level.ToString(CultureInfo.InvariantCulture) : null);
            var sub = new List<string>();
            if (ForeverDbIndex.ClassNames(data.Classes) is { } classes) sub.Add(classes);
            if (ChainLength(c, data) is >= 3 and var length) sub.Add($"chain of {length}");
            row.Sub = sub.Count > 0 ? string.Join(" · ", sub) : null;
            if (data.IsNew) row.Badge = "New";
            if (spot is not null)
            {
                row.Spot = new PageSpot(spot.Spot.Map, spot.Spot.X, spot.Spot.Y);
                row.SpotLabel = giverNames.GetValueOrDefault(id);
            }
            return row;
        }

        // Hubs in level order, the way you level through the zone (ForeverDB lists them by size).
        var hubOrder = Enumerable.Range(0, hubs.Count).OrderBy(i => hubs[i].Lo > 0 ? hubs[i].Lo : 99).ThenBy(i => hubs[i].Hi).ToList();
        foreach (var i in hubOrder)
        {
            if (byHub[i].Count == 0) continue;
            var section = new PageSection { Title = hubs[i].Name, CountNoun = "quest", ShowFirst = 6 };
            foreach (var (id, spot) in byHub[i]) section.Rows.Add(QuestRow(id, spot));
            section.Rows = FoldQuestRows(section.Rows, x);
            page.Sections.Add(section);
        }
        if (elsewhere.Count > 0)
        {
            var section = new PageSection
            {
                Title = hubs.Count > 0 ? $"Elsewhere in {r.Name}" : "Quests",
                CountNoun = "quest",
                ShowFirst = hubs.Count > 0 ? 6 : 12,
            };
            foreach (var (id, spot) in elsewhere) section.Rows.Add(QuestRow(id, spot));
            section.Rows = FoldQuestRows(section.Rows, x);
            page.Sections.Add(section);
        }

        // The side column: hubs, dungeons, rares.
        if (hubs.Count > 0)
        {
            var section = new PageSection { Title = "Quest hubs", Side = true };
            foreach (var h in hubOrder.Select(i => hubs[i]))
                section.Rows.Add(new PageRow
                {
                    Text = h.Name,
                    Detail = h.Lo > 0 ? LevelRange(h.Lo, h.Hi) : null,
                    Tone = SideTone(h.Side) is Tone.Muted ? Tone.Default : SideTone(h.Side),
                    Spot = new PageSpot(r.Id, h.X, h.Y),
                    Side = HubSide(h.Side),
                });
            page.Sections.Add(section);
        }
        if (instances.Count > 0)
        {
            var section = new PageSection { Title = instances.Count == 1 ? (instances[0].Kind == "raid" ? "Raid" : "Dungeon") : "Dungeons and raids", Side = true };
            foreach (var inst in instances)
                section.Rows.Add(c.Row(EntityKind.Instance, inst.Id, inst.LevelLo > 0 ? LevelRange(inst.LevelLo, inst.LevelHi) : null));
            page.Sections.Add(section);
        }
        if (x.RaresByMap.TryGetValue(r.Id, out var rares))
        {
            var section = new PageSection { Title = "Rare spawns", Side = true, ShowFirst = 10 };
            foreach (var id in rares.Distinct().OrderBy(id => x.Rares.TryGetValue(id, out var f) ? ForeverDbIndex.ParseInt(ForeverDbIndex.At(f, 1)) : 0))
            {
                // ForeverDB's rare list by map can name a rare of the next zone (Krethis Shadowspinner, Silverpine
                // Forest, under Tirisfal Glades): one whose spawns seen in Forever are all on other maps is left out.
                // Spots seen in Forever decide; Classic's database puts his one spawn a step over the border.
                if (x.NpcSpots.TryGetValue(id, out var spots) && spots.Where(s => s.Source == Source.Forever).ToList() is { Count: > 0 } seen
                    && seen.All(s => s.Spot.Map != r.Id)) continue;
                var row = c.Row(EntityKind.Npc, id);
                if (x.Rares.TryGetValue(id, out var rare) && ForeverDbIndex.ParseInt(ForeverDbIndex.At(rare, 1)) is > 0 and var lo)
                {
                    row.Detail = LevelRange(lo, ForeverDbIndex.ParseInt(ForeverDbIndex.At(rare, 2)));
                    row.Sub = null;   // the level is on the right already
                }
                section.Rows.Add(row);
            }
            page.Sections.Add(section);
        }

        if (zone.Lo > 0 && zone.Hi > 0) page.Facts.Add(new PageFact { Label = "Levels", Value = LevelRange(zone.Lo, zone.Hi) });
        if (sideName is not null) page.Facts.Add(new PageFact { Label = "Side", Value = sideName });
        foreach (var side in new[] { "A", "H" })
        {
            var count = quests.Count(q => Sees(side, q));
            if (count > 0) page.Facts.Add(new PageFact { Label = "Quests", Value = count.ToString(CultureInfo.InvariantCulture), Side = side });
        }
        if (newQuests > 0) page.Facts.Add(new PageFact { Label = "New Forever quests", Value = newQuests.ToString(CultureInfo.InvariantCulture) });
        page.Facts.Add(new PageFact { Label = "Map ID", Value = r.Id.ToString(CultureInfo.InvariantCulture) });
        return page;
    }

    /// <summary>"A" or "H" for a hub only one faction uses.</summary>
    private static string? HubSide(string? side) => side?.Trim().ToLowerInvariant() switch
    {
        "a" => "A",
        "h" => "H",
        _ => null,
    };

    /// <summary>How close (in map units, 0-100) a quest giver must be to a hub to count as part of it.</summary>
    private const double HubRadius = 6;

    /// <summary>How many quests are in a quest's chain, counted as its own page counts them.</summary>
    private static int ChainLength(PageContext c, QuestData q)
    {
        if (c.ChainLengths.TryGetValue(q.Id, out var known)) return known;
        var length = ChainSections(c, q).FirstOrDefault(s => s.Kind == SectionKind.Progress)?.Rows.Count ?? 1;
        c.ChainLengths[q.Id] = length;
        return length;
    }

    private static EntityPage InstancePage(PageContext c, EntityRecord r)
    {
        var x = c.X;
        var inst = x.Instances[r.Id];
        var page = NewPage(r);
        var kindName = inst.Kind == "raid" ? "Raid" : "Dungeon";

        page.Tags.Add(new PageTag { Text = kindName, Tone = Tone.Accent });
        if (inst.LevelLo > 0) page.Tags.Add(new PageTag { Text = LevelsTag(inst.LevelLo, inst.LevelHi) });
        if (inst.Size > 0) page.Tags.Add(new PageTag { Text = $"{inst.Size} players" });
        if (inst.Status is not null) page.Tags.Add(new PageTag { Text = inst.Status, Tone = Tone.Warning });
        var opening = inst.Kind == "raid" && inst.Status is null ? ForeverDbIndex.RaidOpening : null;
        if (opening is not null) page.Tags.Add(new PageTag { Text = opening, Tone = Tone.Warning });

        // The entrance: "name^kind^map^x^y^zone^src^bosses" (the gear finder's instance list)
        var entrance = x.Table("gfInst")?.String((long)r.Id)?.Split('^');
        int? entranceMap = entrance is not null && ForeverDbIndex.ParseInt(ForeverDbIndex.At(entrance, 2)) is > 0 and var em ? em : null;
        if (inst.Entrances.Count > 0 && Maps.ZoneMaps.For(inst.Entrances[0].Map) is not null)
        {
            var main = inst.Entrances[0].Map;
            page.Map = new PageMap { Map = main };
            foreach (var (em2, ex2, ey2) in inst.Entrances.Where(e => e.Map == main))
                page.Map.Markers.Add(new PageMarker { X = ex2, Y = ey2, Label = $"{inst.Name} entrance", Primary = true });
            var others = inst.Entrances.Where(e => e.Map != main).Select(e => $"{x.ZoneName(e.Map) ?? "map " + e.Map} {e.X:0.#}, {e.Y:0.#}").Distinct().ToList();
            if (others.Count > 0) page.Facts.Add(new PageFact { Label = "Also enter from", Value = string.Join("; ", others) });
        }
        else if (entranceMap is int map && Maps.ZoneMaps.For(map) is not null
            && double.TryParse(ForeverDbIndex.At(entrance!, 3), NumberStyles.Float, CultureInfo.InvariantCulture, out var ex)
            && double.TryParse(ForeverDbIndex.At(entrance!, 4), NumberStyles.Float, CultureInfo.InvariantCulture, out var ey))
        {
            page.Map = new PageMap { Map = map, Markers = { new PageMarker { X = ex, Y = ey, Label = $"{inst.Name} entrance", Primary = true } } };
        }
        else if (inst.Entrance is { } e && Maps.ZoneMaps.For(e.Map) is not null)
        {
            page.Map = new PageMap { Map = e.Map, Markers = { new PageMarker { X = e.X, Y = e.Y, Label = $"{inst.Name} entrance", Primary = true } } };
        }

        var zoneName = inst.ZoneName ?? (entrance is not null && ForeverDbIndex.At(entrance, 5) is { Length: > 0 } z ? z : null);
        PageLink? zoneLink = zoneName is not null && c.ZoneByName.TryGetValue(zoneName, out var zoneId) ? new PageLink(EntityKind.Zone, zoneId) : null;

        // Summary: how many bosses, the last one, and where the entrance is.
        var bossNames = inst.Bosses.Count > 0 ? inst.Bosses.Select(b => (b.Npc, b.Name)).ToList() : inst.BossNamesFromClient.Select(n => (Npc: 0, Name: n)).ToList();
        if (bossNames.Count > 0)
        {
            var last = bossNames[^1];
            PageLink? lastLink = last.Npc > 0 && c.Exists(EntityKind.Npc, last.Npc) ? new PageLink(EntityKind.Npc, last.Npc) : null;
            page.Summary = Sentence(
                bossNames.Count == 1 ? "1 boss: " : $"{bossNames.Count} bosses, ending with ",
                LinkText(last.Name, lastLink),
                zoneName is not null ? ". The entrance is in " : ".",
                zoneName is not null ? LinkText(zoneName, zoneLink) : null,
                zoneName is not null ? "." : null);
        }

        // One tab per boss: gear first, then recipes, then everything else.
        if (inst.Bosses.Count > 0)
        {
            var tabs = new PageSection { Title = "Bosses", Kind = SectionKind.Tabs, Tabs = new List<PageTab>() };
            for (var i = 0; i < inst.Bosses.Count; i++)
            {
                var (npc, bossName, loot) = inst.Bosses[i];
                var drops = ParseLoot(loot).OrderByDescending(d => d.Chance).ToList();
                var kills = drops.Count > 0 ? drops.Max(d => d.Kills) : 0;
                var tab = new PageTab
                {
                    Title = bossName,
                    Link = npc > 0 && c.Exists(EntityKind.Npc, npc) ? new PageLink(EntityKind.Npc, npc) : null,
                    Note = $"Boss {i + 1} of {inst.Bosses.Count}" + (kills > 0 ? $" · {Plural(kills, "kill")} seen in Forever" : string.Empty),
                    Icon = npc > 0 ? PortraitData.IconFor(npc) : null,
                    Sub = string.Join(" · ", new[] { npc > 0 && NpcLevel(x, npc) is { } lv ? $"Level {lv}" : null, kills > 0 ? Plural(kills, "kill") : null }.Where(t => t is not null)),
                };

                var gear = new PageSection { Title = "Gear", Kind = SectionKind.Loot };
                var recipes = new PageSection { Title = "Recipes", Kind = SectionKind.Loot };
                var other = new PageSection { Title = "Other drops", Kind = SectionKind.Loot, ShowFirst = 5 };
                var world = new PageSection
                {
                    Title = "World drops", Kind = SectionKind.Loot, ShowFirst = 3,
                    Note = "Not this boss's own loot: these can drop from many creatures of its level.",
                };
                foreach (var d in drops)
                {
                    var row = c.Row(EntityKind.Item, d.Item, d.Chance > 0 ? Percent(d.Chance) : "chance unknown", d.Source);
                    if (d.Chance > 0) row.Chance = d.Chance;
                    var target = WorldDropData.Instance.IsWorldDrop(npc, d.Item) ? world
                        : IsGearItem(x, d.Item) ? gear
                        : IsRecipeItem(x, d.Item) ? recipes
                        : other;
                    target.Rows.Add(row);
                }
                if (drops.Count == 0) gear.Note = "Loot isn't known yet.";
                else if (kills == 0 && inst.Kind == "raid")
                    tab.Note += inst.Status is not null || opening is not null
                        ? " · Classic's loot: Blizzard keeps Forever's raid loot hidden until the raid opens"
                        : " · Classic's loot: nobody has recorded a kill in Forever yet";
                tab.Sections.AddRange(new[] { gear, recipes, other, world }.Where(s => s.Rows.Count > 0 || (s != world && s.Note is not null)));
                tabs.Tabs.Add(tab);
            }
            page.Sections.Add(tabs);
        }
        else if (inst.BossNamesFromClient.Count > 0)
        {
            var bosses = new PageSection { Title = "Bosses", Kind = SectionKind.Progress, Note = "Boss order from the Forever client. Loot isn't known yet." };
            foreach (var name in inst.BossNamesFromClient) bosses.Rows.Add(new PageRow { Text = name, Number = bosses.Rows.Count + 1 });
            page.Sections.Add(bosses);
        }
        else
        {
            page.Sections.Add(new PageSection { Title = "Bosses", Note = "Forever hasn't shown this dungeon's bosses or loot yet: ForeverDB has no entry for it." });
            if (zoneName is not null)
                page.Summary = Sentence("A Forever dungeon. The entrance is in ", LinkText(zoneName, zoneLink), ".");
        }

        // Quests, by side, in the side column.
        var quests = inst.Quests.Where(q => x.Quests.ContainsKey(q)).Distinct().OrderBy(q => x.Quests[q].Level).ToList();
        foreach (var (side, title) in new[] { ("a", "Quests · Alliance"), ("h", "Quests · Horde"), (string.Empty, "Quests") })
        {
            var list = quests.Where(q => (ForeverDbIndex.SideName(x.Quests[q].Side) is null ? string.Empty : x.Quests[q].Side!.Trim().ToLowerInvariant()) == side).ToList();
            if (list.Count == 0) continue;
            var section = new PageSection { Title = side.Length == 0 && quests.Count != list.Count ? "Quests · Both sides" : title, Side = true };
            foreach (var id in list)
            {
                var row = c.Row(EntityKind.Quest, id);
                if (ForeverDbIndex.ClassNames(x.Quests[id].Classes) is { } classes) row.Sub = classes;
                if (x.Quests[id].Level > 0) row.Detail = x.Quests[id].Level.ToString(CultureInfo.InvariantCulture);
                section.Rows.Add(row);
            }
            page.Sections.Add(section);
        }

        page.Facts.Add(new PageFact { Label = "Type", Value = kindName });
        if (opening is not null) page.Facts.Add(new PageFact { Label = "Opens", Value = ForeverDbIndex.RaidsOpen.ToString("d MMMM yyyy", CultureInfo.InvariantCulture) });
        if (ForeverDbIndex.RaidEntry.TryGetValue(r.Id, out var entry)) page.Facts.Add(new PageFact { Label = "To enter", Value = entry });

        // The attunement: the quest chain that ends in the raid's key, one per side, beside the page.
        if (ForeverDbIndex.RaidKeyItem.TryGetValue(r.Id, out var key) && x.RewardedBy.TryGetValue(key, out var keyQuests))
        {
            foreach (var quest in keyQuests.Distinct().Where(q => x.Quests.ContainsKey(q)))
            {
                var q = x.Quests[quest];
                if (ChainSections(c, q).FirstOrDefault(s => s.Kind == SectionKind.Progress) is not { } chain) continue;
                chain.Title = $"{c.Name(EntityKind.Item, key) ?? "Attunement"} · {ForeverDbIndex.SideName(q.Side) ?? "both sides"}";
                chain.Aside = Plural(chain.Rows.Count, "quest");
                chain.Note = null;
                chain.Side = true;
                chain.ShowTo = QuestSide(q);
                foreach (var row in chain.Rows) { row.Highlight = false; row.Tag = null; }
                chain.Rows[^1].Highlight = true;
                page.Sections.Add(chain);
            }
        }
        if (inst.Size > 0) page.Facts.Add(new PageFact { Label = "Group size", Value = $"{inst.Size} players" });
        if (inst.LevelLo > 0) page.Facts.Add(new PageFact { Label = "Levels", Value = LevelRange(inst.LevelLo, inst.LevelHi) });
        if (zoneName is not null) page.Facts.Add(new PageFact { Label = "Zone", Value = zoneName, Link = zoneLink });
        if (bossNames.Count > 0)
            page.Facts.Add(new PageFact
            {
                Label = "Last boss",
                Value = bossNames[^1].Name,
                Link = bossNames[^1].Npc > 0 && c.Exists(EntityKind.Npc, bossNames[^1].Npc) ? new PageLink(EntityKind.Npc, bossNames[^1].Npc) : null,
            });
        page.Facts.Add(new PageFact { Label = "Instance ID", Value = r.Id.ToString(CultureInfo.InvariantCulture) });
        return page;
    }

    // ---------------------------------------------------------------- spells

    private static EntityPage SpellPage(PageContext c, EntityRecord r)
    {
        var x = c.X;
        var page = NewPage(r);
        page.Facts.Add(new PageFact { Label = "Spell ID", Value = r.Id.ToString(CultureInfo.InvariantCulture) });

        page.Icon = SpellIcon(x, r.Id);
        page.ShowIcon = page.Icon is not null;
        if (x.ClassSpells.TryGetValue(r.Id, out var spell))
        {
            foreach (var cls in spell.Classes) page.Tags.Add(new PageTag { Text = cls });
            if (spell.Rank.Length > 0) page.Tags.Add(new PageTag { Text = spell.Rank, Tone = Tone.Muted });
            if (spell.Level > 0) page.Tags.Add(new PageTag { Text = $"Level {spell.Level}" });
            var who = string.Join(" and ", spell.Classes);
            page.Summary = spell.Quest is not null
                ? Sentence($"A {who} spell, learned from the quest ",
                    LinkText(spell.Quest, spell.QuestId > 0 && c.Exists(EntityKind.Quest, spell.QuestId) ? new PageLink(EntityKind.Quest, spell.QuestId) : null),
                    spell.Level > 0 ? $" at level {spell.Level}." : ".")
                : Sentence($"A {who} spell, learned from your class trainer" + (spell.Level > 0 ? $" at level {spell.Level}." : "."));
            page.Facts.Add(new PageFact { Label = spell.Classes.Count > 1 ? "Classes" : "Class", Value = string.Join(", ", spell.Classes) });
            if (spell.Level > 0) page.Facts.Add(new PageFact { Label = "Learned at level", Value = spell.Level.ToString(CultureInfo.InvariantCulture) });
            if (spell.Rank.Length > 0) page.Facts.Add(new PageFact { Label = "Rank", Value = spell.Rank });
            if (spell.Quest is not null)
            {
                var fact = new PageFact { Label = "Learned from", Value = "the quest " + spell.Quest };
                if (spell.QuestId > 0 && c.Exists(EntityKind.Quest, spell.QuestId)) fact.Link = new PageLink(EntityKind.Quest, spell.QuestId);
                page.Facts.Add(fact);
            }
            else
            {
                page.Facts.Add(new PageFact { Label = "Learned from", Value = "your class trainer" });
            }

            var ranks = x.ClassSpells.Where(s => s.Value.Name == spell.Name && s.Value.Classes.SequenceEqual(spell.Classes))
                .OrderBy(s => s.Value.Level).ToList();
            if (ranks.Count > 1)
            {
                var section = new PageSection { Title = "All ranks" };
                foreach (var (id, s) in ranks)
                {
                    var row = c.Row(EntityKind.Spell, id, s.Level > 0 ? $"level {s.Level}" : null, s.Rank);
                    row.Highlight = id == r.Id;
                    section.Rows.Add(row);
                }
                page.Sections.Add(section);
            }
            return page;
        }

        if (x.Recipes.TryGetValue(r.Id, out var recipe))
        {
            page.Tags.Add(new PageTag { Text = recipe.Profession, Tone = Tone.Accent });
            if (recipe.Skill > 0) page.Tags.Add(new PageTag { Text = $"Skill {recipe.Skill}" });
            if (recipe.IsNew) page.Tags.Add(new PageTag { Text = "New in Forever", Tone = Tone.New });
            if (StatusNote(recipe.Status) is { } status) page.Tags.Add(new PageTag { Text = status, Tone = Tone.Warning });
            if (recipe.Makes > 0)
            {
                page.Summary = Sentence($"A {recipe.Profession} recipe that makes ",
                    LinkText(c.Name(EntityKind.Item, recipe.Makes) ?? "an item not known yet", c.Exists(EntityKind.Item, recipe.Makes) ? new PageLink(EntityKind.Item, recipe.Makes) : null),
                    recipe.MakesCount > 1 ? $" (×{recipe.MakesCount.ToString("0.#", CultureInfo.InvariantCulture)})." : ".");
                page.TitleTone = ItemTone(x, recipe.Makes);
            }
            else if (recipe.Effect is not null)
            {
                page.Summary = Sentence($"A {recipe.Profession} recipe: {recipe.Effect.TrimEnd('.')}.");
            }
            page.Facts.Add(new PageFact { Label = "Profession", Value = recipe.Profession });
            if (recipe.Skill > 0) page.Facts.Add(new PageFact { Label = "Skill needed", Value = recipe.Skill.ToString(CultureInfo.InvariantCulture) });
            if (recipe.Grey > 0)
                page.Facts.Add(new PageFact { Label = "Skill-ups", Value = $"yellow at {recipe.Yellow}, green at {recipe.Green}, grey at {recipe.Grey}" });
            var recipeItemId = recipe.LearnedFrom.StartsWith('i') ? ForeverDbIndex.ParseInt(recipe.LearnedFrom[1..]) : 0;
            var learned = recipe.LearnedFrom switch
            {
                "t" => recipe.TrainerCost > 0 ? $"a trainer, for {Money(recipe.TrainerCost)}" : "a trainer",
                "a" => "learned automatically",
                _ when recipe.LearnedFrom.StartsWith('i') => null,
                _ => null,
            };
            if (learned is not null) page.Facts.Add(new PageFact { Label = "Learned from", Value = learned });
            else if (recipe.LearnedFrom.StartsWith('i') && ForeverDbIndex.ParseInt(recipe.LearnedFrom[1..]) is > 0 and var recipeItem)
            {
                var fact = new PageFact { Label = "Learned from", Value = c.Name(EntityKind.Item, recipeItem) ?? $"item {recipeItem}" };
                if (c.Exists(EntityKind.Item, recipeItem)) fact.Link = new PageLink(EntityKind.Item, recipeItem);
                page.Facts.Add(fact);
            }
            if (recipe.Trainers is { } trainers && recipe.LearnedFrom == "t")
                page.Facts.Add(new PageFact { Label = "Trainers", Value = $"{trainers.Alliance} Alliance, {trainers.Horde} Horde" });
            if (recipe.ForeverVendors > 0)
                page.Facts.Add(new PageFact { Label = "Vendors", Value = recipe.ForeverVendors == 1 ? "players saw 1 vendor sell the recipe in Forever" : $"players saw {recipe.ForeverVendors} vendors sell the recipe in Forever" });
            else if (recipe.ClassicVendors > 0)
                page.Facts.Add(new PageFact { Label = "Vendors", Value = recipe.ClassicVendors == 1 ? "1 vendor sold the recipe in Classic" : $"{recipe.ClassicVendors} vendors sold the recipe in Classic" });
            if (recipe.Drops is not null)
            {
                var more = recipe.DropSources > 3 ? $" and {recipe.DropSources - 3} more" : string.Empty;
                page.Facts.Add(new PageFact { Label = "Recipe drops from", Value = $"{recipe.Drops}{more} (Classic data)" });
            }
            if (recipe.QuestText is not null) page.Facts.Add(new PageFact { Label = "Quest reward", Value = recipe.QuestText });
            if (recipeItemId > 0 && ItemFactSet.Parse(x.ItemFacts(recipeItemId), x.Professions, x.RepRanks).Reputation is { } reputation)
                page.Facts.Add(new PageFact { Label = "Reputation needed", Value = reputation });
            if (recipe.MerchantsFavor > 0)
                page.Facts.Add(new PageFact { Label = "Merchant's Favor", Value = recipe.MerchantsFavor.ToString(CultureInfo.InvariantCulture) });
            if (recipe.Effect is not null) page.Facts.Add(new PageFact { Label = "Effect", Value = recipe.Effect });
            if (recipe.Tools is not null) page.Facts.Add(new PageFact { Label = "Tools", Value = recipe.Tools });
            if (recipe.Station is not null) page.Facts.Add(new PageFact { Label = "Made near", Value = recipe.Station });
            if (recipe.IsNew) page.Facts.Add(new PageFact { Label = "Forever", Value = "New in Forever: Classic didn't have this recipe" });

            switch (recipe.Status)
            {
                case RecipeStatus.HiddenUntilFound:
                    page.Facts.Add(new PageFact
                    {
                        Label = "Hidden until found",
                        Value = (recipe.UnnamedItems.Contains(recipe.Makes) && recipe.Makes > 0
                                ? "The game hides the item this makes until players find it"
                                : "The game hides one of its reagents until players find it")
                            + (recipe.UnnamedItems.All(i => c.Name(EntityKind.Item, i) is not null)
                                ? ". AllTheThings' Forever database has its name"
                                : ", so its name isn't known yet"),
                    });
                    break;
                case RecipeStatus.Speculation:
                    page.Facts.Add(new PageFact { Label = "Probably not in Forever", Value = string.Join(". ", recipe.Doubts) });
                    break;
                case RecipeStatus.NotConfirmed:
                    page.Facts.Add(new PageFact { Label = "Not confirmed in Forever", Value = string.Join(". ", recipe.Doubts) });
                    break;
                case RecipeStatus.Confirmed when recipe.Doubts.Count > 0:
                    page.Facts.Add(new PageFact { Label = "Seen in Forever", Value = string.Join(". ", recipe.SeenInForever) });
                    page.Facts.Add(new PageFact { Label = "ForeverDB's note", Value = string.Join(". ", recipe.Doubts) + ", but players have seen it, so it's listed as in the game" });
                    break;
            }

            PageRow ItemRow(int item, string? detail)
            {
                var row = c.Row(EntityKind.Item, item, detail);
                if (recipe.Status == RecipeStatus.HiddenUntilFound && recipe.UnnamedItems.Contains(item))
                {
                    if (c.Name(EntityKind.Item, item) is null) row.Text = $"Undiscovered item (ID {item})";
                    row.Tag = "hidden until found";
                }
                return row;
            }

            if (recipe.Makes > 0)
            {
                var count = recipe.MakesCount > 1 ? "×" + recipe.MakesCount.ToString("0.#", CultureInfo.InvariantCulture) : null;
                page.Sections.Add(new PageSection { Title = "Makes", Kind = SectionKind.Loot, Rows = { ItemRow(recipe.Makes, count) } });
            }
            if (recipe.Reagents.Count > 0)
            {
                var section = new PageSection { Title = "Reagents", Kind = SectionKind.Loot };
                foreach (var (item, count) in recipe.Reagents)
                {
                    var row = ItemRow(item, $"×{count}");
                    row.Tag ??= x.SoldBy.ContainsKey(item) ? "sold by vendors" : null;
                    section.Rows.Add(row);
                }
                page.Sections.Add(section);
            }

            // What Forever changed: how the recipe was in Classic.
            // ForeverDB sometimes lists "what it makes" as changed when Classic made the same thing; that isn't a change.
            var changes = recipe.ChangedFromClassic
                .Where(k => k != "product" || recipe.ClassicMakes is not { } m || m.Item != recipe.Makes || m.Count != (int)Math.Round(recipe.MakesCount))
                .ToList();
            if (changes.Count > 0)
            {
                var changed = changes.Select(k => k switch
                {
                    "reagents" => "reagents",
                    "skill" => "skill colours",
                    "product" => "what it makes",
                    "profession" => "profession",
                    _ => k,
                });
                var section = new PageSection { Title = "In Classic", Note = $"Different now: {string.Join(", ", changed)}." };
                if (recipe.ClassicMakes is { } classicMakes && changes.Contains("product"))
                    section.Rows.Add(c.Row(EntityKind.Item, classicMakes.Item, classicMakes.Count > 1 ? $"×{classicMakes.Count}" : null, "made"));
                foreach (var (item, count) in changes.Contains("reagents") ? recipe.ClassicReagents : new())
                    section.Rows.Add(c.Row(EntityKind.Item, item, $"×{count}", "needed"));
                if (recipe.ClassicColours is { } colours && changes.Contains("skill"))
                    section.Rows.Add(new PageRow { Text = $"Yellow at {colours.Yellow}, grey at {colours.Grey}", Tag = "skill colours" });
                if (recipe.ClassicProfession is not null && changes.Contains("profession"))
                    section.Rows.Add(new PageRow { Text = recipe.ClassicProfession, Tag = "profession" });
                page.Sections.Add(section);
            }
        }

        return page;
    }
}
