"""Builds Roblox/PotionGiant.rbxlx (open it in Roblox Studio) from data/layout.json and the Lua files in src/.
Run: python Roblox/build_place.py          No uploads needed: everything is native parts, terrain and scripts.
Geometry is written in Blender metres (z up, the giant faces -y) and converted: Roblox = (x, z, -y) * 3 studs."""
import base64, json, math, os, random
import numpy as np
from xml.sax.saxutils import escape

HERE = os.path.dirname(os.path.abspath(__file__))
D = json.load(open(os.path.join(HERE, 'data', 'layout.json')))
S = 3.0
C = np.array([[1, 0, 0], [0, 0, 1], [0, -1, 0]], float)                 # Blender axes -> Roblox axes
CYL = np.array([[0, -1, 0], [1, 0, 0], [0, 0, 1]], float)               # Roblox cylinders lie along X: stand them up
MAT = dict(Plastic=256, SmoothPlastic=272, Neon=288, Wood=512, WoodPlanks=528, Marble=784, Basalt=788, Slate=800, CrackedLava=804, Concrete=816,
           Limestone=820, Granite=832, Pavement=836, Brick=848, Pebble=864, Cobblestone=880, Rock=896, Sandstone=912, Metal=1088, Grass=1280,
           LeafyGrass=1284, Sand=1296, Fabric=1312, Snow=1328, Mud=1344, Ground=1360, Ice=1536, Glass=1568, ClayRoofTiles=2307,
           RoofShingles=2308, Leather=2309, Plaster=2310)
I3 = np.eye(3)
ref = [0]


def rot(axis, deg):
    a = math.radians(deg)
    c, s = math.cos(a), math.sin(a)
    return np.array({'X': [[1, 0, 0], [0, c, -s], [0, s, c]], 'Y': [[c, 0, s], [0, 1, 0], [-s, 0, c]], 'Z': [[c, -s, 0], [s, c, 0], [0, 0, 1]]}[axis], float)


def along(d):
    """Rotation whose local z points along d."""
    z = np.array(d, float)
    z /= np.linalg.norm(z)
    x = np.cross([0, 1, 0] if abs(z[1]) < .9 else [1, 0, 0], z)
    x /= np.linalg.norm(x)
    return np.stack([x, np.cross(z, x), z], 1)


def rgb(c, k=1.0):
    return tuple(max(0, min(255, int(round(v * 255 * k)))) for v in c)


# ---------------------------------------------------------------- xml
def item(cls, name, props='', kids='', tags=None):
    ref[0] += 1
    t = '<BinaryString name="Tags">%s</BinaryString>' % base64.b64encode('\0'.join(tags).encode()).decode() if tags else ''
    return '<Item class="%s" referent="R%d"><Properties><string name="Name">%s</string>%s%s</Properties>%s</Item>\n' % (cls, ref[0], escape(name), t, props, kids)


def cf(p, R, name='CFrame'):
    return '<CoordinateFrame name="%s"><X>%.4f</X><Y>%.4f</Y><Z>%.4f</Z>%s</CoordinateFrame>' % (
        (name,) + tuple(p) + (''.join('<R%d%d>%.6f</R%d%d>' % (i, j, R[i][j], i, j) for i in range(3) for j in range(3)),))


def flag(n, v):
    return '<bool name="%s">%s</bool>' % (n, 'true' if v else 'false')


