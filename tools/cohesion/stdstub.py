import re, sys, os
MAP = {'Max':'max','Min':'min','Abs':'abs','Sqrt':'sqrt','Cbrt':'cbrt','Pow':'pow','Exp':'exp','Log':'log','Log2':'log2','Log10':'log10',
       'Sin':'sin','Cos':'cos','Tan':'tan','Asin':'asin','Acos':'acos','Atan':'atan','Atan2':'atan2','Sinh':'sinh','Cosh':'cosh','Tanh':'tanh',
       'Asinh':'asinh','Acosh':'acosh','Atanh':'atanh','Floor':'floor','Ceiling':'ceil','Truncate':'trunc','CopySign':'copysign',
       'FusedMultiplyAdd':'fma','Clamp':'clamp','IEEERemainder':'remainder'}
pat = re.compile(r'(?<![\w.])(?:System\.)?(Math|MathF)\.(' + '|'.join(sorted(MAP, key=len, reverse=True)) + r')\(')
def top_level_commas(s, i):
    depth = 1; n = 0
    while i < len(s) and depth > 0:
        c = s[i]
        if c in '([{': depth += 1
        elif c in ')]}': depth -= 1
        elif c == ',' and depth == 1: n += 1
        i += 1
    return n
total = 0
for root, dirs, files in os.walk(sys.argv[1]):
    for f in files:
        if not f.endswith('.cs') or f in ('std.cs', 'pstd.cs'):
            continue
        p = os.path.join(root, f)
        raw = open(p, 'rb').read()
        s = raw.decode('utf-8')
        out = []; last = 0; n = 0
        for m in pat.finditer(s):
            name = m.group(2)
            if name == 'Log' and top_level_commas(s, m.end()) == 1:
                continue        # Math.Log(x, base): no such std::log
            out.append(s[last:m.start()]); out.append('std.' + MAP[name] + '('); last = m.end(); n += 1
        if n:
            out.append(s[last:])
            open(p, 'wb').write(''.join(out).encode('utf-8'))
            total += n
print(total)
