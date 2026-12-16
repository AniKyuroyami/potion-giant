# The Potion Giant: body, throwing arm and held bottle, built headless from signed distance fields (skin, hands,
# boots, pouches) and draped parametric cloth (robe, mantle, sleeves, hat), then decimated to budget with the normals
# of the dense original kept as custom normals.
#
#   import pg_giant
#   meshes = pg_giant.build(make_mat)      # {"Potion Giant": mesh, "Giant Arm": mesh, "Giant Bottle": mesh}
#
# Coordinates: Blender, metres. The giant faces -Y and raises his right arm (-X). "Potion Giant" is in world
# coordinates, "Giant Arm" is relative to SHOULDER, "Giant Bottle" is relative to the centre of its glass.
# UV0 is in metres on everything. The generic half of this file (sdf, sweeps, decimation) is also used by export_arms.py.
import math
import bpy
import numpy as np
import openvdb
from mathutils.bvhtree import BVHTree

SHOULDER = (-5.5, 0.0, 26.5)
BOTTLE = (-15.0, -5.2, 46.0)
TAU = 2.0 * math.pi
QUALITY = 1.0       # multiplies every triangle budget


# =================================================== maths helpers ===================================================

def vec(*a):
    return np.array(a, dtype=np.float64)


def unit(v):
    v = np.asarray(v, dtype=np.float64)
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-9)


def sstep(a, b, x):
    t = np.clip((np.asarray(x, dtype=np.float64) - a) / (b - a), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def mix(a, b, t):
    return a + (b - a) * t


def rot(axis, deg):
    a = math.radians(deg)
    c, s = math.cos(a), math.sin(a)
    if axis == 'X':
        return np.array([[1, 0, 0], [0, c, -s], [0, s, c]], dtype=np.float64)
    if axis == 'Y':
        return np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]], dtype=np.float64)
    return np.array([[c, -s, 0], [s, c, 0], [0, 0, 1]], dtype=np.float64)


def frame(z_axis, x_hint=(1.0, 0.0, 0.0)):
    """Rotation matrix whose columns are x, y, z with z along z_axis and x as close to x_hint as possible."""
    z = unit(vec(*z_axis))
    x = vec(*x_hint)
    x = x - z * x.dot(z)
    if np.linalg.norm(x) < 1e-4:
        x = vec(0.0, 1.0, 0.0) - z * z[1]
    x = unit(x)
    return np.stack([x, np.cross(z, x), z], axis=1)


def _hash(ix, iy, iz, seed):
    n = (ix.astype(np.int64) * 73856093) ^ (iy.astype(np.int64) * 19349663) ^ (iz.astype(np.int64) * 83492791) ^ (seed * 2654435761)
    n &= 0xffffffff
    n = ((n ^ (n >> 15)) * 2246822519) & 0xffffffff
    n = ((n ^ (n >> 13)) * 3266489917) & 0xffffffff
    return ((n ^ (n >> 16)) & 0xffffff) / float(0xffffff) * 2.0 - 1.0


def vnoise(P, seed=0):
    """Smooth value noise, about -1..1, one feature per metre."""
    P = np.asarray(P, dtype=np.float64)
    i = np.floor(P).astype(np.int64)
    f = P - i
    f = f * f * f * (f * (f * 6.0 - 15.0) + 10.0)
    x, y, z = i[..., 0], i[..., 1], i[..., 2]
    fx, fy, fz = f[..., 0], f[..., 1], f[..., 2]
    out = 0.0
    for dx in (0, 1):
        wx = fx if dx else 1.0 - fx
        for dy in (0, 1):
            wy = fy if dy else 1.0 - fy
            for dz in (0, 1):
                wz = fz if dz else 1.0 - fz
                out = out + _hash(x + dx, y + dy, z + dz, seed) * wx * wy * wz
    return out


def fbm(P, octaves=3, seed=0):
    P = np.asarray(P, dtype=np.float64)
    out, amp = 0.0, 0.55
    for o in range(octaves):
        out = out + vnoise(P * (2.03 ** o) + 17.3 * o, seed + o) * amp
        amp *= 0.5
    return out


def spline(pts, n, even=True):
    """Catmull-Rom through pts (k, d), resampled to n points, evenly by arc length of the first three columns."""
    p = np.asarray(pts, dtype=np.float64)
    q = np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]])
    k = len(p) - 1
    m = max(n * 4, k * 24)
    t = np.linspace(0.0, k, m)
    i = np.minimum(t.astype(int), k - 1)
    u = (t - i)[:, None]
    a, b, c, d = q[i], q[i + 1], q[i + 2], q[i + 3]
    s = 0.5 * (2 * b + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * u * u + (3 * b - a - 3 * c + d) * u ** 3)
    if not even:
        ti = np.linspace(0, m - 1, n)
        return np.stack([np.interp(ti, np.arange(m), s[:, j]) for j in range(s.shape[1])], axis=1)
    L = np.concatenate([[0.0], np.cumsum(np.linalg.norm(np.diff(s[:, :3], axis=0), axis=1))])
    li = np.linspace(0.0, L[-1], n)
    return np.stack([np.interp(li, L, s[:, j]) for j in range(s.shape[1])], axis=1)


def curve1(keys, x):
    """Smooth 1D curve through (x, y) keys (Catmull-Rom on the keys)."""
    k = np.asarray(keys, dtype=np.float64)
    s = spline(np.column_stack([k[:, 0], k[:, 1], np.zeros(len(k))]), 400, even=False)
    return np.interp(x, s[:, 0], s[:, 1])


def arclen(P):
    return np.concatenate([[0.0], np.cumsum(np.linalg.norm(np.diff(P, axis=0), axis=1))])


def transport(P, hint):
    """Tangent, normal, binormal along a polyline without twist. The normal starts as close to hint as possible."""
    T = unit(np.gradient(P, axis=0))
    N = np.zeros_like(P)
    n = np.asarray(hint, dtype=np.float64)
    for i in range(len(P)):
        n = n - T[i] * n.dot(T[i])
        if np.linalg.norm(n) < 1e-5:
            n = np.cross(T[i], vec(0.3, 0.5, 0.8))
        n = n / np.linalg.norm(n)
        N[i] = n
    return T, N, np.cross(T, N)


# =================================================== distance fields =================================================

def smin(a, b, k):
    h = np.clip(0.5 + 0.5 * (b - a) / k, 0.0, 1.0)
    return b + (a - b) * h - k * h * (1.0 - h)


def smax(a, b, k):
    return -smin(-a, -b, k)


def ball(P, c, r):
    return np.linalg.norm(P - np.asarray(c, dtype=np.float64), axis=-1) - r


def ell(P, c, r, R=None):
    q = P - np.asarray(c, dtype=np.float64)
    if R is not None:
        q = q @ R
    r = np.asarray(r, dtype=np.float64)
    k0 = np.linalg.norm(q / r, axis=-1)
    k1 = np.linalg.norm(q / (r * r), axis=-1)
    return k0 * (k0 - 1.0) / np.maximum(k1, 1e-6)


def cone(P, a, b, ra, rb):
    """Capsule whose radius goes from ra to rb."""
    a, b = np.asarray(a, dtype=np.float64), np.asarray(b, dtype=np.float64)
    d = b - a
    t = np.clip(((P - a) @ d) / max(d.dot(d), 1e-9), 0.0, 1.0)
    return np.linalg.norm(P - a - t[..., None] * d, axis=-1) - (ra + (rb - ra) * t)


def chain(P, pts, radii, k=0.1):
    out = None
    for i in range(len(pts) - 1):
        d = cone(P, pts[i], pts[i + 1], radii[i], radii[i + 1])
        out = d if out is None else smin(out, d, k)
    return out


def rbox(P, c, half, r, R=None):
    q = P - np.asarray(c, dtype=np.float64)
    if R is not None:
        q = q @ R
    q = np.abs(q) - (np.asarray(half, dtype=np.float64) - r)
    return np.linalg.norm(np.maximum(q, 0.0), axis=-1) + np.minimum(q.max(axis=-1), 0.0) - r


def ring(P, c, R_major, r_minor, R=None):
    q = P - np.asarray(c, dtype=np.float64)
    if R is not None:
        q = q @ R
    return np.hypot(np.hypot(q[..., 0], q[..., 1]) - R_major, q[..., 2]) - r_minor


def gradient(fn, P, e):
    g = np.zeros_like(P)
    for i in range(3):
        d = np.zeros(3)
        d[i] = e
        g[:, i] = fn(P + d) - fn(P - d)
    return unit(g)


# =================================================== surfaces ========================================================

class Surf:
    """A dense mesh: v (n,3), f (m,3|4), uv per face corner in metres (or None for box projection), normals per vertex."""

    def __init__(self, v, f, uv=None, period=0.0, n=None):
        self.v, self.f, self.uv, self.period = v, f, uv, period
        self.n = vertex_normals(v, f) if n is None else n

    def moved(self, R=None, t=(0.0, 0.0, 0.0)):
        if R is not None:
            self.v = self.v @ R.T
            self.n = self.n @ R.T
        self.v = self.v + np.asarray(t, dtype=np.float64)
        return self

    def mirrored(self):
        """Mirror across X = 0."""
        self.v = self.v * vec(-1, 1, 1)
        self.n = self.n * vec(-1, 1, 1)
        self.f = self.f[:, ::-1]
        if self.uv is not None:
            self.uv = self.uv[:, ::-1]
        return self


def vertex_normals(v, f):
    n = np.zeros_like(v)
    if f.shape[1] == 4:
        fn = np.cross(v[f[:, 2]] - v[f[:, 0]], v[f[:, 3]] - v[f[:, 1]])
    else:
        fn = np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]])
    for c in range(f.shape[1]):
        np.add.at(n, f[:, c], fn)
    return unit(n)


