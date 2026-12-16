# Nature for the Potion Giant island: trees, pines, dead trees, boulders, lily pads, the terrain mesh and
# the terrain splat maps. Used by make_map.py:
#
#   import pg_nature
#   kit = pg_nature.build(M)                  # {"Tree": [5 meshes], "Pine": [4], "Dead Tree": [3], "Boulder": [4], "Lily Pad": [2]}
#   ground = pg_nature.terrain(M, terrain_h, weights)
#   pg_nature.bake_splats(out_dir, terrain_h, weights)
#
# Everything is generated from fixed seeds of its own, so the caller's random stream is never touched.
#
# Conventions
#   Origins sit on the ground. UV0 is in metres (bark: U around, V along the trunk). Leaf and needle cards use 0..1.
#   Vertex colour "Col" holds plain data, not colour: R = wind flutter (0 at the wood, 1 at the card edge),
#   G = ambient occlusion, B = random value per card (for tint variation), A = 1. It is written so that the FBX
#   exporter's default colors_type='SRGB' delivers the numbers unchanged to Unity.
#   Leaf cards carry custom split normals taken from the crown blobs (soft, puffy shading).
import bpy, math, random, os, zlib, struct, heapq
import numpy as np
from mathutils import Vector, Matrix, noise

TAG = "made_by_map_script"
TWO_PI = 2.0 * math.pi

# Radial layout, same numbers as make_map.py.
R_PIT, R_ROAD, R_PLATEAU, R_OUT, R_COAST = 22.0, 31.0, 95.0, 150.0, 162.0
REG = {"village": 90.0, "cliffs": 18.0, "swamp": -54.0, "ruins": -126.0, "forest": 162.0}
LOOKOUTS = [(k, off, r) for k in ("village", "forest", "swamp", "ruins") for off, r in ((-13.0, 72.0), (12.0, 122.0))]
SHELTERS = [("forest", 10.0, 60.0), ("forest", -12.0, 115.0), ("swamp", 14.0, 62.0), ("swamp", -12.0, 112.0),
            ("cliffs", -10.0, 60.0), ("cliffs", 8.0, 112.0), ("cliffs", -14.0, 132.0),
            ("village", 17.0, 106.0), ("ruins", 15.0, 100.0)]
CIRCLES = [("forest", 2.0, 93.0), ("forest", -22.0, 50.0), ("forest", 24.0, 138.0),
           ("village", 0.0, 62.0), ("village", -20.0, 128.0), ("ruins", -14.0, 64.0), ("ruins", -2.0, 126.0),
           ("swamp", 0.0, 90.0), ("cliffs", 22.0, 50.0)]
CLOCK_TOWER = (0.0, 90.0)

SPLAT_SIZE = 2048
SPLAT_HALF = 170.0


def polar(key, off, r):
    a = math.radians(REG[key] + off)
    return r * math.cos(a), r * math.sin(a), a


# ---------------------------------------------------------------------------------------------------------------
# numpy helpers
# ---------------------------------------------------------------------------------------------------------------

def np_sstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def np_noise(x, y, freq, seed):
    """Gradient noise, about -1..1, wavelength 1 / freq metres."""
    r = np.random.RandomState(seed)
    perm = r.permutation(256)
    perm = np.concatenate([perm, perm])
    ang = r.uniform(0.0, TWO_PI, 256)
    gx, gy = np.cos(ang).astype(np.float32), np.sin(ang).astype(np.float32)
    fx = x * freq + 1000.37
    fy = y * freq + 1000.71
    ix, iy = np.floor(fx).astype(np.int32), np.floor(fy).astype(np.int32)
    tx, ty = (fx - ix).astype(np.float32), (fy - iy).astype(np.float32)
    ix &= 255
    iy &= 255
    ux = tx * tx * tx * (tx * (tx * 6.0 - 15.0) + 10.0)
    uy = ty * ty * ty * (ty * (ty * 6.0 - 15.0) + 10.0)

    def corner(dx, dy):
        h = perm[perm[(ix + dx) & 255] + ((iy + dy) & 255)]
        return gx[h] * (tx - dx) + gy[h] * (ty - dy)
    a = corner(0, 0) * (1 - ux) + corner(1, 0) * ux
    b = corner(0, 1) * (1 - ux) + corner(1, 1) * ux
    return (a * (1 - uy) + b * uy) * 1.5


def np_fbm(x, y, freq, octaves, seed, gain=0.5):
    out = np.zeros(x.shape, np.float32)
    amp, tot = 1.0, 0.0
    for o in range(octaves):
        out += amp * np_noise(x, y, freq * (2.03 ** o), seed + o * 17)
        tot += amp
        amp *= gain
    return out / tot


def np_upsample(a, n):
    """Bilinear resize of a square grid whose samples sit on the corners of the square (a[0] and a[-1] on the border)."""
    m = a.shape[0]
    p = (np.arange(n) + 0.5) / n * (m - 1)
    i = np.minimum(p.astype(np.int32), m - 2)
    t = (p - i).astype(np.float32)
    rows = a[i, :] * (1 - t)[:, None] + a[i + 1, :] * t[:, None]
    return rows[:, i] * (1 - t)[None, :] + rows[:, i + 1] * t[None, :]


def write_png(path, rgba):
    """rgba: uint8 (h, w, 4), first row = top. Written by hand so no tool touches the alpha channel."""
    h, w = rgba.shape[:2]
    c = rgba.shape[2]
    # Sub filter (type 1) per row: compresses smooth data well.
    raw = rgba.astype(np.int16)
    d = raw.copy()
    d[:, 1:] -= raw[:, :-1]
    d = (d & 255).astype(np.uint8).reshape(h, w * c)
    body = np.concatenate([np.full((h, 1), 1, np.uint8), d], axis=1).tobytes()

    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data) & 0xffffffff)
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n")
        f.write(chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, {3: 2, 4: 6}[c], 0, 0, 0)))
        f.write(chunk(b"IDAT", zlib.compress(body, 6)))
        f.write(chunk(b"IEND", b""))


# ---------------------------------------------------------------------------------------------------------------
# Paths: where things stand, and dirt tracks that wind between them
# ---------------------------------------------------------------------------------------------------------------

def refuge_circles():
    """(x, y, radius) of the clock tower and every refuge, in the order make_map.py places them."""
    out = [(CLOCK_TOWER[0], CLOCK_TOWER[1], 6.0)]
    for key, off, r in LOOKOUTS:
        x, y, a = polar(key, off, r)
        out.append((x, y, 8.5))
    for key, off, r in SHELTERS:
        x, y, a = polar(key, off, r)
        out.append((x, y, 7.0))
    for key, off, r in CIRCLES:
        x, y, a = polar(key, off, r)
        out.append((x, y, 13.0))
    return out


def house_spots():
    """The 26 houses make_map.py scatters first from Random(77): list of (x, y, facing angle, scale)."""
    rng = random.Random(77)
    taken = refuge_circles()
    spots = []
    tries = 6000
    while len(spots) < 26 and tries > 0:
        tries -= 1
        a = math.radians(REG["village"] + rng.uniform(-28.0, 28.0))
        r = math.sqrt(rng.uniform(40.0 * 40.0, 144.0 * 144.0))
        x, y = r * math.cos(a), r * math.sin(a)
        if all(math.hypot(x - px, y - py) >= pr + 6.5 for px, py, pr in taken):
            taken.append((x, y, 6.5))
            spots.append((x, y, a))
    out = []
    for x, y, a in spots:
        s = rng.uniform(0.9, 1.25)
        rot = a - math.pi / 2 + rng.uniform(-0.25, 0.25)
        rng.uniform(0.9, 1.3)
        out.append((x, y, rot, s))
    return out


def _chaikin(pts, rounds=2):
    for _ in range(rounds):
        out = [pts[0]]
        for a, b in zip(pts[:-1], pts[1:]):
            out.append((a[0] * 0.75 + b[0] * 0.25, a[1] * 0.75 + b[1] * 0.25))
            out.append((a[0] * 0.25 + b[0] * 0.75, a[1] * 0.25 + b[1] * 0.75))
        out.append(pts[-1])
        pts = out
    return pts


