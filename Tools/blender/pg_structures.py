"""Buildings, refuges and ruins of the Potion Giant island.

    import pg_structures
    meshes = pg_structures.build(M)      # M = make_mat(name, rgb, rough) from make_map.py
    meshes["House"]                      # list of mesh datablocks, one per variant

Keys: Clock Tower [1], Lookout Tower [1], Stone Shelter [1], Stone Circle [1], House [4], Boardwalk [2],
Ruin Tunnel [2], Ruin Arch [2], Ruin Wall [2], Ruin Pillar [3: shaft 6.0, 4.0, 2.2 m].

Axes are Blender's: Z up, the front (door) of every building looks along -Y, 1 unit = 1 m, pivot on the ground.
The same mesh is the MeshCollider in Unity, so walking surfaces, door widths and headroom are gameplay: see the
GAMEPLAY block below and check them with the walk test before changing anything.
UV0 is in metres. Vertex colour "Col" is a soft per-piece tint (0.8 .. 1, multiply the albedo with it if you like).
"""
import bpy
import math
import random
from mathutils import Vector, Matrix, noise
from mathutils.geometry import tessellate_polygon

TAU = 2.0 * math.pi

# ---------------------------------------------------------------- GAMEPLAY ------------------------------------------
HOUSE_DOOR = 1.6            # clear doorway width, centred on x = 0 in the wall at y = -3
HOUSE_DOOR_TOP = 2.95       # lintel (houses are scaled down to 0.81 in z, and the capsule is 1.8 m)
HOUSE_FLOOR = 0.44          # plank floor; houses are sunk 0.3 m, so this always ends up just above the ground
LOOKOUT_TOP = 14.7          # deck surface; the flood tops out at 12 m
SHELTER_DOOR = 2.2          # clear width, in the wall at y = -2.75
SHELTER_CEILING = 3.25
CIRCLE_TOP = 0.18
BOARDWALK_TOP = 2.225

# name -> (rgb, roughness): the flat colours handed to M(). Existing names keep their make_map.py colours.
COLOURS = {
    "House Wall": ((0.85, 0.78, 0.62), 0.85), "House Roof": ((0.60, 0.20, 0.12), 0.85),
    "House Dark": ((0.18, 0.12, 0.09), 0.85), "Clock Face": ((0.95, 0.94, 0.88), 0.85),
    "Tower Stone": ((0.55, 0.53, 0.50), 0.85), "Tower Wood": ((0.45, 0.32, 0.18), 0.85),
    "Tower Flag": ((0.95, 0.45, 0.08), 0.5), "Shelter Roof": ((0.30, 0.30, 0.33), 0.85),
    "Clearing Stone": ((0.62, 0.60, 0.56), 0.85), "Brazier Coals": ((0.95, 0.40, 0.05), 0.6),
    "Swamp Wood": ((0.33, 0.24, 0.15), 0.85), "Swamp Post": ((0.20, 0.15, 0.10), 0.85),
    "Ruin Stone": ((0.52, 0.50, 0.46), 0.85), "Ruin Stone Dark": ((0.36, 0.35, 0.33), 0.85),
    "Giant Gold": ((0.85, 0.62, 0.12), 0.4),
    # new
    "House Timber": ((0.30, 0.19, 0.11), 0.8), "House Stone": ((0.50, 0.48, 0.45), 0.85),
    "House Door": ((0.12, 0.33, 0.36), 0.7), "House Window": ((1.0, 0.72, 0.30), 0.3),
    "House Plant": ((0.20, 0.42, 0.12), 0.85), "House Bloom": ((0.90, 0.22, 0.28), 0.7),
    "Tower Trim": ((0.62, 0.59, 0.54), 0.85), "Rune Glow": ((0.25, 0.85, 1.0), 0.4),
    "Rope": ((0.62, 0.50, 0.32), 0.9), "Iron": ((0.13, 0.13, 0.15), 0.45),
}

# What each material is meant to wear: texture in Assets/Game/Textures/Surface, tile size in metres, colour tint.
# None = no texture: plain colour (or emissive). Modelled planks, tiles and blocks use joint-free textures.
TEXTURES = {
    "House Wall": ("plaster", 4.0, (1.0, 0.95, 0.84)), "House Roof": ("roof_tiles", 2.0, (1, 1, 1)),
    "House Timber": ("wood_beam", 2.0, (0.62, 0.50, 0.42)), "House Stone": ("boulder_rock", 4.0, (1.0, 0.95, 0.88)),
    "House Dark": ("wood_planks", 2.0, (0.50, 0.42, 0.36)), "House Door": ("wood_beam", 2.0, (0.42, 0.95, 1.05)),
    "House Window": (None, 1.0, (1.0, 0.66, 0.26)), "House Plant": (None, 1.0, (0.22, 0.45, 0.12)),
    "House Bloom": (None, 1.0, (0.92, 0.24, 0.30)), "Clock Face": ("plaster", 4.0, (1.0, 0.98, 0.90)),
    "Tower Stone": ("stone_brick", 3.0, (1, 1, 1)), "Tower Trim": ("boulder_rock", 4.0, (1.1, 1.03, 0.94)),
    "Tower Wood": ("wood_beam", 2.0, (1.0, 0.92, 0.82)), "Tower Flag": (None, 1.0, (0.95, 0.38, 0.06)),
    "Shelter Roof": ("slate", 2.0, (0.9, 0.95, 1.0)), "Clearing Stone": ("boulder_rock", 4.0, (1.12, 1.06, 0.96)),
    "Brazier Coals": (None, 1.0, (1.0, 0.35, 0.05)), "Rune Glow": (None, 1.0, (0.25, 0.85, 1.0)),
    "Swamp Wood": ("wood_beam", 2.0, (0.72, 0.70, 0.62)), "Swamp Post": ("bark_dead", 1.5, (0.62, 0.55, 0.46)),
    "Ruin Stone": ("ruin_stone", 4.0, (1, 1, 1)), "Ruin Stone Dark": ("boulder_rock", 4.0, (0.80, 0.76, 0.70)),
    "Rope": ("bark_dead", 1.5, (1.0, 0.82, 0.55)), "Iron": (None, 1.0, (0.10, 0.10, 0.12)),
    "Giant Gold": ("gold", 2.0, (1, 1, 1)),
}
EMISSIVE = ("House Window", "Rune Glow", "Brazier Coals")


# ================================================================ toolkit ===========================================
def lerp(a, b, t):
    return a + (b - a) * t


def clamp(v, a, b):
    return a if v < a else b if v > b else v


def T(x, y, z):
    return Matrix.Translation((x, y, z))


def R(axis, deg):
    return Matrix.Rotation(math.radians(deg), 4, axis)


def frame(o, x, y, z):
    """Matrix from an origin and three axes."""
    m = Matrix.Identity(4)
    for i, a in enumerate((x, y, z)):
        m[0][i], m[1][i], m[2][i] = a[0], a[1], a[2]
    m[0][3], m[1][3], m[2][3] = o[0], o[1], o[2]
    return m


def side_frame(k, dist):
    """Drawing board on the outside of a wall: X to the right, Y up, Z towards the viewer.
    k = 0 front (-Y), 1 right (+X), 2 back (+Y), 3 left (-X); dist = distance of the wall plane from the middle."""
    u, n = (((1, 0, 0), (0, -1, 0)), ((0, 1, 0), (1, 0, 0)), ((-1, 0, 0), (0, 1, 0)), ((0, -1, 0), (-1, 0, 0)))[k]
    return frame(Vector(n) * dist, u, (0, 0, 1), n)


