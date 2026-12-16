"""Painters: cobble, cliff_rock, pit_rock, boulder_rock, stone_brick, ruin_stone."""
import numpy as np
from artlib import *


# ---------------------------------------------------------------- shared shapes
def chunks(n, items, seed, sides=(5, 8), slope=2.2, tilt=.25, aspect=1.0, base=None):
    """Chiselled rock: every chunk is a convex block cut by random planes, blocks overlap by maximum.
    items: (x, y, radius, top height) in tile units. Returns height, chunk id, distance to the block rim."""
    r = np.random.default_rng(seed)
    H = np.full((n, n), -9.0, F) if base is None else base.copy()
    ID = np.full((n, n), -1, np.int32)
    R = np.zeros((n, n), F)
    for i, (cx, cy, rad, top) in enumerate(items):
        ix, dx, dy = window(n, cx * n, cy * n, min(rad * n * max(aspect, 1.0) * 2.0, n * .49))
        dx, dy = dx / n / aspect, dy / n
        k = r.integers(*sides)
        a0 = r.random() * TAU
        rim = np.full((dx.shape[1], dx.shape[1]), 9.0, F)
        h2 = rim.copy()
        for j in range(k):
            a = a0 + (j + r.uniform(-.3, .3)) * TAU / k
            d = rad * r.uniform(.72, 1.05)
            s = d - (dx * F(np.cos(a)) + dy * F(np.sin(a)))
            rim = np.minimum(rim, s)
            h2 = np.minimum(h2, s * F(slope * r.uniform(.7, 1.5)))
        tx, ty = r.normal(0, tilt, 2)
        h = np.minimum(F(top) + dx * F(tx) + dy * F(ty), F(top) - F(rad * .42 * slope) + h2)
        # one extra cut gives a second facet
        a = r.random() * TAU
        h = np.minimum(h, F(top + rad * r.uniform(.02, .12)) - (dx * F(np.cos(a)) + dy * F(np.sin(a))) * F(slope * .32))
        m = (h > H[ix]) & (rim > -rad * .55)
        H[ix] = np.where(m, h, H[ix])
        ID[ix] = np.where(m, i, ID[ix])
        R[ix] = np.where(m, rim, R[ix])
    return H, ID, R


def worn_paint(c, h, n, crev=.55, edge=.35, r1=.006, r2=.02, dark='3a3340', light=(1.0, .95, .82)):
    """the two things every hand-painted prop has: dark soft crevices and light worn edges"""
    c1 = curvature(h, r1)
    c2 = curvature(h, r2)
    dk = clamp(-c2 * .55 - c1 * .25)
    lt = clamp(c1 * .55 + c2 * .22 - .12)
    c = lerp(c, c * rgb(dark) * F(1.5), clamp(dk * crev))
    return c + (1 - c) * (lt * F(edge))[..., None] * np.array(light, F)


