#!/usr/bin/env python3
"""Build src/WowLookup.Core/Data/Icons.tsv.gz: each item's icon and quality, each spell's icon, and names for
items ForeverDB can't name, from the WoW Forever game client's own tables and the projects that publish them.

    python3 tools/build_icons.py <sources folder> src/WowLookup.Core/Data/Icons.tsv.gz

The sources folder holds these clones (all public on GitHub):

    att/       ATTWoWAddon/AllTheThings - .contrib/.db/forever/.config/.wago/: the Forever client's DB2 tables
               (Item, ItemSearchName) exported by wago.tools, build 1.60.1.71139
    listfile/  wowdev/wow-listfile - parts/interface.csv: game file ID -> file name (icons are stored by file ID)
    kb/        gBlaku/wow-forever-kb, gh-pages branch - api/items.json: the client's ItemSparse table (build
               1.60.1.70938); rows marked "estimated" are Classic values for items the client hides
    sim/       gunba/wow-forever-sim, forever branch - assets/db_inputs/forever_spell_icons.json (Wowhead's Forever
               tooltips) and wowhead_spell_tooltips.csv (Wowhead's Classic tooltips)
    fdb/       foreverfraddons/forever-db - ForeverDB/*.lua: its merged item table (names from AllTheThings and
               QuestieDB for items the client doesn't name)
    wci/       nexus-devs/wow-classic-items - data/json/data.json: Classic items' icons (scraped from Wowhead), only
               for items the Forever client doesn't have

Lines written (tab-separated):

    i  item  icon  quality  source  class  subclass  inventory type
                                     source of the quality: c client ItemSearchName, s client ItemSparse,
                                     k Classic values (the client hides the item); the rest from the client's Item table
    n  item  name  source            a name for an item ForeverDB doesn't name: s ItemSparse, a AllTheThings/QuestieDB
    N  npc   name                    forever-db's creature names (AllTheThings, QuestieDB, pfQuest, MaNGOS), for
    O  obj   name                    creatures and objects nothing else names
    s  spell icon  source            f Wowhead's Forever tooltips, c Wowhead's Classic tooltips

When sources disagree the Forever client wins; a report of every disagreement is printed.
"""
import collections
import csv
import glob
import gzip
import json
import os
import re
import sys

WAGO = "att/.contrib/.db/forever/.config/.wago"


def newest(folder, table):
    files = sorted(glob.glob(os.path.join(folder, WAGO, f"{table}.1.*.csv")))
    if not files:
        sys.exit(f"missing {table} CSV")
    return files[-1]


def read_csv(path):
    with open(path, encoding="utf-8-sig", newline="") as f:
        return list(csv.DictReader(f))


def icon_names(folder):
    names = {}
    with open(os.path.join(folder, "listfile/parts/interface.csv"), encoding="utf-8", errors="replace") as f:
        for line in f:
            fid, _, path = line.rstrip("\n").partition(";")
            p = path.lower()
            if p.startswith("interface/icons/") and p.endswith(".blp"):
                names[int(fid)] = p[len("interface/icons/"):-4]
    return names


def split_fields(body):
    out, depth, quote, start, i = [], 0, None, 0, 0
    while i < len(body):
        ch = body[i]
        if quote:
            if ch == "\\":
                i += 1
            elif ch == quote:
                quote = None
        elif ch in "'\"":
            quote = ch
        elif ch == "{":
            depth += 1
        elif ch == "}":
            depth -= 1
        elif ch == "," and depth == 0:
            out.append(body[start:i].strip())
            start = i + 1
        i += 1
    out.append(body[start:].strip())
    return out


def forever_db_tables(folder, wanted=("item", "npc", "obj")):
    out = {w: {} for w in wanted}
    for path in sorted(glob.glob(os.path.join(folder, "fdb/ForeverDB/*.lua"))):
        table = None
        with open(path, encoding="utf-8") as f:
            for line in f:
                m = re.match(r";\(function\(\) local t = D\.(\w+)", line)
                if m:
                    table = m.group(1)
                    continue
                if table not in out:
                    continue
                m = re.match(r"t\[(\d+)\]=\{(.*)\}\s*$", line.rstrip("\n"))
                if m:
                    fields = split_fields(m.group(2))
                    name = fields[0][1:-1].replace('\\"', '"') if fields and fields[0].startswith('"') else None
                    out[table][int(m.group(1))] = name
    return out


