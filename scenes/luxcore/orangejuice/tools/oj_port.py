#!/usr/bin/env python3
# LuxCore "Orange Juice" (ibotpl, LuxCoreTestScenes, Apache 2.0) to pbrt-v4 (Magi). The numbers come from scene.scn; the geometry of the glass and the juice
# is cut once (oj_cut.py) because the juice mesh overlaps the glass wall and LuxCore resolves that at render time with volume priorities.
# usage: oj_port.py <LuxCoreScene folder> <cut meshes folder> <out folder>
import sys, os, re, math, shutil, collections
import numpy
import cv2
from PIL import Image
src, cutdir, out = sys.argv[1], sys.argv[2], sys.argv[3]
os.makedirs(out, exist_ok=True)

props = collections.defaultdict(lambda: collections.defaultdict(dict))
cam = {}
for line in open(src + '/scene.scn'):
    line = line.strip()
    if not line:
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
    if '=' in line:
        a, b = line.split('=', 1)
        cfg[a.strip()] = b.strip().strip('"')


def nums(s):
    return [float(x) for x in s.split()]


def f6(x):
    return '%.6g' % x


def rgb(v):
    return '[' + ' '.join(f6(x) for x in v) + ']'


def by_name(table, prefix):
    for k in table:
        if k.startswith(prefix):
            return k
    raise KeyError(prefix)


# ---- textures -------------------------------------------------------------------------------------------------------------------------
lines_tex = []
declared = {}
FILES = set()


def uvmap(t):
    # LuxCore: the image from the top, v' = sv v + dv; pbrt flips v itself: Sv = -sv, Dv = 1 - dv
    su, sv = nums(t.get('mapping.uvscale', '1 -1'))
    du, dv = nums(t.get('mapping.uvdelta', '0 1'))
    a, b, c, d = su, -sv, du, 1 - dv
    if abs(a - 1) < 1e-6 and abs(b - 1) < 1e-6 and abs(c) < 1e-6 and abs(d) < 1e-6:
        return ''
    return ' "float uscale" %s "float vscale" %s "float udelta" %s "float vdelta" %s' % (f6(a), f6(b), f6(c), f6(d))


def image_tex(name, kind, filename, gain=1.0, mapping=''):
    # kind: spectrum or float; both declared under their own names
    FILES.add(filename)
    enc = 'linear'
    lines_tex.append('Texture "%s" "%s" "imagemap" "string filename" "%s" "string encoding" "%s" "float scale" %s%s' % (name, kind, filename, enc, f6(gain), mapping))


def tex_image(tname, kind):
    # the pbrt texture of the LuxCore imagemap tname, as a float or as a spectrum
    key = (tname, kind)
    if key in declared:
        return declared[key]
    t = T[tname]
    assert t['type'] == 'imagemap', t['type']
    n = 'img%s_%s' % (t['file'].split('-')[-1].split('.')[0], kind[0])
    image_tex(n, kind, t['file'], float(t.get('gain', 1)), uvmap(t))
    declared[key] = n
    return n


def tex_bc(tname):
    # brightcontrast, as the node of Blender (a = 1 + contrast, b = brightness - contrast / 2); a float
    key = (tname, 'bc')
    if key in declared:
        return declared[key]
    t = T[tname]
    base = tex_image(t['texture'], 'float')
    br, co = float(t['brightness']), float(t['contrast'])
    a = 1 + co
    b = br - co * 0.5
    n = 'bc_' + tname
    lines_tex.append('Texture "%s_s" "float" "scale" "texture tex" "%s" "float scale" %s' % (n, base, f6(a)))
    lines_tex.append('Texture "%s_a" "float" "add" "texture texture1" "%s_s" "float texture2" %s' % (n, n, f6(b)))
    lines_tex.append('Texture "%s" "float" "clamp" "texture texture" "%s_a" "float min" 0 "float max" 1' % (n, n))
    declared[key] = n
    return n


