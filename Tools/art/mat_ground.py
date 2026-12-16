"""Painters: grass, forest_floor, heath, dirt, mud, sand."""
import numpy as np
from artlib import *
from field import Field


def vary(c, r, v=.07, hue=.03):
    return np.clip(c * (1 + r.normal(0, v)) + r.normal(0, hue, 3) * [.8, .4, .6], .02, .98).astype(F)


def mix(a, b, t):
    return (a + (b - a) * t).astype(F)


def tufts(f, r, count, blades, L, W, pal, tone, flow, h=(.15, .9), spread=.35, shade=.28):
    """clumps of blades fanning out from a common root. pal = (root, body, tip) colours per hue family"""
    n = f.n
    side = int(np.sqrt(count))
    cen = jitter_points(side, side, 1.0, int(r.integers(1 << 30)))
    for i in r.permutation(len(cen)):
        cx, cy = cen[i]
        ti = tone[int(cy * n) % n, int(cx * n) % n]
        fam = pal[int(np.clip((ti * .5 + .5 + r.normal(0, .16)) * len(pal), 0, len(pal) - 1))]
        fl = flow[int(cy * n) % n, int(cx * n) % n]
        k = r.integers(*blades)
        bright = r.normal(0, .07)
        order = np.argsort(-r.random(k))
        for j in order:
            q = j / k
            a = r.random() * TAU
            # blades lean with the flow
            a = np.arctan2(np.sin(a) + np.sin(fl) * .75, np.cos(a) + np.cos(fl) * .75)
            d = r.uniform(0, spread) * L
            l = L * r.uniform(.55, 1.15)
            t = r.random()
            c0 = fam[0] * (1 + bright)
            c1 = mix(fam[1], fam[2], t) * (1 + bright + r.normal(0, .05))
            lift = r.uniform(.5, 1)
            f.blade(cx + np.cos(a) * d, cy + np.sin(a) * d, a, l, W * r.uniform(.7, 1.25), vary(c0, r, .03, .008),
                    vary(c1, r, .03, .012), r.normal(0, .16), h[0], h[0] + (h[1] - h[0]) * lift, shade)


# ---------------------------------------------------------------- grass
def grass(n=2048):
    s = 101
    r = np.random.default_rng(s)
    X, Y = grid(n)
    base = lerp(rgb('3f5a26'), rgb('587534'), clamp(.5 + cloud(n, .02, s, 3) * .3))
    f = Field(base, .05 + .03 * cloud(n, .03, s + 1, 2))
    tone = np.tanh(cloud(256, .22, s + 2, 2.5) * .8)
    tone = up(tone, n)
    flow = up(cloud(256, .45, s + 3, 1.5), n) * F(1.6) + F(.7)
    P = lambda *a: tuple(rgb(x) for x in a)
    pal = [P('3d6630', '5d8f3c', '86b352'), P('44692b', '6b9a3b', '98bd53'), P('4b6f2b', '76a03c', 'a8c659'),
           P('567431', '87a944', 'bccb66')]
    dark = [tuple(c * .80 for c in p) for p in pal]
    tufts(f, r, 34 ** 2, (12, 17), .040, .0048, dark, tone, flow, (.05, .45), .9, .2)
    tufts(f, r, 30 ** 2, (13, 19), .043, .0050, pal, tone, flow, (.15, .95), .35, .30)
    # a few long light strokes on top: the painter's last pass
    for i in range(700):
        x, y = r.random(2)
        fl = flow[int(y * n), int(x * n)] + r.normal(0, .8)
        t = tone[int(y * n), int(x * n)]
        fam = pal[int(np.clip((t * .5 + .5) * 4, 0, 3))]
        f.blade(x, y, fl, r.uniform(.035, .06), .0046, fam[1], vary(fam[2] * 1.07, r, .04, .015), r.normal(0, .18), .45, 1.0, .34)
    h = f.h
    c = f.c * (1 + cloud(n, .28, s + 5, 2) * .025)[..., None]
    c = worn_light(c, h, .25, .10)
    return dict(albedo=clamp(c), height=clamp(blur(h, .8)), smooth=clamp(.16 + .12 * h), metal=np.zeros_like(h), relief=.028, ao_k=.8)


