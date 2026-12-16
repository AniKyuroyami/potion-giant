"""Painters: robe_fabric, hat_felt, giant_skin, beard_hair, gold, leather."""
import numpy as np
from artlib import *
from mat_stone import worn_paint


def robe_fabric(n=1024):
    s = 401
    r = np.random.default_rng(s)
    X, Y = grid(n)
    # soft hanging folds along V
    fx = X + fbm(X, Y, 3, 2, s, 2) * F(.07)
    fold = fbm(fx, Y, 7, 1, s + 1, 2)
    fold = blur(fold, 5) / .35
    # coarse hand-woven cloth: over-under threads, slightly uneven
    k = 96
    tx = X * k + fbm(X, Y, 12, 12, s + 2, 2) * F(.8)
    ty = Y * k + fbm(X, Y, 12, 12, s + 3, 2) * F(.8)
    ix, iy = np.floor(tx).astype(int), np.floor(ty).astype(int)
    u, v = (tx - ix) * 2 - 1, (ty - iy) * 2 - 1
    over = ((ix + iy) % 2) == 0
    a = np.where(over, np.sqrt(np.clip(1 - u * u, 0, 1)) * (.55 + .45 * np.cos(v * 1.45)), np.sqrt(np.clip(1 - v * v, 0, 1)) * (.55 + .45 * np.cos(u * 1.45))).astype(F)
    warp_tone = r.normal(0, .05, k)[ix % k]
    weft_tone = r.normal(0, .05, k)[iy % k]
    thread = np.where(over, warp_tone, weft_tone).astype(F)
    slub = np.where(over, cloud(n, .012, s + 4, 1.5, 1, 6), cloud(n, .012, s + 5, 1.5, 6, 1))
    h = clamp(.5 + fold * .20 + a * .13 - .07 + slub * .010)
    tone = .50 + fold * .20 + (a - .6) * .22 + thread * .8 + slub * .02 + cloud(n, .10, s + 6, 2) * .035
    c = ramp(clamp(tone), [(0, '5b4080'), (.3, '77579f'), (.55, '9270ba'), (.8, 'ad8bd0'), (1, 'c8a9e2')])
    c = shift_hue(c, clamp(fold * .8 + cloud(n, .15, s + 7, 2) * .3, -1, 1), .05)
    p = strokes(c, 56, 13, 6500, s, np.pi / 2, .03, .45, .55, .6)
    c = lerp(p, c, .45)
    c = worn_paint(c, h, n, .30, .20, .006, .025, '4a3060', (1, .92, 1))
    return dict(albedo=clamp(c), height=h, smooth=clamp(.16 + a * .08), metal=np.zeros_like(h), relief=.085, ao_k=.7)


def hat_felt(n=1024):
    s = 411
    r = np.random.default_rng(s)
    X, Y = grid(n)
    dent = cloud(n, .18, s, 2)
    f = np.repeat((.5 + cloud(n, .02, s + 1, 2) * .07)[..., None], 3, -1)
    f = strokes(f, 26, 2.4, 22000, s, None, .20, 3, .65, .2)[..., 0]         # matted fibres, one by one
    f = f - blur(f, 14)
    nap = cloud(n, .035, s + 2, 2.5)
    h = clamp(.55 + dent * .10 + f * .55 + nap * .030)
    tone = .48 + dent * .09 + f * 1.1 + nap * .05
    c = ramp(clamp(tone), [(0, '46306a'), (.3, '5d4488'), (.55, '7559a2'), (.8, '8f74ba'), (1, 'ab93cf')])
    c = shift_hue(c, clamp(cloud(n, .14, s + 3, 2) * .6, -1, 1), .06)
    c = lerp(strokes(c, 40, 12, 6000, s + 1, None, .03, 3, .5, .6), c, .5)
    worn = step(.9, 1.7, cloud(n, .12, s + 4, 2.5))
    c = lerp(c, rgb('9c86bd') * np.ones_like(c) * (1 + f)[..., None], worn * .35)
    return dict(albedo=clamp(c), height=h, smooth=np.full((n, n), .10, F), metal=np.zeros_like(h), relief=.040, ao_k=.7)