def path_network(terrain_h, houses=None):
    """Tracks as [(kind, half width, [(x, y), ...])] in Blender coordinates. kind: 'street' (cobbled) or 'dirt'.
    Routes are cheapest walks over a wobbly cost field, so they wind, avoid buildings, steep ground and ponds,
    and reuse one another like real trodden paths."""
    if houses is None:
        houses = house_spots()
    cell, half = 2.0, 168.0
    n = int(half * 2 / cell) + 1
    gx = (np.arange(n) * cell - half)
    X, Y = np.meshgrid(gx, gx)                       # X[row=y][col=x]
    H = np.array([[terrain_h(float(x), float(y)) for x in gx] for y in gx], np.float32)
    dy, dx = np.gradient(H, cell)
    slope = np.hypot(dx, dy)
    R = np.hypot(X, Y)
    cost = 1.0 + 1.7 * np.clip(np_fbm(X, Y, 1 / 26.0, 2, 501) + 0.35, 0.0, 1.0) + (slope * 2.4) ** 2 * 2.0
    cost += 9.0 * np_sstep(0.5, 0.0, H)              # stay out of ponds
    cost[(R < 25.0) | (R > 149.0)] = 400.0

    def block(x, y, rad, add=60.0):
        d = np.hypot(X - x, Y - y)
        cost[d < rad] += add
    for x, y, rot, s in houses:
        block(x, y, 4.9 * s)
    block(CLOCK_TOWER[0], CLOCK_TOWER[1], 4.5)
    for key, off, r in LOOKOUTS:
        x, y, a = polar(key, off, r)
        block(x, y, 5.5)
    for key, off, r in SHELTERS:
        x, y, a = polar(key, off, r)
        block(x, y, 4.2)

    on_path = np.zeros((n, n), bool)

    def idx(x, y):
        return int(round((y + half) / cell)), int(round((x + half) / cell))

    def route(start, goals):
        """Cheapest walk from start to any True cell of goals."""
        s = idx(*start)
        dist = {s: 0.0}
        prev = {}
        heap = [(0.0, s)]
        while heap:
            d, c = heapq.heappop(heap)
            if d > dist[c]:
                continue
            if goals[c] and c != s:
                out = [c]
                while out[-1] in prev:
                    out.append(prev[out[-1]])
                return out[::-1]
            for oy, ox, l in ((0, 1, 1.0), (0, -1, 1.0), (1, 0, 1.0), (-1, 0, 1.0), (1, 1, 1.414), (1, -1, 1.414),
                              (-1, 1, 1.414), (-1, -1, 1.414), (1, 2, 2.236), (2, 1, 2.236), (-1, 2, 2.236), (2, -1, 2.236),
                              (1, -2, 2.236), (-2, 1, 2.236), (-1, -2, 2.236), (-2, -1, 2.236)):
                q = (c[0] + oy, c[1] + ox)
                if not (0 <= q[0] < n and 0 <= q[1] < n):
                    continue
                k = 0.45 if on_path[q] else 1.0
                nd = d + l * k * 0.5 * float(cost[c] + cost[q])
                if nd < dist.get(q, 1e18):
                    dist[q] = nd
                    prev[q] = c
                    heapq.heappush(heap, (nd, q))
        return []

    ring = np.abs(R - 30.0) < 1.6
    tracks = []

    def link(kind, width, start, goals, lead=None):
        cells = route(start, goals)
        if not cells:
            return
        for c in cells:
            on_path[c] = True
        pts = [(gx[c[1]], gx[c[0]]) for c in cells]
        pts[0] = start
        if lead is not None:
            pts.insert(0, lead)
        # Sparse control points, then rounding: removes the grid look.
        keep = pts[:2] + pts[3:-2:3] + pts[-1:] if len(pts) > 6 else pts
        tracks.append((kind, width, _chaikin(keep, 3)))

    def radial(key, off, r):
        x, y, a = polar(key, off, r)
        return x, y, a

    # Village: a cobbled high street from the ring road past the clock tower, then every house joins the network.
    link("street", 2.3, (0.0, 79.0), ring)
    link("street", 2.0, (4.0, 101.0), on_path.copy())
    link("street", 1.8, radial("village", -3.0, 141.0)[:2], on_path.copy())
    doors = []
    for x, y, rot, s in houses:
        fx, fy = math.sin(rot), -math.cos(rot)       # local -Y, where the door is
        doors.append(((x + fx * 3.1 * s, y + fy * 3.1 * s), (x + fx * 6.4 * s, y + fy * 6.4 * s)))
    doors.sort(key=lambda d: math.hypot(d[1][0], d[1][1] - 80.0))
    for door, out in doors:
        link("dirt", 0.75, out, on_path.copy(), door)

    # Refuges: nearest first, each joined to the network of its own region (or the ring road).
    for key in ("village", "forest", "swamp", "ruins", "cliffs"):
        spots = [(r, off, 6.5) for k, off, r in LOOKOUTS if k == key]
        spots += [(r, off, 5.5) for k, off, r in SHELTERS if k == key]
        spots += [(r, off, 8.8) for k, off, r in CIRCLES if k == key]
        spots.sort()
        for r, off, rad in spots:
            x, y, a = polar(key, off, r)
            # Leave on the side that faces the giant; shelters have their doorway there.
            s = (x - math.cos(a) * rad, y - math.sin(a) * rad)
            link("dirt", 1.05, s, on_path | ring)
    # A few loops so the tracks connect regions sideways instead of only to the middle.
    for a, b in ((("forest", 2.0, 102.5), ("forest", -12.0, 108.0)), (("ruins", 12.0, 115.0), ("ruins", -2.0, 117.0)),
                 (("swamp", -12.0, 106.0), ("swamp", -13.0, 79.0)), (("village", 12.0, 114.0), ("village", 17.0, 100.0)),
                 (("cliffs", 8.0, 106.0), ("cliffs", -14.0, 126.0))):
        goal = np.zeros((n, n), bool)
        goal[idx(*polar(*b)[:2])] = True
        link("dirt", 0.9, polar(*a)[:2], goal)
    return tracks


def path_circles(terrain_h, keys=("forest", "cliffs", "swamp", "ruins"), step=2.5, radius=1.4):
    """Optional for make_map.py: add these (x, y, radius) to `taken` before scattering so nothing grows on a track."""
    out = []
    for kind, w, pts in path_network(terrain_h):
        last = None
        for x, y in pts:
            if last is not None and math.hypot(x - last[0], y - last[1]) < step:
                continue
            last = (x, y)
            th = math.degrees(math.atan2(y, x))
            k = min(REG, key=lambda q: abs((th - REG[q] + 180.0) % 360.0 - 180.0))
            if k in keys:
                out.append((x, y, radius))
    return out


# ---------------------------------------------------------------------------------------------------------------
# Splat maps
# ---------------------------------------------------------------------------------------------------------------

GRASS, FOREST, DIRT, MUD, ROCK, HEATH, SAND, COBBLE = range(8)