class Piece:
    """Collects loose shapes (no shared vertices between them) and turns them into one mesh."""

    def __init__(self, name, mats, seed=1):
        self.name, self.mats = name, list(mats)
        self.rng = random.Random(seed)
        self.V, self.F, self.UV, self.MI, self.C = [], [], [], [], []
        self.m = Matrix.Identity(4)
        self.stack = []
        self.warp = None

    # transform stack: with p.at(matrix): ...
    def at(self, m):
        self.stack.append(self.m)
        self.m = self.m @ m
        return self

    def __enter__(self):
        return self

    def __exit__(self, *a):
        self.m = self.stack.pop()

    def r(self, a, b=None):
        return self.rng.uniform(-a, a) if b is None else self.rng.uniform(a, b)

    def tint(self, lo=0.80, hi=1.0):
        t = self.rng.uniform(lo, hi)
        return (t * self.r(0.98, 1.0), t * self.r(0.97, 1.0), t * self.r(0.95, 1.0), 1.0)

    def add(self, verts, faces, uvs, mat, tint=None, m=None):
        """verts: local points; faces: index tuples (counter-clockwise from outside); uvs: one (u, v) per face corner."""
        mm = self.m if m is None else self.m @ m
        b = len(self.V)
        flip = mm.determinant() < 0.0
        self.V.extend(mm @ Vector(v) for v in verts)
        mi = self.mats.index(mat)
        c = tint or (1.0, 1.0, 1.0, 1.0)
        for f, uv in zip(faces, uvs):
            if flip:
                f, uv = f[::-1], uv[::-1]
            self.F.append(tuple(b + i for i in f))
            self.UV.append(tuple(uv))
            self.MI.append(mi)
            self.C.append(c)

    # ------------------------------------------------ solids ------------------------------------------------
    def block(self, m, size, mat, b=0.03, drop="", jit=0.0, grain="x", tint=None, uvo=None, taper=None):
        """Bevelled box centred on m. drop: sides left out and not bevelled, e.g. "z- x+". jit: corner wobble.
        grain: axis the texture's U runs along ("" = U horizontal, V up). taper: (x, y) scale of the top."""
        rng = self.rng
        h = (size[0] * 0.5, size[1] * 0.5, size[2] * 0.5)
        b = min(b, 0.45 * min(size))
        gone = {("xyz".index(t[0]), 1 if t[1] == "+" else -1) for t in drop.split()}
        cj = {}
        for sx in (-1, 1):
            for sy in (-1, 1):
                for sz in (-1, 1):
                    cj[(sx, sy, sz)] = Vector((self.r(jit), self.r(jit), self.r(jit))) if jit else Vector()
        verts, idx = [], {}

        def vid(a, s):
            key = (a,) + s
            if key not in idx:
                co = [0.0, 0.0, 0.0]
                for k in range(3):
                    co[k] = s[k] * (h[k] if (k == a or (k, s[k]) in gone) else h[k] - b)
                if taper and s[2] > 0:
                    co[0] *= taper[0]
                    co[1] *= taper[1]
                idx[key] = len(verts)
                verts.append(Vector(co) + cj[s])
            return idx[key]

        g = "xyz".index(grain) if grain else -1
        off = uvo if uvo is not None else (rng.random() * 4.0, rng.random() * 4.0)

        def uv(a, i):
            v = verts[i]
            if g < 0:
                return ((v.x if a != 0 else v.y) + off[0], (v.y if a == 2 else v.z) + off[1])
            if a == g:
                q = [k for k in range(3) if k != a]
                return (v[q[0]] + off[0], v[q[1]] + off[1])
            return (v[g] + off[0], v[3 - a - g] + off[1])

        faces, uvs = [], []

        def face(a, ids, n):
            p = [verts[i] for i in ids]
            nn = (p[1] - p[0]).cross(p[2] - p[0])
            if len(p) == 4:
                nn += (p[2] - p[0]).cross(p[3] - p[0])
            if nn.dot(Vector(n)) < 0:
                ids = ids[::-1]
            faces.append(tuple(ids))
            uvs.append([uv(a, i) for i in ids])

        def sgn(**k):
            s = [0, 0, 0]
            for kk, vv in k.items():
                s["xyz".index(kk)] = vv
            return tuple(s)

        for a in range(3):
            c1, c2 = [k for k in range(3) if k != a]
            for s in (-1, 1):
                if (a, s) in gone:
                    continue
                ids = []
                for q1, q2 in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                    sg = [0, 0, 0]
                    sg[a], sg[c1], sg[c2] = s, q1, q2
                    ids.append(vid(a, tuple(sg)))
                n = [0, 0, 0]
                n[a] = s
                face(a, ids, n)
        for c in range(3):
            a, bb = [k for k in range(3) if k != c]
            for sa in (-1, 1):
                for sb in (-1, 1):
                    if (a, sa) in gone or (bb, sb) in gone:
                        continue
                    ids = []
                    for ax, sc in ((a, -1), (a, 1), (bb, 1), (bb, -1)):
                        sg = [0, 0, 0]
                        sg[a], sg[bb], sg[c] = sa, sb, sc
                        ids.append(vid(ax, tuple(sg)))
                    n = [0, 0, 0]
                    n[a], n[bb] = sa, sb
                    face(a, ids, n)
        for s in cj:
            if any((k, s[k]) in gone for k in range(3)):
                continue
            face(0, [vid(0, s), vid(1, s), vid(2, s)], s)
        self.add(verts, faces, uvs, mat, tint or self.tint(), m)

    def beam(self, p0, p1, w, h, mat, up=(0, 0, 1), **kw):
        """Squared timber from p0 to p1; local X along it, w across, h along `up`."""
        p0, p1 = Vector(p0), Vector(p1)
        x = (p1 - p0)
        ln = x.length
        x.normalize()
        y = Vector(up).cross(x)
        if y.length < 1e-4:
            y = Vector((0, 1, 0)).cross(x)
        y.normalize()
        z = x.cross(y)
        self.block(frame((p0 + p1) * 0.5, x, y, z), (ln, w, h), mat, **kw)

    def plank(self, m, size, mat, b=0.018, jit=0.0, tint=None, ends=True):
        """Board lying on something: top, chamfer and short sides, nothing underneath. X along the grain."""
        hx, hy, hz = size[0] * 0.5, size[1] * 0.5, size[2] * 0.5
        j = [Vector((self.r(jit), self.r(jit), self.r(jit) * 0.5)) for _ in range(4)] if jit else [Vector()] * 4
        c = ((-1, -1), (1, -1), (1, 1), (-1, 1))
        v = []
        for lvl in range(3):
            for i, (sx, sy) in enumerate(c):
                ins = b if lvl == 0 else 0.0
                z = hz if lvl == 0 else (hz - b if lvl == 1 else -hz)
                v.append(Vector((sx * (hx - ins), sy * (hy - ins), z)) + j[i])
        faces = [(0, 1, 2, 3)]
        for lvl in (0, 4):
            for i in range(4):
                if not ends and lvl == 4 and i in (1, 3):
                    continue
                k = (i + 1) % 4
                faces.append((lvl + 4 + i, lvl + 4 + k, lvl + k, lvl + i))
        ou, ov = self.r(0, 4), self.r(0, 4)
        uvs = []
        for n, f in enumerate(faces):
            side = n > 4
            uvs.append([(v[i].x + ou, (v[i].z if side else v[i].y) + ov) for i in f])
        self.add(v, faces, uvs, mat, tint or self.tint(0.72, 1.0), m)

    def prism(self, poly, m, depth, mat, b=0.03, back=False, tint=None, uvo=(0, 0), sides=True, grain=False, jit=0.0):
        """Counter-clockwise outline in XY, pushed out to z = depth with a chamfered front edge."""
        poly = [Vector((q[0] + self.r(jit), q[1] + self.r(jit))) if jit else Vector((q[0], q[1])) for q in poly]
        n = len(poly)

        def inset(d):
            out = []
            for i in range(n):
                p, a, c = poly[i], poly[i - 1], poly[(i + 1) % n]
                e1, e2 = (p - a).normalized(), (c - p).normalized()
                n1, n2 = Vector((-e1.y, e1.x)), Vector((-e2.y, e2.x))
                k = (n1 + n2)
                k = k / max(0.35, k.length_squared * 0.5) if k.length > 1e-5 else n1
                out.append(p + k * d)
            return out

        tri = [list(t) for t in tessellate_polygon([[q.to_3d() for q in poly]])] if n > 4 else [list(range(n))]

        def area(t, pts):
            return sum(pts[t[i - 1]].x * pts[t[i]].y - pts[t[i]].x * pts[t[i - 1]].y for i in range(len(t)))

        tri = [t if area(t, poly) > 0 else t[::-1] for t in tri]
        inn = inset(b) if b > 0 else poly
        verts, faces, uvs = [], [], []

        def uvp(q):
            return (q.y + uvo[0], q.x + uvo[1]) if grain else (q.x + uvo[0], q.y + uvo[1])

        def ring(pts, z):
            s = len(verts)
            verts.extend((q.x, q.y, z) for q in pts)
            return s

        per = [0.0]
        for i in range(n):
            per.append(per[-1] + (poly[(i + 1) % n] - poly[i]).length)

        def cap(pts, z, rev):
            s = ring(pts, z)
            for t in tri:
                t = t[::-1] if rev else t
                faces.append(tuple(s + i for i in t))
                uvs.append([uvp(pts[i]) for i in t])
            return s

        def skirt(lo, hi, depthv):
            for i in range(n):
                k = (i + 1) % n
                faces.append((lo + i, lo + k, hi + k, hi + i))
                if depthv is None:
                    uvs.append([uvp(poly[i]), uvp(poly[k]), uvp(inn[k]), uvp(inn[i])])
                else:
                    z0, z1 = depthv
                    uvs.append([(per[i], z0), (per[i + 1], z0), (per[i + 1], z1), (per[i], z1)])

        top = cap(inn, depth, False)
        edge = top
        if b > 0:
            edge = ring(poly, depth - b)
            skirt(edge, top, None)
        zb = 0.0
        if back:
            bot = cap(inn, 0.0, True)
            if b > 0:
                e2 = ring(poly, b)
                for i in range(n):
                    k = (i + 1) % n
                    faces.append((bot + i, bot + k, e2 + k, e2 + i))
                    uvs.append([uvp(inn[i]), uvp(inn[k]), uvp(poly[k]), uvp(poly[i])])
                low, zb = e2, b
            else:
                low = bot
        else:
            low = ring(poly, 0.0)
        if sides:
            skirt(low, edge, (zb, depth - b))
        self.add(verts, faces, uvs, mat, tint or self.tint(), m)

    def pillow(self, quad, depth, ins, mat, tint=None, uvo=None):
        """Raised stone face on a wall: quad (4 XY points, counter-clockwise) on the current board, standing out by depth."""
        q = [Vector(a) for a in quad]
        c = sum(q, Vector((0, 0))) / 4.0
        inn = [a + Vector((math.copysign(ins, c.x - a.x), math.copysign(ins, c.y - a.y))) for a in q]
        d = [depth * self.r(0.75, 1.1) for _ in range(4)]
        v = [(a.x, a.y, 0.0) for a in q] + [(a.x, a.y, d[i]) for i, a in enumerate(inn)]
        f = [(4, 5, 6, 7)] + [(i, (i + 1) % 4, 4 + (i + 1) % 4, 4 + i) for i in range(4)]
        o = uvo or (self.r(0, 4), self.r(0, 4))
        self.add(v, f, [[(v[i][0] + o[0], v[i][1] + o[1]) for i in ff] for ff in f], mat, tint or self.tint())

    def rock(self, m, size, mat, n=(1, 1, 1), rnd=0.08, amp=0.03, freq=1.4, chips=2, chip=0.25, drop="", uvo=None,
             tint=None, taper=None, lean=None):
        """Weathered block: rounded edges, noise and a few corners knocked off. n = inner cuts per axis."""
        h = [s * 0.5 for s in size]
        rnd = min(rnd, 0.4 * min(size))
        gone = {("xyz".index(t[0]), 1 if t[1] == "+" else -1) for t in drop.split()}
        lines = []
        for k in range(3):
            lo = -h[k] if (k, -1) in gone else -(h[k] - rnd)
            hi = h[k] if (k, 1) in gone else h[k] - rnd
            ln = [lerp(lo, hi, i / float(n[k])) for i in range(n[k] + 1)]
            lines.append(([] if (k, -1) in gone else [-h[k]]) + ln + ([] if (k, 1) in gone else [h[k]]))
        off = Vector((self.r(50), self.r(50), self.r(50)))
        planes = []
        for _ in range(chips):
            s = Vector((self.rng.choice((-1, 1)), self.rng.choice((-1, 1)), self.rng.choice((-1, 1, 1))))
            nn = Vector((s.x * self.r(0.4, 1.2), s.y * self.r(0.4, 1.2), s.z * self.r(0.4, 1.2))).normalized()
            reach = sum(abs(nn[k]) * h[k] for k in range(3))
            planes.append((nn, reach - chip * self.r(0.5, 1.0) * min(size)))
        verts, idx = [], {}

        def vid(co):
            key = (round(co[0], 4), round(co[1], 4), round(co[2], 4))
            if key not in idx:
                q = Vector(co)
                inner = Vector([clamp(q[k], -(h[k] - rnd) if (k, -1) not in gone else -h[k],
                                      (h[k] - rnd) if (k, 1) not in gone else h[k]) for k in range(3)])
                d = q - inner
                if d.length > 1e-6:
                    q = inner + d.normalized() * rnd
                    nn = d.normalized()
                else:
                    nn = Vector()
                for pn, pd in planes:
                    e = q.dot(pn) - pd
                    if e > 0:
                        q = q - pn * e
                w = noise.noise(q * freq + off) * amp + noise.noise(q * freq * 2.7 + off) * amp * 0.4
                q = q + (nn if nn.length > 0 else q.normalized()) * w
                if taper:
                    k = (co[2] + h[2]) / size[2]
                    q.x *= lerp(1.0, taper[0], k)
                    q.y *= lerp(1.0, taper[1], k)
                if lean:
                    k = (co[2] + h[2]) / size[2]
                    q.x += lean[0] * k * k
                    q.y += lean[1] * k * k
                idx[key] = len(verts)
                verts.append(q)
            return idx[key]

        o = uvo if uvo is not None else (self.r(0, 4), self.r(0, 4))
        faces, uvs = [], []
        for a in range(3):
            c1, c2 = [k for k in range(3) if k != a]
            for s in (-1, 1):
                if (a, s) in gone:
                    continue
                L1, L2 = lines[c1], lines[c2]
                for i in range(len(L1) - 1):
                    for j in range(len(L2) - 1):
                        ids, raw = [], []
                        for x, y in ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1)):
                            co = [0, 0, 0]
                            co[a], co[c1], co[c2] = s * h[a], L1[x], L2[y]
                            ids.append(vid(co))
                            raw.append(co)
                        if (s > 0) != (a != 1):     # x, z: (c1, c2) is right-handed; y: left-handed
                            ids.reverse()
                            raw.reverse()
                        faces.append(tuple(ids))
                        uvs.append([((q[0] if a != 0 else q[1]) + o[0], (q[1] if a == 2 else q[2]) + o[1]) for q in raw])
        self.add(verts, faces, uvs, mat, tint or self.tint(), m)

    # ------------------------------------------------ swept and turned shapes ------------------------------------------------
    def sweep(self, frames, section, mat, caps=True, tint=None, grain=True, uvo=None):
        """Closed section (counter-clockwise XY, or one section per frame) carried along frames whose Z points along the path."""
        per_frame = isinstance(section[0][0], (tuple, list, Vector))
        secs = section if per_frame else [section] * len(frames)
        n = len(secs[0])
        verts = []
        for f, sec in zip(frames, secs):
            verts.extend(f @ Vector((q[0], q[1], 0.0)) for q in sec)
        ln = [0.0]
        for i in range(1, len(frames)):
            ln.append(ln[-1] + (frames[i].translation - frames[i - 1].translation).length)
        per = [0.0]
        for j in range(n):
            a, b = secs[0][j], secs[0][(j + 1) % n]
            per.append(per[-1] + math.hypot(b[0] - a[0], b[1] - a[1]))
        o = uvo or (self.r(0, 4), self.r(0, 4))
        faces, uvs = [], []
        for i in range(len(frames) - 1):
            for j in range(n):
                k = (j + 1) % n
                faces.append((i * n + j, i * n + k, (i + 1) * n + k, (i + 1) * n + j))
                q = [(ln[i], per[j]), (ln[i], per[j + 1]), (ln[i + 1], per[j + 1]), (ln[i + 1], per[j])]
                uvs.append([(a + o[0], b + o[1]) if grain else (b + o[0], a + o[1]) for a, b in q])
        if caps:
            for base, sec, rev in ((0, secs[0], True), ((len(frames) - 1) * n, secs[-1], False)):
                s = len(verts)
                verts.extend(verts[base + j].copy() for j in range(n))
                f = tuple(s + j for j in range(n))
                w = [(q[0] + o[0], q[1] + o[1]) for q in sec]
                faces.append(f[::-1] if rev else f)
                uvs.append(w[::-1] if rev else w)
        self.add(verts, faces, uvs, mat, tint or self.tint())

    def tube(self, pts, r, seg, mat, caps=False, tint=None, grain=True):
        pts = [Vector(q) for q in pts]
        rs = r if isinstance(r, (list, tuple)) else [r] * len(pts)
        fr, x = [], None
        for i, q in enumerate(pts):
            t = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
            if x is None:
                x = t.orthogonal().normalized()
            x = (x - t * x.dot(t)).normalized()
            fr.append(frame(q, x, t.cross(x), t))
        secs = [[(rr * math.cos(TAU * j / seg), rr * math.sin(TAU * j / seg)) for j in range(seg)] for rr in rs]
        self.sweep(fr, secs, mat, caps, tint, grain)

    def lathe(self, prof, seg, mat, m=None, tint=None, rot=0.0, flute=None, wob=0.0, capt=True, capb=False, uvo=None):
        """Profile [(radius, z)] from bottom to top turned round Z. flute(j, seg) -> radius factor."""
        verts, faces, uvs = [], [], []
        ln = [0.0]
        for i in range(1, len(prof)):
            ln.append(ln[-1] + math.hypot(prof[i][0] - prof[i - 1][0], prof[i][1] - prof[i - 1][1]))
        rmax = max(q[0] for q in prof)
        o = uvo or (self.r(0, 4), self.r(0, 4))
        for i, (rr, z) in enumerate(prof):
            for j in range(seg):
                a = TAU * j / seg + rot
                k = flute(j, seg) if flute and 0 < i < len(prof) - 1 else (flute(j, seg) if flute else 1.0)
                k += self.r(wob) if wob else 0.0
                verts.append(Vector((rr * k * math.cos(a), rr * k * math.sin(a), z)))
        step = TAU * rmax / seg
        for i in range(len(prof) - 1):
            for j in range(seg):
                k = (j + 1) % seg
                f = [i * seg + j, i * seg + k, (i + 1) * seg + k, (i + 1) * seg + j]
                w = [(j * step, ln[i]), ((j + 1) * step, ln[i]), ((j + 1) * step, ln[i + 1]), (j * step, ln[i + 1])]
                if prof[i + 1][0] < 1e-4:
                    f, w = f[:3], w[:3]
                elif prof[i][0] < 1e-4:
                    f, w = [f[0], f[2], f[3]], [w[0], w[2], w[3]]
                faces.append(tuple(f))
                uvs.append([(a + o[0], b + o[1]) for a, b in w])
        for on, i, rev in ((capt, len(prof) - 1, False), (capb, 0, True)):
            if not on or prof[i][0] < 1e-4:
                continue
            s = len(verts)
            verts.extend(verts[i * seg + j].copy() for j in range(seg))
            verts.append(Vector((0, 0, prof[i][1])))
            for j in range(seg):
                f = (s + j, s + (j + 1) % seg, s + seg)
                f = f[::-1] if rev else f
                faces.append(f)
                uvs.append([(verts[q].x + o[0], verts[q].y + o[1]) for q in f])
        self.add(verts, faces, uvs, mat, tint or self.tint(), m)

    def blob(self, c, r, mat, squash=0.8, tint=None, small=False):
        """Small lumpy clump (20 triangles, 8 if small) for flower boxes, embers and moss."""
        if small:
            v = [Vector(q) * r * self.r(0.8, 1.2) for q in ((1, 0, 0), (0, 1, 0), (-1, 0, 0), (0, -1, 0), (0, 0, squash), (0, 0, -squash))]
            f = [(i, (i + 1) % 4, 4) for i in range(4)] + [((i + 1) % 4, i, 5) for i in range(4)]
            self.add(v, f, [[(v[i].x, v[i].z) for i in ff] for ff in f], mat, tint or self.tint(0.7, 1.0), T(*c))
            return
        t = (1 + math.sqrt(5)) / 2
        v = [Vector(q).normalized() for q in ((-1, t, 0), (1, t, 0), (-1, -t, 0), (1, -t, 0), (0, -1, t), (0, 1, t),
                                              (0, -1, -t), (0, 1, -t), (t, 0, -1), (t, 0, 1), (-t, 0, -1), (-t, 0, 1))]
        f = [(0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6),
             (7, 1, 8), (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10),
             (8, 6, 7), (9, 8, 1)]
        v = [Vector((q.x, q.y, q.z * squash)) * r * self.r(0.78, 1.18) for q in v]
        self.add(v, f, [[(v[i].x, v[i].z) for i in ff] for ff in f], mat, tint or self.tint(0.7, 1.0), T(*c))

    def quad(self, a, b, c, d, mat, uv=None, tint=None, cuts=(1, 1)):
        """Flat panel a-b-c-d (counter-clockwise from outside), U along a-b in metres. uv = value of U, V at a."""
        a, b, c, d = (Vector(q) for q in (a, b, c, d))
        uv = uv or (0.0, 0.0)
        lu, lv = (b - a).length, (d - a).length
        nu, nv = cuts
        verts, faces, uvs = [], [], []
        for j in range(nv + 1):
            for i in range(nu + 1):
                s, t = i / nu, j / nv
                verts.append(a.lerp(b, s).lerp(d.lerp(c, s), t))
        for j in range(nv):
            for i in range(nu):
                k = j * (nu + 1) + i
                faces.append((k, k + 1, k + nu + 2, k + nu + 1))
                uvs.append([(uv[0] + lu * x / nu, uv[1] + lv * y / nv) for x, y in ((i, j), (i + 1, j), (i + 1, j + 1), (i, j + 1))])
        self.add(verts, faces, uvs, mat, tint)

    def wall(self, x0, x1, z0, z1, mat, holes=(), uvo=(0, 0), z=0.0, tint=None, zcuts=()):
        """Panel on the current board with rectangular holes (x0, x1, y0, y1)."""
        xs = sorted({x0, x1} | {clamp(h[k], x0, x1) for h in holes for k in (0, 1)})
        ys = sorted({z0, z1} | {clamp(h[k], z0, z1) for h in holes for k in (2, 3)} | {c for c in zcuts if z0 < c < z1})
        for i in range(len(xs) - 1):
            for j in range(len(ys) - 1):
                cx, cy = (xs[i] + xs[i + 1]) / 2, (ys[j] + ys[j + 1]) / 2
                if any(h[0] < cx < h[1] and h[2] < cy < h[3] for h in holes):
                    continue
                self.quad((xs[i], ys[j], z), (xs[i + 1], ys[j], z), (xs[i + 1], ys[j + 1], z), (xs[i], ys[j + 1], z), mat,
                          (xs[i] + uvo[0], ys[j] + uvo[1]), tint)

    # ------------------------------------------------ roofs ------------------------------------------------
    def tiles(self, srf, lims, mat, exp=0.5, wid=0.45, th=0.055, round_=0.06, skip=None, jit=1.0, um=0.0,
              lo=0.74, hi=1.0, t0=0.0):
        """Rows of separate tiles on srf(u, t): t = t0 at the ridge, 1 at the eave. lims(t) -> (u0, u1)."""
        N = 32
        s = [0.0]
        pr = srf(um, t0)
        for i in range(1, N + 1):
            q = srf(um, lerp(t0, 1.0, i / N))
            s.append(s[-1] + (q - pr).length)
            pr = q

        def at(d):
            d = clamp(d, 0.0, s[-1])
            for i in range(1, N + 1):
                if s[i] >= d:
                    return lerp(t0, 1.0, (i - 1 + (d - s[i - 1]) / max(1e-6, s[i] - s[i - 1])) / N)
            return 1.0

        rows = max(1, round(s[-1] / exp))
        ex = s[-1] / rows
        for i in range(rows):
            s0, s1 = max(0.0, (i - 0.22) * ex), (i + 1) * ex
            ta, tb = at(s0), at(s1)
            a0, b0 = lims(ta)
            a1, b1 = lims(tb)
            n = max(1, round((b1 - a1) / wid))
            w = (b1 - a1) / n
            ed = [a1 + (j - 0.5 * (i % 2)) * w for j in range(n + 2)]
            ed = [clamp(e, a1, b1) if (e <= a1 or e >= b1) else e + self.r(0.05 * w) * jit for e in ed]
            for j in range(n + 1):
                ul, ur = ed[j] + 0.006, ed[j + 1] - 0.006
                if ur - ul < 0.07 or (skip and skip((ul + ur) * 0.5, (ta + tb) * 0.5)):
                    continue
                um2 = (ul + ur) * 0.5
                P0, P1 = srf(clamp(ul, a0, b0), ta), srf(clamp(ur, a0, b0), ta)
                P2, P3 = srf(ur, tb), srf(ul, tb)
                nn = (P2 - P3).cross(P0 - P3)
                if nn.length < 1e-7:
                    nn = (P2 - P3).cross(P1 - P3)
                nn.normalize()
                flip = nn.z < 0.0
                if flip:
                    nn.negate()
                dn = ((P3 + P2) - (P0 + P1)).normalized()
                hl, hr = th * (1 + self.r(0.28) * jit), th * (1 + self.r(0.28) * jit)
                bev = th * 0.45
                sl = self.r(0.03) * jit
                P3, P2 = P3 + dn * (sl + self.r(0.012)), P2 + dn * (sl + self.r(0.012))
                M0 = (P3 + P2) * 0.5 + dn * round_
                hm = (hl + hr) * 0.5 + 0.008
                if round_ > 0:
                    lo3, hs = [P3, M0, P2], [hl, hm, hr]
                else:
                    lo3, hs = [P3, P2], [hl, hr]
                v = [P0 + nn * 0.010, P1 + nn * 0.010]
                k = len(lo3)
                v += [q - dn * bev + nn * h for q, h in zip(lo3, hs)]
                v += [q + nn * (h - bev) for q, h in zip(lo3, hs)]
                v += [q - nn * 0.02 for q in lo3]
                su, sv = um2, s[-1] - s1
                tri = [(0,) + tuple(range(2, 2 + k)) + (1,)]
                for lv in (2, 2 + k):
                    for q in range(k - 1):
                        tri.append((lv + q, lv + k + q, lv + k + q + 1, lv + q + 1))
                uu = [clamp(ul, a0, b0), clamp(ur, a0, b0)] + ([ul, su, ur] if k == 3 else [ul, ur]) * 3
                vv = [sv + (s1 - s0)] * 2 + [sv + bev] * k + [sv] * k + [sv - th * 0.5] * k
                if flip:
                    tri = [t[::-1] for t in tri]
                self.add(v, tri, [[(uu[q], vv[q]) for q in t] for t in tri], mat, self.tint(lo, hi))
        return s[-1]

    def sheet(self, srf, lims, nu, nt, mat, off=0.0, flip=False, t0=0.0):
        """Plain surface under (off < 0) or over a roof slope."""
        verts, faces, uvs = [], [], []
        g = []
        for i in range(nt + 1):
            t = lerp(t0, 1.0, i / nt)
            a, b = lims(t)
            row = []
            for j in range(nu + 1):
                u = lerp(a, b, j / nu)
                q = srf(u, t)
                e = 0.01
                du = srf(u + e, t) - srf(u - e, t)
                dt = srf(u, min(1, t + e)) - srf(u, max(0, t - e))
                nn = dt.cross(du).normalized()
                if nn.z < 0:
                    nn.negate()
                row.append(len(verts))
                verts.append(q + nn * off)
                g.append((u, -t * 4.0))
            if i:
                for j in range(nu):
                    f = (prev[j], prev[j + 1], row[j + 1], row[j])
                    faces.append(f)
            prev = row
        q = verts[faces[0][1]] - verts[faces[0][0]]
        nrm = None
        for f in faces:
            nrm = (verts[f[1]] - verts[f[0]]).cross(verts[f[2]] - verts[f[0]])
            if nrm.length > 1e-6:
                break
        if (nrm.z < 0) != flip:
            faces = [f[::-1] for f in faces]
        self.add(verts, faces, [[g[i] for i in f] for f in faces], mat)

    def ridge(self, pts, rad, mat, seg=0.45, over=0.10):
        """Half-round cap tiles along a ridge or hip."""
        pts = [Vector(q) for q in pts]
        s = [0.0]
        for i in range(1, len(pts)):
            s.append(s[-1] + (pts[i] - pts[i - 1]).length)

        def at(d):
            for i in range(1, len(pts)):
                if s[i] >= d - 1e-6:
                    return pts[i - 1].lerp(pts[i], (d - s[i - 1]) / max(1e-6, s[i] - s[i - 1]))
            return pts[-1]

        n = max(1, round(s[-1] / seg))
        st = s[-1] / n
        for i in range(n):
            a, b = at(max(0.0, (i - over) * st)), at((i + 1) * st)
            t = (b - a).normalized()
            x = Vector((0, 0, 1)).cross(t).normalized()
            z = t.cross(x)
            ra, rb = rad * self.r(0.86, 0.93), rad * self.r(1.0, 1.1)
            yaw = self.r(0.05)
            x = (x + t * yaw).normalized()
            ang = [math.radians(q) for q in (-18, 35, 90, 145, 198)]
            v = [a + x * (ra * math.cos(q)) + z * (ra * math.sin(q) * 0.9) for q in ang]
            v += [b + x * (rb * math.cos(q)) + z * (rb * math.sin(q) * 0.9) for q in ang]
            v += [b + x * (rb * 0.78 * math.cos(q)) + z * (rb * 0.72 * math.sin(q) - 0.01) for q in ang]
            f, w = [], []
            for k in range(4):
                f.append((k, k + 1, 6 + k, 5 + k))
                f.append((5 + k, 6 + k, 11 + k, 10 + k))
                ar = rad * 0.9
                w.append([(0, k * ar), (0, (k + 1) * ar), (st, (k + 1) * ar), (st, k * ar)])
                w.append([(0, 0), (ar, 0), (ar, 0.05), (0, 0.05)])
            nn = (v[2] - v[1]).cross(v[6] - v[1])
            if nn.dot(z) < 0:
                f, w = [q[::-1] for q in f], [q[::-1] for q in w]
            self.add(v, f, w, mat, self.tint(0.76, 1.0))

    # ------------------------------------------------ finish ------------------------------------------------
    def finish(self, M):
        if self.warp:
            self.V = [self.warp(v) for v in self.V]
        me = bpy.data.meshes.new(self.name)
        me.from_pydata([tuple(v) for v in self.V], [], self.F)
        uv = me.uv_layers.new(name="UVMap")
        uv.data.foreach_set("uv", [c for f in self.UV for q in f for c in q])
        col = me.color_attributes.new(name="Col", type="BYTE_COLOR", domain="CORNER")
        col.data.foreach_set("color_srgb", [c for f, t in zip(self.F, self.C) for _ in f for c in t])
        for n in self.mats:
            rgb, rough = COLOURS[n]
            me.materials.append(M(n, rgb, rough))
        me.polygons.foreach_set("material_index", self.MI)
        me.polygons.foreach_set("use_smooth", [True] * len(self.F))
        me.update()
        self._normals(me)
        me["made_by_map_script"] = True
        return me

    def _normals(self, me, limit=52.0):
        """Area-weighted normals: big faces stay flat, bevels carry the rounding, corners above `limit` degrees stay hard."""
        cosl = math.cos(math.radians(limit))
        nf = [p.normal.copy() for p in me.polygons]
        ar = [p.area for p in me.polygons]
        per = [[] for _ in me.vertices]
        for p in me.polygons:
            for v in p.vertices:
                per[v].append(p.index)
        out = []
        for p in me.polygons:
            n0 = nf[p.index]
            for v in p.vertices:
                n = Vector()
                for q in per[v]:
                    if nf[q].dot(n0) > cosl:
                        n += nf[q] * ar[q]
                out.append(n.normalized() if n.length > 1e-12 else n0)
        me.normals_split_custom_set(out)

    def tris(self):
        return sum(len(f) - 2 for f in self.F)


