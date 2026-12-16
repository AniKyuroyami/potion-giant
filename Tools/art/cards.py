"""Cut-out cards: leaves, pine, grass, flowers, fern, reed. Every leaf and blade is painted on its own,
at twice the final size, then filtered down; colour is bled outward under the transparent area."""
import os
import numpy as np
from PIL import Image
from artlib import *

S = 2048          # painting size
OUTN = 1024       # file size


class Card:
    """premultiplied paint layer with painter's-order stamping; coordinates are 0..1, Y DOWN"""

    def __init__(s, n=S):
        s.n = n
        s.c = np.zeros((n, n, 3), F)
        s.a = np.zeros((n, n), F)

    def box(s, x0, y0, x1, y1):
        n = s.n
        i0, i1 = max(int(x0 * n) - 2, 0), min(int(x1 * n) + 3, n)
        j0, j1 = max(int(y0 * n) - 2, 0), min(int(y1 * n) + 3, n)
        if i1 <= i0 or j1 <= j0:
            return None
        x = ((np.arange(i0, i1) + .5) / n).astype(F)[None, :]
        y = ((np.arange(j0, j1) + .5) / n).astype(F)[:, None]
        return (slice(j0, j1), slice(i0, i1)), x, y

    def put(s, sl, col, m, shade=0.0, shm=None):
        """col (h,w,3), m mask; shm: soft shadow mask laid on what is already there first"""
        if shm is not None:
            s.c[sl] *= (1 - shm * F(shade))[..., None]
        k = m[..., None]
        s.c[sl] = s.c[sl] * (1 - k) + col * k
        s.a[sl] = s.a[sl] * (1 - m) + m

    def leaf(s, x, y, ang, L, W, base, r, shape='oval', curl=0.0, light=1.0, veins=True, shadow=.35, tip=None):
        """leaf with stalk end at x, y pointing along ang (0 = right, pi/2 = UP)"""
        ca, sa = np.cos(ang), -np.sin(ang)
        R = L * 1.15
        b = s.box(min(x, x + ca * L) - W - .01, min(y, y + sa * L) - W - .01,
                  max(x, x + ca * L) + W + .01, max(y, y + sa * L) + W + .01)
        if b is None:
            return
        sl, X, Y = b
        dx, dy = X - F(x), Y - F(y)
        u = (dx * F(ca) + dy * F(sa)) / F(L)
        v = (dy * F(ca) - dx * F(sa)) / F(L)
        v = v - F(curl) * u * (1 - u) * 4 * F(.25)
        uu = np.clip(u, 0, 1)
        w = W / L
        if shape == 'oval':
            prof = np.sqrt(np.clip(uu * (1 - uu), 0, 1)) * 2 * (1 - .35 * uu) * F(w * .62)
        elif shape == 'pointed':
            prof = np.power(np.clip(uu, 1e-5, 1), .6) * np.power(1 - uu, .95) * F(w * 1.05)
        elif shape == 'lobed':
            lob = 1 + .26 * np.abs(np.sin(uu * np.pi * 3.6 + .5)) - .16
            prof = np.sqrt(np.clip(uu * (1 - uu), 0, 1)) * 2 * (.72 + .4 * uu) * lob * F(w * .58)
        else:  # petal
            prof = np.power(np.clip(uu, 1e-5, 1), .7) * np.sqrt(np.clip(1 - uu ** 3, 0, 1)) * F(w * .56)
        d = (prof - np.abs(v)) * F(L * s.n)
        inside = (u > -.0) & (u < 1.0)
        m = np.clip(d * .8 + .5, 0, 1) * inside
        q = np.clip(np.abs(v) / np.maximum(prof, 1e-4), 0, 1)
        side = np.where(v > 0, 1, -1) * F(1 if sa * 0 + ca > 0 else -1)
        col = np.broadcast_to(base, m.shape + (3,)) * F(light)
        tone = 1 + .13 * side + (uu - .5) * F(.28) - .18 * q ** 3
        col = col * tone[..., None]
        if tip is not None:
            col = lerp(col, np.broadcast_to(tip, col.shape), clamp((uu - .45) * 1.2) * .6)
        if veins:
            rib = np.exp(-(v * F(L * s.n) / F(max(W * s.n * .035, .9))) ** 2)
            sv = np.abs(((uu * 7 - q * 1.3) % 1) - .5) * 2
            sec = step(.8, 1.0, sv) * (1 - q) * step(0, .2, q)
            col = col * (1 + .28 * rib * (1 - uu * .6) + .10 * sec)[..., None]
        edge = np.clip(1 - d / F(max(W * s.n * .05, 1.2)), 0, 1) * (side > 0)
        col = col * (1 + .16 * edge)[..., None]
        sh = np.clip(d / F(max(W * s.n * .22, 2)) + 1, 0, 1) * step(-.12, .1, u) * step(1.15, .9, u)
        s.put(sl, col, m, shadow, sh)

    def blade(s, x, y, ang, L, W, c0, c1, bend=0.0, shadow=.3, rib=.12, taper=1.0, steps=26, round_tip=False):
        """tapered curved blade, root at x, y; bend in radians along the length (+ = counter-clockwise)"""
        t = np.linspace(0, 1, steps)
        a = ang + bend * t ** 1.4
        dx, dy = np.cos(a), -np.sin(a)
        px = x + np.concatenate([[0], np.cumsum((dx[1:] + dx[:-1]) * .5)]) * L / (steps - 1)
        py = y + np.concatenate([[0], np.cumsum((dy[1:] + dy[:-1]) * .5)]) * L / (steps - 1)
        for i in range(steps - 1):
            ax, ay, bx, by = px[i], py[i], px[i + 1], py[i + 1]
            b = s.box(min(ax, bx) - W, min(ay, by) - W, max(ax, bx) + W, max(ay, by) + W)
            if b is None:
                continue
            sl, X, Y = b
            ex, ey = bx - ax, by - ay
            l2 = ex * ex + ey * ey + 1e-12
            q = ((X - F(ax)) * F(ex) + (Y - F(ay)) * F(ey)) / F(l2)
            qq = np.clip(q, 0, 1)
            lat = ((Y - F(ay)) * F(ex) - (X - F(ax)) * F(ey)) / F(np.sqrt(l2))
            dist = np.hypot(X - F(ax) - qq * F(ex), Y - F(ay) - qq * F(ey))
            tt = (i + qq) / (steps - 1)
            if round_tip:
                wd = F(W * .5) * np.sqrt(np.clip(1 - tt ** 6, 0, 1))
            else:
                wd = F(W * .5) * np.power(np.clip(1 - tt, 0, 1), F(.75 * taper)) * (F(.65) + F(.35) * step(0, .25, tt))
            m = np.clip((wd - dist) * F(s.n) + .5, 0, 1) * np.clip(wd * F(s.n) * 1.5, 0, 1)
            col = c0 + (c1 - c0) * tt[..., None]
            k = np.clip(lat / np.maximum(wd, 1e-5), -1, 1)
            col = col * (1 - F(.16) * k * np.sign(ex + 1e-6) + F(rib) * np.exp(-(k * 5) ** 2))[..., None]
            s.put(sl, col, m)

    def finish(s, name, out, preview):
        a = s.a
        im = np.concatenate([s.c, a[..., None]], -1)          # premultiplied
        k = s.n // OUTN
        im = im.reshape(OUTN, k, OUTN, k, 4).mean((1, 3))
        al = im[..., 3]
        col = im[..., :3] / np.maximum(al, 1e-4)[..., None]
        al = clamp((al - .04) / .92)
        col = bleed(col, al)
        rgba = np.concatenate([np.clip(col, 0, 1), al[..., None]], -1)
        save_rgb(rgba, os.path.join(out, name + '_albedo.png'))
        if preview:
            bg = np.full((OUTN, OUTN, 3), .0, F) + rgb('7fa6c4')
            v = lerp(bg, col, al)
            hard = lerp(bg, col, (al > .4).astype(F))
            two = np.concatenate([v, hard], 1)
            save_rgb(two, os.path.join(preview, name + '_card.png'))
            save_rgb(col, os.path.join(preview, name + '_bleed.png'))
        vis = al > .5
        return 'cover %.0f%%  lin lum %.2f' % (vis.mean() * 100, (to_lin(col)[vis] @ np.array([.2126, .7152, .0722], F)).mean())