def sdf_surf(fn, lo, hi, voxel):
    """Meshes fn(P) = 0 inside the box."""
    lo = np.asarray(lo, dtype=np.float64)
    dim = np.ceil((np.asarray(hi, dtype=np.float64) - lo) / voxel).astype(int) + 1
    # Coarse pass over blocks of 4 x 4 x 4 voxels, then the exact field only where the surface can be.
    B = 4
    bd = -(-dim // B)
    c = np.stack(np.meshgrid(*[np.arange(n) for n in bd], indexing='ij'), axis=-1).reshape(-1, 3)
    dc = fn(lo + (c * B + (B - 1) / 2.0) * voxel)
    vol = np.repeat(np.repeat(np.repeat(dc.reshape(bd), B, 0), B, 1), B, 2).astype(np.float32)
    act = c[np.abs(dc) < voxel * B * 1.5 + 0.12]
    o = np.stack(np.meshgrid(np.arange(B), np.arange(B), np.arange(B), indexing='ij'), axis=-1).reshape(-1, 3)
    for i in range(0, len(act), 6000):
        idx = (act[i:i + 6000, None, :] * B + o[None]).reshape(-1, 3)
        vol[idx[:, 0], idx[:, 1], idx[:, 2]] = fn(lo + idx * voxel)
    grid = openvdb.FloatGrid(1.0)
    grid.copyFromArray(vol / voxel)
    pts, quads = grid.convertToQuads(isovalue=0.0)
    v = lo + np.asarray(pts, dtype=np.float64) * voxel
    f = np.asarray(quads, dtype=np.int64)
    for _ in range(2):          # pull the vertices onto the exact surface
        g = gradient(fn, v, voxel * 0.3)
        v = v - g * np.clip(fn(v), -voxel, voxel)[:, None] * 0.8
    n = gradient(fn, v, voxel * 0.45)
    fn0 = np.cross(v[f[:, 2]] - v[f[:, 0]], v[f[:, 3]] - v[f[:, 1]])
    if np.sum(fn0 * n[f[:, 0]]) < 0:
        f = f[:, ::-1]
    return Surf(v, f, None, 0.0, n)


def grid_surf(P, uv=None, wrap=False, period=0.0, flip=False):
    """Quads over a grid of points P (nu, nv, 3). wrap closes the u direction; uv is then (nu + 1, nv, 2)."""
    nu, nv = P.shape[:2]
    cols = nu if wrap else nu - 1
    iu, iv = np.meshgrid(np.arange(cols), np.arange(nv - 1), indexing='ij')
    iu, iv = iu.ravel(), iv.ravel()
    iu2 = (iu + 1) % nu
    f = np.stack([iu * nv + iv, iu2 * nv + iv, iu2 * nv + iv + 1, iu * nv + iv + 1], axis=1)
    if uv is None:
        uv = grid_uv(P, wrap, period)
    t = np.stack([uv[iu, iv], uv[iu + 1, iv], uv[iu + 1, iv + 1], uv[iu, iv + 1]], axis=1)
    if flip:
        f, t = f[:, ::-1], t[:, ::-1]
    return Surf(P.reshape(-1, 3).copy(), f, t, period if wrap else 0.0)


def grid_uv(P, wrap, period):
    """Metres: u is the arc length along the widest row (scaled to the period), v the mean arc length along u-columns."""
    nu, nv = P.shape[:2]
    Q = np.concatenate([P, P[:1]], axis=0) if wrap else P
    rows = np.linalg.norm(np.diff(Q, axis=0), axis=2)
    total = rows.sum(axis=0)
    j = int(np.argmax(total))
    u = np.concatenate([[0.0], np.cumsum(rows[:, j])])
    if wrap and period > 0:
        u = u * period / u[-1]
    v = np.concatenate([np.zeros((nu, 1)), np.cumsum(np.linalg.norm(np.diff(P, axis=1), axis=2), axis=1)], axis=1).mean(axis=0)
    out = np.zeros((len(u), nv, 2))
    out[..., 0] = u[:, None]
    out[..., 1] = -v[None, :]
    return out


def tube(path, radii, seg=24, hint=(1, 0, 0), period=None, cap0=True, cap1=True, shape=None):
    """Sweep along path (n,3). radii: (n,) or (n, seg) or (n, 2) for flat sections. shape(phi) scales the section."""
    path = np.asarray(path, dtype=np.float64)
    n = len(path)
    T, N, B = transport(path, hint)
    phi = np.arange(seg) / seg * TAU
    radii = np.asarray(radii, dtype=np.float64)
    if radii.ndim == 1:
        ra = rb = np.repeat(radii[:, None], seg, axis=1)
    elif radii.shape[1] == 2 and seg != 2:
        ra, rb = np.repeat(radii[:, :1], seg, axis=1), np.repeat(radii[:, 1:], seg, axis=1)
    else:
        ra = rb = radii
    s = 1.0 if shape is None else shape(phi)[None, :]
    c1, c2 = (ra * s * np.cos(phi))[..., None], (rb * s * np.sin(phi))[..., None]
    P = path[:, None, :] + B[:, None, :] * c1 + N[:, None, :] * c2        # (n, seg, 3)
    L = arclen(path)
    per = float(np.max(np.linalg.norm(np.diff(np.concatenate([P, P[:, :1]], axis=1), axis=1), axis=2).sum(axis=1)))
    if period:
        per = max(1, round(per / period)) * period
    uv = np.zeros((seg + 1, n, 2))
    uv[..., 0] = (np.arange(seg + 1) / seg * per)[:, None]
    uv[..., 1] = L[None, :]
    Q = P.transpose(1, 0, 2)
    if cap0:
        Q = np.concatenate([np.repeat(path[None, :1], seg, axis=0), Q], axis=1)
        uv = np.concatenate([uv[:, :1], uv], axis=1)
    if cap1:
        Q = np.concatenate([Q, np.repeat(path[None, -1:], seg, axis=0)], axis=1)
        uv = np.concatenate([uv, uv[:, -1:]], axis=1)
    return grid_surf(Q, uv, True, per, flip=True)


def shell(P, thick, wrap, back=1.0, period=0.0, lift=0.0, taper=0, roll=5):
    """Cloth with thickness. P (nu, nv, 3), v runs towards the hem (last row), outward = the surface normal of the grid.
    The inner side is built for the last `back` fraction of the rows. lift raises the outer side, taper blends the lift
    in over that many first rows (for trims that lie on top of other cloth)."""
    g = grid_surf(P, np.zeros((P.shape[0] + 1, P.shape[1], 2)), wrap)
    N = g.n.reshape(P.shape)
    nv = P.shape[1]
    ramp = np.ones(nv)
    if taper:
        ramp[:taper + 1] = np.sin(np.linspace(0.0, 1.0, taper + 1) * math.pi / 2)
    out = P + N * (lift * ramp - (1 - ramp) * 0.1)[None, :, None]
    half = (thick + lift) / 2.0
    down = unit(P[:, -1] - P[:, -2])
    mid = out[:, -1] - N[:, -1] * half
    rows = [out[:, i] for i in range(nv)]
    for i in range(1, roll + 1):
        a = math.pi * i / (roll + 1)
        rows.append(mid + N[:, -1] * half * math.cos(a) + down * half * 0.9 * math.sin(a))
    first = int(round((nv - 1) * (1.0 - back)))
    for i in range(nv - 1, first - 1, -1):
        rows.append(P[:, i] - N[:, i] * thick)
    return grid_surf(np.stack(rows, axis=1), None, wrap, period)


def lathe(profile, seg=32, period=None):
    """Revolve a (r, z) profile around Z, from the bottom up."""
    p = np.asarray(profile, dtype=np.float64)
    a = np.arange(seg) / seg * TAU
    P = np.zeros((seg, len(p), 3))
    P[..., 0] = np.cos(a)[:, None] * p[None, :, 0]
    P[..., 1] = np.sin(a)[:, None] * p[None, :, 0]
    P[..., 2] = p[None, :, 1]
    per = TAU * p[:, 0].max()
    if period:
        per = max(1, round(per / period)) * period
    L = arclen(np.column_stack([p, np.zeros(len(p))]))
    uv = np.zeros((seg + 1, len(p), 2))
    uv[..., 0] = (np.arange(seg + 1) / seg * per)[:, None]
    uv[..., 1] = L[None, :]
    return grid_surf(P, uv, True, per)


def round_profile(pts, r=0.1, n=4):
    """Rounds the corners of a (r, z) polyline."""
    p = [vec(*q) for q in pts]
    out = [p[0]]
    for i in range(1, len(p) - 1):
        a, b, c = p[i - 1], p[i], p[i + 1]
        d1, d2 = min(r, np.linalg.norm(a - b) * 0.45), min(r, np.linalg.norm(c - b) * 0.45)
        s, e = b + unit(a - b) * d1, b + unit(c - b) * d2
        for k in range(n + 1):
            t = k / n
            out.append((1 - t) ** 2 * s + 2 * t * (1 - t) * b + t * t * e)
    out.append(p[-1])
    return np.array(out)


# =================================================== mesh assembly ===================================================

def decimate(v, f, target):
    """Collapse decimation through Blender's modifier. Returns vertices and triangles."""
    tris = len(f) * (f.shape[1] - 2)
    me = bpy.data.meshes.new("pg_tmp")
    me.from_pydata(v.tolist(), [], f.tolist())
    if tris > target:
        ob = bpy.data.objects.new("pg_tmp", me)
        bpy.context.scene.collection.objects.link(ob)
        mod = ob.modifiers.new("d", 'DECIMATE')
        mod.ratio = max(0.002, target / tris)
        mod.use_collapse_triangulate = True
        dg = bpy.context.evaluated_depsgraph_get()
        dg.update()
        low = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
        bpy.data.objects.remove(ob, do_unlink=True)
        bpy.data.meshes.remove(me)
        me = low
    me.calc_loop_triangles()
    nv = np.zeros(len(me.vertices) * 3)
    me.vertices.foreach_get("co", nv)
    t = np.zeros(len(me.loop_triangles) * 3, dtype=np.int32)
    me.loop_triangles.foreach_get("vertices", t)
    bpy.data.meshes.remove(me)
    return nv.reshape(-1, 3), t.reshape(-1, 3).astype(np.int64)


def box_uv(v, t):
    p = v[t]
    n = np.abs(np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0]))
    ax = np.argmax(n, axis=1)
    uv = np.zeros((len(t), 3, 2))
    for a, (i, j) in ((0, (1, 2)), (1, (0, 2)), (2, (0, 1))):
        m = ax == a
        uv[m] = p[m][:, :, [i, j]]
    return uv


class Builder:
    """Collects parts into one mesh with several material slots."""

    def __init__(self, name):
        self.name = name
        self.slots, self.v, self.t, self.m, self.uv, self.n = [], [], [], [], [], []
        self.count = 0
        self.report = []

    def add(self, surf, mat, tris=None, hard=False):
        target = None if tris is None else int(tris * QUALITY)
        dense = len(surf.f) * (surf.f.shape[1] - 2)
        if target is None or dense <= target:
            if surf.f.shape[1] == 4:
                t = np.concatenate([surf.f[:, [0, 1, 2]], surf.f[:, [0, 2, 3]]])
                uv = None if surf.uv is None else np.concatenate([surf.uv[:, [0, 1, 2]], surf.uv[:, [0, 2, 3]]])
            else:
                t, uv = surf.f, surf.uv
            v, n = surf.v, surf.n[t]
        else:
            v, t = decimate(surf.v, surf.f, target)
            tree = BVHTree.FromPolygons(surf.v.tolist(), surf.f.tolist(), all_triangles=False)
            hit = [tree.find_nearest(p) for p in v.tolist()]
            face = np.array([h[2] for h in hit])
            loc = np.array([h[0][:] for h in hit])
            w = 1.0 / (np.linalg.norm(surf.v[surf.f[face]] - loc[:, None, :], axis=2) + 1e-5) ** 2
            w /= w.sum(axis=1, keepdims=True)
            vn = unit((surf.n[surf.f[face]] * w[..., None]).sum(axis=1))
            n = vn[t]
            uv = None
            if surf.uv is not None:
                vuv = (surf.uv[face] * w[..., None]).sum(axis=1)
                uv = vuv[t]
                if surf.period > 0:
                    uv[..., 0] -= np.round((uv[..., 0] - uv[:, :1, 0]) / surf.period) * surf.period
        # drop slivers from collapsed caps
        p = v[t]
        area = np.linalg.norm(np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0]), axis=1)
        ok = area > 1e-7
        t, n = t[ok], n[ok]
        uv = box_uv(v, t) if uv is None else uv[ok]
        if hard:
            p = v[t]
            fn = unit(np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0]))
            n = np.repeat(fn[:, None], 3, axis=1)
        if mat not in self.slots:
            self.slots.append(mat)
        self.v.append(v)
        self.t.append(t + self.count)
        self.m.append(np.full(len(t), self.slots.index(mat)))
        self.uv.append(uv)
        self.n.append(n)
        self.count += len(v)
        self.report.append((mat, len(t)))

    def mesh(self, M, order=None):
        v, t = np.concatenate(self.v), np.concatenate(self.t)
        m, uv, n = np.concatenate(self.m), np.concatenate(self.uv), np.concatenate(self.n)
        # A custom normal must not face away from its triangle.
        p = v[t]
        fn = unit(np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0]))
        bad = (n * fn[:, None]).sum(axis=2) < 0.05
        n[bad] = unit(n[bad] + np.repeat(fn[:, None], 3, axis=1)[bad] * 1.0)
        slots = list(self.slots)
        if order:
            new = [s for s in order if s in slots] + [s for s in slots if s not in order]
            m = np.array([new.index(s) for s in slots])[m]
            slots = new
        used, inv = np.unique(t, return_inverse=True)
        v, t = v[used], inv.reshape(-1, 3)
        me = bpy.data.meshes.new(self.name)
        me.from_pydata(v.tolist(), [], t.tolist())
        for s in slots:
            me.materials.append(material(M, s))
        me.polygons.foreach_set("material_index", m.astype(np.int32))
        me.polygons.foreach_set("use_smooth", np.ones(len(t), dtype=bool))
        layer = me.uv_layers.new(name="UVMap")
        layer.data.foreach_set("uv", uv.reshape(-1).astype(np.float32))
        me.update()
        me.normals_split_custom_set(n.reshape(-1, 3).tolist())
        me["made_by_map_script"] = True
        return me


