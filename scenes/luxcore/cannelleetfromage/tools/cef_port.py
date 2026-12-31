#!/usr/bin/env python3
# LuxCore "Cannelle et Fromage" (Charles Nandeya Ehouman / Sharlybg, LuxCoreTestScenes, Apache 2.0) to pbrt-v4 (Magi).
# The numbers come from scene.scn and render.cfg. The glass and the liquids that overlap it are cut once (cef_cut.py): LuxCore resolves that at render time
# with volume priorities.
# usage: cef_port.py <LuxCoreScene folder> <cut meshes folder> <out folder>   (environment: SPP, W, H, ISO)
import sys, os, re, math, shutil, collections
import numpy
import cv2
src, cutdir, out = sys.argv[1], sys.argv[2], sys.argv[3]
os.makedirs(out, exist_ok=True)

props = collections.defaultdict(lambda: collections.defaultdict(dict))
cam = {}
for line in open(src + '/scene.scn'):
    line = line.strip()
    if not line or line.startswith('#'):
        continue
    k, v = line.split(' = ', 1)
    parts = k.split('.')
    v = v.strip()
    if v.startswith('"'):
        v = v.strip('"')
    if parts[1] == 'camera':
        cam['.'.join(parts[2:])] = v
    elif parts[1] in ('textures', 'materials', 'objects', 'lights', 'volumes'):
        props[parts[1]][parts[2]]['.'.join(parts[3:])] = v
T, M, O, L, V = props['textures'], props['materials'], props['objects'], props['lights'], props['volumes']
cfg = {}
for line in open(src + '/render.cfg'):
    if '=' in line and not line.startswith('#'):
        a, b = line.split('=', 1)
        cfg[a.strip()] = b.strip().strip('"')
notes = collections.Counter()


def nums(s):
    return [float(x) for x in s.split()]


def f6(x):
    return '%.6g' % x


def rgb(v):
    return '[' + ' '.join(f6(x) for x in v) + ']'


def mean(v):
    return sum(v) / len(v)


def clamp01(v):
    return [min(max(x, 0.0), 1.0) for x in v]


def short(name):
    return re.sub(r'[^A-Za-z0-9_]', '_', name)


FILES = set()          # files of the scene folder that the pbrt files use
lines_tex = []
declared = {}


# ---- textures -------------------------------------------------------------------------------------------------------------------------
def uvmap(t):
    # LuxCore: the image from the top, v' = sv v + dv; pbrt flips v itself: Sv = -sv, Dv = 1 - dv
    su, sv = nums(t.get('mapping.uvscale', '1 -1'))
    du, dv = nums(t.get('mapping.uvdelta', '0 1'))
    a, b, c, d = su, -sv, du, 1 - dv
    if abs(a - 1) < 1e-6 and abs(b - 1) < 1e-6 and abs(c) < 1e-6 and abs(d) < 1e-6:
        return ''
    return ' "float uscale" %s "float vscale" %s "float udelta" %s "float vdelta" %s' % (f6(a), f6(b), f6(c), f6(d))


def is_const(x):
    return x not in T


def const_value(x):
    v = nums(x)
    return v if len(v) == 3 else v * 3


def image_texture(tname, kind):
    key = (tname, kind)
    if key in declared:
        return declared[key]
    t = T[tname]
    n = 'img_%s_%s' % (short(tname), kind[0])
    FILES.add(t['file'])
    lines_tex.append('Texture "%s" "%s" "imagemap" "string filename" "%s" "string encoding" "linear" "float scale" %s%s' % (n, kind, t['file'], f6(float(t.get('gain', 1))), uvmap(t)))
    declared[key] = n
    return n


def bake_hsv(tname):
    # hsv of Blender: hue (0.5 is no shift), saturation, value; baked into a copy of the image, the value travels as the scale of the image map
    t = T[tname]
    base = T[t['texture']]
    hue, sat, val = float(t['hue']), float(t['saturation']), float(t['value'])
    im = cv2.imread(src + '/' + base['file'], cv2.IMREAD_COLOR)
    a = im.astype(numpy.float32) / 255.0
    h = cv2.cvtColor(a, cv2.COLOR_BGR2HSV)
    h[..., 0] = (h[..., 0] + (hue - 0.5) * 360.0) % 360.0
    h[..., 1] = numpy.clip(h[..., 1] * sat, 0, 1)
    b = cv2.cvtColor(h, cv2.COLOR_HSV2BGR)
    fname = 'hsv_%s.png' % short(tname)
    cv2.imwrite(out + '/' + fname, (numpy.clip(b, 0, 1) * 255 + 0.5).astype(numpy.uint8), [cv2.IMWRITE_PNG_COMPRESSION, 1])
    n = 'hsv_' + short(tname)
    FILES.add(fname)
    lines_tex.append('Texture "%s" "spectrum" "imagemap" "string filename" "%s" "string encoding" "linear" "float scale" %s%s' % (n, fname, f6(val), uvmap(base)))
    return n


