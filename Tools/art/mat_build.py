"""Painters: plaster, wood_planks, wood_beam, roof_tiles, slate. Wood grain always runs along V (up)."""
import numpy as np
from artlib import *
from mat_stone import worn_paint


# ---------------------------------------------------------------- wood
def grain(X, Y, seed, rings, wob=.02, knots=(), fine=90, yoff=0.0):
    """grain lines along Y that flow around knots. knots: (x, y, radius). Returns ring pattern 0..1 and knot mask"""
    x = X + fbm(X, Y + yoff, 3, 1, seed, 3) * F(wob)
    km = np.zeros(X.shape, F)
    kr = np.zeros(X.shape, F)
    for kx, ky, R in knots:
        dx = X - F(kx)
        dx = dx - np.round(dx)
        dy = Y - F(ky)
        dy = (dy - np.round(dy)) * F(.48)
        d = np.hypot(dx, dy) / F(R)
        x = x - np.sign(dx) * F(R * .95) * np.exp(-d * d * F(.45)) * step(0, .5, np.abs(dx) / F(R))
        m = step(1.12, .86, d)
        km = np.maximum(km, m)
        kr = np.where(m > 0, d, kr)
    p = x * rings + fbm(X, Y + yoff, 5, 1, seed + 3, 2) * F(.8)
    t = p - np.floor(p)
    g = np.where(t < .82, t / F(.82), (1 - t) / F(.18))          # slow light growth, sudden dark line
    g = np.where(km > .5, .25 + .5 * np.abs(((kr * 2.6) % 1) * 2 - 1), g)
    return g.astype(F), km


def fibres(n, seed, size=.0035, stretch=26, oct=1.6):
    return cloud(n, size, seed, oct, 1.0, stretch)


def wood_paint(tone, stops):
    return ramp(clamp(tone), stops)


OAK = [(0, '5b3d26'), (.25, '7d5635'), (.5, 'a0724a'), (.75, 'bd8f60'), (1, 'd3aa7a')]


def wood_planks(n=1024):
    s = 201
    r = np.random.default_rng(s)
    X, Y = grid(n)
    k = 8
    w = r.uniform(.86, 1.14, k)
    xs = np.concatenate([[0], np.cumsum(w) / w.sum()]).astype(F)
    wx = X + fbm(X, Y, 3, 3, s, 2) * F(.0018)
    wx = wx - np.floor(wx)
    b = np.clip(np.searchsorted(xs, wx, side='right') - 1, 0, k - 1)
    u = (wx - xs[b]) / (xs[b + 1] - xs[b])
    half = (xs[b + 1] - xs[b]) / 2
    ex = half - np.abs(u - .5) * 2 * half                 # distance to the long edges
    joint = (np.arange(k) * .381 + r.uniform(-.05, .05, k)) % 1
    jy = Y - pick(b, joint)
    jy = jy - np.round(jy)
    ey = np.abs(jy)
    pid = b                                             # one board per column, its ends meet at the joint
    e = np.minimum(ex, ey)
    gap = .0030
    q = clamp((e - gap) / .0085)
    prof = np.sqrt(1 - (1 - q) ** 2)
    H = np.zeros((n, n), F)
    T = np.zeros((n, n), F)
    K = np.zeros((n, n), F)
    for i in range(k):
        m = b == i
        kn = []
        for _ in range(r.integers(1, 3)):
            kn.append(((xs[i] + (xs[i + 1] - xs[i]) * r.uniform(.28, .72)), (joint[i] + r.uniform(.15, .85)) % 1, r.uniform(.012, .022)))
        g, km = grain(X[m], Y[m], s + 10 + i, 46, .030, kn, yoff=0)
        H[m], K[m] = g, km
        T[m] = r.normal(0, .075)
    fib = fibres(n, s + 30)
    fib2 = fibres(n, s + 31, .010, 14, 2)
    checks = step(1.55, 2.5, fibres(n, s + 32, .006, 34, 1.3))
    tall = r.uniform(.80, 1.0, k)
    cup = (u - .5) ** 2 * .22 * pick(b, r.normal(.4, .5, k)) + (u - .5) * pick(b, r.normal(0, .07, k))
    h = prof * (pick(b, tall) + cup + H * .045 + fib * .012 - checks * .13 - K * .05)
    h = np.maximum(h, .04)
    tone = .50 + T + (H - .55) * .34 + fib * .035 + fib2 * .055 - K * .26
    c = wood_paint(tone, OAK)
    hue = pick(b, np.clip(r.normal(0, .7, k), -1.2, 1.2))
    c = shift_hue(c, hue, .09)
    c = saturate(c, .86)
    c = strokes(c, 120, 7, 9000, s, np.pi / 2, .03, .03, .5, .6)
    c = lerp(rgb('2c2018'), c, step(.02, .30, prof))
    c = c * (1 - step(.035, .0, ey) * .16 - checks * .34)[..., None]
    c = worn_paint(c, h, n, .55, .42, .004, .014, '4a3430', (1, .92, .78))
    # iron nails at the board ends
    for i in range(k):
        for side in (-1, 1):
            for f in (.24, .76):
                cx = (xs[i] + (xs[i + 1] - xs[i]) * f) * n
                cy = ((joint[i] + side * .020) % 1) * n
                ix, dx, dy = window(n, cx, cy, 11)
                d = np.hypot(dx, dy)
                sh = np.clip(1 - (d - 4) / 5, 0, 1)
                m = np.clip(4.6 - d + .5, 0, 1)
                dome = np.sqrt(np.clip(1 - (d / 4.6) ** 2, 0, 1))
                col = rgb('5d5a5c') * (.75 + .45 * dome - dy * .03 - dx * .02)[..., None]
                c[ix] = c[ix] * (1 - sh * .45)[..., None]
                c[ix] = lerp(c[ix], col, m)
                h[ix] = np.where(m > .5, .92 + .12 * dome, h[ix])
    h = clamp(h / 1.08)
    return dict(albedo=clamp(c), height=h, smooth=clamp(.16 + .14 * prof * (1 - H * .3)), metal=np.zeros_like(h), relief=.026, ao_k=1.1)