class G:
    """Collects the parts of one model. o, R, s: where the model stands (Blender metres)."""
    count = 0
    shade = 16          # square studs a part must show to throw a shadow

    def __init__(self, o=(0, 0, 0), R=I3, s=1.0):
        self.o, self.R, self.s, self.x = np.array(o, float), R, s, []

    def part(self, shape, c, R, size, col, mat, name='Part', collide=True, t=0.0, shadow=True, refl=0.0, mesh=None):
        G.count += 1
        p = C @ (self.o + self.R @ (np.array(c, float) * self.s)) * S
        RR = C @ self.R @ R @ C.T
        sx, sy, sz = [max(0.05, v * self.s * S) for v in size]
        dim, cls, sh = (sx, sz, sy), 'Part', 1
        if shape == 'cyl':
            RR, dim, sh = RR @ CYL, (sz, sx, sy), 2
        elif shape == 'ball':
            sh = 0
        elif shape == 'wedge':
            cls, sh = 'WedgePart', None
        r, g, bl = col
        big = sorted(dim, reverse=True)
        shadow = shadow and t < .3 and big[0] * big[1] >= self.shade        # a small thing's shadow costs as much as a house's
        pr = (flag('Anchored', True) + flag('CanCollide', collide) + (flag('CastShadow', False) if not shadow else '') +
              flag('CanTouch', False) + (flag('CanQuery', False) if not collide else '') +
              ('<float name="Transparency">%g</float>' % t if t else '') + ('<float name="Reflectance">%g</float>' % refl if refl else '') +
              '<Color3uint8 name="Color3uint8">%d</Color3uint8><token name="Material">%d</token>' % (0xFF000000 | r << 16 | g << 8 | bl, MAT[mat]) +
              ('<token name="shape">%d</token>' % sh if sh is not None else '') +
              '<token name="TopSurface">0</token><token name="BottomSurface">0</token>' +
              '<Vector3 name="size"><X>%.4f</X><Y>%.4f</Y><Z>%.4f</Z></Vector3>' % dim + cf(p, RR))
        kids = item('SpecialMesh', 'Mesh', '<token name="MeshType">3</token>') if mesh == 'ell' else ''
        self.x.append(item(cls, name, pr, kids))

    def box(self, c, size, col, mat, R=I3, **k):
        self.part('box', c, R, size, col, mat, **k)

    def cyl(self, c, r, h, col, mat, R=I3, **k):
        self.part('cyl', c, R, (2 * r, 2 * r, h), col, mat, **k)

    def ball(self, c, r, col, mat, **k):
        self.part('ball', c, I3, (2 * r,) * 3, col, mat, **k)

    def ell(self, c, size, col, mat, R=I3, **k):
        self.part('box', c, R, size, col, mat, mesh='ell', **k)

    def rod(self, a, b, r, col, mat, over=0.0, **k):
        a, b = np.array(a, float), np.array(b, float)
        d = b - a
        self.cyl((a + b) / 2, r, np.linalg.norm(d) + over, col, mat, R=along(d), **k)

    def cone(self, c, r1, r2, h, col, mat, n=8, R=I3, **k):
        for i in range(n):
            u = (i + .5) / n
            self.cyl(np.array(c, float) + R @ np.array([0, 0, (u - .5) * h]), r1 + (r2 - r1) * u, h / n * 1.02, col, mat, R=R, **k)

    def gable(self, c, width, height, thick, col, mat, **k):
        """Triangle wall in the y-z plane, thickness along x: two wedges, tall sides meeting in the middle.
        Roblox wedges are tall at local +Z (Blender local -y) and slope down towards -Z."""
        for s in (-1, 1):
            self.part('wedge', (c[0], c[1] + s * width / 4, c[2] + height / 2), rot('Z', 180 if s < 0 else 0), (thick, width / 2, height), col, mat, **k)

    def rec(self, shape, looks):
        """A recorded generator shape; looks[mi] = (colour, material[, options])."""
        for q in shape:
            look = looks[q['mi']]
            col, mat, kw = look[0], look[1], (look[2] if len(look) > 2 else {})
            R = np.array(q['r']).reshape(3, 3)
            if q['t'] == 'box':
                self.box(q['c'], q['size'], col, mat, R=R, **kw)
            elif q['r1'] == q['r2']:
                self.cyl(q['c'], q['r1'], q['h'], col, mat, R=R, **kw)
            else:
                self.cone(q['c'], q['r1'], q['r2'], q['h'], col, mat, 3, R=R, **kw)

    def model(self, name, tags=None):
        return item('Model', name, '', ''.join(self.x), tags)


# ---------------------------------------------------------------- models
rng = random.Random(5)
WOOD, DARKWOOD, STONE = rgb((.46, .32, .19)), rgb((.27, .17, .10)), rgb((.60, .58, .54))
GOLD = rgb((.90, .66, .16))
NC = dict(collide=False)