def bake_normalmap(tname, fname):
    # the normalmap texture of LuxCore with a scale: the xy of the tangent space normal times the scale (then normalised), as the image
    t = T[tname]
    scale = float(t['scale'])
    imf = T[t['texture']]['file']
    if abs(scale - 1) < 1e-6:
        FILES.add(imf)
        return imf
    im = cv2.imread(src + '/' + imf, cv2.IMREAD_COLOR)
    a = im[..., ::-1].astype(numpy.float32) / 255.0 * 2 - 1
    a[..., 0] *= scale
    a[..., 1] *= scale
    a /= numpy.maximum(numpy.linalg.norm(a, axis=2, keepdims=True), 1e-6)
    b = ((a * 0.5 + 0.5) * 255 + 0.5).astype(numpy.uint8)[..., ::-1]
    cv2.imwrite(out + '/' + fname, b, [cv2.IMWRITE_PNG_COMPRESSION, 1])
    FILES.add(fname)
    return fname


def luxcore_band_stops(stops, interpolation):
    # LuxCore's band (slg/textures/band.cpp) does not sort its stops. With the stops in the order they were written the lookup is: the amount below the
    # first listed offset gives the first listed value, and any other amount that is at or above the last listed offset gives the last listed value.
    # Two stops written backwards (offset0 above offset1) are therefore a hard step at offset0, the first listed value below it, whatever the interpolation.
    if all(stops[k][0] <= stops[k + 1][0] for k in range(len(stops) - 1)):
        return stops, interpolation
    assert len(stops) == 2, 'a band with unsorted stops other than two'
    return [(0.0, stops[0][1]), (stops[0][0], stops[1][1])], 'none'



def float_texture(x):
    # a LuxCore texture (or constant) as a pbrt float: ('const', v) or ('tex', name)
    if is_const(x):
        return 'const', mean(nums(x))
    if ('f', x) in declared:
        return 'tex', declared[('f', x)]
    t = T[x]
    ty = t['type']
    if ty == 'imagemap':
        n = image_texture(x, 'float')
    elif ty == 'band':
        a = float_texture(t['amount'])
        assert a[0] == 'tex', 'constant band'
        n = 'band_' + short(x)
        stops = []
        k = 0
        while ('offset%d' % k) in t:
            stops.append((float(t['offset%d' % k]), nums(t['value%d' % k])))
            k += 1
        stops, interpolation = luxcore_band_stops(stops, t.get('interpolation', 'linear'))
        s = 'Texture "%s" "float" "band" "texture amount" "%s" "string interpolation" "%s"' % (n, a[1], interpolation)
        for k, (off, val) in enumerate(stops):
            s += ' "float offset%d" %s "rgb value%d" %s' % (k, f6(off), k, rgb(val))
        lines_tex.append(s)
    elif ty == 'scale':
        a, b = float_texture(t['texture1']), float_texture(t['texture2'])
        if a[0] == 'const' and b[0] == 'const':
            return 'const', a[1] * b[1]
        if a[0] == 'tex' and b[0] == 'const':
            n = 'scale_' + short(x)
            lines_tex.append('Texture "%s" "float" "scale" "texture tex" "%s" "float scale" %s' % (n, a[1], f6(b[1])))
        elif a[0] == 'const' and b[0] == 'tex':
            n = 'scale_' + short(x)
            lines_tex.append('Texture "%s" "float" "scale" "texture tex" "%s" "float scale" %s' % (n, b[1], f6(a[1])))
        else:
            n = 'scale_' + short(x)
            lines_tex.append('Texture "%s" "float" "scale" "texture tex" "%s" "texture scale" "%s"' % (n, a[1], b[1]))
    elif ty == 'clamp':
        a = float_texture(t['texture'])
        if a[0] == 'const':
            return 'const', min(max(a[1], float(t['min'])), float(t['max']))
        n = 'clamp_' + short(x)
        lines_tex.append('Texture "%s" "float" "clamp" "texture texture" "%s" "float min" %s "float max" %s' % (n, a[1], t['min'], t['max']))
    elif ty == 'hitpointalpha':
        # the alpha of the vertices of one mesh: baked per object (alpha_texture), filled in by the object
        return 'vertexalpha', None
    else:
        raise KeyError('float texture ' + ty)
    declared[('f', x)] = n
    return 'tex', n