def bleed(col, al):
    """push-pull: fill transparent texels with the colour of the nearest painted ones"""
    c = [col * al[..., None]]
    w = [al.copy()]
    while w[-1].shape[0] > 1:
        n = w[-1].shape[0] // 2
        c.append(c[-1].reshape(n, 2, n, 2, 3).mean((1, 3)))
        w.append(w[-1].reshape(n, 2, n, 2).mean((1, 3)))
    f = c[-1] / np.maximum(w[-1], 1e-6)[..., None]
    for i in range(len(w) - 2, -1, -1):
        n = w[i].shape[0]
        im = Image.fromarray
        ups = np.stack([np.asarray(im(f[..., k]).resize((n, n), Image.BILINEAR)) for k in range(3)], -1)
        k = np.clip(w[i], 0, 1)[..., None]
        k = np.clip(k * (1.0 if i else 4.0), 0, 1)
        own = c[i] / np.maximum(w[i], 1e-6)[..., None]
        f = ups * (1 - k) + own * k
    return f


G_DARK, G_MID, G_LIGHT, G_WARM = rgb('3f6a2a'), rgb('6a9a3c'), rgb('9cc455'), rgb('b9c95a')


def jit(c, r, k=.06):
    return np.clip(c * (1 + r.normal(0, k)) + r.normal(0, k * .25, 3), 0, 1).astype(F)


def leaf_cluster(c, r):
    pass


def make(name, out, preview, quick):
    c = Card(1024 if quick else S)
    r = np.random.default_rng(sum(map(ord, name)))
    if quick:
        if 'leaf' in name or name == 'pine_branch':
            for i in range(160):
                a, d = r.random() * TAU, np.sqrt(r.random()) * .36
                k = i / 160
                c.leaf(.5 + np.cos(a) * d, .5 - np.sin(a) * d, a + r.normal(0, .5), .14, .07,
                       jit(G_DARK + (G_LIGHT - G_DARK) * k, r), r)
        else:
            for i in range(40):
                c.blade(.5 + r.normal(0, .09), 1.0, np.pi / 2 + r.normal(0, .3), r.uniform(.5, .9), .035,
                        jit(G_DARK, r), jit(G_LIGHT, r), r.normal(0, .5))
            if 'flower' in name:
                p = dict(white='f4f1e6', yellow='f3cd45', violet='9a72cf')[name[7:]]
                for i in range(6):
                    fx, fy = .5 + r.normal(0, .18), .3 + r.normal(0, .1)
                    for k in range(8):
                        c.leaf(fx, fy, k * TAU / 8, .07, .04, rgb(p), r, 'petal')
        return c.finish(name, out, preview)
    globals()[name](c, r)
    return c.finish(name, out, preview)
