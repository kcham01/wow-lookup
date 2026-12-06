# Data audit log

Every check run against the app's data, what it found and what was done. Newest first.

## 4 Dec 2026: every zone's quest list and every quest giver's position

Quest lists, zone by zone (51 zones), against QuestieDB's quests whose giver stands in that zone:

| Result | Zones |
| --- | --- |
| Same quests | Azshara, Badlands, Blasted Lands, Burning Steppes, Felwood, Feralas, Moonglade, Riverglades, Shen'dralas, Silithus, Stonetalon, Stranglethorn, Swamp of Sorrows, Teldrassil, Thousand Needles, Un'Goro, Winterspring, Zephras Isle |
| 1-5 differ, all checked | Darkshore, Duskwood, Dustwallow, Eastern and Western Plaguelands, Elwynn, Hillsbrad, Loch Modan, Mount Hyjal, Mulgore, Searing Gorge, Silverpine, Tanaris, Westfall, Wetlands |
| More differ | capitals and Alterac, Arathi, Ashenvale, Hinterlands, Barrens, Tirisfal, Dun Morogh, Durotar, Desolace, Redridge |

Every difference falls in one of these, none an error:
- Givers standing in several zones at once: battleground recruiters, holiday NPCs (Winter Veil, Lunar
  Festival), class trainers in every capital, CLUCK!'s chicken. The app lists the quest once.
- Quests started by a book found in the world and handed in at a library (the app lists where the book is).
- Border posts: the game's area table has two "The Bulwark" areas, one under Tirisfal Glades and one under
  Western Plaguelands; High Executor Derrington stands on both maps. Left in Western Plaguelands.

Quest givers' map spots against Wowhead Forever's (1,810 givers): 1,762 within 2 map units, 17 within 5, 9 further
(NPCs that walk: Rexxar, Gordo, Crier Goodman; Archmage Tervosh, whose spot was recorded in Forever), 19 in another
map (inside caves on the continent map, and Alterac Valley).

Fixed: Alterac Valley, Warsong Gulch and Arathi Basin NPCs read "Map 1459/1460/1461" (334 places); battleground
maps now have their names.

## 3 Dec 2026 (later): dungeon bosses

- Loot: each of 235 bosses' lists against QuestieDB's npcDrops. Not a usable check: QuestieDB's boss lists hold
  the whole shared loot table (potions, lockboxes, cloth, recipes) and Season of Discovery items ("Three of
  Wilds", "Waylaid Supplies"). The app's boss loot is recorded in Forever (kills counted) and stays.
- 31 boss tabs had no NPC behind them, so they linked nowhere and the NPC pages didn't say "Boss in". 22 now
  link by name, from ForeverDB's or Wowhead Forever's NPCs (two names differ: "Kirtonos" is Kirtonos the
  Herald, "Ras Frostwhisperer" is Ras Frostwhisper). Left: Ring of Law, The Vault, Twin Emperors (encounters,
  not one NPC), The Butcher (Ruins of Lordaeron) and Infurnus (Hall of Thanes): no NPC by that name anywhere.

## 3 Dec 2026 (later): which zone every quest is on

Each quest's zone in the app against the zone its quest log names (QuestieDB, with the client's area names):
2,683 agree; 997 differ by design (the app files a quest where you pick it up, the quest log files Zul'Gurub's
under Zul'Gurub and Northshire's under Northshire Valley). 436 quests had no zone and showed on no zone page,
among them every "An Earnest Proposition", 8 of Mount Hyjal's and 8 of Azshara's new quests:

- 188 now sit in the zone where their giver stands (ForeverDB's spot, else Forever's spawn data)
- 31 in the zone their quest log names, 45 on their dungeon's page (Uldaman's Platinum Discs, Razorfen Kraul's)
- 211 left without a zone, rightly: Craftsman's Writs (started from an item in your bags), Deeprun Tram quests

## 3 Dec 2026 (later): Wowhead Forever by hand, the missing quests, every item

### Wowhead Forever, read in the browser