def spectrum_texture(x):
    # a LuxCore colour texture (or constant) as a pbrt spectrum: ('const', [r g b]) or ('tex', name)
    if is_const(x):
        return 'const', const_value(x)
    key = ('s', x)
    if key in declared:
        return 'tex', declared[key]
    t = T[x]
    ty = t['type']
    if ty == 'imagemap':
        n = image_texture(x, 'spectrum')
    elif ty == 'hsv':
        n = bake_hsv(x)
    elif ty == 'fresnelcolor':
        return spectrum_texture(t['kr'])
    elif ty == 'band':
        # a colour band: the stops are colours, as in the float band
        amt = float_texture(t['amount'])
        assert amt[0] == 'tex', 'constant band'
        n = 'sband_' + short(x)
        stops = []
        k = 0
        while ('offset%d' % k) in t:
            stops.append((float(t['offset%d' % k]), nums(t['value%d' % k])))
            k += 1
        stops, interpolation = luxcore_band_stops(stops, t.get('interpolation', 'linear'))
        line = 'Texture "%s" "spectrum" "band" "texture amount" "%s" "string interpolation" "%s"' % (n, amt[1], interpolation)
        for k, (off, val) in enumerate(stops):
            line += ' "float offset%d" %s "rgb value%d" %s' % (k, f6(off), k, rgb(val))
        lines_tex.append(line)
    elif ty == 'mix':
        a, b = spectrum_texture(t['texture1']), spectrum_texture(t['texture2'])
        amt = float_texture(t['amount'])
        n = 'mix_' + short(x)
        p1 = '"rgb tex1" %s' % rgb(a[1]) if a[0] == 'const' else '"texture tex1" "%s"' % a[1]
        p2 = '"rgb tex2" %s' % rgb(b[1]) if b[0] == 'const' else '"texture tex2" "%s"' % b[1]
        pa = '"float amount" %s' % f6(amt[1]) if amt[0] == 'const' else '"texture amount" "%s"' % amt[1]
        lines_tex.append('Texture "%s" "spectrum" "mix" %s %s %s' % (n, p1, p2, pa))
    elif ty == 'scale':
        a, b = spectrum_texture(t['texture1']), float_texture(t['texture2'])
        assert a[0] == 'tex' and b[0] == 'const'
        n = 'scale_' + short(x)
        lines_tex.append('Texture "%s" "spectrum" "scale" "texture tex" "%s" "float scale" %s' % (n, a[1], f6(b[1])))
    else:
        raise KeyError('spectrum texture ' + ty)
    declared[key] = n
    return 'tex', n


def sp(param, x, clamp=False):
    r = spectrum_texture(x)
    if r[0] == 'const':
        return '"rgb %s" %s' % (param, rgb(clamp01(r[1]) if clamp else r[1]))
    return '"texture %s" "%s"' % (param, r[1])


def fl(param, x):
    r = float_texture(x)
    assert r[0] != 'vertexalpha'
    if r[0] == 'const':
        return '"float %s" %s' % (param, f6(r[1]))
    return '"texture %s" "%s"' % (param, r[1])


# ---- vertex alpha (hitpointalpha) ------------------------------------------------------------------------------------------------------
# pbrt has no per vertex attribute textures, and the (s, t) of these meshes are tiled, so the mix amount that LuxCore takes from the alpha of the vertices
# is resolved per triangle: the amount at the three vertices, averaged, in sixteenths; the triangles of one amount form one shape.
def readply(name):
    b = open(os.path.join(src, name), 'rb').read()
    h = b[:b.index(b'end_header') + 11]
    t = h.decode().split('\n')
    nv = int([l for l in t if l.startswith('element vertex')][0].split()[2])
    nf = int([l for l in t if l.startswith('element face')][0].split()[2])
    pr = [l.split()[2] for l in t if l.startswith('property float')]
    off = len(h)
    v = numpy.frombuffer(b, dtype='<f4', count=nv * len(pr), offset=off).reshape(nv, len(pr))
    off += nv * len(pr) * 4
    fa = numpy.frombuffer(b, dtype=numpy.dtype([('n', 'u1'), ('i', '<u4', 3)]), count=nf, offset=off)
    return pr, v, fa['i'].astype(numpy.int64)


def write_subset(path, v, tris):
    used, inv = numpy.unique(tris.reshape(-1), return_inverse=True)
    vv = v[used][:, :8]
    with open(path, 'wb') as f:
        f.write(('ply\nformat binary_little_endian 1.0\nelement vertex %d\nproperty float x\nproperty float y\nproperty float z\nproperty float nx\nproperty float ny\nproperty float nz\nproperty float s\nproperty float t\nelement face %d\nproperty list uchar uint vertex_indices\nend_header\n' % (len(vv), len(tris))).encode())
        f.write(vv.astype('<f4').tobytes())
        fa = numpy.zeros(len(tris), dtype=numpy.dtype([('n', 'u1'), ('i', '<u4', 3)]))
        fa['n'] = 3
        fa['i'] = inv.reshape(-1, 3)
        f.write(fa.tobytes())


def _uses_vertex_alpha(x):
    if x not in T:
        return False
    t = T[x]
    if t['type'] == 'hitpointalpha':
        return True
    return any(_uses_vertex_alpha(t[k]) for k in ('texture', 'texture1', 'texture2', 'amount') if k in t)


def eval_alpha_chain(x, alpha):
    # the scale / clamp chain of LuxCore on the alpha of the vertices
    t = T[x]
    if t['type'] == 'hitpointalpha':
        return alpha
    if t['type'] == 'clamp':
        return numpy.clip(eval_alpha_chain(t['texture'], alpha), float(t['min']), float(t['max']))
    if t['type'] == 'scale':
        return eval_alpha_chain(t['texture1'], alpha) * float(t['texture2'])
    raise KeyError(t['type'])