def wood_beam(n=1024):
    s = 211
    r = np.random.default_rng(s)
    X, Y = grid(n)
    knots = [(r.random(), r.random(), r.uniform(.014, .026)) for _ in range(9)]
    g, km = grain(X, Y, s, 40, .045, knots)
    # adze marks: long shallow flats
    fl = fbm(X, Y, 14, 5, s + 1, 2)
    flat = clamp(fl * 1.2, -.4, .5)
    fib = fibres(n, s + 2)
    fib2 = fibres(n, s + 3, .014, 12, 2)
    ck = crack_lines(n, 24, .30, .0055, s + 4, np.pi / 2, .07, .03)
    fine = step(1.5, 2.4, fibres(n, s + 5, .006, 34, 1.3))
    h = .62 + blur(flat, 3) * .26 + (g - .5) * .06 + fib * .014 - ck * .48 - fine * .07 - km * .05
    tone = .42 + (g - .55) * .30 + fib * .035 + fib2 * .06 - km * .22 + blur(flat, 4) * .10
    c = wood_paint(tone, [(0, '4f3626'), (.25, '6f4e34'), (.5, '927049'), (.75, 'b08d5f'), (1, 'caa878')])
    c = shift_hue(c, clamp(cloud(n, .15, s + 6, 2, 1, 4) * .5, -1, 1), .08)
    c = strokes(c, 130, 8, 9000, s, np.pi / 2, .03, .03, .5, .6)
    c = c * (1 - ck * .52 - fine * .26)[..., None]
    h = clamp(h)
    c = worn_paint(c, h, n, .5, .40, .005, .018, '48342e', (1, .92, .78))
    return dict(albedo=clamp(c), height=h, smooth=clamp(.16 + .12 * h), metal=np.zeros_like(h), relief=.040, ao_k=1.1)