Checked by hand before Wowhead's bot check stopped the run: Treaty Obligations (51, needs 40, Alliance), Explosive
Consultation, Sweet Amber (in Forever, level 44), Dark Sacrifice (5646, not "Devouring Plague"), and nine quests
where the app's names were right and QuestieDB's capitals were wrong (Oh Brother..., Look to the Stars x4,
Blisters on the Land, In Search of the Excavation Team x2, Quell the Uprising). Fixed: 5226 is "Return to
Chillwind Camp", not "Point".

### The 815 quests QuestieDB has and the app doesn't

Players' traces cover 80-95% of the app's quests below level 60 but only 15% at 60. So a missing quest below 55
that no player has done is most likely not in Forever; the 220 at level 60 can't be decided until players get
there. Groups: 393 whose giver stands in Forever (mostly level 55-60 repeatables: Felwood's corrupted plants and
salves, Un'Goro crystals, librams), 128 whose giver isn't in Forever's spawns, 84 item-started, 40 Ahn'Qiraj war
effort, 40 Darkmoon Faire, 32 reputation turn-ins, 29 holiday, 28 class, 21 profession. None added yet.

The reverse: 397 of the app's quests below 50 have no player completions. 155 are new in Forever; most of the
rest are dungeon quests, repeatables (no XP, so not in the traces) and chain ends. No evidence they're gone.

### Items: all 24,460 item pages against the Forever client (build 71139)

| Check | Result |
| --- | --- |
| In the client's item table | all 24,460 |
| Name | 1 differs by a capital (Al'Aketh / Al'aketh Cuffs) |
| Quality | all agree |
| Required level | 15 differ. ForeverDB's gear table (read from Forever's tooltips) is kept where it has one (Keen Machete 5, the client says 3); the client fills the rest (Explosive Arrow 37, Swiftfeather Arrow 60, Spellstone none instead of Classic's 36). |
| Fractional numbers in tooltips | 173 lines like "Restores 61.2 health". Classic's own tooltips say the same: not a bug. |

Fixed along the way:
- Quest items' search lines named one dropper with the wrong label ("54.9%, Classic rate ... and 2 more"); they
  now match the page ("Quest item · drops from Decrepit Darkhound (54.9%) and 3 more"). 2,040 quest items.
- Linen and Silk Cloth pages opened with a boss ("Drops from Rhahk'Zor in Deadmines"); an item hundreds of
  creatures drop now opens with its likeliest dropper.
- "a Engineering recipe" -> "an Engineering recipe".

## 3 Dec 2026: quests, NPCs, quest items and dungeon entrances against outside sources

### Sources found and used

| Source | What it is | Used for |
| --- | --- | --- |
| QuestieDB (github.com/Questie/QuestieDB, Forever flavor, 3 Dec) | Wowhead Forever's data (rows carry Wowhead Forever links) plus traces from about 3 million Forever play sessions | Quests players completed, observed quest levels, quest names, races, givers and turn-ins, NPC levels, ranks, health and titles, quest item droppers |
| DonData (github.com/WoW-Forever-Addons/dondata) | All The Things, CMaNGOS, ForeverDB and players' recordings; entrances "checked by hand in the game" | Dungeon entrances, dungeon levels (cross-check) |
| forever-db (Fatedfr) | Forever client tables, QuestieDB, drop tables, recordings | Spawns and factions (already bundled) |
| Blizzard's launch and raid articles | Official | Dungeons and raids in Forever, levels |
| Not reachable from here | Wowhead Forever directly (pages need JavaScript; its API was refused), Metaforge, WarcraftDB | Used through QuestieDB, which is built from Wowhead Forever |

### Quests: all 5,220 of the app's quests compared with QuestieDB

| Check | Before | After | What was wrong |
| --- | --- | --- | --- |
| Quests players completed in Forever that the app hid | 79 | 6 | ForeverDB marks 176 Classic quests "gone"; players have completed 98 of them in Forever (Sweet Amber, The Hunter's Path, Gnome Engineering, Becoming a Parent...). 73 come back; the rest were already in. |
| Quest level | 13 differ | 6 differ, all 6 where players' level agrees with the app | 39 levels fixed from what players saw, e.g. Treaty Obligations 41 → 51 |
| Name | 34 differ | 22 differ | Guide placeholders replaced: "Toxic Soil (part 9)" → Explosive Consultation, "PvP Season Journey (part 1)" → Field of Honor: Week 1. The 22 left are the app's names from Forever's own quest log vs QuestieDB's Classic names (capitals, "Pip Quickwit"); the app keeps Forever's. |
| Required level | 8 differ, 1,375 missing | 2 differ | 1,375 "Needs level" filled where ForeverDB had none |
| Giver / turn-in | 123 quests with no giver | 126 givers, 53 turn-ins added | |
| Side | 54 differ | 52 differ | All 52 are QuestieDB saying "both" with no race limit where the app knows the giver is one faction's; the app is kept. 180 sides filled. |

### NPCs

- NPC pages had no level at all. Level, type (elite, rare, boss), health and title now come from Wowhead Forever
  for 6,895 of 6,966 NPCs, and search lines start with the level ("Level 9–10 · Tirisfal Glades").
- 4,309 NPCs that quests, drops or Forever's spawn data point at had no name ("NPC 32333", "Rare #259385");
  they now have Wowhead Forever's names ("Dapper" Danik Blackshaft, Tel'daeor the Stormspeaker).

### Quest items

- Darkhound Blood listed 2 droppers; it has 4 (Decrepit 54.9%, Cursed 52.4%, Ravenous 35% Classic, Crazed).
  Cause: once players had measured some droppers, Classic's and QuestieDB's lists were skipped entirely. Now every
  dropper is kept, except Classic's long shared loot tables (cloth, water) where players measured the item.
- Item pages had two lists that disagreed ("Drops in the world" with 1 creature, "Quest item drops from" with 2)
  and a sentence saying "and 2 other sources". Quest items now have one "Drops from" list and a sentence that
  counts it.

### Dungeon entrances (DonData, checked in the game) vs the app

| Dungeon | App | Checked in game |
| --- | --- | --- |
| City of Dalaran | Silverpine Forest 69.6, 46.1 | Alterac Mountains 8.5, 59.2 (zone fixed) |
| Stormwind Stockade | Elwynn Forest 19.8, 35.6 | Stormwind City 52.4, 70.0 (zone fixed) |
| Hall of Thanes | Ironforge 77.1, 51.3 | Ironforge 27.6, 47.8 |
| Excavation Site: Wetlands | 24.5, 73.4 | 47.8, 56.2 |
| The Deadmines | 38.2, 77.5 (inside) | 42.5, 71.7 (the mine in Moonbrook) |
| Gnomeregan | 17.7, 39.2 | 24.3, 39.8 |
| Uldaman | 35.2, 10.3 | 44.6, 12.1 and 65.2, 43.5 |
| Sunken Temple | none | Swamp of Sorrows 69.9, 53.5 |
| Ruins of Lordaeron | Tirisfal only | Tirisfal and Undercity |

All 28 dungeons DonData covers now use its entrances. Its dungeon levels match the app's for all 28.

### Still to check

- 815 QuestieDB quests the app doesn't have and no player has completed: mostly holiday, Ahn'Qiraj war effort and
  Children's Week quests. Need a ruling per group.
- Items: 1,614 app items QuestieDB doesn't have, 128 names differ (Forever renamed "Gypsy" gear to "Nomad"; the
  app's client names are kept). Not yet checked one by one.
- Zones, every boss and its loot, every map image.

## 2026-12-04 — Step 2 pages, hand-checked on one Tirisfal story

Checked A New Plague (367), Decrepit Darkhound (1547), Darkhound Blood (2858), Tirisfal Glades, Tirisfal Pumpkin (375) and Sinister Strike (1757) against outside sources.

- **Rare spawns.** Lost Soul (1531) and Tormented Spirit (1533) looked like ordinary mobs, but both QuestieDB and CMaNGOS creature_template say rank 4 (rare). The list is right.
- **Creature type.** CMaNGOS says Decrepit Darkhound is type 3, Demon. wowclassicdb.com (TBC and WotLK Classic) agrees; retail Warcraft Wiki says Beast, which is the later change. The type isn't on NPC pages yet (planned for Step 4; source: CMaNGOS creature_template.CreatureType).
- **Quest XP.** 619 quests have both a ForeverDB XP value and a Questie trace at the same level. 335 agree; 284 differ by 1–6% (367: 550 vs 540). ForeverDB records the number the game's quest window shows (QuestCapture: GetRewardXP), so the page keeps it.
- **Zone level.** Tirisfal's 4–11 is ForeverDB's own range (Atlas zones table), not worked out by the app. The client's AreaTable has no ContentTuning for it, so there is nothing to check it against here. Left as is.
- **Drops.** Darkhound Blood's 4 droppers match Warcraft Wiki's "Objective of" for Cursed Darkhound.
- **Portraits.** Bayne (10356, display 7892) has no render on either Blizzard host; the app shows its letter fallback.
- **Spell text.** ForeverDB's Spells.lua has only level, name, rank and spell id. There is no tooltip text anywhere in the bundled data.

Found and still to fix (Step 4):
- An item's subtitle can name the other faction's quest: Minor Troll's Blood Elixir says "From the quest Catching Wind" (an Alliance quest), while its summary names A New Plague.
- NPC and object pages list quest items twice ("Drops" and "Drops quest items"), sometimes with two different rates.
- Linear quest chains are indented as if they branched (368 → 369 → 492).
- Side lists (rare spawns, dungeons) don't show icons or portraits.

## 2026-12-06 — Step 3: dungeons, raids, class, profession, map

Checked Shadowfang Keep, Onyxia's Lair, Molten Core, Rogue, First Aid and Tirisfal's rares against CMaNGOS classic-db, the Forever client tables, Blizzard's raid overview and Warcraft Wiki.

Fixed in the app:
- **Boss loot was mostly world drops.** Rethilgore's "Gear" listed 23 items, but his own loot is 3 (Cell Keeper's Claws, Rugged Spaulders, Sorcerer Collar). The rest are world greens any level-20 mob drops.
  - Boss tabs now list world drops apart, using CMaNGOS's world-drop loot tables per creature (tools/build_worlddrops.py, Data/WorldDrops.tsv.gz).
  - Onyxia's tab: Aegis of Stormwind and 83 others come from the "Blue NPC Loot & Patterns" table she rolls. Her own loot is the 9 tier-2 helms, 4 epics, Shard of the Scale, Deathbringer and Vis'kag.
