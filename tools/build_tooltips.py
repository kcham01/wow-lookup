#!/usr/bin/env python3
"""Build src/WowLookup.Core/Data/Tooltips.tsv.gz: what an item's in-game tooltip says that ForeverDB doesn't keep:
how it binds, whether it's unique, its Equip / Use / Chance on hit lines, its flavour text, its set, its sell price,
weapon damage and speed, and which faction can use it.

    python3 tools/build_tooltips.py <sources folder> src/WowLookup.Core/Data/Tooltips.tsv.gz

The sources folder holds (see build_icons.py):

    kb/    gBlaku/wow-forever-kb - api/items.json: the Forever client's ItemSparse table (build 1.60.1.70938) turned
           into tooltip fields; rows marked "estimated" are Classic values for items the client still hides
    att/   AllTheThings' export of the Forever client's tables (build 1.60.1.71139, newer than kb's):
           ItemSearchName (required level, item level, allowed races), ItemXItemEffect + ItemEffect (each item's
           spells and when they trigger)
    sim/   wowhead_spell_tooltips.csv: Wowhead's Classic spell tooltips, to fill in effect texts that kb couldn't
           (it writes "X" for a number it couldn't work out, and leaves "$@spelldesc434" references)

Stats, armor and DPS are not written: the app takes them from ForeverDB's gear table, which has Forever's values
(kb's "estimated" rows are Classic's and are often different).

Lines written (tab-separated): item id, then a JSON object:

    b    how it binds ("Binds when picked up", "Quest item" ...)    u    1 when unique
    d    [min, max] weapon damage                                    sp   weapon speed
    e    ["Equip: ...", "Use: ...", ...]                             f    flavour text
    set  item set name                                               $    sell price in copper
    rep  required reputation ("Timbermaw Hold - Honored")            cls  classes that can use it
    fa   "A" or "H" when only one faction's races can use it         c    1 when the values are Classic's
    rl   the level the client says it needs (every item the client lists)
    st   {stat number: value} and ar (armor), dps: the stats, for the few equippable items ForeverDB's gear table
         lacks (stat numbers are the game's item mod types, as in ForeverDB)
"""
import collections
import csv
import glob
import gzip
import html
import json
import os
import re
import sys

WAGO = "att/.contrib/.db/forever/.config/.wago"
ALLIANCE_RACES = 1 | 4 | 8 | 64      # Human, Dwarf, Night Elf, Gnome
HORDE_RACES = 2 | 16 | 32 | 128      # Orc, Undead, Tauren, Troll
# kb's stat names -> the game's item mod types (ForeverDB's numbers).
STATS = {"agility": 3, "strength": 4, "intellect": 5, "spirit": 6, "stamina": 7, "defense": 12, "dodge": 13,
         "parry": 14, "block": 15, "hit": 31, "crit": 32, "haste": 36, "attack_power": 38,
         "ranged_attack_power": 39, "healing": 41, "spell_damage": 42, "mp5": 43, "spell_power": 45,
         "block_value": 48, "bonus_armor": 50, "fire_res": 51, "frost_res": 52, "shadow_res": 54, "nature_res": 55,
         "arcane_res": 56}
OTHER = {"spell_penetration": 47}
TRIGGER = {"0": "Use", "1": "Equip", "2": "Chance on hit", "5": "Use", "6": "Learn"}


def newest(folder, table):
    files = sorted(glob.glob(os.path.join(folder, WAGO, f"{table}.1.*.csv")))
    if not files:
        sys.exit(f"missing {table} CSV")
    return files[-1]


def read_csv(path):
    with open(path, encoding="utf-8-sig", newline="") as f:
        return list(csv.DictReader(f))


SPELL_NAMES = {}


def spell_texts(folder):
    """Wowhead's Classic spell tooltips: spell id -> its description (the yellow text)."""
    out = {}
    path = os.path.join(folder, "sim/assets/db_inputs/wowhead_spell_tooltips.csv")
    with open(path, encoding="utf-8") as f:
        for line in f:
            sid, _, rest = line.partition(",")
            try:
                data = json.loads(rest)
            except ValueError:
                continue
            if data.get("name"):
                SPELL_NAMES[int(sid)] = data["name"]
            parts = re.findall(r'<div class="q">(.*?)</div>', data.get("tooltip") or "", re.S)
            if parts:
                text = html.unescape(re.sub(r"<[^>]+>", "", parts[0])).replace("\xa0", " ")
                out[int(sid)] = re.sub(r"\s+", " ", text).strip()
    return out


def faction(races):
    if races in (-1, 0):
        return None
    a, h = races & ALLIANCE_RACES, races & HORDE_RACES
    if a and not h:
        return "A"
    if h and not a:
        return "H"
    return None