def worn_light(c, h, dark=.4, light=.2, r1=.004, r2=.014):
    c1, c2 = curvature(h, r1), curvature(h, r2)
    c = c * (1 - clamp(-c2 * .5 - c1 * .2) * F(dark))[..., None]
    return c + (1 - c) * (clamp(c1 * .5 + c2 * .2 - .1) * F(light))[..., None]


def moss_paint(n, seed, a='55702e', b='8ea548'):
    q = clamp(.5 + cloud(n, .010, seed, 2) * .30 + cloud(n, .05, seed + 1, 2) * .12)
    return ramp(q, [(0, a), (.6, '728c3a'), (1, b)]), q


# ---------------------------------------------------------------- forest floor
def forest_floor(n=1024):
    s = 111
    r = np.random.default_rng(s)
    g = cloud(n, .03, s, 3)
    lump = cloud(n, .12, s + 1, 2)
    c = ramp(clamp(.5 + g * .16 + lump * .12), [(0, '4a3b2a'), (.45, '67533a'), (.8, '7d6747'), (1, '8f7a55')])
    f = Field(c, .20 + .05 * lump + .03 * g)
    moss_m = step(.15, .75, cloud(n, .20, s + 2, 2) + cloud(n, .02, s + 3, 2) * .3)
    mc, mq = moss_paint(n, s + 4)
    f.c = lerp(f.c, mc, moss_m * .9)
    f.h = f.h + moss_m * (.10 + .10 * mq)
    # crumbs, needles and bits of bark
    crumbs = [rgb(x) for x in ('8f7248', '6b4f33', 'a58a58', '54402c', '7d7a45')]
    for i in range(5200):
        x, y = r.random(2)
        if moss_m[int(y * n), int(x * n)] > .5 and r.random() < .75:
            continue
        k = vary(crumbs[r.integers(5)], r, .10, .02)
        f.blade(x, y, r.random() * TAU, r.uniform(.010, .026), r.uniform(.0016, .0032), k * .8, k, r.normal(0, .2), .22, .34, .35, .1, .4)
    for i in range(34):
        x, y = r.random(2)
        f.twig(x, y, r.random() * TAU, r.uniform(.06, .15), r.uniform(.005, .009), vary(rgb('6f5540'), r, .08, .015), r, .32)
    for i in range(60):
        x, y = r.random(2)
        f.pebble(x, y, r.uniform(.006, .016), vary(rgb('8d877c'), r, .08, .015), r, .18, .22)
    # fallen leaves in three generations: old and brown below, fresh and bright above
    gens = [(430, ['6d5136', '7b5c3a', '5f4a35', '806841'], .30, .82), (330, ['9a6a38', 'a87a3e', '8a5a34', '9c8446'], .40, .95),
            (120, ['c08a3e', 'b9683a', 'c9a24c', '8f9a48', 'a9b058'], .52, 1.0)]
    for cnt, cols, hh, br in gens:
        for i in range(cnt):
            x, y = r.random(2)
            L = r.uniform(.026, .046)
            k = vary(rgb(cols[r.integers(len(cols))]) * br, r, .07, .02)
            f.leaf(x, y, r.random() * TAU, L, L * r.uniform(.46, .66), k, hh + r.uniform(0, .12), r, int(r.integers(3)),
                   r.normal(0, .25), .42, k * [1.15, .95, .75] if r.random() < .5 else None)
    # young shoots
    for i in range(46):
        x, y = r.random(2)
        g0 = rgb(['5f8a36', '78a044', '4f7a3a'][r.integers(3)])
        k = r.integers(3, 6)
        a0 = r.random() * TAU
        for j in range(k):
            a = a0 + j * TAU / k + r.normal(0, .2)
            L = r.uniform(.013, .022)
            f.leaf(x + np.cos(a) * L * .55, y + np.sin(a) * L * .55, a, L, L * .62, vary(g0, r, .06, .01), .66, r, 2, .1, .35)
    h = clamp(f.h)
    c = worn_light(f.c, h, .35, .14)
    return dict(albedo=clamp(c * 1.08), height=h, smooth=clamp(.16 + .14 * f.k), metal=np.zeros_like(h), relief=.045, ao_k=.9)