- **Raid gear Forever hasn't seen went under "Other drops".** Lucifron's Felheart Gloves and the other tier pieces were affected, because "gear" meant ForeverDB's seen-gear table. It now also asks the item's class (weapon or armor) from the Forever client and QuestieDB.
- **Onyxia's Lair was shown as open.** Blizzard's raid overview opens Barrow Deeps, Hyjal Summit and Onyxia's Lair together on 9 December. Raid pages now say "Opens 9 December". Onyxia's Lair also shows that the Drakefire Amulet must be in your bags, and its boss tab says the loot shown is Classic's (Blizzard keeps raid loot hidden until opening).
- **Item lines used ForeverDB's old Classic rate.** Meteor Shard said "20%, Classic rate", while 31 Forever kills of Arugal give 45.2%. The measured boss rate now wins.
- **Recipe skill-up colors.** These come from the Forever client's SkillLineAbility: TrivialSkillLineRankLow is yellow, High is grey, and green is halfway.
  - Checked against Warcraft Wiki's First Aid table: Linen Bandage 30/45/60 and Runecloth Bandage 260/290/320 both match.
  - Forever's new recipes with no learning skill are now placed where they turn yellow, not at 0.
- **Forever's own class spells weren't flagged.** Shank and Poised (ids 1,328,825 and up) are now marked New. Classic spell ids stop near 30,000.
- **Krethis Shadowspinner was listed as a Tirisfal rare.** All his Forever-seen spawns are in Silverpine. Classic's database puts one spawn a step over the border. Rares are now placed by Forever-seen spots first.
- **Hubs named by coordinates.** "Elwynn Forest (76, 72)" now takes its main giver's name ("Guard Thomas").
- The Rare fact no longer repeats "Type: Rare". A rank with one skill reads "skill 300", not "300–300".