def house(g):
    wall = rgb(rng.choice([(.90, .84, .70), (.86, .78, .62), (.92, .88, .80), (.80, .74, .64)]))
    roof = rgb(rng.choice([(.62, .25, .16), (.55, .21, .14), (.68, .33, .18), (.45, .22, .18)]))

    def w(c, s):
        g.box(c, s, wall, 'Plaster')

    def b(c, s, R=I3):
        g.box(c, s, DARKWOOD, 'Wood', R=R, shadow=False, **NC)        # flat on the wall: the wall's shadow covers it
    w((0, 2.85, 2.25), (7, .3, 4.5))
    w((-3.35, 0, 2.25), (.3, 5.4, 4.5))
    w((3.35, 0, 2.25), (.3, 5.4, 4.5))
    w((-2.15, -2.85, 2.25), (2.7, .3, 4.5))
    w((2.15, -2.85, 2.25), (2.7, .3, 4.5))
    w((0, -2.85, 3.5), (1.6, .3, 2))
    g.box((0, 0, 4.4), (7, 6, .2), WOOD, 'WoodPlanks', shadow=False)
    for x, y, sx, sy in ((0, 2.95, 7.2, .35), (-3.45, 0, .35, 6), (3.45, 0, .35, 6), (-2.2, -2.95, 2.75, .35), (2.2, -2.95, 2.75, .35)):
        g.box((x, y, .1), (sx, sy, 1.2), STONE, 'Cobblestone', shadow=False)
    for x in (-3.45, 3.45):
        for y in (-2.95, 2.95):
            b((x, y, 2.3), (.38, .38, 4.6))
        b((x, 0, 4.45), (.36, 6.1, .34))
        b((x, 0, 2.5), (.34, .24, 4.1))
        b((x, 1.6, 1.75), (.3, .22, 3.6), rot('X', 40))
        b((x, -1.6, 1.75), (.3, .22, 3.6), rot('X', -40))
    for y in (-2.97, 2.97):
        b((0, y, 4.45), (7.2, .36, .34))
    for x in (-.95, .95):
        b((x, -2.98, 1.3), (.28, .4, 2.6))
    b((0, -2.98, 2.65), (2.2, .4, .28))
    b((0, 2.97, 2.3), (.26, .34, 4.2))
    glow = rgb((1, .86, .50))

    def window(c):
        g.box(c, (1.35, .42, 1.45), DARKWOOD, 'Wood', shadow=False, **NC)
        g.box(c, (1.08, .48, 1.18), glow, 'Neon', collide=False, t=.12, shadow=False)
        g.box(c, (.1, .54, 1.2), DARKWOOD, 'Wood', **NC)
        g.box(c, (1.1, .54, .1), DARKWOOD, 'Wood', **NC)
    for x in (-2.2, 2.2):
        window((x, -2.9, 2.5))
        g.box((x, -3.2, 1.6), (1.4, .42, .34), DARKWOOD, 'WoodPlanks', **NC)
        g.box((x, -3.2, 1.86), (1.3, .36, .26), rgb(rng.choice([(.85, .30, .38), (.95, .75, .25), (.62, .40, .85), (.35, .62, .25)])), 'LeafyGrass', **NC)
    window((-1.8, 2.9, 2.5))
    window((1.8, 2.9, 2.5))
    h, half, over = 3.3, 3.0, .7
    ang = math.degrees(math.atan2(h, half))
    length = math.hypot(half + over, h * (half + over) / half)
    for s in (-1, 1):
        mid = (half + over) / 2
        g.box((0, s * mid, 4.55 + h - h / half * mid + .16), (8.3, length + .2, .28), roof, 'ClayRoofTiles', R=rot('X', -s * ang))
    g.box((0, 0, 4.55 + h + .3), (8.4, .5, .3), rgb((.40, .16, .11)), 'ClayRoofTiles', shadow=False)
    for x in (-3.35, 3.35):
        g.gable((x, 0, 4.5), 6, h, .28, wall, 'Plaster')
        b((x, 0, 6), (.34, .24, 2.9))
    g.box((2, 1.3, 6.9), (.95, .95, 4.4), STONE, 'Brick')
    g.box((2, 1.3, 9.1), (1.2, 1.2, .3), STONE, 'Slate')
    g.box((-1.0, -3.75, 1.28), (.14, 1.5, 2.45), rgb((.18, .36, .34)), 'WoodPlanks', **NC)      # the door, standing open
    g.box((0, -3.6, -.05), (2.2, 1.3, .5), STONE, 'Slate')


def tower(g):
    g.box((0, 0, 8.6), (6, 6, 19), rgb((.72, .66, .55)), 'Brick')
    g.box((0, 0, .6), (6.8, 6.8, 2.2), STONE, 'Cobblestone')
    for x in (-2.95, 2.95):
        for y in (-2.95, 2.95):
            g.box((x, y, 9.4), (.7, .7, 17.4), STONE, 'Slate')
    for z in (6.2, 11.8, 18.2):
        g.box((0, 0, z), (6.8, 6.8, .5), DARKWOOD, 'Wood')
    ink = (20, 20, 25)
    for k in range(4):
        R = rot('Z', 90 * k)
        F = R @ rot('X', 90)

        def P(*c):
            return R @ np.array(c, float)
        g.cyl(P(0, -3.15, 15), 2.15, .3, GOLD, 'Metal', R=F, **NC)
        g.cyl(P(0, -3.25, 15), 1.85, .3, rgb((.96, .95, .88)), 'SmoothPlastic', R=F, **NC)
        g.box(P(0, -3.46, 15.6), (.2, .1, 1.4), ink, 'SmoothPlastic', R=R, **NC)
        g.box(P(.45, -3.46, 15), (1.0, .1, .22), ink, 'SmoothPlastic', R=R, **NC)
        g.box(P(0, -3.05, 9), (1.0, .2, 2.2), rgb((1, .86, .5)), 'Neon', R=R, collide=False, t=.15)
    for i in range(12):
        g.box((0, 0, 18.7 + i * .55), (8.2 - i * .66, 8.2 - i * .66, .58), rgb((.55, .21, .14)), 'ClayRoofTiles')
    g.rod((0, 0, 25), (0, 0, 28), .12, GOLD, 'Metal')
    g.ball((0, 0, 28), .45, GOLD, 'Metal')
    g.box((0, -3.5, 1.6), (1.9, .3, 3.0), DARKWOOD, 'WoodPlanks')