def splat_weights(terrain_h, weights, size=SPLAT_SIZE, houses=None):
    """float32 (8, size, size): row 0 = Unity z -170, column 0 = Unity x -170."""
    if houses is None:
        houses = house_spots()
    m = 513
    axis = np.linspace(-SPLAT_HALF, SPLAT_HALF, m)
    hc = np.array([[terrain_h(-float(ux), -float(uz)) for ux in axis] for uz in axis], np.float32)
    step = axis[1] - axis[0]
    gz, gx = np.gradient(hc, step)
    H = np_upsample(hc, size)
    S = np_upsample(np.hypot(gx, gz), size)
    # Curvature: positive in hollows, negative on ridges.
    lap = (np.roll(hc, 2, 0) + np.roll(hc, -2, 0) + np.roll(hc, 2, 1) + np.roll(hc, -2, 1) - 4 * hc) / (2 * step) ** 2
    C = np_upsample(lap, size)

    px = (np.arange(size, dtype=np.float32) + 0.5) / size * 2 * SPLAT_HALF - SPLAT_HALF
    UX, UZ = np.meshgrid(px, px)
    X, Y = -UX, -UZ                                   # Blender coordinates
    R = np.hypot(X, Y)
    big = np_fbm(X, Y, 1 / 34.0, 3, 11)
    mid = np_fbm(X, Y, 1 / 9.0, 3, 23)
    fine = np_fbm(X, Y, 1 / 1.7, 3, 37)
    tiny = np_noise(X, Y, 1 / 0.55, 41)
    edge = 0.55 * mid + 0.45 * fine                   # generic ragged edge, about -1..1

    # Region weights with a warped angle so the borders meander, then sharpened.
    TH = np.degrees(np.arctan2(Y, X)) + 10.0 * big + 5.0 * mid + 2.0 * fine
    reg, tot = {}, 0.0
    for k, c in REG.items():
        d = np.abs((TH - c + 180.0) % 360.0 - 180.0)
        reg[k] = np_sstep(38.2, 33.8, d)
        tot = tot + reg[k]
    for k in reg:
        reg[k] = reg[k] / np.maximum(tot, 1e-5)

    L = np.zeros((8, size, size), np.float32)

    def mix(base, k, mask):
        """Paint layer k over the stack with the given mask."""
        base *= (1.0 - mask)[None]
        base[k] += mask

    def patch(noise_field, level, soft=0.10):
        return np_sstep(level - soft, level + soft, noise_field)

    def region(fill):
        b = np.zeros((8, size, size), np.float32)
        b[fill] = 1.0
        return b

    # Village: lawn with clover-ish heath patches and worn earth.
    v = region(GRASS)
    mix(v, HEATH, 0.8 * patch(np_fbm(X, Y, 1 / 15.0, 3, 71) + 0.3 * fine, 0.20, 0.14))
    mix(v, DIRT, 0.8 * patch(np_fbm(X, Y, 1 / 8.0, 3, 73) + 0.3 * fine, 0.52))
    L += v * reg["village"]
    # Forest: leaf litter, grass where the light gets in, moss in the hollows.
    f = region(FOREST)
    mix(f, GRASS, 0.9 * patch(np_fbm(X, Y, 1 / 17.0, 3, 81) + 0.3 * fine, 0.16))
    mix(f, HEATH, 0.8 * patch(np_fbm(X, Y, 1 / 11.0, 3, 83) + 0.3 * fine + C * 3.0, 0.40))
    L += f * reg["forest"]
    # Ruins: dry earth, sand drifts, tufts of grass, and remains of paving.
    q = region(DIRT)
    mix(q, SAND, 0.8 * patch(np_fbm(X, Y, 1 / 14.0, 3, 91) + 0.25 * fine, 0.30))
    mix(q, GRASS, 0.9 * patch(np_fbm(X, Y, 1 / 12.0, 3, 93) + 0.35 * fine, 0.26))
    mix(q, COBBLE, 0.95 * patch(np_fbm(X, Y, 1 / 10.0, 2, 95) + 0.45 * fine + 0.2 * tiny, 0.50, 0.08))
    L += q * reg["ruins"]
    # Swamp: mud, with grass and moss on the hummocks above the water.
    s = region(MUD)
    hum = H + 0.45 * mid + 0.3 * fine
    mix(s, HEATH, 0.95 * np_sstep(0.34, 0.60, hum))
    mix(s, GRASS, 0.95 * np_sstep(0.62, 0.95, hum + 0.6 * np_fbm(X, Y, 1 / 10.0, 2, 103)))
    mix(s, FOREST, 0.7 * patch(np_fbm(X, Y, 1 / 7.0, 2, 105) + 0.3 * fine, 0.36) * np_sstep(0.15, 0.4, hum))
    L += s * reg["swamp"]
    # Cliffs: grass on the lower slope turning into heath, bare rock showing through.
    up = np_sstep(38.0, 78.0, R + 9.0 * mid)
    c = region(GRASS)
    mix(c, HEATH, up)
    mix(c, GRASS, 0.75 * patch(np_fbm(X, Y, 1 / 18.0, 3, 111) + 0.25 * fine, 0.34) * up)
    mix(c, DIRT, 0.7 * patch(np_fbm(X, Y, 1 / 9.0, 3, 115) + 0.3 * fine, 0.44))
    mix(c, ROCK, 0.95 * patch(np_fbm(X, Y, 1 / 13.0, 3, 113) + 0.40 * fine - C * 4.0, 0.27) * np_sstep(38.0, 58.0, R))
    L += c * reg["cliffs"]

    # Beach: sand below the grass line. The cliff coast keeps its rock.
    low = np_sstep(8.5, 6.5, H)                        # the cliff plateau ends in rock, not in a beach
    coast = np_sstep(146.2, 148.2, R + 3.2 * big + 2.0 * mid + 0.9 * fine) * low
    coast *= 1.0 - 0.9 * patch(np_fbm(X, Y, 1 / 4.0, 3, 119) + 0.4 * fine, 0.36) * np_sstep(152.5, 149.0, R)
    coast = np.maximum(coast, np_sstep(153.5, 156.0, R + 1.5 * mid) * np_sstep(2.6, 1.2, H + 0.6 * edge))
    mix(L, SAND, coast)
    # Pond margins in the swamp: a pale sandy rim at the waterline, mud below.
    rim = np_sstep(0.20, 0.07, np.abs(H - 0.02 + 0.14 * edge)) * reg["swamp"] * (1.0 - coast) * np_sstep(40.0, 44.0, R)
    mix(L, SAND, 0.8 * rim * np_sstep(-0.05, 0.22, np_fbm(X, Y, 1 / 12.0, 2, 121) + 0.2 * fine))

    # Tracks.
    dist_dirt = np.full((size, size), 99.0, np.float32)
    dist_street = np.full((size, size), 99.0, np.float32)
    scale = size / (2 * SPLAT_HALF)

    def stroke(field, pts, width):
        for (ax, ay), (bx, by) in zip(pts[:-1], pts[1:]):
            # to Unity, then pixels
            x0, z0, x1, z1 = -ax, -ay, -bx, -by
            pad = width + 5.0
            i0 = max(0, int((min(x0, x1) - pad + SPLAT_HALF) * scale))
            i1 = min(size, int((max(x0, x1) + pad + SPLAT_HALF) * scale) + 1)
            j0 = max(0, int((min(z0, z1) - pad + SPLAT_HALF) * scale))
            j1 = min(size, int((max(z0, z1) + pad + SPLAT_HALF) * scale) + 1)
            if i1 <= i0 or j1 <= j0:
                continue
            gx_, gz_ = UX[j0:j1, i0:i1], UZ[j0:j1, i0:i1]
            ex, ez = x1 - x0, z1 - z0
            t = np.clip(((gx_ - x0) * ex + (gz_ - z0) * ez) / max(ex * ex + ez * ez, 1e-6), 0.0, 1.0)
            d = np.hypot(gx_ - x0 - t * ex, gz_ - z0 - t * ez) - width
            np.minimum(field[j0:j1, i0:i1], d, out=field[j0:j1, i0:i1])

    for kind, w, pts in path_network(terrain_h, houses):
        stroke(dist_street if kind == "street" else dist_dirt, pts, w)
    for x, y, rot, hs in houses:                       # trodden earth around every house, most in front of the door
        fx, fy = math.sin(rot), -math.cos(rot)
        stroke(dist_dirt, [(x - fx * 1.0, y - fy * 1.0), (x + fx * 2.2 * hs, y + fy * 2.2 * hs)], 3.5 * hs)
    for key, off, r in LOOKOUTS:
        x, y, a = polar(key, off, r)
        stroke(dist_dirt, [(x, y), (x + 0.01, y)], 5.6)
    for key, off, r in SHELTERS:
        x, y, a = polar(key, off, r)
        stroke(dist_dirt, [(x - math.cos(a) * 3.0, y - math.sin(a) * 3.0), (x, y)], 3.6)
    for key, off, r in CIRCLES:
        x, y, a = polar(key, off, r)
        stroke(dist_dirt, [(x, y), (x + 0.01, y)], 9.6)
    stroke(dist_street, [CLOCK_TOWER, (0.01, 90.0)], 9.5)

    d = dist_dirt + 1.1 * mid + 1.7 * fine + 0.35 * tiny
    track = np_sstep(0.55, -0.45, d)
    # Grass strip down the middle of wider tracks and tufts that break them up.
    tufts = patch(np_fbm(X, Y, 1 / 4.0, 3, 131) + 0.45 * fine, 0.36, 0.14)
    mix(L, DIRT, 0.94 * track * (1.0 - 0.8 * tufts) * (1.0 - coast * 0.8))
    d = dist_street + 0.5 * edge + 0.35 * tiny
    mix(L, DIRT, 0.9 * np_sstep(1.1, 0.2, dist_street + 1.0 * edge))
    holes = patch(np_fbm(X, Y, 1 / 3.2, 3, 141) + 0.4 * fine, 0.36, 0.08)
    mix(L, COBBLE, np_sstep(0.15, -0.35, d) * (1.0 - 0.9 * holes))

    # Ring road: earth shoulder, cobbles with crumbling edges, missing stones here and there.
    ring = np.maximum(24.0 - R, R - 29.9)
    mix(L, DIRT, 0.95 * np_sstep(1.5, 0.4, ring + 1.3 * edge) * np_sstep(21.0, 22.5, R))
    ring_holes = patch(np_fbm(X, Y, 1 / 3.0, 3, 151) + 0.45 * fine, 0.38, 0.07)
    mix(L, COBBLE, np_sstep(0.25, -0.30, ring + 0.8 * mid + 0.9 * fine + 0.4 * tiny) * (1.0 - 0.92 * ring_holes))

    # Steep ground is rock, whatever the region; the pit rim breaks off into rock too.
    steep = np_sstep(0.62, 0.86, S + 0.16 * mid + 0.10 * fine)
    ledge = patch(np_fbm(X, Y, 1 / 5.0, 2, 161) + 0.3 * fine, 0.45) * np_sstep(1.25, 0.9, S)
    mix(L, ROCK, steep * (1.0 - 0.7 * ledge) * (1.0 - coast))
    mix(L, ROCK, np_sstep(23.1, 22.5, R + 0.45 * edge))
    L /= np.maximum(L.sum(0, keepdims=True), 1e-6)
    return L


def bake_splats(out_dir, terrain_h, weights, houses=None):
    """Writes splat_a.png (R grass, G forest floor, B dirt, A mud) and splat_b.png (R rock, G heath, B sand, A cobble)."""
    L = splat_weights(terrain_h, weights, SPLAT_SIZE, houses)
    # Quantise so the eight bytes of every texel add up to exactly 255.
    v = L * 255.0
    b = np.floor(v).astype(np.int32)
    rest = 255 - b.sum(0)
    order = np.argsort(-(v - b), axis=0)
    rank = np.empty_like(order)
    np.put_along_axis(rank, order, np.arange(8)[:, None, None], axis=0)
    b += rank < rest[None]
    b = np.clip(b, 0, 255).astype(np.uint8)
    os.makedirs(out_dir, exist_ok=True)
    a = np.moveaxis(b, 0, -1)[::-1]                    # PNG starts at the top = Unity +z
    write_png(os.path.join(out_dir, "splat_a.png"), a[..., :4])
    write_png(os.path.join(out_dir, "splat_b.png"), a[..., 4:])
    return b


# ---------------------------------------------------------------------------------------------------------------
# Mesh builder: plain lists, per-corner UV / colour / optional normal
# ---------------------------------------------------------------------------------------------------------------

class Builder:
    def __init__(self):
        self.v, self.f, self.fm = [], [], []
        self.uv, self.col, self.no = [], [], []

    def vert(self, p):
        self.v.append((p[0], p[1], p[2]))
        return len(self.v) - 1

    def face(self, idx, uvs, cols, mi=0, normals=None):
        self.f.append(tuple(idx))
        self.fm.append(mi)
        self.uv.extend(uvs)
        self.col.extend(cols)
        self.no.extend(normals if normals is not None else [(0.0, 0.0, 0.0)] * len(idx))

    def tris(self):
        return sum(len(f) - 2 for f in self.f)

    def mesh(self, name, mats, sharp_deg=None):
        me = bpy.data.meshes.new(name)
        me.from_pydata(self.v, [], self.f)
        for m in mats:
            me.materials.append(m)
        me.polygons.foreach_set("material_index", self.fm)
        me.polygons.foreach_set("use_smooth", [True] * len(self.f))
        _finish_layers(me, np.array(self.uv, np.float32), np.array(self.col, np.float32))
        me.update()
        if sharp_deg is not None:
            me.set_sharp_from_angle(angle=math.radians(sharp_deg))
        if any(n != (0.0, 0.0, 0.0) for n in self.no):
            me.normals_split_custom_set([tuple(n) for n in self.no])     # (0, 0, 0) keeps the automatic normal
        me[TAG] = True
        return me


def _finish_layers(me, uv, col=None):
    lay = me.uv_layers.new(name="UVMap")
    lay.data.foreach_set("uv", uv.ravel())
    if col is not None:
        # color_srgb stores the bytes as given; the FBX exporter (colors_type='SRGB') writes the same numbers back out.
        c = me.color_attributes.new(name="Col", type='BYTE_COLOR', domain='CORNER')
        c.data.foreach_set("color_srgb", np.clip(col, 0.0, 1.0).astype(np.float32).ravel())
        me.color_attributes.active_color = c


def _lerp(a, b, t):
    return a + (b - a) * t


def _clamp01(t):
    return 0.0 if t < 0.0 else (1.0 if t > 1.0 else t)


def _ss(a, b, x):
    t = _clamp01((x - a) / (b - a))
    return t * t * (3.0 - 2.0 * t)


