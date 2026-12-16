"""Cut-out pictures for the trees, grass and flowers. Run: python Tools/art/leaf_cards.py"""
import math, os, random
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '../../Assets/Game/Textures/Surface')
S = 2048            # drawn at double size, saved at half


def mix(a, b, t):
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(3))


def shade(c, k):
    return tuple(max(0, min(255, int(v * k))) for v in c)


def leaf(d, x, y, ang, length, width, col, tip=1.0):
    """One pointed leaf with a lit half, a dark half and a vein."""
    ca, sa = math.cos(ang), math.sin(ang)
    def pt(u, v):
        return (x + ca * u * length - sa * v * width, y + sa * u * length + ca * v * width)
    n = 12
    prof = [math.sin(math.pi * (i / n) ** (0.72 * tip)) ** 0.85 * 0.5 for i in range(n + 1)]
    up = [pt(i / n, prof[i]) for i in range(n + 1)]
    dn = [pt(i / n, -prof[i]) for i in range(n + 1)]
    mid = [pt(i / n, 0) for i in range(n + 1)]
    lit_up = ca > 0
    d.polygon(up + mid[::-1], fill=shade(col, 0.86 if lit_up else 1.12) + (255,))
    d.polygon(dn + mid[::-1], fill=shade(col, 1.12 if lit_up else 0.86) + (255,))
    d.line(mid[:-1], fill=shade(col, 1.28) + (255,), width=max(2, int(width * 0.05)))