def rect(w, h, b=0.0):
    """Chamfered rectangle section, counter-clockwise."""
    x, y = w * 0.5, h * 0.5
    if b <= 0:
        return [(-x, -y), (x, -y), (x, y), (-x, y)]
    return [(-x + b, -y), (x - b, -y), (x, -y + b), (x, y - b), (x - b, y), (-x + b, y), (-x, y - b), (-x, -y + b)]


# ================================================================ houses ===========================================
class GableRoof:
    """Curved, sagging saddle roof. axis "y": ridge runs front to back; "x": ridge runs left to right.
    side -1/+1, u = metres along the ridge, t = 0 at the ridge .. 1 at the eave."""

    def __init__(self, axis, S, L, ze, zr, sag=0.18, curve=0.3, lean=0.0, hip=None, kick=0.0):
        self.axis, self.S, self.L, self.ze, self.zr = axis, S, L, ze, zr
        self.sag, self.curve, self.lean, self.hip, self.kick = sag, curve, lean, hip, kick

    def h(self, u, t):
        k = u / self.L
        zr = self.zr - self.sag * (1.0 - k * k)
        ze = self.ze - 0.05 * (1.0 - k * k) + self.kick * k ** 4
        a = 1.0 - t
        return ze + (zr - ze) * ((1.0 - self.curve) * a + self.curve * a ** 3)

    def f(self, side, u, t):
        lat = lerp(self.lean * (u / self.L), side * self.S, t)
        z = self.h(u, t)
        return Vector((lat, u, z)) if self.axis == "y" else Vector((u, lat, z))

    def lims(self, t):
        if self.hip and t < self.hip[1]:
            q = self.L - self.hip[0] * (1.0 - t / self.hip[1])
            return (-q, q)
        return (-self.L, self.L)

    def z_at(self, x, y):
        u, lat = (y, x) if self.axis == "y" else (x, y)
        return self.h(clamp(u, -self.L, self.L), clamp(abs(lat) / self.S, 0.0, 1.0))


