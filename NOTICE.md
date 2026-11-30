# Notices

WoW Lookup is free software under the GNU General Public License v3.0 (see `LICENSE`).

## Game data

The app shows data from **ForeverDB.net (https://foreverdb.net)**, read from the ForeverDB addon installed on your PC. ForeverDB's data is licensed under GPL-3.0 with an attribution term (section 7(b)): its credit is shown in the app's status bar and here. The only ForeverDB data in this repository is the handful of pages in `tests/screenshots/pages`, which the build opens to take pictures of the app.

ForeverDB in turn builds on QuestieDB (GPL-3.0), CMaNGOS classic-db (GPL-3.0), Drop Tables contributors (CC BY-SA 4.0), AllTheThings (MIT), Shortest Path Forever (GPL-3.0-or-later) and VMaNGOS (GPL-2.0-or-later). The addon's `NOTICE.txt` lists each one.

## Bundled names

`src/WowLookup.Core/Data/FallbackNames.tsv.gz` holds item, NPC and object names from **QuestieDB (https://github.com/Questie/QuestieDB)**, GPL-3.0: its Classic and Forever tables, the names its Forever corrections give in comments (only where the linked Wowhead page agrees), and its Season of Discovery tables. The app uses them only for things ForeverDB refers to without naming, and uses the Season of Discovery names only for Season of Discovery leftovers in Forever's files. `tools/build_fallback_names.py` rebuilds the file; its first line records the QuestieDB commit.

## Bundled icons and qualities

`src/WowLookup.Core/Data/Icons.tsv.gz` holds each item's icon name, quality and kind, each spell's icon name, and names for items ForeverDB doesn't name. `tools/build_icons.py` builds it from: the WoW Forever client's own tables (wago.tools exports committed by **AllTheThings**, MIT, https://github.com/ATTWoWAddon/AllTheThings), **wowdev/wow-listfile** (game file names), **gBlaku/wow-forever-kb** (the client's ItemSparse table), **gunba/wow-forever-sim** (spell icons from Wowhead's Forever and Classic tooltips), **foreverfraddons/forever-db** (GPL-3.0; names from AllTheThings and QuestieDB) and **nexus-devs/wow-classic-items** (Classic icons, for items the Forever client lacks). The app downloads the icon pictures themselves from Wowhead's image server (or Blizzard's) the first time each is shown, and keeps them in its data folder.

World of Warcraft, WoW Forever and their names are trademarks of Blizzard Entertainment, Inc. This project is not affiliated with or endorsed by Blizzard Entertainment or ForeverDB.net.