# ---- volumes --------------------------------------------------------------------------------------------------------------------------
media_lines = []
media_declared = set()


def medium(vol_key):
    n = 'vol_' + short(vol_key)
    if n not in media_declared:
        v = V[vol_key]
        sa = nums(v['absorption'])
        if v['type'] == 'homogeneous':
            ss = nums(v['scattering'])
            g = nums(v.get('asymmetry', '0 0 0'))[0]
            media_lines.append('MakeNamedMedium "%s" "string type" "homogeneous" "rgb sigma_a" %s "rgb sigma_s" %s "float g" %s "float scale" 1' % (n, rgb(sa), rgb(ss), f6(g)))
        else:
            media_lines.append('MakeNamedMedium "%s" "string type" "homogeneous" "rgb sigma_a" %s "rgb sigma_s" [0 0 0] "float scale" 1' % (n, rgb(sa)))
        media_declared.add(n)
    return n


def volume_ior(vol_key):
    return float(V[vol_key]['ior'].split()[0])


# The cheese. CHEESE unset: the thin walled OpenPBR of the other variants. "A": OpenPBR with subsurface_mode "volume" (a gloss interface of multiscattering
# microfacets over the scattering volume of the scene) and "B": the volume alone under a multiscattering dielectric interface.
CHEESE = os.environ.get('CHEESE', '')
# LUX set: the glossy2 and glossytranslucent materials are the LuxCore ones (luxglossy2, luxglossytranslucent: luxglossy.cs), parameter for parameter,
# and the metals are multiscattering conductors
LUX = os.environ.get('LUX', '') != ''
CHEESE_MATERIAL = None
CHEESE_VOLUME = None
CHEESE_PARTS = set()
for _k, _m in M.items():
    if _k.startswith('Cheese') and _m['type'] == 'mix':
        CHEESE_MATERIAL = _k
        CHEESE_VOLUME = _m['volume.interior']
        CHEESE_PARTS = {_m['material1'], _m['material2']}


# ---- materials ------------------------------------------------------------------------------------------------------------------------
named_lines = []
mat_declared = {}


def spec_ior(ks, index):
    # glossy2 and glossytranslucent: an index > 0 is the index of refraction, else the specular colour is the reflectance at normal incidence
    idx = nums(index)
    if idx and idx[0] > 0:
        return idx[0]
    f0 = min(max(mean(const_value(ks) if is_const(ks) else [0.04] * 3), 1e-4), 0.99)
    s = math.sqrt(f0)
    return (1 + s) / (1 - s)


def bump_params(m, plyname=None):
    b = m.get('bumptex')
    if b is None:
        return ''
    t = T[b]
    if t['type'] == 'normalmap':
        return ' "string normalmap" "%s"' % bake_normalmap(b, 'nm_%s.png' % short(b))
    if t['type'] == 'scale':
        # a bump height: the image times a (small, signed) factor: the displacement of Magi
        r = float_texture(b)
        if r[0] == 'tex':
            return ' "texture displacement" "%s"' % r[1]
        return ''
    raise KeyError('bump ' + t['type'])


def openpbr_params(m, plyname, thin):
    g = m.get
    p = '"string roughness_mapping" "alpha" ' + fl('specular_roughness', g('uroughness', '0.05'))
    if CHEESE:
        # the cheese variants: the gloss of every OpenPBR material (cheese, marble, cinnamon, the other glossy surfaces) is the microsurface walk of Heitz et al. 2016
        p += ' "string specular_lobe" "multiscatter" "integer scatterdepth" 22'
    p += ' "float specular_ior" ' + f6(spec_ior(g('ks', '0.04'), g('index', '0')))
    return p


def mean_colour(x):
    # the mean of a LuxCore colour (constant or texture), for the energy split of the translucent materials
    if is_const(x):
        return mean(clamp01(const_value(x)))
    t = T[x]
    if t['type'] == 'imagemap':
        im = cv2.imread(src + '/' + t['file'], cv2.IMREAD_COLOR)
        return float(im.mean() / 255.0) * float(t.get('gain', 1))
    if t['type'] == 'hsv':
        base = T[t['texture']]
        im = cv2.imread(src + '/' + base['file'], cv2.IMREAD_COLOR).astype(numpy.float32) / 255.0
        h = cv2.cvtColor(im, cv2.COLOR_BGR2HSV)
        h[..., 1] = numpy.clip(h[..., 1] * float(t['saturation']), 0, 1)
        return float(cv2.cvtColor(h, cv2.COLOR_HSV2BGR).mean()) * float(t['value'])
    raise KeyError('mean of ' + t['type'])