def barge(p, f, w, h, b, n=6, t0=0.0, drop=0.07):
    """Board following a roof edge. f(t) -> (point, outward direction)."""
    fr = []
    for i in range(n + 1):
        t = lerp(1.0, t0, i / float(n))
        q, out = f(t)
        z = (f(max(t0, t - 0.02))[0] - f(min(1.0, t + 0.02))[0]).normalized()
        y = z.cross(out).normalized()
        if y.z < 0:
            y = -y
        fr.append(frame(q - y * drop, y.cross(z), y, z))
    p.sweep(fr, rect(w, h, b), "House Timber", caps=True)


def roof_build(p, rf, exp=0.52, wid=0.5, skip=None, rafters=True):
    L = rf.L
    ud = Vector((0, 1, 0)) if rf.axis == "y" else Vector((1, 0, 0))
    up = Vector((0, 0, 1))
    for side in (-1, 1):
        srf = lambda u, t, s=side: rf.f(s, u, t)
        p.tiles(srf, rf.lims, "House Roof", exp, wid, 0.06, 0.07, skip=(lambda u, t, s=side: skip(s, u, t)) if skip else None)
        p.sheet(srf, rf.lims, 4, 4, "House Dark", off=-0.10, flip=True)
        # eaves board and rafter tails
        fr = []
        for i in range(5):
            q = rf.f(side, lerp(-L, L, i / 4.0), 1.0)
            fr.append(frame(q + Vector((0, 0, -0.09)), up.cross(ud), up, ud))
        p.sweep(fr, rect(0.07, 0.15, 0.015), "House Timber", caps=False)
        if rafters:
            for i in range(6):
                u = lerp(-L + 0.45, L - 0.45, i / 5.0)
                d = Vector((0, 0, -0.18))
                p.beam(rf.f(side, u, 0.80) + d, rf.f(side, u, 0.985) + d, 0.11, 0.15, "House Timber", b=0.015, drop="x- z+", tint=p.tint(0.6, 0.85))
        t0 = rf.hip[1] if rf.hip else 0.0
        for e in (-1, 1):
            barge(p, lambda t: (rf.f(side, e * (L + 0.02), t), ud * e), 0.09, 0.27, 0.02, 6, t0)
    if rf.hip:
        hu, th = rf.hip
        for e in (-1, 1):
            def edge(side, t, e=e):
                return rf.f(side, e * (L - hu * (1.0 - t)), t * th)

            def srf(s, t, e=e):
                a, b = edge(-1, t), edge(1, t)
                w = (b - a).length
                return a.lerp(b, s / w + 0.5) if w > 1e-5 else a

            def lm(t):
                w = (edge(1, t) - edge(-1, t)).length * 0.5
                return (-w, w)
            p.tiles(srf, lm, "House Roof", exp, wid, 0.06, 0.07)
            p.sheet(srf, lm, 2, 2, "House Dark", off=-0.10, flip=True, t0=0.02)
            a, b = edge(-1, 1.0), edge(1, 1.0)
            p.beam(a + Vector((0, 0, -0.1)), b + Vector((0, 0, -0.1)), 0.08, 0.17, "House Timber", b=0.015)
            for side in (-1, 1):
                p.ridge([edge(side, t) + Vector((0, 0, 0.03)) for t in (0.0, 0.33, 0.66, 1.0)], 0.13, "House Roof", 0.42)
    a, b = rf.lims(0)
    p.ridge([rf.f(1, lerp(a, b, i / 8.0), 0.0) + Vector((0, 0, 0.035)) for i in range(9)], 0.17, "House Roof", 0.46)


