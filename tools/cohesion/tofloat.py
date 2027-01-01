import re,sys
# Converts a C# source file from double to Float: types, literals, Math.PI, casts. Strings and comments are left alone.
def convert(src):
    out=[]; i=0; n=len(src)
    tok=re.compile(r'''(//[^\n]*|/\*.*?\*/|@"(?:[^"]|"")*"|\$?"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])+')''',re.S)
    pos=0
    for m in tok.finditer(src):
        out.append(code(src[pos:m.start()])); out.append(m.group(0)); pos=m.end()
    out.append(code(src[pos:]))
    return ''.join(out)
num=re.compile(r'(?<![\w.])(\d+\.\d*(?:[eE][+-]?\d+)?|\.\d+(?:[eE][+-]?\d+)?|\d+[eE][+-]?\d+)(?![\w.])')
def code(s):
    s=num.sub(lambda m: m.group(1)+('0' if m.group(1).endswith('.') else '')+'f',s)
    s=re.sub(r'\b2(?:\.0f?)? \* Math\.PI\b','2 * Pi',s)
    s=re.sub(r'\bMath\.PI\b','Pi',s)
    s=re.sub(r'\bVector3<double>','Vector3f',s)
    s=re.sub(r'\bdouble\.(IsNaN|IsInfinity|IsFinite|MaxValue|MinValue|PositiveInfinity|NegativeInfinity|Epsilon|NaN)\b',r'Float.\1',s)
    s=re.sub(r'\bdouble\b','Float',s)
    s=re.sub(r'\bDouble\.(IsNaN|IsInfinity|IsFinite|MaxValue|MinValue|PositiveInfinity|NegativeInfinity|NaN)\b',r'Float.\1',s)
    return s
for f in sys.argv[1:]:
    raw=open(f,'rb').read().decode('utf-8')
    open(f,'wb').write(convert(raw).encode('utf-8'))