def scaled_spectrum(param, x, factor):
    # the colour x times factor (clamped to 1 for a constant), as a pbrt parameter
    r = spectrum_texture(x)
    if r[0] == 'const':
        return '"rgb %s" %s' % (param, rgb([min(c * factor, 1.0) for c in clamp01(r[1])]))
    n = 'scaled_%s_%s' % (short(x), param)
    if ('sc', n) not in declared:
        lines_tex.append('Texture "%s" "spectrum" "scale" "texture tex" "%s" "float scale" %s' % (n, r[1], f6(factor)))
        declared[('sc', n)] = n
    return '"texture %s" "%s"' % (param, n)


def lux_number(x, default):
    # the first number of a LuxCore constant ("index" is a colour with one value used)
    v = default if x is None else x
    return float(str(v).split()[0])


def lux_params(m, translucent):
    # the parameters of the LuxCore glossy2 / glossytranslucent, with its defaults (parsematerials.cpp)
    g = m.get
    p = sp('kd', g('kd', '0.5 0.5 0.5'), True)
    if translucent:
        p += ' ' + sp('kt', g('kt', '0.5 0.5 0.5'), True)
    for suffix in (('', '_bf') if translucent else ('',)):
        p += ' ' + sp('ks' + suffix, g('ks' + suffix, '0.5 0.5 0.5'), True)
        p += ' ' + fl('uroughness' + suffix, g('uroughness' + suffix, '0.1'))
        p += ' ' + fl('vroughness' + suffix, g('vroughness' + suffix, '0.1'))
        p += ' ' + sp('ka' + suffix, g('ka' + suffix, '0 0 0'), True)
        p += ' ' + fl('d' + suffix, g('d' + suffix, '0'))
        p += ' "float index%s" %s' % (suffix, f6(lux_number(g('index' + suffix), 0)))
        p += ' "bool multibounce%s" %s' % (suffix, 'true' if str(g('multibounce' + suffix, 'false')).lower() in ('1', 'true') else 'false')
    if not translucent:
        p += ' "bool doublesided" %s' % ('true' if str(g('doublesided', 'false')).lower() in ('1', 'true') else 'false')
    return p


def material_text(mname, plyname=None, eta_scale=None):
    # -> (type, params) of the pbrt material of the LuxCore material mname. eta_scale: the glass leaf materials get an eta relative to the medium outside
    m = M[mname]
    ty = m['type']
    g = m.get
    if ty == 'matte':
        return 'diffuse', sp('reflectance', g('kd'), True)
    if ty == 'mattetranslucent':
        # LuxCore: the transmission is kt (1 - kr)
        kr = spectrum_texture(g('kr'))
        kt = spectrum_texture(g('kt'))
        assert kr[0] == 'const' and kt[0] == 'const', 'textured mattetranslucent'
        krc, ktc = clamp01(kr[1]), clamp01(kt[1])
        trans = [ktc[i] * (1 - krc[i]) for i in range(3)]
        return 'diffusetransmission', '"rgb reflectance" %s "rgb transmittance" %s' % (rgb(krc), rgb(trans)) + bump_params(m)
    if LUX and ty in ('glossy2', 'glossytranslucent'):
        return ('luxglossytranslucent' if ty == 'glossytranslucent' else 'luxglossy2'), lux_params(m, ty == 'glossytranslucent') + bump_params(m)
    if ty == 'glossy2':
        return 'openpbr', sp('base_color', g('kd'), True) + ' ' + openpbr_params(m, plyname, False) + bump_params(m)
    if CHEESE and mname in CHEESE_PARTS:
        # the two layers of the cheese
        if CHEESE == 'A':
            # the share w of the light that goes into the volume (kt (1 - kd), as below); the rest is the diffuse reflection kd. The volume is the
            # one of the scene (LuxCore: the interior volume of the cheese), found by name.
            kdm, ktm = mean_colour(g('kd')), mean_colour(g('kt'))
            w = min(max(ktm * (1 - kdm), 0.02), 0.98)
            s = '"float subsurface_weight" %s "string subsurface_mode" "volume" "string volume" "%s" ' % (f6(w), medium(CHEESE_VOLUME))
            s += scaled_spectrum('base_color', g('kd'), 1.0 / (1 - w)) + ' '
            return 'openpbr', s + openpbr_params(m, plyname, False).replace('"float specular_ior" %s' % f6(spec_ior(g('ks', '0.04'), g('index', '0'))), '"float specular_ior" %s' % f6(min(spec_ior(g('ks', '0.04'), g('index', '0')), 2.0))) + bump_params(m)
        # B: the volume gives the colour; the interface is a rough dielectric. A reflectance at normal incidence above 0.11 (an index above 2) is
        # an index of 2, the other layer of the cheese.
        eta = min(spec_ior(g('ks', '0.04'), g('index', '0')), 2.0)
        return 'multiscatterdielectric', '"float eta" %s %s "bool remaproughness" false "integer scatterdepth" 22' % (f6(eta), fl('roughness', g('uroughness', '0.03'))) + bump_params(m)
    if ty == 'glossytranslucent':
        # a glossy coat over a diffuse reflection kd and a diffuse transmission kt (1 - kd) (LuxCore): the thin walled OpenPBR, whose subsurface weight w
        # is the share of the transmission: base_color (1 - w) = kd, subsurface_color w = kt (1 - kd). The shares come from the mean colours of the textures.
        kdm, ktm = mean_colour(g('kd')), mean_colour(g('kt'))
        w = min(max(ktm * (1 - kdm), 0.02), 0.98)
        s = '"bool geometry_thin_walled" true "float subsurface_weight" %s ' % f6(w)
        s += scaled_spectrum('base_color', g('kd'), 1.0 / (1 - w)) + ' '
        s += scaled_spectrum('subsurface_color', g('kt'), (1 - kdm) / w) + ' '
        return 'openpbr', s + openpbr_params(m, plyname, True) + bump_params(m)
    if ty == 'metal2':
        # the Fresnel of LuxCore is a fresnelcolor texture: the reflectance at normal incidence
        fr = g('fresnel')
        refl = sp('reflectance', fr, True)
        # LuxCore's Schlick roughness of the isotropic lobe is r = u v, the square of a GGX alpha, so the alphas are u and v (their geometric mean is the alpha of the isotropic lobe)
        # the cheese variants (CHEESE set) use the microsurface walk of Heitz et al. 2016 on the metals
        multiscatter = bool(CHEESE or LUX)
        return ('multiscatterconductor' if multiscatter else 'conductor'), refl + ' ' + fl('uroughness', g('uroughness', '0')) + ' ' + fl('vroughness', g('vroughness', g('uroughness', '0'))) + ' "bool remaproughness" false "bool luxfresnel" true "bool luxggx" true' + (' "integer scatterdepth" 22' if multiscatter else '') + bump_params(m)
    if ty in ('glass', 'roughglass'):
        vol = g('volume.interior')
        ior = volume_ior(vol) if vol else 1.5
        eta = eta_scale if eta_scale is not None else ior
        # LuxCore's kr and kt are colours that the reflection and the transmission are multiplied by (1 1 1: none)
        tint = ''
        for key, name in (('kr', 'reflectiontint'), ('kt', 'transmissiontint')):
            x = g(key)
            if x is not None and not (is_const(x) and min(const_value(x)) >= 0.99999):
                tint += ' ' + sp(name, x, True)
        if ty == 'glass':
            return 'dielectric', '"float eta" %s' % f6(eta) + tint
        return 'dielectric', '"float eta" %s %s "bool remaproughness" false' % (f6(eta), fl('roughness', g('uroughness', '0'))) + tint
    raise KeyError('material ' + ty)