def tex_band(tname):
    key = (tname, 'band')
    if key in declared:
        return declared[key]
    t = T[tname]
    amount = tex_bc(t['amount'])
    s = 'Texture "band_%s" "float" "band" "texture amount" "%s" "string interpolation" "%s"' % (tname, amount, t.get('interpolation', 'linear'))
    k = 0
    while ('offset%d' % k) in t:
        s += ' "float offset%d" %s "rgb value%d" %s' % (k, t['offset%d' % k], k, rgb(nums(t['value%d' % k])))
        k += 1
    lines_tex.append(s)
    declared[key] = 'band_' + tname
    return declared[key]


def float_tex(tname):
    # a LuxCore texture used as a float (roughness)
    t = T[tname]
    if t['type'] == 'band':
        return tex_band(tname)
    if t['type'] == 'brightcontrast':
        return tex_bc(tname)
    if t['type'] == 'imagemap':
        return tex_image(tname, 'float')
    raise KeyError(t['type'])


def bake_wood(tname):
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
    fname = 'wood_albedo_hsv.png'
    cv2.imwrite(out + '/' + fname, (numpy.clip(b, 0, 1) * 255 + 0.5).astype(numpy.uint8), [cv2.IMWRITE_PNG_COMPRESSION, 1])
    n = 'wood_base'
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


def equal_area(path, size=2048):
    # a lat-long environment map to the equal-area octahedral square that pbrt wants (the same conversion as lux2pbrt.py)
    import OpenEXR, Imath
    f = OpenEXR.InputFile(src + '/' + path)
    dw = f.header()['dataWindow']
    w_, h_ = dw.max.x - dw.min.x + 1, dw.max.y - dw.min.y + 1
    pt = Imath.PixelType(Imath.PixelType.FLOAT)
    chans = [numpy.frombuffer(f.channel(c, pt), dtype=numpy.float32).reshape(h_, w_) for c in 'RGB']
    img = numpy.stack(chans, axis=-1)
    i = (numpy.arange(size) + 0.5) / size
    px, py = numpy.meshgrid(i, i)
    u, v = 2 * px - 1, 2 * py - 1
    up, vp = numpy.abs(u), numpy.abs(v)
    sd = 1 - (up + vp)
    d = numpy.abs(sd)
    r = 1 - d
    with numpy.errstate(divide='ignore', invalid='ignore'):
        phi = numpy.where(r == 0, 1.0, (vp - up) / r + 1) * math.pi / 4
    z = numpy.copysign(1 - r * r, sd)
    k = r * numpy.sqrt(numpy.maximum(2 - r * r, 0))
    x = numpy.copysign(numpy.cos(phi), u) * k
    y = numpy.copysign(numpy.sin(phi), v) * k
    az = numpy.arctan2(y, x)
    sx = ((az / (2 * math.pi)) % 1.0) * w_ - 0.5
    sy = numpy.arccos(numpy.clip(z, -1, 1)) / math.pi * h_ - 0.5
    out_img = cv2.remap(img, sx.astype(numpy.float32), sy.astype(numpy.float32), cv2.INTER_LINEAR, borderMode=cv2.BORDER_WRAP)
    n = 'env_equalarea.exr'
    hdr = OpenEXR.Header(size, size)
    hp = Imath.PixelType(Imath.PixelType.HALF)
    hdr['channels'] = {c: Imath.Channel(hp) for c in 'RGB'}
    ox = OpenEXR.OutputFile(out + '/' + n, hdr)
    ox.writePixels({c: out_img[..., k_].astype(numpy.float16).tobytes() for k_, c in enumerate('RGB')})
    ox.close()
    return n


def spec_ior(disney_specular):
    # Disney: F0 = 0.08 specular; the index of refraction of a dielectric with that F0
    f0 = 0.08 * disney_specular
    s = math.sqrt(f0)
    return (1 + s) / (1 - s)


# ---- materials ------------------------------------------------------------------------------------------------------------------------
named = []
GLASS_ETA = float(V[by_name(V, '1527231159240')]['ior'])
JUICE_ETA = float(V[by_name(V, '1527231159720')]['ior'])
glass_vol = V['1527231159240']
juice_vol = V['1527231159720']


def mk_openpbr(name, body):
    named.append('MakeNamedMaterial "%s" "string type" "openpbr" %s' % (name, body))


