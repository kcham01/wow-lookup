"""Builds src/WowLookup.Core/Data/Portraits.tsv.gz: each NPC's model (creature display id), for its portrait.

Source: CMaNGOS's Classic world database (github.com/cmangos/classic-db, Full_DB/ClassicDB_*.sql.gz), the
creature_template table's ModelId1. Forever's own new NPCs aren't in it and get no portrait.
The app shows Blizzard's portrait render of that model (render-classic-us / render-us .worldofwarcraft.com
/npcs/zoom/creature-display-<id>.jpg), downloaded once and kept.

Usage: python3 tools/build_portraits.py <classic-db checkout>
Line: <npc id> TAB <display id>
"""
import sys, os, re, gzip, glob
src = sorted(glob.glob(os.path.join(sys.argv[1], 'Full_DB', 'ClassicDB_*.sql.gz')))[-1]
s = gzip.open(src, 'rt', encoding='utf-8', errors='replace').read()
rows = {}
row = re.compile(r"\((\d+),'(?:[^'\\]|\\.|'')*',(?:NULL|'(?:[^'\\]|\\.|'')*'),\d+,\d+,(\d+),(\d+),(\d+),(\d+),")
for m in re.finditer(r'INSERT INTO `creature_template` VALUES', s):
    end = s.index(';\n', m.end())
    for r in row.finditer(s, m.end(), end):
        model = next((int(x) for x in r.groups()[1:] if x != '0'), 0)
        if model:
            rows[int(r.group(1))] = model
dest = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'src', 'WowLookup.Core', 'Data', 'Portraits.tsv.gz')
with gzip.open(dest, 'wt', encoding='utf-8') as f:
    for npc in sorted(rows):
        f.write('%d\t%d\n' % (npc, rows[npc]))
print('wrote', dest, len(rows), 'NPCs from', os.path.basename(src))
