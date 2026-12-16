import bpy, bmesh, math, random, json, traceback, os, sys, importlib
from mathutils import Vector, Matrix, Euler, noise

LOG = os.path.join(os.path.dirname(os.path.abspath(SCRIPT_PATH)), "make_map_log.json")
TWO_PI = 2.0 * math.pi
TAG = "made_by_map_script"
# Radial layout (metres). Mirrored in Assets/Game/Scripts/Map/RegionMap.cs - keep in sync.
R_PIT = 22.0        # pit edge
R_ROAD = 31.0       # outer edge of the ring road
R_PLATEAU = 95.0    # cliff plateau starts
R_OUT = 150.0       # outer edge of the regions
R_COAST = 162.0     # where the beach meets the sea floor
REG = {"village": 90.0, "cliffs": 18.0, "swamp": -54.0, "ruins": -126.0, "forest": 162.0}


def lerp(a, b, t):
    return a + (b - a) * t


def sstep(a, b, x):
    t = (x - a) / (b - a)
    t = 0.0 if t < 0.0 else (1.0 if t > 1.0 else t)
    return t * t * (3.0 - 2.0 * t)


def weights(x, y):
    th = math.degrees(math.atan2(y, x))
    w = {}
    tot = 0.0
    for k, c in REG.items():
        d = abs((th - c + 180.0) % 360.0 - 180.0)
        v = sstep(41.0, 31.0, d)
        w[k] = v
        tot += v
    for k in w:
        w[k] /= tot
    return w


def terrain_base(x, y):
    r = math.hypot(x, y)
    if r < 1e-6:
        return -10.0
    n1 = noise.noise(Vector((x * 0.03, y * 0.03, 1.7)))
    n2 = noise.noise(Vector((x * 0.09, y * 0.09, 8.3)))
    n3 = noise.noise(Vector((x * 0.05, y * 0.05, 3.1)))
    w = weights(x, y)
    up = sstep(32.0, R_PLATEAU, r)
    hs = {
        "village": 5.0 + 0.25 * n1,
        "forest": 5.3 + 1.6 * n1 + 0.4 * n2,
        "ruins": 4.6 + 0.8 * n1 + 0.3 * n2,
        "swamp": 0.15 + 1.3 * n3 + 0.25 * n2,
        "cliffs": 5.0 + 15.0 * up + 0.6 * n2 * up,
    }
    h = 0.0
    for k in w:
        h += w[k] * hs[k]
    h = lerp(5.0, h, sstep(30.0, 40.0, r))
    h = lerp(h, -10.0, sstep(22.0, 17.0, r))
    h = lerp(h, -4.0, sstep(R_OUT, R_COAST, r))
    return h


# Level pads: the ground is flattened under every refuge so floors meet the ground on all sides.
# (region, angle offset, radius, fully level radius, blend radius)
LOOKOUTS = [(k, off, r) for k in ("village", "forest", "swamp", "ruins") for off, r in ((-13.0, 72.0), (12.0, 122.0))]
SHELTERS = [("forest", 10.0, 60.0), ("forest", -12.0, 115.0), ("swamp", 14.0, 62.0), ("swamp", -12.0, 112.0),
            ("cliffs", -10.0, 60.0), ("cliffs", 8.0, 112.0), ("cliffs", -14.0, 132.0), ("village", 17.0, 106.0), ("ruins", 15.0, 100.0)]
CIRCLES = [("forest", 2.0, 93.0), ("forest", -22.0, 50.0), ("forest", 24.0, 138.0), ("village", 0.0, 62.0), ("village", -20.0, 128.0),
           ("ruins", -14.0, 64.0), ("ruins", -2.0, 126.0), ("swamp", 0.0, 90.0), ("cliffs", 22.0, 50.0)]
PADS = []


def at(key, off, r):
    a = math.radians(REG[key] + off)
    return r * math.cos(a), r * math.sin(a), a


def make_pads():
    for spots, inner, outer, low in ((CIRCLES, 9.5, 17.0, 0.3), (SHELTERS, 5.5, 11.0, 0.2)):
        for key, off, r in spots:
            x, y, _ = at(key, off, r)
            PADS.append((x, y, inner, outer, max(terrain_base(x, y), low)))


def terrain_h(x, y):
    h = terrain_base(x, y)
    for px, py, inner, outer, ph in PADS:
        d = (x - px) ** 2 + (y - py) ** 2
        if d < outer * outer:
            h = lerp(ph, h, sstep(inner, outer, math.sqrt(d)))
    return h


make_pads()


def terrain_mat(x, y):
    r = math.hypot(x, y)
    if r < 22.5:
        return 0
    if r < 31.0:
        return 1
    w = weights(x, y)
    k = max(w, key=w.get)
    if k == "cliffs":
        return 5 if (R_PLATEAU < r < R_OUT) else 4
    if r > R_OUT + 3.0:
        return 2
    return {"village": 3, "swamp": 6, "ruins": 7, "forest": 8}[k]


def make_mat(name, rgb, rough=0.85):
    mat = bpy.data.materials.get(name)
    if mat is None:
        mat = bpy.data.materials.new(name)
    col = (rgb[0], rgb[1], rgb[2], 1.0)
    mat.diffuse_color = col
    mat.roughness = rough
    nt = getattr(mat, "node_tree", None)
    if nt is None:
        try:
            mat.use_nodes = True
        except Exception:
            pass
        nt = getattr(mat, "node_tree", None)
    if nt:
        for n in nt.nodes:
            if n.type == 'BSDF_PRINCIPLED':
                n.inputs["Base Color"].default_value = col
                n.inputs["Roughness"].default_value = rough
    return mat


def paint(geom, mi, smooth=False):
    fs = set()
    for v in geom["verts"]:
        for f in v.link_faces:
            fs.add(f)
    for f in fs:
        f.material_index = mi
        f.smooth = smooth