def build_materials():
    # glass: the roughness textures of the two glasses
    mg = M[by_name(M, 'glass1527235169544')]
    mj = M[by_name(M, 'glass_jug')]
    cup_r = float_tex(mg['uroughness'])
    jug_r = float_tex(mj['uroughness'])
    for who, rough in (('cup', cup_r), ('jug', jug_r)):
        named.append('MakeNamedMaterial "%s_glass_dry" "string type" "dielectric" "float eta" %s "texture uroughness" "%s" "texture vroughness" "%s" "bool remaproughness" false' %
                     (who, f6(GLASS_ETA), rough, rough))
        # the wall in contact with the juice: glass inside, juice outside
        named.append('MakeNamedMaterial "%s_glass_wet" "string type" "dielectric" "float eta" %s "texture uroughness" "%s" "texture vroughness" "%s" "bool remaproughness" false' %
                     (who, f6(GLASS_ETA / JUICE_ETA), rough, rough))
    named.append('MakeNamedMaterial "juice" "string type" "dielectric" "float eta" %s "bool remaproughness" false' % f6(JUICE_ETA))
    # matte
    for nm, key in (('white', 'white1527235158792'), ('black', 'black1527235156440'), ('lightcard', '1527231831816_AREA_LIGHT_MAT')):
        named.append('MakeNamedMaterial "%s" "string type" "diffuse" "rgb reflectance" %s' % (nm, rgb(nums(M[key]['kd']))))
    # orange (Disney: base colour, subsurface, roughness, specular .5, a normal map)
    mo = M[by_name(M, 'orange1527235159800')]
    base = tex_image(mo['basecolor'], 'spectrum')
    ss = tex_image(mo['subsurface'], 'float')
    rough = tex_image(mo['roughness'], 'float')
    nmap = bake_normalmap(mo['bumptex'], 'orange_normal_scaled.png')
    mk_openpbr('orange', '"texture base_color" "%s" "texture specular_roughness" "%s" "float specular_ior" %s "texture subsurface_weight" "%s" "texture subsurface_color" "%s" "string normalmap" "%s"' %
               (base, rough, f6(spec_ior(float(mo['specular']))), ss, base, nmap))
    # tray
    mt = M[by_name(M, 'tray1527235156776')]
    mk_openpbr('tray', '"rgb base_color" %s "float specular_roughness" %s "float specular_ior" %s' % (rgb(nums(mt['basecolor'])), f6(float(mt['roughness'])), f6(spec_ior(float(mt['specular'])))))
    # leaf (a clear coat, a bump map, an opacity map)
    ml = M[by_name(M, 'orange_leaf1527235160808')]
    lbase = tex_image(ml['basecolor'], 'spectrum')
    bump_t = T[ml['bumptex']]
    assert bump_t['type'] == 'scale'
    bump_img = tex_image(bump_t['texture1'], 'float')
    lines_tex.append('Texture "leaf_bump" "float" "scale" "texture tex" "%s" "float scale" %s' % (bump_img, bump_t['texture2']))
    alpha_img = tex_image(ml['transparency.front'], 'float')
    # (the clear coat of Disney is a fixed F0 of 0.04 with a quarter of the weight)
    mk_openpbr('leaf', '"texture base_color" "%s" "float specular_roughness" %s "float specular_ior" %s "float coat_weight" 0.25 "float coat_roughness" 0.03 "float coat_ior" 1.5 "texture displacement" "leaf_bump"' %
               (lbase, f6(float(ml['roughness'])), f6(spec_ior(float(ml['specular'])))))
    # wood
    mw = M[by_name(M, 'wood1527235157784')]
    wbase = bake_wood(mw['basecolor'])
    wrough = tex_image(mw['roughness'], 'float')
    wnorm = bake_normalmap(mw['bumptex'], 'wood_normal_scaled.png')
    mk_openpbr('wood', '"texture base_color" "%s" "texture specular_roughness" "%s" "float specular_ior" %s "string normalmap" "%s"' % (wbase, wrough, f6(spec_ior(float(mw['specular']))), wnorm))
    return alpha_img