def leafy(g):
    h = rng.uniform(3.6, 4.8)
    top = (rng.uniform(-.5, .5), rng.uniform(-.5, .5), h)
    bark = rgb((.36, .25, .16), rng.uniform(.85, 1.15))
    g.rod((0, 0, -.5), top, .42, bark, 'Wood')
    g.cyl((0, 0, 0), .62, .9, bark, 'Wood')
    base = rng.choice([(.25, .50, .16), (.33, .56, .17), (.20, .43, .17), (.42, .55, .16)])
    n = rng.randint(4, 5)
    for i in range(n):
        a = i / n * 2 * math.pi + rng.uniform(-.3, .3)
        d, z, r = rng.uniform(1.3, 1.9), h + rng.uniform(.1, 1.0), rng.uniform(1.5, 2.0)
        x, y = math.cos(a), math.sin(a)
        g.rod(top, (top[0] + x * d * .8, top[1] + y * d * .8, z), .17, bark, 'Wood', **NC)
        g.ell((top[0] + x * d, top[1] + y * d, z + .3), (2 * r, 2 * r, 1.7 * r), rgb(base, rng.uniform(.86, 1.1)), 'LeafyGrass', R=rot('Z', rng.uniform(0, 90)), name='Leaf', shadow=i % 2 == 0, **NC)
    g.ell((top[0], top[1], h + 1.7), (4.2, 4.2, 3.4), rgb(base, 1.14), 'LeafyGrass', name='Leaf', **NC)


def pine(g):
    h = rng.uniform(8.5, 12)
    col = rng.choice([(.12, .34, .19), (.15, .38, .22), (.10, .30, .20)])
    g.rod((0, 0, -.5), (0, 0, h * .85), .30, rgb((.30, .20, .13)), 'Wood')
    n = 6
    for i in range(n):
        u = i / n
        z, r, t = h * (.17 + .80 * u), 2.7 * (1 - u) ** .9 + .35, h * .80 / n
        for j, (k, q) in enumerate(((1.0, .0), (.68, .36), (.38, .70))):
            g.cyl((0, 0, z + t * (q + .2)), r * k, t * .42, rgb(col, .86 + .12 * j + .1 * u), 'LeafyGrass',
                  R=rot('X', rng.uniform(-3, 3)) @ rot('Y', rng.uniform(-3, 3)), name='Leaf', shadow=j == 0, **NC)       # the widest disc's shadow hides the others
    g.cyl((0, 0, h * 1.02), .16, h * .1, rgb(col, 1.1), 'LeafyGrass', name='Leaf', **NC)


def deadtree(g):
    b = rgb((.42, .38, .33))
    top = (rng.uniform(-.6, .6), rng.uniform(-.6, .6), 3.6)
    g.rod((0, 0, -.5), top, .34, b, 'Wood')
    for i in range(4):
        a = i * 1.6 + rng.uniform(-.4, .4)
        e = (top[0] + math.cos(a) * 1.5, top[1] + math.sin(a) * 1.5, 4.3 + rng.uniform(0, 1.2))
        g.rod(top, e, .17, b, 'Wood', **NC)
        g.rod(e, (e[0] + math.cos(a + .6) * .9, e[1] + math.sin(a + .6) * .9, e[2] + rng.uniform(.3, 1.1)), .09, b, 'Wood', **NC)


def boulder(g):
    c = rgb((.47, .46, .44), rng.uniform(.85, 1.1))
    for k in (1.35, 1.15, 1.05):
        g.box((rng.uniform(-.15, .15), rng.uniform(-.15, .15), rng.uniform(-.05, .15)), (k * 1.15, k, k * .9), c, 'Rock',
              R=rot('Z', rng.uniform(0, 90)) @ rot('X', rng.uniform(10, 80)) @ rot('Y', rng.uniform(10, 80)))


def bottle(g, c, r, col):
    c = np.array(c, float)
    g.ball(c, r, col, 'Glass', name='Glass', t=.18, refl=.12, **NC)
    g.ball(c, r * .84, col, 'Neon', name='Liquid', t=.25, shadow=False, **NC)
    g.cyl(c + [0, 0, r * 1.2], r * .33, r * .9, col, 'Glass', name='Glass', t=.18, **NC)
    g.cyl(c + [0, 0, r * 1.6], r * .42, r * .16, GOLD, 'Metal', **NC)
    g.cyl(c + [0, 0, r * 1.8], r * .31, r * .5, rgb((.55, .38, .20)), 'Wood', **NC)


SKIN, SKIN2, SKIN3 = rgb((.43, .60, .34)), rgb((.49, .65, .37)), rgb((.22, .32, .17))
ROBE, ROBE2, HAT, HAT2 = rgb((.40, .20, .62)), rgb((.33, .15, .53)), rgb((.25, .11, .42)), rgb((.29, .13, .47))
BEARD, BELT = (.93, .92, .88), rgb((.36, .22, .12))


def sleeve(g, pts, radii):
    for i in range(len(pts) - 1):
        a, b = np.array(pts[i], float), np.array(pts[i + 1], float)
        for j in range(3):
            u0, u1 = j / 3, (j + 1) / 3
            g.rod(a + (b - a) * u0, a + (b - a) * u1, radii[i] + (radii[i + 1] - radii[i]) * (u0 + u1) / 2 + (.12 if j % 2 else 0),
                  (ROBE, ROBE2)[(i * 3 + j) % 2], 'Fabric', over=.5, **NC)
        g.ball(b, radii[i + 1] * 1.03, ROBE, 'Fabric', **NC)
    e = np.array(pts[-1], float)
    d = e - np.array(pts[-2], float)
    d /= np.linalg.norm(d)
    g.cyl(e + d * .4, radii[-1] * 1.32, 1.1, GOLD, 'Metal', R=along(d), **NC)
    g.cyl(e + d * .75, radii[-1] * 1.16, .9, HAT, 'Fabric', R=along(d), **NC)
    return d