def box(bm, c, size, mi):
    m = Matrix.Translation(Vector(c)) @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    paint(bmesh.ops.create_cube(bm, size=1.0, matrix=m), mi)


def rbox(bm, c, size, mi, axis, ang):
    m = Matrix.Translation(Vector(c)) @ Matrix.Rotation(ang, 4, axis) @ Matrix.Diagonal((size[0], size[1], size[2], 1.0))
    paint(bmesh.ops.create_cube(bm, size=1.0, matrix=m), mi)


def cone(bm, r1, r2, depth, mat, mi, seg=16, smooth=False):
    g = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=seg,
                              radius1=r1, radius2=r2, depth=depth, matrix=mat)
    paint(g, mi, smooth)


def ball(bm, r, mat, mi, sub=3, smooth=True):
    g = bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=r, matrix=mat)
    paint(g, mi, smooth)
    return g


def disc(bm, r, z, mi, seg=48):
    g = bmesh.ops.create_circle(bm, cap_ends=True, cap_tris=False, segments=seg, radius=r,
                                matrix=Matrix.Translation((0.0, 0.0, z)))
    paint(g, mi)


def perp_frame(t):
    up = Vector((0.0, 0.0, 1.0)) if abs(t.z) < 0.9 else Vector((1.0, 0.0, 0.0))
    a = t.cross(up).normalized()
    b = t.cross(a).normalized()
    return a, b


def add_tube(bm, pts, radii, seg=8, mi=0):
    rings = []
    n = len(pts)
    prev_a = None
    for i, p in enumerate(pts):
        if i == 0:
            t = pts[1] - pts[0]
        elif i == n - 1:
            t = pts[-1] - pts[-2]
        else:
            t = pts[i + 1] - pts[i - 1]
        t = t.normalized()
        a = None
        if prev_a is not None:
            a = prev_a - t * prev_a.dot(t)
            if a.length < 1e-5:
                a = None
            else:
                a.normalize()
        if a is None:
            a, b = perp_frame(t)
        else:
            b = t.cross(a).normalized()
        prev_a = a
        r = radii[i]
        ring = []
        for k in range(seg):
            ang = TWO_PI * k / seg
            ring.append(bm.verts.new(p + (a * math.cos(ang) + b * math.sin(ang)) * r))
        rings.append(ring)
    for i in range(n - 1):
        r0, r1 = rings[i], rings[i + 1]
        for k in range(seg):
            k2 = (k + 1) % seg
            f = bm.faces.new((r0[k], r0[k2], r1[k2], r1[k]))
            f.smooth = True
            f.material_index = mi
    try:
        f = bm.faces.new(rings[-1])
        f.material_index = mi
    except Exception:
        pass


def grow(bm, tips, rng, start, direction, length, radius, depth, max_depth):
    steps = 5
    d = direction.normalized()
    p = start.copy()
    pts = [p.copy()]
    end_r = radius * 0.62
    radii = [radius * (1.7 if depth == 0 else 1.0)]
    wob = 0.07 if depth == 0 else 0.2
    for i in range(1, steps + 1):
        w = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-0.3, 0.6))) * wob
        d = (d + w + Vector((0.0, 0.0, 0.07))).normalized()
        p = p + d * (length / steps)
        pts.append(p.copy())
        rr = radius + (end_r - radius) * (i / steps)
        if depth == 0 and i == 1:
            rr *= 1.2
        radii.append(rr)
    add_tube(bm, pts, radii, seg=7 if depth == 0 else (5 if depth == 1 else 4))
    if depth >= max_depth:
        tips.append((p.copy(), 1.0))
        tips.append((pts[3].copy(), 0.75))
        return
    if depth == max_depth - 1:
        tips.append((p.copy(), 0.85))
    n_child = 3 if depth == 0 else rng.choice([2, 2, 3])
    base_ang = rng.uniform(0.0, TWO_PI)
    a, b = perp_frame(d)
    for c in range(n_child):
        spread = math.radians(rng.uniform(28.0, 50.0))
        around = base_ang + c * TWO_PI / n_child + rng.uniform(-0.4, 0.4)
        side = a * math.cos(around) + b * math.sin(around)
        nd = (d * math.cos(spread) + side * math.sin(spread)).normalized()
        grow(bm, tips, rng, p, nd, length * rng.uniform(0.62, 0.78),
             end_r * rng.uniform(0.8, 0.95), depth + 1, max_depth)


def add_foliage(bm, rng, center, r):
    geom = bmesh.ops.create_icosphere(bm, subdivisions=1, radius=r, matrix=Matrix.Translation(center))
    off = Vector((rng.uniform(0, 100), rng.uniform(0, 100), rng.uniform(0, 100)))
    for v in geom["verts"]:
        local = v.co - center
        nz = noise.noise(local * (1.4 / r) + off)
        local *= 1.0 + 0.3 * nz
        local.z *= 0.8
        v.co = center + local
    paint(geom, 1, False)


def build_broadleaf(rng, s, leaves=True, max_depth=3):
    bm = bmesh.new()
    tips = []
    grow(bm, tips, rng, Vector((0.0, 0.0, 0.0)), Vector((0.0, 0.0, 1.0)), 2.1 * s, 0.2 * s, 0, max_depth)
    if leaves:
        for pos, k in tips:
            add_foliage(bm, rng, pos, rng.uniform(0.6, 0.95) * s * k)
    return bm


