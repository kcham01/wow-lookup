# Notices

WoW Lookup is free software under the GNU General Public License v3.0 (see `LICENSE`).

## Game data

The app shows data from **ForeverDB.net (https://foreverdb.net)**, read from the ForeverDB addon installed on your PC. ForeverDB's data is licensed under GPL-3.0 with an attribution term (section 7(b)): its credit is shown in the app's status bar and here. The only ForeverDB data in this repository is the handful of pages in `tests/screenshots/pages`, which the build opens to take pictures of the app.

ForeverDB in turn builds on QuestieDB (GPL-3.0), CMaNGOS classic-db (GPL-3.0), Drop Tables contributors (CC BY-SA 4.0), AllTheThings (MIT), Shortest Path Forever (GPL-3.0-or-later) and VMaNGOS (GPL-2.0-or-later). The addon's `NOTICE.txt` lists each one.

## Bundled names

`src/WowLookup.Core/Data/FallbackNames.tsv.gz` holds item, NPC and object names from **QuestieDB (https://github.com/Questie/QuestieDB)**, GPL-3.0: its Classic and Forever tables, the names its Forever corrections give in comments (only where the linked Wowhead page agrees), and its Season of Discovery tables. The app uses them only for things ForeverDB refers to without naming, and uses the Season of Discovery names only for Season of Discovery leftovers in Forever's files. `tools/build_fallback_names.py` rebuilds the file; its first line records the QuestieDB commit.

## Bundled icons and qualities

`src/WowLookup.Core/Data/Icons.tsv.gz` holds each item's icon name, quality and kind, each spell's icon name, and names for items ForeverDB doesn't name. `tools/build_icons.py` builds it from: the WoW Forever client's own tables (wago.tools exports committed by **AllTheThings**, MIT, https://github.com/ATTWoWAddon/AllTheThings), **wowdev/wow-listfile** (game file names), **gBlaku/wow-forever-kb** (the client's ItemSparse table), **gunba/wow-forever-sim** (spell icons from Wowhead's Forever and Classic tooltips), **foreverfraddons/forever-db** (GPL-3.0; names from AllTheThings and QuestieDB) and **nexus-devs/wow-classic-items** (Classic icons, for items the Forever client lacks). The app downloads the icon pictures themselves from Wowhead's image server (or Blizzard's) the first time each is shown, and keeps them in its data folder.

## Bundled spawns, factions and tooltips

`src/WowLookup.Core/Data/Spawns.tsv.gz` holds every spot creatures and objects stand on Forever's maps, which faction each creature is friendly to, and which races can take each quest, from **foreverfraddons/forever-db** (GPL-3.0; its `spz`, `nfac` and `qx` tables, built from QuestieDB, the 1.12 server databases and players' recordings). `tools/build_spawns.py` rebuilds it and checks it against ForeverDB's own spots.

`src/WowLookup.Core/Data/Tooltips.tsv.gz` holds what an item's tooltip says beyond its stats (binding, effects, flavour text, set, sell price, weapon damage): **gBlaku/wow-forever-kb**'s export of the Forever client's ItemSparse table, with effect texts completed from the client's ItemEffect tables (via AllTheThings) and Wowhead's Classic spell tooltips (via **gunba/wow-forever-sim**). Stats come from ForeverDB. `tools/build_tooltips.py` rebuilds it.

World of Warcraft, WoW Forever and their names are trademarks of Blizzard Entertainment, Inc. This project is not affiliated with or endorsed by Blizzard Entertainment or ForeverDB.net.

## Quest advice, NPC portraits and checked facts

- `Data/Advice.tsv.gz` (tools/build_advice.py): notes from All The Things' database (github.com/ATTWoWAddon/AllTheThings),
  RestedXP's guides (github.com/RestedXP/RXPGuides and the Forever fork GiovaniMurakami/RXPGuides-Forever) and DonData
  (github.com/WoW-Forever-Addons/dondata). Each note is shown with its source.
- `Data/Portraits.tsv.gz` (tools/build_portraits.py): NPC models from CMaNGOS's Classic database
  (github.com/cmangos/classic-db). The pictures are Blizzard's renders, downloaded by the app when first shown.
- `Data/Verified.tsv.gz` (tools/build_verified.py): QuestieDB's Forever data (github.com/Questie/QuestieDB) and DonData's
  dungeon entrances.