def main():
    src, dst = sys.argv[1], sys.argv[2]
    report = []

    files = {int(k): v for k, v in icon_names(src).items()}
    item_rows = read_csv(newest(src, "Item"))
    search = {int(r["ID"]): r for r in read_csv(newest(src, "ItemSearchName"))}
    build = re.search(r"\.(\d+\.\d+\.\d+\.\d+)\.csv$", newest(src, "Item")).group(1)
    sparse = {x["id"]: x for x in json.load(open(os.path.join(src, "kb/api/items.json"), encoding="utf-8"))}

    fdb_tables = forever_db_tables(src)
    fdb = fdb_tables["item"]
    icons, quality, names, kinds = {}, {}, {}, {}
    no_file = collections.Counter()
    for r in item_rows:
        item = int(r["ID"])
        kinds[item] = (int(r["ClassID"] or 0), int(r["SubclassID"] or 0), int(r["InventoryType"] or 0))
        fid = int(float(r["IconFileDataID"] or 0))
        if fid in files:
            icons[item] = files[fid]
        elif fid:
            no_file[fid] += 1

    # Icons for items the Forever client doesn't have (holiday items, removed items ForeverDB still lists): Classic's.
    classic_icons = 0
    for x in json.load(open(os.path.join(src, "wci/data/json/data.json"), encoding="utf-8")):
        # only items Forever knows: in the client's Item table without an icon, or in forever-db's item table
        if x.get("icon") and x["itemId"] not in icons and (x["itemId"] in kinds or x["itemId"] in fdb):
            icons[x["itemId"]] = x["icon"].lower()
            classic_icons += 1

    # Quality: the client's search table, then its ItemSparse table, then Classic values the client hides.
    disagree = collections.Counter()
    examples = collections.defaultdict(list)
    for item, r in search.items():
        quality[item] = (int(r["OverallQualityID"]), "c")
    for item, x in sparse.items():
        q = x.get("quality")
        if q is None:
            continue
        kind = "k" if x.get("estimated") else "s"
        if item in quality:
            if quality[item][0] != q:
                disagree[f"client search table vs {'Classic values' if kind == 'k' else 'ItemSparse'}"] += 1
                examples[kind].append((item, x["name"], quality[item][0], q))
            continue
        quality[item] = (q, kind)

    # Names for items the client doesn't name in its search table.
    for item, x in sparse.items():
        if item not in search and not x.get("estimated") and x.get("name"):
            names[item] = (x["name"], "s")
    for item, name in fdb.items():
        if name and item not in search and item not in names and not name.startswith("Item #"):
            names[item] = (name, "a")

    # Spells: Wowhead's Forever tooltips first, then its Classic tooltips.
    spells = {}
    forever = json.load(open(os.path.join(src, "sim/assets/db_inputs/forever_spell_icons.json"), encoding="utf-8"))
    for x in forever.get("spellIcons", []):
        if x.get("icon"):
            spells[int(x["id"])] = (x["icon"].lower(), "f")
    classic_disagree = 0
    with open(os.path.join(src, "sim/assets/db_inputs/wowhead_spell_tooltips.csv"), encoding="utf-8") as f:
        for line in f:
            sid, _, payload = line.partition(",")
            try:
                icon = json.loads(payload).get("icon")
            except json.JSONDecodeError:
                continue
            if not icon:
                continue
            sid = int(sid)
            if sid in spells:
                classic_disagree += spells[sid][0] != icon.lower()
                continue
            spells[sid] = (icon.lower(), "c")

    rows = []
    for item in sorted(set(icons) | set(quality) | set(kinds)):
        q, qs = quality.get(item, (None, ""))
        c, sc, inv = kinds.get(item, ("", "", ""))
        rows.append(f"i\t{item}\t{icons.get(item, '')}\t{'' if q is None else q}\t{qs}\t{c}\t{sc}\t{inv}")
    for item, (name, s) in sorted(names.items()):
        rows.append(f"n\t{item}\t{name}\t{s}")
    for sid, (icon, s) in sorted(spells.items()):
        rows.append(f"s\t{sid}\t{icon}\t{s}")
    for kind, table in (("N", "npc"), ("O", "obj")):
        for id_, name in sorted(fdb_tables[table].items()):
            if name:
                rows.append(f"{kind}\t{id_}\t{name}\t")

    header = f"# Icons and qualities. Forever client build {build}. Built by tools/build_icons.py; see its docstring for sources.\n"
    with gzip.open(dst, "wt", encoding="utf-8", compresslevel=9) as f:
        f.write(header + "\n".join(rows) + "\n")

    report.append(f"Forever client build {build}: {len(item_rows)} items, {len(icons)} with an icon file name "
                  f"({sum(no_file.values())} point at {len(no_file)} files the listfile doesn't name)")
    report.append(f"Classic icons for {classic_icons} items the Forever client doesn't have")
    report.append(f"Quality: {sum(1 for q in quality.values() if q[1] == 'c')} from the client's search table, "
                  f"{sum(1 for q in quality.values() if q[1] == 's')} from ItemSparse, "
                  f"{sum(1 for q in quality.values() if q[1] == 'k')} Classic values for hidden items")
    for k, v in disagree.items():
        report.append(f"  disagree, {k}: {v} (client kept), e.g. {examples['k' if 'Classic' in k else 's'][:5]}")
    report.append(f"Names for items the search table lacks: {len(names)} "
                  f"({sum(1 for n in names.values() if n[1] == 's')} ItemSparse, {sum(1 for n in names.values() if n[1] == 'a')} AllTheThings/QuestieDB)")
    report.append(f"Spell icons: {sum(1 for s in spells.values() if s[1] == 'f')} Wowhead Forever, "
                  f"{sum(1 for s in spells.values() if s[1] == 'c')} Wowhead Classic; "
                  f"{classic_disagree} spells where Classic's icon differs from Forever's (Forever kept)")
    print("\n".join(report))


if __name__ == "__main__":
    main()