def build_pine(rng, height):
    bm = bmesh.new()
    n = 6
    pts = []
    radii = []
    for i in range(n + 1):
        f = i / n
        pts.append(Vector((0.0, 0.0, height * 0.96 * f)))
        radii.append(height * (0.038 * (1.0 - f) + 0.006) * (1.5 if i == 0 else 1.0))
    add_tube(bm, pts, radii, seg=8)
    layers = 7
    z0 = height * 0.2
    h_top = height * 0.2
    for i in range(layers):
        f = i / (layers - 1)
        r = height * (0.27 * (1.0 - f) + 0.07 * f)
        h = height * (0.3 * (1.0 - f) + 0.2 * f)
        z = z0 + (height - h_top - z0) * f
        m = Matrix.Translation((0.0, 0.0, z + h * 0.5)) @ Matrix.Rotation(rng.uniform(0.0, TWO_PI), 4, 'Z')
        geom = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=11,
                                     radius1=r, radius2=0.0, depth=h, matrix=m)
        for v in geom["verts"]:
            if math.hypot(v.co.x, v.co.y) > 1e-4:
                k = 1.0 + rng.uniform(-0.16, 0.16)
                v.co.x *= k
                v.co.y *= k
                v.co.z -= rng.uniform(0.0, 0.14) * h
        paint(geom, 1, False)
    return bm


def build_terrain():
    bm = bmesh.new()
    radii = [float(r) for r in range(2, 15, 2)] + [float(r) for r in range(15, 33)] + [float(r) for r in range(34, 171, 2)]
    N = 192
    c = bm.verts.new((0.0, 0.0, terrain_h(0.0, 0.0)))
    rings = []
    for r in radii:
        ring = []
        for j in range(N):
            a = TWO_PI * j / N
            x = r * math.cos(a)
            y = r * math.sin(a)
            ring.append(bm.verts.new((x, y, terrain_h(x, y))))
        rings.append(ring)
    for j in range(N):
        f = bm.faces.new((c, rings[0][j], rings[0][(j + 1) % N]))
        f.smooth = True
        f.material_index = 0
    for i in range(len(rings) - 1):
        r0, r1 = rings[i], rings[i + 1]
        rm = 0.5 * (radii[i] + radii[i + 1])
        for j in range(N):
            j2 = (j + 1) % N
            f = bm.faces.new((r0[j], r1[j], r1[j2], r0[j2]))
            am = TWO_PI * (j + 0.5) / N
            f.material_index = terrain_mat(rm * math.cos(am), rm * math.sin(am))
            f.smooth = True
    return bm


def bottle(bm, pos, r, mi_glass, mi_cork):
    pos = Vector(pos)
    ball(bm, r, Matrix.Translation(pos), mi_glass, 3, True)
    cone(bm, r * 0.34, r * 0.3, r * 0.9, Matrix.Translation(pos + Vector((0.0, 0.0, r * 1.25))), mi_glass, 12, True)
    cone(bm, r * 0.42, r * 0.42, r * 0.35, Matrix.Translation(pos + Vector((0.0, 0.0, r * 1.85))), mi_cork, 12)


def build_giant():
    bm = bmesh.new()
    cone(bm, 10.5, 6.0, 35.0, Matrix.Translation((0.0, 0.0, 9.5)), 0, 28, True)
    ball(bm, 6.0, Matrix.Translation((0.0, 0.0, 27.0)) @ Matrix.Diagonal((1.08, 1.0, 0.55, 1.0)), 0, 3, True)
    cone(bm, 8.35, 8.1, 1.6, Matrix.Translation((0.0, 0.0, 12.0)), 4, 28, True)
    ball(bm, 4.6, Matrix.Translation((0.0, -0.5, 33.2)), 1, 3, True)
    cone(bm, 1.0, 0.0, 3.2, Matrix.Translation((0.0, -5.6, 33.0)) @ Matrix.Rotation(math.radians(90.0), 4, 'X'), 1, 10, True)
    ball(bm, 0.75, Matrix.Translation((-1.7, -4.3, 34.7)), 5, 2, True)
    ball(bm, 0.75, Matrix.Translation((1.7, -4.3, 34.7)), 5, 2, True)
    # Pupils and scowling brows (dark hat material) so he reads as a character from the ground.
    ball(bm, 0.34, Matrix.Translation((-1.6, -4.98, 34.6)), 2, 1, True)
    ball(bm, 0.34, Matrix.Translation((1.6, -4.98, 34.6)), 2, 1, True)
    rbox(bm, (-1.8, -4.7, 35.7), (2.1, 0.45, 0.42), 2, 'Y', math.radians(22.0))
    rbox(bm, (1.8, -4.7, 35.7), (2.1, 0.45, 0.42), 2, 'Y', math.radians(-22.0))
    cone(bm, 3.4, 0.0, 7.5, Matrix.Translation((0.0, -3.6, 28.2)) @ Matrix.Rotation(math.radians(165.0), 4, 'X'), 3, 9, False)
    hat = Matrix.Translation((0.0, 0.3, 36.6)) @ Matrix.Rotation(math.radians(-9.0), 4, 'X')
    cone(bm, 8.2, 7.8, 0.7, hat, 2, 24, False)
    cone(bm, 4.9, 4.5, 1.3, hat @ Matrix.Translation((0.0, 0.0, 1.0)), 4, 24, True)
    cone(bm, 4.8, 0.0, 12.5, hat @ Matrix.Translation((0.0, 0.0, 6.6)), 2, 20, True)
    # The raised throwing arm and its bottle are separate objects (build_giant_arm,
    # build_giant_bottle) so Unity can animate the throw. See GIANT_SHOULDER / GIANT_BOTTLE.
    add_tube(bm, [Vector((5.5, 0.0, 26.5)), Vector((11.5, -1.0, 22.5)), Vector((13.5, -5.0, 16.5)), Vector((12.5, -9.0, 13.8))],
             [3.0, 2.6, 2.2, 1.9], 12, 0)
    ball(bm, 2.3, Matrix.Translation((12.3, -9.7, 12.8)), 1, 2, True)
    bottle(bm, (12.3, -10.2, 8.4), 2.4, 7, 11)
    for ang, mi in ((-118.0, 8), (-90.0, 9), (-62.0, 10)):
        a = math.radians(ang)
        bottle(bm, (9.4 * math.cos(a), 9.4 * math.sin(a), 9.2), 1.5, mi, 11)
    return bm


