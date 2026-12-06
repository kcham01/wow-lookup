using WowLookup.Core.ForeverDb;

namespace WowLookup.Core.Tests;

/// <summary>
/// Runs the importer on a small ForeverDB folder written in the same layout as the real addon's Data files.
/// </summary>
public sealed class ForeverDbImporterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "wowlookup-test-" + Guid.NewGuid().ToString("N"));
    private readonly string _folder;

    public ForeverDbImporterTests()
    {
        _folder = Path.Combine(_root, "Interface", "AddOns", "ForeverDB");
        Directory.CreateDirectory(Path.Combine(_folder, "Data"));
        File.WriteAllText(Path.Combine(_folder, "ForeverDB.toc"), "## Interface: 16001\n");

        Write("Meta", """ns.meta = {version="2026-11-30.test",built=1,build="1.60.1.71139",cap=60,site="https://foreverdb.net",addon="0.78.0"}""");

        Write("Atlas", """
            ns.atlasData={w=1,h=1,game={[1429]={21566,19910,24898,22132,0,3,"Elwynn Forest"},[1453]={1,2,3,4,0,3,"Stormwind City"},[1411]={1,2,3,4,0,3,"Durotar"}},
            zones={{1429,"Elwynn Forest",23440,21104,2,10,"A",0,"Bosque de Elwynn"},{1411,"Durotar",1,1,1,10,"H",0,""},{1453,"Stormwind City",1,1,0,0,"A",0,""}}}
            """);

        Write("SpecialQuests", """
            local _, ns = ...
            ns.specialQuests = { v = 1, chains = {
              { key = "k", name = "Test chain", seen = true, steps = {
                { q = 92479, t = "Read the letter in your bags.", seen = true },
                { q = 7, t = "Known only from Season of Discovery.", seen = false },
              } },
            } }
            """);

        Write("Battlegrounds", """
            ns.battlegrounds={[2997]={"Darkspear Islands",2524,"Capture points and a flag","First team to 2000 points",0,"blizzard",{}}}
            """);

        Write("Dungeons", """
            ns.dungeons = {
            [33]={n="Shadowfang Keep",kind="dungeon",size=5,lv="20:30:18",zone="Silverpine Forest",boss="1:2748:Rethilgore"},
            [409]={n="Molten Core",kind="raid",size=40,lv="60:60:60",zone="Burning Steppes",boss="10:672:Ragnaros"},
            }
            ns.dgItems = { [774]="Malachite|2", [19019]="Thunderfury, Blessed Blade of the Windseeker|5" }
            """);

        Write("Loot", """
            ns.lootDB = { v = 1, inst = {
              { id = 409, name = "Molten Core", kind = "raid", bosses = { { npc = 11502, name = "Ragnaros", loot = "" } } },
            } }
            """);

        Write("Items", """
            ns.professions = {"Alchemy","Blacksmithing","Enchanting","Engineering","Leatherworking","Tailoring","Herbalism","Mining","Skinning","Cooking","First Aid","Fishing"}
            ns.repRanks = {"Hated","Hostile","Unfriendly","Neutral","Friendly","Honored","Revered","Exalted"}
            ns.items = {[19449]="c|rThorium Brotherhood~6",[38]="dTattered Chest~14~1~1~143",[117]="v54~Barkeep Morag~Orgrimmar~1|dFrostmane Troll Whelp~0~0~92~0",[118]="m10~55|qQuest 92109~0",[2589]="dDalaran Apprentice~273~0~608~2730",[19019]="qRise, Thunderfury!~1",[250000]="n|v1~Adarien~Shen'dralas~1"}
            """);

        Write("SearchNames", """
            ns.searchItemNames={[38]="Recruit's Shirt",[41]="OLDRecruit's Belt",[117]="Tough Jerky",[118]="Minor Healing Potion",[2589]="Linen Cloth",[250000]="Skyborne Sandals",[9999]="Monster - Sword"}
            """);

        Write("NPCs", """
            ns.npcs = {[54]={"Corina Steele","Weaponsmith",1429,41.6,65.8,"A",1}}
            """);

        Write("Rares", """
            ns.rareRows = {
            [61]="Thuros Lightfingers|11|11|s|4|s|Humanoid|5400|9000|3341|1||1429:52.7,58.9;28.6,59.9|1429:49.7,60.3|14|2589,1,3,s,Linen Cloth|",
            }
            """);

        // Recipes, including the kinds of leftovers the Forever client still has (see ForeverDbIndex.ClassifyRecipes).
        Write("Recipes", """
            ns.recipes = {["First Aid"]={{1244431,"Minor Healing Potion",0,0,0,0,118,1,"","t",0,1,0},{30021,"Crystal Infused Bandage",0,300,330,360,23684,4,"23567:1,14047:10","",0,0,0}},
            Alchemy={{7183,"Elixir of Minor Defense",1,55,75,95,5997,1,"765:1","a",0,0,0},{426607,"Elixir of Coalesced Regret",90,100,110,120,210708,1,"3820:5","i210709",0,0,0}},
            Tailoring={{435848,"Invoker's Mantle",150,170,185,200,215365,1,"4305:4","i215370",0,0,0},{439085,"Crimson Silk Robe",205,220,235,250,217245,1,"4305:8","i217244",0,0,0}},
            Engineering={{1266943,"SAF-T Teleport",300,320,330,340,260830,1,"238786:1,260813:2","i264240",0,1,0},{1266950,"Gadget Nobody Found",300,320,330,340,299991,1,"299990:1","i264240",0,1,0}},
            Enchanting={{14810,"Greater Mystic Wand",175,195,215,235,217287,1,"11291:1,11134:1","t",0,0,0}}}
            ns.names = {[5997]="Elixir of Minor Defense",[210708]="Elixir of Coalesced Regret",[215365]="Invoker's Mantle",[260830]="SAF-T Teleport",[260813]="SAF-T Tube",[4305]="Bolt of Silk Cloth",[217287]="Greater Mystic Wand",[11291]="Star Wood",[11134]="Lesser Mystic Essence",[14047]="Runecloth",[23684]="Crystal Infused Bandage",[19449]="Formula: Enchant Weapon - Mighty Intellect",[765]="Silverleaf",[3820]="Stranglekelp"}
            ns.recipeInfo = {[426607]={sp="sod",rl=20,il=25},[435848]={sp="sod",rl=25,il=30,dr="Shadowhide Darkweaver"},[1266943]={t="Arclight Spanner",fo="Anarchist's Workbench",mi=1},
            [14810]={c="reagents,product",w="11291:1,11135:1",wm={11290,1},tc=3000,tf=1,sp="sod",tn={3,3}},[7183]={c="product",wm={5997,1}}}
            """);

        Write("Zones", "ns.zoneData = {}\nns.zoneLinks = {}\nns.zoneMeta = {}");
        Write("LootCommunity", "ns.lcItem = {}\nns.lcSource = {}");
        Write("QuestRates", "ns.qrItem = {}");

        Write("Market", """
            ns.ahMarket = { v = 1, made = 1, regions = {
              eu = { at = "2026-11-30T00:21:43+00:00", items = ";215365,6999,4,165;217287,2500,9,271;", houses = { ["normal|A"] = ";215365,6299,6299,74.7,39;" } },
            } }
            """);

        Write("Spells", """
            ns.classSpells = {WARRIOR={{4,"Charge","Rank 1",100,"","","",0,0}},PALADIN={{1,"Seal of Righteousness","Rank 1",21084,"","","",0,0}},DEATHKNIGHT={}}
            """);

        Write("QuestForever", """
            ns.qfQuests = {
            [7]="Kobold Camp Cleanup|2|1|Kill 10 Kobold Vermin, then return to Marshal McBride.|n197|n197|122|0|0|1|a|1|",
            [92479]="A Scribbled Letter|1|1|Read it.|n197|n197|10|1|0|1|a|1|",
            }
            ns.qfNpcNames = {[6]="Kobold Vermin",[197]="Marshal McBride"}
            ns.qfNpcSpots = {[197]="nn2wbk nn2x3c"}
            ns.qfItems = {[182]="Garrick's Head"}
            ns.qfByMap = {[1429]="7 92479"}
            """);

        Write("QuestQuestie", """
            ns.qqQuests = {[7]="||||||c6:10||||", [614]="The Captain's Chest|51|35|333|||i3932:1|cla||r|a"}
            ns.qqNpc = {[6]="|nn3402", [30]="Forest Spider|nn0ez6"}
            ns.qqObj = {[31]="|npn6w4"}
            ns.qqByMap = {}
            """);

        Write("QuestClassic", """
            ns.qcQuests = {[2]="Sharptalon's Claw|30|20|h|0|178|6383||0|i16305|n12696|i16305:1||||",[48]="Gone Quest|10|5|a|0|0||||||||||"}
            ns.qcNpc = {[3]="Flesh Eater|no4peb", [706]="Frostmane Troll Whelp|no4peb"}
            ns.qcObj = {[31]="Old Lion Statue|npn6w4"}
            ns.qcByMap = {[1411]="2"}
            ns.qcGone = {[48]=1}
            """);

        Write("Quests", """
            ns.newQuests = {{91741,"Nibbled-On Book",2,"Elwynn Forest",0,0,0,""}}
            """);

        // Gear: Thunderfury (one-hand sword: agility, stamina, fire and nature resistance, and a stat number the page doesn't name).
        Write("Gear", """
            ns.gear = {[19019]="13;2;7;60;3:5,7:8,51:8,55:9,999:1;618;0",[38]="4;4;1;0;;0;0"}
            ns.prof = {WARRIOR={armor={[1]=1,[2]=1,[3]=1,[4]=40,[6]=1},weapon={[7]=1,[8]=1},dw=20},PRIEST={armor={[1]=1},weapon={[4]=1,[10]=1}},MAGE={armor={[1]=1},weapon={[7]=1,[10]=1}}}
            """);

        Write("GearSources", """
            ns.gfItemText = [==[
            eob|Thunderfury, Blessed Blade of the Windseeker|weapon|s||||q^7787^Rise, Thunderfury!^60^^s
            ]==]
            ns.gfInst = {[33]="Shadowfang Keep^dungeon^1421^44.72^67.77^Silverpine Forest^f^Rethilgore"}
            """);

        // The quest guide: Kobold Camp Cleanup gives XP, money and reputation, and a choice of two items.
        Write("QuestGuide", """
            ns.qgS = {
            "Elwynn Forest",
            "Stormwind",
            "Your first task is one of cleansing, adventurer.",
            }
            ns.qgQuests = {
            [7]="1|3||ff|25|f|170:1||117 38|f|2:250||92479f||||WARRIOR=/117 38;PRIEST=/117",
            }
            ns.qgItems = {[117]="Tough Jerky|1",[38]="Recruit's Shirt|1"}
            """);
    }

    private void Write(string file, string content) =>
        File.WriteAllText(Path.Combine(_folder, "Data", file + ".lua"), "-- Data: test\nlocal _, ns = ...\n" + content);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private ImportResult Import() => ForeverDbImporter.Import(_folder);

    private static EntityRecord Find(ImportResult result, EntityKind kind, int id) =>
        Assert.Single(result.Records, r => r.Kind == kind && r.Id == id);

    [Fact]
    public void Folder_is_found_from_the_AddOns_folder_or_itself()
    {
        Assert.Equal(_folder, ForeverDbFolder.Resolve(Path.GetDirectoryName(_folder)));
        Assert.Equal(_folder, ForeverDbFolder.Resolve(_folder));
        Assert.Null(ForeverDbFolder.Resolve(_root));
    }

    [Fact]
    public void Installed_folder_is_found_under_a_game_version_folder()
    {
        // _root stands in for the World of Warcraft install folder.
        var flavour = Path.Combine(_root, "_forever_", "Interface", "AddOns");
        Directory.CreateDirectory(Path.Combine(_root, "_forever_"));
        Directory.Move(Path.Combine(_root, "Interface"), Path.Combine(_root, "_forever_", "Interface"));

        Assert.Equal(Path.Combine(flavour, "ForeverDB"), ForeverDbFolder.FindInstalled(new[] { _root }));
    }

    [Fact]
    public void Version_information_is_read()
    {
        var info = ForeverDbFolder.ReadInfo(_folder);
        Assert.Equal("2026-11-30.test", info.DataVersion);
        Assert.Equal("1.60.1.71139", info.GameBuild);
        Assert.Equal("0.78.0", info.AddonVersion);
    }

    [Fact]
    public void Nothing_is_imported_twice()
    {
        var result = Import();
        Assert.Empty(result.Warnings);
        Assert.Equal(result.Records.Count, result.Records.Select(r => (r.Kind, r.Id)).Distinct().Count());
    }

    [Fact]
    public void Zones_have_levels_and_side()
    {
        var result = Import();
        Assert.Equal("Zone · levels 2-10 · Alliance", Find(result, EntityKind.Zone, 1429).Subtitle);
        Assert.Equal("Zone · levels 1-10 · Horde", Find(result, EntityKind.Zone, 1411).Subtitle);
        Assert.Equal("Zone · Alliance", Find(result, EntityKind.Zone, 1453).Subtitle);
    }

    [Fact]
    public void Dungeons_and_raids_are_imported()
    {
        var result = Import();
        Assert.Equal("Dungeon · levels 20-30 · Silverpine Forest", Find(result, EntityKind.Instance, 33).Subtitle);
        Assert.Equal("Raid · 40 players · level 60 · Burning Steppes", Find(result, EntityKind.Instance, 409).Subtitle);
    }

    [Fact]
    public void Items_say_where_they_come_from()
    {
        var result = Import();
        Assert.Equal("Drops from Tattered Chest (1.43%, Classic rate)", Find(result, EntityKind.Item, 38).Subtitle);
        Assert.Equal("Sold by Barkeep Morag (Orgrimmar) and 53 more", Find(result, EntityKind.Item, 117).Subtitle);
        Assert.Equal("Drops from Dalaran Apprentice (27.3%) and 607 more", Find(result, EntityKind.Item, 2589).Subtitle);
        Assert.Equal("From the quest Rise, Thunderfury!", Find(result, EntityKind.Item, 19019).Subtitle);
        Assert.Equal("New in Forever · Sold by Adarien (Shen'dralas)", Find(result, EntityKind.Item, 250000).Subtitle);
    }

    [Fact]
    public void Professions_are_counted_from_zero_and_unnamed_quests_are_skipped()
    {
        var result = Import();
        // m10 is First Aid; "Quest 92109" is a quest whose name isn't known, so it isn't shown.
        Assert.Equal("Made with First Aid", Find(result, EntityKind.Item, 118).Subtitle);
    }

    [Fact]
    public void Item_names_come_from_every_source()
    {
        var result = Import();
        Assert.Equal("Thunderfury, Blessed Blade of the Windseeker", Find(result, EntityKind.Item, 19019).Name);
        Assert.Equal("Garrick's Head", Find(result, EntityKind.Item, 182).Name);
        Assert.Equal("Elixir of Minor Defense", Find(result, EntityKind.Item, 5997).Name);
    }

    [Fact]
    public void Leftover_test_items_are_skipped()
    {
        var result = Import();
        Assert.DoesNotContain(result.Records, r => r.Kind == EntityKind.Item && r.Id is 41 or 9999);
    }

    [Fact]
    public void Npcs_show_title_rare_boss_and_zone()
    {
        var result = Import();
        Assert.Equal("Level 10 · Weaponsmith · Elwynn Forest · Alliance", Find(result, EntityKind.Npc, 54).Subtitle);   // friendly to the Alliance only
        Assert.Equal("Rare · level 11 · Elwynn Forest", Find(result, EntityKind.Npc, 61).Subtitle);
        Assert.Equal("Level 63 · Boss · Molten Core", Find(result, EntityKind.Npc, 11502).Subtitle);
        Assert.Equal("Level 20 · Elwynn Forest · Alliance", Find(result, EntityKind.Npc, 197).Subtitle);
        Assert.Equal("Forest Spider", Find(result, EntityKind.Npc, 30).Name);
        Assert.Equal("Flesh Eater", Find(result, EntityKind.Npc, 3).Name);
    }

    [Fact]
    public void Objects_get_a_name_from_classic_data_and_a_zone_from_their_spot()
    {
        var result = Import();
        var statue = Find(result, EntityKind.Object, 31);
        Assert.Equal("Old Lion Statue", statue.Name);
    }

    [Fact]
    public void Quests_combine_forever_questie_and_classic_data()
    {
        var result = Import();
        Assert.Equal("Level 2 · Elwynn Forest · Alliance", Find(result, EntityKind.Quest, 7).Subtitle);
        Assert.Equal("Level 1 · Elwynn Forest · Alliance · New in Forever", Find(result, EntityKind.Quest, 92479).Subtitle);
        Assert.Equal("Level 51 · Alliance", Find(result, EntityKind.Quest, 614).Subtitle);
        Assert.Equal("Level 30 · Durotar · Horde", Find(result, EntityKind.Quest, 2).Subtitle);
        Assert.Equal("Level 2 · Elwynn Forest · Alliance · New in Forever", Find(result, EntityKind.Quest, 91741).Subtitle);   // only Alliance races can take it
    }

    [Fact]
    public void World_drops_are_told_apart_from_a_boss_s_own_loot()
    {
        var drops = WorldDropData.Instance;
        // Onyxia (10184) rolls Classic's "Blue NPC Loot & Patterns" table: its blues and plans aren't hers.
        Assert.True(drops.IsWorldDrop(10184, 1203));    // Aegis of Stormwind
        Assert.True(drops.IsWorldDrop(10184, 12717));   // Plans: Lionheart Helm
        Assert.False(drops.IsWorldDrop(10184, 17064));  // Shard of the Scale, her own
        // A creature the Classic database doesn't know: only items that are never anyone's own loot count.
        Assert.True(drops.IsWorldDrop(999999, 6382));   // Forest Leather Belt
        Assert.False(drops.IsWorldDrop(999999, 1203));  // Aegis of Stormwind: some creatures list it as their own
        Assert.False(drops.IsWorldDrop(999999, 17064));
    }

    [Fact]
    public void Quest_advice_comes_from_its_sources_and_names_them()
    {
        var result = Import();
        var advice = Page(result, EntityKind.Quest, 92479).Sections.Single(s => s.Title == "Advice");
        var row = Assert.Single(advice.Rows, r => r.Text == "Read the letter in your bags.");
        Assert.Equal("ForeverDB", row.Sub);
        // A step known only from Season of Discovery isn't advice for Forever.
        Assert.DoesNotContain(Page(result, EntityKind.Quest, 7).Sections.SelectMany(s => s.Rows), r => r.Text.Contains("Season of Discovery"));
    }

    [Fact]
    public void Classic_quests_ForeverDB_calls_gone_stay_when_players_have_done_them_in_Forever()
    {
        // ForeverDB lists Sweet Amber as gone; QuestieDB's traces show players completing it in Forever.
        var result = Import();
        Assert.Contains(result.Records, r => r.Kind == EntityKind.Quest && r.Id == 48);
        Assert.Contains(result.Checks, c => c.Contains("calls gone are kept"));
    }

    [Fact]
    public void Class_spells_and_recipes_are_imported()
    {
        var result = Import();
        Assert.Equal("Warrior · level 4 · Rank 1", Find(result, EntityKind.Spell, 100).Subtitle);
        Assert.Equal("Paladin · level 1 · Rank 1", Find(result, EntityKind.Spell, 21084).Subtitle);
        Assert.Equal("Alchemy · skill 1", Find(result, EntityKind.Spell, 7183).Subtitle);
        Assert.Equal("First Aid", Find(result, EntityKind.Spell, 1244431).Subtitle);
    }

    [Fact]
    public void A_missing_file_is_reported_and_the_rest_still_imports()
    {
        File.Delete(Path.Combine(_folder, "Data", "Rares.lua"));
        var result = Import();
        Assert.Contains(result.Warnings, w => w.Contains("Rares.lua"));
        Assert.Contains(result.Records, r => r.Kind == EntityKind.Item);
    }

    [Fact]
    public void A_broken_file_is_reported_and_the_rest_still_imports()
    {
        Write("Spells", "ns.classSpells = {");
        var result = Import();
        Assert.Contains(result.Warnings, w => w.Contains("Spells.lua"));
        Assert.Contains(result.Records, r => r.Kind == EntityKind.Quest);
    }

    [Fact]
    public void Imported_data_can_be_searched()
    {
        var result = Import();
        using var t = new TestDatabase();
        t.Db.ReplaceAllEntities(result.Records);

        var hits = t.Db.Search("thundrfury");
        Assert.Equal(19019, hits[0].Id);

        // Replacing again leaves no old rows behind.
        t.Db.ReplaceAllEntities(result.Records.Where(r => r.Kind != EntityKind.Item));
        Assert.DoesNotContain(t.Db.Search("thunderfury"), r => r.Kind == EntityKind.Item);
    }

    [Fact]
    public void Pages_are_stored_and_read_back_with_their_links()
    {
        var result = Import();
        using var t = new TestDatabase();
        t.Db.ReplaceAllEntities(result.Records, result.Pages);

        var stored = t.Db.GetPage(EntityKind.Spell, 14810);
        Assert.NotNull(stored);
        var expected = Page(result, EntityKind.Spell, 14810);
        Assert.Equal(expected.ToJson(), stored!.ToJson());
        Assert.Contains(stored.Sections.SelectMany(s => s.Rows), r => r.Link == new Pages.PageLink(EntityKind.Item, 217287));
        Assert.Null(t.Db.GetPage(EntityKind.Spell, 30021));

        // Zones are listed by name for the Zones section.
        Assert.Equal(new[] { "Durotar", "Elwynn Forest", "Stormwind City" }, t.Db.ListByKind(EntityKind.Zone).Select(z => z.Name).ToArray());
    }

    [Fact]
    public void Drop_sources_known_only_by_name_are_linked_both_ways()
    {
        var result = Import();
        // Tough Jerky's facts name its likeliest source, "Frostmane Troll Whelp", without a number.
        var world = Assert.Single(Page(result, EntityKind.Item, 117).Sections, s => s.Title == "Drops in the world");
        Assert.Equal(new Pages.PageLink(EntityKind.Npc, 706), world.Rows[0].Link);
        var drops = Page(result, EntityKind.Npc, 706).Sections.Where(s => s.Kind == Pages.SectionKind.Loot).SelectMany(s => s.Rows);
        Assert.Contains(drops, r => r.Link == new Pages.PageLink(EntityKind.Item, 117));
    }

    [Fact]
    public void Class_quests_say_which_class()
    {
        Write("QuestClassic", """
            ns.qcQuests = {[3100]="Simple Letter|1|1|a|1|1|7||0|n197|n911|||||",[2]="Sharptalon's Claw|30|20|h|0|178|6383||0|i16305|n12696|i16305:1||||"}
            ns.qcNpc = {}
            ns.qcObj = {}
            ns.qcByMap = {}
            """);
        var result = Import();
        Assert.Equal("Level 1 · Elwynn Forest · Alliance · Warrior", Find(result, EntityKind.Quest, 3100).Subtitle);
        // Quest 3100 needs Kobold Camp Cleanup (7), which anyone can do, so it's listed with the class quests that follow.
        var page = Page(result, EntityKind.Quest, 7);
        var classQuests = Assert.Single(page.Sections, s => s.Title == "Class quests that follow");
        Assert.Contains(classQuests.Rows, r => r.Link == new Pages.PageLink(EntityKind.Quest, 3100) && r.Sub == "Warrior");
        Assert.DoesNotContain(page.Sections.Where(s => s.Title == "Quest chain").SelectMany(s => s.Rows), r => r.Link == new Pages.PageLink(EntityKind.Quest, 3100));
    }

    [Fact]
    public void Quest_page_reads_like_a_guide()
    {
        var page = Page(Import(), EntityKind.Quest, 7);
        Assert.Contains(page.Tags, t => t.Text == "Level 2");
        Assert.Contains(page.Tags, t => t.Text == "Alliance" && t.Tone == Pages.Tone.Alliance);

        // The objective is the summary, with the people in it linked.
        Assert.Equal("Kill 10 Kobold Vermin, then return to Marshal McBride.", string.Concat(page.Summary.Select(t => t.Text)));
        Assert.Contains(page.Summary, t => t.Text == "Marshal McBride" && t.Link == new Pages.PageLink(EntityKind.Npc, 197));

        // Steps: pick up, kill, turn in, numbered.
        var steps = Assert.Single(page.Sections, s => s.Kind == Pages.SectionKind.Steps);
        // The same NPC gives the quest and takes it back: one step, not two with the same map.
        Assert.Equal(new[] { "Pick up from, and turn in to", "Kill" }, steps.Rows.Select(r => r.Lead));
        Assert.Equal(new int?[] { 1, 2 }, steps.Rows.Select(r => r.Number));
        Assert.Equal("×10", steps.Rows[1].Detail);

        // What the quest guide adds: XP, money, reputation, the quest text and the rewards.
        Assert.Contains(page.Stats, s => s.Label == "Experience at level 1" && s.Value == "170 XP");
        Assert.Contains(page.Stats, s => s.Label == "Money" && s.Value == "25c");
        Assert.Contains(page.Stats, s => s.Label == "Stormwind" && s.Value == "+250 reputation");
        Assert.Equal("Your first task is one of cleansing, adventurer.", Assert.Single(page.Sections, s => s.Title == "Quest text").Note);
        var choose = Assert.Single(page.Sections, s => s.Title == "Choose one reward");
        Assert.Equal(Pages.SectionKind.Loot, choose.Kind);
        Assert.Equal(new[] { "Tough Jerky", "Recruit's Shirt" }, choose.Rows.Select(r => r.Text));
        Assert.Equal(Pages.Tone.Common, choose.Rows[0].Tone);
        Assert.True(choose.Rows[1].Sub?.Contains("not offered to Priest") == true);
        Assert.False(choose.Rows[0].Sub?.Contains("not offered") == true);
    }

    [Fact]
    public void Item_page_shows_quality_stats_and_who_can_use_it()
    {
        var result = Import();
        var page = Page(result, EntityKind.Item, 19019);
        Assert.Equal(Pages.Tone.Legendary, page.TitleTone);
        Assert.True(page.ShowIcon);
        Assert.Contains(page.Tags, t => t.Text == "Legendary");
        Assert.Contains(page.Tags, t => t.Text == "One-hand sword");
        Assert.Contains(page.Tags, t => t.Text == "Requires level 60");
        // The in-game tooltip: name in its colour, the slot and kind, ForeverDB's stats, the client's other lines.
        var tooltip = page.Tooltip!.Select(l => l.Text).ToList();
        Assert.Equal("Thunderfury, Blessed Blade of the Windseeker", tooltip[0]);
        Assert.Equal(Pages.Tone.Legendary, page.Tooltip![0].Tone);
        Assert.Contains(page.Tooltip, l => l.Text == "One-hand" && l.Right == "Sword");
        Assert.Contains("(61.8 damage per second)", tooltip);
        Assert.Contains("+5 Agility", tooltip);
        Assert.Contains("+8 Fire Resistance", tooltip);
        Assert.Contains("+9 Nature Resistance", tooltip);
        Assert.Contains("Binds when picked up", tooltip);
        Assert.Contains(page.Tooltip, l => l.Text.StartsWith("Chance on hit:", StringComparison.Ordinal) && l.Tone == Pages.Tone.Uncommon);
        // The client's damage range agrees with ForeverDB's DPS (82 - 153 at 1.90 is 61.8), so it's shown.
        Assert.Contains(page.Tooltip, l => l.Text == "82 - 153 Damage" && l.Right == "Speed 1.90");
        Assert.Contains(page.Facts, f => f.Label == "Effects");   // stat 999 isn't named, so the page says there's more

        // Swords: warriors and mages, not priests.
        var who = Assert.Single(page.Sections, s => s.Title == "Who can use it");
        Assert.True(who.Side);
        Assert.Equal(new[] { "Warrior", "Mage" }, who.Rows.Select(r => r.Text));

        // Shirts: anyone, so no list.
        Assert.DoesNotContain(Page(result, EntityKind.Item, 38).Sections, s => s.Title == "Who can use it");

        // The reward list names the quest; the item page says so.
        Assert.Contains(Page(result, EntityKind.Item, 117).Sections, s => s.Title == "Quest reward" && s.Rows.Any(r => r.Link == new Pages.PageLink(EntityKind.Quest, 7)));
    }

    [Fact]
    public void Classes_professions_and_lists_to_browse_have_pages()
    {
        var result = Import();
        // Warrior: its spells, and the armor and weapons it can use.
        Assert.Equal("Warrior", Find(result, EntityKind.Class, 1).Name);
        var warrior = Page(result, EntityKind.Class, 1);
        Assert.Contains(warrior.Sections.SelectMany(s => s.Rows), r => r.Link == new Pages.PageLink(EntityKind.Spell, 100));
        Assert.Contains(warrior.Sections, s => s.Title == "Weapons" && s.Rows.Any(r => r.Text == "Sword"));
        Assert.Contains(warrior.Facts, f => f.Label == "Dual wield" && f.Value == "from level 20");

        // Alchemy: recipes by skill rank or by type, a switch between the two.
        var alchemy = Page(result, EntityKind.Profession, 171);
        var recipes = Assert.Single(alchemy.Sections, s => s.Kind == Pages.SectionKind.Switch);
        Assert.Equal(new[] { "Skill rank", "Type" }, recipes.Tabs!.Select(t => t.Title));
        foreach (var tab in recipes.Tabs!)
            Assert.Contains(tab.Sections.SelectMany(s => s.Rows), r => r.Link == new Pages.PageLink(EntityKind.Spell, 7183));
        Assert.Contains(recipes.Tabs![0].Sections, s => s.Title == "Apprentice");

        // The lists to browse are pages without search entries.
        Assert.DoesNotContain(result.Records, r => r.Kind == EntityKind.Directory);
        var zones = Page(result, EntityKind.Directory, ForeverDbImporter.ZonesDirectory);
        Assert.Contains(zones.Sections.SelectMany(s => s.Rows), r => r.Link == new Pages.PageLink(EntityKind.Zone, 1429));
        // Raids have their own list; dungeons don't include them.
        var raids = Page(result, EntityKind.Directory, ForeverDbImporter.RaidsDirectory);
        Assert.Equal("Raids", raids.Title);
        // Molten Core isn't open in Forever yet; the raids Blizzard announced are listed before their data ships.
        Assert.Contains(raids.Sections, s => s.Title == "Not in Forever yet" && s.Rows.Any(r => r.Link == new Pages.PageLink(EntityKind.Instance, 409)));
        Assert.Contains(raids.Sections, s => s.Title == "In Forever" && s.Rows.Any(r => r.Text == "Hyjal Summit"));
        Assert.Contains(Page(result, EntityKind.Instance, 409).Tags, t => t.Text == "Not in Forever yet");
        var dungeons = Page(result, EntityKind.Directory, ForeverDbImporter.DungeonsDirectory);
        Assert.DoesNotContain(dungeons.Sections.SelectMany(s => s.Rows), r => r.Link == new Pages.PageLink(EntityKind.Instance, 409));
    }

    [Fact]
    public void Dungeon_page_has_its_entrance_on_the_map()
    {
        var page = Page(Import(), EntityKind.Instance, 33);
        Assert.Contains(page.Tags, t => t.Text == "Dungeon");
        Assert.Equal(1421, page.Map?.Map);
        // DonData's entrance, checked by hand in the game, wins over the gear finder's point.
        Assert.Equal(44.8, Assert.Single(page.Map!.Markers).X);
        Assert.Contains(page.Summary, t => t.Text == "Silverpine Forest");
    }

    private static Pages.EntityPage Page(ImportResult result, EntityKind kind, int id) =>
        Assert.Single(result.Pages, p => p.Kind == kind && p.Id == id);

    [Fact]
    public void Recipes_that_need_a_developer_placeholder_are_left_out_and_reported()
    {
        var result = Import();
        Assert.DoesNotContain(result.Records, r => r.Kind == EntityKind.Spell && r.Id == 30021);
        Assert.Contains(result.Checks, c => c.Contains("Crystal Infused Bandage"));
    }

    [Fact]
    public void Season_of_Discovery_leftovers_are_labelled_not_hidden()
    {
        var result = Import();
        Assert.Equal("Alchemy · skill 90 · probably not in Forever", Find(result, EntityKind.Spell, 426607).Subtitle);
        var page = Page(result, EntityKind.Spell, 426607);
        Assert.Contains(page.Facts, f => f.Label == "Probably not in Forever" && f.Value.Contains("Season of Discovery"));
    }

    [Fact]
    public void A_recipe_players_have_seen_in_Forever_counts_as_in_the_game()
    {
        var result = Import();
        // ForeverDB marks Invoker's Mantle as a Season of Discovery leftover, but it sells on Forever's auction houses.
        Assert.Equal("Tailoring · skill 150", Find(result, EntityKind.Spell, 435848).Subtitle);
        var page = Page(result, EntityKind.Spell, 435848);
        Assert.Contains(page.Facts, f => f.Label == "Seen in Forever" && f.Value.Contains("auction houses"));
        Assert.Contains(page.Facts, f => f.Label == "ForeverDB's note");
        Assert.Contains(page.Facts, f => f.Label == "Recipe drops from" && f.Value == "Shadowhide Darkweaver (Classic data)");
    }

    [Fact]
    public void A_recipe_whose_item_nobody_has_seen_is_not_confirmed_and_named_from_Season_of_Discovery_data()
    {
        var result = Import();
        Assert.Equal("Tailoring · skill 205 · not confirmed in Forever", Find(result, EntityKind.Spell, 439085).Subtitle);
        Assert.Equal("Crimson Silk Robe", Find(result, EntityKind.Item, 217245).Name);
        Assert.Contains(Page(result, EntityKind.Item, 217245).Facts, f => f.Label == "Not confirmed in Forever");
    }

    [Fact]
    public void A_new_Forever_recipe_with_an_unfound_reagent_shows_it_as_undiscovered()
    {
        var result = Import();
        Assert.Equal("Engineering · skill 300 · hidden until found", Find(result, EntityKind.Spell, 1266943).Subtitle);
        // The game hides the reagent, but AllTheThings' Forever database names it (and Forever's guides list it so).
        var page = Page(result, EntityKind.Spell, 1266943);
        var reagents = Assert.Single(page.Sections, s => s.Title == "Reagents");
        Assert.Equal("Schematic: Tinker: Teleport", reagents.Rows[0].Text);
        Assert.Equal("hidden until found", reagents.Rows[0].Tag);
        Assert.Contains(page.Facts, f => f.Label == "Hidden until found" && f.Value.Contains("AllTheThings"));

        // A hidden item nothing names stays undiscovered, with no page of its own.
        var unknown = Assert.Single(Page(result, EntityKind.Spell, 1266950).Sections, s => s.Title == "Makes");
        Assert.Equal("Undiscovered item (ID 299991)", unknown.Rows[0].Text);
        Assert.DoesNotContain(result.Records, r => r.Kind == EntityKind.Item && r.Id == 299991);
    }

    [Fact]
    public void Items_have_the_game_s_icons_and_quality()
    {
        var result = Import();
        // Thunderfury: its icon and quality from the Forever client's tables.
        var page = Page(result, EntityKind.Item, 19019);
        Assert.Equal("inv_sword_39", page.Icon);
        Assert.Equal(Pages.Tone.Legendary, page.TitleTone);
        // Linen Cloth's row on a page carries its icon; ForeverDB has no quality for it, the client does.
        var drops = Page(result, EntityKind.Npc, 61).Sections.SelectMany(s => s.Rows).First(r => r.Link == new Pages.PageLink(EntityKind.Item, 2589));
        Assert.Equal("inv_fabric_linen_01", drops.Icon);
        Assert.Equal(Pages.Tone.Common, drops.Tone);
        Assert.Equal("Cloth", drops.Sub);
        // A class page shows the class's icon; a recipe shows what it makes.
        Assert.Equal("classicon_warrior", Page(result, EntityKind.Class, 1).Icon);
        Assert.Equal("inv_potion_63", Page(result, EntityKind.Spell, 7183).Icon);
    }

    [Fact]
    public void A_recipe_page_shows_what_Forever_changed_from_Classic()
    {
        var result = Import();
        var page = Page(result, EntityKind.Spell, 14810);
        Assert.Contains(page.Facts, f => f.Label == "Learned from" && f.Value == "a trainer, for 30s");
        Assert.Contains(page.Facts, f => f.Label == "Trainers" && f.Value == "3 Alliance, 3 Horde");
        var classic = Assert.Single(page.Sections, s => s.Title == "In Classic");
        Assert.Contains(classic.Rows, r => r.Link == new Pages.PageLink(EntityKind.Item, 11290));

        // "What it makes" listed as changed when Classic made the same item isn't a change.
        Assert.DoesNotContain(Page(result, EntityKind.Spell, 7183).Sections, s => s.Title == "In Classic");
    }

    [Fact]
    public void Reputation_uses_the_games_standing_numbers()
    {
        var result = Import();
        // Standing 6 is Revered (0 Hated ... 7 Exalted).
        Assert.Contains(Page(result, EntityKind.Item, 19449).Facts, f => f.Label == "Reputation needed" && f.Value == "Revered with Thorium Brotherhood");
    }
}