alpha_leaf = build_materials()

# ---- camera, film ---------------------------------------------------------------------------------------------------------------------
orig, tgt, up = nums(cam['lookat.orig']), nums(cam['lookat.target']), nums(cam['up'])
fov = float(cam['fieldofview'])
lensr, focd = float(cam['lensradius']), float(cam['focaldistance'])
# LuxCore LuxLinear tone mapping: exposure / fstop^2 * sensitivity * 0.65 / 10 * (118 / 255)^gamma, then the gamma
fstop, expo, sens = float(cfg['film.imagepipelines.0.1.fstop']), float(cfg['film.imagepipelines.0.1.exposure']), float(cfg['film.imagepipelines.0.1.sensitivity'])
gam = float(cfg['film.imagepipelines.0.2.value'])
lux_scale = expo / (fstop * fstop) * sens * 0.65 / 10.0 * (118.0 / 255.0) ** gam
ISO = float(os.environ.get('ISO', lux_scale * 100))
RW, RH = int(cfg['film.width']), int(cfg['film.height'])

ENV = equal_area(L[by_name(L, '__WORLD_BACKGROUND_LIGHT__')]['file'])
LIGHT = M[by_name(M, '1527231831816_AREA_LIGHT_MAT')]
light_rgb = nums(LIGHT['emission'])
light_power = float(LIGHT['emission.power']) * float(LIGHT['emission.efficency'])
light_theta = float(LIGHT['emission.theta'])
env_light = L[by_name(L, '__WORLD_BACKGROUND_LIGHT__')]
env_xf = env_light['transformation']
env_gain = nums(env_light['gain'])[0]


def mat_of(obj_key):
    return O[obj_key]['material']


# ---- the scene text ---------------------------------------------------------------------------------------------------------------------
def objects():
    body = []
    by_ply = {O[k]['ply']: k for k in O}

    def xf(plyname):
        return ' '.join(O[by_ply[plyname]]['appliedtransformation'].split())

    def shape(file, material, transform, extra='', media=None, area=False):
        body.append('AttributeBegin')
        if area:
            body.append('  AreaLightSource "diffuse" "rgb L" %s "float power" %s "float coneangle" %s "bool twosided" false' % (rgb(light_rgb), f6(light_power), f6(light_theta)))
        if media:
            body.append('  MediumInterface "%s" "%s"' % media)
        body.append('  NamedMaterial "%s"' % material)
        body.append('  Shape "plymesh" "string filename" "%s"%s%s' % (file, extra, ' "bool cameravisible" false' if area else ''))
        body.append('AttributeEnd')

    shape('mesh-00000.ply', 'lightcard', xf('mesh-00000.ply'), area=True)
    shape('mesh-00001.ply', 'white', xf('mesh-00001.ply'))
    shape('mesh-00002.ply', 'black', xf('mesh-00002.ply'))
    cupx, jugx = xf('mesh-00003.ply'), xf('mesh-00004.ply')
    for who, x in (('cup', cupx), ('jug', jugx)):
        shape('%s_glassdry.ply' % who, '%s_glass_dry' % who, x, media=('glassmed', ''))
        shape('%s_glasswet.ply' % who, '%s_glass_wet' % who, x, media=('glassmed', 'juicemed'))
        shape('%s_juice.ply' % who, 'juice', x, media=('juicemed', ''))
    shape('mesh-00005.ply', 'orange', xf('mesh-00005.ply'))
    shape('mesh-00006.ply', 'orange', xf('mesh-00006.ply'))
    shape('mesh-00007.ply', 'tray', xf('mesh-00007.ply'))
    shape('mesh-00010.ply', 'leaf', xf('mesh-00010.ply'), extra=' "texture alpha" "%s"' % alpha_leaf)
    shape('mesh-00011.ply', 'wood', xf('mesh-00011.ply'))
    return body