# ---------------------------------------------------------------- cliff-top heath
def heath(n=1024):
    s = 121
    r = np.random.default_rng(s)
    c = ramp(clamp(.5 + cloud(n, .04, s, 3) * .2), [(0, '5f5a38'), (.5, '7c7646'), (1, '948b55')])
    f = Field(c, .10 + .04 * cloud(n, .05, s + 1, 2))
    tone = np.tanh(cloud(n, .20, s + 2, 2.5) * .9)
    flow = cloud(n, .5, s + 3, 1.3) * F(1.2) + F(.3)
    P = lambda *a: tuple(rgb(x) for x in a)
    pal = [P('58682f', '7d9142', 'a3b25a'), P('676c34', '929848', 'bdbb66'), P('74703a', 'a89f52', 'd0c578'), P('7a6e42', 'b0a05e', 'dccb8a')]
    tufts(f, r, 26 ** 2, (11, 16), .040, .0050, [tuple(x * .82 for x in p) for p in pal], tone, flow, (.08, .5), .9, .2)
    tufts(f, r, 21 ** 2, (11, 17), .046, .0050, pal, tone, flow, (.2, .85), .35, .3)
    # moss cushions: soft domes that swallow the grass
    mm = cloud(n, .15, s + 5, 1.5) + cloud(n, .03, s + 6, 2) * .22
    dome = step(.75, 1.5, mm)
    m = step(.75, .92, mm)
    mc, mq = moss_paint(n, s + 7, '4f6e33', '9db457')
    sh = step(.45, .78, mm) * (1 - m)
    f.c = f.c * (1 - sh * .30)[..., None]
    f.c = lerp(f.c, mc * (.82 + .25 * dome)[..., None], m)
    f.h = lerp(f.h, .45 + .40 * dome + .10 * mq, m)
    # weathered stones poking through
    for i in range(26):
        x, y = r.random(2)
        f.pebble(x, y, r.uniform(.012, .034), vary(rgb('a7a195'), r, .06, .015), r, .30, .45, r.uniform(.65, .9), .5, .5)
    # heather: sprays of tiny violet bells
    for i in range(42):
        x, y = r.random(2)
        hue = rgb(['a274b4', 'b583b8', '8d68ab'][r.integers(3)])
        for j in range(r.integers(7, 12)):
            a = r.random() * TAU
            L = r.uniform(.018, .034)
            f.blade(x, y, a, L, .0022, rgb('5c6a34'), rgb('76803f'), r.normal(0, .2), .4, .8, .25)
            for q in np.linspace(.35, 1, 6):
                w = r.normal(0, .0022, 2)
                f.pebble(x + np.cos(a) * L * q + w[0], y + np.sin(a) * L * q + w[1], r.uniform(.0022, .0034), vary(hue * (.85 + .3 * q), r, .06, .02), r, .7, .2, .9, .25, .3)
    h = clamp(f.h)
    c = worn_light(f.c, h, .3, .12)
    return dict(albedo=clamp(c), height=h, smooth=clamp(.14 + .10 * h), metal=np.zeros_like(h), relief=.045, ao_k=.8)