GIANT_SHOULDER = Vector((-5.5, 0.0, 26.5))
GIANT_BOTTLE = Vector((-15.0, -5.2, 46.0))


def build_giant_arm():
    # Throwing arm, modelled relative to the shoulder so the object origin is the pivot.
    bm = bmesh.new()
    s = GIANT_SHOULDER
    add_tube(bm, [Vector((-5.5, 0.0, 26.5)) - s, Vector((-11.5, -1.5, 29.5)) - s,
                  Vector((-14.5, -3.5, 36.0)) - s, Vector((-15.0, -4.5, 40.0)) - s],
             [3.0, 2.6, 2.2, 1.9], 12, 0)
    ball(bm, 2.3, Matrix.Translation(Vector((-15.0, -4.8, 41.5)) - s), 1, 2, True)
    return bm


def build_giant_bottle():
    # Held bottle, origin at the centre of the glass. Material 0 = glass, 1 = cork.
    bm = bmesh.new()
    bottle(bm, (0.0, 0.0, 0.0), 3.2, 0, 1)
    return bm


def build_house():
    bm = bmesh.new()
    # Hollow, with an open doorway (1.6 m wide, 2.5 m high) so the player can shelter inside.
    box(bm, (0.0, 2.85, 2.25), (7.0, 0.3, 4.5), 0)
    box(bm, (-3.35, 0.0, 2.25), (0.3, 6.0, 4.5), 0)
    box(bm, (3.35, 0.0, 2.25), (0.3, 6.0, 4.5), 0)
    box(bm, (-2.15, -2.85, 2.25), (2.7, 0.3, 4.5), 0)
    box(bm, (2.15, -2.85, 2.25), (2.7, 0.3, 4.5), 0)
    box(bm, (0.0, -2.85, 3.5), (1.6, 0.3, 2.0), 0)
    box(bm, (0.0, 0.0, 4.4), (7.0, 6.0, 0.2), 2)
    m = Matrix.Translation((0.0, 0.0, 6.1)) @ Matrix.Diagonal((1.0, 0.88, 1.0, 1.0)) @ Matrix.Rotation(math.radians(45.0), 4, 'Z')
    cone(bm, 5.6, 0.0, 3.2, m, 1, 4, False)
    box(bm, (-0.95, -3.03, 1.25), (0.12, 0.12, 2.5), 2)
    box(bm, (0.95, -3.03, 1.25), (0.12, 0.12, 2.5), 2)
    box(bm, (-1.9, -3.03, 2.6), (1.1, 0.12, 1.1), 2)
    box(bm, (1.9, -3.03, 2.6), (1.1, 0.12, 1.1), 2)
    box(bm, (2.0, 1.0, 6.4), (0.9, 0.9, 2.4), 2)
    return bm


def build_tower():
    bm = bmesh.new()
    box(bm, (0.0, 0.0, 9.0), (6.0, 6.0, 18.0), 0)
    box(bm, (0.0, 0.0, 18.3), (7.2, 7.2, 0.6), 2)
    cone(bm, 5.2, 0.0, 6.0, Matrix.Translation((0.0, 0.0, 21.6)) @ Matrix.Rotation(math.radians(45.0), 4, 'Z'), 1, 4, False)
    for dx, dy, sx, sy in ((0.0, -3.05, 3.0, 0.12), (0.0, 3.05, 3.0, 0.12), (-3.05, 0.0, 0.12, 3.0), (3.05, 0.0, 0.12, 3.0)):
        box(bm, (dx, dy, 14.5), (sx, sy, 3.0), 3)
    box(bm, (0.0, -3.03, 1.3), (1.6, 0.12, 2.6), 2)
    return bm


LOOKOUT_TOP = 14.7  # platform surface height above the tower base; the flood tops out at 12 m


def build_lookout():
    # Flood refuge: stone legs, a platform above the flood line and a walkable switchback ramp.
    # Open-topped on purpose (no shelter from blizzard or lightning).
    bm = bmesh.new()
    for x in (-2.6, 2.6):
        for y in (-2.6, 2.6):
            box(bm, (x, y, 7.25), (0.7, 0.7, 14.5), 0)
    # Deck: open strip above the last ramp (x < -2.95) so the player has headroom, plus a landing at its top end.
    box(bm, (0.95, 0.0, 14.5), (7.7, 9.6, 0.4), 1)
    box(bm, (-3.875, -4.5, 14.5), (1.95, 1.2, 0.4), 1)
    # Low parapet on the three closed sides so nobody walks off by accident.
    box(bm, (4.7, 0.0, 15.05), (0.2, 9.6, 0.7), 0)
    box(bm, (0.95, 4.7, 15.05), (7.7, 0.2, 0.7), 0)
    box(bm, (0.95, -4.7, 15.05), (7.7, 0.2, 0.7), 0)
    rise, o, w = 3.6, 3.9, 1.9
    run = 2.0 * o
    ln = math.hypot(run, rise)
    sl = math.atan2(rise, run)
    rbox(bm, (0.0, -o, rise * 0.5), (ln, w, 0.25), 1, 'Y', -sl)
    rbox(bm, (o, 0.0, rise * 1.5), (w, ln, 0.25), 1, 'X', sl)
    rbox(bm, (0.0, o, rise * 2.5), (ln, w, 0.25), 1, 'Y', sl)
    rbox(bm, (-o, 0.0, rise * 3.5), (w, ln, 0.25), 1, 'X', -sl)
    for (x, y), z in zip(((o, -o), (o, o), (-o, o)), (rise, rise * 2.0, rise * 3.0)):
        box(bm, (x, y, z - 0.1), (w + 0.3, w + 0.3, 0.3), 1)
        box(bm, (x, y, (z - 0.1) * 0.5), (0.35, 0.35, z - 0.1), 0)
    box(bm, (4.2, 4.2, 17.5), (0.2, 0.2, 6.0), 0)
    box(bm, (4.2, 5.2, 19.6), (0.08, 2.0, 1.3), 2)
    return bm


