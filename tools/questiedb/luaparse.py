"""Read Lua data tables (QuestieDB files) as data, without running any Lua."""
import re
class Sym(str): pass
TOK = re.compile(r'''
 (?P<ws>\s+|--\[(?P<eq>=*)\[.*?\](?P=eq)\]|--[^\n]*)
|(?P<lstr>\[(?P<eq2>=*)\[.*?\](?P=eq2)\])
|(?P<str>"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*')
|(?P<num>0x[0-9a-fA-F]+|\d+\.?\d*(?:[eE][-+]?\d+)?|\.\d+)
|(?P<name>[A-Za-z_][A-Za-z0-9_]*)
|(?P<op>\.\.|==|~=|<=|>=|[{}\[\]=,;+\-*/().:<>#%^])
''', re.S | re.X)
ESC = {'n':'\n','t':'\t','r':'\r','\\':'\\','"':'"',"'":"'",'\n':'\n','a':'\a','b':'\b','f':'\f','v':'\v'}
def unq(s):
    body=s[1:-1]; out=[]; i=0
    while i<len(body):
        c=body[i]
        if c=='\\' and i+1<len(body):
            n=body[i+1]
            if n.isdigit():
                m=re.match(r'\d{1,3}',body[i+1:]); out.append(chr(int(m.group()))); i+=1+len(m.group()); continue
            out.append(ESC.get(n,n)); i+=2; continue
        out.append(c); i+=1
    return ''.join(out)
def tokenize(src, pos=0, end=None):
    end = len(src) if end is None else end
    toks=[]
    while pos<end:
        m=TOK.match(src,pos)
        if not m: raise ValueError('bad char %r at %d: %r'%(src[pos],pos,src[pos:pos+40]))
        pos=m.end(); k=m.lastgroup
        if k=='ws' or m.group('ws'): continue
        if m.group('lstr') is not None:
            s=m.group('lstr'); n=len(m.group('eq2')); body=s[2+n:-2-n]
            if body.startswith('\n'): body=body[1:]
            toks.append(('str',body)); continue
        if m.group('str') is not None: toks.append(('str',unq(m.group('str')))); continue
        if m.group('num') is not None:
            t=m.group('num'); toks.append(('num', int(t,16) if t.startswith('0x') else (float(t) if any(c in t for c in '.eE') else int(t)))); continue
        if m.group('name') is not None: toks.append(('name',m.group('name'))); continue
        toks.append(('op',m.group('op')))
    return toks
class P:
    def __init__(s, toks, syms): s.t=toks; s.i=0; s.syms=syms
    def peek(s,o=0): return s.t[s.i+o] if s.i+o<len(s.t) else ('eof',None)
    def next(s): x=s.peek(); s.i+=1; return x
    def expect(s,v):
        x=s.next()
        if x[1]!=v: raise ValueError('expected %r got %r at tok %d'%(v,x,s.i))
    def expr(s):
        v=s.unary()
        while s.peek()==('op','+') or s.peek()==('op','-') or s.peek()==('op','..'):
            op=s.next()[1]; r=s.unary()
            if op=='..': v=('' if v is None else str(v))+('' if r is None else str(r)); continue
            if isinstance(v,(int,float)) and isinstance(r,(int,float)): v = v+r if op=='+' else v-r
            else: v=Sym('%s%s%s'%(v,op,r))
        return v
    def unary(s):
        if s.peek()==('op','-'): s.next(); v=s.unary(); return -v if isinstance(v,(int,float)) else Sym('-%s'%v)
        if s.peek()==('name','not'): s.next(); s.unary(); return Sym('not')
        return s.atom()
    def atom(s):
        k,v=s.next()
        if k=='num' or k=='str': return v
        if k=='op' and v=='{': return s.table()
        if k=='op' and v=='(':
            x=s.expr(); s.expect(')'); return x
        if k=='name':
            if v=='nil': return None
            if v=='true': return True
            if v=='false': return False
            name=v
            while True:
                if s.peek()==('op','.'): s.next(); name+='.'+s.next()[1]
                elif s.peek()==('op',':'): s.next(); name+=':'+s.next()[1]
                elif s.peek()==('op','['):
                    s.next(); k2=s.expr(); s.expect(']'); name+='[%s]'%k2
                elif s.peek()==('op','('):
                    s.next(); args=[]
                    while s.peek()!=('op',')'):
                        args.append(s.expr())
                        if s.peek()==('op',','): s.next()
                    s.next()
                    return args[0] if len(args)==1 and isinstance(args[0],str) and not isinstance(args[0],Sym) else Sym(name+'()')
                elif s.peek()[0]=='str' and name in ('l10n',): return s.next()[1]
                else: break
            return s.syms.get(name, Sym(name))
        raise ValueError('unexpected %r at tok %d'%((k,v),s.i))
    def table(s):
        out={}; n=0
        while True:
            if s.peek()==('op','}'): s.next(); return out
            if s.peek()==('op','['):
                s.next(); k=s.expr(); s.expect(']'); s.expect('='); out[k]=s.expr()
            elif s.peek()[0]=='name' and s.peek(1)==('op','='):
                k=s.next()[1]; s.next(); out[k]=s.expr()
            else:
                n+=1; val=s.expr()
                if val is not None: out[n]=val
            if s.peek()[1] in (',',';'): s.next()
def parse_table_at(src, brace_pos, syms):
    """Parse the table whose '{' is at brace_pos; returns (value, end_pos_in_tokens)."""
    # tokenize from the brace to a matching close using a quick scan
    toks=tokenize(src, brace_pos)
    p=P(toks,syms); p.expect('{'); return p.table()
def as_list(t):
    """Positional table dict -> list with None holes."""
    if not isinstance(t,dict): return t
    if not t: return []
    if all(isinstance(k,int) for k in t):
        m=max(t); return [t.get(i) for i in range(1,m+1)]
    return t
