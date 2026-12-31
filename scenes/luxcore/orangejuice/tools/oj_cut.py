# Cuts the liquid meshes of the OrangeJuice scene against the glass: the wet glass wall, the dry glass and the free surface of the juice
import sys; sys.path.insert(0, '/tmp/scr')
import numpy as np, oj_geom as G, manifold3d as m3, struct, os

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
    return m3.Manifold(mesh), ok

def cut(g, l, out_prefix, outdir):
    pg, vg, fg = G.readply('mesh-%05d.ply' % g)
    pl, vl, fl = G.readply('mesh-%05d.ply' % l)
    # the world positions are not needed: the cut is done in the object space of the glass, the liquid brought into it
    Mg, Ml = G.mat(G.objs[g]), G.mat(G.objs[l])
    rel = np.linalg.inv(Mg) @ Ml
    vl_in_g = vl.copy()
    vl_in_g[:, :3] = G.xf(vl, rel)
    # the glass is in its own object space, the liquid transformed into it; the normals of the liquid are rotated the same way
    nrot = np.linalg.inv(rel[:3, :3]).T
    vl_in_g[:, 3:6] = (nrot @ vl[:, 3:6].T).T
    idsG = np.arange(len(fg), dtype=np.uint32)
    idsL = np.arange(len(fl), dtype=np.uint32) + np.uint32(1 << 24)
    mg, okg = to_manifold(vg, fg, idsG)
    ml, okl = to_manifold(vl_in_g, fl, idsL)
    print(out_prefix, 'glass status', mg.status(), 'volume', mg.volume() if hasattr(mg, 'volume') else mg.get_properties().volume, '| liquid status', ml.status())
    # (the orientation of a mesh that is inside out has a negative volume)
    lfree = ml - mg       # the juice outside the glass: its free surface (ids of the liquid) and the wet wall (ids of the glass, reversed)
    gdry = mg - ml        # the glass outside the juice: the dry glass surface (ids of the glass) and the cut wall (ids of the liquid)
    res = {}
    for name, man in (('lfree', lfree), ('gdry', gdry)):
        me = man.to_mesh()
        res[name] = (me.vert_properties[:, :3].astype(np.float64), me.tri_verts.astype(np.int64), me.face_id.astype(np.int64))
        print(' ', name, 'triangles', len(me.tri_verts), 'from glass', int((me.face_id < (1 << 24)).sum()), 'from liquid', int((me.face_id >= (1 << 24)).sum()))
    return (vg, fg, vl_in_g, fl, rel, Mg), res

def interp(vsrc, fsrc, tri_id, pts):
    # barycentric position of the points on the original triangles -> the s, t and the normals of the original vertices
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
    attr = (tri[:, :, 3:8] * bary[:, :, None]).sum(1)  # nx ny nz s t
    return attr

def write_ply(path, pos, nrm, st, tris):
    nv = len(pos)
    with open(path, 'wb') as f:
        f.write(('ply\nformat binary_little_endian 1.0\nelement vertex %d\nproperty float x\nproperty float y\nproperty float z\nproperty float nx\nproperty float ny\nproperty float nz\nproperty float s\nproperty float t\nelement face %d\nproperty list uchar uint vertex_indices\nend_header\n' % (nv, len(tris))).encode())
        f.write(np.hstack([pos, nrm, st]).astype('<f4').tobytes())
        fa = np.zeros(len(tris), dtype=np.dtype([('n', 'u1'), ('i', '<u4', 3)]))
        fa['n'] = 3
        fa['i'] = tris
        f.write(fa.tobytes())

def emit(pieces, vsrc, fsrc, outpath, flip):
    pos_l, nrm_l, st_l = [], [], []
    for (v, t, ids) in pieces:
        pass

def main(outdir):
    os.makedirs(outdir, exist_ok=True)
    for (g, l, name) in ((3, 8, 'cup'), (4, 9, 'jug')):
        (vg, fg, vlg, fl, rel, Mg), res = cut(g, l, name, outdir)
        lv, lt, lid = res['lfree']
        gv, gt, gid = res['gdry']
        parts = {}
        # the free surface of the juice: the triangles that come from the liquid (in the object space of the glass; back to the liquid's own space for its transformation)
        sel = lid >= (1 << 24)
        parts['juice'] = (lv, lt[sel], lid[sel] - (1 << 24), vlg, fl, False)
        # the wet glass wall: the triangles that come from the glass in lfree, with the orientation of the glass restored
        sel = lid < (1 << 24)
        parts['glasswet'] = (lv, lt[sel], lid[sel], vg, fg, True)
        sel = gid < (1 << 24)
        parts['glassdry'] = (gv, gt[sel], gid[sel], vg, fg, False)
        for key, (pv, pt, pid, vsrc, fsrc, flip) in parts.items():
            tris = pt.copy()
            if flip:
                tris = tris[:, ::-1]
            # one vertex per triangle corner (the attributes differ at the seams)
            corner = pv[tris.reshape(-1)]
            tid = np.repeat(pid, 3)
            attr = interp(vsrc, fsrc, tid, corner)
            nrm = attr[:, :3]
            if flip:
                pass
            n = np.linalg.norm(nrm, axis=1, keepdims=True); nrm = nrm / np.where(n == 0, 1, n)
            idx = np.arange(len(corner), dtype=np.uint32).reshape(-1, 3)
            # (back to the object space that the scene transformation of the glass expects: the cut was done in it)
            write_ply(os.path.join(outdir, '%s_%s.ply' % (name, key)), corner, nrm, attr[:, 3:5], idx)
            print('  wrote', '%s_%s.ply' % (name, key), len(idx), 'triangles')
if __name__ == '__main__':
    main(sys.argv[1])