def giant_skin(n=1024):
    s = 421
    r = np.random.default_rng(s)
    X, Y = grid(n)
    x, y = warp(X, Y, .012, .08, s, 3)
    ident, e, *_ = cells(x, y, jitter_points(44, 44, .95, s), 1.0, .0012, 12)
    plate = np.sqrt(1 - (1 - clamp(e / .0075)) ** 2)
    wr = fbm(*warp(X, Y, .05, .2, s + 1, 2), 5, 9, s + 2, 3, .5, True)
    crease = step(.62, .98, wr)
    soft = cloud(n, .14, s + 3, 2)
    h = .5 + soft * .07 + plate * .13 - .08 - crease * .12
    warts = np.zeros((n, n), F)
    for i in range(34):
        R = r.uniform(5, 13)
        ix, dx, dy = window(n, r.random() * n, r.random() * n, R * 1.5)
        d = np.hypot(dx, dy * r.uniform(.85, 1.15)) / R
        warts[ix] = np.maximum(warts[ix], np.sqrt(np.clip(1 - d * d, 0, 1)))
    h = clamp(h + warts * .22)
    c = ramp(clamp(.5 + soft * .12 + (plate - .7) * .16 - crease * .22 + cloud(n, .03, s + 4, 2) * .05),
             [(0, '74936a'), (.3, '93b27e'), (.55, 'aecb95'), (.8, 'c3d9a8'), (1, 'd8e6bf')])
    blush = step(.2, 1.4, cloud(n, .20, s + 5, 2))
    c = lerp(c, c * np.array([1.13, .93, .88], F), blush * .55)
    c = strokes(c, 44, 18, 8000, s, None, .022, 3, .6, .45)
    fre = step(1.5, 1.9, cloud(n, .016, s + 6, 1.4)) * step(-.2, .8, cloud(n, .15, s + 7, 1.5))
    c = lerp(c, rgb('7f9460') * np.ones_like(c), fre * .42)
    c = lerp(c, c * np.array([1.05, .96, .90], F) * 1.04, step(.1, .7, warts) * .6)
    c = worn_paint(c, h, n, .38, .20, .005, .016, '5c5a50', (1, 1, .88))
    return dict(albedo=clamp(c), height=h, smooth=clamp(.26 + plate * .10 + blush * .04), metal=np.zeros_like(h), relief=.050, ao_k=.8)


def beard_hair(n=1024):
    s = 431
    r = np.random.default_rng(s)
    X, Y = grid(n)
    # locks: big waves carry medium locks, which carry strands
    sway = np.sin(TAU * (Y * 1 + fbm(X, Y, 3, 1, s, 2) * F(.35))) * F(.030) + fbm(X, Y, 4, 2, s + 1, 2) * F(.055)
    x = X + sway.astype(F)
    k1 = x * 9 + fbm(X, Y, 5, 2, s + 2, 2) * F(1.1)
    l1 = k1 - np.floor(k1)
    id1 = np.floor(k1).astype(int) % 9
    lock = np.sqrt(np.clip(1 - (l1 * 2 - 1) ** 2, 0, 1)).astype(F)
    x2 = x + (l1 - .5) * F(.012) * np.sin(TAU * Y * 2 + id1).astype(F)
    k2 = x2 * 46 + fbm(X, Y, 7, 3, s + 3, 2) * F(1.3)
    l2 = k2 - np.floor(k2)
    sub = np.sqrt(np.clip(1 - (l2 * 2 - 1) ** 2, 0, 1)).astype(F)
    st = fibres_at(x2 + fbm(X, Y, 9, 3, s + 4, 2) * F(.006), Y, s + 5, n)
    h = clamp(.12 + lock * .50 + sub * .22 + st * .045)
    tone = .20 + lock * .42 + sub * .22 + st * .075 + pick(id1, r.normal(0, .05, 9))
    c = ramp(clamp(tone), [(0, '8f8a92'), (.25, 'b5b0b0'), (.5, 'd6d1c9'), (.75, 'ebe7dc'), (1, 'fbf8ef')])
    c = shift_hue(c, clamp(cloud(n, .12, s + 6, 2, 1, 4) * .5, -1, 1), .045)
    c = c * (1 - step(.14, .0, np.minimum(l1, 1 - l1)) * .16)[..., None]
    c = worn_paint(c, h, n, .30, .30, .004, .014, '6f6a7c', (1, 1, .96))
    return dict(albedo=clamp(c), height=h, smooth=clamp(.28 + sub * .12), metal=np.zeros_like(h), relief=.060, ao_k=.7)