def catmull(pts, n):
    """n + 1 points along a Catmull-Rom curve through pts (Vectors)."""
    p = [pts[0] * 2 - pts[1]] + list(pts) + [pts[-1] * 2 - pts[-2]]
    segs = len(pts) - 1
    out = []
    for i in range(n + 1):
        f = i / n * segs
        k = min(int(f), segs - 1)
        t = f - k
        a, b, c, d = p[k], p[k + 1], p[k + 2], p[k + 3]
        out.append(0.5 * ((2 * b) + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t))
    return out


def tube(B, pts, radii, seg, mi, tile=1.5, shape=None, ao=None, twist=0.0, cap=True):
    """Skinned curve with bark UVs. shape(ring, angle) multiplies the radius; ao(ring) gives vertex colour G.
    U wraps a whole number of tiles so the bark has no seam; V advances so that the bark is not stretched."""
    n = len(pts)
    rings, vs = [], [0.0]
    prev = None
    circ0 = TWO_PI * max(radii[min(2, n - 1)], 1e-3)
    wraps = max(1, int(round(circ0 / tile)))
    for i in range(1, n):
        l = (pts[i] - pts[i - 1]).length
        rr = max(0.5 * (radii[i] + radii[i - 1]), 0.02)
        vs.append(vs[-1] + l * min(max(wraps * tile / (TWO_PI * rr), 0.6), 3.0))
    for i, p in enumerate(pts):
        t = (pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized()
        a = None
        if prev is not None:
            a = prev - t * prev.dot(t)
            a = a.normalized() if a.length > 1e-5 else None
        if a is None:
            ref = Vector((0.0, 0.0, 1.0)) if abs(t.z) < 0.9 else Vector((1.0, 0.0, 0.0))
            a = ref.cross(t).normalized()
        b = t.cross(a).normalized()
        prev = a
        ring = []
        for k in range(seg):
            ang = TWO_PI * k / seg
            r = radii[i] * (shape(i, ang) if shape else 1.0)
            w = ang + twist * vs[i]
            ring.append(B.vert(p + (a * math.cos(w) + b * math.sin(w)) * r))
        rings.append(ring)
    for i in range(n - 1):
        g0 = ao(i) if ao else 1.0
        g1 = ao(i + 1) if ao else 1.0
        for k in range(seg):
            k2 = (k + 1) % seg
            u0, u1 = wraps * tile * k / seg, wraps * tile * (k + 1) / seg
            B.face((rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k]),
                   ((u0, vs[i]), (u1, vs[i]), (u1, vs[i + 1]), (u0, vs[i + 1])),
                   ((0, g0, 0.5, 1), (0, g0, 0.5, 1), (0, g1, 0.5, 1), (0, g1, 0.5, 1)), mi)
    if cap:
        g = ao(n - 1) if ao else 1.0
        tip = B.vert(pts[-1] + (pts[-1] - pts[-2]).normalized() * radii[-1] * 0.8)
        for k in range(seg):
            k2 = (k + 1) % seg
            u0, u1 = wraps * tile * k / seg, wraps * tile * (k + 1) / seg
            B.face((rings[-1][k], rings[-1][k2], tip), ((u0, vs[-1]), (u1, vs[-1]), (0.5 * (u0 + u1), vs[-1] + radii[-1])),
                   ((0, g, 0.5, 1),) * 3, mi)


def card(B, centre, right, up, sx, sy, mi, normal_at, ao_at, rnd, flutter=(0.15, 1.0)):
    """One textured quad, UV 0..1, V along `up`. normal_at(p) and ao_at(p) shade each corner."""
    r, u = right * (sx * 0.5), up * (sy * 0.5)
    ps = (centre - r - u, centre + r - u, centre + r + u, centre - r + u)
    ids = [B.vert(p) for p in ps]
    fl = (flutter[0], flutter[0], flutter[1], flutter[1])
    B.face(ids, ((0, 0), (1, 0), (1, 1), (0, 1)),
           [(fl[i], ao_at(ps[i]), rnd, 1.0) for i in range(4)], mi, [tuple(normal_at(p)) for p in ps])


# ---------------------------------------------------------------------------------------------------------------
# Broadleaf trees
# ---------------------------------------------------------------------------------------------------------------

def roots(B, rng, n, r0, reach, mi, ao=0.75):
    """Surface roots that run out of the trunk flare and dive into the ground."""
    base = rng.uniform(0, TWO_PI)
    for i in range(n):
        a = base + TWO_PI * i / n + rng.uniform(-0.35, 0.35)
        d = Vector((math.cos(a), math.sin(a), 0.0))
        s = Vector((-d.y, d.x, 0.0)) * rng.uniform(-0.3, 0.3)
        l = reach * rng.uniform(0.75, 1.2)
        r = r0 * rng.uniform(0.8, 1.15)
        pts = catmull([d * 0.12 + Vector((0, 0, 0.42)), d * 0.40 + Vector((0, 0, 0.14)), d * l * 0.68 + s * 0.6,
                       d * l + s + Vector((0, 0, -0.18))], 5)
        tube(B, pts, [r * 1.1, r * 1.05, r * 0.85, r * 0.62, r * 0.42, r * 0.2], 6, mi, ao=lambda k: ao, cap=False)


def crown_fields(blobs):
    """Shading helpers for a crown made of ellipsoids [(centre, radii), ...]."""
    cs = [(c, Vector((1.0 / r.x, 1.0 / r.y, 1.0 / r.z))) for c, r in blobs]
    vol = sum(r.x * r.y * r.z for c, r in blobs)
    mid = sum((c * (r.x * r.y * r.z) for c, r in blobs), Vector()) / vol
    z0 = min(c.z - r.z for c, r in blobs)
    z1 = max(c.z + r.z for c, r in blobs)

    def depth(p, skip=-1):
        """How deep p is inside the union: 0 on the surface, 1 at a blob centre, negative outside."""
        best = -9.0
        for i, (c, k) in enumerate(cs):
            if i != skip:
                d = p - c
                best = max(best, 1.0 - math.sqrt((d.x * k.x) ** 2 + (d.y * k.y) ** 2 + (d.z * k.z) ** 2))
        return best

    def ao(p):
        h = _clamp01((p.z - z0) / (z1 - z0))
        a = _lerp(1.0, 0.26, _ss(-0.02, 0.36, depth(p)))
        return a * _lerp(0.60, 1.0, _ss(0.0, 0.60, h))

    def normal(i):
        c, k = cs[i]

        def f(p):
            d = p - c
            n = Vector((d.x * k.x * k.x, d.y * k.y * k.y, d.z * k.z * k.z)).normalized()
            g = (p - mid).normalized()
            return (n * 0.88 + g * 0.18 + Vector((0, 0, 0.10))).normalized()
        return f
    return depth, ao, normal


def leaf_crown(B, rng, blobs, mi, size=1.15, density=1.0, fill=0.16):
    depth, ao, normal = crown_fields(blobs)
    for i, (c, r) in enumerate(blobs):
        nrm = normal(i)
        area = 4.0 * math.pi * (((r.x * r.y) ** 1.6 + (r.x * r.z) ** 1.6 + (r.y * r.z) ** 1.6) / 3.0) ** (1 / 1.6)
        n = int(area * 4.3 * density / (size * size))
        off = rng.uniform(0, TWO_PI)
        for k in range(n):
            z = 1.0 - 2.0 * (k + 0.5) / n
            a = off + k * 2.399963
            q = math.sqrt(max(0.0, 1.0 - z * z))
            u = Vector((q * math.cos(a), q * math.sin(a), z))
            u = (u + Vector((rng.gauss(0, 0.09), rng.gauss(0, 0.09), rng.gauss(0, 0.09)))).normalized()
            shell = rng.uniform(0.78, 1.04)
            p = c + Vector((u.x * r.x, u.y * r.y, u.z * r.z)) * shell
            if depth(p, i) > 0.20:
                continue                                # buried in a neighbour: nobody would see it
            n0 = nrm(p)
            # Tips run away from the pole like shingles, with plenty of disorder, and lift off the surface.
            down = Vector((0, 0, -1)) + n0 * n0.z
            if down.length < 0.2:
                down = Vector((math.cos(a), math.sin(a), 0.0))
            t = Matrix.Rotation(rng.gauss(0.0, 0.9), 3, n0) @ down.normalized()
            lift = math.radians(rng.uniform(4.0, 44.0))
            up = (t * math.cos(lift) + n0 * math.sin(lift)).normalized()
            right = up.cross(n0)
            right = right.normalized() if right.length > 1e-4 else Vector((1, 0, 0))
            right = Matrix.Rotation(rng.gauss(0.0, 0.35), 3, up) @ right
            s = size * rng.uniform(0.80, 1.22) * (0.82 + 0.18 * min(1.0, (r.x + r.z) / 3.2))
            card(B, p, right, up, s, s, mi, nrm, ao, rng.random())
        # Big dark cards inside close the gaps without costing many triangles.
        for k in range(int(n * fill)):
            u = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 1))).normalized()
            p = c + Vector((u.x * r.x, u.y * r.y, u.z * r.z)) * rng.uniform(0.25, 0.62)
            up = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 1))).normalized()
            right = up.cross(u)
            right = right.normalized() if right.length > 1e-4 else Vector((1, 0, 0))
            s = size * rng.uniform(1.3, 1.7)
            card(B, p, right, up, s, s, mi, nrm, ao, rng.random(), (0.1, 0.5))


def flare_shape(rng, pts, lobes=5, amount=0.75, height=0.42, rough=0.05):
    """Root flare near the ground plus slightly uneven bark further up."""
    ph, ph2 = rng.uniform(0, TWO_PI), rng.uniform(0, TWO_PI)

    def f(i, ang):
        z = max(0.0, pts[i].z)
        fl = math.exp(-z / height)
        lobe = 0.5 + 0.5 * math.cos(lobes * ang + ph + 0.6 * math.sin(ang + ph2))
        return 1.0 + amount * fl * (0.35 + 0.65 * lobe) + rough * math.sin(3 * ang + ph2 + z * 1.3)
    return f