def scene_text(integrator, w, h, spp, exr):
    o = []
    w_ = o.append
    w_('# Converted from LuxCore SDL (Orange Juice, ibotpl, LuxCoreTestScenes, Apache 2.0) by oj_port.py. Scene in LuxCore units (metres); the camera Scale undoes the mirror of pbrt.')
    w_('Scale -1 1 1')
    w_('LookAt %s  %s  %s' % (' '.join(f6(x) for x in orig), ' '.join(f6(x) for x in tgt), ' '.join(f6(x) for x in up)))
    aspect = w / h
    # LuxCore applies the field of view to the longer image axis, pbrt to the shorter one
    vfov = math.degrees(2 * math.atan(math.tan(math.radians(fov / 2)) * aspect)) if aspect < 1 else math.degrees(2 * math.atan(math.tan(math.radians(fov / 2)) / aspect))
    w_('Camera "perspective" "float fov" %s "float lensradius" %s "float focaldistance" %s' % (f6(vfov), f6(lensr), f6(focd)))
    w_('Film "rgb" "integer xresolution" [%d] "integer yresolution" [%d] "string filename" "%s" "float iso" %s' % (w, h, exr, f6(ISO)))
    w_('Sampler "independent" "integer pixelsamples" %d' % spp)
    w_(integrator)
    w_('PixelFilter "gaussian" "float xradius" 1.5 "float yradius" 1.5')
    w_('WorldBegin')
    w_('MakeNamedMedium "glassmed" "string type" "homogeneous" "rgb sigma_a" %s "rgb sigma_s" [0 0 0] "float scale" 1' % rgb(nums(glass_vol['absorption'])))
    w_('MakeNamedMedium "juicemed" "string type" "homogeneous" "rgb sigma_a" %s "rgb sigma_s" %s "float g" 0 "float scale" 1' % (rgb(nums(juice_vol['absorption'])), rgb(nums(juice_vol['scattering']))))
    w_('AttributeBegin')
    w_('  Transform [%s]' % ' '.join(env_xf.split()))
    w_('  LightSource "infinite" "string filename" "%s" "float scale" %s' % (ENV, f6(env_gain)))
    w_('AttributeEnd')
    for l in lines_tex:
        w_(l)
    for l in named:
        w_(l)
    for l in objects():
        w_(l)
    return '\n'.join(o) + '\n'


MAXDEPTH = int(cfg['path.pathdepth.total'])
VARIANTS = collections.OrderedDict([
    ('orangejuice_volpath', 'Integrator "integralvolpath" "integer maxdepth" %d' % MAXDEPTH),
    ('orangejuice_bdpt', 'Integrator "integralbdpt" "integer maxdepth" %d' % MAXDEPTH),
    ('orangejuice_volpath_sms', 'Integrator "integralvolpath" "integer maxdepth" %d "bool sms" true "integer smsmaxspecular" 4' % MAXDEPTH),
    ('orangejuice_volpath_bsms', 'Integrator "integralvolpath" "integer maxdepth" %d "bool sms" true "integer smsbatch" 8 "integer smsmaxspecular" 4' % MAXDEPTH),
    ('orangejuice_bdpt_sms', 'Integrator "integralbdpt" "integer maxdepth" %d "bool sms" true "integer smsmaxspecular" 4' % MAXDEPTH),
])

if __name__ == '__main__':
    spp = int(os.environ.get('SPP', '64'))
    sizew, sizeh = int(os.environ.get('W', RW)), int(os.environ.get('H', RH))
    for name, integrator in VARIANTS.items():
        open('%s/%s.pbrt' % (out, name), 'w').write(scene_text(integrator, sizew, sizeh, spp, name + '.exr'))
    # the meshes and the images
    for i in (0, 1, 2, 5, 6, 7, 10, 11):
        shutil.copy('%s/mesh-%05d.ply' % (src, i), out)
    for f in os.listdir(cutdir):
        if f.endswith('.ply'):
            shutil.copy(cutdir + '/' + f, out)
    for f in sorted(FILES):
        if not os.path.exists(out + '/' + f):
            shutil.copy(src + '/' + f, out + '/' + f)
    print('LuxLinear scale %.5f  iso %.4f  light power %.3f lm  theta %.2f' % (lux_scale, ISO, light_power, light_theta))
    print('files', len(FILES), 'textures', len(lines_tex), 'materials', len(named))
