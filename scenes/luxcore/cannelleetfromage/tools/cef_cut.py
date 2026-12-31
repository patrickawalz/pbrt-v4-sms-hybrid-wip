# Cuts the liquids of the Cannelle et Fromage scene against their glass: the wet glass wall, the dry glass and the free surface of the liquid.
# The meshes of these objects are in world space already (appliedtransformation), so the cut is done in world space.
# usage: cef_cut.py <LuxCoreScene folder> <out folder>
import sys, os
import numpy as np
import manifold3d as m3

src, outdir = sys.argv[1], sys.argv[2]
os.makedirs(outdir, exist_ok=True)
LIQUID_ID_OFFSET = 1 << 24


def readply(name):
    b = open(os.path.join(src, name), 'rb').read()
    h = b[:b.index(b'end_header') + 11]
    t = h.decode().split('\n')
    nv = int([l for l in t if l.startswith('element vertex')][0].split()[2])
    nf = int([l for l in t if l.startswith('element face')][0].split()[2])
    props = [l.split()[2] for l in t if l.startswith('property float')]
    off = len(h)
    v = np.frombuffer(b, dtype='<f4', count=nv * len(props), offset=off).reshape(nv, len(props))
    off += nv * len(props) * 4
    fa = np.frombuffer(b, dtype=np.dtype([('n', 'u1'), ('i', '<u4', 3)]), count=nf, offset=off)
    return props, v, fa['i'].astype(np.int64)


def weld(v, f, tol=1e-6):
    key = np.round(v[:, :3] / tol).astype(np.int64)
    _, first, inv = np.unique(key, axis=0, return_index=True, return_inverse=True)
    inv = inv.reshape(-1)
    nf = inv[f]
    ok = (nf[:, 0] != nf[:, 1]) & (nf[:, 1] != nf[:, 2]) & (nf[:, 0] != nf[:, 2])
    return v[first, :3].astype(np.float64), nf, ok


def to_manifold(v, f, ids):
    w, nf, ok = weld(v, f)
    mesh = m3.Mesh(vert_properties=w.astype(np.float32), tri_verts=nf[ok].astype(np.uint32), face_id=ids[ok].astype(np.uint32))
    return m3.Manifold(mesh)


def interp(vsrc, fsrc, tri_id, pts):
    # barycentric position of the points on the original triangles -> the normals and s, t of the original vertices
    tri = vsrc[fsrc[tri_id]]
    a, b, c = tri[:, 0, :3], tri[:, 1, :3], tri[:, 2, :3]
    e0, e1, e2 = b - a, c - a, pts - a
    d00, d01, d11 = (e0 * e0).sum(1), (e0 * e1).sum(1), (e1 * e1).sum(1)
    d20, d21 = (e2 * e0).sum(1), (e2 * e1).sum(1)
    den = d00 * d11 - d01 * d01
    den = np.where(np.abs(den) < 1e-30, 1e-30, den)
    v = (d11 * d20 - d01 * d21) / den
    w = (d00 * d21 - d01 * d20) / den
    u = 1 - v - w
    bary = np.stack([u, v, w], 1)
    bary = np.clip(bary, -0.05, 1.05)
    bary /= bary.sum(1, keepdims=True)
    return (tri[:, :, 3:8] * bary[:, :, None]).sum(1)  # nx ny nz s t


def write_ply(path, pos, nrm, st, tris):
    with open(path, 'wb') as f:
        f.write(('ply\nformat binary_little_endian 1.0\nelement vertex %d\nproperty float x\nproperty float y\nproperty float z\nproperty float nx\nproperty float ny\nproperty float nz\nproperty float s\nproperty float t\nelement face %d\nproperty list uchar uint vertex_indices\nend_header\n' % (len(pos), len(tris))).encode())
        f.write(np.hstack([pos, nrm, st]).astype('<f4').tobytes())
        fa = np.zeros(len(tris), dtype=np.dtype([('n', 'u1'), ('i', '<u4', 3)]))
        fa['n'] = 3
        fa['i'] = tris
        f.write(fa.tobytes())


def cut(glass_mesh, liquid_mesh, name):
    pg, vg, fg = readply('mesh-%05d.ply' % glass_mesh)
    pl, vl, fl = readply('mesh-%05d.ply' % liquid_mesh)
    assert pg[:8] == ['x', 'y', 'z', 'nx', 'ny', 'nz', 's', 't'] and pl[:8] == pg[:8], (pg, pl)
    mg = to_manifold(vg, fg, np.arange(len(fg), dtype=np.uint32))
    ml = to_manifold(vl, fl, np.arange(len(fl), dtype=np.uint32) + np.uint32(LIQUID_ID_OFFSET))
    assert mg.status() == m3.Error.NoError and ml.status() == m3.Error.NoError, (mg.status(), ml.status())
    lfree = ml - mg   # the liquid outside the glass: its free surface (ids of the liquid) and the wet wall (ids of the glass)
    gdry = mg - ml    # the glass outside the liquid
    res = {}
    for key, man in (('lfree', lfree), ('gdry', gdry)):
        me = man.to_mesh()
        res[key] = (me.vert_properties[:, :3].astype(np.float64), me.tri_verts.astype(np.int64), me.face_id.astype(np.int64))
    lv, lt, lid = res['lfree']
    gv, gt, gid = res['gdry']
    parts = {
        'juice': (lv, lt[lid >= LIQUID_ID_OFFSET], lid[lid >= LIQUID_ID_OFFSET] - LIQUID_ID_OFFSET, vl, fl, False),
        'glasswet': (lv, lt[lid < LIQUID_ID_OFFSET], lid[lid < LIQUID_ID_OFFSET], vg, fg, True),
        'glassdry': (gv, gt[gid < LIQUID_ID_OFFSET], gid[gid < LIQUID_ID_OFFSET], vg, fg, False),
    }
    for key, (pv, pt, pid, vsrc, fsrc, flip) in parts.items():
        tris = pt[:, ::-1] if flip else pt
        corner = pv[tris.reshape(-1)]
        attr = interp(vsrc, fsrc, np.repeat(pid, 3), corner)
        nrm = attr[:, :3]
        n = np.linalg.norm(nrm, axis=1, keepdims=True)
        nrm = nrm / np.where(n == 0, 1, n)
        idx = np.arange(len(corner), dtype=np.uint32).reshape(-1, 3)
        write_ply(os.path.join(outdir, '%s_%s.ply' % (name, key)), corner, nrm, attr[:, 3:5], idx)
        print('  wrote %s_%s.ply %d triangles' % (name, key, len(idx)))


for glass_mesh, liquid_mesh, name in ((27, 28, 'carafe'), (30, 31, 'beaker'), (64, 65, 'cylinder'), (56, 57, 'honeypot')):
    print(name, glass_mesh, liquid_mesh)
    cut(glass_mesh, liquid_mesh, name)