# ---------------------------------------------------------------- ruins dirt
def dirt(n=1024):
    s = 131
    r = np.random.default_rng(s)
    X, Y = grid(n)
    big = cloud(n, .20, s, 2.5)
    plates = norm(blur(np.maximum(fbm(X, Y, 9, 9, s + 1, 3), -.1), 1.2))
    g = cloud(n, .02, s + 2, 3)
    h = .30 + big * .05 + plates * .16 + g * .010
    c = ramp(clamp(.48 + big * .12 + plates * .22 + cloud(n, .06, s + 3, 2) * .07), [(0, '7d6343'), (.4, '9f8158'), (.7, 'b89a6b'), (1, 'ccb184')])
    c = shift_hue(c, clamp(cloud(n, .15, s + 4, 2) * .5, -1, 1), .08)
    c = strokes(c, 46, 12, 10000, s, None, .03, 3, .6, .6)
    cr = crack_lines(n, 16, .16, .0032, s + 5, None, .6, .18)
    h = h - cr * .13
    c = c * (1 - cr * .38)[..., None]
    f = Field(c, h)
    cols = [rgb(x) for x in ('a89a80', 'b8a78a', '8f8473', 'c4b28c', '97908a', 'a8805c')]
    for cnt, lo, hi, tall in ((900, .0022, .0050, .10), (330, .005, .011, .16), (60, .012, .024, .26)):
        for i in range(cnt):
            x, y = r.random(2)
            if cnt > 400 and big[int(y * n), int(x * n)] > .4 and r.random() < .6:
                continue
            R = r.uniform(lo, hi)
            f.pebble(x, y, R, vary(cols[r.integers(6)], r, .07, .012), r, .30, tall, r.uniform(.6, .95), .42, .5)
    # dry grass wisps
    for i in range(30):
        x, y = r.random(2)
        a0 = r.random() * TAU
        for j in range(r.integers(6, 12)):
            a = a0 + r.normal(0, .8)
            k = rgb(['b9a65a', '9c9a4c', 'cdbb78'][r.integers(3)])
            f.blade(x + r.normal(0, .003), y + r.normal(0, .003), a, r.uniform(.016, .038), .0030, k * .66, vary(k, r), r.normal(0, .25), .4, .65, .3)
    h = clamp(f.h)
    c = worn_light(f.c, h, .35, .18)
    return dict(albedo=clamp(c), height=h, smooth=clamp(.10 + .10 * f.k), metal=np.zeros_like(h), relief=.055, ao_k=1.0)


# ---------------------------------------------------------------- swamp mud
def mud(n=1024):
    s = 141
    r = np.random.default_rng(s)
    X, Y = grid(n)
    wx, wy = warp(X, Y, .04, .2, s, 3)
    lump = fbm(wx, wy, 7, 7, s + 1, 4, .48)
    soft = fbm(wx, wy, 3, 3, s + 2, 2)
    h = norm(blur(lump * .7 + soft * .65, 2.0), 0, 1, .003)
    fold = fbm(wx, wy, 12, 12, s + 3, 2, ridged=True)
    h = h + step(.45, .95, fold) * .06 * step(.35, .6, h)
    lvl = .40
    wet = step(lvl + .035, lvl - .005, h)               # standing water
    shore = step(lvl + .16, lvl + .02, h) * (1 - wet)
    c = ramp(clamp(h + cloud(n, .03, s + 4, 2) * .03), [(0, '4b4030'), (.4, '5f4e38'), (.6, '7a6547'), (.8, '927b57'), (1, 'a48d66')])
    c = shift_hue(c, clamp(cloud(n, .12, s + 5, 2) * .5, -1, 1), .08)
    green = step(.1, .9, cloud(n, .16, s + 6, 2) + cloud(n, .02, s + 7, 2) * .3) * (1 - wet)
    c = lerp(c, c * rgb('b9c878') * 1.18, green * .7)
    c = strokes(c, 60, 15, 8000, s, cloud(n, .3, s + 8, 1) * 2, .03, .5, .6, .5)
    c = c * (1 - shore * .26)[..., None]
    water = lerp(rgb('4a4a34'), rgb('6e6c4a'), clamp(.5 + cloud(n, .10, s + 9, 1.5, 1.6, .7) * .3))
    c = lerp(c, water, wet * .9)
    rim = step(.0, .5, wet) * step(1, .5, wet)
    c = c + (rim * .13)[..., None]
    h = np.maximum(h, lvl - .005)
    f = Field(c, h)
    # duckweed, sunk leaves, rotten sticks
    for i in range(620):
        x, y = r.random(2)
        if wet[int(y * n), int(x * n)] > .9 and cloudat(soft, x, y, n) < r.uniform(-.5, .25):
            f.pebble(x, y, r.uniform(.0028, .0052), vary(rgb('8fa548'), r, .10, .02), r, lvl + .01, .03, .85, .25, .6)
    for i in range(46):
        x, y = r.random(2)
        L = r.uniform(.024, .042)
        f.leaf(x, y, r.random() * TAU, L, L * .5, vary(rgb(['6b5233', '7d6a3a', '5a4a36'][r.integers(3)]), r), cloudat(h, x, y, n) + .04, r, int(r.integers(3)), .1, .35)
    for i in range(13):
        x, y = r.random(2)
        f.twig(x, y, r.random() * TAU, r.uniform(.07, .15), r.uniform(.006, .010), vary(rgb('6b5a47'), r, .06, .01), r, cloudat(h, x, y, n) + .05)
    hh = clamp(f.h)
    c = worn_light(f.c, blur(hh, 1.0), .35, .22, .006, .02)
    smooth = .34 + .18 * shore + .50 * wet * (1 - f.k * .6) - .12 * step(.6, 1, hh)
    return dict(albedo=clamp(c), height=hh, smooth=clamp(smooth, 0, .92), metal=np.zeros_like(h), relief=.085, ao_k=.7)