def build_shelter():
    # Roofed stone bunker: refuge from lightning and blizzard. Low, so it floods and fills with acid.
    bm = bmesh.new()
    box(bm, (0.0, 2.75, 0.9), (7.0, 0.6, 4.8), 0)
    box(bm, (-3.2, 0.0, 0.9), (0.6, 6.0, 4.8), 0)
    box(bm, (3.2, 0.0, 0.9), (0.6, 6.0, 4.8), 0)
    box(bm, (-2.3, -2.75, 0.9), (2.4, 0.6, 4.8), 0)
    box(bm, (2.3, -2.75, 0.9), (2.4, 0.6, 4.8), 0)
    box(bm, (0.0, -2.75, 2.95), (2.2, 0.6, 0.7), 0)
    box(bm, (0.0, 0.0, 3.5), (7.8, 7.0, 0.5), 1)
    box(bm, (0.0, -3.2, 4.3), (1.6, 0.12, 0.9), 2)
    return bm


def build_clearing():
    # Paved stone circle with a brazier: nothing burnable nearby, nothing to collapse, warm in a blizzard.
    bm = bmesh.new()
    cone(bm, 9.0, 9.0, 2.4, Matrix.Translation((0.0, 0.0, -1.1)), 0, 32, False)
    for i in range(8):
        a = TWO_PI * i / 8.0
        box(bm, (8.2 * math.cos(a), 8.2 * math.sin(a), 0.6), (0.9, 0.9, 1.0), 1)
    cone(bm, 1.3, 1.0, 0.9, Matrix.Translation((0.0, 0.0, 0.55)), 1, 12, False)
    cone(bm, 0.9, 0.9, 0.12, Matrix.Translation((0.0, 0.0, 1.02)), 2, 12, False)
    return bm


def build_wall():
    bm = bmesh.new()
    for x, h in ((-3.4, 3.8), (0.0, 2.8), (3.4, 1.6)):
        box(bm, (x, 0.0, h * 0.5), (3.4, 1.2, h), 0)
    box(bm, (-3.4, 0.0, 4.0), (1.4, 1.2, 0.5), 1)
    return bm


def build_pillar(h):
    bm = bmesh.new()
    box(bm, (0.0, 0.0, 0.3), (2.4, 2.4, 0.6), 1)
    cone(bm, 0.9, 0.8, h, Matrix.Translation((0.0, 0.0, 0.6 + h * 0.5)), 0, 10, True)
    box(bm, (0.0, 0.0, 0.85 + h), (2.2, 2.2, 0.5), 1)
    return bm


def build_arch():
    bm = bmesh.new()
    box(bm, (-3.0, 0.0, 3.0), (1.5, 1.5, 6.0), 0)
    box(bm, (3.0, 0.0, 3.0), (1.5, 1.5, 6.0), 0)
    box(bm, (0.0, 0.0, 6.6), (8.6, 1.8, 1.2), 1)
    return bm


def build_tunnel():
    bm = bmesh.new()
    box(bm, (-2.6, 0.0, 1.9), (1.0, 18.0, 3.8), 0)
    box(bm, (2.6, 0.0, 1.9), (1.0, 18.0, 3.8), 0)
    for y in (-7.0, -3.4, 3.6, 7.2):
        box(bm, (0.0, y, 4.1), (6.6, 3.4, 0.6), 1)
    return bm


def build_boardwalk():
    bm = bmesh.new()
    box(bm, (0.0, 0.0, 2.1), (2.6, 16.0, 0.25), 0)
    # Walk-up ramps at both ends (the deck is 2.1 m up; the jump is only 1.4 m).
    _sl = math.atan2(2.4, 5.6)
    _ln = math.hypot(5.6, 2.4)
    rbox(bm, (0.0, 10.7, 0.9), (2.6, _ln, 0.25), 0, 'X', -_sl)
    rbox(bm, (0.0, -10.7, 0.9), (2.6, _ln, 0.25), 0, 'X', _sl)
    for y in (-7.0, 0.0, 7.0):
        for x in (-1.1, 1.1):
            box(bm, (x, y, 0.5), (0.3, 0.3, 3.4), 1)
    return bm


def build_boulder(rng):
    bm = bmesh.new()
    geom = bmesh.ops.create_icosphere(bm, subdivisions=2, radius=1.0)
    off = Vector((rng.uniform(0, 100), rng.uniform(0, 100), rng.uniform(0, 100)))
    for v in geom["verts"]:
        v.co *= 1.0 + 0.35 * noise.noise(v.co * 1.3 + off)
        v.co.z *= 0.7
    paint(geom, 0, False)
    return bm


def to_mesh(bm, name, mats, recalc=True):
    if recalc:
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m)
    me[TAG] = True
    return me


def box_uv(me):
    """Texture coordinates in metres, projected from the side each face looks at (for models without their own)."""
    if me.uv_layers or not me.polygons:
        return
    uv = me.uv_layers.new(name="UVMap").data
    co = me.vertices
    for p in me.polygons:
        n = p.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for li in p.loop_indices:
            v = co[me.loops[li].vertex_index].co
            uv[li].uv = (v.y, v.z) if ax == 0 else (v.x, v.z) if ax == 1 else (v.x, v.y)


def place(me, name, coll, loc, rot_z=0.0, scale=1.0):
    box_uv(me)
    ob = bpy.data.objects.new(name, me)
    ob.location = loc
    ob.rotation_euler = Euler((0.0, 0.0, rot_z))
    if isinstance(scale, (int, float)):
        scale = (scale, scale, scale)
    ob.scale = scale
    ob[TAG] = True
    coll.objects.link(ob)
    return ob