def fist(g, c, d, grip):
    """Palm at c, fingers curling around grip."""
    c, grip = np.array(c, float), np.array(grip, float)
    g.ell(c, (3.6, 3.6, 3.0), SKIN, 'SmoothPlastic', R=along(d), **NC)
    n = grip - c
    n /= np.linalg.norm(n)
    R = along(n)
    for deg in (-60, -15, 30, 75, 190):
        a = math.radians(deg)
        o = R @ np.array([math.cos(a), math.sin(a), 0])
        p0, p1, p2 = c + o * 1.5 + n * .5, c + o * 2.35 + n * 2.0, c + o * 1.9 + n * 3.4
        g.rod(p0, p1, .58, SKIN, 'SmoothPlastic', over=.5, **NC)
        g.ball(p1, .62, SKIN, 'SmoothPlastic', **NC)
        g.rod(p1, p2, .5, SKIN, 'SmoothPlastic', over=.4, **NC)
        g.ball(p2, .52, SKIN, 'SmoothPlastic', **NC)


def giant():
    g = G()
    g.shade = 90        # he moves all the time: only his big shapes throw a shadow
    for k in range(22):                                                                  # robe pleats around a solid core
        a = 2 * math.pi * k / 22
        c, s = math.cos(a), math.sin(a)
        g.rod((9.7 * c, 9.7 * s, 1), (5.0 * c, 5.0 * s, 27.5), 1.75, (ROBE, ROBE2)[k % 2], 'Fabric', **NC)
    g.cone((0, 0, 14.5), 10.2, 5.6, 27, ROBE2, 'Fabric', 9)
    for z, r, h in ((4.1, 11.5, 1.2), (5.6, 11.15, .35), (14.2, 9.7, .3), (11.8, 9.95, .3)):
        g.cyl((0, 0, z), r, h, GOLD, 'Metal', **NC)
    g.cyl((0, 0, 13), 9.75, 2.1, BELT, 'Leather', **NC)
    g.box((0, -9.8, 13), (3.4, .9, 3.2), GOLD, 'Metal', **NC)
    g.box((0, -10.1, 13), (2.0, .7, 1.8), BELT, 'Leather', **NC)
    g.box((0, -10.9, 8.0), (2.6, .5, 7.5), rgb((.62, .16, .16)), 'Fabric', R=rot('X', -9.5), **NC)
    g.ell((0, 0, 26.6), (15.6, 13.2, 8.4), ROBE, 'Fabric', **NC)
    for k in range(18):                                                                  # shoulder cape with a gold fringe
        a = 2 * math.pi * k / 18
        c, s = math.cos(a), math.sin(a)
        g.rod((4.2 * c, 4.0 * s, 30.2), (8.0 * c, 7.1 * s, 24.2), 1.35, (HAT, ROBE2)[k % 2], 'Fabric', **NC)
        g.ball((8.1 * c, 7.2 * s, 23.6), .85, GOLD, 'Metal', **NC)
    g.cyl((0, -.2, 30.3), 4.6, 1.1, GOLD, 'Metal', **NC)
    # ---- face (towards -y)
    skin = 'SmoothPlastic'
    white = rgb(BEARD)
    g.ell((0, -.4, 33.4), (9.4, 8.8, 9.4), SKIN, skin, **NC)
    g.ell((0, -2.4, 31.2), (7.6, 5.6, 5.0), SKIN, skin, **NC)
    for s in (-1, 1):
        g.ell((s * 2.5, -3.9, 32.4), (2.7, 2.2, 2.3), SKIN2, skin, **NC)
        g.ell((s * 1.8, -4.1, 34.7), (2.5, 1.6, 2.2), SKIN3, skin, **NC)
        g.ball((s * 1.8, -4.45, 34.65), .86, rgb((1, .84, .22)), 'Neon', name='Eye', **NC)
        g.ball((s * 1.68, -5.18, 34.6), .34, (15, 10, 15), skin, **NC)
        g.ell((s * 1.95, -5.0, 36.0), (3.2, 1.2, .95), white, 'Fabric', R=rot('Y', -s * 24), **NC)
        g.ell((s * 5.5, .2, 34.2), (4.2, 1.1, 2.2), SKIN, skin, R=rot('Y', -s * 28) @ rot('Z', s * 18), **NC)
        g.ell((s * 1.9, -5.5, 30.8), (4.2, 1.5, 1.5), white, 'Fabric', R=rot('Y', s * 24), **NC)
    g.ell((0, -6.1, 32.7), (2.0, 4.2, 2.3), SKIN2, skin, R=rot('X', 20), **NC)
    g.ball((.7, -7.4, 33.3), .3, SKIN3, skin, **NC)
    g.ell((0, -4.9, 29.9), (3.0, 1.0, 1.2), (30, 12, 18), skin, **NC)
    for x in (-.8, .7):
        g.box((x, -5.35, 30.2), (.55, .3, .6), rgb((.95, .92, .75)), skin, **NC)
    for lay in range(2):                                                                 # the beard, two layers of locks
        for i in range(-4, 5):
            # Each lock runs out over the cape first, then hangs down in front of the robe.
            length = (9.0 - abs(i) * 1.25) * (1 if lay == 0 else .7)
            k = .95 if lay == 0 else .72
            col = rgb(BEARD, .93 + .035 * ((i + lay) % 3))
            a = np.array([i * k * .85, -5.3 + abs(i) * .45 - lay * .5, 30.2])
            b = np.array([i * k * 1.12, -9.5 + abs(i) * .35 - lay * .6, 24.6])
            e = np.array([i * k * 1.0, -10.4 + abs(i) * .30 - lay * .5, 24.6 - length])
            for p, q in ((a, b), (b + (b - e) * .12, e)):
                g.ell((p + q) / 2, (1.75, 1.7, np.linalg.norm(q - p) * 1.22), col, 'Fabric', R=along(q - p), **NC)
    # ---- hat
    R = rot('X', -9)
    o = np.array([0, .3, 36.9])

    def P(v):
        return o + R @ np.array(v, float)
    g.cyl(P((0, 0, 0)), 8.6, .7, HAT, 'Fabric', R=R, **NC)
    g.cyl(P((0, 0, -.1)), 8.85, .4, GOLD, 'Metal', R=R, **NC)
    g.cyl(P((0, 0, 1.2)), 5.1, 1.7, GOLD, 'Metal', R=R, **NC)
    g.box(P((0, -5.0, 1.2)), (2.0, .6, 2.2), rgb((.70, .48, .10)), 'Metal', R=R, **NC)
    q = [(0, 0, .6), (0, .1, 3.2), (.1, .3, 5.6), (.4, .8, 7.9), (1.1, 1.6, 9.9), (2.3, 2.6, 11.4), (3.8, 3.6, 12.1), (5.3, 4.4, 11.8), (6.5, 5.0, 10.8)]
    rr = [4.95, 4.5, 3.95, 3.35, 2.75, 2.15, 1.6, 1.05, .55]
    for i in range(len(q) - 1):
        a, b = P(q[i]), P(q[i + 1])
        for j in range(2):
            g.rod(a + (b - a) * j / 2, a + (b - a) * (j + 1) / 2, rr[i] + (rr[i + 1] - rr[i]) * (j + .5) / 2, (HAT2, HAT)[(i + j) % 2], 'Fabric', over=.55, **NC)
    g.ball(P(q[-1]), .95, GOLD, 'Metal', **NC)
    # ---- resting arm with the blue bottle, belt potions
    d = sleeve(g, [(5.5, 0, 26.5), (11.0, -1, 22.5), (13.2, -5, 16.8), (12.6, -8.4, 14.2)], [3.1, 2.7, 2.3, 2.05])
    fist(g, (12.3, -10.2, 12.9), d, (12.3, -10.6, 8.6))
    bottle(g, (12.3, -10.6, 8.4), 2.4, rgb((.10, .35, .95)))
    for ang, col in ((-125, (.98, .82, .10)), (-110, (.20, .80, .15)), (-70, (.92, .95, 1)), (-55, (1, .5, .1))):
        a = math.radians(ang)
        bottle(g, (10.9 * math.cos(a), 10.9 * math.sin(a), 10.2), 1.25, rgb(col))
    body = ''.join(g.x)
    g = G()
    g.shade = 90        # he moves all the time: only his big shapes throw a shadow
    d = sleeve(g, [(-5.5, 0, 26.5), (-11.5, -1.5, 29.5), (-14.5, -3.5, 35.6), (-15, -4.5, 39.2)], [3.1, 2.7, 2.3, 2.05])
    fist(g, (-15, -4.8, 41.4), d, (-15, -5.2, 46))
    arm = ''.join(g.x)
    g = G()
    g.shade = 90        # he moves all the time: only his big shapes throw a shadow
    bottle(g, (-15, -5.2, 46), 3.2, rgb((.90, .10, .08)))
    return item('Model', 'Giant', '', item('Folder', 'Body', '', body) + item('Folder', 'Arm', '', arm) + item('Folder', 'Bottle', '', ''.join(g.x)))


