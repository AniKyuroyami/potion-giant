"""Painters: bark_broad, bark_pine, bark_dead. V runs up the trunk."""
import numpy as np
from artlib import *
from mat_stone import worn_paint
from mat_build import fibres, grain


def bark_broad(n=1024):
    s = 301
    r = np.random.default_rng(s)
    X, Y = grid(n)
    # oak: long plates that split and join, deep furrows between them
    x = X + fbm(X, Y, 4, 2, s, 3) * F(.055)
    y = Y + fbm(X, Y, 5, 4, s + 1, 2) * F(.05)
    pts = relax(jitter_points(10, 4, 1.0, s), .34, 3, 200)
    ident, e, dx, dy, f1 = cells(x, y, pts, .34, .004, 14)
    N = len(pts)
    q = clamp((e - .0035) / .030)
    prof = np.sqrt(1 - (1 - q) ** 2)
    # plates are broken across by short cracks and built from flaky layers
    brk = fbm(x, y, 7, 13, s + 2, 3)
    lay = np.floor((prof * 2.6 + brk * 1.1)) / 3
    lay = blur(lay.astype(F), 1.3)
    fib = fibres(n, s + 3, .006, 9, 2)
    rough = cloud(n, .018, s + 4, 2.5, 1, 2.2)
    ck = crack_lines(n, 40, .05, .0055, s + 5, 0.0, .5, .05)
    h = prof * (.50 + .12 * pick(ident, r.uniform(-1, 1, N))) + lay * .28 + (fib * .020 + rough * .022) * (.3 + prof) - ck * prof * .22
    h = norm(h, 0, 1, .003)
    c = ramp(clamp(h * .95 + rough * .03), [(0, '3b2d27'), (.28, '5f4a3b'), (.55, '8a6f55'), (.8, 'a98e6f'), (1, 'c2aa88')])
    c = shift_hue(c, pick(ident, np.clip(r.normal(0, .6, N), -1, 1)), .06)
    c = strokes(c, 64, 10, 10000, s, np.pi / 2, .035, .22, .55, .6)
    c = worn_paint(c, h, n, .55, .36, .005, .018, '3a2a30', (1, .93, .80))
    moss = step(.75, 1.25, cloud(n, .22, s + 6, 1.6) + cloud(n, .015, s + 7, 2) * .35) * step(.25, .6, h)
    c = lerp(c, lerp(rgb('62793a'), rgb('98a957'), clamp(.5 + cloud(n, .010, s + 8, 2) * .33)), moss * .62)
    return dict(albedo=clamp(c), height=h, smooth=clamp(.10 + .10 * h), metal=np.zeros_like(h), relief=.070, ao_k=.8)


def bark_pine(n=1024):
    s = 311
    r = np.random.default_rng(s)
    X, Y = grid(n)
    x, y = warp(X, Y, .028, .16, s, 3)
    pts = relax(jitter_points(9, 6, 1.0, s), .58, 3, 200)
    ident, e, dx, dy, f1 = cells(x, y, pts, .58, .004, 14)
    N = len(pts)
    q = clamp((e - .004) / .040)
    # plates like stacked paper: terraces that step up to the middle
    t = q * 4.2 + fbm(X, Y, 12, 8, s + 1, 3) * 1.0 + pick(ident, r.uniform(-.3, .3, N))
    fl = np.floor(t)
    fr = t - fl
    ter = (fl + step(.0, .22, fr)) / 5
    prof = step(0, .10, q)
    h = prof * (.22 + clamp(ter) * .62 + pick(ident, r.uniform(-.06, .06, N)))
    h = blur(h, .9) + cloud(n, .014, s + 2, 2, 1, 1.6) * .012
    h = norm(h, 0, 1, .003)
    c = ramp(clamp(h + cloud(n, .03, s + 3, 2) * .03), [(0, '3d2a2a'), (.22, '6a4638'), (.45, '97654a'), (.7, 'b98462'), (1, 'd0a384')])
    c = shift_hue(c, pick(ident, np.clip(r.normal(0, .8, N), -1.4, 1.2)), .08)
    c = strokes(c, 50, 11, 9000, s, np.pi / 2, .035, .5, .55, .6)
    edge = step(.0, .12, fr) * step(.30, .12, fr) * prof
    c = c * (1 - edge * .16)[..., None]
    c = worn_paint(c, h, n, .55, .40, .004, .016, '3c2530', (1, .88, .76))
    return dict(albedo=clamp(c), height=h, smooth=clamp(.12 + .12 * h), metal=np.zeros_like(h), relief=.055, ao_k=.8)


def bark_dead(n=1024):
    s = 321
    r = np.random.default_rng(s)
    X, Y = grid(n)
    tw = X + Y * 1.0 + fbm(X, Y, 3, 2, s, 2) * F(.035)        # the whole trunk twists once per tile
    knots = [(r.random(), r.random(), r.uniform(.020, .034)) for _ in range(5)]
    kn = [((kx + ky) % 1, ky, R) for kx, ky, R in knots]
    xx = tw - np.floor(tw)
    g, km = grain(xx, Y, s + 1, 30, .05, kn)
    rope = fbm(xx, Y, 11, 2, s + 2, 3)
    fib = sample(fibres(n, s + 3, .0045, 22, 1.7), xx, Y)
    ck0 = crack_lines(n, 30, .32, .0090, s + 4, np.pi / 2, .06, .03)
    ck = sample(ck0, xx, Y)
    h = .58 + rope * .30 + (g - .5) * .06 + fib * .020 - ck * .55 - km * .10
    h = clamp(norm(h, 0, 1, .002))
    tone = .50 + rope * .28 + (g - .55) * .20 + fib * .045 - km * .26 + cloud(n, .12, s + 5, 2) * .05
    c = ramp(clamp(tone), [(0, '6b5f58'), (.3, '8d8278'), (.55, 'aba194'), (.8, 'c6bdae'), (1, 'ddd5c6')])
    c = shift_hue(c, clamp(cloud(n, .16, s + 6, 2) * .5, -1, 1), .06)
    c = strokes(c, 90, 8, 9000, s, np.pi * .75, .03, .10, .5, .6)
    c = c * (1 - ck * .55)[..., None]
    c = worn_paint(c, h, n, .5, .36, .005, .018, '453c42')
    return dict(albedo=clamp(c), height=h, smooth=clamp(.16 + .12 * h), metal=np.zeros_like(h), relief=.050, ao_k=.9)
