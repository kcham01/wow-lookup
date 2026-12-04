"""Builds src/WowLookup.Core/Data/Advice.tsv.gz: advice for quests, written by people, never by this tool.

Sources (each line keeps its source):
  ATT      All The Things' database (.contrib/.db in github.com/ATTWoWAddon/AllTheThings): the description notes on
           a quest and on its objectives and objects ("Talk to Eva until she offers the quest.").
  RestedXP RXPGuides (github.com/RestedXP/RXPGuides, and the Forever fork GiovaniMurakami/RXPGuides-Forever):
           the guide's warning lines (RXP_WARN) on steps about one quest only ("Kadrell patrols along the main
           Thelsamar road."). Route notes (skip, grind, hearth, next...) are left out: they're a guide's, not advice.
  DonData  github.com/WoW-Forever-Addons/dondata: hints written by hand for quests whose way is hard to see.
Notes that only make sense outside Forever (retail, Season of Discovery runes, patches) are left out.

Usage: python3 tools/build_advice.py <AllTheThings checkout> <RXPGuides-Forever checkout> <dondata checkout> <quest ids file>
The quest ids file lists the app's quests, one per line (advice for other quests is dropped).
Line: <quest id> TAB [{"t": text, "s": source}, ...]
"""
import sys, os, re, glob, json, gzip, collections, subprocess

att_root, rxp_root, don_root, ids_file = sys.argv[1:5]
quests = {int(l) for l in open(ids_file) if l.strip().isdigit()}
advice = collections.defaultdict(list)

def add(q, text, source):
    text = re.sub(r'\s+', ' ', text).strip()
    text = text.replace('[', '').replace(']', '')
    if len(text) < 12 or q not in quests:
        return
    if not text.endswith(('.', '!', '?', ')')):
        text += '.'
    text = text[0].upper() + text[1:]
    # Two wordings of one tip (guides repeat them across routes): keep the fuller one.
    words = set(re.findall(r'[a-z0-9]+', text.lower()))
    for a in advice[q]:
        other = set(re.findall(r'[a-z0-9]+', a['t'].lower()))
        if words and other and len(words & other) / len(words | other) >= 0.7:
            if len(text) > len(a['t']):
                a['t'], a['s'] = text, source
            return
    advice[q].append({'t': text, 's': source})

NOT_FOREVER = re.compile(r'Chromie|Zidormi|Cataclysm|timeline|level [7-9]\d|War Campaign|Renown|Covenant|repatch|Burning Crusade|'
                         r'\bTBC\b|Wrath|Legion|Shadowlands|Dragonflight|Pandaria|Draenor|garrison|Adventure Guide|Retail|Classic Era|'
                         r'Season of Discovery|\bSoD\b|Hardcore|Phase \d|Patch \d|\bpatch\b|removed|no longer|marked as completed|'
                         r'Unused duplicate|never implemented|unobtainable|Remix|Anniversary|\brune\b|engrave|incursion', re.I)

# --- All The Things: description = "..." in a q(id, {...}) block, outside nested quests and reward items.
def block_end(s, j):
    depth, instr = 1, None
    while j < len(s) and depth:
        c = s[j]
        if instr:
            if c == '\\':
                j += 2
                continue
            if c == instr:
                instr = None
        elif c in '"\'':
            instr = c
        elif s.startswith('--', j):
            k = s.find('\n', j)
            j = k if k > 0 else len(s)
            continue
        elif c == '{':
            depth += 1
        elif c == '}':
            depth -= 1
        j += 1
    return j
def att_files():
    out = subprocess.run(['git', '-C', att_root, 'ls-tree', '-r', '--name-only', 'HEAD'], capture_output=True, text=True).stdout.split('\n')
    for f in out:
        if re.match(r'\.contrib/\.db/(standard/0[12] - |forever/).*\.lua$', f):
            path = os.path.join(att_root, f)
            yield open(path, encoding='utf-8', errors='replace').read() if os.path.exists(path) else \
                subprocess.run(['git', '-C', att_root, 'show', 'HEAD:' + f], capture_output=True, text=True).stdout
