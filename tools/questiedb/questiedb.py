"""Build QuestieDB's merged Forever quest/npc/object/item rows (raw -> legacy -> delta-base -> traces -> authored)."""
import re, pickle, os, sys
sys.path.insert(0,'/home/claude/audit')
from luaparse import tokenize, P, Sym, as_list
R='/home/claude/ext/QuestieDB/'
def enum_block(path, start_pat):
    s=open(R+path).read(); i=s.index(start_pat); j=s.index('}',i)
    return dict((m.group(1),int(m.group(2))) for m in re.finditer(r'(\w+)\s*=\s*(-?\d+)',s[i:j]))
race={'NONE':0,'HUMAN':1,'ORC':2,'DWARF':4,'NIGHT_ELF':8,'UNDEAD':16,'TAUREN':32,'GNOME':64,'TROLL':128,'GOBLIN':256,'SKYBORNE_ALLIANCE':2**32,'SKYBORNE_HORDE':2**33}
race['ALL_ALLIANCE']=1+4+8+64+2**32; race['ALL_HORDE']=2+16+32+128+2**33
cls=enum_block('src/corrections/enum/expansions.lua','classKeys = {')
zones=dict((m.group(1),int(m.group(2))) for m in re.finditer(r'^\s+([A-Z][A-Z0-9_]*)\s*=\s*(-?\d+)',open(R+'src/corrections/enum/zones.lua').read(),re.M))
sortk=enum_block('src/corrections/enum/quests.lua','constants.sortKeys = {')
def keys_of(datafile, var):
    s=open(R+datafile).read(); i=s.index(var+' = {'); j=s.index('\n}',i)
    return dict((m.group(1),int(m.group(2))) for m in re.finditer(r"^\s*\['(\w+)'\]\s*=\s*(\d+)",s[i:j],re.M))
KIND={'Quest':('data/Forever/foreverQuestDB.lua','questKeys','questData'),'Npc':('data/Forever/foreverNpcDB.lua','npcKeys','npcData'),
      'Object':('data/Forever/foreverObjectDB.lua','objectKeys','objectData'),'Item':('data/Forever/foreverItemDB.lua','itemKeys','itemData')}
def syms_for(kind):
    keys=keys_of(KIND[kind][0],'QuestieDB.'+KIND[kind][1])
    s={}
    for alias in ['questKeys','npcKeys','objectKeys','itemKeys','keys']:
        pass
    for kk,(f,var,_) in KIND.items():
        kv=keys_of(f,'QuestieDB.'+var)
        for n,v in kv.items():
            for pre in (var,'QuestieDB.'+var):
                s[pre+'.'+n]=v; s[pre+'.'+n+'_add']=v+1000; s[pre+'.'+n+'_remove']=v-1000
    for n,v in keys.items():
        s['keys.'+n]=v; s['keys.'+n+'_add']=v+1000; s['keys.'+n+'_remove']=v-1000
    for pre in ('raceIDs','raceKeys','QuestieDB.raceKeys'):
        for n,v in race.items(): s[pre+'.'+n]=v
    for pre in ('classIDs','classKeys','QuestieDB.classKeys'):
        for n,v in cls.items(): s[pre+'.'+n]=v
    for pre in ('zoneIDs','ZoneDB.zoneIDs'):
        for n,v in zones.items(): s[pre+'.'+n]=v
    for pre in ('sortKeys','QuestieDB.sortKeys'):
        for n,v in sortk.items(): s[pre+'.'+n]=-abs(v) if v else 0
    return keys,s
def parse_return_tables(path, syms, only_load=True):
    src=open(path,encoding='utf-8').read(); out=[]
    for m in re.finditer(r'function\s+\w+[:.](\w+)\s*\(', src):
        fn=m.group(1)
        if only_load and fn!='Load': continue
        k=src.find('return {', m.end())
        nxt=re.search(r'\nfunction\s', src[m.end():])
        if k<0 or (nxt and k>m.end()+nxt.start()): continue
        toks=tokenize(src,k+len('return '),)
        p=P(toks,syms); p.expect('{'); out.append(p.table())
    return out