def tree(rng, spec, name, mats):
    """spec: trunks [(points, r0, r1)], blobs [(centre, radii)], forks [(trunk, height 0..1) for each blob]."""
    B = Builder()
    curves = []
    for pts, r0, r1 in spec["trunks"]:
        n = 11
        full = catmull([Vector(p) for p in pts], 60)
        pick = [int(round(60 * (i / n) ** 1.45)) for i in range(n + 1)]     # more rings near the ground, where the flare bends
        c = [full[k] for k in pick]
        rad = [_lerp(r0, r1, (k / 60.0) ** 0.8) for k in pick]
        top = c[-1].z
        tube(B, c, rad, 11, 0, shape=flare_shape(rng, c, rng.choice([4, 5])),
             ao=lambda i, c=c, top=top: _lerp(0.55, 1.0, _ss(0.0, 0.7, c[i].z)) * _lerp(1.0, 0.5, _ss(top * 0.62, top, c[i].z)))
        curves.append((c, rad))
    roots(B, rng, spec.get("roots", 5), spec["trunks"][0][1] * 0.36, spec["trunks"][0][1] * 2.7, 0)
    blobs = [(Vector(c), Vector(r)) for c, r in spec["blobs"]]
    for (c, r), (ti, at) in zip(blobs, spec["forks"]):
        cv, rad = curves[ti]
        f = at * (len(cv) - 1)
        k = min(int(f), len(cv) - 2)
        s = cv[k].lerp(cv[k + 1], f - k)
        r0 = _lerp(rad[k], rad[k + 1], f - k)
        e = c + Vector((0, 0, r.z * 0.15))
        d = e - s
        flat = Vector((d.x, d.y, 0.0))
        m1 = s + flat * 0.40 + Vector((0, 0, d.z * 0.22)) + Vector((rng.uniform(-.12, .12), rng.uniform(-.12, .12), 0))
        m2 = s + flat * 0.78 + Vector((0, 0, d.z * 0.62)) + Vector((rng.uniform(-.15, .15), rng.uniform(-.15, .15), 0))
        pts = catmull([s, m1, m2, e], 6)
        br = min(r0 * 0.72, 0.10 + 0.055 * min(r.x, r.z))
        tube(B, pts, [br * x for x in (1.15, 1.0, 0.86, 0.72, 0.58, 0.45, 0.30)], 6, 0, ao=lambda i: _lerp(0.75, 0.45, i / 6.0), cap=False)
        # Twigs fan out inside the puff, so looking up into the crown shows structure.
        for j in range(2):
            a = rng.uniform(0, TWO_PI)
            q = pts[3 + j * 2]
            g = c + Vector((math.cos(a) * r.x, math.sin(a) * r.y, rng.uniform(-0.25, 0.55) * r.z)) * 0.78
            md = q.lerp(g, 0.5) + Vector((0, 0, -0.12 * (g - q).length))
            tube(B, catmull([q, md, g], 3), [br * x for x in (0.5, 0.40, 0.28, 0.12)], 3, 0, ao=lambda i: 0.5, cap=False)
    wood = B.tris()
    leaf_crown(B, rng, blobs, 1, spec.get("size", 1.15), spec.get("density", 1.0), spec.get("fill", 0.16))
    me = B.mesh(name, mats)
    print("  %-14s wood %5d  leaves %5d  tris %5d  height %.1f" % (name, wood, B.tris() - wood, B.tris(), max(v[2] for v in B.v)))
    return me


TREES = [
    # 0 Broad oak.
    {"trunks": [([(0, 0, -0.35), (0.06, 0.02, 0.9), (0.22, -0.10, 2.2), (0.10, 0.05, 3.5), (0.0, 0.12, 4.9)], 0.40, 0.20)],
     "blobs": [((0.0, 0.1, 6.15), (2.15, 2.1, 1.75)), ((2.15, 0.35, 5.05), (1.55, 1.5, 1.25)), ((-1.85, 1.15, 5.0), (1.6, 1.5, 1.3)),
               ((-0.75, -2.0, 4.85), (1.6, 1.45, 1.2)), ((1.1, -1.35, 6.1), (1.35, 1.3, 1.15)), ((0.35, 1.9, 5.75), (1.45, 1.4, 1.2)),
               ((-0.35, 0.1, 7.55), (1.35, 1.35, 1.1))],
     "forks": [(0, 0.97), (0, 0.80), (0, 0.84), (0, 0.76), (0, 0.92), (0, 0.90), (0, 0.98)], "size": 0.95},
    # 1 Tall, stacked puffs.
    {"trunks": [([(0, 0, -0.35), (-0.05, 0.05, 1.2), (0.12, 0.10, 3.0), (0.02, -0.12, 5.2), (0.12, 0.0, 7.6)], 0.38, 0.12)],
     "blobs": [((0.1, 0.0, 8.35), (1.45, 1.45, 1.45)), ((-0.85, 0.65, 7.05), (1.5, 1.4, 1.3)), ((1.05, -0.35, 6.75), (1.45, 1.45, 1.25)),
               ((-0.45, -1.15, 5.65), (1.5, 1.45, 1.25)), ((0.85, 1.15, 5.35), (1.45, 1.4, 1.2)), ((-1.55, 0.25, 4.75), (1.25, 1.2, 1.0)),
               ((1.5, -0.8, 4.65), (1.1, 1.1, 0.9))],
     "forks": [(0, 0.99), (0, 0.86), (0, 0.82), (0, 0.74), (0, 0.70), (0, 0.63), (0, 0.60)], "size": 0.90},
    # 2 Wind-bent, crown swept to one side.
    {"trunks": [([(0, 0, -0.35), (0.10, 0.0, 0.9), (0.55, 0.08, 2.2), (0.75, 0.02, 3.5), (0.45, -0.1, 4.7)], 0.39, 0.19)],
     "blobs": [((0.55, 0.0, 5.65), (1.95, 1.75, 1.45)), ((-1.35, 0.35, 5.05), (1.65, 1.4, 1.15)), ((2.15, -0.45, 4.85), (1.3, 1.3, 1.05)),
               ((0.75, 1.65, 4.95), (1.35, 1.25, 1.05)), ((0.15, -1.65, 5.05), (1.45, 1.25, 1.1)), ((-0.25, 0.25, 6.8), (1.35, 1.25, 1.0)),
               ((-2.85, 0.1, 4.45), (1.0, 0.95, 0.75))],
     "forks": [(0, 0.97), (0, 0.88), (0, 0.80), (0, 0.84), (0, 0.86), (0, 0.97), (0, 0.80)], "size": 0.90},
    # 3 Young round tree.
    {"trunks": [([(0, 0, -0.35), (0.04, 0.06, 0.8), (-0.10, 0.05, 2.0), (0.02, -0.04, 3.2), (0.0, 0.0, 4.2)], 0.33, 0.15)],
     "blobs": [((0.0, 0.0, 5.1), (1.85, 1.8, 1.6)), ((1.2, 0.75, 4.35), (1.25, 1.2, 1.0)), ((-1.25, 0.45, 4.4), (1.25, 1.2, 1.05)),
               ((0.1, -1.35, 4.3), (1.3, 1.2, 1.0)), ((0.25, 0.1, 6.3), (1.1, 1.1, 0.95))],
     "forks": [(0, 0.96), (0, 0.84), (0, 0.86), (0, 0.82), (0, 0.98)], "size": 0.88, "roots": 4},
    # 4 Two stems from one foot.
    {"trunks": [([(0, 0, -0.35), (0.0, 0.0, 0.5), (0.55, 0.10, 2.2), (1.05, 0.05, 4.0), (1.15, 0.1, 5.8)], 0.36, 0.13),
                ([(-0.05, 0.0, 0.1), (-0.22, -0.02, 0.8), (-0.75, -0.15, 2.2), (-1.0, -0.2, 3.7), (-1.15, -0.1, 4.9)], 0.27, 0.12)],
     "blobs": [((1.2, 0.1, 6.95), (1.7, 1.65, 1.5)), ((-1.25, -0.1, 5.75), (1.6, 1.55, 1.35)), ((2.35, 0.55, 5.55), (1.25, 1.25, 1.0)),
               ((0.75, -1.45, 5.65), (1.4, 1.3, 1.1)), ((0.1, 1.45, 5.85), (1.45, 1.35, 1.15)), ((-2.35, 0.55, 4.75), (1.1, 1.1, 0.9)),
               ((0.95, 0.2, 8.2), (1.1, 1.1, 0.9))],
     "forks": [(0, 0.99), (1, 0.99), (0, 0.80), (0, 0.84), (0, 0.80), (1, 0.82), (0, 0.99)], "size": 0.92},
]


# ---------------------------------------------------------------------------------------------------------------
# Pines
# ---------------------------------------------------------------------------------------------------------------

def pine_bough(B, rng, base, out, length, width, pitch, droop, mi, ao0, ao1, roll=0.0, fold=0.28, rows=2):
    """A needle branch: a sheet folded along its spine (like a roof) that arches out of the trunk and droops."""
    side0 = Vector((-out.y, out.x, 0.0))
    rnd = rng.random()
    grid = []
    for i in range(rows + 1):
        f = i / rows
        ang = pitch - droop * f ** 1.3
        a_mid = pitch - droop * (f * 0.55) ** 1.3       # mean slope up to f: good enough for two or three rows
        sp = base + (out * math.cos(a_mid) + Vector((0, 0, math.sin(a_mid)))) * (length * f)
        tdir = out * math.cos(ang) + Vector((0, 0, math.sin(ang)))
        upv = side0.cross(tdir).normalized()
        if upv.z < 0:
            upv = -upv
        side = (side0 * math.cos(roll) + upv * math.sin(roll)).normalized()
        upr = (upv * math.cos(roll) - side0 * math.sin(roll)).normalized()
        w = width * 0.5
        row = []
        for s in (-1.0, 0.0, 1.0):
            p = sp + side * (s * w) - upr * (abs(s) * w * fold * 2.0)
            radial = Vector((p.x, p.y, 0.0))
            radial = radial.normalized() if radial.length > 1e-3 else out
            n = (radial * 0.62 + Vector((0, 0, 0.52)) + (upr + side * s * 0.6) * 0.40).normalized()
            fl = (0.05 + 0.95 * f) * (0.55 + 0.45 * abs(s)) if f > 0 else 0.0
            row.append((B.vert(p), (0.5 + 0.5 * s, f), (fl, _lerp(ao0, ao1, f ** 0.8) * (1.0 - 0.10 * abs(s)), rnd, 1.0), tuple(n)))
        grid.append(row)
    for i in range(rows):
        for j in range(2):
            q = (grid[i][j], grid[i][j + 1], grid[i + 1][j + 1], grid[i + 1][j])
            B.face([x[0] for x in q], [x[1] for x in q], [x[2] for x in q], mi, [x[3] for x in q])