for s in att_files():
    for m in re.finditer(r'\bq\((\d+),\s*\{', s):
        q = int(m.group(1))
        if q not in quests:
            continue
        body = s[m.end():block_end(s, m.end()) - 1]
        body = re.split(r'\bq\(\d+,\s*\{', body)[0]
        body = re.sub(r'\bi\(\d+,\s*\{[^{}]*\}\)', '', body)
        for dm in re.finditer(r'\bdescription\s*=\s*"((?:\\.|[^"\\])*)"', body):
            t = dm.group(1).replace('\\"', '"').replace('\\n', ' ').replace('\\\\', ' ')
            t = re.sub(r'\|c[0-9A-Fa-f]{8}|\|r', '', t)
            if not NOT_FOREVER.search(t):
                add(q, t, 'ATT')

# --- RestedXP: RXP_WARN lines on steps about exactly one quest.
ROUTE = re.compile(r"skip|don't have to|do not have to|en route|grind|\bstep\b|now do|guide|hearth|fly |flight|logout|log out|\bxp\b|"
                   r"experience|level up|click here|video|will receive|optional|later|abandon|follow-up|accept|turn ?in|deliver|keep |"
                   r"bank|vendor|sell|buy |save|ignore|unnecessary|for now|efficient|faster|recommend|route|teleport|portal|<<|"
                   r"second cast time|^kill |prioriti|remember|if possible|spam|try to|only if|in your way|while you|whilst|as you|"
                   r"on the way|first|next|then go|back to", re.I)
USEFUL = re.compile(r"careful|avoid|elite|spawn|patrol|cast|\bRP\b|wait|drop|stealth|flee|fear|poison|group|immune|loot|use |click|"
                    r"underwater|cave|hidden|inside|behind|minute|aggro|kite|escort|dies|need|requires|required|share|range|yard", re.I)
def rxp_clean(s):
    s = re.sub(r'\|T[^|]*\|t', '', s)
    s = re.sub(r'\|c(?:RXP_[A-Z]+_|[0-9a-fA-F]{8})', '', s).replace('|r', '')
    return s.strip().lstrip('>').strip()
for f in glob.glob(os.path.join(rxp_root, 'Guides', 'forever', '**', '*.lua'), recursive=True) + \
         glob.glob(os.path.join(rxp_root, 'Guides', 'Classic-*.lua')):
    for step in re.split(r'\nstep\b', open(f, encoding='utf-8', errors='replace').read()):
        qs = set(int(x) for x in re.findall(r'\.(?:accept|turnin|complete)\s+(\d+)', step))
        if len(qs) != 1:
            continue
        q = qs.pop()
        for line in step.split('\n'):
            if 'cRXP_WARN_' not in line or not line.strip().startswith('>>'):
                continue
            t = rxp_clean(line)
            if not ROUTE.search(t) and USEFUL.search(t) and not NOT_FOREVER.search(t):
                add(q, t, 'RestedXP')

# --- DonData's hand-written hints.
for q, t in re.findall(r'\[(\d+)\]=\{enUS="((?:\\.|[^"\\])*)"', open(os.path.join(don_root, 'Data', 'Quest_Hints.lua'), encoding='utf-8').read()):
    add(int(q), t.replace('\\"', '"'), 'DonData')

dest = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'src', 'WowLookup.Core', 'Data', 'Advice.tsv.gz')
with gzip.open(dest, 'wt', encoding='utf-8') as f:
    for q in sorted(advice):
        f.write('%d\t%s\n' % (q, json.dumps(advice[q], ensure_ascii=False, separators=(',', ':'))))
by = collections.Counter(a['s'] for v in advice.values() for a in v)
print('wrote', dest, len(advice), 'quests', dict(by))