def fibres_at(x, y, seed, n):
    from mat_build import fibres
    f = fibres(n, seed, .0035, 60, 1.8)
    return sample(f, x - np.floor(x), y)


def gold(n=1024):
    s = 441
    r = np.random.default_rng(s)
    X, Y = grid(n)
    x, y = warp(X, Y, .010, .08, s, 2)
    ident, e, dx, dy, f1 = cells(x, y, relax(jitter_points(15, 15, .95, s), it=2), 1.0, .004, 12)
    N = 225
    dish = clamp(f1 / .048) ** 2                                  # hammered: every blow leaves a shallow dish
    h = .42 + dish * .34 + cloud(n, .14, s + 1, 2) * .05 + pick(ident, r.normal(0, .02, N))
    h = blur(h, 1.2)
    scr = crack_lines(n, 46, .06, .0011, s + 2, None, .06, .0)
    nick = step(2.0, 2.6, cloud(n, .012, s + 3, 1.5))
    h = clamp(h - scr * .04 - nick * .07)
    tone = .44 + dish * .20 + cloud(n, .07, s + 4, 2) * .07 + pick(ident, r.normal(0, .04, N))
    c = ramp(clamp(tone), [(0, 'b07a2c'), (.3, 'd19b3c'), (.55, 'e9ba55'), (.8, 'f6d37c'), (1, 'ffe9ae')])
    c = shift_hue(c, clamp(cloud(n, .10, s + 5, 2) * .5, -1, 1), .06)
    c = strokes(c, 36, 11, 7000, s, None, .025, 3, .5, .5)
    pat = step(.7, 1.8, cloud(n, .11, s + 6, 2.5)) * .6
    c = lerp(c, c * rgb('b58f62') * 1.15, pat)
    c = worn_paint(c, h, n, .40, .45, .004, .016, '6a3f2a', (1, .95, .72))
    c = c * (1 - nick * .2)[..., None]
    sm = .74 + dish * .05 - pat * .28 - scr * .2 - nick * .2 + cloud(n, .03, s + 7, 2) * .02
    return dict(albedo=clamp(c), height=h, smooth=clamp(sm, .2, .9), metal=clamp(1 - pat * .25 - nick * .3), relief=.016, ao_k=.8)


def leather(n=1024):
    s = 451
    r = np.random.default_rng(s)
    X, Y = grid(n)
    x, y = warp(X, Y, .010, .06, s, 3)
    ident, e, *_ = cells(x, y, jitter_points(56, 56, .95, s), 1.0, .0010, 12)
    peb = np.sqrt(1 - (1 - clamp(e / .0070)) ** 2)
    wr = fbm(*warp(X, Y, .06, .25, s + 1, 2), 4, 6, s + 2, 3, .5, True)
    crease = step(.60, .97, wr)
    soft = cloud(n, .16, s + 3, 2)
    h = clamp(.48 + soft * .09 + peb * .16 - .08 - crease * .20)
    tone = .46 + soft * .10 + (peb - .7) * .20 - crease * .20 + cloud(n, .05, s + 4, 2) * .05
    c = ramp(clamp(tone), [(0, '4d3023'), (.3, '74492f'), (.55, '9a653f'), (.8, 'b98255'), (1, 'd3a277')])
    c = shift_hue(c, clamp(cloud(n, .12, s + 5, 2) * .6, -1, 1), .07)
    c = strokes(c, 40, 14, 8000, s, None, .03, 3, .55, .5)
    rub = step(.6, 1.6, cloud(n, .13, s + 6, 2.2)) * peb
    c = lerp(c, rgb('c79a6c') * np.ones_like(c), rub * .38)
    scr = crack_lines(n, 30, .07, .0016, s + 7, None, .08, 0)
    c = lerp(c, rgb('d0a67a') * np.ones_like(c), scr * .45)
    c = worn_paint(c, h, n, .50, .28, .004, .016, '3f2626', (1, .88, .72))
    return dict(albedo=clamp(c), height=h, smooth=clamp(.34 + peb * .10 - crease * .12 + rub * .08), metal=np.zeros_like(h), relief=.026, ao_k=.8)