def pine(rng, height, spread, name, mats, tiers=6, bare=0.17, lean=0.0, sides=7):
    B = Builder()
    h = height
    r0 = 0.030 * h
    a = rng.uniform(0, TWO_PI)
    ld = Vector((math.cos(a), math.sin(a), 0.0))
    full = catmull([Vector((0, 0, -0.35)), ld * (-0.10 * lean) + Vector((0, 0, h * 0.2)), ld * (0.35 * lean) + Vector((0, 0, h * 0.5)),
                    ld * (0.15 * lean) + Vector((0, 0, h * 0.8)), Vector((0, 0, h * 0.97))], 60)
    pick = [int(round(60 * (i / 11.0) ** 1.35)) for i in range(12)]
    c = [full[k] for k in pick]
    rad = [max(0.03, r0 * (1.0 - 0.93 * (k / 60.0)) ** 0.9) for k in pick]
    tube(B, c, rad, 9, 0, shape=flare_shape(rng, c, 5, 0.42, 0.30),
         ao=lambda i: _lerp(0.55, 1.0, _ss(0.0, 0.7, c[i].z)) * _lerp(1.0, 0.40, _ss(h * bare * 0.7, h * bare * 1.5, c[i].z)))
    roots(B, rng, 4, r0 * 0.34, r0 * 2.5, 0)

    def axis(z):
        for k in range(60):
            if full[k + 1].z >= z:
                return full[k].lerp(full[k + 1], (z - full[k].z) / max(1e-6, full[k + 1].z - full[k].z))
        return full[60].copy()
    for i in range(4):                                  # dead snags under the skirt
        b = rng.uniform(0, TWO_PI)
        d = Vector((math.cos(b), math.sin(b), rng.uniform(-0.1, 0.2)))
        p = axis(h * bare * rng.uniform(0.55, 1.0))
        tube(B, [p, p + d * 0.45, p + d * 0.85 + Vector((0, 0, -0.08))], [0.05, 0.035, 0.012], 4, 0, ao=lambda i: 0.6, cap=False)

    z0, z1 = h * bare, h * 0.955
    for t in range(tiers):
        f0, f1 = t / tiers, (t + 1) / tiers
        u0 = 1.0 - (1.0 - f0) ** 1.42                   # tiers get shorter towards the top, like the boughs
        zt0 = z0 + (z1 - z0) * u0
        zt1 = z0 + (z1 - z0) * (1.0 - (1.0 - f1) ** 1.42)
        env0 = spread * (1.0 - u0) ** 0.90 + 0.34
        whorls = 4 if t < tiers - 1 else 3
        for w in range(whorls):
            g = w / whorls
            z = _lerp(zt0, zt1, g) + rng.uniform(-0.05, 0.05)
            # Long skirt at the bottom of the tier, shorter above it: gives the stepped silhouette.
            L = env0 * (1.0, 0.86, 0.68, 0.52)[w] * (1.0 - 0.10 * f0)
            n = max(5, int(round(sides * (0.72 + 0.28 * (1 - f0)))) - (1 if w >= 2 else 0))
            base = rng.uniform(0, TWO_PI)
            for i in range(n):
                b = base + TWO_PI * (i + rng.uniform(-0.18, 0.18)) / n
                out = Vector((math.cos(b), math.sin(b), 0.0))
                l = L * rng.uniform(0.86, 1.12)
                pitch = math.radians(_lerp(4.0, 26.0, f0 ** 1.4) + rng.uniform(-6, 6) + 5.0 * g)
                droop = math.radians(_lerp(62.0, 58.0, f0) + rng.uniform(-6, 8))
                shade = _lerp(1.0, 0.66, g)
                pine_bough(B, rng, axis(z + rng.uniform(-0.1, 0.1)) + out * 0.03, out, l, l * _lerp(0.82, 0.95, f0) + 0.12,
                           pitch, droop, 1, 0.26 * shade, shade, roll=rng.uniform(-0.22, 0.22))
            # Short hanging boughs close to the trunk: the dark heart of the tree, no bare pole between the whorls.
            for i in range(4 if w % 2 == 0 else 3):
                b = base + TWO_PI * (i + rng.uniform(0.2, 0.8)) / 4
                out = Vector((math.cos(b), math.sin(b), 0.0))
                l = L * rng.uniform(0.50, 0.62) + 0.22
                pine_bough(B, rng, axis(z + 0.16) + out * 0.04, out, l, l * 1.05, math.radians(rng.uniform(-30, -14)),
                           math.radians(34), 1, 0.20, 0.52, fold=0.2, rows=1)
    # Sprays around the leader at the top.
    for i in range(5):
        b = TWO_PI * i / 5 + rng.uniform(-0.2, 0.2)
        out = Vector((math.cos(b), math.sin(b), 0.0))
        pine_bough(B, rng, axis(h * 0.915), out, h * 0.060, h * 0.045, math.radians(48), math.radians(30), 1, 0.6, 1.0)
    p = axis(h * 0.95)
    for i in range(3):
        b = math.pi * i / 3
        card(B, p + Vector((0, 0, h * 0.025)), Vector((math.cos(b), math.sin(b), 0.0)), Vector((0, 0, 1)), h * 0.036, h * 0.09, 1,
             lambda q: Vector((q.x - p.x, q.y - p.y, 0.15)).normalized(), lambda q: 1.0, 0.5, (0.2, 1.0))
    me = B.mesh(name, mats)
    print("  %-14s tris %5d  height %.1f" % (name, B.tris(), max(v[2] for v in B.v)))
    return me


# ---------------------------------------------------------------------------------------------------------------
# Dead trees
# ---------------------------------------------------------------------------------------------------------------

def dead_tree(rng, height, r0, name, mats, bend=1.0, arms=5):
    """Bare, gnarled, with a ropey trunk that twists as it climbs."""
    B = Builder()
    h = height
    ctrl = [Vector((0, 0, -0.35))]
    a = rng.uniform(0, TWO_PI)
    x = Vector((0, 0, 0))
    for i in range(1, 6):
        a += rng.uniform(0.9, 1.9)
        x = x + Vector((math.cos(a), math.sin(a), 0)) * rng.uniform(0.18, 0.42) * bend * (0.5 if i == 1 else 1.0)
        ctrl.append(x + Vector((0, 0, h * 0.62 * i / 5)))
    n = 20
    c = catmull(ctrl, n)
    rad = [r0 * _lerp(1.0, 0.36, (i / n) ** 0.9) for i in range(n + 1)]
    ph = rng.uniform(0, TWO_PI)
    knots = [(rng.uniform(0.2, 0.85), rng.uniform(0, TWO_PI), rng.uniform(0.18, 0.34)) for _ in range(5)]

    def shape(i, ang):
        z = max(0.0, c[i].z)
        f = i / n
        fl = math.exp(-z / 0.40)
        s = 1.0 + 0.14 * math.cos(3 * ang + ph) + 0.07 * math.cos(5 * ang - ph) + fl * (0.45 + 0.45 * math.cos(4 * ang + ph))
        for kf, ka, ks in knots:
            da = abs((ang - ka + math.pi) % TWO_PI - math.pi)
            s += ks * math.exp(-((f - kf) / 0.045) ** 2 - (da / 0.45) ** 2)
        return s
    tube(B, c, rad, 12, 0, shape=shape, twist=0.34, ao=lambda i: _lerp(0.5, 1.0, _ss(0.0, 0.8, c[i].z)), cap=True)
    roots(B, rng, 6, r0 * 0.42, r0 * 4.2, 0, 0.7)

    def arm(p, d, length, r, level):
        steps = 5 if level == 0 else 4 if level == 1 else 3
        pts = [p.copy()]
        q = p.copy()
        dd = d.normalized()
        for s in range(steps):
            kink = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 0.8))) * (0.34 + 0.08 * level)
            dd = (dd + kink + Vector((0, 0, 0.16 if s > steps // 2 else -0.04))).normalized()
            q = q + dd * (length / steps)
            pts.append(q.copy())
        rr = [r * _lerp(1.0, (0.20, 0.16, 0.12)[level], (i / steps) ** 0.85) for i in range(steps + 1)]
        rr[0] *= 1.35
        bump = rng.uniform(0, TWO_PI)
        tube(B, pts, rr, (8, 6, 4)[level], 0, shape=(lambda i, ang: 1.0 + 0.12 * math.cos(2 * ang + bump + i)) if level < 2 else None, cap=level < 2)
        if level >= 2:
            return
        for j in range(3 if level == 0 else 2):
            k = min(len(pts) - 1, (2 + j) if level == 0 else (1 + j * 2))
            t = (pts[k] - pts[k - 1]).normalized()
            sd = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.uniform(-0.1, 0.9)))
            sd = (sd - t * sd.dot(t)).normalized()
            arm(pts[k], t * 0.55 + sd * 0.85, length * rng.uniform(0.48, 0.66), rr[k] * 0.78, level + 1)

    base = rng.uniform(0, TWO_PI)
    for i in range(arms):
        f = _lerp(0.50, 1.0, i / max(1, arms - 1))
        k = min(n, int(f * n))
        b = base + i * 2.4 + rng.uniform(-0.3, 0.3)
        up = 0.35 + 0.75 * f if i < arms - 1 else 1.6
        arm(c[k], Vector((math.cos(b), math.sin(b), up)), h * rng.uniform(0.30, 0.42), rad[k] * 0.74, 0)
    me = B.mesh(name, mats)
    print("  %-14s tris %5d  height %.1f" % (name, B.tris(), max(v[2] for v in B.v)))
    return me


# ---------------------------------------------------------------------------------------------------------------
# Boulders
# ---------------------------------------------------------------------------------------------------------------

BOULDER_UV = 2.4    # boulders are placed at scale 1.2..3.6, so UV0 is metres at the middle of that range


def rock_block(rng, size, planes=16, chips=8, rough=0.16):
    """A convex block as a bmesh: a box cut down by well-spread planes, then small chips off the corners."""
    import bmesh
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=2.6)
    ns = [Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 1))).normalized() for _ in range(planes)]
    ns[0], ns[1] = Vector((0.08, -0.05, 1)).normalized(), Vector((0, 0, -1))
    for _ in range(40):                                 # spread the directions evenly over the sphere
        for i in range(2, planes):
            push = Vector()
            for j in range(planes):
                if j != i:
                    v = ns[i] - ns[j]
                    push += v / max(v.length, 0.05) ** 3
            ns[i] = (ns[i] + push * 0.02).normalized()

    def cut(n, d):
        geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
        res = bmesh.ops.bisect_plane(bm, geom=geom, plane_co=n * d, plane_no=n, clear_outer=True, dist=1e-4)
        rim = [e for e in res["geom_cut"] if isinstance(e, bmesh.types.BMEdge)]
        if len(rim) >= 3:
            bmesh.ops.contextual_create(bm, geom=rim)
    for n in ns:
        cut(n, 0.88 + rng.uniform(-rough, rough))
    for _ in range(chips):
        v = rng.choice(bm.verts[:]).co
        n = (v.normalized() + Vector((rng.gauss(0, .28), rng.gauss(0, .28), rng.gauss(0, .28)))).normalized()
        cut(n, n.dot(v) * rng.uniform(0.86, 0.95))
    for v in bm.verts:
        v.co = Vector((v.co.x * size[0], v.co.y * size[1], v.co.z * size[2]))
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=0.045)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(4), verts=bm.verts[:], edges=bm.edges[:])
    return bm


