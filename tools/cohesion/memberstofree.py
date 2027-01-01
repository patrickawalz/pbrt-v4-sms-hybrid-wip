import re,sys,collections
errs=collections.defaultdict(list)
import json
names=json.loads(sys.argv[3])
for l in open(sys.argv[1]):
    m=re.match(r"(.+?)\((\d+),(\d+)\): error CS1061: 'Vector3<double>' does not contain a definition for '(\w+)'",l)
    if m and m.group(4) in names: errs[m.group(1)].append((int(m.group(2)),int(m.group(3)),m.group(4)))
root=sys.argv[2]
def ident(c): return c.isalnum() or c=='_'
def match_back(s,i,open_c,close_c):
    depth=0
    while True:
        i-=1
        if s[i]==close_c: depth+=1
        elif s[i]==open_c:
            if depth==0: return i
            depth-=1
def receiver_start(s,k):
    i=k
    while True:
        while s[i-1].isspace(): i-=1
        c=s[i-1]
        if c in ')]':
            i=match_back(s,i-1,'(' if c==')' else '[',c)
            j=i
            while s[j-1]==' ': j-=1
            p=s[j-1]
            if p=='>' and c==')' and j==i and s[j-2]!='=':
                i=match_back(s,j-1,'<','>')
                continue_ident=True
            elif ident(p) or p in ')]':
                if ident(p):
                    # a keyword such as return/in/= ( ... ) is not a call
                    e=j; b=e
                    while ident(s[b-1]): b-=1
                    if s[b:e] in ('return','in','is','as','case','throw','else','await','out','ref','new','if','while','for','foreach','switch','lock','using','when','and','or','not','yield'): return i
                i=j
                continue
            else:
                return i
        if ident(s[i-1]):
            while ident(s[i-1]): i-=1
            j=i
            while s[j-1].isspace(): j-=1
            if s[j-1]=='.' and s[j-2]!='.':
                i=j-1
                continue
            if s[j-3:j]=='new' and not ident(s[j-4]) and j!=i: return j-3
            return i
        raise Exception('receiver at %d: %r' % (k,s[k-40:k+10]))
total=0
for f,sites in errs.items():
    raw=open(root+'/'+f,'rb').read().decode('utf-8')
    bom=raw.startswith('\ufeff')
    lines=raw.split('\n'); starts=[0]
    for l in lines: starts.append(starts[-1]+len(l)+1)
    offs=sorted(set((starts[ln-1]+col-1,name) for ln,col,name in sites))
    s=raw; shift=0
    o0,n0=offs[0]
    if not any(s[o0+d:o0+d+len(n0)]==n0 and s[o0+d-1]=='.' for d in (0,-1,1,-2,2)):
        print('done before', f); continue
    for off,name in offs:
        o=off+shift
        if s[o:o+len(name)]!=name:
            # the column of a line with a BOM or tabs
            for d in (-1,1,-2,2):
                if s[o+d:o+d+len(name)]==name: o+=d; break
            else: raise Exception('%s %d %r'%(f,off,s[o-10:o+20]))
        k=o-1
        while s[k].isspace(): k-=1
        assert s[k]=='.',(f,s[o-20:o+20])
        e=o+len(name)
        m=re.match(r'\s*\(',s[e:]); assert m,(f,s[o-20:o+30])
        a0=e+m.end(); depth=0; a1=a0
        while True:
            ch=s[a1]
            if ch=='(': depth+=1
            elif ch==')':
                if depth==0: break
                depth-=1
            a1+=1
        args=s[a0:a1].strip(); e=a1+1
        st=receiver_start(s,k)
        rec=s[st:k].strip(); rec0=rec
        if rec.startswith('(') and rec.endswith(')'):
            depth=0; outer=True
            for idx,ch in enumerate(rec):
                if ch=='(': depth+=1
                elif ch==')':
                    depth-=1
                    if depth==0 and idx!=len(rec)-1: outer=False; break
            if outer: rec=rec[1:-1].strip()
        if names[name].startswith('('):
            new=names[name]+rec0
        else:
            new=names[name]+'('+rec+(', '+args if args else '')+')'
        s=s[:st]+new+s[e:]
        shift+=len(new)-(e-st); total+=1
    open(root+'/'+f,'wb').write(s.encode('utf-8'))
print(total)