# ---------------------------------------------------------------- island
SH = D['shapes']
RUIN = [(rgb((.66, .62, .53)), 'Limestone'), (rgb((.48, .50, .42)), 'Cobblestone')]
LOOK = [(STONE, 'Brick'), (WOOD, 'WoodPlanks'), (rgb((.95, .45, .08)), 'Fabric', NC)]
BUNKER = [(STONE, 'Cobblestone'), (rgb((.36, .37, .41)), 'Slate'), (rgb((1, .55, .12)), 'Neon', NC)]
CIRC = [(rgb((.70, .67, .60)), 'Cobblestone'), (STONE, 'Slate'), (rgb((1, .45, .08)), 'Neon', dict(name='Coals'))]
DECK = [(WOOD, 'WoodPlanks'), (DARKWOOD, 'Wood')]
regions = {k: [] for k in ('Village', 'Cliffs', 'Swamp', 'Ruins', 'Forest')}
CENTRE = dict(Village=90, Cliffs=18, Swamp=-54, Ruins=-126, Forest=162)


def region(x, y):
    th = math.degrees(math.atan2(y, x))
    return min(CENTRE, key=lambda k: abs((th - CENTRE[k] + 180) % 360 - 180))


refuges = []
for q in D['objects']:
    n, p = q['name'], q['p']
    s = q['s'][0]
    g, tags = G(p, rot('Z', math.degrees(q['a'])), s), []
    if n == 'House':
        house(g)
        tags = ['Burnable', 'Collapsible', 'Tall']
    elif n == 'Clock Tower':
        tower(g)
        tags = ['Collapsible', 'Tall']
    elif n in ('Tree', 'Pine', 'Dead Tree'):
        {'Tree': leafy, 'Pine': pine, 'Dead Tree': deadtree}[n](g)
        tags = ['Burnable', 'Tall', 'Tree']
    elif n == 'Boulder':
        boulder(g)
        tags = ['Boulder']
    elif n == 'Lily Pad':
        g.cyl((0, 0, 0), 1, .07, rgb((.30, .62, .22), rng.uniform(.85, 1.15)), 'SmoothPlastic', **NC)
    elif n == 'Boardwalk':
        g.rec(SH['boardwalk'], DECK)
        tags = ['Burnable']
    elif n == 'Ruin Tunnel':
        g.rec(SH['tunnel'], RUIN)
        tags = ['Collapsible']
    elif n == 'Ruin Arch':
        g.rec(SH['arch'], RUIN)
        tags = ['Collapsible', 'Tall']
    elif n == 'Ruin Wall':
        g.rec(SH['wall'], RUIN)
        tags = ['Collapsible']
    elif n == 'Ruin Pillar':
        h = q['d'][2] / s - 1.1
        g.box((0, 0, .3), (2.4, 2.4, .6), *RUIN[1])
        g.cyl((0, 0, .6 + h / 2), .85, h, *RUIN[0])
        g.box((0, 0, .85 + h), (2.2, 2.2, .5), *RUIN[1])
        tags = ['Collapsible', 'Tall']
    elif n == 'Lookout Tower':
        g.rec(SH['lookout'], LOOK)
        tags = ['Tall']
        refuges.append(('Lookout', p[0], p[1], p[2] + 14.7))
    elif n == 'Stone Shelter':
        g.rec(SH['shelter'], BUNKER)
        refuges.append(('Shelter', p[0], p[1], p[2]))
    elif n == 'Stone Circle':
        g.rec(SH['clearing'], CIRC)
        refuges.append(('Circle', p[0] + 3, p[1], p[2] + .1))
    else:
        continue
    regions[region(p[0], p[1])].append(g.model(n, tags))