def norm(v):
    if isinstance(v,dict) and v and all(isinstance(k,int) for k in v):
        return [norm(x) for x in as_list(v)]
    if isinstance(v,dict): return {k:norm(x) for k,x in v.items()}
    return v
def deep_add(base, add):
    if base is None: return add
    if isinstance(base,list) and isinstance(add,list):
        b=list(base)
        if all(not isinstance(x,list) for x in add if x is not None) and all(not isinstance(x,list) for x in b if x is not None):
            for x in add:
                if x is not None and x not in b: b.append(x)
            return b
        for i,x in enumerate(add):
            if x is None: continue
            while len(b)<=i: b.append(None)
            b[i]=deep_add(b[i],x)
        return b
    return add
def deep_remove(base, rem):
    if base is None: return None
    if isinstance(base,list) and isinstance(rem,list):
        b=list(base)
        if all(not isinstance(x,list) for x in rem if x is not None):
            return [x for x in b if x not in rem]
        for i,x in enumerate(rem):
            if x is None or i>=len(b): continue
            b[i]=deep_remove(b[i],x)
        return b
    return None
def apply(rows, corr, prov=None, tag=None):
    for cid,fields in corr.items():
        if not isinstance(fields,dict): continue
        row=rows.setdefault(cid,{})
        for k,v in fields.items():
            if not isinstance(k,int): continue
            v=norm(v)
            if k>=1000: row[k-1000]=deep_add(row.get(k-1000),v); f=k-1000
            elif k<=0: row[k+1000]=deep_remove(row.get(k+1000),v); f=k+1000
            else: row[k]=None if v==[] or v=={} else v; f=k
            if prov is not None and tag: prov.setdefault(cid,{})[f]=tag
def build(kind):
    keys,syms=syms_for(kind)
    f,var,datavar=KIND[kind]
    src=open(R+f,encoding='utf-8').read()
    i=src.index('QuestieDB.%s = [[return {'%datavar)+len('QuestieDB.%s = [[return '%datavar)
    toks=tokenize(src,i,src.index(']]',i) if False else None) if False else None
    j=src.index('\n}]]',i)+2
    p=P(tokenize(src,i,j),syms); p.expect('{'); base=p.table()
    rows={k:{n+1:norm(x) for n,x in enumerate(as_list(v)) if x is not None} for k,v in base.items()}
    C=R+'src/corrections/Forever/'
    layers={'Quest':['legacy/classicQuestFixes.lua','legacy/classicQuestReputationFixes.lua','generated/foreverBaseQuest.lua','traces/foreverQuestTraces.lua','traces/foreverQuestRelationTraces.lua','foreverQuestFixes.lua'],
            'Npc':['legacy/classicNPCFixes.lua','generated/foreverBaseNpc.lua','traces/foreverNpcTraces.lua','foreverNPCFixes.lua'],
            'Object':['legacy/classicObjectFixes.lua','generated/foreverBaseObject.lua','traces/foreverObjectTraces.lua','foreverObjectFixes.lua'],
            'Item':['legacy/classicItemFixes.lua','generated/foreverBaseItem.lua','traces/foreverItemTraces.lua','foreverItemFixes.lua']}[kind]
    prov={}
    for L in layers:
        try:
            tag=None if L.startswith('legacy') else L.split('/')[0].replace('.lua','')
            for t in parse_return_tables(C+L,syms): apply(rows,t,prov,tag)
            print(kind,L,'ok',file=sys.stderr)
        except Exception as e: print(kind,L,'FAILED',e,file=sys.stderr)
    names={v:k for k,v in keys.items()}
    out={cid:{names.get(k,k):v for k,v in r.items()} for cid,r in rows.items()}
    for cid,p in prov.items():
        if cid in out: out[cid]['_forever']={names.get(k,k):t for k,t in p.items()}
    return out
if __name__=='__main__':
    out={}
    for k in sys.argv[1:]: out[k]=build(k); print(k,len(out[k]))
    pickle.dump(out,open('/home/claude/audit/questiedb_%s.pkl'%'_'.join(sys.argv[1:]),'wb'))
