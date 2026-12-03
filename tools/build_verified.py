"""Builds src/WowLookup.Core/Data/Verified.tsv.gz: facts from sources outside ForeverDB, used to check and fill it.

  QuestieDB (github.com/Questie/QuestieDB, Forever flavor): Wowhead Forever's data plus traces from about
  3 million play sessions. Taken: quest names/levels/races/givers/turn-ins from its Forever layers, quests players
  have completed in Forever (with the level they had), NPC levels, ranks, health and titles, quest item droppers.
  DonData (github.com/WoW-Forever-Addons/dondata): dungeon entrances checked by hand in the game.

Usage: python3 tools/build_verified.py <QuestieDB checkout> <dondata checkout> [<Forever AreaTable csv>]
Lines:  q <id> {json}   n <id> {json}   e <dungeon name> [[uiMap,x,y],...]   i <item> [npc,...]
"""
import sys, os, re, json, gzip
here = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(here, 'questiedb'))
qdb_root, don_root = sys.argv[1].rstrip('/') + '/', sys.argv[2].rstrip('/') + '/'
import questiedb as Q
Q.R = qdb_root
quests, npcs, items = Q.build('Quest'), Q.build('Npc'), Q.build('Item')
traced = {int(a): (int(b), int(c)) for a, b, c in re.findall(r'QuestXP\.db\[(\d+)\] = \{(\d+), (\d+)\}',
          open(qdb_root + 'support/Forever/QuestXP/xpDB-traces.lua').read())}
def ids(group, i):
    return [x for x in (group[i] if group and len(group) > i and group[i] else []) if isinstance(x, int)]
area_names = {}
if len(sys.argv) > 3:
    import csv
    for row in csv.DictReader(open(sys.argv[3], encoding='utf-8')):
        area_names[int(row['ID'])] = row.get('AreaName_lang') or row.get('ZoneName') or ''
out = []
for qid, q in sorted(quests.items()):
    fv = q.get('_forever', {})
    d = {}
    if 'name' in fv and q.get('name'): d['n'] = q['name']
    if qid in traced: d['seen'], d['tl'], d['xp'] = 1, traced[qid][0], traced[qid][1]
    if 'questLevel' in fv and q.get('questLevel', 0) > 0: d['l'] = q['questLevel']
    if 'requiredLevel' in fv and q.get('requiredLevel'): d['r'] = q['requiredLevel']
    if q.get('requiredRaces'): d['rc'] = q['requiredRaces']
    sb, fb = q.get('startedBy'), q.get('finishedBy')
    s = ['n%d' % x for x in ids(sb, 0)] + ['o%d' % x for x in ids(sb, 1)] + ['i%d' % x for x in ids(sb, 2)]
    e = ['n%d' % x for x in ids(fb, 0)] + ['o%d' % x for x in ids(fb, 1)]
    if s: d['s'] = s
    if e: d['e'] = e
    if 'startedBy' in fv or 'finishedBy' in fv: d['sf'] = 1
    zs = q.get('zoneOrSort')
    if isinstance(zs, int) and zs > 0 and area_names.get(zs): d['z'] = area_names[zs]   # the quest log's zone
    if d: out.append('q\t%d\t%s' % (qid, json.dumps(d, separators=(',', ':'), ensure_ascii=False)))
RANKS = {'npcRanks.NORMAL': 0, 'npcRanks.ELITE': 1, 'npcRanks.RARE_ELITE': 2, 'npcRanks.BOSS': 3, 'npcRanks.RARE': 4}
for nid, n in sorted(npcs.items()):
    if isinstance(n.get('rank'), str): n['rank'] = RANKS.get(n['rank'], 0)
    d = {k2: n[k] for k, k2 in (('name', 'n'), ('minLevel', 'lo'), ('maxLevel', 'hi'), ('rank', 'rk'), ('maxLevelHealth', 'hp'),
                                 ('subName', 't'), ('friendlyToFaction', 'f')) if n.get(k) not in (None, '', 0)}
    if d: out.append('n\t%d\t%s' % (nid, json.dumps(d, separators=(',', ':'), ensure_ascii=False)))
for iid, it in sorted(items.items()):
    if it.get('class') == 12 and it.get('npcDrops'):
        out.append('i\t%d\t%s' % (iid, json.dumps(sorted(x for x in it['npcDrops'] if isinstance(x, int)))))
s = open(don_root + 'Data/Dungeon_Entrances.lua', encoding='utf-8').read()
for body, name in re.findall(r'\[\d+\]\s*=\s*\{(.*?)\},\s*--\s*([^:(\n]+)', s):
    pts = [[int(m), float(x), float(y)] for m, x, y in re.findall(r'\{\s*(\d+),\s*([\d.]+),\s*([\d.]+)\s*\}', body)]
    if pts: out.append('e\t%s\t%s' % (name.strip(), json.dumps(pts)))
dest = os.path.join(here, '..', 'src', 'WowLookup.Core', 'Data', 'Verified.tsv.gz')
with gzip.open(dest, 'wt', encoding='utf-8') as f: f.write('\n'.join(out) + '\n')
print('wrote', dest, len(out), 'lines')