COLORS = {
    "Giant Robe": ((0.30, 0.14, 0.50), 0.85), "Giant Robe Trim": ((0.62, 0.36, 0.08), 0.7),
    "Giant Lining": ((0.40, 0.05, 0.12), 0.85),
    "Giant Skin": ((0.40, 0.58, 0.30), 0.7), "Giant Hat": ((0.17, 0.08, 0.30), 0.9),
    "Giant Beard": ((0.85, 0.85, 0.80), 0.8), "Giant Gold": ((0.85, 0.62, 0.12), 0.4),
    "Giant Eye": ((0.98, 0.90, 0.30), 0.3), "Giant Nails": ((0.80, 0.72, 0.45), 0.5),
    "Giant Mouth": ((0.10, 0.015, 0.03), 0.6), "Giant Belt Leather": ((0.24, 0.12, 0.06), 0.6),
    "Potion Red": ((0.90, 0.10, 0.08), 0.15), "Potion Blue": ((0.10, 0.35, 0.95), 0.15),
    "Potion Yellow": ((0.98, 0.82, 0.10), 0.15), "Potion Green": ((0.20, 0.80, 0.15), 0.15),
    "Potion White": ((0.90, 0.95, 1.00), 0.15), "Potion Cork": ((0.45, 0.30, 0.15), 0.85),
    "Potion Held": ((0.90, 0.10, 0.08), 0.15),
    "Arm Sleeve": ((0.25, 0.33, 0.42), 0.9), "Arm Leather": ((0.30, 0.17, 0.09), 0.6),
    "Arm Skin": ((0.80, 0.55, 0.42), 0.6),
}


def material(M, name):
    rgb, rough = COLORS[name]
    return M(name, rgb, rough)


# =================================================== robe ============================================================

def robe_radius(a, z):
    """Radius of the robe's cloth at angle a (radians, -90 degrees = front) and height z, folds included."""
    r = curve1([(-3, 10.5), (0, 10.4), (3, 10.0), (5, 9.5), (7, 8.95), (9, 8.35), (11, 7.65), (12, 7.5), (13.1, 7.7),
                (14.6, 8.1), (17, 8.1), (20, 7.5), (23, 6.7), (26, 6.0), (28.5, 5.0)], z)
    front = np.clip(-np.sin(a), 0, 1)
    side = np.abs(np.cos(a))
    r = r + 0.6 * front * np.exp(-((z - 15.5) / 3.5) ** 2)                      # belly
    r = r * (1.0 + 0.06 * side * sstep(18, 25, z) - 0.10 * (1 - side) * sstep(19, 26, z))
    # Skirt: thirteen heavy folds with tight creases that open towards the hem, finer gathers right under the belt.
    w = a + 0.10 * np.sin(2 * a + 0.7) + 0.055 * np.sin(5 * a + 1.9 + 0.12 * z) + 0.012 * (z - 4) * np.sin(3 * a + 0.4)
    low = sstep(12.2, 3.5, z)
    f = (np.cos(6.5 * w) ** 2 + 0.003) ** 0.42
    g = (np.cos(15.0 * w + 0.6) ** 2 + 0.01) ** 0.4
    r = r + (f - 0.70) * (0.35 + 1.35 * low) * sstep(12.0, 10.6, z)
    r = r + (g - 0.6) * 0.40 * sstep(12.1, 11.2, z) * sstep(5.0, 10.0, z)
    # Above the belt: gathers that bulge over it and run up as long uneven pleats, then pulls from the shoulders.
    w2 = a + 0.06 * np.sin(3 * a + 1.0 + 0.10 * z) + 0.03 * np.sin(7 * a + 0.25 * z)
    h = (np.cos(10.0 * w2 + 1.2) ** 2 + 0.006) ** 0.42
    h2 = (np.cos(5.0 * w2 + 0.2) ** 2 + 0.006) ** 0.42
    r = r + (h - 0.6) * 0.60 * sstep(12.0, 13.2, z) * sstep(18.5, 13.5, z)
    r = r + (h2 - 0.6) * 0.75 * sstep(13.0, 17.0, z) * sstep(27.0, 21.0, z)
    pull = np.sin(1.15 * (z + 4.2 * np.abs(np.sin(0.5 * (a + math.pi / 2)))) + 1.3 * np.sin(3 * a))
    r = r + 0.16 * pull * sstep(13.5, 17.0, z) * sstep(27.0, 22.0, z)
    return r


def robe_point(a, z, off=0.0):
    r = robe_radius(a, z) + off
    return np.stack([r * np.cos(a), r * np.sin(a) - 0.25 * sstep(8, 16, z), z * np.ones_like(a)], axis=-1)


def slit(z):
    """Half width (radians) of the open front of the robe at height z."""
    return np.radians(4.0 + 12.5 * sstep(11.5, 1.0, z))


FRONT = -math.pi / 2


def robe_patch(a0, a1, z0, z1, nu, nv, off=0.0):
    """Grid on the robe; a0 and a1 may be functions of z."""
    z = np.linspace(z0, z1, nv)
    s = np.linspace(0.0, 1.0, nu)[:, None]
    lo = a0(z) if callable(a0) else np.full(nv, a0)
    hi = a1(z) if callable(a1) else np.full(nv, a1)
    a = lo[None, :] + (hi - lo)[None, :] * s
    return robe_point(a, np.repeat(z[None, :], nu, axis=0), off)


def pillow(P, height, sink=0.12, edge=0.16, axis=(0.0, 0.0), rim=(True, True)):
    """A raised band on top of a grid, rounded down to below the surface at its borders (rim: along u, along v).
    axis is a point (x, y) inside the body, to tell which way is out."""
    nu, nv = P.shape[:2]
    N = grid_surf(P, np.zeros((nu, nv, 2))).n.reshape(P.shape)
    if np.sum(N[..., :2] * (P[..., :2] - np.asarray(axis))) < 0:
        P, N = P[::-1], -N[::-1]
    s = np.linspace(0, 1, nu)[:, None]
    t = np.linspace(0, 1, nv)[None, :]

    def e(x, frac):
        d = np.clip(np.minimum(x, 1 - x) / frac, 0, 1)
        return np.sqrt(np.clip(1 - (1 - d) ** 2, 0, 1))
    h = (e(s, edge) if rim[0] else 1.0) * (e(t, edge) if rim[1] else 1.0) * np.ones((nu, nv)) * (height + sink) - sink
    return grid_surf(P + N * h[..., None])


def build_robe(b):
    nz = 120
    # Outer robe, open in front below the belt. The edges turn inwards.
    z = np.concatenate([np.linspace(-2.0, 12.0, 70), np.linspace(12.2, 28.0, 60)])
    nz = len(z)
    nu = 520
    s = np.linspace(0.0, 1.0, nu)
    w = np.where(z < 11.6, slit(z), 0.0005)
    a = FRONT + w[None, :] + (TAU - 2 * w)[None, :] * s[:, None]
    Z = np.repeat(z[None, :], nu, axis=0)
    P = robe_point(a, Z)
    edge = np.minimum(s, 1 - s) * TAU * 8.0                     # metres from the opening
    tuck = (1 - np.clip(edge / 0.5, 0, 1)) ** 2 * 0.7 - 0.16 * np.exp(-((edge - 0.75) / 0.5) ** 2)
    tuck = tuck[:, None] * sstep(12.0, 11.0, Z)
    P[..., 0] -= np.cos(a) * tuck
    P[..., 1] -= np.sin(a) * tuck
    uv = np.zeros((nu, nz, 2))
    uv[..., 0] = s[:, None] * 52.0
    uv[..., 1] = Z + (1 - sstep(0, 12, Z)) * 0.0
    b.add(grid_surf(P, uv), "Giant Robe", 8500)

    # Lining panel behind the opening, with its own softer folds.
    z = np.linspace(-2.0, 12.0, 50)
    s = np.linspace(-1, 1, 60)
    w = slit(z) + math.radians(6.0)
    a = FRONT + s[:, None] * w[None, :]
    r = curve1([(-3, 9.3), (3, 8.95), (7, 8.05), (9.5, 7.45), (12, 7.2)], z)[None, :]
    fold = (np.cos(s * 5.2 + 0.35)[:, None] ** 2 + 0.01) ** 0.4
    r = r + fold * (0.15 + 0.5 * sstep(12, 3, z))[None, :]
    P = np.stack([r * np.cos(a), r * np.sin(a) - 0.1, np.repeat(z[None, :], 60, axis=0)], axis=-1)
    uv = np.zeros((60, 50, 2))
    uv[..., 0], uv[..., 1] = s[:, None] * 3.0, z[None, :]
    b.add(grid_surf(P, uv), "Giant Lining", 420)

    # Gold borders: down both edges of the opening and around the hem.
    def along(m):
        return lambda zz: FRONT + m / 8.8 + math.copysign(1, m) * slit(zz)
    for side in (1, -1):
        b.add(pillow(robe_patch(along(side * 0.2), along(side * 1.6), 11.3, 0.5, 14, 70), 0.16), "Giant Robe Trim", 620)
        b.add(pillow(robe_patch(along(side * 1.75), along(side * 2.1), 11.3, 0.5, 6, 60), 0.16, edge=0.4), "Giant Gold", 260)
    wz = float(slit(np.array([4.6]))[0]) + 1.6 / 9.0
    for z0, z1, hgt, mat, tri in ((4.2, 6.0, 0.17, "Giant Robe Trim", 1900), (6.25, 6.65, 0.17, "Giant Gold", 900)):
        b.add(pillow(robe_patch(FRONT + wz, FRONT + TAU - wz, z0, z1, 420, 12), hgt, edge=0.25, rim=(False, True)), mat, tri)


# =================================================== belt, pouches, belt bottles ======================================

def belt_path(a, z):
    return robe_point(a, z)