# ---------------------------------------------------------------- plaster
def plaster(n=1024):
    s = 221
    r = np.random.default_rng(s)
    X, Y = grid(n)
    # trowel passes: paint a height field with big curved strokes
    t = np.repeat((.5 + cloud(n, .08, s, 2) * .16)[..., None], 3, -1)
    t = strokes(t, 150, 44, 2600, s, cloud(n, .4, s + 1, 1) * 1.4, .13, .9, .55, .55)[..., 0]
    t = norm(t, 0, 1, .01)
    wave = cloud(n, .20, s + 2, 1.5)
    h = .60 + (blur(t, 1.4) - .5) * .20 + wave * .030 + cloud(n, .012, s + 3, 2) * .006
    # places where the top coat has come off and the rough undercoat shows
    f = cloud(n, .16, s + 4, 1.6) + cloud(n, .03, s + 5, 2) * .20
    off = step(1.62, 1.66, f)
    lip = step(1.45, 1.62, f) * (1 - off)
    under = cloud(n, .010, s + 6, 2.5)
    h = lerp(h + lip * .04, .34 + under * .035, off)
    ck = crack_lines(n, 11, .20, .0028, s + 7, None, .55, .07)
    h = h - ck * .22 * (1 - off)
    c = ramp(clamp(.5 + (t - .5) * .55 + wave * .07), [(0, 'cdbf9f'), (.4, 'e0d3b6'), (.7, 'ece1c8'), (1, 'f6eedb')])
    c = shift_hue(c, clamp(cloud(n, .22, s + 8, 2) * .5, -1, 1), .05)
    c = strokes(c, 110, 34, 4200, s + 1, cloud(n, .4, s + 1, 1) * 1.4, .022, .9, .5, .5)
    dirt = blur(np.maximum(cloud(n, .05, s + 9, 2, 1, 5), 0), 2, 6)
    c = lerp(c, c * rgb('d9c7a4') * 1.05, clamp(dirt * .38))
    uc = ramp(clamp(.5 + under * .2), [(0, '9c8465'), (.5, 'b89f7c'), (1, 'cdb793')])
    c = lerp(c, uc, off)
    edge = step(1.60, 1.645, f) * step(1.72, 1.655, f)
    c = c * (1 - edge * .30 * (off > .5) - ck * .42 * (1 - off))[..., None]
    h = clamp(h)
    c = worn_paint(c, h, n, .28, .30, .005, .02, '8a7468')
    return dict(albedo=clamp(c), height=h, smooth=clamp(.14 + .05 * t - off * .05), metal=np.zeros_like(h), relief=.035, ao_k=.8)


# ---------------------------------------------------------------- roofs
def shingles(n, rows, cols, seed, kind, jitter=.04, over=1.62):
    """overlapping tiles, upper rows lie on lower rows. Returns height, id, local u, v, rim distance"""
    r = np.random.default_rng(seed)
    H = np.full((n, n), -1.0, F)
    ID = np.zeros((n, n), np.int32)
    U, V, E = np.zeros((n, n), F), np.zeros((n, n), F), np.zeros((n, n), F)
    rh, cw = n / rows, n / cols
    X, Y = grid(n)
    nx = fbm(X, Y, 26, 26, seed + 1, 3) * F(.010 * n)
    i = 0
    for j in range(rows):
        if kind == 'scallop':
            edges = (np.arange(cols + 1) + .5 * (j % 2)) * cw
        else:
            w = r.uniform(.72, 1.28, cols)
            edges = np.concatenate([[0], np.cumsum(w)]) / w.sum() * n + r.random() * cw + (.5 * cw * (j % 2))
        for q in range(cols):
            x0, x1 = edges[q], edges[q + 1]
            W, L = (x1 - x0) / 2, rh * over
            cx = (x0 + x1) / 2 + r.normal(0, jitter * .3) * W
            tip = (j + 1) * rh + r.normal(0, jitter) * rh      # lower end
            ro = r.normal(0, jitter * .8)
            ix, dx, dy = window(n, cx, tip - L / 2, max(L / 2, W) * 1.15)
            u = dx * F(np.cos(ro)) + dy * F(np.sin(ro))
            v = dy * F(np.cos(ro)) - dx * F(np.sin(ro)) + F(L / 2)  # 0 at the hidden top, L at the tip
            gap = W * .045
            if kind == 'scallop':
                R = (W - gap)
                vy = v - F(L - R * .86)
                sd = np.where(vy > 0, np.hypot(u, vy / F(.86)) - F(R), np.abs(u) - F(R))
                wob = .10
            else:
                R = W * .10
                qx, qy = np.abs(u) - F(W - gap - R), v - F(L - R)
                sd = np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - F(R)
                wob = .55
            e = -sd + nx[ix] * F(wob)
            t = v / F(L)
            rim = np.clip(e / F(rh * .085), 0, 1)
            rim = np.sqrt(1 - (1 - rim) ** 2)
            uu = u / F(W)
            if kind == 'scallop':
                h = F(.06) + t * F(.62) + (1 - uu * uu) * F(.16) + rim * F(.16)
            else:
                h = F(.06) + t * F(.72) + rim * F(.16) + uu * F(r.normal(0, .03))
            h = h + F(r.normal(0, .022))
            m = (e > 0) & (h > H[ix]) & (v > 0)
            H[ix] = np.where(m, h, H[ix])
            ID[ix] = np.where(m, i, ID[ix])
            U[ix], V[ix], E[ix] = np.where(m, uu, U[ix]), np.where(m, t, V[ix]), np.where(m, e / F(rh), E[ix])
            i += 1
    return np.maximum(H, 0), ID, U, V, E, i


def cast_shadow(h, n, px, k):
    """painted contact shadow falling down the roof from each lip"""
    s = np.zeros_like(h)
    for d in range(1, px, 2):
        s = np.maximum(s, np.clip((np.roll(h, d, 0) - h) * 4 - d / px, 0, 1))
    return blur(s, 1.5) * F(k)