def window(p, u, h, w, hh, shutters=True, box=False, bars=2, sill=True, depth=0.0):
    """Framed window on the current board, centred on (u, h)."""
    tm = "House Timber"
    up = (0, 0, 1)
    with p.at(T(u, h, depth)):
        x, y = w * 0.5, hh * 0.5
        p.quad((-x, -y, 0.015), (x, -y, 0.015), (x, y, 0.015), (-x, y, 0.015), "House Window", (0, 0))
        for s in (-1, 1):
            p.beam((s * (x + 0.04), -y - 0.06, 0.045), (s * (x + 0.04), y + 0.1, 0.045), 0.11, 0.11, tm, up, b=0.018, drop="z- x- x+")
        p.beam((-x - 0.13, y + 0.06, 0.055), (x + 0.13, y + 0.06, 0.055), 0.13, 0.15, tm, up, b=0.02, drop="z-")
        if sill:
            p.beam((-x - 0.15, -y - 0.06, 0.08), (x + 0.15, -y - 0.06, 0.08), 0.10, 0.20, tm, up, b=0.02, drop="z-")
        p.beam((0, -y, 0.03), (0, y, 0.03), 0.045, 0.05, tm, up, b=0.01, drop="z- x- x+")
        for i in range(1, bars + 1):
            yy = lerp(-y, y, i / (bars + 1.0))
            p.beam((-x, yy, 0.028), (x, yy, 0.028), 0.04, 0.045, tm, up, b=0.01, drop="z- x- x+")
        if shutters:
            sw = w * 0.42
            for s in (-1, 1):
                m = T(s * (x + 0.11 + sw * 0.5), p.r(0.015), 0.055) @ R("Z", p.r(2.5)) @ R("Y", -s * p.r(2, 7))
                with p.at(m):
                    tn = p.tint(0.82, 1.0)
                    for k in (-1, 1):
                        p.plank(T(k * sw * 0.25, 0, 0) @ R("Z", 90), (hh + 0.1, sw * 0.49, 0.06), "House Door", b=0.014, tint=tn)
                    for yy in (-y * 0.6, y * 0.6):
                        p.plank(T(0, yy, 0.045), (sw * 0.94, 0.09, 0.04), "House Door", b=0.012, tint=p.tint(0.7, 0.8))
        if box:
            yb = -y - 0.24
            p.beam((-x - 0.06, yb, 0.17), (x + 0.06, yb, 0.17), 0.21, 0.24, tm, up, b=0.02, drop="z-")
            n = 5
            for i in range(n):
                xx = lerp(-x, x, i / (n - 1.0))
                p.blob((xx + p.r(0.03), yb + 0.14 + p.r(0.03), 0.17 + p.r(0.03)), 0.15, "House Plant", 1.0)
                for k in range(2):
                    p.blob((xx + p.r(0.11), yb + 0.25 + p.r(0.05), 0.20 + p.r(0.09)), 0.05, "House Bloom", 1.0, small=True)