def build_belt(b):
    n = 260
    a = np.arange(n) / n * TAU
    sag = 12.0 - 0.45 * np.clip(-np.sin(a), 0, 1) ** 2 + 0.12 * np.sin(2 * a + 1)
    # Section: (outward, up) around a broad strap with raised seams near both edges.
    sec = [(-0.5, -0.95), (0.18, -1.02), (0.40, -0.95), (0.46, -0.82), (0.36, -0.70), (0.38, -0.62), (0.44, -0.3), (0.45, 0.0),
           (0.44, 0.3), (0.38, 0.62), (0.36, 0.70), (0.46, 0.82), (0.40, 0.95), (0.18, 1.02), (-0.5, 0.95)]
    r = np.maximum(7.75 + 0.35 * np.clip(-np.sin(a), 0, 1), 0)
    P = np.zeros((n, len(sec), 3))
    for j, (o, u) in enumerate(sec):
        P[:, j, 0] = (r + o) * np.cos(a)
        P[:, j, 1] = (r + o) * np.sin(a) - 0.1
        P[:, j, 2] = sag + u
    b.add(grid_surf(P, None, True, 50.0), "Giant Belt Leather", 1100)

    front = vec(0.0, -8.75, 11.55)
    tilt = rot('X', 90 - 4)            # local x right, y up, z towards the viewer

    def buckle(P):
        q = np.abs(P[:, :2])
        outer = rbox(P, (0, 0, 0), (2.35, 1.95, 0.33), 0.30)
        # cut corners give the heavy octagonal frame
        outer = smax(outer, (q[:, 0] + q[:, 1]) - 3.55, 0.15)
        inner = np.maximum(rbox(P, (0, 0, 0), (1.45, 1.10, 2.0), 0.25), (q[:, 0] + q[:, 1]) - 2.2)
        d = smax(outer, -inner, 0.16)
        rim = np.abs(outer + 0.36) - 0.07
        d = smax(d, -np.maximum(rim, 0.22 - P[:, 2]), 0.06)
        for x, y in ((1.9, 0), (-1.9, 0), (0, 1.53), (0, -1.53)):
            d = smin(d, ball(P, (x, y, 0.3), 0.26), 0.05)
        return d
    b.add(sdf_surf(buckle, (-2.7, -2.3, -0.7), (2.7, 2.3, 0.9), 0.075).moved(tilt, front), "Giant Gold", 1300)

    def prong(P):
        return chain(P, [(-1.75, 0, 0.2), (-1.2, 0, 0.5), (0.6, 0, 0.55), (1.75, 0, 0.42), (2.15, 0, 0.36)], [0.3, 0.27, 0.25, 0.2, 0.12], 0.05)
    b.add(sdf_surf(prong, (-2.3, -0.5, -0.4), (2.5, 0.5, 1.1), 0.07).moved(tilt, front), "Giant Gold", 220)

    # Loose belt tongue hanging to his left of the buckle.
    path = spline([(1.9, -8.95, 11.6), (3.1, -8.95, 11.35), (3.9, -8.9, 10.2), (4.15, -8.95, 8.6), (4.35, -9.1, 7.2)], 26)
    wid = np.full(26, 0.62)
    wid[-4:] = [0.6, 0.5, 0.32, 0.05]
    b.add(tube(path, np.column_stack([wid, np.full(26, 0.13)]), 16, hint=(0.2, -1, 0)), "Giant Belt Leather", 240)

    # Pouches.
    for deg, sx, sy in ((-22, 1.45, 1.5), (-160, 1.7, 1.25), (35, 1.3, 1.5), (110, 1.6, 1.6)):
        a = math.radians(deg)
        base = robe_point(np.array(a), np.array(9.9))
        c = base + vec(math.cos(a), math.sin(a), 0) * 0.55
        R = np.stack([vec(-math.sin(a), math.cos(a), 0), vec(0, 0, 1), vec(math.cos(a), math.sin(a), 0)], axis=1)

        def bag(P):
            d = ell(P, (0, -0.25, 0), (sx, sy, 0.95))
            d = smin(d, rbox(P, (0, 0.55, -0.1), (sx * 0.8, 0.8, 0.6), 0.4), 0.5)
            return d + 0.05 * fbm(P * 1.1 + deg, 2)

        def flap(P):
            d = np.abs(bag(P) - 0.10) - 0.09
            cut = P[:, 1] - 0.25 + 0.55 * (1 - (P[:, 0] / sx) ** 2)
            return smax(smax(d, -cut, 0.08), -(P[:, 2] + 0.1), 0.1)
        b.add(sdf_surf(bag, (-sx - .3, -sy - .6, -1.2), (sx + .3, 1.6, 1.3), 0.11).moved(R, c), "Giant Belt Leather", 300)
        b.add(sdf_surf(flap, (-sx - .4, -1.2, -0.6), (sx + .4, 1.8, 1.4), 0.10).moved(R, c), "Giant Belt Leather", 380)
        b.add(sdf_surf(lambda P: ell(P, (0, 0, 0), (0.3, 0.3, 0.2)), (-.4,) * 3, (.4,) * 3, 0.08).moved(R, c + R @ vec(0, -0.05, 1.12)),
              "Giant Gold", 60)


FLASKS = {
    # (r, z) profiles for a glass radius of 1; neck upwards
    "round": [(0.0, -0.94), (0.30, -0.95), (0.42, -0.90), (0.62, -0.78), (0.86, -0.50), (0.98, -0.16), (0.99, 0.12), (0.90, 0.42), (0.70, 0.70),
              (0.48, 0.88), (0.36, 1.02), (0.315, 1.20), (0.30, 1.45), (0.30, 1.62)],
    "cone": [(0.0, -0.96), (0.80, -0.96), (0.96, -0.90), (1.02, -0.76), (0.98, -0.60), (0.80, -0.20), (0.58, 0.30), (0.40, 0.75),
             (0.33, 1.00), (0.30, 1.25), (0.30, 1.62)],
    "squat": [(0.0, -0.80), (0.45, -0.82), (0.78, -0.74), (1.02, -0.45), (1.06, -0.10), (0.94, 0.28), (0.66, 0.56), (0.42, 0.72), (0.33, 0.90),
              (0.30, 1.20), (0.30, 1.62)],
}