def rock_split(rng, bm, n, d, gap):
    """Cuts a block along a plane into two, opened up by gap. Returns both halves."""
    import bmesh
    out = []
    for sg in (1.0, -1.0):
        b = bm.copy()
        m = n * sg
        res = bmesh.ops.bisect_plane(b, geom=b.verts[:] + b.edges[:] + b.faces[:], plane_co=n * d + m * gap, plane_no=-m, clear_outer=True)
        rim = [e for e in res["geom_cut"] if isinstance(e, bmesh.types.BMEdge)]
        if len(rim) >= 3:
            bmesh.ops.contextual_create(b, geom=rim)
        out.append(b)
    bm.free()
    return out


def rock_finish(rng, chunks, name, mats, bevel=0.055):
    """Bevels the chunks, gives every facet its own planar UV in metres and area-weighted normals, joins them."""
    import bmesh
    V, F, UVS, NO = [], [], [], []
    for bm in chunks:
        own_layer = bm.faces.layers.int.new("own")
        bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=0.02)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
        res = bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel * rng.uniform(0.85, 1.2), offset_type='OFFSET', segments=2,
                              profile=0.62, affect='EDGES', clamp_overlap=True)
        strips = set(res["faces"])
        bm.normal_update()
        bm.faces.index_update()
        owner = {}
        frames = []
        facets = [f for f in bm.faces if f not in strips]
        for f in facets:
            n = f.normal.copy()
            u = Vector((0, 0, 1)).cross(n)
            u = u.normalized() if u.length > 0.25 else Vector((1, 0, 0)) - n * n.x
            u.normalize()
            owner[f] = len(frames)
            frames.append((u, n.cross(u).normalized(), rng.uniform(0, 4), rng.uniform(0, 4)))
        todo = [f for f in bm.faces if f in strips]
        while todo:
            rest = []
            found = {}
            for f in todo:
                best = None
                for e in f.edges:
                    for g in e.link_faces:
                        if g is not f and g in owner:
                            k = f.normal.dot(g.normal)
                            if best is None or k > best[0]:
                                best = (k, owner[g])
                if best is None:
                    rest.append(f)
                else:
                    found[f] = best[1]
            if not found:
                for f in rest:
                    owner[f] = 0
                break
            owner.update(found)
            todo = rest
        # Pillow the big facets a little, then weight normals by area: flat planes, soft edges.
        big = [f for f in facets if f.calc_area() > 0.02]
        for f, o in owner.items():
            f[own_layer] = o
        res = bmesh.ops.poke(bm, faces=big, offset=0.0, center_mode='MEAN_WEIGHTED')
        for v in res["verts"]:
            v.co += v.normal * rng.uniform(-0.012, 0.030)
        bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
        bm.normal_update()
        acc = {}
        for f in bm.faces:
            w = f.calc_area()
            for v in f.verts:
                acc[v] = acc.get(v, Vector()) + f.normal * (w + 1e-5)
        bm.verts.index_update()
        base = len(V)
        V.extend(tuple(v.co) for v in bm.verts)
        for f in bm.faces:
            F.append([base + v.index for v in f.verts])
            u, w, ou, ow = frames[f[own_layer]]
            for v in f.verts:
                UVS.append((v.co.dot(u) * BOULDER_UV + ou, v.co.dot(w) * BOULDER_UV + ow))
                NO.append(tuple(acc[v].normalized()))
        bm.free()
    me = bpy.data.meshes.new(name)
    me.from_pydata(V, [], F)
    for m in mats:
        me.materials.append(m)
    me.polygons.foreach_set("use_smooth", [True] * len(F))
    co = np.array(V)
    # G = ambient occlusion: darker towards the ground.
    z0, z1 = co[:, 2].min(), co[:, 2].max()
    shade = [0.55 + 0.45 * _ss(0.0, 0.45, (V[i][2] - z0) / (z1 - z0)) for f in F for i in f]
    _finish_layers(me, np.array(UVS, np.float32), np.array([(0.0, g, 0.5, 1.0) for g in shade], np.float32))
    me.update()
    me.normals_split_custom_set(NO)
    me[TAG] = True
    print("  %-14s tris %5d  half size %s" % (name, sum(len(f) - 2 for f in F), ((co.max(0) - co.min(0)) / 2).round(2).tolist()))
    return me


def boulder(kind, rng, name, mats):
    def shift(bm, loc, turn=0.0, tilt=(0.0, 0.0)):
        m = Matrix.Translation(loc) @ Matrix.Rotation(turn, 4, 'Z') @ Matrix.Rotation(tilt[0], 4, 'X') @ Matrix.Rotation(tilt[1], 4, 'Y')
        bm.transform(m)
        return bm
    if kind == 0:       # one big block with a smaller one leaning on it
        c = [rock_block(rng, (1.0, 0.95, 0.80), 15, 9), shift(rock_block(rng, (0.50, 0.46, 0.42), 11, 4), (0.66, -0.50, -0.30), 0.7, (0.2, 0.3))]
    elif kind == 1:     # layered slab: three beds, each set back a little
        n = Vector((0.16, -0.10, 1.0)).normalized()
        top, low = rock_split(rng, rock_block(rng, (1.16, 1.0, 0.70), 14, 9), n, 0.10, 0.012)
        mid, bot = rock_split(rng, low, n, -0.22, 0.012)
        c = [shift(top, (-0.05, 0.05, 0.0), 0.10), shift(mid, (0.05, -0.02, 0.0), -0.05), shift(bot, (-0.02, 0.0, 0.0), 0.03)]
    elif kind == 2:     # tall, split from top to bottom
        n = Vector((0.92, 0.35, 0.18)).normalized()
        a, b = rock_split(rng, rock_block(rng, (0.96, 0.96, 0.92), 15, 9), n, 0.16, 0.022)
        c = [shift(a, (0.03, 0.0, -0.05), 0.05, (0.0, 0.07)), shift(b, (-0.02, 0.0, 0.0), 0.0, (0.0, -0.02))]
    else:               # tumbled pile of three
        c = [rock_block(rng, (0.82, 0.86, 0.74), 14, 8), shift(rock_block(rng, (0.58, 0.60, 0.50), 12, 5), (0.68, 0.22, -0.22), 1.1, (0.2, -0.2)),
             shift(rock_block(rng, (0.46, 0.50, 0.40), 11, 4), (-0.50, -0.58, -0.32), 2.0, (-0.25, 0.1))]
    return rock_finish(rng, c, name, mats, 0.055)


# ---------------------------------------------------------------------------------------------------------------
# Lily pads
# ---------------------------------------------------------------------------------------------------------------

