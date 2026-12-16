"""A wrapped ground canvas: colour + height, onto which blades, leaves, pebbles and twigs are painted one by one."""
import numpy as np
from artlib import *


class Field:
    def __init__(s, c, h):
        s.c, s.h = c.astype(F), h.astype(F)
        s.n = h.shape[0]
        s.k = np.zeros_like(s.h)      # coverage by loose things, for smoothness

    def _put(s, ix, m, col, h, sh, shade):
        c = s.c[ix]
        if shade > 0:
            c = c * (1 - sh * F(shade))[..., None]
        mm = m[..., None]
        s.c[ix] = c * (1 - mm) + col * mm
        s.h[ix] = np.where(m > .5, h, s.h[ix])
        s.k[ix] = np.maximum(s.k[ix], m)

    def blade(s, x, y, a, L, W, c0, c1, bend=0.0, h0=0.0, h1=.3, shade=.3, rib=.10, blunt=.6):
        """x, y root, L, W in tile units, a in image space (Y down); c0 root colour, c1 tip colour"""
        n = s.n
        ca, sa = np.cos(a), np.sin(a)
        Lp, Wp = L * n, max(W * n, 1.2)
        ix, dx, dy = window(n, (x + ca * L / 2) * n, (y + sa * L / 2) * n, Lp * (.5 + abs(bend) * .25) + Wp * 1.5)
        u = (dx * F(ca) + dy * F(sa)) / F(Lp) + F(.5)
        v = dy * F(ca) - dx * F(sa) - F(bend * Lp) * (u * u - F(.25) * 0)
        uu = np.clip(u, 0, 1)
        w = F(Wp * .5) * np.power(np.clip(1 - uu, 0, 1), F(blunt)) * (F(.6) + F(.4) * np.minimum(uu * 5, 1))
        d = w - np.abs(v)
        end = np.clip(np.minimum(u, 1 - u) * F(Lp) + F(.5), 0, 1)
        m = np.clip(d + F(.5), 0, 1) * end
        sh = np.clip((d + F(Wp * .7)) / F(Wp * .7), 0, 1) * np.clip(np.minimum(u + F(.05), F(1.05) - u) * 8, 0, 1)
        q = np.clip(v / np.maximum(w, F(.5)), -1, 1)
        t = uu[..., None]
        col = c0 + (c1 - c0) * t
        col = col * (1 + F(.13) * q * F(np.sign(ca) or 1) * -1 + F(rib) * np.exp(-(q * 4) ** 2))[..., None]
        s._put(ix, m, col, F(h0) + F(h1 - h0) * np.sin(uu * F(1.9)) - F(.02) * q * q, sh, shade)

    def leaf(s, x, y, a, L, W, col, h, r, kind=0, curl=.2, shade=.45, tip=None):
        n = s.n
        ca, sa = np.cos(a), np.sin(a)
        Lp, Wp = L * n, W * n
        ix, dx, dy = window(n, x * n, y * n, Lp * .62 + 2)
        u = (dx * F(ca) + dy * F(sa)) / F(Lp) + F(.5)
        v = (dy * F(ca) - dx * F(sa)) / F(Lp) - F(curl) * (u - u * u) * F(.8) + F(curl * .1)
        uu = np.clip(u, 0, 1)
        w = F(W / L)
        if kind == 0:      # beech
            p = np.power(np.clip(uu * (1 - uu), 0, 1), .62) * 2.35 * w * .5
        elif kind == 1:    # oak
            p = np.power(np.clip(uu * (1 - uu), 0, 1), .55) * 2.1 * w * .5 * (.80 + .34 * np.abs(np.sin(uu * 10.5)))
        else:              # birch
            p = np.power(np.clip(uu, 0, 1), .45) * np.power(1 - uu, .95) * w * 1.15
        d = (p - np.abs(v)) * F(Lp)
        stalk = np.clip(F(Lp * .018 + .6) - np.abs(v) * F(Lp), 0, 1) * ((u > -.16) & (u < .1))
        m = np.maximum(np.clip(d + .5, 0, 1) * ((u > 0) & (u < 1)), stalk)
        q = np.clip(np.abs(v) / np.maximum(p, 1e-4), 0, 1)
        side = np.sign(v)
        sh = np.clip(d / F(Wp * .20) + 1, 0, 1) * step(-.1, .08, u) * step(1.1, .92, u)
        rib = np.exp(-(v * F(Lp) / F(max(Wp * .045, .8))) ** 2)
        sec = step(.72, 1, np.abs(((uu * 6.5 - q * 1.1) % 1) - .5) * 2) * step(0, .15, q) * (1 - q * .6)
        tone = 1 + .10 * side * F(1 if ca >= 0 else -1) * -1 + .22 * rib - .10 * sec - .12 * q ** 4 + (.5 - uu) * .10
        cc = np.broadcast_to(col, m.shape + (3,))
        if tip is not None:
            cc = lerp(cc, np.broadcast_to(tip, cc.shape), clamp(q * .7 + uu * .5 - .35))
        cc = cc * tone[..., None]
        hh = F(h) + F(.06) * (q * q) - F(.04) * rib + F(.05) * np.abs(uu - .5) + F(.012) * sec
        s._put(ix, m, cc, hh, sh, shade)

    def pebble(s, x, y, R, col, r, h0=0.0, tall=.3, asp=.75, shade=.5, flat=.55):
        n = s.n
        Rp = R * n
        ix, dx, dy = window(n, x * n, y * n, Rp * 1.6 + 2)
        a = r.random() * TAU
        ca, sa = F(np.cos(a)), F(np.sin(a))
        u, v = (dx * ca + dy * sa) / F(Rp), (dy * ca - dx * sa) / F(Rp * asp)
        th = np.arctan2(v, u)
        rr = 1 + .09 * np.cos(2 * th + F(r.random() * 6)) + .08 * np.cos(3 * th + F(r.random() * 6)) + .04 * np.cos(5 * th + F(r.random() * 6))
        q = np.hypot(u, v) / rr
        m = np.clip((1 - q) * F(Rp * asp) + .5, 0, 1)
        dome = np.sqrt(np.clip(1 - np.clip((q - F(flat)) / F(1 - flat), 0, 1) ** 2, 0, 1))
        tone = .80 + .22 * dome + (-dy / F(Rp)) * .10 + (-dx / F(Rp)) * .05
        sh = np.clip(1 - (q - 1) * F(2.6), 0, 1) * (q > .8)
        s._put(ix, m, col * tone[..., None], F(h0) + F(tall) * dome, sh, shade)

    def twig(s, x, y, a, L, W, col, r, h=.35, shade=.5):
        n = s.n
        seg = 5
        px, py = x, y
        for i in range(seg):
            a += r.normal(0, .22)
            w = W * (1 - .13 * i)
            ll = L / seg
            ix, dx, dy = window(n, (px + np.cos(a) * ll / 2) * n, (py + np.sin(a) * ll / 2) * n, ll * n * .6 + w * n * 2)
            ca, sa = F(np.cos(a)), F(np.sin(a))
            u = dx * ca + dy * sa
            v = dy * ca - dx * sa
            d = np.hypot(np.maximum(np.abs(u) - F(ll * n * .5), 0), v)
            R = F(w * n * .5)
            m = np.clip(R - d + .5, 0, 1)
            q = np.clip(v / R, -1, 1)
            tone = 1 - .30 * q * F(1 if ca > 0 else -1) + .08 * np.sin(u * .5 + v)
            sh = np.clip(1 - (d - R) / (R * 1.3), 0, 1)
            s._put(ix, m, col * tone[..., None], F(h) + F(.12) * np.sqrt(np.clip(1 - q * q, 0, 1)), sh, shade)
            px += np.cos(a) * ll
            py += np.sin(a) * ll
            if i in (1, 2) and r.random() < .6 and L > W * 14:
                s.twig(px, py, a + r.choice([-1, 1]) * r.uniform(.5, .9), L * .35, W * .6, col, r, h, shade * .8)