def build_bottle(b, kind, pos, r, glass, seg=26, flip=False, neck=1.62, tri=1.0):
    """A glass flask with a thick lip, a cork and a cord around the neck. neck = height of the neck's end in glass radii."""
    p = np.array(FLASKS[kind])
    p = np.column_stack([p[:, 0], np.where(p[:, 1] > 0.95, 0.95 + (p[:, 1] - 0.95) * (neck - 0.95) / 0.67, p[:, 1])])
    body = spline(np.column_stack([p, np.zeros(len(p))]), 30)[:, :2]
    body[:, 0] = np.maximum(body[:, 0], 0)
    lip = [(0.36, neck + 0.01), (0.43, neck + 0.05), (0.445, neck + 0.12), (0.42, neck + 0.19), (0.34, neck + 0.215), (0.24, neck + 0.20), (0.22, neck + 0.1)]
    prof = np.vstack([body, np.array(lip)]) * r
    R = rot('X', 180) if flip else None
    b.add(lathe(prof, seg).moved(R, pos), glass, 900 * tri)
    cork = round_profile([(0.0, neck + 0.08), (0.235, neck + 0.08), (0.29, neck + 0.46), (0.0, neck + 0.48)], 0.06, 3) * r
    b.add(lathe(cork, max(12, seg // 2)).moved(R, pos), "Potion Cork", 140 * tri)
    for k, z0 in enumerate((1.02, 1.12)):
        rr = (0.385 if k == 0 else 0.365) * r
        a = np.arange(20) / 20 * TAU
        path = np.column_stack([np.cos(a) * rr, np.sin(a) * rr, np.full(20, z0 * r)])
        path = np.vstack([path, path[:1]])
        b.add(tube(path, np.full(21, 0.055 * r), 6, hint=(0, 0, 1), cap0=False, cap1=False).moved(R, pos), "Potion Cork", 90 * tri)


def build_belt_bottles(b):
    for deg, mat, kind in ((-118.0, "Potion Yellow", "round"), (-90.0, "Potion Green", "cone"), (-62.0, "Potion White", "squat")):
        a = math.radians(deg)
        out = vec(math.cos(a), math.sin(a), 0)
        pos = out * 9.4 + vec(0, 0, 9.2)
        build_bottle(b, kind, pos, 1.5, mat, 22, neck=1.42, tri=0.75)
        # Leather strap: down from the belt on both sides of the neck, and a collar around it.
        side = vec(-out[1], out[0], 0)
        top = out * 8.6 + vec(0, 0, 11.9)
        for s in (-1, 1):
            path = spline([top + side * s * 0.55, pos + vec(0, 0, 2.2) + side * s * 0.80 - out * 0.1, pos + vec(0, 0, 1.45) + side * s * 0.62,
                           pos + vec(0, 0, 0.75) + side * s * 1.22, pos + vec(0, 0, -0.3) + side * s * 1.52,
                           pos + vec(0, 0, -1.3) + side * s * 0.75, pos + vec(0, 0, -1.52)], 22)
            rad = np.column_stack([np.full(22, 0.20), np.full(22, 0.08)])
            b.add(tube(path, rad, 8, hint=side * s), "Giant Belt Leather", 130)
        t = np.arange(21) / 20 * TAU
        c = pos + vec(0, 0, 1.52)
        path = c + np.outer(np.cos(t), out) * 0.60 + np.outer(np.sin(t), side) * 0.60
        b.add(tube(path, np.column_stack([np.full(21, 0.2), np.full(21, 0.09)]), 8, hint=out, cap0=False, cap1=False), "Giant Belt Leather", 120)


# =================================================== mantle and collar ===============================================

def support(P):
    d = ell(P, (0, -0.2, 20.5), (8.3, 7.9, 8.6))
    d = smin(d, ell(P, (0, 1.8, 25.8), (5.0, 5.0, 4.4)), 1.5)
    for s in (-1, 1):
        d = smin(d, ball(P, (s * 5.7, 0.0, 26.3), 3.95), 1.3)
    return d


def drape(nu, nv, length, start=3.1):
    """Cloth hanging over the shoulders: for every angle, follow the support outwards, then fall straight down."""
    a = np.arange(nu) / nu * TAU
    rho = np.arange(start, 11.5, 0.12)
    A, RH = np.meshgrid(a, rho, indexing='ij')
    X, Y = RH * np.cos(A), RH * np.sin(A)
    z = np.full(X.shape, 34.0)
    for _ in range(60):
        d = support(np.stack([X, Y, z], axis=-1).reshape(-1, 3)).reshape(X.shape)
        z = z - np.clip(d, -1, 1.5)
    out = np.zeros((nu, nv, 3))
    ext = np.max(length) + 0.5
    raw = []
    for i in range(nu):
        pts = [(rho[0], z[i, 0])]
        j = 1
        while j < len(rho) and (z[i, j] - z[i, j - 1]) / 0.12 > -2.2 and z[i, j] > 12:
            pts.append((rho[j], z[i, j]))
            j += 1
        r0, z0 = pts[-1]
        for k in range(1, 130):
            pts.append((r0 + 0.030 * k, z0 - 0.15 * k))
        pts = np.array(pts)
        L = arclen(np.column_stack([pts, np.zeros(len(pts))]))
        s = np.linspace(0, ext, 100)
        raw.append(np.column_stack([np.interp(s, L, pts[:, 0]), np.interp(s, L, pts[:, 1])]))
    raw = np.array(raw)
    k = np.exp(-np.linspace(-2, 2, 2 * (nu // 45) + 1) ** 2)
    k /= k.sum()
    h = len(k) // 2
    ext_raw = np.concatenate([raw[-h:], raw, raw[:h]], axis=0)
    sm = sum(w * ext_raw[j:j + nu] for j, w in enumerate(k))
    s = np.linspace(0, ext, 100)
    for i in range(nu):
        si = np.linspace(0, length[i], nv)
        r, zz = np.interp(si, s, sm[i, :, 0]), np.interp(si, s, sm[i, :, 1])
        out[i, :, 0], out[i, :, 1], out[i, :, 2] = r * math.cos(a[i]), r * math.sin(a[i]), zz
    return a, out


def build_mantle(b):
    nu, nv = 360, 44
    a = np.arange(nu) / nu * TAU
    sn = np.sin(a)
    fb = np.where(sn < 0, 1.0, 0.0)

    def layer(side_len, front_len, back_len, off, folds, depth, dag, phase):
        pw = np.abs(sn) ** 1.6
        L = side_len + (np.where(sn < 0, front_len, back_len) - side_len) * pw
        if dag:
            tooth = np.abs(((a / TAU * dag) % 1.0) - 0.5) * 2.0          # 0 at the tip, 1 between two tips
            L = L - 1.5 * tooth ** 1.2
        _, P = drape(nu, nv, L)
        s = np.linspace(0, 1, nv)[None, :]
        w = a + 0.07 * np.sin(3 * a + phase)
        f = ((np.cos(folds / 2.0 * w + phase) ** 2 + 0.006) ** 0.38 - 0.6)[:, None]
        radial = np.stack([np.cos(a), np.sin(a), np.zeros(nu)], axis=1)[:, None, :]
        P = P + radial * (f * depth * s ** 1.5 + off)[..., None]
        P[..., 2] += off * 0.8
        return P

    low = layer(7.4, 11.4, 13.4, 0.10, 22, 0.95, 22, 0.4)
    b.add(shell(low, 0.28, True, back=0.5, period=52.0), "Giant Hat", 4200)
    b.add(shell(low[:, -7:], 0.40, True, back=1.0, period=52.0, lift=0.14, taper=2), "Giant Robe Trim", 2600)
    top = layer(4.9, 7.4, 8.4, 0.55, 16, 0.75, 0, 1.7)
    b.add(shell(top, 0.30, True, back=0.4, period=44.0), "Giant Robe", 3000)
    b.add(shell(top[:, -8:], 0.44, True, back=1.0, period=44.0, lift=0.18, taper=2), "Giant Gold", 1700)

    # Stand-up collar behind the head, open in front.
    nu, nv = 120, 26
    s = np.linspace(-1, 1, nu)
    ang = math.pi / 2 + s * math.radians(128)
    t = np.linspace(0, 1, nv)[None, :]
    hgt = (4.6 - 2.7 * np.abs(s) ** 2.4)[:, None]
    wave = 0.22 * np.sin(s * 9.0)[:, None] * t
    r = 4.0 + 2.9 * t ** 1.5 + wave
    P = np.stack([r * np.cos(ang)[:, None] * 1.08, 0.2 + r * np.sin(ang)[:, None] * 0.95, 29.0 + hgt * t], axis=-1)
    P = P[::-1]
    b.add(shell(P, 0.3, False, back=1.0), "Giant Robe", 800)
    b.add(shell(P[:, -5:], 0.42, False, back=1.0, lift=0.14, taper=1), "Giant Gold", 600)

    # Clasp: two gold discs on the collar bones joined by a chain that disappears under the beard.
    for sx in (-1, 1):
        c = vec(sx * 3.7, -5.3, 27.6)
        R = frame((sx * 0.45, -0.8, 0.45))

        def disc(P):
            d = rbox(P * vec(1, 1, 1), (0, 0, 0), (1.05, 1.05, 0.3), 0.25)
            d = smax(d, np.hypot(P[:, 0], P[:, 1]) - 1.0, 0.15)
            d = smin(d, ring(P, (0, 0, 0.25), 0.82, 0.14), 0.05)
            return smin(d, ball(P, (0, 0, 0.2), 0.42), 0.06)
        b.add(sdf_surf(disc, (-1.2, -1.2, -0.5), (1.2, 1.2, 0.8), 0.08).moved(R, c), "Giant Gold", 330)


# =================================================== sleeves and hands ===============================================

def sleeve(path, radii, seg, folds_at, droop=0.0, seed=0):
    """Cloth tube with compression wrinkles. Returns the grid (seg, n, 3) from the shoulder to the open end."""
    n = len(path)
    T, N, B = transport(path, (0, 0, 1))
    phi = np.arange(seg) / seg * TAU
    t = np.linspace(0, 1, n)
    r = np.repeat(np.asarray(radii)[:, None], seg, axis=1)
    L = arclen(path)
    # long folds that open towards the end
    f = (np.cos(4.5 * phi[None, :] + 1.2 * np.sin(phi[None, :] * 2) + 0.8 * t[:, None] + seed) ** 2 + 0.006) ** 0.38 - 0.6
    r = r + f * (0.12 + 0.75 * t[:, None] ** 2.2)
    # compression wrinkles around the joints
    for c, width, amp, k in folds_at:
        e = np.exp(-((L[:, None] - c) / width) ** 2)
        wob = L[:, None] + 0.55 * np.sin(phi[None, :] * 2 + c) + 0.25 * np.sin(phi[None, :] * 3 + 1.7 * c)
        r = r + amp * e * ((np.cos(wob * k) ** 2 + 0.01) ** 0.42 - 0.6)
    P = path[:, None, :] + (B[:, None, :] * np.cos(phi)[None, :, None] + N[:, None, :] * np.sin(phi)[None, :, None]) * r[..., None]
    if droop:
        low = np.clip(-(P - path[:, None, :])[..., 2] / np.maximum(r, 0.1), 0, 1)
        P[..., 2] -= droop * low ** 1.5 * sstep(0.45, 1.0, t)[:, None]
    return P.transpose(1, 0, 2)[::-1]


def add_sleeve(b, P, cuff_rows, tri):
    """Sleeve, turned cuff, gold piping and a dark inside."""
    period = 20.0
    b.add(shell(P, 0.3, True, back=0.45, period=period), "Giant Robe", tri)
    nv = P.shape[1]
    cuff = P[:, nv - cuff_rows:]
    axis = unit((P[:, -1].mean(axis=0) - P[:, -cuff_rows].mean(axis=0)))
    # The turned cuff is wider than the sleeve and flares back towards the elbow.
    n = grid_surf(cuff, np.zeros((cuff.shape[0] + 1, cuff.shape[1], 2)), True).n.reshape(cuff.shape)
    s = np.linspace(0, 1, cuff_rows)[None, :, None]
    cuff = cuff + n * (0.28 + 0.50 * (1 - s) ** 2) + axis * 0.15 * s
    b.add(shell(cuff, 0.85, True, back=1.0, period=period, lift=0.02, taper=1), "Giant Hat", tri * 0.42)
    for c in (cuff[:, 0] + n[:, 0] * 0.02, cuff[:, -1] - n[:, -1] * 0.05 + axis * 0.12):
        c = np.vstack([c, c[:1]])
        b.add(tube(c[::2], np.full(len(c[::2]), 0.25), 7, hint=axis, cap0=False, cap1=False), "Giant Gold", tri * 0.17)
    # inside: a dark disc a little way in, so nobody sees through the arm
    k = int(nv * 0.60)
    inner = P[:, k]
    c = inner.mean(axis=0)
    disc = np.stack([inner + (c - inner) * 0.06, inner + (c - inner) * 0.55, np.repeat(c[None], len(inner), axis=0)], axis=1)
    b.add(grid_surf(disc, None, True, period), "Giant Lining", 160)


GRIP = {
    # finger: knuckle, middle joint, end joint, tip (x to his left, y back, z up the bottle neck), radii
    "index": ([(-1.75, 0.85, 1.42), (-1.62, -1.12, 1.46), (-0.15, -1.78, 1.40), (0.85, -1.30, 1.30)], [0.66, 0.60, 0.52, 0.42]),
    "middle": ([(-1.85, 0.85, 0.45), (-1.75, -1.22, 0.47), (-0.10, -1.92, 0.44), (1.10, -1.35, 0.42)], [0.68, 0.62, 0.54, 0.44]),
    "ring": ([(-1.80, 0.85, -0.50), (-1.70, -1.15, -0.52), (-0.12, -1.84, -0.50), (0.98, -1.32, -0.46)], [0.65, 0.59, 0.52, 0.42]),
    "pinky": ([(-1.62, 0.90, -1.38), (-1.55, -0.90, -1.40), (-0.25, -1.55, -1.36), (0.65, -1.20, -1.28)], [0.58, 0.50, 0.44, 0.36]),
    "thumb": ([(0.55, 1.70, -0.75), (1.75, 0.95, 0.20), (2.00, -0.75, 0.95), (0.95, -2.12, 1.18)], [0.80, 0.70, 0.62, 0.48]),
}


def grip_hand(wrist, r_wrist=1.15):
    """Fist around a vertical neck at the origin, as a distance field. wrist: where the forearm goes."""
    wrist = vec(*wrist)

    def fn(P):
        d = rbox(P, (-0.62, 1.55, 0.0), (1.35, 0.72, 1.75), 0.62, rot('Z', -12))
        d = smin(d, ell(P, (0.55, 1.55, -0.55), (1.0, 0.85, 1.15)), 0.5)
        mid = vec(-0.25, 1.75, 0.0) * 0.55 + wrist * 0.45
        d = smin(d, chain(P, [(-0.25, 1.75, 0.0), mid, wrist], [1.25, r_wrist * 1.02, r_wrist], 0.3), 0.6)
        fingers = None
        for name, (pts, rad) in GRIP.items():
            c = chain(P, pts, rad, 0.06)
            for j in (0, 1, 2):         # knobbly joints
                c = smin(c, ball(P, vec(*pts[j]) + (vec(*pts[j]) * vec(1, 1, 0)) * 0.05, rad[j] * 1.12), 0.12)
            if name == "thumb":
                d = smin(d, c, 0.35)
            else:
                fingers = c if fingers is None else smin(fingers, c, 0.10)
        d = smin(d, fingers, 0.28)
        # tendons on the back of the hand
        for name in ("index", "middle", "ring", "pinky"):
            k = vec(*GRIP[name][0][0]) + vec(-0.15, 0.1, 0)
            d = smin(d, cone(P, k, vec(-0.8, 2.25, k[2] * 0.45), 0.30, 0.14), 0.25)
        d = d + 0.035 * fbm(P * 1.6, 3)
        # creases at the joints
        for name, (pts, rad) in GRIP.items():
            for j in (1, 2):
                p = vec(*pts[j]) * vec(1.06, 1.06, 1)
                d = d + 0.05 * np.exp(-(np.linalg.norm(P - p, axis=1) / 0.22) ** 2)
        return d
    return fn


def nails(b, xf, tri=46):
    for name, (pts, rad) in GRIP.items():
        e, t = vec(*pts[-2]), vec(*pts[-1])
        d = unit(t - e)
        out = unit((t * vec(1, 1, 0)) - d * (t * vec(1, 1, 0)).dot(d))
        R = np.stack([np.cross(d, out), d, out], axis=1)
        r = rad[-1]
        s = sdf_surf(lambda P: smax(ell(P, (0, 0.10, 0), (r * 0.80, r * 1.35, r * 0.42)), -(P[:, 1] + r * 0.85), 0.05), (-.7, -.9, -.4), (.7, .9, .4), 0.07)
        b.add(xf(s.moved(R, t + out * r * 0.78 + d * r * 0.25)), "Giant Nails", tri)


def build_arm(b):
    """The raised arm, in world coordinates; the caller shifts it to the shoulder."""
    S = vec(*SHOULDER)
    P0 = spline([S + vec(1.2, 0.2, -0.4), S, (-9.3, -0.7, 27.4), (-12.3, -1.6, 30.2), (-13.6, -2.1, 33.6), (-14.25, -2.55, 36.6)], 70)
    L = arclen(P0)
    r = curve1([(0, 2.9), (1.4, 3.25), (4, 3.05), (7, 2.65), (9.5, 2.5), (12.5, 2.6), (L[-1], 3.25)], L)
    P = sleeve(P0, r, 120, [(7.6, 1.5, 0.75, 2.4), (3.0, 1.3, 0.45, 2.1)], 0.0, 0.5)
    # closed, rounded shoulder end
    cap = P[:, 0].mean(axis=0)
    P = np.concatenate([np.repeat((cap + vec(0.9, 0.1, -0.2))[None, None], 120, axis=0), P], axis=1)
    add_sleeve(b, P, 12, 3000)

    grip = vec(BOTTLE[0], BOTTLE[1], 41.45)
    wrist = vec(-14.75, -2.95, 37.9) - grip
    hand = grip_hand(wrist)

    def arm(Q):
        d = hand(Q)
        return smin(d, chain(Q, [wrist, vec(-14.35, -2.6, 36.2) - grip, vec(-13.7, -2.2, 33.6) - grip], [1.12, 1.35, 1.6], 0.3), 0.3)
    b.add(sdf_surf(arm, (-3.2, -3.0, -8.2), (3.4, 5.2, 2.9), 0.105).moved(None, grip), "Giant Skin", 3600)
    nails(b, lambda s: s.moved(None, grip))
    # leather wrist wraps
    for i, f in enumerate((0.15, 0.42, 0.70, 0.95)):
        c = mix(grip + wrist, vec(-14.35, -2.6, 36.2), f)
        R = frame(vec(-14.35, -2.6, 36.2) - (grip + wrist)) @ rot('X', 10 * (-1) ** i)
        t = np.arange(29) / 28 * TAU
        rr = mix(1.16, 1.40, f)
        path = c + (np.column_stack([np.cos(t) * rr, np.sin(t) * rr, 0 * t]) @ R.T)
        b.add(tube(path, np.column_stack([np.full(29, 0.30), np.full(29, 0.13)]), 8, hint=(path[0] - c), cap0=False, cap1=False), "Giant Belt Leather", 150)


def build_left_arm(b):
    P0 = spline([(4.2, 0.2, 26.0), (5.5, 0.0, 26.5), (8.6, 0.2, 25.6), (11.2, 0.0, 22.4), (12.4, -1.8, 18.8), (12.5, -4.6, 16.2), (12.4, -6.6, 15.1)], 80)
    L = arclen(P0)
    r = curve1([(0, 2.9), (1.4, 3.25), (4, 3.0), (7, 2.6), (10, 2.45), (12.5, 2.5), (L[-1], 3.0)], L)
    P = sleeve(P0, r, 120, [(8.8, 1.7, 0.75, 2.4), (3.2, 1.3, 0.45, 2.1)], 1.9, 2.1)
    cap = P[:, 0].mean(axis=0)
    P = np.concatenate([np.repeat((cap + vec(-0.9, 0.1, -0.2))[None, None], 120, axis=0), P], axis=1)
    add_sleeve(b, P, 12, 3000)
    grip = vec(12.3, -10.2, 12.55)
    wrist = (vec(12.45, -7.3, 14.6) - grip) * vec(-1, 1, 1)
    hand = grip_hand(wrist)

    def arm(Q):
        return smin(hand(Q), chain(Q, [wrist, wrist + vec(0.0, 2.2, 1.0), wrist + vec(0.0, 5.0, 2.8)], [1.12, 1.35, 1.5], 0.3), 0.3)
    b.add(sdf_surf(arm, (-3.4, -3.0, -2.6), (3.4, 8.6, 6.0), 0.105).mirrored().moved(None, grip), "Giant Skin", 2800)
    nails(b, lambda s: s.mirrored().moved(None, grip))
    build_bottle(b, "round", (12.3, -10.2, 8.4), 2.4, "Potion Blue", 32, neck=2.28, tri=1.2)


# =================================================== head ============================================================

HEAD = vec(0.0, -3.3, 33.2)
PITCH = rot('X', 15.0)


def head_world(p):
    return np.asarray(p, dtype=np.float64) @ PITCH.T + HEAD


EYE = vec(1.50, -3.22, 0.72)
EYE_R = 0.92


def head_sdf(P):
    """Head-local distance field; nose towards -Y, the mirror axis is X. Small asymmetries make him look lived in."""
    Q = P.copy()
    Q[:, 0] = np.abs(P[:, 0])
    side = np.sign(P[:, 0])
    d = ell(Q, (0, 0.5, 1.2), (3.75, 4.0, 4.2))
    d = smin(d, ell(Q, (0, -1.2, -1.6), (2.95, 2.9, 2.9)), 1.0)                 # face
    d = smin(d, ell(Q, (0, -2.1, -3.7), (2.0, 1.75, 1.5)), 0.9)                 # jaw
    d = smin(d, ball(Q, (0, -3.7, -4.35), 0.95), 0.6)                           # chin
    d = smin(d, ell(Q, (2.35, -2.55, -0.62), (1.15, 1.05, 0.82), rot('Z', 35)), 0.5)      # cheekbones
    d = smin(d, ell(Q, (2.0, -3.15, -1.15), (0.85, 0.75, 0.70)), 0.35)           # grin pushes the cheeks up
    d = smin(d, cone(Q, (2.9, -2.0, -1.0), (2.1, -2.6, -3.4), 0.55, 0.5), 0.6)   # jaw muscle
    # eye sockets
    d = smax(d, -ell(Q, EYE + vec(0.05, -0.95, 0.05), (1.22, 1.15, 0.95)), 0.35)
    # brow ridge, low in the middle: a permanent scowl
    d = smin(d, chain(Q, [(0.25, -4.05, 1.10), (1.25, -4.15, 1.50), (2.5, -3.40, 2.25), (3.25, -2.2, 2.5)], [0.60, 0.72, 0.62, 0.45], 0.2), 0.35)
    # upper lids cut the eyes on a slant, bags below
    lid = np.abs(ball(Q, EYE, EYE_R + 0.13)) - 0.12
    cut = (Q[:, 2] - EYE[2] - 0.20) - 0.42 * (Q[:, 0] - EYE[0])
    d = smin(d, smax(lid, -cut, 0.06), 0.12)
    low = (EYE[2] - 0.34 - Q[:, 2]) - 0.10 * (Q[:, 0] - EYE[0])
    d = smin(d, smax(lid, -low, 0.06), 0.14)
    d = smin(d, chain(Q, [(0.75, -4.0, -0.05), (1.5, -4.25, -0.42), (2.3, -3.7, -0.22)], [0.22, 0.30, 0.22], 0.1), 0.22)
    # nose: long, hooked, broken to one side; its own coordinates are not mirrored
    nose = chain(P, [(0.0, -3.9, 0.95), (0.16, -4.95, 0.35), (0.30, -5.85, -0.45), (0.10, -6.55, -1.45), (-0.06, -6.45, -2.05)],
                 [0.55, 0.66, 0.84, 0.86, 0.62], 0.25)
    nose = smin(nose, ball(P, (0.26, -5.35, 0.28), 0.62), 0.35)                  # the break
    nose = smin(nose, ell(Q, (0.78, -5.25, -1.50), (0.52, 0.80, 0.55)), 0.30)    # wings
    nose = smax(nose, -ell(Q, (0.50, -5.60, -2.02), (0.26, 0.46, 0.40)), 0.12)   # nostrils
    d = smin(d, nose, 0.45)
    # nasolabial folds and the frown lines between the brows
    for pts, r, k in (([(0.95, -4.75, -0.95), (1.75, -4.10, -1.45), (2.45, -3.25, -2.15)], 0.13, 0.28),
                      ([(0.28, -4.75, 0.95), (0.42, -4.75, 1.75)], 0.07, 0.15),
                      ([(2.55, -3.1, 0.35), (3.15, -2.4, 0.10)], 0.05, 0.12), ([(2.55, -3.1, 0.05), (3.1, -2.4, -0.30)], 0.05, 0.12)):
        d = smax(d, -chain(Q, pts, [r] * len(pts), 0.1), k)
    # mouth: a wide crooked grin, higher on one side
    mx = P[:, 0]
    arc = -2.95 + 0.205 * mx ** 2 + 0.06 * mx
    half = 0.62 * np.sqrt(np.clip(1.0 - (mx / 2.28) ** 2, 0.0, 1.0)) + 0.02
    lips = np.abs(P[:, 2] - arc) - half
    lips = np.maximum(lips, np.abs(mx) - 2.28)
    shellr = d
    lip_bulge = 0.26 * np.exp(-((np.abs(P[:, 2] - arc) - half - 0.16) / 0.24) ** 2) * sstep(2.75, 1.9, np.abs(mx)) * sstep(-1.0, -2.5, P[:, 1])
    d = d - lip_bulge
    d = smax(d, -np.maximum(lips * 0.8, -shellr - 1.35), 0.10)
    # ears
    ER = rot('Z', -38) @ rot('X', -10)
    ear = ell(Q, (4.35, 0.20, 0.15), (0.45, 1.20, 1.55), ER)
    ear = smin(ear, chain(Q, [(4.45, 0.45, 0.8), (5.5, 1.10, 1.55), (6.5, 1.35, 2.05)], [0.75, 0.48, 0.12], 0.2), 0.5)
    ear = smax(ear, -ell(Q, (4.68, -0.28, 0.25), (0.34, 0.75, 1.0), ER), 0.18)
    ear = smax(ear, -cone(Q, (4.8, 0.0, 0.7), (5.7, 0.75, 1.55), 0.36, 0.14), 0.18)
    ear = smin(ear, ball(Q, (4.0, -0.25, -1.35), 0.48), 0.35)
    d = smin(d, ear, 0.30)
    # warts
    for c, r in (((0.72, -6.35, -0.62), 0.27), ((2.95, -3.05, -0.75), 0.24), ((-2.45, -3.55, -1.15), 0.30), ((-2.2, -3.45, -0.85), 0.16),
                 ((-0.62, -5.0, 0.62), 0.17)):
        d = smin(d, ball(P, c, r), 0.07)
    d = d - 0.055 * fbm(P * 0.9, 3, 5)
    return d


def build_head(b):
    def xf(s):
        return s.moved(PITCH, HEAD)
    b.add(xf(sdf_surf(head_sdf, (-6.9, -8.0, -6.0), (6.9, 5.2, 6.0), 0.11)), "Giant Skin", 7000)

    # mouth lining, tongue stays in the dark
    b.add(xf(sdf_surf(lambda P: ell(P, (0, -2.0, -2.55), (2.35, 1.35, 1.05)), (-2.6, -3.6, -3.9), (2.6, -0.4, -1.3), 0.14)), "Giant Mouth", 140)

    # teeth: uneven, a few missing
    rng = np.random.RandomState(5)

    def tooth_row(up):
        xs = np.linspace(-1.85, 1.85, 8 if up else 7)
        for i, x in enumerate(xs):
            if (up and i == 5) or (not up and i == 2):
                continue
            arc = -2.95 + 0.205 * x ** 2 + 0.06 * x
            half = 0.62 * math.sqrt(max(0.0, 1 - (x / 2.28) ** 2))
            y = -4.02 + 0.30 * x ** 2
            h = (0.42 + 0.10 * rng.rand()) * (0.72 + 0.28 * half / 0.62)
            if up and i == 2:
                h *= 1.35
            wd = 0.21 + 0.03 * rng.rand()
            z = arc + half * (0.78 if up else -0.78) - (0.16 if up else -0.16)
            R = rot('Z', math.degrees(math.atan(0.62 * x))) @ rot('Y', rng.uniform(-9, 9)) @ rot('X', -6 if up else 8)
            yield vec(x, y, z), vec(wd, 0.17, h), R
    for up in (True, False):
        for c, half, R in tooth_row(up):
            s = sdf_surf(lambda P: rbox(P, (0, 0, 0), half, 0.13) + 0.10 * (P[:, 2] * (1 if not up else -1) / half[2]) * 0.35,
                         -half - 0.15, half + 0.15, 0.06)
            b.add(xf(s.moved(R, c)), "Giant Nails", 56)

    # eyes: glowing, with slit pupils that look straight at you
    for s in (-1, 1):
        c = EYE * vec(s, 1, 1)
        b.add(xf(sdf_surf(lambda P: ball(P, (0, 0, 0), EYE_R), (-1.1,) * 3, (1.1,) * 3, 0.09).moved(None, c)), "Giant Eye", 200)
        look = unit(vec(-0.10 * s, -1.0, -0.10))
        R = frame(look, (1, 0, 0))
        b.add(xf(sdf_surf(lambda P: ell(P, (0, 0, 0), (0.17, 0.46, 0.10)), (-.3, -.6, -.2), (.3, .6, .2), 0.05)
                 .moved(R, c + look * (EYE_R - 0.01))), "Giant Mouth", 50)


# =================================================== hair ============================================================

def lock(path, width, thick, normals, seg=14, ridges=5, depth=0.13, taper=1.6, root=0.12, twist=0.0):
    """One clump of hair: a flat, ridged, tapering sweep. normals: outward direction per path point."""
    path = np.asarray(path, dtype=np.float64)
    n = len(path)
    t = np.linspace(0, 1, n)
    T = unit(np.gradient(path, axis=0))
    N = np.asarray(normals, dtype=np.float64)
    N = np.repeat(N[None], n, axis=0) if N.ndim == 1 else N
    N = unit(N - T * (N * T).sum(axis=1, keepdims=True))
    B = np.cross(T, N)
    if twist:
        a = (twist * t)[:, None]
        N, B = N * np.cos(a) + B * np.sin(a), B * np.cos(a) - N * np.sin(a)
    prof = np.sqrt(np.clip(t / root, 0, 1)) * (1 - t ** taper) ** 0.85 + 0.0
    prof = np.maximum(prof, 0.0)
    phi = np.arange(seg) / seg * TAU
    sec = 1.0 + depth * np.cos(ridges * phi + 0.5)
    wide = (width * prof)[:, None] * np.cos(phi)[None] * sec[None]
    high = (thick * np.sqrt(prof))[:, None] * np.sin(phi)[None] * sec[None] * sstep(0, 0.1, prof)[:, None]
    P = path[:, None] + B[:, None] * wide[..., None] + N[:, None] * high[..., None]
    L = arclen(path)
    per = 2 * (width + thick) * 1.6
    uv = np.zeros((seg + 1, n, 2))
    uv[..., 0] = (np.arange(seg + 1) / seg * per)[:, None]
    uv[..., 1] = -L[None]
    return grid_surf(P.transpose(1, 0, 2), uv, True, per, flip=True)


def beard_centre(t):
    """Middle line of the beard's front surface, from under the lip to the tip."""
    return (curve1([(0, 0.0), (0.3, 0.15), (0.6, -0.35), (0.85, 0.35), (1, 1.2)], t),
            curve1([(0, -6.55), (0.12, -7.5), (0.3, -8.9), (0.55, -9.9), (0.8, -10.1), (1, -10.7)], t),
            curve1([(0, 27.9), (0.12, 26.5), (0.3, 23.9), (0.55, 19.9), (0.85, 15.4), (1, 13.5)], t))


def beard_point(u, t, lift=0.0):
    """u -1..1 across, t 0..1 down. The upper edge climbs along the jaw to the ears and leaves the mouth free."""
    cx, cy, cz = beard_centre(t)
    w = curve1([(0, 3.75), (0.12, 4.5), (0.3, 4.5), (0.55, 3.3), (0.8, 1.9), (1, 0.45)], t)
    c = np.sqrt(np.clip(1 - 0.92 * u * u, 0, 1))
    x = cx + u * w
    y = cy + (1 - c) * (3.2 + 1.0 * (1 - t)) - lift * c
    z = cz + 3.6 * np.abs(u) ** 2.1 * (1 - sstep(0, 0.75, t)) + 0.5 * np.abs(u) * (1 - t)
    one = np.ones_like(u * t)
    nrm = unit(np.stack([u * 0.95 * one, -one * np.maximum(c, 0.25), 0.15 * one], axis=-1))
    return np.stack([x * one, y * one, z * one], axis=-1), nrm


def build_beard(b):
    rng = np.random.RandomState(11)
    # Core volume, so no chest shows between the locks.
    nu, nv = 70, 50
    U, T = np.meshgrid(np.linspace(-1.08, 1.08, nu), np.linspace(0.0, 0.90, nv), indexing='ij')
    Pc, N = beard_point(np.clip(U, -1, 1), T, -0.55)
    Pc[..., 1] += np.clip(np.abs(U) - 1, 0, 1) * 18
    Pc = Pc + N * (0.14 * np.cos(U * 26 + 1.5 * np.sin(T * 5)))[..., None]
    b.add(grid_surf(Pc, None, flip=True), "Giant Beard", 420)

    n = 22
    t = np.linspace(0, 1, n)
    # (locks, lift off the body, share of the length, half width)
    for count, lift, reach, wid in ((10, 0.0, 1.0, 0.98), (8, 0.42, 0.84, 0.84), (7, 0.70, 0.62, 0.74)):
        for i in range(count):
            u0 = float(np.clip(-1 + 2 * (i + 0.5) / count + rng.uniform(-0.05, 0.05), -0.96, 0.96))
            t1 = min(reach * (1.02 - 0.40 * abs(u0) ** 1.5) + rng.uniform(-0.05, 0.05), 1.0)
            t0 = 0.0 if lift < 0.1 else rng.uniform(0.0, 0.10)
            tt = t0 + t * (t1 - t0)
            phase = 1.8 * u0 + rng.uniform(-0.5, 0.5)
            sway = 0.20 * np.sin(tt * 6.5 + phase) * sstep(0.05, 0.5, tt)
            u = np.clip(u0 * (1 - 0.22 * tt) + sway, -1, 1)
            P, N = beard_point(u, tt, lift)
            # the ends leave the body and curl
            curl = sstep(0.70, 1.0, t) ** 2
            away = np.sign(u0 + 0.01) * (0.35 + abs(u0))
            P[:, 0] += curl * (1.5 * away + rng.uniform(-0.4, 0.4))
            P[:, 1] -= curl * rng.uniform(0.4, 1.3)
            P[:, 2] += curl * rng.uniform(0.2, 1.5) * (0.4 + abs(u0))
            b.add(lock(P, wid * rng.uniform(0.85, 1.15), 0.55, N, 12, 5, 0.16, 2.0, twist=rng.uniform(-0.5, 0.5)), "Giant Beard", 230)

    for s in (-1, 1):
        # Sideburns run from the ears along the jaw into the beard, behind the cheekbones.
        for k in range(3):
            P = spline(np.vstack([head_world([(s * 3.65, -0.2 - 0.55 * k, 0.4 - 0.6 * k), (s * 4.0, -0.8 - 0.55 * k, -1.3 - 0.5 * k),
                                              (s * 3.85, -1.3 - 0.6 * k, -3.1 - 0.4 * k)]),
                                  head_world([(s * 4.1, -1.5 - 0.7 * k, -5.2 - 0.5 * k), (s * 5.0, -1.7 - 0.8 * k, -6.6 - 0.6 * k)])]), 16)
            b.add(lock(P, 0.72, 0.46, unit(vec(s * 0.9, -0.5 - 0.15 * k, 0.1)), 12, 5, 0.16, 2.0), "Giant Beard", 170)

        # Moustache: grows under the nose, lies on the cheeks above the grin and curls up like horns.
        for k, (w, dz, out, tipz) in enumerate(((0.50, 0.10, 4.9, 1.75), (0.44, -0.12, 4.5, 0.55))):
            pts = [(s * 0.10, -5.05, -2.00 + dz), (s * 0.85, -5.35, -1.98 + dz), (s * 1.75, -5.00, -1.72 + dz), (s * 2.75, -4.35, -1.52 + dz),
                   (s * (out - 1.0), -3.75, -1.62 + dz), (s * (out - 0.2), -3.55, -0.95 + dz + 0.25 * tipz), (s * (out + 0.15), -3.75, -0.5 + dz + 0.7 * tipz),
                   (s * (out - 0.30), -4.0, -0.2 + dz + tipz)]
            P = head_world(spline(pts, 24))
            nn = unit(np.stack([s * np.linspace(0.1, 0.8, 24), -np.ones(24), 0.35 * np.ones(24)], axis=1)) @ PITCH.T
            b.add(lock(P, w, 0.40, nn, 12, 5, 0.16, 2.6, root=0.08), "Giant Beard", 300)
        # one long lock falls past the corner of the mouth into the beard
        P = head_world(spline([(s * 1.5, -5.0, -1.95), (s * 2.5, -4.55, -2.05), (s * 3.05, -4.15, -2.95), (s * 3.0, -4.25, -4.4), (s * 2.6, -4.7, -6.0),
                               (s * 3.1, -5.2, -7.6), (s * 4.0, -5.5, -8.3)], 22))
        b.add(lock(P, 0.46, 0.38, unit(vec(s * 0.5, -1, 0.2)), 12, 5, 0.16, 2.4, root=0.08), "Giant Beard", 280)

    # Goatee tuft right under the lip.
    for k in range(3):
        x = (k - 1) * 0.55
        P = head_world(spline([(x, -4.35, -3.95), (x * 1.1, -4.85, -4.7), (x * 1.4 + 0.1, -5.1, -5.9), (x * 1.9, -4.9, -7.3)], 14))
        b.add(lock(P, 0.5, 0.38, vec(0, -1, 0.1), 10, 5, 0.16, 1.8), "Giant Beard", 130)

    # Brows: wiry tufts, low over the nose, fanning up and out.
    for s in (-1, 1):
        for k in range(6):
            f = k / 5.0
            root = vec(s * (0.45 + 2.15 * f), -4.72 + 0.85 * f ** 1.5, 1.32 + 0.92 * f)
            lift = math.radians(22 + 34 * f + (9 if k % 2 else -5))
            d = unit(vec(s * math.cos(lift), 0.10 + 0.22 * f, math.sin(lift)))
            ln = (1.55 + 1.25 * f) * (1.0 if k % 2 == 0 else 0.82)
            up = unit(vec(-s * 0.25, -0.35, 1.0))
            pts = [root - d * 0.40 + vec(0, 0.15, 0), root + vec(0, -0.30, 0) + d * ln * 0.25, root + vec(0, -0.38, 0) + d * ln * 0.62 + up * 0.10, root + vec(0, -0.2, 0) + d * ln + up * 0.50]
            P = head_world(spline(pts, 12))
            b.add(lock(P, 0.36, 0.34, PITCH @ vec(s * 0.3 * f, -1, 0.3), 10, 4, 0.16, 1.6, root=0.25), "Giant Beard", 110)

    # Back and side hair under the hat.
    for k in range(13):
        a = math.radians(2 + 176 * k / 12.0)
        c, s = math.cos(a), math.sin(a)
        ln = 5.4 + rng.uniform(-0.8, 0.8)
        top = head_world([(3.7 * c, 0.7 + 3.9 * s, 1.4)])[0]
        mid = head_world([(4.4 * c, 0.9 + 4.5 * s, -1.2)])[0]
        low = top * vec(1, 1, 0) + vec(1.6 * c, 1.75 * s, top[2] - ln)
        tip = low + vec(1.2 * c + rng.uniform(-0.4, 0.4), 0.9 * s, -0.4)
        b.add(lock(spline([top, mid, low, tip], 16), 1.0, 0.5, vec(c, s, 0.1), 12, 5, 0.16, 2.2, twist=rng.uniform(-0.4, 0.4)), "Giant Beard", 150)


# =================================================== hat =============================================================

HAT = vec(0.0, -3.0, 35.6)
HAT_R = rot('X', 2.0) @ rot('Y', 3.0)


def hat_spine(n):
    return spline([(0, 0, -0.3), (0, 0.15, 1.5), (-0.15, 0.65, 4.0), (-0.1, 1.5, 6.4), (0.9, 2.35, 8.6), (2.8, 2.6, 10.4), (4.9, 2.2, 11.2),
                   (6.7, 1.7, 10.6), (7.8, 1.3, 9.2)], n)


def hat_grid(nu, nv, off=0.0, t0=0.0, t1=1.0, a0=0.0, a1=TAU, closed=True):
    """Points on the crumpled cone: t along the spine, angle around it (0 = his left, -90 degrees = front at the base)."""
    path = hat_spine(400)
    T, N, B = transport(path, (0, 1, 0))
    L = arclen(path)
    total = L[-1]
    t = np.linspace(t0, t1, nv)
    li = t * total
    ph = (a0 + np.arange(nu) / nu * (a1 - a0)) if closed else np.linspace(a0, a1, nu)
    A, LI = np.meshgrid(ph, li, indexing='ij')
    r = curve1([(0, 4.85), (1.6, 4.45), (4, 3.55), (6.5, 2.75), (9, 2.15), (12, 1.55), (15, 0.95), (total - 0.6, 0.55), (total, 0.40)], LI)
    # The cloth sags: rolls where the cone bends, strongest on the inside of the bend.
    for c, w, amp, dirn, k in ((4.6, 1.5, 0.62, 1.4, 2.0), (8.8, 1.7, 0.62, 0.2, 2.3), (12.6, 1.5, 0.36, -0.6, 2.8)):
        e = np.exp(-((LI - c) / w) ** 2)
        wob = LI + 0.5 * np.sin(A + dirn) + 0.22 * np.sin(2 * A + c)
        r = r + amp * e * ((np.cos(wob * k) ** 2 + 0.008) ** 0.4 - 0.62) * (0.65 + 0.35 * np.cos(A - dirn))
    f = (np.cos(3.5 * A + 0.7 * np.sin(A * 2 + 1) + LI * 0.12) ** 2 + 0.01) ** 0.4 - 0.6
    r = r * (1 + 0.07 * f * sstep(1.5, 4.0, LI)) + off
    ix = [np.interp(li, L, M[:, j]) for M in (path, N, B) for j in range(3)]
    C = np.stack(ix[0:3], axis=1)
    Nn, Bn = unit(np.stack(ix[3:6], axis=1)), unit(np.stack(ix[6:9], axis=1))
    # angle 0 = +X, 90 degrees = +Y at the base
    return C[None] + (-Bn[None] * np.cos(A)[..., None] + Nn[None] * np.sin(A)[..., None]) * r[..., None]


def brim_point(a, s, up):
    """a angle, s 0 (crown) .. 1 (edge)."""
    out = 8.9 + 0.35 * np.sin(2 * a + 0.4) + 0.25 * np.sin(5 * a + 1.0)
    r = 4.5 + (out - 4.5) * s
    front = np.clip(-np.sin(a), 0, 1)
    back = np.clip(np.sin(a), 0, 1)
    side = np.abs(np.cos(a))
    z = 0.35 - 2.0 * side ** 2 * s ** 2 - 1.5 * back ** 1.5 * s ** 2 + 0.50 * front ** 2 * s ** 1.5
    z = z + (0.55 * np.sin(3 * a + 0.9) + 0.30 * np.sin(5 * a + 2.2)) * s ** 1.6
    # his left side droops further, a bite on the right is turned up
    z = z - 0.7 * np.clip(np.cos(a), 0, 1) ** 2 * s ** 2
    return np.stack([r * np.cos(a), r * np.sin(a), z + up], axis=-1)


def build_hat(b):
    def xf(s):
        return s.moved(HAT_R, HAT)
    # cone, closed at the tip
    nu, nv = 150, 190
    P = hat_grid(nu, nv)
    tip = np.repeat(P[:, -1:].mean(axis=0, keepdims=True), nu, axis=0)
    P = np.concatenate([P, tip], axis=1)
    b.add(xf(grid_surf(P, None, True, 28.0)), "Giant Hat", 4200)

    # brim: underside, rolled edge, upper side
    n = 240
    a = np.arange(n) / n * TAU
    ss = np.linspace(0, 1, 16)
    rows = [brim_point(a, 0.0 * a + s, -0.22) for s in ss]
    edge0, edge1 = rows[-1], brim_point(a, 0 * a + 1.0, 0.22)
    c = (edge0 + edge1) / 2
    out = unit(np.stack([np.cos(a), np.sin(a), 0 * a], axis=1))
    for k in range(1, 8):
        g = math.pi * k / 8 - math.pi / 2
        rows.append(c + out * 0.34 * math.cos(g) + vec(0, 0, 1) * 0.34 * math.sin(g))
    rows += [brim_point(a, 0 * a + s, 0.22) for s in ss[::-1]]
    b.add(xf(grid_surf(np.stack(rows, axis=1), None, True, 56.0)), "Giant Hat", 2300)
    # rolled piping along the edge
    path = np.vstack([c + out * 0.30, (c + out * 0.30)[:1]])
    b.add(xf(tube(path, np.full(n + 1, 0.30), 8, hint=(0, 0, 1), cap0=False, cap1=False)), "Giant Robe Trim", 800)

    # band
    Pb = hat_grid(140, 10, 0.0, 0.085, 0.190)
    lift = np.array([-0.1, 0.16, 0.24, 0.26, 0.27, 0.27, 0.26, 0.24, 0.16, -0.1])[None, :, None]
    Nb = grid_surf(Pb, np.zeros((141, 10, 2)), True).n.reshape(Pb.shape)
    b.add(xf(grid_surf(Pb + Nb * lift, None, True, 28.0)), "Giant Belt Leather", 650)
    # buckle, on the front and a little askew
    c = Pb[int(140 * 0.735)].mean(axis=0)
    nn = Nb[int(140 * 0.735)].mean(axis=0)
    R = np.stack([unit(np.cross(vec(0, 0, 1), nn)), unit(np.cross(nn, np.cross(vec(0, 0, 1), nn))), unit(nn)], axis=1) @ rot('Z', 7)

    def frame_sdf(P):
        # bent to follow the crown
        Q = P.copy()
        Q[:, 2] += 0.11 * P[:, 0] ** 2
        d = rbox(Q, (0, 0, 0), (1.55, 1.30, 0.26), 0.22)
        d = smax(d, -rbox(Q, (0, 0, 0), (0.92, 0.68, 2.0), 0.2), 0.12)
        return smin(d, cone(Q, (-1.2, 0, 0.18), (1.35, 0, 0.26), 0.17, 0.13), 0.05)
    b.add(xf(sdf_surf(frame_sdf, (-1.8, -1.6, -0.8), (1.8, 1.6, 0.7), 0.07).moved(R, c + unit(nn) * 0.36)), "Giant Gold", 700)

    # patches with stitches
    for t, ang, w, h, mat, spin in ((0.24, -62, 1.25, 1.15, "Giant Lining", 12), (0.42, -120, 0.95, 0.85, "Giant Robe", -9), (0.33, 160, 1.2, 1.0, "Giant Robe Trim", 6)):
        L = 18.5
        am = math.radians(ang)
        rr = float(np.interp(t * L, [0, 4, 6.5, 9], [4.85, 3.55, 2.75, 2.15]))
        Pp = hat_grid(18, 18, 0.0, t - h / L, t + h / L, am - w / rr, am + w / rr, closed=False)
        path = hat_spine(60)
        c = path[int(t * 59)]
        b.add(xf(pillow(Pp, 0.13, 0.12, 0.2, axis=c[:2])), mat, 200)
        N = grid_surf(Pp, np.zeros((18, 18, 2))).n.reshape(Pp.shape)
        edge = [(i, 1) for i in (3, 8, 13)] + [(i, 16) for i in (4, 9, 14)] + [(1, i) for i in (4, 9, 14)] + [(16, i) for i in (3, 8, 13)]
        for i, j in edge:
            p, q = Pp[i, j], N[i, j]
            inward = unit(Pp[8, 8] - p)
            inward = unit(inward * (vec(1, 1, 1)))
            pth = spline([p - inward * 0.34 + q * 0.02, p + q * 0.24, p + inward * 0.30 + q * 0.10], 6)
            b.add(xf(tube(pth[::1], np.full(6, 0.085), 4)), "Giant Beard", 26)

    # a little bell on the tip
    tipw = hat_spine(50)[-1]
    R = frame(hat_spine(50)[-1] - hat_spine(50)[-3], (1, 0, 0))

    def bell(P):
        d = ball(P, (0, 0, 0.75), 0.62)
        d = smax(d, -rbox(P, (0, 0, 1.2), (0.75, 0.07, 0.42), 0.05), 0.05)
        return smin(smin(d, ring(P, (0, 0, 0.72), 0.62, 0.09), 0.04), cone(P, (0, 0, -0.1), (0, 0, 0.2), 0.42, 0.25), 0.08)
    b.add(xf(sdf_surf(bell, (-.9, -.9, -.7), (.9, .9, 1.6), 0.08).moved(R, tipw)), "Giant Gold", 260)


# =================================================== boots ===========================================================

def build_boots(b):
    for s in (-1, 1):
        def boot(P):
            d = chain(P, [(0, 4.0, 1.0), (0, 1.0, 0.9), (0, -1.4, 0.55), (0, -2.6, 1.0), (0.0, -3.1, 2.0), (0, -2.6, 2.75), (0, -2.0, 2.6)],
                      [1.9, 1.75, 1.35, 0.85, 0.5, 0.34, 0.26], 0.4)
            return d - 0.03 * fbm(P * 0.9, 2, 3)
        R = rot('Z', 14 * s)
        b.add(sdf_surf(boot, (-2.3, -4.2, -1.2), (2.3, 6.2, 3.5), 0.14).moved(R, (s * 4.1, -9.3, 2.65)), "Giant Belt Leather", 600)


# =================================================== public ==========================================================

ORDER = ["Giant Robe", "Giant Skin", "Giant Hat", "Giant Beard", "Giant Gold", "Giant Eye", "Giant Robe Trim", "Giant Lining",
         "Giant Belt Leather", "Giant Nails", "Giant Mouth", "Potion Blue", "Potion Yellow", "Potion Green", "Potion White", "Potion Cork"]


def build_body(M):
    b = Builder("Potion Giant")
    for part in (build_robe, build_belt, build_belt_bottles, build_boots, build_mantle, build_left_arm, build_head, build_beard, build_hat):
        part(b)
    return b.mesh(M, ORDER), b


def build_throwing_arm(M):
    b = Builder("Giant Arm")
    build_arm(b)
    b.v = [v - vec(*SHOULDER) for v in b.v]
    return b.mesh(M, ORDER), b


def build_held_bottle(M):
    b = Builder("Giant Bottle")
    build_bottle(b, "round", (0, 0, 0), 3.25, "Potion Held", 44, flip=True, neck=1.95, tri=1.8)
    return b.mesh(M, ["Potion Held", "Potion Cork"]), b


def build(M):
    """Mesh datablocks of the giant. M is make_mat(name, rgb, rough)."""
    out = {}
    total = 0
    for name, fn in (("Potion Giant", build_body), ("Giant Arm", build_throwing_arm), ("Giant Bottle", build_held_bottle)):
        me, b = fn(M)
        out[name] = me
        total += len(me.polygons)
        print("[pg_giant]", name, len(me.polygons), "triangles,", len(me.vertices), "vertices,", len(me.materials), "materials")
    print("[pg_giant] total", total, "triangles")
    return out
