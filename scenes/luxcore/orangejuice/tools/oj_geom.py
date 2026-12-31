import numpy as np, sys, struct
D = "/home/claude/luxcoretestscenes/scenes/OrangeJuice/LuxCoreScene/"
def readply(f):
    b = open(D + f, 'rb').read()
    h = b[:b.index(b'end_header') + 11]
    t = h.decode().split('\n')
    nv = int([l for l in t if l.startswith('element vertex')][0].split()[2])
    nf = int([l for l in t if l.startswith('element face')][0].split()[2])
    props = [l.split()[2] for l in t if l.startswith('property float')]
    off = len(h)
    v = np.frombuffer(b, dtype='<f4', count=nv * len(props), offset=off).reshape(nv, len(props))
    off += nv * len(props) * 4
    fdt = np.dtype([('n', 'u1'), ('i', '<u4', 3)])
    fa = np.frombuffer(b, dtype=fdt, count=nf, offset=off)
    assert (fa['n'] == 3).all()
    return props, v, fa['i'].astype(np.int64)
def mat(vals):
    m = np.array(vals).reshape(4, 4).T  # columns listed
    return m
def xf(v, m):
    p = np.c_[v[:, :3], np.ones(len(v))]
    return (m @ p.T).T[:, :3]
import re
objs = {}
for line in open(D + 'scene.scn'):
    mm = re.match(r'scene\.objects\.(\d+)\.appliedtransformation = (.*)', line)
    if mm: objs[len(objs)] = [float(x) for x in mm.group(2).split()]
if __name__ == '__main__':
    from scipy.spatial import cKDTree
    for g, l in ((3, 8), (4, 9)):
        pg, vg, fg = readply('mesh-%05d.ply' % g); pl, vl, fl = readply('mesh-%05d.ply' % l)
        Mg, Ml = mat(objs[g]), mat(objs[l])
        wg, wl = xf(vg, Mg), xf(vl, Ml)
        print('glass', g, 'liquid', l, 'bbox glass', wg.min(0).round(4), wg.max(0).round(4), 'liq', wl.min(0).round(4), wl.max(0).round(4))
        d, _ = cKDTree(wg).query(wl)
        print(' liquid vertex -> nearest glass vertex distance: min %.5f median %.5f max %.5f' % (d.min(), np.median(d), d.max()))
        print(' faces glass', len(fg), 'liquid', len(fl), 'props', pg, pl)

def overlap():
    import trimesh
    for g, l in ((3, 8), (4, 9)):
        pg, vg, fg = readply('mesh-%05d.ply' % g); pl, vl, fl = readply('mesh-%05d.ply' % l)
        wg, wl = xf(vg, mat(objs[g])), xf(vl, mat(objs[l]))
        tg = trimesh.Trimesh(wg, fg, process=False)
        print('glass', g, 'watertight', tg.is_watertight, 'volume', tg.volume)
        rng = np.random.default_rng(1)
        idx = rng.choice(len(wl), 4000, replace=False)
        inside = tg.contains(wl[idx])
        print(' liquid vertices inside the glass solid: %d of %d' % (inside.sum(), len(idx)))
        tl = trimesh.Trimesh(wl, fl, process=False)
        print(' liquid watertight', tl.is_watertight, 'volume', tl.volume)