def cloudat(a, x, y, n):
    return float(a[int(y * n) % n, int(x * n) % n])


# ---------------------------------------------------------------- beach sand
def sand(n=1024):
    s = 151
    r = np.random.default_rng(s)
    X, Y = grid(n)
    wx, wy = warp(X, Y, .035, .25, s, 3)
    ph = wy * 15 + wx * 2 + fbm(X, Y, 4, 4, s + 1, 2) * 1.1
    t = ph - np.floor(ph)
    rip = np.where(t < .68, t / .68, (1 - t) / .32)            # wind ripples: long back, short lee side
    rip = rip * rip * (3 - 2 * rip)
    amp = step(-.45, .55, fbm(X, Y, 3, 3, s + 2, 2) * 1.5) * .8 + .2
    big = cloud(n, .25, s + 3, 2)
    h = .42 + (rip - .5) * amp * .42 + big * .05
    h = blur(h, 1.6) + cloud(n, .006, s + 4, 1.5) * .006
    c = ramp(clamp(.5 + (rip - .5) * amp * .62 + big * .06 + cloud(n, .05, s + 5, 2) * .05),
             [(0, 'b99d6e'), (.35, 'd0b582'), (.65, 'e2cb99'), (1, 'f0deb4')])
    c = shift_hue(c, clamp(cloud(n, .18, s + 6, 2) * .5, -1, 1), .05)
    c = strokes(c, 64, 11, 11000, s, -.13, .022, .22, .5, .6)
    sp = cloud(n, .004, s + 7, 1)
    c = c * (1 + step(1.6, 2.4, sp) * .10 - step(1.7, 2.5, -sp) * .14)[..., None]
    f = Field(c, h)
    for i in range(190):
        x, y = r.random(2)
        f.pebble(x, y, r.uniform(.0022, .0065), vary(rgb(['b7a382', 'cbbfa8', '9d8c74', 'e9dcc2', 'c99b78'][r.integers(5)]), r, .06, .012), r, cloudat(h, x, y, n) - .02, .12, .75, .32)
    # shells: small ribbed fans
    for i in range(13):
        x, y = r.random(2)
        a0 = r.random() * TAU
        k = rgb(['f3e3cf', 'e9c4ae', 'dcb49a'][r.integers(3)])
        R = r.uniform(.009, .015)
        for j in np.linspace(-1, 1, 7)[[0, 6, 1, 5, 2, 4, 3]]:
            f.leaf(x + np.cos(a0 + j * .75) * R * .5, y + np.sin(a0 + j * .75) * R * .5, a0 + j * .75, R, R * .42, k * (1.02 - abs(j) * .10), .66, r, 2, 0, .22)
    hh = clamp(f.h)
    c = worn_light(f.c, hh, .18, .10, .006, .02)
    return dict(albedo=clamp(c), height=hh, smooth=clamp(.16 + .06 * rip), metal=np.zeros_like(h), relief=.050, ao_k=.6)
