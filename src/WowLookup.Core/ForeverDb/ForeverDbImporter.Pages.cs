using System.Globalization;
using WowLookup.Core.Pages;

namespace WowLookup.Core.ForeverDb;

public static partial class ForeverDbImporter
{
    /// <summary>Most places listed for one NPC or object before the rest are summarised.</summary>
    private const int MaxSpots = 12;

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
            return new PageRow
            {
                Text = name ?? $"Unknown {KindLabel(kind).ToLowerInvariant()} (ID {id})",
                Link = name is null ? null : new PageLink(kind, id),
                Detail = detail,
                Tag = tag,
                Indent = indent,
            };
        }

        public PageRow SpotRow(SpotOf s) => new()
        {
            Text = X.ZoneName(s.Spot.Map) ?? $"Map {s.Spot.Map}",
            Detail = string.Create(CultureInfo.InvariantCulture, $"{s.Spot.X:0.0}, {s.Spot.Y:0.0}"),
            Tag = s.Source,
            Spot = new PageSpot(s.Spot.Map, s.Spot.X, s.Spot.Y),
            Link = ZoneByName.TryGetValue(X.ZoneName(s.Spot.Map) ?? string.Empty, out var zone) ? new PageLink(EntityKind.Zone, zone) : null,
        };

        public string? QuestLine(int id) =>
            X.Quests.TryGetValue(id, out var q) ? QuestSubtitle(q) : null;
    }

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
                _ => null,
            };
            if (page is null) continue;
            page.Sections.RemoveAll(s => s.Rows.Count == 0 && string.IsNullOrEmpty(s.Note));
            pages.Add(page);
        }
        return pages;
    }

    private static EntityPage NewPage(EntityRecord r) => new() { Kind = r.Kind, Id = r.Id, Title = r.Name, Subtitle = r.Subtitle };

    private static void PrepareIndexes(PageContext c)
    {
        var x = c.X;

        foreach (var (id, name, _, _, _) in x.Zones) c.ZoneByName.TryAdd(name, id);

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

        page.Facts.Add(new PageFact { Label = "Item ID", Value = r.Id.ToString(CultureInfo.InvariantCulture) });
        if (facts.IsNew) page.Facts.Add(new PageFact { Label = "Forever", Value = "New in Forever" });
        else if (facts.IsChanged) page.Facts.Add(new PageFact { Label = "Forever", Value = "Different from Classic" });
        if (x.SeasonOfDiscoveryNamedItems.Contains(r.Id))
            page.Facts.Add(new PageFact { Label = "Not confirmed in Forever", Value = "A Season of Discovery item: ForeverDB doesn't list it, so its name comes from Season of Discovery data" });
        if (facts.Reputation is not null) page.Facts.Add(new PageFact { Label = "Reputation needed", Value = facts.Reputation });
        if (facts.DropsSeen > 0)
            page.Facts.Add(new PageFact
            {
                Label = "Seen dropping",
                Value = string.Create(CultureInfo.InvariantCulture, $"{facts.DropsSeen:N0} times by {facts.PlayersSeen:N0} players"),
            });

        // Where to get it: bosses, the world, vendors, crafting, quests.
        if (c.BossDrops.TryGetValue(r.Id, out var bossDrops))
        {
            var section = new PageSection { Title = "Dropped by bosses" };
            foreach (var d in bossDrops.OrderByDescending(d => d.Chance))
            {
                var row = d.Npc > 0 ? c.Row(EntityKind.Npc, d.Npc) : new PageRow { Text = d.BossName };
                row.Text = d.BossName;
                row.Detail = DropDetail(d.Chance, d.Kills);
                row.Tag = x.Instances.TryGetValue(d.Instance, out var inst) ? $"{inst.Name} · {d.Source}" : d.Source;
                section.Rows.Add(row);
            }
            page.Sections.Add(section);
        }

        if (facts.DropSource is not null || x.CommunityDrops.ContainsKey(r.Id))
        {
            var section = new PageSection { Title = "Drops in the world" };
            if (facts.DropSource is not null)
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
                    if (facts.DropSource == name) continue;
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
            var section = new PageSection { Title = "Quest item drops from" };
            if (shown.Any(s => s.Source == Source.Classic))
                section.Note = "Chances marked Classic data are from the original game and may differ in Forever.";
            foreach (var s in shown.OrderByDescending(s => s.Chance ?? -1))
                section.Rows.Add(c.Row(s.Kind, s.Id, s.Chance is > 0 ? DropDetail(s.Chance.Value, s.Corpses, "corpses") : null, s.Source));
            page.Sections.Add(section);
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

        if (facts.Quest is not null)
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

        return page;
    }

    private static string DropDetail(double chance, int count, string what = "kills")
    {
        if (chance <= 0) return "chance unknown";
        var text = Percent(chance);
        return count > 0 ? $"{text} over {count.ToString("N0", CultureInfo.InvariantCulture)} {what}" : text;
    }

    // ---------------------------------------------------------------- NPCs and objects

    private static EntityPage NpcPage(PageContext c, EntityRecord r)
    {
        var x = c.X;
        var page = NewPage(r);
        page.Facts.Add(new PageFact { Label = "NPC ID", Value = r.Id.ToString(CultureInfo.InvariantCulture) });
        if (x.NpcTitles.TryGetValue(r.Id, out var title)) page.Facts.Add(new PageFact { Label = "Title", Value = title });
        if (x.Trains.TryGetValue(r.Id, out var trains)) page.Facts.Add(new PageFact { Label = "Trains", Value = string.Join(", ", trains.Distinct()) });

        if (x.Rares.TryGetValue(r.Id, out var rare))
        {
            var label = RareLabel(rare);
            page.Facts.Add(new PageFact { Label = "Rare", Value = label.Length > "Rare · ".Length ? label["Rare · ".Length..] : "yes" });
            var lo = ForeverDbIndex.ParseInt(ForeverDbIndex.At(rare, 7));
            var hi = ForeverDbIndex.ParseInt(ForeverDbIndex.At(rare, 8));
            if (lo > 0) page.Facts.Add(new PageFact { Label = "Respawn", Value = hi > lo ? $"{Duration(lo)} to {Duration(hi)}" : Duration(lo) });
        }

        if (x.BossOf.TryGetValue(r.Id, out var instId) && x.Instances.TryGetValue(instId, out var inst))
            page.Facts.Add(new PageFact { Label = "Boss in", Value = inst.Name, Link = new PageLink(EntityKind.Instance, instId) });

        if (x.NpcSpots.TryGetValue(r.Id, out var spots)) page.Sections.Add(PlacesSection(c, spots));

        if (x.BossOf.ContainsKey(r.Id))
        {
            var section = new PageSection { Title = "Drops" };
            foreach (var instance in x.Instances.Values)
            {
                foreach (var (npc, _, loot) in instance.Bosses.Where(b => b.Npc == r.Id))
                {
                    foreach (var drop in ParseLoot(loot).OrderByDescending(d => d.Chance))
                        section.Rows.Add(c.Row(EntityKind.Item, drop.Item, DropDetail(drop.Chance, drop.Kills), drop.Source));
                }
            }
            page.Sections.Add(section);
        }

        // Rare loot: "item,?,?,src,name~..." (src s = seen in Forever, c = Classic data)
        if (rare is not null && ForeverDbIndex.At(rare, 15) is { Length: > 0 } rareLoot)
        {
            var section = new PageSection { Title = "Drops" };
            foreach (var entry in rareLoot.Split('~', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = entry.Split(',');
                var item = ForeverDbIndex.ParseInt(ForeverDbIndex.At(p, 0));
                if (item <= 0) continue;
                var row = c.Row(EntityKind.Item, item, null, ForeverDbIndex.At(p, 3) == "s" ? Source.Forever : Source.Classic);
                if (row.Link is null && ForeverDbIndex.At(p, 4) is { Length: > 0 } name) row.Text = name;
                section.Rows.Add(row);
            }
            page.Sections.Add(section);
        }

        AddSeenDrops(c, page, EntityKind.Npc, r);

        if (x.Sells.TryGetValue(r.Id, out var sells))
        {
            var section = new PageSection { Title = "Sells" };
            foreach (var (item, price, limited) in sells.OrderBy(s => c.Name(EntityKind.Item, s.Item), StringComparer.OrdinalIgnoreCase))
                section.Rows.Add(c.Row(EntityKind.Item, item, Money(price), limited ? "limited stock" : null));
            page.Sections.Add(section);
        }

        AddQuestSections(c, page, EntityKind.Npc, r.Id, "Kill or talk to for quests");
        return page;
    }

    private static EntityPage ObjectPage(PageContext c, EntityRecord r)
    {
        var page = NewPage(r);
        page.Facts.Add(new PageFact { Label = "Object ID", Value = r.Id.ToString(CultureInfo.InvariantCulture) });
        if (c.X.ObjectSpots.TryGetValue(r.Id, out var spots)) page.Sections.Add(PlacesSection(c, spots));
        AddSeenDrops(c, page, EntityKind.Object, r);
        AddQuestSections(c, page, EntityKind.Object, r.Id, "Used for quests");
        return page;
    }

    /// <summary>
    /// Items players saw drop from this creature or object. ForeverDB names a drop's source without numbering it,
    /// so this only shows when no other creature or object shares the name.
    /// </summary>
    private static void AddSeenDrops(PageContext c, EntityPage page, EntityKind kind, EntityRecord r)
    {
        if (c.SourceLink(r.Name) != new PageLink(kind, r.Id) || !c.DropsBySource.TryGetValue(r.Name, out var drops)) return;
        var shown = page.Sections.Where(s => s.Title == "Drops").SelectMany(s => s.Rows).Select(row => row.Link).ToHashSet();
        var section = new PageSection
        {
            Title = page.Sections.Any(s => s.Title == "Drops") ? "Also seen dropping" : "Drops",
            Note = "Items whose likeliest source players found to be this, and drops Drop Tables players recorded.",
        };
        foreach (var d in drops.OrderByDescending(d => d.Chance))
        {
            if (shown.Contains(new PageLink(EntityKind.Item, d.Item))) continue;
            section.Rows.Add(c.Row(EntityKind.Item, d.Item, d.Chance > 0 ? DropDetail(d.Chance, d.Corpses, "corpses") : "chance unknown", d.Source));
        }
        if (section.Rows.Count > 0) page.Sections.Add(section);
    }

    private static PageSection PlacesSection(PageContext c, List<SpotOf> spots)
    {
        var section = new PageSection { Title = "Where to find" };
        foreach (var s in spots.Take(MaxSpots)) section.Rows.Add(c.SpotRow(s));
        if (spots.Count > MaxSpots) section.Note = string.Create(CultureInfo.InvariantCulture, $"{spots.Count:N0} places known; the first {MaxSpots} are listed.");
        return section;
    }

    private static void AddQuestSections(PageContext c, EntityPage page, EntityKind kind, int id, string objectiveTitle)
    {
        if (c.Starts.TryGetValue((kind, id), out var starts)) page.Sections.Add(QuestList(c, "Starts quests", starts));
        if (c.Ends.TryGetValue((kind, id), out var ends)) page.Sections.Add(QuestList(c, "Ends quests", ends));

        if (c.ObjectiveOf.TryGetValue((kind, id), out var objectiveOf))
        {
            var section = new PageSection { Title = objectiveTitle };
            foreach (var (quest, count) in objectiveOf.Distinct())
                section.Rows.Add(c.Row(EntityKind.Quest, quest, count > 1 ? $"×{count}" : null, c.QuestLine(quest)));
            page.Sections.Add(section);
        }

        if (c.QuestItemsFrom.TryGetValue((kind, id), out var questItems))
        {
            var section = new PageSection { Title = "Drops quest items" };
            foreach (var (item, chance, source) in questItems)
                section.Rows.Add(c.Row(EntityKind.Item, item, chance is > 0 ? Percent(chance.Value) : null, source));
            page.Sections.Add(section);
        }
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
        var page = NewPage(r);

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
        if (q.IsNew) page.Facts.Add(new PageFact { Label = "Forever", Value = "New in Forever" });
        if (q.PlayersSaw > 0) page.Facts.Add(new PageFact { Label = "Seen by", Value = $"{q.PlayersSaw.ToString("N0", CultureInfo.InvariantCulture)} ForeverDB players" });
        page.Facts.Add(new PageFact { Label = "Data", Value = q.Source });

        // What to do.
        var objective = new PageSection { Title = "Objective" };
        if (q.ObjectiveText is not null) objective.Note = q.ObjectiveText;
        foreach (var ((kind, id), count) in Objectives(q.Objectives))
        {
            var row = c.Row(kind, id, count > 1 ? $"×{count}" : null, q.ObjectivesSource);
            row.Text = kind switch
            {
                EntityKind.Npc => "Kill or talk to: " + row.Text,
                EntityKind.Object => "Use: " + row.Text,
                _ => "Collect: " + row.Text,
            };
            objective.Rows.Add(row);
        }
        page.Sections.Add(objective);

        var startEnd = new PageSection { Title = "Start and finish" };
        foreach (var (kind, id) in Refs(q.Starts))
        {
            var row = StartEndRow(c, kind, id);
            row.Text = "Starts: " + row.Text;
            startEnd.Rows.Add(row);
        }
        foreach (var (kind, id) in Refs(q.Ends))
        {
            var row = StartEndRow(c, kind, id);
            row.Text = "Ends: " + row.Text;
            startEnd.Rows.Add(row);
        }
        page.Sections.Add(startEnd);

        page.Sections.AddRange(ChainSections(c, q));
        return page;
    }

    private static PageRow StartEndRow(PageContext c, EntityKind kind, int id)
    {
        var row = c.Row(kind, id);
        var spots = kind switch
        {
            EntityKind.Npc => c.X.NpcSpots.GetValueOrDefault(id),
            EntityKind.Object => c.X.ObjectSpots.GetValueOrDefault(id),
            _ => null,
        };
        if (spots is { Count: > 0 })
        {
            var s = spots[0];
            row.Detail = string.Create(CultureInfo.InvariantCulture, $"{c.X.ZoneName(s.Spot.Map) ?? "Map " + s.Spot.Map} {s.Spot.X:0.0}, {s.Spot.Y:0.0}");
            row.Spot = new PageSpot(s.Spot.Map, s.Spot.X, s.Spot.Y);
            row.Tag = s.Source;
        }
        else if (kind == EntityKind.Item)
        {
            row.Detail = "an item that starts the quest";
        }
        return row;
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
        queue.Enqueue((q.Id, 0));
        while (queue.Count > 0 && after.Count < MaxChain)
        {
            var (current, depth) = queue.Dequeue();
            if (!c.Next.TryGetValue(current, out var next)) continue;
            foreach (var (n, relation) in next)
            {
                if (n == q.Id || before.ContainsKey(n) || after.ContainsKey(n) || !SameSide(n)) continue;
                after[n] = (depth + 1, relation);
                queue.Enqueue((n, depth + 1));
            }
        }

        var exclusive = q.ExclusiveGroup != 0 && c.X.ExclusiveGroups.TryGetValue(q.ExclusiveGroup, out var group)
            ? group.Keys.Where(k => k != q.Id && c.X.Quests.ContainsKey(k)).ToList()
            : new List<int>();

        if (before.Count == 0 && after.Count == 0 && exclusive.Count == 0) yield break;

        var chain = new PageSection { Title = "Quest chain" };
        var classic = before.Values.Concat(after.Values).Any(v => v.Relation != "confirmed in Forever");
        if (classic)
            chain.Note = "Links come from Classic data unless marked \"confirmed in Forever\", so Forever may differ.";

        foreach (var (id, (depth, relation)) in before.OrderByDescending(b => b.Value.Depth).ThenBy(b => c.X.Quests[b.Key].Level))
            chain.Rows.Add(c.Row(EntityKind.Quest, id, c.QuestLine(id), relation));

        var self = c.Row(EntityKind.Quest, q.Id, c.QuestLine(q.Id), "this quest");
        self.Highlight = true;
        chain.Rows.Add(self);

        // Rows below this quest come after it, so their link reads the other way round.
        foreach (var (id, (depth, relation)) in after.OrderBy(a => a.Value.Depth).ThenBy(a => c.X.Quests[a.Key].Level))
            chain.Rows.Add(c.Row(EntityKind.Quest, id, c.QuestLine(id), AfterRelation(relation, depth), indent: Math.Min(depth - 1, 3)));

        yield return chain;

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
            "confirmed in Forever" => $"after {above}, confirmed in Forever",
            "while the first is in your log" => $"while {above} is in your log",
            _ => relation,
        };
    }

    // ---------------------------------------------------------------- zones and instances

    private static EntityPage ZonePage(PageContext c, EntityRecord r)
    {
        var x = c.X;
        var page = NewPage(r);
        var zone = x.Zones.First(z => z.Id == r.Id);
        if (zone.Lo > 0 && zone.Hi > 0) page.Facts.Add(new PageFact { Label = "Levels", Value = zone.Lo == zone.Hi ? $"{zone.Lo}" : $"{zone.Lo}-{zone.Hi}" });
        if (ForeverDbIndex.SideName(zone.Side) is { } side) page.Facts.Add(new PageFact { Label = "Side", Value = side });
        else if (string.Equals(zone.Side, "C", StringComparison.OrdinalIgnoreCase)) page.Facts.Add(new PageFact { Label = "Side", Value = "Contested" });

        // zoneData: "continent|side|src|lo-hi|loA-hiA,loH-hiH|new quests|quests A,H|flight nodes|dungeons|hubs|subzones"
        var zoneData = x.Table("zoneData")?.String((long)r.Id)?.Split('|');
        if (zoneData is not null && ForeverDbIndex.ParseInt(ForeverDbIndex.At(zoneData, 5)) is > 0 and var newQuests)
            page.Facts.Add(new PageFact { Label = "New Forever quests", Value = newQuests.ToString(CultureInfo.InvariantCulture) });

        if (x.QuestsByMap.TryGetValue(r.Id, out var quests))
        {
            var section = new PageSection { Title = "Quests that start here" };
            foreach (var id in quests.OrderBy(id => x.Quests[id].Level).ThenBy(id => x.Quests[id].Title, StringComparer.OrdinalIgnoreCase))
            {
                var data = x.Quests[id];
                var tags = new List<string>();
                if (ForeverDbIndex.SideName(data.Side) is { } s) tags.Add(s);
                if (data.IsNew) tags.Add("New in Forever");
                section.Rows.Add(c.Row(EntityKind.Quest, id, data.Level > 0 ? $"Level {data.Level}" : null, tags.Count > 0 ? string.Join(" · ", tags) : null));
            }
            page.Sections.Add(section);
        }

        var instances = x.Instances.Values.Where(i => string.Equals(i.ZoneName, r.Name, StringComparison.OrdinalIgnoreCase)).ToList();
        if (instances.Count > 0)
        {
            var section = new PageSection { Title = "Dungeons and raids" };
            foreach (var inst in instances.OrderBy(i => i.LevelLo))
                section.Rows.Add(c.Row(EntityKind.Instance, inst.Id, inst.LevelLo > 0 ? $"levels {inst.LevelLo}-{inst.LevelHi}" : null, inst.Kind == "raid" ? "Raid" : "Dungeon"));
            page.Sections.Add(section);
        }

        if (x.RaresByMap.TryGetValue(r.Id, out var rares))
        {
            var section = new PageSection { Title = "Rare spawns" };
            foreach (var id in rares.Distinct())
                section.Rows.Add(c.Row(EntityKind.Npc, id, x.Rares.TryGetValue(id, out var rare) ? RareLabel(rare)["Rare".Length..].TrimStart(' ', '·') : null));
            page.Sections.Add(section);
        }

        // Hubs: "Name~side~x~y~quests~lo~hi;..."
        if (zoneData is not null && ForeverDbIndex.At(zoneData, 9) is { Length: > 0 } hubs)
        {
            var section = new PageSection { Title = "Quest hubs" };
            foreach (var hub in hubs.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = hub.Split('~');
                if (p.Length < 7) continue;
                double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var hx);
                double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var hy);
                var count = ForeverDbIndex.ParseInt(p[4]);
                var lo = ForeverDbIndex.ParseInt(p[5]);
                var hi = ForeverDbIndex.ParseInt(p[6]);
                section.Rows.Add(new PageRow
                {
                    Text = p[0],
                    Detail = $"{count} quests · levels {lo}-{hi}",
                    Tag = p[1] switch { "a" => "Alliance", "h" => "Horde", _ => null },
                    Spot = new PageSpot(r.Id, hx, hy),
                });
            }
            page.Sections.Add(section);
        }

        return page;
    }

    private static EntityPage InstancePage(PageContext c, EntityRecord r)
    {
        var x = c.X;
        var inst = x.Instances[r.Id];
        var page = NewPage(r);
        page.Facts.Add(new PageFact { Label = "Type", Value = inst.Kind == "raid" ? "Raid" : "Dungeon" });
        if (inst.Size > 0) page.Facts.Add(new PageFact { Label = "Group size", Value = $"{inst.Size} players" });
        if (inst.LevelLo > 0) page.Facts.Add(new PageFact { Label = "Levels", Value = inst.LevelLo == inst.LevelHi ? $"{inst.LevelLo}" : $"{inst.LevelLo}-{inst.LevelHi}" });
        if (inst.ZoneName is not null)
        {
            var fact = new PageFact { Label = "Zone", Value = inst.ZoneName };
            if (c.ZoneByName.TryGetValue(inst.ZoneName, out var zone)) fact.Link = new PageLink(EntityKind.Zone, zone);
            page.Facts.Add(fact);
        }

        var bosses = new PageSection { Title = "Bosses and loot" };
        if (inst.Bosses.Count > 0)
        {
            foreach (var (npc, bossName, loot) in inst.Bosses)
            {
                var drops = ParseLoot(loot).OrderByDescending(d => d.Chance).ToList();
                var row = npc > 0 ? c.Row(EntityKind.Npc, npc) : new PageRow();
                row.Text = bossName;
                row.Detail = drops.Count > 0 ? $"{drops.Count} items" : null;
                bosses.Rows.Add(row);
                foreach (var d in drops)
                    bosses.Rows.Add(c.Row(EntityKind.Item, d.Item, DropDetail(d.Chance, d.Kills), d.Source, indent: 1));
            }
        }
        else
        {
            foreach (var name in inst.BossNamesFromClient) bosses.Rows.Add(new PageRow { Text = name });
            if (bosses.Rows.Count > 0) bosses.Note = "Boss order from the Forever client. Loot isn't known yet.";
        }
        page.Sections.Add(bosses);

        if (inst.Quests.Count > 0) page.Sections.Add(QuestList(c, "Quests", inst.Quests.Where(q => x.Quests.ContainsKey(q))));
        return page;
    }

    // ---------------------------------------------------------------- spells

    private static EntityPage SpellPage(PageContext c, EntityRecord r)
    {
        var x = c.X;
        var page = NewPage(r);
        page.Facts.Add(new PageFact { Label = "Spell ID", Value = r.Id.ToString(CultureInfo.InvariantCulture) });

        if (x.ClassSpells.TryGetValue(r.Id, out var spell))
        {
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
                        Value = recipe.UnnamedItems.Contains(recipe.Makes) && recipe.Makes > 0
                            ? "The game hides the item this makes until players find it, so its name isn't known yet"
                            : "The game hides one of its reagents until players find it, so its name isn't known yet",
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
                if (c.Name(EntityKind.Item, item) is null && recipe.Status == RecipeStatus.HiddenUntilFound)
                {
                    row.Text = $"Undiscovered item (ID {item})";
                    row.Tag = "hidden until found";
                }
                return row;
            }

            if (recipe.Makes > 0)
            {
                var count = recipe.MakesCount > 1 ? "×" + recipe.MakesCount.ToString("0.#", CultureInfo.InvariantCulture) : null;
                page.Sections.Add(new PageSection { Title = "Makes", Rows = { ItemRow(recipe.Makes, count) } });
            }
            if (recipe.Reagents.Count > 0)
            {
                var section = new PageSection { Title = "Reagents" };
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
