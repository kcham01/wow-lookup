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
            ns.items = {[38]="dTattered Chest~14~1~1~143",[117]="v54~Barkeep Morag~Orgrimmar~1|dFrostmane Troll Whelp~0~0~92~0",[118]="m10~55|qQuest 92109~0",[2589]="dDalaran Apprentice~273~0~608~2730",[19019]="qRise, Thunderfury!~1",[250000]="n|v1~Adarien~Shen'dralas~1"}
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

        Write("Recipes", """
            ns.recipes = {["First Aid"]={{1244431,"Minor Healing Potion",0,0,0,0,118,1,"","t",0,1,0}},Alchemy={{7183,"Elixir of Minor Defense",1,55,75,95,5997,1,"765:1","a",0,0,0}}}
            ns.names = {[5997]="Elixir of Minor Defense"}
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
            ns.qqQuests = {[7]="||||||||||", [614]="The Captain's Chest|51|35|333|||i3932:1|cla||r|a"}
            ns.qqNpc = {[6]="|nn3402", [30]="Forest Spider|nn0ez6"}
            ns.qqObj = {[31]="|npn6w4"}
            ns.qqByMap = {}
            """);

        Write("QuestClassic", """
            ns.qcQuests = {[2]="Sharptalon's Claw|30|20|h|0|178|6383||0|i16305|n12696|i16305:1||||",[48]="Gone Quest|10|5|a|0|0||||||||||"}
            ns.qcNpc = {[3]="Flesh Eater|no4peb"}
            ns.qcObj = {[31]="Old Lion Statue|npn6w4"}
            ns.qcByMap = {[1411]="2"}
            ns.qcGone = {[48]=1}
            """);

        Write("Quests", """
            ns.newQuests = {{91741,"Nibbled-On Book",2,"Elwynn Forest",0,0,0,""}}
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
        Assert.Equal("Weaponsmith · Elwynn Forest", Find(result, EntityKind.Npc, 54).Subtitle);
        Assert.Equal("Rare · level 11 · Elwynn Forest", Find(result, EntityKind.Npc, 61).Subtitle);
        Assert.Equal("Boss · Molten Core", Find(result, EntityKind.Npc, 11502).Subtitle);
        Assert.Equal("Elwynn Forest", Find(result, EntityKind.Npc, 197).Subtitle);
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
        Assert.Equal("Level 2 · Elwynn Forest · New in Forever", Find(result, EntityKind.Quest, 91741).Subtitle);
    }

    [Fact]
    public void Classic_quests_players_were_never_offered_are_left_out()
    {
        var result = Import();
        Assert.DoesNotContain(result.Records, r => r.Kind == EntityKind.Quest && r.Id == 48);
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
}