Checked and right:
- Rogue ranks match Classic: Sinister Strike 1/6/14/22/30/38/46/54, Eviscerate to rank 9 at 60, Sap 10/28/48.
- Shadowfang Keep's 8 bosses and levels match CMaNGOS (20, 22, 24, 24, 24, 25, 25, 26).
- Onyxia's entrance is at 52.6, 76.8, and her attunement chain has 14 parts, unchanged in Forever (Blizzard).

Open:
- **Rogue axes.** The Forever client's SkillLineAbility and ForeverDB both give rogues one-handed axes. Classic rogues couldn't use them. Shown as Forever's.
- **Meteor Shard's tooltip.** Our "Chance on hit" line says 90 Fire damage from Classic-marked data. Metaforge's Forever database says 42 (Classic 35). The tooltip already says those lines are Classic's; the number needs Forever's own item data.
- **Head of Onyxia** has two versions (Horde 18422, Alliance 18423), and both show on her tab. The faction filter should hide the other side's.
- **Some Forever-new Tirisfal "rares"** (Blightsculler, The Condemned One, Coldrasp, Decrepit Harvester) have 22–70 recorded spots. That's more like a patrol path or a common mob than a rare. Check them in game.

## 2026-12-06 — Step 4: the built app, checked against outside sources

- **Creature types.** The NPC pages now say what a creature is, from CMaNGOS's Classic `creature_template`
  (`tools/build_portraits.py`). Darkhounds come out as *Demon*, which looks wrong at first (modern Warcraft Wiki
  calls them Beast). WoWClassicDB lists Decrepit Darkhound (1547) and Ravenous Darkhound (1549) as Demon, and
  Metaforge's WoW Forever creature list files Decrepit, Cursed Darkhound and Bayne under Demon too. So Classic's
  Demon is right for Forever; the Beast type came later. Hogger (448): Humanoid, Elite. Onyxia (10184): Dragonkin.
