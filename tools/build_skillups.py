"""Builds src/WowLookup.Core/Data/SkillUps.tsv.gz: the skill at which each recipe turns yellow, green and grey.

Source: the Forever client's SkillLineAbility table (wago.tools export, SkillLineAbility.<build>.csv): for a
recipe spell, TrivialSkillLineRankLow is where it turns yellow and TrivialSkillLineRankHigh where it turns grey;
green is halfway between, the way the game colors its trade skill window. (Classic's Linen Bandage: 30, 45, 60.)

Usage: python3 tools/build_skillups.py <folder with SkillLineAbility.*.csv>
Line: <spell id> TAB <yellow> TAB <grey>
"""
import sys, os, csv, gzip, glob

PROFESSIONS = {129, 164, 165, 171, 182, 185, 186, 197, 202, 333, 356, 393}
src = sorted(glob.glob(os.path.join(sys.argv[1], 'SkillLineAbility.*.csv')))[-1]
rows = {}
for r in csv.DictReader(open(src, encoding='utf-8')):
    if int(r['SkillLine']) not in PROFESSIONS:
        continue
    lo, hi = int(r['TrivialSkillLineRankLow']), int(r['TrivialSkillLineRankHigh'])
    if hi > 0:
        rows[int(r['Spell'])] = (lo, hi)
dest = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'src', 'WowLookup.Core', 'Data', 'SkillUps.tsv.gz')
with gzip.open(dest, 'wt', encoding='utf-8') as f:
    for spell in sorted(rows):
        f.write('%d\t%d\t%d\n' % (spell, *rows[spell]))
print('wrote', dest, len(rows), 'recipes from', os.path.basename(src))
