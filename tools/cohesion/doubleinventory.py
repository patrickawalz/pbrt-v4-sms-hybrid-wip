import re,sys,os
magi='/home/claude/pbrt-v4-sms-hybrid-wip/src/pbrt/'; ref='/home/claude/pbrt-v4-ref/src/pbrt/'
files=sys.argv[1:]
sig=re.compile(r'^\s{4,12}(?:\[[^\]]*\]\s*)*(?:public|private|protected|internal|static)[\w\s<>\[\],\*\.\?]*?\s+(~?\w+)\s*(?:<[^>]*>)?\s*\(')
cls=re.compile(r'^\s*(?:public|internal|private)?[\w\s]*\b(?:class|struct)\s+(\w+)')
for f in files:
    src=open(magi+f+'.cs',encoding='utf-8-sig').read().split('\n')
    refsrc=''
    for ext in ('.h','.cpp'):
        if os.path.exists(ref+f+ext): refsrc+=open(ref+f+ext,encoding='utf-8',errors='replace').read()
    cur='(top)'; curcls=''; counts={}; order=[]; notin={}
    pending_not=False
    for i,l in enumerate(src):
        m=cls.match(l)
        if m and ('class ' in l or 'struct ' in l) and l.startswith('    ') and not l.startswith('        '):
            curcls=m.group(1)
        m=sig.match(l)
        if m and not l.strip().startswith('//') and m.group(1) not in ('if','for','while','switch','return','new','foreach','using','lock','catch'):
            cur=curcls+'.'+m.group(1)
            # comment block above mentions not in pbrt?
            j=i-1; txt=''
            while j>=0 and (src[j].strip().startswith('//') or src[j].strip().startswith('[')): txt+=src[j]; j-=1
            notin[cur]=notin.get(cur,False) or ('not in pbrt' in txt)
        n=len(re.findall(r'\bdouble\b',l.split('//')[0]))
        if n:
            if cur not in counts: counts[cur]=0; order.append(cur)
            counts[cur]+=n
    print('==',f)
    for k in order:
        name=k.split('.')[-1]; c=k.split('.')[0]
        inref=len(re.findall(r'\b'+re.escape(name)+r'\s*\(',refsrc))>0
        clsref=len(re.findall(r'\b'+re.escape(c)+r'\b',refsrc))>0 if c else False
        print('  %-52s %3d  %s%s%s'%(k[:52],counts[k],'pbrt-fn ' if inref else 'no-fn   ','pbrt-cls ' if clsref else 'no-cls   ','NOTE' if notin.get(k) else ''))