def lily_pad(rng, name, mats, flower=False):
    """A small raft of notched leaves with curled rims, about 1 m radius in all. Material 0 leaf, 1 petals, 2 heart."""
    B = Builder()

    def pad(cx, cy, r, z, turn, tilt):
        n = 24
        gap = 0.26
        rows = [(0.0, 0.0), (0.45, 0.004), (0.86, 0.016), (1.0, 0.062)]
        m = Matrix.Translation((cx, cy, z)) @ Matrix.Rotation(turn, 4, 'Z') @ Matrix.Rotation(tilt, 4, 'X')
        ph = rng.uniform(0, TWO_PI)
        grid = []
        for f, dz in rows:
            row = []
            for k in range(n + 1):
                a = gap * 0.5 + (TWO_PI - gap) * k / n
                notch = 1.0 - 0.12 * (math.exp(-k / 0.9) + math.exp(-(n - k) / 0.9))
                rr = r * f * notch * (1.0 + 0.035 * math.sin(3 * a + ph))
                ridge = 0.006 * (1 if k % 2 else -1) * (1.0 if f < 0.9 else 1.4)
                wave = 0.02 * math.sin(2 * a + ph) if f > 0.9 else 0.0
                row.append(Vector((math.cos(a) * rr, math.sin(a) * rr, (dz + ridge + wave) * min(1.0, r * 1.6))))
            grid.append(row)
        hub = B.vert(m @ Vector((0, 0, -0.01)))
        ids = [None] + [[B.vert(m @ q) for q in row] for row in grid[1:]]

        def uv(q):
            return (q.x + cx, q.y + cy)
        for k in range(n):
            B.face((hub, ids[1][k], ids[1][k + 1]), ((cx, cy), uv(grid[1][k]), uv(grid[1][k + 1])),
                   ((0, 0.72, 0.2, 1), (0, 0.92, 0.5, 1), (0, 0.92, 0.5, 1)), 0)
            for i in (1, 2):
                g0, g1 = (0.92, 1.0) if i == 1 else (1.0, 0.86)
                B.face((ids[i][k], ids[i + 1][k], ids[i + 1][k + 1], ids[i][k + 1]),
                       (uv(grid[i][k]), uv(grid[i + 1][k]), uv(grid[i + 1][k + 1]), uv(grid[i][k + 1])),
                       ((0, g0, 0.5, 1), (0, g1, 0.5, 1), (0, g1, 0.5, 1), (0, g0, 0.5, 1)), 0)

    pad(-0.18, 0.12, 0.64, 0.016, rng.uniform(0, 6), 0.02)
    pad(0.56, -0.18, 0.42, 0.036, rng.uniform(0, 6), -0.03)
    pad(0.02, -0.68, 0.34, 0.012, rng.uniform(0, 6), 0.03)
    if not flower:
        pad(0.42, 0.62, 0.27, 0.010, rng.uniform(0, 6), 0.03)
    else:
        c = Vector((0.50, 0.40, 0.02))
        for ring, (cnt, l, w, open_, lift) in enumerate(((9, 0.34, 0.21, 16.0, 0.00), (8, 0.30, 0.19, 40.0, 0.02), (6, 0.23, 0.15, 62.0, 0.03))):
            for i in range(cnt):
                a = TWO_PI * (i + 0.5 * ring) / cnt + rng.uniform(-0.06, 0.06)
                o = Vector((math.cos(a), math.sin(a), 0))
                s = Vector((-o.y, o.x, 0))
                el = math.radians(open_ + rng.uniform(-5, 5))
                rows = []
                for f, wf in ((0.0, 0.35), (0.55, 1.0), (1.0, 0.0)):
                    e2 = el + 0.45 * f                  # petals cup upwards
                    p = c + Vector((0, 0, lift)) + o * 0.03 + (o * math.cos(e2) + Vector((0, 0, math.sin(e2)))) * (l * f)
                    up = -o * math.sin(e2) + Vector((0, 0, math.cos(e2)))
                    if wf > 0:
                        rows.append([p - s * (w * wf * 0.5) + up * 0.02 * wf, p, p + s * (w * wf * 0.5) + up * 0.02 * wf])
                    else:
                        rows.append([p])
                ids = [[B.vert(q) for q in row] for row in rows]
                cols = ((0, 0.55, 0.5, 1), (0, 0.9, 0.5, 1), (0, 1.0, 0.5, 1))
                for j in range(2):
                    B.face((ids[0][j], ids[0][j + 1], ids[1][j + 1], ids[1][j]), ((j * .5, 0), (j * .5 + .5, 0), (j * .5 + .5, .55), (j * .5, .55)),
                           (cols[0], cols[0], cols[1], cols[1]), 1)
                    B.face((ids[1][j], ids[1][j + 1], ids[2][0]), ((j * .5, .55), (j * .5 + .5, .55), (.5, 1)), (cols[1], cols[1], cols[2]), 1)
        tube(B, [c + Vector((0, 0, 0.03)), c + Vector((0, 0, 0.09)), c + Vector((0, 0, 0.125))], [0.045, 0.06, 0.035], 8, 2)
    me = B.mesh(name, mats)
    print("  %-14s tris %5d" % (name, B.tris()))
    return me


# ---------------------------------------------------------------------------------------------------------------
# Terrain
# ---------------------------------------------------------------------------------------------------------------

def terrain(M, terrain_h, weights):
    """The island ground: rings that split as they widen, about 0.5 m cells along the road and 1 m elsewhere.
    Heights are terrain_h plus at most 0.1 m of small-scale relief."""
    def span(a, b, step):
        n = max(1, int(round((b - a) / step)))
        return [a + (b - a) * i / n for i in range(n)]
    bands = [(80, [2.0, 5.0, 8.0, 11.0]), (160, span(13.5, 20.0, 0.9)), (320, span(20.0, 34.0, 0.55) + span(34.0, 58.0, 1.0)),
             (640, span(58.0, 146.0, 1.2) + span(146.0, 160.0, 0.75) + span(160.0, 164.0, 1.0) + [164.0, 167.0, 170.0])]
    xs, ys, rows, start = [0.0], [0.0], [], 1
    for n, radii in bands:
        for r in radii:
            a = np.arange(n) * TWO_PI / n
            xs.extend((r * np.cos(a)).tolist())
            ys.extend((r * np.sin(a)).tolist())
            rows.append((n, start))
            start += n
    X, Y = np.array(xs), np.array(ys)
    H = np.array([terrain_h(x, y) for x, y in zip(xs, ys)])
    R = np.hypot(X, Y)
    # Small relief: lumps on open ground, calm on the road and under the sea.
    lump = 0.085 * np_fbm(X, Y, 1 / 5.5, 2, 301) + 0.030 * np_noise(X, Y, 1 / 2.3, 305)
    land = np_sstep(31.0, 35.0, R) * np_sstep(160.0, 152.0, R)
    camber = 0.06 * (1.0 - ((R - 26.8) / 3.6) ** 2) * (np.abs(R - 26.8) < 3.6)
    road = 0.02 * np_noise(X, Y, 1 / 1.3, 307) * np_sstep(22.5, 24.0, R) * np_sstep(32.0, 30.0, R)
    Z = H + np.clip(lump * land, -0.1, 0.1) + camber + road
    f = []
    n0, s0 = rows[0]
    for j in range(n0):
        f.append((0, s0 + j, s0 + (j + 1) % n0))
    for (na, sa), (nb, sb) in zip(rows[:-1], rows[1:]):
        if na == nb:
            for j in range(na):
                k = (j + 1) % na
                f.append((sa + j, sb + j, sb + k, sa + k))
        else:                                           # twice as many columns outside: three triangles per cell
            for j in range(na):
                k = (j + 1) % na
                f.append((sa + j, sb + 2 * j, sb + 2 * j + 1))
                f.append((sa + j, sb + 2 * j + 1, sa + k))
                f.append((sa + k, sb + 2 * j + 1, sb + (2 * j + 2) % nb))
    me = bpy.data.meshes.new("Island Terrain")
    me.from_pydata(np.stack([X, Y, Z], 1).tolist(), [], f)
    me.materials.append(M("Island Terrain Surface", (0.38, 0.45, 0.22)))
    me.polygons.foreach_set("use_smooth", [True] * len(f))
    li = np.empty(len(me.loops), np.int32)
    me.loops.foreach_get("vertex_index", li)
    _finish_layers(me, np.stack([-X[li], -Y[li]], 1).astype(np.float32))    # UV0 = Unity world (x, z) in metres
    me.update()
    me[TAG] = True
    print("  Island Terrain tris", sum(len(q) - 2 for q in f), "verts", len(X), "max offset %.3f" % np.abs(Z - H).max())
    return me


# ---------------------------------------------------------------------------------------------------------------

def build(M):
    """All nature models. M = make_mat(name, rgb, rough) from make_map.py."""
    print("pg_nature: building")
    bark, pine_bark = M("Tree Bark", (0.20, 0.12, 0.07), 0.9), M("Pine Bark", (0.15, 0.09, 0.06), 0.9)
    leaves = [M("Leaves Green", (0.13, 0.42, 0.10)), M("Leaves Light Green", (0.24, 0.52, 0.12)),
              M("Leaves Deep Green", (0.08, 0.31, 0.11)), M("Leaves Olive", (0.30, 0.46, 0.10))]
    needles = [M("Pine Needles", (0.04, 0.22, 0.11)), M("Pine Needles Blue", (0.06, 0.26, 0.19))]
    dead_wood = M("Dead Wood", (0.30, 0.27, 0.24), 0.9)
    rock = M("Boulder", (0.42, 0.41, 0.40))
    pad = [M("Lily Pad", (0.25, 0.60, 0.20)), M("Lily Flower", (0.95, 0.72, 0.82)), M("Lily Flower Heart", (0.98, 0.78, 0.15))]

    kit = {"Tree": [], "Pine": [], "Dead Tree": [], "Boulder": [], "Lily Pad": []}
    for i, (spec, mat) in enumerate(zip(TREES, (0, 1, 2, 3, 0))):
        kit["Tree"].append(tree(random.Random(900 + i), spec, "Map Tree", [bark, leaves[mat]]))
    for i, (h, sp, tiers, bare, lean, sides) in enumerate(((11.5, 2.55, 6, 0.17, 0.4, 7), (9.6, 2.35, 5, 0.18, 0.9, 7),
                                                          (13.0, 2.45, 7, 0.18, 0.6, 7), (10.4, 2.70, 5, 0.19, 0.3, 8))):
        kit["Pine"].append(pine(random.Random(930 + i), h, sp, "Map Pine", [pine_bark, needles[i % 2]], tiers, bare, lean, sides))
    for i, (h, r, bend, arms) in enumerate(((6.4, 0.33, 1.0, 5), (5.2, 0.36, 1.5, 4), (7.2, 0.31, 0.8, 6))):
        kit["Dead Tree"].append(dead_tree(random.Random(950 + i), h, r, "Dead Tree", [dead_wood], bend, arms))
    for i in range(4):
        kit["Boulder"].append(boulder(i, random.Random(970 + i), "Boulder", [rock]))
    kit["Lily Pad"].append(lily_pad(random.Random(990), "Lily Pad", pad[:1]))
    kit["Lily Pad"].append(lily_pad(random.Random(991), "Lily Pad", pad, True))
    return kit