def roof_tiles(n=2048):
    s = 231
    r = np.random.default_rng(s)
    h, ident, U, V, E, N = shingles(n, 10, 9, s, 'scallop')
    sweep = cloud(n, .020, s + 2, 2, 1, 3)
    chip = step(.45, .62, cloud(n, .028, s + 3, 1.8) * .34 + step(.10, .0, E) * .52 - .05) * step(0, .01, E)
    h = h + sweep * .007 - chip * .07
    pit = step(2.0, 2.7, cloud(n, .010, s + 4, 1.5))
    h = h - pit * .02
    tones = np.array([rgb(x) for x in ('c8704c', 'd27e55', 'bb6143', 'c97a5a', 'd98f62', 'a9563f', 'c4684a', 'b9705a')])
    tab = tones[r.integers(0, 8, N)] * r.uniform(.90, 1.10, (N, 1))
    c = pick(ident, tab)
    vis = step(.35, 1.0, V)
    c = c * (.80 + .28 * vis)[..., None]                       # lighter to the worn lower end
    c = shift_hue(c, clamp(cloud(n, .05, s + 5, 2) * .5, -1, 1), .07)
    c = c * (1 + sweep * .035 + cloud(n, .09, s + 6, 2) * .03)[..., None]
    c = strokes(c, 74, 18, 14000, s, np.pi / 2, .035, .35, .55, .6)
    c = lerp(c, rgb('e0a27c') * np.ones_like(c), chip * .65)
    soot = step(.3, 1.3, cloud(n, .12, s + 7, 2)) * .18
    c = lerp(c, c * rgb('9c8f90'), soot)
    sh = cast_shadow(h, n, 34, .52)
    c = c * (1 - sh)[..., None] * (1 - sh[..., None] * np.array([0, .08, -.10], F))
    c = worn_paint(c, h, n, .5, .42, .003, .010, '4a2c38', (1, .86, .70))
    lich = step(1.35, 1.5, cloud(n, .030, s + 8, 2) + cloud(n, .20, s + 9, 1) * .45)
    c = lerp(c, rgb('a9a56a') * (1 + cloud(n, .006, s + 10, 1.5) * .10)[..., None], lich * .55)
    c = c * (1 - pit * .15)[..., None]
    return dict(albedo=clamp(c), height=clamp(h), smooth=clamp(.22 + .12 * vis - lich * .12), metal=np.zeros_like(h), relief=.045, ao_k=1.0)


def slate(n=1024):
    s = 241
    r = np.random.default_rng(s)
    h, ident, U, V, E, N = shingles(n, 10, 9, s, 'slab', .05)
    # cleavage: slate splits in thin layers near its edges
    lay = cloud(n, .05, s + 2, 3)
    flake = step(.25, .40, lay * .28 + step(.20, .0, E) * .62 - .12)
    flake2 = step(.52, .66, lay * .28 + step(.20, .0, E) * .62 - .12)
    h = h - flake * .035 - flake2 * .035 + cloud(n, .018, s + 3, 2, 1, 2) * .006
    tones = np.array([rgb(x) for x in ('7c8796', '8a94a0', '6f7a8a', '868a98', '7f8f92', '938f9e', '98a0a6', '747c8e')])
    tab = tones[r.integers(0, 8, N)] * r.uniform(.90, 1.12, (N, 1))
    c = pick(ident, tab) * (.84 + .24 * step(.35, 1, V))[..., None]
    c = shift_hue(c, pick(ident, np.clip(r.normal(0, .5, N), -1, 1)), .05)
    c = c * (1 + lay * .030)[..., None]
    c = strokes(c, 44, 12, 9000, s, np.pi / 2, .03, .35, .55, .6)
    c = c * (1 + flake * .09 + flake2 * .08)[..., None]
    sh = cast_shadow(h, n, 18, .50)
    c = c * (1 - sh)[..., None]
    c = worn_paint(c, h, n, .5, .42, .004, .014, '30303e', (.95, .97, 1))
    moss = step(1.0, 1.45, cloud(n, .14, s + 5, 1.5) + cloud(n, .014, s + 6, 2) * .35 + step(.10, 0, E) * .25)
    c = lerp(c, lerp(rgb('5f7a3c'), rgb('98aa58'), clamp(.5 + cloud(n, .010, s + 7, 2) * .33)), moss * .75)
    return dict(albedo=clamp(c), height=clamp(h), smooth=clamp(.30 + .10 * V - moss * .2), metal=np.zeros_like(h), relief=.036, ao_k=1.0)
