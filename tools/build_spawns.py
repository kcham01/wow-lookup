#!/usr/bin/env python3
"""Build src/WowLookup.Core/Data/Spawns.tsv.gz: every place a creature or object stands on WoW Forever's maps,
which faction each creature is friendly to, and which races can take each quest.

    python3 tools/build_spawns.py <sources folder> src/WowLookup.Core/Data/Spawns.tsv.gz

The sources folder holds (see build_icons.py):

    fdb/   foreverfraddons/forever-db - ForeverDB_Full/*.lua, its `spz` table: every spawn on Forever's own maps
           (QuestieDB's Forever positions, the 1.12 server databases moved onto Forever's maps, and spots players
           recorded in game), at most 120 per creature; ForeverDB/*.lua, its `nfac` table ("A", "H" or "AH") and
           `qx` table (QuestieDB's quest details; field 1 is the races mask)

ForeverDB (the addon the app reads) keeps about six spots per creature, the centres of where players saw it. That's
enough to say where a creature is, not to show every spot it stands in, so the app draws these instead.

Lines written (tab-separated), map positions in tenths of a percent (0-1000):

    c  npc     map  x,y,x,y,...
    o  object  map  x,y,x,y,...
    f  npc     A | H | AH          the faction(s) the creature is friendly to
    q  quest   races               the races that can take the quest (QuestieDB's mask, `qx` field 1), when it
                                   isn't every race

A report checks the spawns against ForeverDB's own spots (when the app's data folder is given as a third argument).
"""
import collections
import glob
import gzip
import math
import os
import re
import sys

TABLE = re.compile(r";\(function\(\) local t = D\.(\w+)")


def tables(files, wanted):
    """Yield (table, line) for the `t[...]=...` lines of the wanted tables."""
    for path in files:
        current = None
        with open(path, encoding="utf-8") as f:
            for line in f:
                m = TABLE.match(line)
                if m:
                    current = m.group(1)
                    continue
                if current in wanted and line.startswith("t["):
                    yield current, line.rstrip("\n")


def read_spz(folder):
    spz = {}
    files = sorted(glob.glob(os.path.join(folder, "fdb/ForeverDB_Full/ForeverDB_Full*.lua")))
    if not files:
        sys.exit("missing forever-db's ForeverDB_Full")
    row = re.compile(r't\["([co])(\d+)"\]=\{(.*)\}$')
    part = re.compile(r"\[(\d+)\]=\{([^}]*)\}")
    for _, line in tables(files, {"spz"}):
        m = row.match(line)
        if not m:
            sys.exit("unexpected spz line: " + line[:80])
        maps = {}
        for p in part.finditer(m.group(3)):
            nums = [int(v) for v in p.group(2).split(",") if v.strip()]
            if len(nums) % 2:
                sys.exit("odd point list: " + line[:80])
            points = [(nums[i], nums[i + 1]) for i in range(0, len(nums), 2)]
            # Points outside the map (a few sources round to -1 or 1001) are dropped.
            points = [(x, y) for x, y in points if 0 <= x <= 1000 and 0 <= y <= 1000]
            if points:
                maps[int(p.group(1))] = points
        if maps:
            spz[(m.group(1), int(m.group(2)))] = maps
    return spz, files


def read_nfac(folder):
    out = {}
    files = sorted(glob.glob(os.path.join(folder, "fdb/ForeverDB/ForeverDB*.lua")))
    row = re.compile(r't\[(\d+)\]="([AH]+)"$')
    for _, line in tables(files, {"nfac"}):
        m = row.match(line)
        if m:
            out[int(m.group(1))] = m.group(2)
    return out


def read_quest_races(folder):
    out = {}
    files = sorted(glob.glob(os.path.join(folder, "fdb/ForeverDB/ForeverDB*.lua")))
    row = re.compile(r"t\[(\d+)\]=\{(-?\d+)[,}]")
    for _, line in tables(files, {"qx"}):
        m = row.match(line)
        if m and int(m.group(2)) not in (0, -1):
            out[int(m.group(1))] = int(m.group(2))
    return out


def build_date(folder):
    with open(os.path.join(folder, "fdb/ForeverDB_Full/ForeverDB_Full.lua"), encoding="utf-8") as f:
        head = f.read(4000)
    m = re.search(r'build="([^"]+)"', head)
    return m.group(1) if m else "?"


def addon_spots(addon):
    """ForeverDB's own creature spots (qfNpcSpots, QuestQuestie, QuestClassic), base-36 codes."""
    spots = {}
    for name in ("QuestForever", "QuestQuestie", "QuestClassic"):
        path = os.path.join(addon, "Data", name + ".lua")
        if not os.path.exists(path):
            continue
        text = open(path, encoding="utf-8").read()
        for m in re.finditer(r'\[(\d+)\]="(?:[^"|]*\|)?([0-9a-z ]+)"', text):
            codes = [c for c in m.group(2).split() if len(c) >= 5]
            pts = []
            for c in codes:
                try:
                    v = int(c, 36)
                except ValueError:
                    continue
                mp, rest = divmod(v, 1_000_000)
                pts.append((mp, rest // 1000, rest % 1000))
            if pts:
                spots.setdefault(int(m.group(1)), pts)
    return spots


def main():
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    folder, out = sys.argv[1], sys.argv[2]
    spz, files = read_spz(folder)
    nfac = read_nfac(folder)
    races = read_quest_races(folder)
    date = build_date(folder)

    with gzip.open(out, "wt", encoding="utf-8", newline="\n") as f:
        f.write(f"# Spawn points and creature factions from forever-db (build {date}, its spz and nfac tables).\n")
        f.write("# c|o id map x,y,... (tenths of a percent); f npc A|H|AH; q quest races. Built by tools/build_spawns.py.\n")
        for (kind, sid), maps in sorted(spz.items()):
            for mp, points in sorted(maps.items()):
                f.write(f"{kind}\t{sid}\t{mp}\t" + ",".join(f"{x},{y}" for x, y in points) + "\n")
        for npc, side in sorted(nfac.items()):
            f.write(f"f\t{npc}\t{side}\n")
        for quest, mask in sorted(races.items()):
            f.write(f"q\t{quest}\t{mask}\n")

    points = sum(len(p) for m in spz.values() for p in m.values())
    print(f"forever-db build {date}: {len(spz)} creatures and objects, {points} points; {len(nfac)} creature factions")
    print(f"  creatures {sum(1 for k in spz if k[0] == 'c')}, objects {sum(1 for k in spz if k[0] == 'o')}")
    print(f"  factions: {dict(collections.Counter(nfac.values()))}; {len(races)} quests limited to some races")

    if len(sys.argv) > 3:
        # Cross-check: every one of ForeverDB's own spots should be near one of these spawns on the same map.
        ours = addon_spots(sys.argv[3])
        near = far = missing_map = missing = 0
        examples = []
        for npc, pts in ours.items():
            maps = spz.get(("c", npc))
            if not maps:
                missing += 1
                continue
            for mp, x, y in pts:
                if mp not in maps:
                    missing_map += 1
                    continue
                d = min(math.hypot(x - px, y - py) for px, py in maps[mp])
                if d <= 40:
                    near += 1
                else:
                    far += 1
                    if len(examples) < 8:
                        examples.append((npc, mp, x / 10, y / 10, round(d / 10, 1)))
        print(f"ForeverDB's own spots: {near} within 4 map units of a spawn here, {far} farther, "
              f"{missing_map} on a map these don't cover, {missing} creatures these don't have")
        for e in examples:
            print("  far:", e)


if __name__ == "__main__":
    main()