def save(im, name):
    """Shrinks the picture and bleeds the colour outwards so mip-maps get no dark edges."""
    im = im.resize((1024, 1024), Image.LANCZOS)
    a = np.asarray(im).astype(np.float32)
    al = a[..., 3:] / 255
    col, w = a[..., :3] * al, al.copy()
    out, got = a[..., :3].copy(), al[..., 0] > 0.5
    for r in (2, 4, 8, 16, 32, 64, 128):
        pm = Image.merge('RGB', [Image.fromarray(np.clip(col[..., i], 0, 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(r)) for i in range(3)])
        wb = np.asarray(Image.fromarray((w[..., 0] * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(r))).astype(np.float32) / 255
        fill = ~got & (wb > 0.03)
        out[fill] = (np.asarray(pm).astype(np.float32) / np.maximum(wb[..., None], 1e-3))[fill]
        got |= fill
    out[~got] = (col.sum((0, 1)) / max(w.sum(), 1))
    res = np.concatenate([np.clip(out, 0, 255), a[..., 3:]], -1).astype(np.uint8)
    Image.fromarray(res, 'RGBA').save(os.path.join(OUT, name + '_albedo.png'))
    print(name, 'cover %.0f%%' % (al.mean() * 100))


def new():
    im = Image.new('RGBA', (S, S), (0, 0, 0, 0))
    return im, ImageDraw.Draw(im)


def cluster(name, seed, dark, light, count, size):
    rnd = random.Random(seed)
    im, d = new()
    c = S / 2
    for i in range(9):                       # twigs
        a = i / 9 * math.tau + rnd.uniform(-.2, .2)
        d.line([(c, c), (c + math.cos(a) * S * .36, c + math.sin(a) * S * .36)], fill=(70, 52, 34, 255), width=14)
    for i in range(count):                   # outer leaves first, the bright ones on top
        t = i / count
        rad = S * 0.40 * (1 - t) ** 0.6
        a = rnd.uniform(0, math.tau)
        x, y = c + math.cos(a) * rad * rnd.uniform(.75, 1), c + math.sin(a) * rad * rnd.uniform(.75, 1)
        L = size * rnd.uniform(.8, 1.2)
        ang = a + rnd.uniform(-.8, .8)
        L = min(L, max(60, S * .49 - math.hypot(x - c, y - c)) if abs(ang - a) < 1 else L)
        leaf(d, x, y, ang, L, L * .56, shade(mix(dark, light, t), rnd.uniform(.88, 1.12)))
    save(im, name)


def pine():
    rnd = random.Random(5)
    im, d = new()
    def needles(x0, y0, x1, y1, n, ln, t0):
        ang = math.atan2(y1 - y0, x1 - x0)
        for i in range(n):
            t = i / n
            x, y = x0 + (x1 - x0) * t, y0 + (y1 - y0) * t
            for s in (-1, 1):
                a = ang + s * rnd.uniform(.5, .95)
                l = ln * rnd.uniform(.8, 1.15) * (1 - .45 * t)
                col = shade(mix((24, 74, 44), (74, 138, 66), min(1, t0 + t * .5)), rnd.uniform(.85, 1.15))
                d.line([(x, y), (x + math.cos(a) * l, y + math.sin(a) * l)], fill=col + (255,), width=11)
    cx = S / 2
    for k in range(13):
        t = k / 13
        y = S * (.97 - .86 * t)
        L = S * .46 * (1 - t * .80)
        for s in (-1, 1):
            x1, y1 = cx + s * L * .88, y - L * .52
            d.line([(cx, y), (x1, y1)], fill=(74, 54, 36, 255), width=10)
            needles(cx, y, x1, max(40, y1), 46, S * .062, t * .5)
    d.line([(cx, S), (cx, S * .10)], fill=(84, 60, 38, 255), width=22)
    needles(cx, S * .97, cx, S * .06, 90, S * .06, .3)
    save(im, 'pine_branch')


def flower(name, petal, core, seed):
    rnd = random.Random(seed)
    im, d = new()
    for k in range(6):
        x0, x1, top = S * rnd.uniform(.42, .58), S * (.14 + .145 * k), S * rnd.uniform(.16, .42)
        pts = [(x0 + (x1 - x0) * (i / 10) ** 1.5, S - (S - top) * i / 10) for i in range(11)]
        d.line(pts, fill=(72, 124, 48, 255), width=16)
        leaf(d, pts[4][0], pts[4][1], -math.pi / 2 + rnd.uniform(-.9, .9), S * .15, S * .05, (84, 142, 54))
        r = S * rnd.uniform(.075, .095)
        for i in range(7):
            leaf(d, x1, top, i / 7 * math.tau + k, r, r * .62, shade(petal, rnd.uniform(.92, 1.04)), .9)
        q = r * .26
        d.ellipse([x1 - q, top - q, x1 + q, top + q], fill=core + (255,))
    save(im, name)


def blades(name, n, dark, light, width, heads=False):
    rnd = random.Random(len(name) * 7)
    im, d = new()
    for i in range(n):
        t = i / n
        x0 = S * rnd.uniform(.30, .70)
        x1 = x0 + S * rnd.uniform(-.28, .28)
        top = S * rnd.uniform(.05, .45)
        col = shade(mix(dark, light, t), rnd.uniform(.9, 1.1))
        L, R = [], []
        for j in range(13):
            u = j / 12
            x, y, w = x0 + (x1 - x0) * u ** 2, S - (S - top) * u, width * (1 - u) ** .7
            L.append((x - w, y)); R.append((x + w, y))
        d.polygon(L + R[::-1], fill=col + (255,))
        d.line([((a[0] + b[0]) / 2, a[1]) for a, b in zip(L, R)], fill=shade(col, 1.2) + (255,), width=4)
        if heads and i % 3 == 0:
            d.rounded_rectangle([x1 - 26, top - 20, x1 + 26, top + S * .13], 26, fill=(104, 70, 40, 255))
    save(im, name)


def fern():
    rnd = random.Random(8)
    im, d = new()
    for k in range(7):
        a = -math.pi / 2 + (k - 3) * .38
        for i in range(26):
            t = i / 26
            b = a + (k - 3) * .10 * t
            x, y = S / 2 + math.cos(b) * S * .47 * t, S * .96 + math.sin(b) * S * .82 * t
            for s in (-1, 1):
                leaf(d, x, y, b + s * 1.15, S * .10 * (1 - t) + 14, S * .030, shade((62, 122, 48), .85 + .45 * t))
    save(im, 'fern')


cluster('leaf_cluster', 1, (34, 78, 28), (116, 176, 62), 150, 330)
cluster('leaf_cluster_b', 2, (46, 88, 26), (150, 186, 66), 210, 250)
pine()
flower('flower_white', (244, 242, 232), (240, 190, 50), 1)
flower('flower_yellow', (250, 206, 50), (176, 104, 24), 2)
flower('flower_violet', (160, 108, 220), (246, 212, 90), 3)
blades('grass_tuft', 46, (46, 92, 26), (132, 182, 60), 24)
blades('reed', 26, (70, 104, 44), (150, 170, 84), 22, True)
fern()
