"""Builds src/WowLookup.Core/Data/WorldDrops.tsv.gz: which of a creature's drops are world drops, not its own loot.

Source: CMaNGOS's Classic world database (github.com/cmangos/classic-db, Full_DB/ClassicDB_*.sql.gz). Creatures
share their random loot through reference tables, and CMaNGOS names the shared world-drop ones ("NPC LOOT (Blue
World Drop) ...", "LOOT (World Drop) ... (Profession Recipes)", "Darkmoon Cards ...", "16 Slot Bag ..."). An item
counts as a world drop when it is in one of those tables and nowhere else: not in any creature's own loot, and
not in any other (dungeon, boss or trash) reference table. Onyxia, for example, rolls the "Blue NPC Loot &
Patterns" table, which is where Aegis of Stormwind on her old loot list comes from.

Each creature's world drops are the items of the world-drop tables it rolls, less anything in its own loot.
For creatures the database doesn't know (Forever's new ones) an item counts as a world drop when it is in a
world-drop table and in no creature's own loot or other table.

Usage: python3 tools/build_worlddrops.py <classic-db checkout>
Lines: r TAB <table> TAB <item,item,...>     a world-drop table, flattened
       c TAB <npc> TAB <table,table,...>      the world-drop tables a creature rolls
       x TAB <npc> TAB <item,item,...>        items in those tables that are also the creature's own loot
       w TAB <item,item,...>                  world drops for creatures not in the database
"""
import sys, os, re, gzip, glob, collections

WORLD = re.compile(r'World Drop|NPC LOOT|Darkmoon Cards|Slot Bag', re.I)
src = sorted(glob.glob(os.path.join(sys.argv[1], 'Full_DB', 'ClassicDB_*.sql.gz')))[-1]
s = gzip.open(src, 'rt', encoding='utf-8', errors='replace').read()
tok = re.compile(r"NULL|'(?:[^'\\]|\\.|'')*'|-?[\d.eE+-]+")


def rows(table):
    for m in re.finditer(r'INSERT INTO `%s` VALUES' % table, s):
        end = s.index(';\n', m.end())
        body = s[m.end():end]
        j = 0
        while True:
            a = body.find('(', j)
            if a < 0:
                break
            vals, k = [], a + 1
            while True:
                mm = tok.match(body, k)
                vals.append(mm.group(0))
                k = mm.end()
                if body[k] == ',':
                    k += 1
                    continue
                if body[k] == ')':
                    k += 1
                    break
            j = k
            yield vals


# entry item chance groupid mincountOrRef maxcount condition comment
creature = list(rows('creature_loot_template'))
reference = list(rows('reference_loot_template'))
names = {}
for v in creature + reference:
    if int(v[4]) < 0:
        names[-int(v[4])] = v[7].strip("'")
world_refs = {r for r, n in names.items() if WORLD.search(n)}
by_ref = collections.defaultdict(list)
for v in reference:
    by_ref[int(v[0])].append(v)


def items(ref, seen):
    if ref in seen:
        return set()
    seen.add(ref)
    out = set()
    for v in by_ref[ref]:
        out |= items(-int(v[4]), seen) if int(v[4]) < 0 else {int(v[1])}
    return out


world = set()
flat = {r: items(r, set()) for r in world_refs}
for r in world_refs:
    world |= flat[r]
elsewhere = {int(v[1]) for v in creature if int(v[4]) >= 0}
elsewhere |= {int(v[1]) for v in reference if int(v[0]) not in world_refs and int(v[4]) >= 0}
only = sorted(world - elsewhere)

def own_items(rows_):
    out = set()
    for v in rows_:
        if int(v[4]) >= 0:
            out.add(int(v[1]))
        elif -int(v[4]) not in world_refs:
            out |= items(-int(v[4]), set())
    return out

by_npc = collections.defaultdict(list)
for v in creature:
    by_npc[int(v[0])].append(v)
uses, exceptions = {}, {}
for npc, rs in by_npc.items():
    refs = sorted({-int(v[4]) for v in rs if int(v[4]) < 0 and -int(v[4]) in world_refs})
    if not refs:
        continue
    uses[npc] = refs
    overlap = set().union(*(flat[r] for r in refs)) & own_items(rs)
    if overlap:
        exceptions[npc] = sorted(overlap)
used = sorted({r for refs in uses.values() for r in refs})

dest = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'src', 'WowLookup.Core', 'Data', 'WorldDrops.tsv.gz')
with gzip.open(dest, 'wt', encoding='utf-8') as f:
    for r in used:
        f.write('r\t%d\t%s\n' % (r, ','.join(map(str, sorted(flat[r])))))
    for npc in sorted(uses):
        f.write('c\t%d\t%s\n' % (npc, ','.join(map(str, uses[npc]))))
    for npc in sorted(exceptions):
        f.write('x\t%d\t%s\n' % (npc, ','.join(map(str, exceptions[npc]))))
    f.write('w\t%s\n' % ','.join(map(str, only)))
print('wrote', dest, len(used), 'world-drop tables,', len(uses), 'creatures,', len(only), 'items for unknown creatures, from', os.path.basename(src))
