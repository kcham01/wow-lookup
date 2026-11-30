# WoW Lookup

A fast, offline Windows app for looking up anything in **World of Warcraft: Forever**: items, NPCs, quests, zones, spells, objects and factions. Search is instant, there are no ads, and nothing needs the internet once the data is on your PC.

## Status

Early development. Done so far:

- Instant search across everything, with results grouped by type and appearing as you type
  - Exact names first, then names starting with what you typed, then words inside names, then anywhere in a name
  - Words in any order (`chest bloodfang`)
  - Half-typed words (`bloodfang ch`)
  - Typos (`thundrfury`, `ragnarso`), marked as "close match"
- A dark main window with search, a sidebar of sections and a status bar
- A local SQLite database in `%LocalAppData%\WowLookup\lookup.db`

Next: the importer that reads [ForeverDB](https://www.curseforge.com/wow/addons/forever-db) from your WoW AddOns folder, then item, NPC, quest and zone pages.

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
| `src/WowLookup.Core` | The database and search engine. No Windows code, so it's fully tested. |
| `src/WowLookup.App` | The Windows app (WPF). |
| `tests/WowLookup.Core.Tests` | Tests for search and the database. |
