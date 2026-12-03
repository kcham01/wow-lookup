# Data audit log

Every check run against the app's data, what it found and what was done. Newest first.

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