H = D['heights']
N = len(H)


def height(x, y):
    fx, fy = min(max(x * S / 8 + 80, 0), N - 1.001), min(max(-y * S / 8 + 80, 0), N - 1.001)
    i, j = int(fx), int(fy)
    u, v = fx - i, fy - j
    return (H[j][i] * (1 - u) + H[j][i + 1] * u) * (1 - v) + (H[j + 1][i] * (1 - u) + H[j + 1][i + 1] * u) * v


for off, r in ((3, 104), (-5, 124), (12, 138)):
    a = math.radians(18 + off)
    x, y = r * math.cos(a), r * math.sin(a)
    refuges.append(('HighGround', x, y, height(x, y)))

AB = ''.join(chr(c) for c in range(35, 127) if chr(c) not in '\\]')          # 90 plain characters, safe inside [[ ]]
assert len(AB) == 90


def code(h):
    v = max(0, min(8099, int(round((h + 12) * S * 60))))
    return AB[v // 90] + AB[v % 90]


rows = ',\n'.join('[[' + ''.join(code(h) for h in r) + ']]' for r in H)
spots = '\n'.join('\t{kind = "%s", region = "%s", pos = Vector3.new(%.2f, %.2f, %.2f)},' % (k, region(x, y), x * S, z * S, -y * S) for k, x, y, z in refuges)
mapdata = ('-- Generated by build_place.py: ground heights (8-stud grid centred on the giant) and the refuges.\n'
           'local M = {N = %d, CELL = 8, HALF = %d, BASE = %g, STEP = 60}\nM.ALPHABET = [[%s]]\nM.Rows = {\n%s\n}\nM.Refuges = {\n%s\n}\nreturn M\n'
           % (N, (N - 1) // 2 * 8, 12 * S, AB, rows, spots))
open(os.path.join(HERE, 'src', 'shared', 'MapData.lua'), 'w', newline='\n').write(mapdata)

pool = G()
pool.cyl((0, 0, 2.9), 21.6, .4, rgb((.42, .08, .58)), 'Neon', name='PotionPool', t=.1, shadow=False, **NC)
island = item('Folder', 'Island', '', ''.join(item('Folder', k, '', ''.join(v)) for k, v in regions.items()))


# ---------------------------------------------------------------- scripts and services
def source(path):
    s = open(os.path.join(HERE, 'src', path), encoding='utf-8').read()
    assert ']]>' not in s, path
    return '<ProtectedString name="Source"><![CDATA[%s]]></ProtectedString>' % s


def modules(d):
    return ''.join(item('ModuleScript', f[:-4], source(d + '/' + f)) for f in sorted(os.listdir(os.path.join(HERE, 'src', d))) if f.endswith('.lua') and f != 'Main.lua')


def col3(n, c):
    return '<Color3 name="%s"><R>%g</R><G>%g</G><B>%g</B></Color3>' % ((n,) + c)


def num(n, v):
    return '<float name="%s">%g</float>' % (n, v)


lighting = item(
    'Lighting', 'Lighting',
    col3('Ambient', (.42, .46, .54)) + col3('OutdoorAmbient', (.50, .55, .64)) + num('Brightness', 2.6) + flag('GlobalShadows', True) +
    '<string name="TimeOfDay">14:20:00</string>' + num('EnvironmentDiffuseScale', .6) + num('EnvironmentSpecularScale', .6) + num('GeographicLatitude', 28) +
    '<token name="Technology">3</token>' + flag('PrioritizeLightingQuality', False),
    item('Sky', 'Sky', flag('CelestialBodiesShown', True)) +
    item('Atmosphere', 'Atmosphere', num('Density', .28) + num('Offset', .1) + col3('Color', (.78, .84, .92)) + col3('Decay', (.55, .66, .82)) + num('Glare', .2) + num('Haze', 1.2)) +
    item('BloomEffect', 'Bloom', num('Intensity', .55) + num('Size', 28) + num('Threshold', 1.6)) +
    item('SunRaysEffect', 'SunRays', num('Intensity', .06) + num('Spread', .8)) +
    item('ColorCorrectionEffect', 'Grade', num('Brightness', .02) + num('Contrast', .08) + num('Saturation', .14)))
spawn = item('SpawnLocation', 'Spawn', flag('Anchored', True) + flag('CanCollide', False) + flag('Enabled', True) + flag('Neutral', True) + '<int name="Duration">0</int>' + num('Transparency', 1) +
             '<Vector3 name="size"><X>8</X><Y>1</Y><Z>8</Z></Vector3>' + cf((0, height(0, 50) * S + .4, -150), rot('Y', 180)))


def view(eye, at):
    """Camera matrix for Studio's opening view: columns right, up, back."""
    eye, at = np.array(eye, float), np.array(at, float)
    z = (eye - at) / np.linalg.norm(eye - at)
    x = np.cross([0, 1, 0], z)
    x /= np.linalg.norm(x)
    return cf(eye, np.stack([x, np.cross(z, x), z], 1))


camera = item('Camera', 'Camera', num('FieldOfView', 70) + view((-250, 170, 330), (0, 60, 0)))
camera_ref = 'R%d' % ref[0]
xml = ('<roblox xmlns:xmime="http://www.w3.org/2005/05/xmlmime" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" version="4">\n<External>null</External><External>nil</External>\n' +
       item('Workspace', 'Workspace', flag('StreamingEnabled', False) + num('FallenPartsDestroyHeight', -300) + '<Ref name="CurrentCamera">%s</Ref>' % camera_ref, camera + spawn + pool.x[0] + giant() + island) +
       lighting +
       item('TextChatService', 'TextChatService', '<token name="ChatVersion">1</token>') +
       item('Players', 'Players', flag('CharacterAutoLoads', False) + num('RespawnTime', 3)) +
       item('ReplicatedStorage', 'ReplicatedStorage', '', item('Folder', 'Shared', '', modules('shared'))) +
       item('ServerScriptService', 'ServerScriptService', '', item('Script', 'Main', source('server/Main.lua'), modules('server'))) +
       item('StarterPlayer', 'StarterPlayer', num('CameraMaxZoomDistance', 45) + num('CharacterWalkSpeed', 14),
            item('StarterPlayerScripts', 'StarterPlayerScripts', '', item('LocalScript', 'Client', source('client/Main.lua'), modules('client'))) +
            item('StarterCharacterScripts', 'StarterCharacterScripts', '', item(
                'Script', 'Health', '<ProtectedString name="Source"><![CDATA[-- Empty on purpose: the game heals players in calm phases only.]]></ProtectedString>'))) +
       '</roblox>\n')
out = os.path.join(HERE, 'PotionGiant.rbxlx')
open(out, 'w', encoding='utf-8', newline='\n').write(xml)
print('%s  %.1f MB, %d parts, %d refuges' % (out, len(xml) / 1e6, G.count, len(refuges)))