def lantern(p, pos, out, s=1.0, arm=0.28):
    """Iron bracket and warm lantern hanging from a wall. out = direction away from the wall."""
    pos, out = Vector(pos), Vector(out).normalized()
    tip = pos + out * arm
    p.beam(pos, tip + out * 0.04, 0.035, 0.035, "Iron", b=0.006, drop="x-")
    p.beam(pos + Vector((0, 0, -0.2)), tip + Vector((0, 0, -0.01)), 0.025, 0.025, "Iron", b=0.0, drop="x- x+")
    with p.at(T(*tip) @ T(0, 0, -0.10 * s) @ Matrix.Scale(s, 4)):
        p.lathe([(0.015, 0.10), (0.025, 0.02), (0.13, -0.04), (0.13, -0.06)], 6, "Iron", capt=False)
        p.lathe([(0.075, -0.31), (0.10, -0.06)], 6, "House Window", capt=False)
        p.lathe([(0.0, -0.35), (0.09, -0.34), (0.105, -0.30), (0.08, -0.30)], 6, "Iron", capt=False)
        for i in range(3):
            a = TAU * i / 3
            p.beam((0.088 * math.cos(a), 0.088 * math.sin(a), -0.31), (0.115 * math.cos(a), 0.115 * math.sin(a), -0.05), 0.018, 0.018, "Iron", b=0, drop="x- x+")


def stone_row(p, x0, x1, y0, y1, d, mat, lo=0.5, hi=0.95, ins=0.05, gap=0.018, hole=None, tint=(0.74, 1.0)):
    """One course of raised stones of random widths on the current board."""
    x = x0
    while x < x1 - 0.05:
        w = p.r(lo, hi)
        e = x + w if x1 - (x + w) > lo * 0.8 else x1
        cuts = [(x, e)]
        if hole:
            a, b = hole
            cuts = [c for c in ((x, min(e, a)), (max(x, b), e)) if c[1] - c[0] > 0.12]
        for c0, c1 in cuts:
            j = lambda: p.r(0.012)
            p.pillow([(c0 + gap, y0 + gap + j()), (c1 - gap, y0 + gap + j()), (c1 - gap, y1 - gap + j()), (c0 + gap, y1 - gap + j())], d, ins, mat,
                     tint=p.tint(*tint))
        x = e


def plinth(p, k, dist, x0, x1, h, mat="House Stone", hole=None, rows=2, z0=-0.45, d=0.075):
    """Rough stone footing on side k, stones standing out to `dist` from the middle."""
    with p.at(side_frame(k, dist - d)):
        p.wall(x0, x1, z0, h, mat, [(hole[0], hole[1], -9, 9)] if hole else [], tint=(0.55, 0.53, 0.5, 1))
        y = z0 + 0.35
        for r in range(rows):
            y1 = h if r == rows - 1 else lerp(y, h, 0.52 + p.r(0.04))
            stone_row(p, x0, x1, y, y1, d, mat, hole=hole)
            y = y1


def chimney(p, x, y, z0, z1, w=0.85, pots=2):
    n = max(3, round((z1 - z0) / 0.55))
    ox, oy = 0.0, 0.0
    for i in range(n):
        a, b = lerp(z0, z1, i / n), lerp(z0, z1, (i + 1) / n)
        k = lerp(1.0, 0.82, i / (n - 1.0))
        ox += p.r(0.025)
        oy += p.r(0.025)
        p.block(T(x + ox, y + oy, (a + b) * 0.5) @ R("Z", p.r(3.5)), (w * k, w * k, b - a + 0.02), "House Stone", b=0.055, jit=0.018, drop="z-",
                tint=p.tint(0.72, 1.0), grain="")
    p.block(T(x + ox, y + oy, z1 + 0.07) @ R("Z", 3), (w * 1.02, w * 1.02, 0.16), "House Stone", b=0.04, jit=0.012, grain="", tint=p.tint(0.65, 0.8))
    for i in range(pots):
        dx = (i - (pots - 1) * 0.5) * 0.36
        s = p.r(0.85, 1.1)
        p.lathe([(0.10 * s, 0), (0.135 * s, 0.05), (0.11 * s, 0.30 * s), (0.145 * s, 0.34 * s), (0.135 * s, 0.40 * s), (0.08 * s, 0.39 * s)], 8,
                "House Roof", T(x + ox + dx, y + oy + p.r(0.04), z1 + 0.15), capt=True)


def door_set(p, y):
    """Open doorway in the front wall at plane y: posts, lintel, threshold, step and a leaf standing open inside."""
    a, top = HOUSE_DOOR * 0.5, HOUSE_DOOR_TOP
    for s in (-1, 1):
        p.block(T(s * (a + 0.12), y + 0.10, (top + 0.2) * 0.5), (0.24, 0.50, top - 0.2), "House Timber", b=0.03, grain="z", drop="z-")
        tri = [(0, 0), (0, -0.30), (0.07, -0.16), (0.16, -0.07), (0.30, 0)]
        if s > 0:
            tri = [(-q[0], q[1]) for q in tri[::-1]]
        p.prism(tri, side_frame(0, -y + 0.02) @ T(s * a, top, 0), 0.10, "House Timber", b=0.015)
    p.beam((-a - 0.42, y + 0.08, top + 0.14), (a + 0.42, y + 0.08, top + 0.14), 0.56, 0.28, "House Timber", b=0.035)
    # threshold and step: rises stay under 0.25 m for the whole range of house scales
    fl = HOUSE_FLOOR
    p.block(T(0, y + 0.02, fl - 0.2), (HOUSE_DOOR, 0.5, 0.4), "House Stone", b=0.03, drop="z- x- x+", grain="")
    p.rock(T(0.02, y - 0.42, 0.06), (1.95, 0.62, 0.52), "House Stone", n=(2, 1, 1), rnd=0.06, amp=0.012, chips=1, chip=0.1, drop="z-")
    # leaf, hinged on the left post, opened inwards past 90 degrees
    with p.at(T(-a - 0.02, y + 0.36, fl + 0.03) @ R("Z", 97)):
        w, h = 1.42, top - fl - 0.10
        for i in range(4):
            p.block(T((i + 0.5) * w / 4, 0, h * 0.5), (w / 4 - 0.008, 0.07, h), "House Door", b=0.014, grain="z")
        for z in (0.35, h - 0.35):
            p.block(T(w * 0.48, -0.045, z), (w * 0.9, 0.03, 0.10), "Iron", b=0.008, grain="x", drop="y+")
            p.block(T(w * 0.48, 0.045, z), (w * 0.9, 0.03, 0.10), "Iron", b=0.008, grain="x", drop="y-")


def fireplace(p, sx, y, zc):
    """Hearth against the side wall x = 3.2 * sx, under the chimney."""
    x = sx * 3.2
    d = 0.52
    fl = HOUSE_FLOOR
    for s in (-1, 1):
        p.block(T(x - sx * d / 2, y + s * 0.62, fl + 0.55), (d, 0.32, 1.1), "House Stone", b=0.04, grain="", jit=0.01, drop="z-")
    p.block(T(x - sx * (d / 2 + 0.03), y, fl + 1.2), (d + 0.12, 1.75, 0.2), "House Timber", b=0.03, grain="y")
    p.block(T(x - sx * d * 0.42, y, (fl + 1.28 + zc) / 2), (d * 0.84, 1.25, zc - fl - 1.28), "House Stone", b=0.05, grain="", drop="z- z+", taper=(1.0, 0.75))
    bx = x - sx * 0.03
    q = [(bx, y - sx * 0.48, fl), (bx, y + sx * 0.48, fl), (bx, y + sx * 0.48, fl + 1.12), (bx, y - sx * 0.48, fl + 1.12)]
    p.quad(*q[::-1], "House Dark", tint=(0.35, 0.3, 0.3, 1))
    for k in range(3):
        p.tube([(x - sx * 0.28 + p.r(0.04), y - 0.26, fl + 0.07 + 0.05 * k), (x - sx * 0.24 + p.r(0.06), y + 0.28, fl + 0.07 + 0.06 * k)], 0.055, 6, "House Dark", caps=True)
    for k in range(5):
        p.blob((x - sx * 0.25 + p.r(0.07), y + p.r(0.22), fl + 0.12 + p.r(0.03)), p.r(0.07, 0.12), "House Window", 1.2, small=True)