def build_material(mname, plyname=None, eta_scale=None, suffix=''):
    # declares the pbrt named material of mname (a mix is built from the materials it mixes); returns its name
    key = (mname, eta_scale, suffix)
    if key in mat_declared:
        return mat_declared[key]
    m = M[mname]
    n = 'm_%s%s_%d' % (short(mname)[:28], suffix, len(mat_declared))
    mat_declared[key] = n
    if m['type'] == 'mix':
        a = build_material(m['material1'], plyname, eta_scale, suffix)
        b = build_material(m['material2'], plyname, eta_scale, suffix)
        amt = float_texture(m['amount'])
        if amt[0] == 'const':
            amount = '"float amount" %s' % f6(amt[1])
        else:
            amount = '"texture amount" "%s"' % amt[1]
        named_lines.append('MakeNamedMaterial "%s" "string type" "mix" "string materials" ["%s" "%s"] %s' % (n, a, b, amount))
    else:
        ty, params = material_text(mname, plyname, eta_scale)
        named_lines.append('MakeNamedMaterial "%s" "string type" "%s" %s' % (n, ty, params))
    return n


def opacity_param(mname):
    # transparency.front: the opacity of the surface (stochastic, an alpha of the shape)
    m = M[mname]
    x = m.get('transparency.front')
    if x is None:
        return ''
    r = float_texture(x)
    if r[0] == 'const':
        if r[1] >= 0.999999:
            return ''
        return ' "float alpha" %s' % f6(r[1])
    return ' "texture alpha" "%s"' % r[1]


# ---- camera, film, lights ---------------------------------------------------------------------------------------------------------------
orig, tgt, up = nums(cam['lookat.orig']), nums(cam['lookat.target']), nums(cam['up'])
fov = float(cam['fieldofview'])
lensr, focd = float(cam['lensradius']), float(cam['focaldistance'])
assert lensr == 0 and cam['screenwindow'].split() == ['-1', '1', '-1', '1'], 'camera'
# TONEMAP_LINEAR scale s: the film of pbrt with iso 100 s (imaging ratio = iso / 100)
lin_scale = float(cfg['film.imagepipelines.000.1.scale'])
ISO = float(os.environ.get('ISO', lin_scale * 100))
RW, RH = int(cfg['film.width']), int(cfg['film.height'])
MAXDEPTH = int(cfg['path.pathdepth.total'])