def scatter(rng, key, half, rmin, rmax, n, rad, taken, cond=None):
    out = []
    tries = 6000
    c = REG[key]
    while len(out) < n and tries > 0:
        tries -= 1
        a = math.radians(c + rng.uniform(-half, half))
        r = math.sqrt(rng.uniform(rmin * rmin, rmax * rmax))
        x = r * math.cos(a)
        y = r * math.sin(a)
        if cond is not None and not cond(x, y):
            continue
        ok = True
        for px, py, pr in taken:
            if math.hypot(x - px, y - py) < pr + rad:
                ok = False
                break
        if ok:
            taken.append((x, y, rad))
            out.append((x, y, a))
    return out


def get_coll(name, parent):
    c = bpy.data.collections.get(name)
    if c is None:
        c = bpy.data.collections.new(name)
    if c.name not in [k.name for k in parent.children]:
        parent.children.link(c)
    return c


def load_module(name):
    # The detailed models live in pg_giant.py, pg_nature.py and pg_structures.py beside this file.
    here = os.path.dirname(os.path.abspath(SCRIPT_PATH))
    if here not in sys.path:
        sys.path.insert(0, here)
    if not os.path.exists(os.path.join(here, name + ".py")):
        return None
    return importlib.reload(importlib.import_module(name))


def tagged(me):
    me[TAG] = 1
    return me