def main():
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    folder, out = sys.argv[1], sys.argv[2]
    items = json.load(open(os.path.join(folder, "kb/api/items.json"), encoding="utf-8"))
    search = {int(r["ID"]): r for r in read_csv(newest(folder, "ItemSearchName"))}
    effects = {r["ID"]: r for r in read_csv(newest(folder, "ItemEffect"))}
    item_effects = collections.defaultdict(list)
    for r in read_csv(newest(folder, "ItemXItemEffect")):
        if r["ItemEffectID"] in effects:
            item_effects[int(r["ItemID"])].append(effects[r["ItemEffectID"]])
    spells = spell_texts(folder)

    report = collections.Counter()
    unresolved = []
    with gzip.open(out, "wt", encoding="utf-8", newline="\n") as f:
        f.write("# Item tooltip lines: kb's export of the Forever client's ItemSparse (build 1.60.1.70938), effect\n")
        f.write("# texts completed from the client's ItemEffect (1.60.1.71139) and Wowhead's Classic spell tooltips.\n")
        f.write("# Built by tools/build_tooltips.py.\n")
        for it in sorted(items, key=lambda i: i["id"]):
            iid = it["id"]
            t = {}
            if it.get("bonding"):
                t["b"] = it["bonding"]
            if it.get("is_unique"):
                t["u"] = 1
            if it.get("min_damage") and it.get("max_damage"):
                t["d"] = [it["min_damage"], it["max_damage"]]
                t["sp"] = it.get("speed")

            lines = []
            mine = [e for e in item_effects.get(iid, []) if e["TriggerType"] in TRIGGER]
            for i, line in enumerate(l.strip() for l in (it.get("effects") or "").split(" | ") if l.strip()):
                # "$@spelldesc434 ..." -> spell 434's text.
                def desc(m):
                    s = spells.get(int(m.group(1)))
                    report["filled $@spelldesc" if s else "unfilled $@spelldesc"] += 1
                    return s or ""
                line = re.sub(r"\$@spelldesc(\d+)", desc, line)
                # Icons and auras the game draws inline aren't text; a spell's name is.
                line = re.sub(r"\$@spell(icon|aura)\d+\s*", "", line)
                line = re.sub(r"\$@spellname(\d+)", lambda m: SPELL_NAMES.get(int(m.group(1)), ""), line)
                # Rune formulas, "[(13.8 + 0.018 * 60) * 55 / 100]": worked out (only numbers and + - * / in them).
                def formula(m):
                    expr = m.group(1)
                    if not re.fullmatch(r"[\d.\s+\-*/()]+", expr):
                        return m.group(0)
                    try:
                        report["worked out a formula"] += 1
                        return str(round(eval(expr, {"__builtins__": {}}, {})))
                    except Exception:
                        return m.group(0)
                line = re.sub(r"\[([^\[\]]+)\]", formula, line)
                if re.search(r"\(\s*\*|\$@|\[\(", line):
                    report["left a line with an unreadable formula out"] += 1
                    continue
                # "Restores X health" -> the Classic text of the item's own spell, if the line's shape matches.
                if re.search(r"\bX\b", line):
                    head, _, body = line.partition(": ")
                    fixed = None
                    # The line with each X as "a number" must match the spell's own text.
                    pieces = re.split(r"\bX\b", body.strip()[:120])
                    shape = re.compile(r"[\d.,]+".join(re.escape(p) for p in pieces))
                    for e in mine:
                        s = spells.get(int(e["SpellID"]))
                        if s and TRIGGER[e["TriggerType"]] == head and shape.match(s):
                            fixed = f"{head}: {s}"
                            break
                    if fixed:
                        report["filled X"] += 1
                        line = fixed
                    elif head == "Learn":
                        # A book's "Learn:" line describes the spell it teaches, whose numbers kb couldn't fill.
                        # The book's own text ("Teaches Frost Ward (Rank 5).") already says what it teaches.
                        report["dropped unfillable Learn line"] += 1
                        continue
                    else:
                        report["unfilled X"] += 1
                        unresolved.append((iid, line[:90]))
                        line = re.sub(r"\bX\b", "some", line)
                if line == "Use: Learning":
                    continue
                line = re.sub(r"\s+", " ", re.sub(r"[\x00-\x1f]", "", line)).strip()
                if line and not line.endswith(":"):
                    lines.append(line)
            if lines:
                t["e"] = lines
            if it.get("description"):
                t["f"] = it["description"].strip()
            if it.get("item_set"):
                t["set"] = it["item_set"]
            if it.get("sell_price_copper"):
                t["$"] = it["sell_price_copper"]
            if it.get("required_reputation"):
                t["rep"] = it["required_reputation"]
            if it.get("classes"):
                t["cls"] = it["classes"]
            if it.get("estimated"):
                t["c"] = 1
            stats = {str(n): it[k] for k, n in STATS.items() if it.get(k)}
            for part in (it.get("other_stats") or "").split(","):
                m = re.match(r"\s*(?:stat_(\d+)|(\w+)) ([+-]\d+)", part)
                if m:
                    num = int(m.group(1)) if m.group(1) else OTHER.get(m.group(2))
                    if num:
                        stats[str(num)] = int(m.group(3))
            if stats:
                t["st"] = stats
            if it.get("armor"):
                t["ar"] = it["armor"]
            if it.get("dps"):
                t["dps"] = it["dps"]

            row = search.get(iid)
            if row:
                fa = faction(int(row["AllowableRaces_0"]))
                if fa:
                    t["fa"] = fa
                # The client's own required level is what the game shows; kb's can be Classic's (Keen Machete 5 vs 3).
                t["rl"] = int(row["RequiredLevel"])
                if int(row["RequiredLevel"]) != it["required_level"]:
                    report["required level differs (client 71139 wins)"] += 1
            if t:
                f.write(f"{iid}\t{json.dumps(t, separators=(',', ':'), ensure_ascii=False)}\n")
                report["items written"] += 1

    # Faction-only items that kb doesn't have (the client's ItemSearchName still says who can use them).
    with gzip.open(out, "at", encoding="utf-8", newline="\n") as f:
        known = {it["id"] for it in items}
        for iid, row in sorted(search.items()):
            if iid in known:
                continue
            extra = {"rl": int(row["RequiredLevel"])}
            fa = faction(int(row["AllowableRaces_0"]))
            if fa:
                extra["fa"] = fa
                report["faction-only items kb lacks"] += 1
            f.write(f"{iid}\t{json.dumps(extra, separators=(',', ':'))}\n")

    for k, v in sorted(report.items()):
        print(f"{k}: {v}")
    print("still unfilled examples:", unresolved[:6])


if __name__ == "__main__":
    main()