HOUSES = (
    dict(axis="y", S=4.05, L=3.62, ze=4.12, zr=8.35, sag=0.20, curve=0.30, lean=0.10, hip=None, chim=(1, 0.9, 8.6), warp=0.10, jetty=0.0,
         dormer=None, braces=1),
    dict(axis="x", S=3.66, L=4.05, ze=4.10, zr=7.75, sag=0.28, curve=0.30, lean=-0.10, hip=None, chim=(-1, 0.9, 8.5), warp=-0.08, jetty=0.0,
         dormer=(0.15, 1.9, 2.75, 6.2, 7.2), braces=0),
    dict(axis="y", S=4.05, L=3.66, ze=4.05, zr=9.10, sag=0.14, curve=0.42, lean=-0.16, hip=(1.25, 0.46), chim=(-1, -0.7, 9.0), warp=-0.26, jetty=0.0,
         dormer=None, braces=2),
    dict(axis="x", S=3.72, L=4.08, ze=4.12, zr=8.10, sag=0.22, curve=0.34, lean=0.08, hip=None, chim=(1, 1.1, 9.2), warp=0.12, jetty=0.24,
         dormer=(-0.05, 3.3, 3.28, 5.7, 7.75), braces=1),
)
NOBACK = "z- x- x+"     # beam lying on a wall with hidden ends


def dormer(p, c, rf, wt):
    """Small window dormer or big cross gable on the front slope. Returns the skip test for the main roof's tiles."""
    tm, wl, up = "House Timber", "House Wall", (0, 0, 1)
    dx, dw, yf, ez, rz = c["dormer"]
    yb = -yf
    while yb < 0 and rf.z_at(dx, yb) < rz:
        yb += 0.05
    S = dw * 0.5 + 0.30
    L = (yb + yf + 0.57) * 0.5
    yc = (-yf - 0.32 + yb + 0.25) * 0.5
    big = dw > 2.5
    z0 = wt - 0.1 if big else rf.z_at(dx, -yf) - 0.25
    dr = GableRoof("y", S, L, ez - 0.12, rz, 0.05, 0.22, 0.04, None, 0.04)
    with p.at(T(dx, yc, 0)):
        e, w = (0.52, 0.5) if big else (0.40, 0.42)
        for sd in (-1, 1):
            srf = lambda u, t, q=sd: dr.f(q, u, t)
            hid = lambda u, t, q=sd: dr.f(q, u, t).z < rf.z_at(dx + dr.f(q, u, t).x, yc + u) - 0.12
            p.tiles(srf, dr.lims, "House Roof", e, w, 0.055, 0.06, skip=hid)
            p.sheet(srf, dr.lims, 1, 3, "House Dark", off=-0.08, flip=True)
            barge(p, lambda t: (dr.f(sd, -L - 0.02, t), Vector((0, -1, 0))), 0.08, 0.21, 0.018, 5, 0.0, 0.055)
            q = dr.f(sd, 0, 1.0)
            p.beam((q.x, -L, q.z - 0.08), (q.x, 0.0 if big else L * 0.2, q.z - 0.08), 0.06, 0.12, tm, b=0.012)
        p.ridge([dr.f(1, lerp(-L, L, i / 4.0), 0) + Vector((0, 0, 0.03)) for i in range(5)], 0.14, "House Roof", 0.42)
    with p.at(side_frame(0, yf) @ T(dx, 0, 0)):
        hw = dw * 0.5
        rp = [(dr.f(1, -L, t).x, dr.f(1, -L, t).z - 0.10) for t in (hw / S, hw / S * 0.6, hw / S * 0.3, 0.0)]
        p.prism([(-hw, z0), (hw, z0)] + rp + [(-q[0], q[1]) for q in rp[:-1]][::-1], Matrix.Identity(4), 0.0, wl, b=0.0, sides=False, tint=(1, 1, 1, 1))
        if big:
            zc = ez + 0.55
            p.beam((-hw + 0.42, zc, 0.05), (hw - 0.42, zc, 0.05), 0.19, 0.13, tm, up, b=0.02, drop=NOBACK)
            p.beam((0, zc, 0.045), (0, rz - 0.3, 0.045), 0.17, 0.12, tm, up, b=0.02, drop=NOBACK)
            for q in (-1, 1):
                p.beam((q * 0.78, z0, 0.035), (q * 0.72, zc, 0.035), 0.16, 0.11, tm, up, b=0.018, drop=NOBACK)
                p.beam((q * (hw - 0.15), z0 + 0.15, 0.03), (q * 0.85, zc - 0.1, 0.03), 0.14, 0.10, tm, up, b=0.018, drop=NOBACK)
                p.beam((q * 0.08, zc + 0.75, 0.03), (q * 0.85, zc + 0.1, 0.03), 0.13, 0.10, tm, up, b=0.015, drop=NOBACK)
            window(p, 0, lerp(z0, zc, 0.50), 1.05, 1.0, False, bars=2, box=True)
        else:
            ht = rp[0][1]
            p.quad((hw, z0, 0), (hw, z0, -2.2), (hw, ht, -2.2), (hw, ht, 0), wl)
            p.quad((-hw, z0, -2.2), (-hw, z0, 0), (-hw, ht, 0), (-hw, ht, -2.2), wl)
            for q in (-1, 1):
                p.beam((q * (hw - 0.08), z0, 0.03), (q * (hw - 0.08), ht + 0.05, 0.03), 0.17, 0.14, tm, up, b=0.02, drop="z- x-")
            window(p, 0, lerp(z0 + 0.25, ht, 0.52), 0.95, 0.95, False, bars=1, box=True)
            p.beam((-hw, ht + 0.02, 0.04), (hw, ht + 0.02, 0.04), 0.16, 0.13, tm, up, b=0.02, drop=NOBACK)

    def skip(sd, u, t):
        q = rf.f(-1, u, t)
        return sd < 0 and abs(u - dx) < dw * 0.5 - 0.2 and q.y > -yf + 0.25 and q.z < dr.h(0, min(1.0, abs(u - dx) / S)) - 0.25
    return skip


def gable(p, k, c, rf, s, pl, lat, wt):
    """Timbered wall under the roof on side s, plane at distance pl."""
    tm, up = "House Timber", (0, 0, 1)
    sg = 1 if s in (0, 1) else -1
    u = {0: -1, 1: 1, 2: 1, 3: -1}[s] * pl
    t0 = rf.hip[1] + 0.015 if rf.hip else 0.0

    def pt(side, t, dz=-0.11):
        q = rf.f(side, u, t)
        return ((q.x if c["axis"] == "y" else q.y) * sg, q.z + dz)
    ts = [lerp(lat / c["S"], t0, i / 5.0) for i in range(6)]
    right, left = [pt(sg, t) for t in ts], [pt(-sg, t) for t in ts]
    poly = [(-lat, wt - 0.1), (lat, wt - 0.1)] + right + (left[::-1] if t0 > 0 else left[:-1][::-1])
    with p.at(side_frame(s, pl)):
        p.prism(poly, Matrix.Identity(4), 0.02, "House Wall", b=0.0, sides=False, tint=(1, 1, 1, 1), uvo=(0.7, 0))
        ztop = pt(1, t0)[1]
        zc = lerp(wt, ztop, 0.46)

        def half_at(z):
            for i in range(60):
                q = pt(1, i / 60.0)
                if q[1] <= z:
                    return abs(q[0])
            return lat
        hw = half_at(zc + 0.15) - 0.02
        p.beam((-hw, zc, 0.05), (hw, zc, 0.05), 0.20, 0.13, tm, up, b=0.02, drop=NOBACK)
        if k != 2:
            p.beam((0.02, zc, 0.045), (0, ztop - 0.12, 0.045), 0.18, 0.12, tm, up, b=0.02, drop=NOBACK)
            for q in (-1, 1):
                p.beam((q * 0.1, zc + 0.55, 0.035), (q * half_at(zc + 0.4) * 0.80, zc + 0.12, 0.035), 0.13, 0.10, tm, up, b=0.015, drop=NOBACK)
        for q in (-1, 1):
            p.beam((q * 0.85, wt, 0.035), (q * 0.75, zc, 0.035), 0.16, 0.11, tm, up, b=0.018, drop=NOBACK)
            p.beam((q * half_at(wt + 0.35) * 0.93, wt + 0.12, 0.03), (q * 0.95, zc - 0.12, 0.03), 0.15, 0.10, tm, up, b=0.018, drop=NOBACK)
        window(p, 0, lerp(wt, zc, 0.52), 0.95, min(1.0, (zc - wt) * 0.62), False, bars=1, box=(k == 0 and s == 0))
        if k == 2:
            with p.at(T(0, zc + 0.62, 0.0)):
                p.lathe([(0.42, 0.0), (0.42, 0.09), (0.36, 0.11), (0.31, 0.09), (0.31, 0.03)], 12, tm, capt=False)
                p.lathe([(0.32, 0.035), (0.0, 0.04)], 12, "House Window", capt=False)
                p.beam((-0.31, 0, 0.05), (0.31, 0, 0.05), 0.04, 0.04, tm, up, b=0.0, drop=NOBACK)
                p.beam((0, -0.31, 0.05), (0, 0.31, 0.05), 0.04, 0.04, tm, up, b=0.0, drop=NOBACK)


