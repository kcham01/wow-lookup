"""Builds src/WowLookup.Core/Data/Portraits.tsv.gz: each NPC's model (creature display id), for its portrait, and
its creature type (Beast, Demon, Undead ...).

Source: CMaNGOS's Classic world database (github.com/cmangos/classic-db, Full_DB/ClassicDB_*.sql.gz), the
creature_template table: ModelId1-4 (the first that is set) and CreatureType. Forever's own new NPCs aren't in it
and get no portrait or type. The app shows Blizzard's portrait render of that model (render-classic-us / render-us
.worldofwarcraft.com/npcs/zoom/creature-display-<id>.jpg), downloaded once and kept.

Checked by hand: Decrepit Darkhound (1547) is type 3, Demon, as wowclassicdb.com says for Classic.

Usage: python3 tools/build_portraits.py <classic-db checkout>
Line: <npc id> TAB <display id> TAB <creature type>
"""
import sys, os, re, gzip, glob

src = sorted(glob.glob(os.path.join(sys.argv[1], 'Full_DB', 'ClassicDB_*.sql.gz')))[-1]
s = gzip.open(src, 'rt', encoding='utf-8', errors='replace').read()
tok = re.compile(r"NULL|'(?:[^'\\]|\\.|'')*'|-?[\d.eE+-]+")

# Column positions from the table's CREATE statement, so a schema change can't shift them silently.
create = s[s.index('CREATE TABLE `creature_template`'):]
create = create[:create.index(') ENGINE')]
columns = re.findall(r'^\s*`(\w+)`', create, re.M)
at = {name: i for i, name in enumerate(columns)}
models = [at['ModelId1'], at['ModelId2'], at['ModelId3'], at['ModelId4']]
ctype = at['CreatureType']

rows = {}
for m in re.finditer(r'INSERT INTO `creature_template` VALUES', s):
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
        model = next((int(vals[i]) for i in models if vals[i] not in ('0', 'NULL')), 0)
        rows[int(vals[0])] = (model, int(vals[ctype]))

dest = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'src', 'WowLookup.Core', 'Data', 'Portraits.tsv.gz')
with gzip.open(dest, 'wt', encoding='utf-8') as f:
    for npc in sorted(rows):
        model, kind = rows[npc]
        if model or kind:
            f.write('%d\t%d\t%d\n' % (npc, model, kind))
print('wrote', dest, len(rows), 'NPCs from', os.path.basename(src))