def main():
    scene = bpy.data.scenes.get("Island Map")
    if scene is None:
        scene = bpy.data.scenes.new("Island Map")
    if bpy.context.window is not None:
        bpy.context.window.scene = scene
    info = {"blender": bpy.app.version_string}
    for ob in [o for o in bpy.data.objects if o.get(TAG)]:
        bpy.data.objects.remove(ob, do_unlink=True)
    for me in [m for m in bpy.data.meshes if m.get(TAG) and m.users == 0]:
        bpy.data.meshes.remove(me)

    root = get_coll("Island Map", scene.collection)
    c_terrain = get_coll("Map Terrain", root)
    c_giant = get_coll("Map Giant", root)
    c_village = get_coll("Map Village", root)
    c_forest = get_coll("Map Forest", root)
    c_swamp = get_coll("Map Swamp", root)
    c_ruins = get_coll("Map Ruins", root)
    c_cliffs = get_coll("Map Cliffs", root)

    old = bpy.data.collections.get("Trees")
    if False and old is not None and any(o.get("made_by_tree_script") for o in old.objects):
        try:
            lc = bpy.context.view_layer.layer_collection.children.get("Trees")
            if lc is not None:
                lc.hide_viewport = True
                info["hid_old_trees"] = True
        except Exception:
            pass

    rng = random.Random(77)
    M = make_mat
    m_giant, m_nature, m_struct = load_module("pg_giant"), load_module("pg_nature"), load_module("pg_structures")
    lib = {}
    for mod in (m_giant, m_nature, m_struct):
        if mod is not None:
            for key, val in mod.build(M).items():
                lib[key] = [tagged(m) for m in (val if isinstance(val, (list, tuple)) else [val])]
    lib = {k: v for k, v in lib.items() if v}
    info["modules"] = {k: [len(m.polygons) for m in v] for k, v in lib.items()}
    if m_nature is not None:
        m_nature.bake_splats(os.path.join(os.path.dirname(os.path.abspath(SCRIPT_PATH)), "..", "..", "Assets", "Game", "Textures", "Terrain"),
                             terrain_h, weights)

    def model(key, fallback, i=0):
        # Variant i of a detailed model, or the simple one built in this file when the module is missing.
        v = lib.get(key)
        return v[i % len(v)] if v else fallback()

    def variants(key, fallback):
        return lib.get(key) or fallback()
    t_mats = [M("Map Pit Rock", (0.15, 0.13, 0.17)), M("Map Road Sand", (0.78, 0.68, 0.44)),
              M("Map Beach", (0.80, 0.72, 0.50)), M("Map Village Ground", (0.58, 0.55, 0.30)),
              M("Map Cliff Rock", (0.36, 0.35, 0.34)), M("Map Cliff Top", (0.50, 0.53, 0.44)),
              M("Map Swamp Mud", (0.20, 0.33, 0.25)), M("Map Ruins Ground", (0.56, 0.41, 0.28)),
              M("Map Forest Floor", (0.19, 0.38, 0.13))]
    ground = tagged(m_nature.terrain(M, terrain_h, weights)) if m_nature is not None else to_mesh(build_terrain(), "Island Terrain", t_mats, recalc=False)
    place(ground, "Island Terrain", c_terrain, (0.0, 0.0, 0.0))

    bm = bmesh.new()
    disc(bm, 400.0, 0.0, 0, 96)
    place(to_mesh(bm, "Sea", [M("Map Sea", (0.08, 0.33, 0.55), 0.2)]), "Sea", c_terrain, (0.0, 0.0, 0.0))
    bm = bmesh.new()
    disc(bm, 21.3, 0.0, 0, 64)
    place(to_mesh(bm, "Potion Pool", [M("Map Potion Pool", (0.50, 0.10, 0.65), 0.2)]), "Potion Pool", c_terrain, (0.0, 0.0, 3.0))

    g_mats = [M("Giant Robe", (0.30, 0.14, 0.50)), M("Giant Skin", (0.40, 0.58, 0.30)),
              M("Giant Hat", (0.17, 0.08, 0.30)), M("Giant Beard", (0.85, 0.85, 0.80)),
              M("Giant Gold", (0.85, 0.62, 0.12), 0.4), M("Giant Eye", (0.98, 0.90, 0.30), 0.3),
              M("Potion Red", (0.90, 0.10, 0.08), 0.15), M("Potion Blue", (0.10, 0.35, 0.95), 0.15),
              M("Potion Yellow", (0.98, 0.82, 0.10), 0.15), M("Potion Green", (0.20, 0.80, 0.15), 0.15),
              M("Potion White", (0.90, 0.95, 1.00), 0.15), M("Potion Cork", (0.45, 0.30, 0.15))]
    place(model("Potion Giant", lambda: to_mesh(build_giant(), "Potion Giant", g_mats)), "Potion Giant", c_giant, (0.0, 0.0, 0.0))
    place(model("Giant Arm", lambda: to_mesh(build_giant_arm(), "Giant Arm", [g_mats[0], g_mats[1]])), "Giant Arm", c_giant, GIANT_SHOULDER)
    place(model("Giant Bottle", lambda: to_mesh(build_giant_bottle(), "Giant Bottle", [M("Potion Held", (0.90, 0.10, 0.08), 0.15), g_mats[11]])),
          "Giant Bottle", c_giant, GIANT_BOTTLE)

    taken = []
    h_mats = [M("House Wall", (0.85, 0.78, 0.62)), M("House Roof", (0.60, 0.20, 0.12)),
              M("House Dark", (0.18, 0.12, 0.09)), M("Clock Face", (0.95, 0.94, 0.88))]
    tower = model("Clock Tower", lambda: to_mesh(build_tower(), "Clock Tower", h_mats))
    tx, ty = 0.0, 90.0
    place(tower, "Clock Tower", c_village, (tx, ty, terrain_h(tx, ty) - 0.3), 0.0)
    taken.append((tx, ty, 6.0))
    taken.append((0.0, 44.0, 10.0))      # the player starts here: nothing between them and the giant
    l_mats = [M("Tower Stone", (0.55, 0.53, 0.50)), M("Tower Wood", (0.45, 0.32, 0.18)), M("Tower Flag", (0.95, 0.45, 0.08), 0.5)]
    lookout = model("Lookout Tower", lambda: to_mesh(build_lookout(), "Lookout Tower", l_mats))
    colls = {"village": c_village, "forest": c_forest, "swamp": c_swamp, "ruins": c_ruins, "cliffs": c_cliffs}
    for key, off, r in LOOKOUTS:
        x, y, a = at(key, off, r)
        base = min(terrain_h(x + dx, y + dy) for dx in (-4.8, 0.0, 4.8) for dy in (-4.8, 0.0, 4.8))
        place(lookout, "Lookout Tower", colls[key], (x, y, max(base, 0.0) - 0.3), a + math.pi / 2)
        taken.append((x, y, 8.5))
    s_mats = [M("Tower Stone", (0.55, 0.53, 0.50)), M("Shelter Roof", (0.30, 0.30, 0.33)), M("Tower Flag", (0.95, 0.45, 0.08), 0.5)]
    shelter = model("Stone Shelter", lambda: to_mesh(build_shelter(), "Stone Shelter", s_mats))
    for key, off, r in SHELTERS:
        x, y, a = at(key, off, r)
        base = max(terrain_h(x + dx, y + dy) for dx in (-3.5, 0.0, 3.5) for dy in (-3.5, 0.0, 3.5))
        place(shelter, "Stone Shelter", colls[key], (x, y, max(base, 0.2)), a + math.pi / 2)
        taken.append((x, y, 7.0))
    c_mats = [M("Clearing Stone", (0.62, 0.60, 0.56)), M("Tower Stone", (0.55, 0.53, 0.50)), M("Brazier Coals", (0.95, 0.40, 0.05), 0.6)]
    clearing = model("Stone Circle", lambda: to_mesh(build_clearing(), "Stone Circle", c_mats))
    for key, off, r in CIRCLES:
        x, y, a = at(key, off, r)
        base = max(terrain_h(x + dx, y + dy) for dx in (-8.0, 0.0, 8.0) for dy in (-8.0, 0.0, 8.0))
        place(clearing, "Stone Circle", colls[key], (x, y, max(base, 0.3) + 0.1), 0.0)
        taken.append((x, y, 13.0))
    houses = variants("House", lambda: [to_mesh(build_house(), "House", h_mats)])
    for x, y, a in scatter(rng, "village", 28.0, 40.0, 144.0, 26, 6.5, taken):
        s = rng.uniform(0.9, 1.25)
        place(houses[rng.randrange(len(houses))], "House", c_village, (x, y, terrain_h(x, y) - 0.3), a - math.pi / 2 + rng.uniform(-0.25, 0.25),
              (s, s, s * rng.uniform(0.9, 1.3)))

    bark = M("Tree Bark", (0.20, 0.12, 0.07), 0.9)
    pine_bark = M("Pine Bark", (0.15, 0.09, 0.06), 0.9)
    leaf_mats = [M("Leaves Green", (0.13, 0.42, 0.10)), M("Leaves Light Green", (0.24, 0.52, 0.12)),
                 M("Leaves Deep Green", (0.08, 0.31, 0.11)), M("Leaves Olive", (0.30, 0.46, 0.10))]
    needles = [M("Pine Needles", (0.04, 0.22, 0.11)), M("Pine Needles Blue", (0.06, 0.26, 0.19))]
    tree_meshes = [("Tree", m) for m in lib.get("Tree", [])] + [("Pine", m) for m in lib.get("Pine", [])]
    for i in range(0 if tree_meshes else 4):
        tree_meshes.append(("Tree", to_mesh(build_broadleaf(rng, rng.uniform(1.4, 1.8)), "Map Tree", [bark, leaf_mats[i]])))
    for i in range(3 if not lib.get("Pine") else 0):
        tree_meshes.append(("Pine", to_mesh(build_pine(rng, rng.uniform(9.0, 13.0)), "Map Pine", [pine_bark, needles[i % 2]])))
    n_trees = 0
    for x, y, a in scatter(rng, "forest", 31.0, 37.0, 147.0, 150, 2.5, taken):
        nm, me = rng.choice(tree_meshes)
        place(me, nm, c_forest, (x, y, terrain_h(x, y) - 0.15), rng.uniform(0.0, TWO_PI), rng.uniform(0.85, 1.25))
        n_trees += 1

    w_mats = [M("Swamp Wood", (0.33, 0.24, 0.15)), M("Swamp Post", (0.20, 0.15, 0.10))]
    walks = variants("Boardwalk", lambda: [to_mesh(build_boardwalk(), "Boardwalk", w_mats)])
    for x, y, a in scatter(rng, "swamp", 26.0, 46.0, 138.0, 11, 9.0, taken):
        place(rng.choice(walks), "Boardwalk", c_swamp, (x, y, 0.0), a - math.pi / 2 + rng.uniform(-0.5, 0.5))
    lilies = lib.get("Lily Pad")
    if not lilies:
        bm = bmesh.new()
        disc(bm, 1.0, 0.0, 0, 10)
        lilies = [to_mesh(bm, "Lily Pad", [M("Lily Pad", (0.25, 0.60, 0.20))])]
    for x, y, a in scatter(rng, "swamp", 31.0, 36.0, 146.0, 48, 1.6, taken, lambda px, py: terrain_h(px, py) < -0.15):
        place(rng.choice(lilies), "Lily Pad", c_swamp, (x, y, 0.06), rng.uniform(0.0, TWO_PI), rng.uniform(0.8, 1.9))
    dead_bark = M("Dead Wood", (0.30, 0.27, 0.24), 0.9)
    dead = lib.get("Dead Tree") or [to_mesh(build_broadleaf(rng, 1.5, leaves=False, max_depth=2), "Dead Tree", [dead_bark]) for i in range(2)]
    for x, y, a in scatter(rng, "swamp", 30.0, 38.0, 146.0, 18, 3.0, taken):
        place(rng.choice(dead), "Dead Tree", c_swamp, (x, y, terrain_h(x, y) - 0.2), rng.uniform(0.0, TWO_PI), rng.uniform(0.9, 1.4))

    r_mats = [M("Ruin Stone", (0.52, 0.50, 0.46)), M("Ruin Stone Dark", (0.36, 0.35, 0.33))]
    tunnels = variants("Ruin Tunnel", lambda: [to_mesh(build_tunnel(), "Ruin Tunnel", r_mats)])
    arches = variants("Ruin Arch", lambda: [to_mesh(build_arch(), "Ruin Arch", r_mats)])
    walls = variants("Ruin Wall", lambda: [to_mesh(build_wall(), "Ruin Wall", r_mats)])
    pillars = lib.get("Ruin Pillar") or [to_mesh(build_pillar(h), "Ruin Pillar", r_mats) for h in (6.0, 4.0, 2.2)]
    for x, y, a in scatter(rng, "ruins", 24.0, 46.0, 138.0, 7, 10.0, taken):
        place(rng.choice(tunnels), "Ruin Tunnel", c_ruins, (x, y, terrain_h(x, y) - 0.7), rng.uniform(0.0, TWO_PI))
    for x, y, a in scatter(rng, "ruins", 28.0, 38.0, 144.0, 8, 5.0, taken):
        place(rng.choice(arches), "Ruin Arch", c_ruins, (x, y, terrain_h(x, y) - 0.4), rng.uniform(0.0, TWO_PI))
    for x, y, a in scatter(rng, "ruins", 29.0, 38.0, 146.0, 15, 5.5, taken):
        place(rng.choice(walls), "Ruin Wall", c_ruins, (x, y, terrain_h(x, y) - 0.5), rng.uniform(0.0, TWO_PI))
    for x, y, a in scatter(rng, "ruins", 30.0, 36.0, 146.0, 24, 2.0, taken):
        place(rng.choice(pillars), "Ruin Pillar", c_ruins, (x, y, terrain_h(x, y) - 0.3), rng.uniform(0.0, TWO_PI))

    rock = M("Boulder", (0.42, 0.41, 0.40))
    boulders = lib.get("Boulder") or [to_mesh(build_boulder(rng), "Boulder", [rock]) for i in range(3)]
    for x, y, a in scatter(rng, "cliffs", 31.0, 36.0, 152.0, 40, 3.0, taken):
        s = rng.uniform(1.2, 3.6)
        place(rng.choice(boulders), "Boulder", c_cliffs, (x, y, terrain_h(x, y) - 0.25 * s), rng.uniform(0.0, TWO_PI), s)
    for x, y, a in scatter(rng, "cliffs", 27.0, 99.0, 145.0, 12, 4.0, taken):
        me = rng.choice([m for n, m in tree_meshes if n == "Pine"])
        place(me, "Pine", c_cliffs, (x, y, terrain_h(x, y) - 0.15), rng.uniform(0.0, TWO_PI), rng.uniform(0.7, 0.95))

    rot = Euler((math.radians(62.0), 0.0, math.radians(28.0))).to_quaternion()
    views = 0
    for screen in bpy.data.screens:
        for area in screen.areas:
            if area.type != 'VIEW_3D':
                continue
            for space in area.spaces:
                if space.type != 'VIEW_3D':
                    continue
                try:
                    space.clip_end = max(space.clip_end, 3000.0)
                    if space.shading.type == 'WIREFRAME':
                        space.shading.type = 'SOLID'
                    if space.shading.type == 'SOLID':
                        space.shading.color_type = 'MATERIAL'
                        space.shading.show_cavity = True
                    r3d = space.region_3d
                    if r3d is not None:
                        r3d.view_perspective = 'PERSP'
                        r3d.view_location = Vector((0.0, 0.0, 10.0))
                        r3d.view_rotation = rot
                        r3d.view_distance = 330.0
                        views += 1
                except Exception:
                    pass
            area.tag_redraw()

    info["counts"] = {c.name: len(c.objects) for c in (c_terrain, c_giant, c_village, c_forest, c_swamp, c_ruins, c_cliffs)}
    info["trees"] = n_trees
    info["views_set"] = views
    info["ok"] = True
    return info


try:
    _info = main()
except Exception:
    _info = {"ok": False, "error": traceback.format_exc()}
with open(LOG, "w") as _f:
    json.dump(_info, _f, indent=1)
print("MAP:", "done" if _info.get("ok") else "FAILED - see log")