# ---------------------------------------------------------------- cobble
def cobble(n=2048):
    s = 21
    m = n // 2
    X, Y = grid(m)
    r = np.random.default_rng(s)
    pts = relax(jitter_points(11, 11, 1.0, s), it=3)
    x, y = warp(X, Y, .006, .08, s)
    ident, e, dx, dy, f1 = cells(x, y, pts, 1.0, .0035)
    ident_hi = ident[np.ix_(np.arange(n) // 2, np.arange(n) // 2)]
    N = len(pts)
    gap = .0042
    q = clamp((e - gap) / .024)
    dome = np.sqrt(1 - (1 - q) ** 2)
    tx, ty = r.normal(0, 2.2, N), r.normal(0, 2.2, N)
    tall = r.uniform(.72, 1.0, N)
    h = dome * (pick(ident, tall) + pick(ident, tx) * dx + pick(ident, ty) * dy)
    # flat chiselled facets on the crown
    h = h - clamp(fbm(X, Y, 17, 17, s + 2, 2) * .45, 0, 1) * dome * .5
    h = up(h, n)
    X, Y = grid(n)
    stone = step(.08, .35, h)
    grain = cloud(n, .012, s + 3, 3)
    pit = step(2.0, 2.9, cloud(n, .012, s + 4, 1.5))
    # gravel and earth between the stones
    gx = cells(X, Y, jitter_points(90, 90, .9, s + 5), 1.0, 0)
    gravel = clamp(gx[1] / .0035)
    g_id = gx[0]
    earth = .10 + gravel * .10 * step(-.2, .6, cloud(n, .05, s + 6, 2))
    h = np.maximum(h * .92 + stone * (grain * .006 - pit * .05), earth)
    # paint
    tones = np.array([rgb(c) for c in ('a89c8a', 'b8ab94', '978d82', 'a6a49c', '8e8a8c', 'c0ae8e', 'a08f7c', '9aa09c')])
    tab = tones[r.integers(0, len(tones), N)] * r.uniform(.88, 1.12, (N, 1))
    c = pick(ident_hi, tab)
    c = c * (1 + cloud(n, .05, s + 7, 3) * .05 + grain * .025)[..., None]
    c = shift_hue(c, clamp(cloud(n, .07, s + 8, 2) * .5, -1, 1), .07)
    c = c * (.80 + .26 * step(.2, 1.0, h))[..., None]
    c = strokes(c, 70, 17, 15000, s, None, .035, 3, .55, .5)
    ec = lerp(rgb('85704f'), rgb('a8926a'), gravel) * (1 + pick(g_id, r.normal(0, .09, 90 * 90)))[..., None]
    moss = step(.25, 1.1, cloud(n, .16, s + 9, 2.5) + cloud(n, .012, s + 10, 2) * .35)
    ec = lerp(ec, lerp(rgb('5f7a35'), rgb('8ba04b'), clamp(.5 + cloud(n, .008, s + 11, 2) * .35)), moss * .85)
    c = lerp(ec, c, stone)
    c = worn_paint(c, blur(h, 1.2), n, .62, .34, .0035, .012)
    c = c * (1 - pit * stone * .18)[..., None]
    smooth = .12 + stone * (.22 + .10 * step(.6, 1, h)) + grain * .015
    return dict(albedo=clamp(c), height=clamp(h), smooth=clamp(smooth), metal=np.zeros_like(h), relief=.045, ao_k=1.2)


# ---------------------------------------------------------------- cliff
def cliff_rock(n=2048):
    s = 31
    r = np.random.default_rng(s)
    items = []
    # big ledges first, then blocks, then rubble: three sizes read at three distances
    rows = 6
    for j in range(rows):
        x = r.random()
        end = x + 1
        while x < end - .06:
            rad = r.uniform(.075, .125)
            items.append((x % 1, ((j + .5 + r.normal(0, .13)) / rows) % 1, rad, r.uniform(.09, .17)))
            x += rad * r.uniform(1.8, 2.4)
    for i in range(90):
        items.append((r.random(), r.random(), r.uniform(.035, .065), r.uniform(.05, .145)))
    for i in range(170):
        items.append((r.random(), r.random(), r.uniform(.012, .026), r.uniform(.03, .10)))
    base = cloud(n, .1, s, 3) * F(.006) + F(.02)
    h, ident, rim = chunks(n, items, s, (5, 8), 1.7, .30, 1.6, base)
    X, Y = grid(n)
    # layered sediment: a few broken shallow steps, not corduroy
    yy = Y + fbm(X, Y, 3, 3, s + 1, 3) * F(.03) + pick(ident, r.normal(0, .02, len(items) + 1))
    gate = step(.0, .7, fbm(X, Y, 4, 6, s + 2, 2) * 1.6)
    lv = yy * 26
    saw = lv - np.floor(lv)
    h = h - gate * step(.55, .98, saw) * step(1.0, .985, saw) * F(.011)
    cr = crack_lines(n, 13, .30, .0034, s + 4, np.pi / 2, .5, .10)
    cr = np.maximum(cr, crack_lines(n, 16, .12, .0022, s + 5, None, .6, .12))
    big = fbm(X, Y, 14, 14, s + 6, 3)
    h = blur(h, 1.5) + big * F(.0035) - cr * F(.020)
    chips = step(1.15, 1.35, cloud(n, .030, s + 7, 1.6))
    h = h - chips * F(.0035)
    h = blur(h, .8)
    hn = norm(h, 0, 1, .002)
    nid = len(items) + 1
    # paint: warm sandstone-grey, hue changes by layer and by block
    lay = fbm(X, yy, 1, 7, s + 7, 3)
    c = ramp(clamp(.5 + lay * .75), [(0, '857c82'), (.3, '9a8f88'), (.5, 'ab9d8c'), (.72, 'bba88b'), (1, 'a3928c')])
    c = c * (1 + pick(ident, r.normal(0, .06, nid)))[..., None]
    c = shift_hue(c, pick(ident, np.clip(r.normal(0, .6, nid), -1.2, 1.2)), .065)
    c = c * (1 + cloud(n, .06, s + 8, 2) * .035)[..., None]
    c = c * (.84 + .24 * hn)[..., None]
    # painted light: ledge tops warm and bright, undersides cool and dark (cliffs are always upright)
    gx, gy = slopes(blur(h, 5))
    upf = clamp(gy * n * .60, -1, 1)
    c = strokes(c, 120, 30, 13000, s, 0.0, .035, .9, .6, .5)
    c = strokes(c, 60, 13, 15000, s + 1, -.2, .03, .7, .45, .6)
    c = c * (1 + np.where(upf > 0, upf * .20, upf * .20))[..., None]
    c = shift_hue(c, upf, .07)
    c = worn_paint(c, hn, n, .62, .42, .0028, .012, '4a4050')
    streak = blur(np.maximum(cloud(n, .025, s + 9, 1.5, 1, .12), 0), 2, 22)
    c = c * (1 - clamp(streak * .10, 0, .14))[..., None]
    ms = step(.25, .7, upf) * step(.35, 1.0, cloud(n, .14, s + 10, 2) + cloud(n, .012, s + 11, 2) * .35)
    c = lerp(c, lerp(rgb('728240'), rgb('a3ac5a'), clamp(.5 + cloud(n, .008, s + 12, 2) * .3)), ms * .7)
    c = c * (1 - cr * .38)[..., None]
    smooth = .14 + .14 * hn
    return dict(albedo=clamp(c), height=hn, smooth=clamp(smooth), metal=np.zeros_like(h), relief=.40, ao_k=.6)


# ---------------------------------------------------------------- volcanic pit rock
def pit_rock(n=1024):
    s = 41
    r = np.random.default_rng(s)
    items = [(r.random(), r.random(), r.uniform(.07, .13), r.uniform(.06, .12)) for _ in range(95)]
    items += [(r.random(), r.random(), r.uniform(.02, .05), r.uniform(.03, .12)) for _ in range(260)]
    h, ident, rim = chunks(n, items, s, (5, 9), 1.7, .22, 1.0, cloud(n, .1, s, 3) * F(.005))
    X, Y = grid(n)
    cr = crack_lines(n, 12, .28, .006, s + 4, None, .5, .16)
    h = blur(h, 1.0) + fbm(X, Y, 16, 16, s + 5, 3) * F(.004) - cr * F(.030)
    ves = step(1.9, 2.5, cloud(n, .016, s + 6, 1.5))       # gas bubbles
    h = h - ves * F(.006)
    hn = norm(h, 0, 1, .002)
    nid = len(items) + 1
    c = ramp(clamp(hn + cloud(n, .1, s + 7, 3) * .08), [(0, '4d4552'), (.35, '6c6272'), (.65, '857a86'), (1, 'a0939a')])
    c = c * (1 + pick(ident, r.normal(0, .07, nid)))[..., None]
    c = shift_hue(c, pick(ident, np.clip(r.normal(0, .7, nid), -1.3, 1.3)), .07)
    c = strokes(c, 46, 13, 11000, s, None, .04, 3, .6, .5)
    c = worn_paint(c, hn, n, .7, .36, .004, .016, '332c40', (1, .92, .86))
    c = c * (1 - ves * .2 - cr * .3)[..., None]
    smooth = .22 + .16 * hn
    return dict(albedo=clamp(c), height=hn, smooth=clamp(smooth), metal=np.zeros_like(h), relief=.26, ao_k=.8)


# ---------------------------------------------------------------- boulder
def boulder_rock(n=1024):
    s = 51
    r = np.random.default_rng(s)
    X, Y = grid(n)
    items = [(r.random(), r.random(), r.uniform(.11, .2), r.uniform(.05, .075)) for _ in range(60)]
    h, ident, rim = chunks(n, items, s, (5, 8), .75, .16, 1.1, cloud(n, .1, s, 2) * F(.004))
    cr = crack_lines(n, 9, .24, .0046, s + 4, None, .5, .16)
    h = blur(h, 3.2) + cloud(n, .05, s + 1, 3) * F(.0016) + cloud(n, .008, s + 5, 2) * F(.0006) - cr * F(.010)
    pit = step(1.25, 2.1, cloud(n, .014, s + 6, 1.6))
    h = h - pit * F(.0028)
    hn = norm(h, 0, 1, .002)
    nid = len(items) + 1
    c = ramp(clamp(.5 + cloud(n, .16, s + 7, 3) * .22), [(0, '858a90'), (.5, '9f9e98'), (1, 'b5ab98')])
    c = c * (1 + pick(ident, r.normal(0, .035, nid)))[..., None] * (.88 + .2 * hn)[..., None]
    c = strokes(c, 60, 16, 9000, s, None, .035, 3, .6, .5)
    c = worn_paint(c, hn, n, .6, .34, .005, .022, '40404e')
    # lichen rosettes, pale green and mustard, crisp painted edges
    for k, (a, b, size, lim, op) in enumerate([('a9b07c', 'c9cda0', .06, .95, .75), ('b9a352', 'd8c272', .04, 1.5, .7)]):
        f = cloud(n, size, s + 20 + k, 1.5) + cloud(n, .012, s + 30 + k, 2) * .45
        m = step(lim, lim + .18, f)
        rim2 = m * (1 - step(lim + .18, lim + .6, f))
        c = lerp(c, lerp(rgb(a), rgb(b), rim2), m * op)
    moss = step(.95, 1.35, cloud(n, .13, s + 40, 1.5) + cloud(n, .012, s + 41, 2) * .35)
    c = lerp(c, lerp(rgb('5c7433'), rgb('94a84e'), clamp(.5 + cloud(n, .009, s + 42, 2) * .33)), moss * .85)
    hn = clamp(hn + moss * .05)
    c = c * (1 - pit * .12 - cr * .3)[..., None]
    return dict(albedo=clamp(c), height=hn, smooth=clamp(.2 + .12 * hn - moss * .12), metal=np.zeros_like(h), relief=.075, ao_k=1.0)


# ---------------------------------------------------------------- masonry
def courses(n, rows, seed, wmin, wmax, vary=.18):
    """running courses of stones with different widths; list of (x0, x1, y0, y1) in tile units, wrapping in x"""
    r = np.random.default_rng(seed)
    hs = r.uniform(1 - vary, 1 + vary, rows)
    ys = np.concatenate([[0], np.cumsum(hs) / hs.sum()])
    out = []
    prev = []
    for j in range(rows):
        for attempt in range(60):
            w = []
            while sum(w) < 1:
                w.append(r.uniform(wmin, wmax))
            w = np.array(w) / sum(w)
            x = (np.cumsum(w) + r.random()) % 1
            if not prev or min(min(abs((a - b + .5) % 1 - .5) for b in prev) for a in x) > wmin * .16:
                break
        prev = list(x)
        for k in range(len(w)):
            out.append((x[k] - w[k], x[k], ys[j], ys[j + 1]))
    return out


def masonry(n, stones, seed, gap, round_, bevel, wob=.004):
    """rounded blocks: returns profile 0..1, id, local coordinates; edges wobble like hand-cut stone"""
    r = np.random.default_rng(seed)
    X, Y = grid(n)
    wx, wy = warp(X, Y, wob, .07, seed, 3)
    wx, wy = wx - X, wy - Y
    P = np.zeros((n, n), F)
    E = np.full((n, n), -1.0, F)
    ID = np.full((n, n), -1, np.int32)
    U = np.zeros((n, n), F)
    V = np.zeros((n, n), F)
    for i, (x0, x1, y0, y1) in enumerate(stones):
        cx, cy, hw, hh = (x0 + x1) / 2, (y0 + y1) / 2, (x1 - x0) / 2, (y1 - y0) / 2
        i0, i1 = int((cx - hw) * n) - 12, int((cx + hw) * n) + 13
        j0, j1 = int((cy - hh) * n) - 12, int((cy + hh) * n) + 13
        ix = np.ix_(np.arange(j0, j1) % n, np.arange(i0, i1) % n)
        dx = ((np.arange(i0, i1) + .5) / n - cx).astype(F)[None, :] + wx[ix]
        dy = ((np.arange(j0, j1) + .5) / n - cy).astype(F)[:, None] + wy[ix]
        # slightly out of square
        dx = dx + dy * F(r.normal(0, .03))
        dy = dy + dx * F(r.normal(0, .012))
        rr = min(round_ * r.uniform(.6, 1.6), hh * .8)
        qx = np.abs(dx) - F(hw - gap - rr)
        qy = np.abs(dy) - F(hh - gap - rr)
        sd = np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - F(rr)
        m = -sd > E[ix]
        E[ix] = np.where(m, -sd, E[ix])
        ID[ix] = np.where(m, i, ID[ix])
        U[ix] = np.where(m, dx / F(hw), U[ix])
        V[ix] = np.where(m, dy / F(hh), V[ix])
    P = np.sqrt(1 - (1 - clamp(E / bevel)) ** 2)
    return P, ID, U, V, E


def stone_brick(n=2048):
    s = 61
    r = np.random.default_rng(s)
    st = courses(n, 10, s, .13, .24, .12)
    P, ident, U, V, E = masonry(n, st, s, .0035, .010, .011, .0045)
    X, Y = grid(n)
    N = len(st)
    face = P > 0
    tall = r.uniform(.74, 1.0, N)
    h = P * (pick(ident, tall) + U * pick(ident, r.normal(0, .045, N)) + V * pick(ident, r.normal(0, .05, N)))
    # chisel marks: broad flat facets
    fa = norm(chunks(n, [(r.random(), r.random(), r.uniform(.02, .05), r.uniform(.01, .02)) for _ in range(900)], s + 1,
                     (4, 7), .5, .10)[0], 0, 1, .01)
    h = h + P * (blur(fa, 1.2) - .6) * .20
    # chipped corners and edges
    chip = step(.35, .75, cloud(n, .03, s + 2, 1.6) * .34 + step(.020, 0, E) * .72 - .12) * step(-.001, .001, E)
    h = h - chip * P * .15
    pit = step(2.0, 2.6, cloud(n, .013, s + 3, 1.6))
    h = h - pit * P * .06 + cloud(n, .02, s + 4, 2) * .006
    cr = crack_lines(n, 16, .075, .0020, s + 5, None, .6, .12, 0.0, P) * P
    h = h - cr * .16
    mort = .20 + cloud(n, .012, s + 6, 3) * .022
    stone = step(.0, .22, P)
    h = np.maximum(h, mort)
    tones = np.array([rgb(c) for c in ('b0a896', 'bdb29a', 'a09c92', 'a8a49e', 'c4b594', '989490', 'ada089', 'b6a58c')])
    tab = tones[r.integers(0, 8, N)] * r.uniform(.9, 1.1, (N, 1))
    c = pick(ident, tab)
    c = c * (1 + cloud(n, .05, s + 7, 3) * .05 - V * .05)[..., None] * (.86 + .2 * step(.3, 1, h))[..., None]
    c = strokes(c, 78, 20, 15000, s, 0.0, .035, .6, .6, .5)
    mc = rgb('a3957a') * (1 + cloud(n, .01, s + 8, 3) * .07)[..., None] * .86
    moss = step(.7, 1.3, cloud(n, .2, s + 9, 2) + cloud(n, .012, s + 10, 2) * .4)
    mc = lerp(mc, rgb('73843f') * (1 + cloud(n, .006, s + 11, 2) * .12)[..., None], moss * .8)
    c = lerp(mc, c, stone)
    c = worn_paint(c, blur(h, 1.0), n, .62, .42, .003, .011, '40384a')
    c = lerp(c, c * rgb('c8c0b8'), (pit * stone * .4))
    c = c * (1 - cr * .35)[..., None]
    c = lerp(c, rgb('7f8f48') * (1 + cloud(n, .006, s + 11, 2) * .14)[..., None], moss * stone * step(.02, 0, E) * .55)
    return dict(albedo=clamp(c), height=clamp(h), smooth=clamp(.14 + .16 * stone * h), metal=np.zeros_like(h), relief=.04, ao_k=1.1)


def ruin_stone(n=1024):
    s = 71
    r = np.random.default_rng(s)
    st = courses(n, 6, s, .22, .42, .14)
    P, ident, U, V, E = masonry(n, st, s, .0035, .013, .016, .007)
    X, Y = grid(n)
    N = len(st)
    h = P * (pick(ident, r.uniform(.76, 1, N)) + U * pick(ident, r.normal(0, .04, N)) + V * pick(ident, r.normal(0, .04, N)))
    ero = cloud(n, .05, s + 1, 3)
    h = h + P * ero * .03
    chip = step(.3, .7, cloud(n, .05, s + 2, 2) * .36 + step(.035, 0, E) * .72 - .06) * step(-.001, .002, E)
    h = h - chip * P * .24
    pit = step(1.7, 2.4, cloud(n, .016, s + 3, 1.8))
    h = h - pit * P * .07
    cr = crack_lines(n, 15, .17, .0046, s + 5, None, .55, .16) * P
    h = h - cr * .28 + cloud(n, .006, s + 4, 2) * .008
    stone = step(.0, .25, P)
    h = np.maximum(h, .16 + cloud(n, .02, s + 6, 3) * .025)
    h = clamp(h)
    tones = np.array([rgb(c) for c in ('bdb093', 'c9ba97', 'b0a68f', 'b4aa9a', 'd0bd94', 'a89f90')])
    c = pick(ident, tones[r.integers(0, 6, N)] * r.uniform(.92, 1.08, (N, 1)))
    c = c * (1 + cloud(n, .08, s + 7, 3) * .055 - V * .05)[..., None] * (.84 + .22 * step(.3, 1, h))[..., None]
    c = shift_hue(c, clamp(cloud(n, .12, s + 8, 2) * .5, -1, 1), .07)
    c = strokes(c, 52, 14, 9000, s, 0.0, .035, .7, .6, .5)
    c = lerp(rgb('80704f') * (1 + cloud(n, .012, s + 9, 3) * .1)[..., None], c, stone)
    c = worn_paint(c, blur(h, 1.0), n, .65, .40, .005, .018, '463c48')
    c = c * (1 - pit * stone * .14 - cr * .4)[..., None]
    moss = step(.95, 1.4, cloud(n, .17, s + 10, 2) + cloud(n, .014, s + 11, 2) * .4 + step(.03, 0, E) * .75 - .15)
    mcol = lerp(rgb('5d7433'), rgb('9aab50'), clamp(.5 + cloud(n, .009, s + 12, 2) * .33))
    c = lerp(c, mcol, moss * .85)
    h = clamp(h + moss * .06 * (.6 + .4 * cloud(n, .008, s + 13, 1.5)))
    return dict(albedo=clamp(c), height=h, smooth=clamp(.16 + .12 * stone * h - moss * .1), metal=np.zeros_like(h), relief=.065, ao_k=1.0)
