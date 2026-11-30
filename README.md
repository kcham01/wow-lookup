# WoW Lookup

A fast, offline Windows app for looking up anything in **World of Warcraft: Forever**: items, NPCs, quests, zones, spells, objects and factions. Search is instant, there are no ads, and nothing needs the internet once the data is on your PC.

## Status

Early development. Done so far:

- **Game data from ForeverDB.** The app finds the [ForeverDB](https://foreverdb.net) addon in your WoW folder and imports it: about 40,000 items, NPCs, objects, quests, zones, dungeons, raids, class spells and recipes. When the CurseForge app updates ForeverDB, the app imports the new data by itself the next time it starts.
- **Instant search across everything,** with results grouped by type and appearing as you type
  - Exact names first, then names starting with what you typed, then words inside names, then anywhere in a name
  - Words in any order (`chest bloodfang`)
  - Half-typed words (`bloodfang ch`)
  - Typos (`thundrfury`, `ragnarso`), marked as "close match"
- **A line of context on every result,** for example:
  - *Linen Cloth*: Drops from Dalaran Apprentice (27.3%) and 607 more
  - *Ragnaros*: Boss · Molten Core
  - *A Scribbled Letter*: Level 1 · Elwynn Forest · Alliance · New in Forever
- A dark main window with search, a sidebar of sections and a status bar
- A local SQLite database in `%LocalAppData%\WowLookup\lookup.db`

Next: item, NPC, quest and zone pages, with maps and quest chains.

## Game data

The app needs the **ForeverDB** addon installed in WoW Forever (from the CurseForge app). It only reads the addon's files, so the addon doesn't have to be switched on in game.

If the app can't find it, open **Home → Choose ForeverDB folder…** and pick `Interface\AddOns\ForeverDB` inside your WoW Forever folder.

Data from ForeverDB.net (https://foreverdb.net), which is GPL-3.0 licensed with an attribution term. ForeverDB in turn credits QuestieDB, CMaNGOS classic-db, Drop Tables contributors, AllTheThings, Shortest Path Forever and VMaNGOS; see the addon's NOTICE.txt. Names ForeverDB leaves out come from QuestieDB (GPL-3.0); see NOTICE.md. World of Warcraft and WoW Forever are trademarks of Blizzard Entertainment.

## Keyboard

| Key | Does |
| --- | --- |
| Ctrl+F | Jump to the search box |
| Esc | Clear the search |
| Down arrow | Move from the search box into the results |

## Download

Every push builds the app on GitHub. Open the latest run under **Actions → Build** and download **WowLookup-win-x64**. It contains a single `WowLookup.exe` that needs no install.

## Building it yourself

You need the .NET 8 SDK on Windows.

```
dotnet test tests/WowLookup.Core.Tests
dotnet run --project src/WowLookup.App
```

## Layout

| Folder | What's in it |
| --- | --- |
| `src/WowLookup.Core` | The database, search engine, ForeverDB importer and Lua data reader. No Windows code, so it's fully tested. |
| `src/WowLookup.App` | The Windows app (WPF). |
| `tests/WowLookup.Core.Tests` | Tests for search, the database, the Lua reader and the importer. |