- **Same model, two bosses.** Rethilgore (3914) and Razorclaw the Butcher (3886) show the same portrait. That's
  the data, not a mix-up: both use display 524 in Classic's `creature_template`.
- **Missing portrait.** Commander Springvale (4278, display 3223) has no render on either portrait source, so his
  tab shows his number instead. Nothing to fix in the data.
- **Skill-up lines.** First Aid's lines run to 375 because Forever's new recipes go grey past 300 (Heavy
  Runecloth Bandage: yellow 290, grey 350, from the Forever client's SkillLineAbility). Every section on a
  profession page now shares one scale, so the bars line up between Apprentice and Artisan.
- **Raid opening.** Onyxia's Lair still shows "Opens 9 December" and the Drakefire Amulet requirement, matching
  Blizzard's raid overview (checked 6 Dec; three days to go).
- **Same-name quests.** Rogues' "The Deathstalkers" is four quests at level 13 in the Undercity (1886, 1898,
  1899, 1978), each needing the one before, so it now reads "4 parts" and opens the first. Copies for different
  races (no quest needing another) still read "versions". Zone pages use the same rule.
- **Gem sacks on Onyxia.** The Blue/Green/Gray/Yellow/Red Sack of Gems show under her *World drops*. In
  CMaNGOS they sit in reference table 34003, which Azuregos, Kazzak, Nefarian, the four Emerald dragons and
  Gahz'ranka roll too, so they're shared world-boss loot rather than hers alone. Left as is.
- **Gap: rogue poisons and Pick Lock.** The Rogue page has no Pick Lock or poisons. ForeverDB's class spell
  list doesn't include them (they're in the Lockpicking and Poisons skill lines, not the class's own). Not fixed:
  filling it needs trainer levels and names from another source.
- **Other-faction pages.** An Alliance quest looked up while set to Horde (The Defias Brotherhood, 65) used to
  show only its summary, because every step was Alliance-only. It's now shown as the Alliance see it, with a
  note saying so.