def house(k):
    c = HOUSES[k]
    p = Piece("House %d" % (k + 1), ["House Wall", "House Roof", "House Timber", "House Stone", "House Dark", "House Door", "House Window",
                                     "Iron", "House Plant", "House Bloom"], 100 + k * 7)
    tm, wl = "House Timber", "House Wall"
    up = (0, 0, 1)
    rf = GableRoof(c["axis"], c["S"], c["L"], c["ze"], c["zr"], c["sag"], c["curve"], c["lean"], c["hip"], 0.06)
    a, top = HOUSE_DOOR * 0.5, HOUSE_DOOR_TOP
    half = (3.5, 3.0, 3.5, 3.0)         # half length of sides front, right, back, left
    dist = (3.0, 3.5, 3.0, 3.5)         # distance of each side's plane
    bz, mid, wt = 0.92, top + 0.14, 4.46
    je = c["jetty"]
    sx, cy, cz = c["chim"]

    def flat(x0, y0, x1, y1, w, d=0.11, z=0.035, b=0.018):
        p.beam((x0, y0, z), (x1, y1, z), w, d, tm, up, b=b, drop=NOBACK)

    # footing
    for s in range(4):
        plinth(p, s, dist[s], -half[s] + 0.25, half[s] - 0.25, bz, hole=(-a - 0.22, a + 0.22) if s == 0 else None)
    for ix in (-1, 1):
        for iy in (-1, 1):
            for r in range(2):
                w, d = (0.62, 0.42) if r else (0.44, 0.60)
                p.block(T(ix * (3.52 - w / 2), iy * (3.02 - d / 2), (0.18, 0.70)[r]), (w, d, 0.50 if r else 0.60), "House Stone", b=0.05, jit=0.014,
                        grain="", drop="" if r else "z-", tint=p.tint(0.78, 1.0))
    # walls and timber frame
    hole = (-a - 0.1, a + 0.1, -1, top + 0.05)
    for s in range(4):
        H = half[s] - 0.09
        with p.at(side_frame(s, dist[s] - 0.09)):
            p.wall(-H, H, bz - 0.04, mid if je else wt, wl, [hole] if s == 0 else [], (s * 1.7, 0), zcuts=(mid,), tint=(1, 1, 1, 1))
            spans = ((-H, -a - 0.2), (a + 0.2, H)) if s == 0 else ((-H, H),)
            for q0, q1 in spans:
                flat(q0, bz + 0.05, q1, bz + 0.05, 0.20, 0.14, 0.05, 0.02)
                if not je:
                    o = 0.2 if s == 0 else 0.0
                    flat(q0 + (o if q0 > 0 else 0), mid, q1 - (o if q1 < 0 else 0), mid, 0.22, 0.14, 0.05, 0.02)
        with p.at(side_frame(s, dist[s] - 0.09 + je)):
            H2 = H + je
            if je:
                p.wall(-H2, H2, mid, wt, wl, [], (s * 1.7, 0), tint=(1, 1, 1, 1))
                flat(-H2, mid + 0.02, H2, mid + 0.02, 0.28, 0.16, 0.04, 0.025)
                p.quad((-H2, mid - 0.1, -je), (H2, mid - 0.1, -je), (H2, mid - 0.1, 0), (-H2, mid - 0.1, 0), "House Dark")
                n = 6 if half[s] > 3.2 else 5
                for i in range(n):
                    x = lerp(-H2 + 0.3, H2 - 0.3, i / (n - 1.0))
                    if s or abs(x) > a + 0.3:
                        p.beam((x, mid - 0.20, -je - 0.1), (x, mid - 0.16, 0.10), 0.17, 0.17, tm, (0, 1, 0), b=0.025, drop="x-")
            flat(-H2, wt - 0.06, H2, wt - 0.06, 0.22, 0.14, 0.05, 0.02)
            n = 5 if s % 2 == 0 else 4
            for i in range(1, n):
                x = lerp(-H2, H2, i / float(n))
                flat(x, mid, x + p.r(0.03), wt, 0.15)
            if c["braces"]:
                for q in (-1, 1):
                    flat(q * H2, mid + 0.1, q * lerp(-H2, H2, (n - 1.0) / n), wt - 0.1, 0.14, 0.10, 0.03)
    for ix in (-1, 1):
        for iy in (-1, 1):
            zt = mid if je else wt
            p.block(T(ix * 3.36, iy * 2.86, (bz + zt) / 2), (0.30, 0.30, zt - bz), tm, b=0.035, grain="z", jit=0.01, drop="z- z+")
            if je:
                p.block(T(ix * (3.36 + je), iy * (2.86 + je), (mid + wt) / 2), (0.30, 0.30, wt - mid), tm, b=0.035, grain="z", drop="z- z+")
    # ground floor: windows, studs, braces
    wy = lerp(bz, mid, 0.52)
    for s in range(4):
        with p.at(side_frame(s, dist[s] - 0.09)):
            if s == 0:
                for q in (-1, 1):
                    window(p, q * 2.10, wy, 1.0, 1.15, True, box=(q > 0 or k % 2 == 0))
            elif s == 2:
                window(p, -1.5, wy, 1.0, 1.1, k != 1, box=k == 2)
                window(p, 1.5, wy, 1.0, 1.1, k != 1)
                flat(0, bz, 0.02, mid, 0.16)
                for q in (-1, 1):
                    flat(q * 3.2, bz + 0.1, q * 2.55, mid - 0.1, 0.15, 0.10, 0.03)
            else:
                sgn = 1 if s == 1 else -1                 # board X = y * sgn
                for q in (-1, 1):
                    flat(q * 0.95, bz, q * 0.95 + p.r(0.03), mid, 0.16)
                if (s == 1) == (sx > 0):                  # the chimney side
                    q = -1 if cy * sgn > 0 else 1
                    window(p, q * 1.95, wy, 0.85, 1.05, False, bars=1)
                    flat(-q * 1.05, bz + 0.1, -q * 2.65, mid - 0.1, 0.15, 0.10, 0.03)
                else:
                    window(p, 0.0, wy, 1.1, 1.15, False, box=k in (1, 3))
                    for q in (-1, 1):
                        flat(q * 2.7, bz + 0.1, q * 1.05, mid - 0.1, 0.15, 0.10, 0.03)
                        if c["braces"]:
                            flat(q * 1.05, bz + 0.1, q * 2.7, mid - 0.1, 0.15, 0.09, 0.025)
    door_set(p, -3.0)
    lantern(p, (a + 0.24, -3.10, 2.80), (0, -1, 0), 1.0)
    for s in ((0, 2) if c["axis"] == "y" else (1, 3)):
        gable(p, k, c, rf, s, dist[s] - 0.09 + je, half[s] - 0.05 + je, wt)
    skip = dormer(p, c, rf, wt) if c["dormer"] else None
    roof_build(p, rf, skip=skip)
    cx = sx * 2.74
    chimney(p, cx, cy, rf.z_at(cx, cy) - 0.5, cz, 0.86)
    # inside: plank floor, plaster, ceiling on beams, hearth
    fl = HOUSE_FLOOR
    p.quad((-3.2, -2.76, fl), (3.2, -2.76, fl), (3.2, 2.7, fl), (-3.2, 2.7, fl), "House Dark", tint=(1, 1, 1, 1))
    for s in range(4):
        H = (3.2, 2.7)[s % 2]
        with p.at(side_frame(s, (2.7, 3.2)[s % 2]) @ R("Y", 180)):
            p.wall(-H, H, fl - 0.02, 4.32, wl, [hole] if s == 0 else [], (s, 0), tint=(0.86, 0.84, 0.82, 1))
            for q0, q1 in ((-H, -a - 0.24), (a + 0.24, H)) if s == 0 else ((-H, H),):
                flat(q0, fl + 0.07, q1, fl + 0.07, 0.14, 0.04, 0.015, 0.01)
    p.quad((-3.2, 2.7, 4.3), (3.2, 2.7, 4.3), (3.2, -2.7, 4.3), (-3.2, -2.7, 4.3), "House Dark", tint=(0.9, 0.9, 0.9, 1))
    for x in (-2.1, 0.0, 2.1):
        p.beam((x, -2.7, 4.2), (x, 2.7, 4.2), 0.22, 0.24, tm, b=0.03, drop="x- x+ z+")
    fireplace(p, sx, cy, 4.32)
    # crooked: the upper storey leans and the whole thing is slightly out of true, the doorway is not
    w, sd = c["warp"], Vector((k * 13.1, 4.2, 7.7))

    def warp(v):
        q = clamp((v.z - 2.9) / 5.0, 0.0, 1.4)
        n = noise.noise_vector(Vector((v.x * 0.22, v.y * 0.22, v.z * 0.35)) + sd) * 0.10 * clamp((v.z - 0.9) / 2.5, 0.0, 1.0)
        return Vector((v.x + w * q * q + n.x, v.y + n.y * 0.7, v.z + n.z * 0.6 * clamp((v.z - 3.0) / 1.5, 0.0, 1.0)))
    p.warp = warp
    return p


# ================================================================ entry point ===========================================
BUILDERS = {
    "Clock Tower": [lambda: clock_tower()],
    "Lookout Tower": [lambda: lookout()],
    "Stone Shelter": [lambda: shelter()],
    "Stone Circle": [lambda: stone_circle()],
    "House": [lambda: house(0), lambda: house(1), lambda: house(2), lambda: house(3)],
    "Boardwalk": [lambda: boardwalk(0), lambda: boardwalk(1)],
    "Ruin Tunnel": [lambda: ruin_tunnel(0), lambda: ruin_tunnel(1)],
    "Ruin Arch": [lambda: ruin_arch(0), lambda: ruin_arch(1)],
    "Ruin Wall": [lambda: ruin_wall(0), lambda: ruin_wall(1)],
    "Ruin Pillar": [lambda: ruin_pillar(6.0, 0), lambda: ruin_pillar(4.0, 1), lambda: ruin_pillar(2.2, 2)],
}


def build(M, only=None, log=None):
    """All structure meshes: {name: [mesh, ...]}. only: limit to these names. log: list that receives (name, triangles, materials)."""
    out = {}
    for name, fns in BUILDERS.items():
        if only and name not in only:
            continue
        out[name] = []
        for fn in fns:
            try:
                p = fn()
            except NameError:      # not modelled yet: make_map.py falls back to its simple version
                continue
            me = p.finish(M)
            if log is not None:
                log.append((p.name, p.tris(), len(me.materials)))
            out[name].append(me)
    return out