def object_list():
    items = []
    for k, o in O.items():
        items.append((int(re.match(r'(\d+)', o['ply'].split('-')[1]).group(1)), k, o))
    items.sort(key=lambda x: (x[0], x[1]))
    return items


CUT_GLASS = {27: 'carafe', 30: 'beaker', 64: 'cylinder', 56: 'honeypot'}
CUT_LIQUID = {28: 'carafe', 31: 'beaker', 65: 'cylinder', 57: 'honeypot'}
panel_exr = None


def emission_panel():
    # the textured emission of Area_Meshlight: a linear float copy of the image (pbrt would take the PNG as sRGB)
    import OpenEXR, Imath
    t = T[M[by_prefix(M, 'Area_Meshlight')]['emission']]
    im = cv2.imread(src + '/' + t['file'], cv2.IMREAD_COLOR)[..., ::-1].astype(numpy.float32) / 255.0
    fname = 'emission_panel.exr'
    h, w = im.shape[:2]
    hdr = OpenEXR.Header(w, h)
    hp = Imath.PixelType(Imath.PixelType.FLOAT)
    hdr['channels'] = {c: Imath.Channel(hp) for c in 'RGB'}
    ox = OpenEXR.OutputFile(out + '/' + fname, hdr)
    ox.writePixels({c: numpy.ascontiguousarray(im[..., i]).tobytes() for i, c in enumerate('RGB')})
    ox.close()
    return fname


def by_prefix(table, prefix):
    for k in table:
        if k.startswith(prefix):
            return k
    raise KeyError(prefix)


def emission_of(mname):
    m = M[mname]
    if 'emission' not in m:
        return None
    return m


def shape_block(plyfile, material_name, extra='', medium_pair=None, transform=None, light=None, invisible=False):
    b = ['AttributeBegin']
    if transform:
        b.append('  Transform [%s]' % ' '.join(transform.split()))
    if light:
        b.append('  ' + light)
    if medium_pair:
        b.append('  MediumInterface "%s" "%s"' % medium_pair)
    b.append('  NamedMaterial "%s"' % material_name)
    b.append('  Shape "plymesh" "string filename" "%s"%s%s' % (plyfile, extra, ' "bool cameravisible" false' if invisible else ''))
    b.append('AttributeEnd')
    return b


def build_objects():
    body = []
    copied = set()
    cut_done = set()
    for num, key, o in object_list():
        ply = o['ply']
        mname = o['material']
        m = M[mname]
        xform = o.get('transformation') if 'appliedtransformation' not in o else None
        invisible = o.get('camerainvisible') == '1'
        light = None
        # emission
        em = emission_of(mname)
        if em is not None:
            gain = nums(em.get('emission.gain', '1 1 1'))[0]
            power = float(em.get('emission.power', '0')) * float(em.get('emission.efficency', '1'))
            theta = float(em.get('emission.theta', '90'))
            if em['emission'] in T:
                fname = emission_panel()
                FILES.add(fname)
                light = 'AreaLightSource "diffuse" "string filename" "%s" "float scale" %s "bool twosided" false' % (fname, f6(gain))
            else:
                col = nums(em['emission'])
                if power > 0:
                    light = 'AreaLightSource "diffuse" "rgb L" %s "float power" %s%s "bool twosided" false' % (rgb(col), f6(power), (' "float coneangle" %s' % f6(theta)) if theta < 90 else '')
                else:
                    light = 'AreaLightSource "diffuse" "rgb L" %s "float scale" %s "bool twosided" false' % (rgb(col), f6(gain))
        if num in CUT_GLASS or num in CUT_LIQUID:
            name = CUT_GLASS.get(num) or CUT_LIQUID[num]
            if name in cut_done:
                continue
            cut_done.add(name)
            gnum = [k for k, v in CUT_GLASS.items() if v == name][0]
            lnum = [k for k, v in CUT_LIQUID.items() if v == name][0]
            go = [x for x in O.values() if x['ply'] == 'mesh-%05d.ply' % gnum][0]
            lo = [x for x in O.values() if x['ply'] == 'mesh-%05d.ply' % lnum][0]
            gm, lm = go['material'], lo['material']
            gvol, lvol = M[gm]['volume.interior'], M[lm]['volume.interior']
            gior, lior = volume_ior(gvol), volume_ior(lvol)
            gmed, lmed = medium(gvol), medium(lvol)
            dry = build_material(gm, None, gior, '_dry')
            wet = build_material(gm, None, gior / lior, '_wet')
            liquid = build_material(lm, None, lior, '_liq')
            ex = opacity_param(gm)
            for part, mat, mi in (('glassdry', dry, (gmed, '')), ('glasswet', wet, (gmed, lmed)), ('juice', liquid, (lmed, ''))):
                fn = '%s_%s.ply' % (name, part)
                shutil.copy(os.path.join(cutdir, fn), os.path.join(out, fn))
                body += shape_block(fn, mat, ex, mi)
            continue
        if m['type'] == 'mix' and _uses_vertex_alpha(m['amount']):
            pr, v, f = readply(ply)
            alpha = numpy.nan_to_num(v[:, pr.index('alpha')], nan=0.0)
            amount = numpy.clip(eval_alpha_chain(m['amount'], alpha), 0.0, 1.0)
            level = numpy.rint(amount[f].mean(axis=1) * 16).astype(int)
            vol = m.get('volume.interior')
            mi = (medium(vol), '') if vol else None
            for lv in sorted(set(level.tolist())):
                fn = '%s_a%02d.ply' % (ply.split('.')[0], lv)
                write_subset(os.path.join(out, fn), v, f[level == lv])
                if lv == 0:
                    mat = build_material(m['material1'])
                elif lv == 16:
                    mat = build_material(m['material2'])
                else:
                    a_, b_ = build_material(m['material1']), build_material(m['material2'])
                    mat = 'mixlevel_%s_%02d' % (short(mname)[:20], lv)
                    if mat not in mat_declared.values():
                        named_lines.append('MakeNamedMaterial "%s" "string type" "mix" "string materials" ["%s" "%s"] "float amount" %s' % (mat, a_, b_, f6(lv / 16.0)))
                        mat_declared[('mixlevel', mname, lv)] = mat
                mi_level = None if (CHEESE == 'A' and mname == CHEESE_MATERIAL and lv in (0, 16)) else mi
                body += shape_block(fn, mat, opacity_param(mname), mi_level, xform, light, invisible)
                print('  %s level %d: %d triangles' % (ply, lv, int((level == lv).sum())))
            continue
        if ply not in copied:
            shutil.copy(os.path.join(src, ply), os.path.join(out, ply))
            copied.add(ply)
        mat = build_material(mname, ply)
        extra = opacity_param(mname)
        vol = m.get('volume.interior')
        mi = None
        if vol:
            n = medium(vol)
            # the Air of the honey jar sits inside the honey
            mi = (n, '')
        body += shape_block(ply, mat, extra, mi, xform, light, invisible)
    return body


body = build_objects()


def scene_text(integrator, w, h, spp, exr):
    o = []
    w_ = o.append
    w_('# Converted from LuxCore SDL (Cannelle et Fromage, Sharlybg, LuxCoreTestScenes, Apache 2.0) by cef_port.py. Scene in LuxCore units (metres); the camera Scale undoes the mirror of pbrt.')
    w_('Scale -1 1 1')
    w_('LookAt %s  %s  %s' % (' '.join(f6(x) for x in orig), ' '.join(f6(x) for x in tgt), ' '.join(f6(x) for x in up)))
    w_('Camera "perspective" "float fov" %s' % f6(fov))
    w_('Film "rgb" "integer xresolution" [%d] "integer yresolution" [%d] "string filename" "%s" "float iso" %s' % (w, h, exr, f6(ISO)))
    w_('Sampler "independent" "integer pixelsamples" %d' % spp)
    w_(integrator)
    w_('PixelFilter "gaussian" "float xradius" 1.5 "float yradius" 1.5')
    w_('WorldBegin')
    o.extend(media_lines)
    o.extend(lines_tex)
    o.extend(named_lines)
    o.extend(body)
    return '\n'.join(o) + '\n'


SPP = int(os.environ.get('SPP', cfg.get('batch.haltspp', '4000')))
W = int(os.environ.get('W', RW))
H = int(os.environ.get('H', RH))
variants = [
    ('cannelleetfromage_volpath', 'Integrator "integralvolpath" "integer maxdepth" %d' % MAXDEPTH),
    ('cannelleetfromage_bdpt', 'Integrator "integralbdpt" "integer maxdepth" %d' % MAXDEPTH),
    ('cannelleetfromage_volpath_sms', 'Integrator "integralvolpath" "integer maxdepth" %d "bool sms" true "integer smsmaxspecular" 4' % MAXDEPTH),
    ('cannelleetfromage_volpath_bsms', 'Integrator "integralvolpath" "integer maxdepth" %d "bool sms" true "integer smsmaxspecular" 4 "integer smsbatch" 8' % MAXDEPTH),
    ('cannelleetfromage_bdpt_sms', 'Integrator "integralbdpt" "integer maxdepth" %d "bool sms" true "integer smsmaxspecular" 4' % MAXDEPTH),
]
SUFFIX = {'': '', 'A': '_cheesea', 'B': '_cheeseb'}[CHEESE] + ('_lux' if LUX else '')
for name, integ in variants:
    name = name + SUFFIX
    open(os.path.join(out, name + '.pbrt'), 'w').write(scene_text(integ, W, H, SPP, name + '.exr'))
for f in sorted(FILES):
    if os.path.exists(os.path.join(src, f)):
        shutil.copy(os.path.join(src, f), os.path.join(out, f))
print('film iso', ISO, 'depth', MAXDEPTH, 'files', len(FILES), 'materials', len(named_lines), 'textures', len(lines_tex), 'media', len(media_lines))
for k, v in notes.items():
    print('note', k, v)
