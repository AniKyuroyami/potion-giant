"""Texture painting toolkit for Potion Giant (numpy + Pillow only).

Conventions
- Arrays are float32, shape (n, n) or (n, n, 3), row 0 is the TOP of the picture (V = 1).
- X, Y are in tile units 0..1, X to the right, Y DOWN. Everything wraps, so every result tiles.
- Colours are sRGB values 0..1 ("paint space"): we mix like a painter, not like a renderer.
"""
import os
import numpy as np
from PIL import Image

F = np.float32
TAU = float(2 * np.pi)


# ---------------------------------------------------------------- basics
def rgb(h):
    h = h.lstrip('#')
    return np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)], F)


def grid(n):
    a = (np.arange(n, dtype=F) + F(0.5)) / F(n)
    return np.broadcast_to(a[None, :], (n, n)), np.broadcast_to(a[:, None], (n, n))


def clamp(a, lo=0.0, hi=1.0):
    return np.clip(a, F(lo), F(hi))


def step(a, b, x):
    """smoothstep; a may be larger than b for a falling edge"""
    t = np.clip((x - F(a)) / F(b - a), 0, 1)
    return t * t * (3 - 2 * t)


def lerp(a, b, t):
    if np.ndim(t) == 2 and (np.ndim(a) in (1, 3) or np.ndim(b) in (1, 3)):
        t = t[..., None]
    return a + (b - a) * t


def norm(a, lo=0.0, hi=1.0, clip=0.0):
    """rescale to lo..hi; clip = fraction of outliers ignored at both ends"""
    if clip > 0:
        s = a[::4, ::4]
        mn, mx = np.quantile(s, clip), np.quantile(s, 1 - clip)
        a = np.clip(a, mn, mx)
    else:
        mn, mx = a.min(), a.max()
    return ((a - mn) / F(max(mx - mn, 1e-9)) * F(hi - lo) + F(lo)).astype(F)


def ramp(t, stops):
    """gradient map: stops = [(position, '#hex' or rgb), ...]"""
    p = np.array([s[0] for s in stops], F)
    c = np.array([rgb(s[1]) if isinstance(s[1], str) else s[1] for s in stops], F)
    return np.stack([np.interp(t, p, c[:, k]).astype(F) for k in range(3)], -1)


def lum(c):
    return c[..., 0] * F(.3) + c[..., 1] * F(.59) + c[..., 2] * F(.11)


def saturate(c, s):
    l = lum(c)[..., None]
    return l + (c - l) * (s[..., None] if np.ndim(s) == 2 else F(s))


def overlay(c, m, k=1.0):
    """m around 0.5 is neutral"""
    m = m[..., None] if m.ndim == 2 else m
    o = np.where(c < .5, 2 * c * m, 1 - 2 * (1 - c) * (1 - m))
    return lerp(c, o, F(k) if np.ndim(k) == 0 else k)


def shift_hue(c, warm, k=0.08):
    """warm: -1 (cool) .. 1 (warm)"""
    w = warm[..., None] * F(k) if np.ndim(warm) == 2 else F(warm * k)
    return c * (1 + w * np.array([1.0, 0.15, -1.1], F))


def to_srgb(x):
    x = np.clip(x, 0, 1)
    return np.where(x <= .0031308, x * 12.92, 1.055 * np.power(np.maximum(x, 1e-8), 1 / 2.4) - .055).astype(F)


def to_lin(x):
    x = np.clip(x, 0, 1)
    return np.where(x <= .04045, x / 12.92, np.power((x + .055) / 1.055, 2.4)).astype(F)


# ---------------------------------------------------------------- frequency domain
def _freq(n):
    return np.fft.fftfreq(n).astype(F)[:, None], np.fft.rfftfreq(n).astype(F)[None, :]


def blur(a, sx, sy=None):
    """periodic gaussian blur, sigma in pixels (separate x and y allowed)"""
    sy = sx if sy is None else sy
    if a.ndim == 3:
        return np.stack([blur(a[..., k], sx, sy) for k in range(a.shape[2])], -1)
    fy, fx = _freq(a.shape[0])
    g = np.exp(-2 * np.pi ** 2 * ((fx * sx) ** 2 + (fy * sy) ** 2)).astype(F)
    return np.fft.irfft2(np.fft.rfft2(a) * g, s=a.shape).astype(F)


def dir_blur(a, length, angle, across=0.6):
    """periodic gaussian smear along a direction (angle in radians, image space)"""
    if a.ndim == 3:
        return np.stack([dir_blur(a[..., k], length, angle, across) for k in range(3)], -1)
    fy, fx = _freq(a.shape[0])
    c, s = np.cos(angle), np.sin(angle)
    g = np.exp(-2 * np.pi ** 2 * (((fx * c + fy * s) * length) ** 2 + ((fy * c - fx * s) * across) ** 2)).astype(F)
    return np.fft.irfft2(np.fft.rfft2(a) * g, s=a.shape).astype(F)


def cloud(n, size, seed, octaves=1.0, sx=1.0, sy=1.0):
    """smooth periodic noise, zero mean, unit variance. size = feature size as a fraction of the tile.
    octaves > 1 adds finer detail (fractal); sx, sy stretch the features."""
    r = np.random.default_rng(seed)
    w = np.fft.rfft2(r.standard_normal((n, n)).astype(F))
    fy, fx = _freq(n)
    fy, fx = fy * n, fx * n
    q = np.sqrt((fx * sx) ** 2 + (fy * sy) ** 2) * size
    g = np.zeros_like(q)
    amp, k = 1.0, 1.0
    for o in range(int(np.ceil(octaves))):
        part = min(1.0, octaves - o)
        band = np.exp(-((q / k - 1) ** 2) * 3.0) / max(np.sqrt(k / size), 1e-3)
        g += (amp * part) * band
        amp *= .55 * k / max(k, 1e-6)
        k *= 2
    g[0, 0] = 0
    a = np.fft.irfft2(w * g.astype(F), s=(n, n)).astype(F)
    return a / (a.std() + F(1e-9))


def up(a, n):
    """periodic band-limited upsample to n x n"""
    m = a.shape[0]
    if m == n:
        return a
    if a.ndim == 3:
        return np.stack([up(a[..., k], n) for k in range(a.shape[2])], -1)
    X, Y = grid(n)
    return sample(a, X, Y)


# ---------------------------------------------------------------- sampling and noise at arbitrary coordinates
def sample(a, X, Y):
    """bilinear wrapped lookup, X, Y in tile units"""
    h, w = a.shape[:2]
    x = X * w - F(.5)
    y = Y * h - F(.5)
    x0 = np.floor(x)
    y0 = np.floor(y)
    fx, fy = (x - x0).astype(F), (y - y0).astype(F)
    x0 = x0.astype(np.int32) % w
    y0 = y0.astype(np.int32) % h
    x1, y1 = (x0 + 1) % w, (y0 + 1) % h
    if a.ndim == 3:
        fx, fy = fx[..., None], fy[..., None]
    return (a[y0, x0] * (1 - fx) + a[y0, x1] * fx) * (1 - fy) + (a[y1, x0] * (1 - fx) + a[y1, x1] * fx) * fy


def perlin(X, Y, fx, fy, seed):
    """periodic gradient noise with fx x fy cells per tile, about -1..1"""
    r = np.random.default_rng(seed)
    a = r.random((fy, fx)) * TAU
    gx, gy = np.cos(a).astype(F), np.sin(a).astype(F)
    x, y = X * fx, Y * fy
    x0, y0 = np.floor(x), np.floor(y)
    dx, dy = (x - x0).astype(F), (y - y0).astype(F)
    ix, iy = x0.astype(np.int32) % fx, y0.astype(np.int32) % fy
    jx, jy = (ix + 1) % fx, (iy + 1) % fy
    u = dx * dx * dx * (dx * (dx * 6 - 15) + 10)
    v = dy * dy * dy * (dy * (dy * 6 - 15) + 10)
    a00 = gx[iy, ix] * dx + gy[iy, ix] * dy
    a10 = gx[iy, jx] * (dx - 1) + gy[iy, jx] * dy
    a01 = gx[jy, ix] * dx + gy[jy, ix] * (dy - 1)
    a11 = gx[jy, jx] * (dx - 1) + gy[jy, jx] * (dy - 1)
    t = a00 + (a10 - a00) * u
    return (t + ((a01 + (a11 - a01) * u) - t) * v) * F(1.5)


def fbm(X, Y, fx, fy, seed, oct=4, gain=.5, ridged=False):
    s, amp, tot = 0, 1.0, 0.0
    for o in range(oct):
        p = perlin(X, Y, fx << o, fy << o, seed + o * 17)
        if ridged:
            p = 1 - 2 * np.abs(p)
        s = s + p * F(amp)
        tot += amp
        amp *= gain
    return (s / F(tot)).astype(F)


def warp(X, Y, amt, size, seed, oct=2):
    """domain warp: returns shifted X, Y; amt and size in tile units"""
    f = max(1, int(round(1 / size)))
    return (X + fbm(X, Y, f, f, seed, oct) * F(amt)).astype(F), (Y + fbm(X, Y, f, f, seed + 91, oct) * F(amt)).astype(F)


# ---------------------------------------------------------------- cells
def relax(pts, aspect=1.0, it=6, res=256, seed=0):
    """Lloyd relaxation of periodic points (n, 2) in 0..1 so that stones pack evenly"""
    X, Y = grid(res)
    P = pts.copy()
    for _ in range(it):
        best = np.full((res, res), 9.0, F)
        idx = np.zeros((res, res), np.int32)
        for i, (px, py) in enumerate(P):
            dx = X - px
            dx = dx - np.round(dx)
            dy = Y - py
            dy = (dy - np.round(dy)) * aspect
            d = dx * dx + dy * dy
            m = d < best
            best = np.where(m, d, best)
            idx[m] = i
        for i in range(len(P)):
            m = idx == i
            if not m.any():
                continue
            dx = X[m] - P[i, 0]
            dx = dx - np.round(dx)
            dy = Y[m] - P[i, 1]
            dy = dy - np.round(dy)
            P[i] = (P[i] + [dx.mean(), dy.mean()]) % 1
    return P


def cells(X, Y, pts, aspect=1.0, k=0.0, near=12):
    """Voronoi over periodic points. Returns id, distance to the cell border (tile units; rounded corners
    when k > 0), dx, dy to the cell centre and F1. Works on any warped X, Y."""
    X = X - np.floor(X)
    Y = Y - np.floor(Y)
    n = len(pts)
    A = np.array([1.0, aspect], F)
    # per point: nearest neighbours including wrapped copies
    off = np.array([[i, j] for i in (-1, 0, 1) for j in (-1, 0, 1)], F)
    allp = (pts[None, :, :] + off[:, None, :]).reshape(-1, 2).astype(F)
    base = np.tile(np.arange(n), 9)
    best = np.full(X.shape, 99.0, F)
    who = np.zeros(X.shape, np.int32)
    G = 16  # coarse acceleration grid
    bx = np.minimum((X * G).astype(np.int32), G - 1)
    by = np.minimum((Y * G).astype(np.int32), G - 1)
    key = by * G + bx
    order = np.argsort(key.ravel(), kind='stable')
    ks = key.ravel()[order]
    starts = np.searchsorted(ks, np.arange(G * G + 1))
    Xr, Yr = X.ravel(), Y.ravel()
    ID = np.zeros(X.size, np.int32)
    E = np.zeros(X.size, F)
    DX = np.zeros(X.size, F)
    DY = np.zeros(X.size, F)
    F1 = np.zeros(X.size, F)
    for g in range(G * G):
        sel = order[starts[g]:starts[g + 1]]
        if len(sel) == 0:
            continue
        cx, cy = (g % G + .5) / G, (g // G + .5) / G
        d = np.hypot((allp[:, 0] - cx), (allp[:, 1] - cy) * aspect)
        # every point that can matter to this block
        m = np.argsort(d)[:max(near, int(near * 2.0))]
        P = allp[m] * A
        x = Xr[sel][:, None]
        y = (Yr[sel] * F(aspect))[:, None]
        ddx = x - P[None, :, 0]
        ddy = y - P[None, :, 1]
        d2 = ddx * ddx + ddy * ddy
        i = d2.argmin(1)
        r = np.arange(len(sel))
        C = P[i]
        f1 = d2[r, i]
        vx = P[None, :, 0] - C[:, None, 0]
        vy = P[None, :, 1] - C[:, None, 1]
        L = np.sqrt(vx * vx + vy * vy)
        L[r, i] = 1
        b = (d2 - f1[:, None]) / (2 * L)
        b[r, i] = 9
        if k > 0:
            mn = b.min(1)
            e = mn - F(k) * np.log(np.exp(-(b - mn[:, None]) / F(k)).sum(1))
        else:
            e = b.min(1)
        ID[sel] = base[m][i]
        E[sel] = e
        DX[sel] = ddx[r, i]
        DY[sel] = ddy[r, i] / aspect
        F1[sel] = np.sqrt(f1)
    s = X.shape
    return ID.reshape(s), E.reshape(s), DX.reshape(s), DY.reshape(s), F1.reshape(s)


def jitter_points(fx, fy, jit, seed, hexa=True):
    r = np.random.default_rng(seed)
    p = []
    for j in range(fy):
        for i in range(fx):
            p.append([(i + .5 + (.5 * (j % 2) if hexa else 0) + (r.random() - .5) * jit) / fx % 1,
                      (j + .5 + (r.random() - .5) * jit) / fy % 1])
    return np.array(p, np.float64)


def pick(ids, table):
    return np.asarray(table, F)[ids]


# ---------------------------------------------------------------- height to everything
def slopes(h):
    """dh/dx and dh/dy (image space) per pixel, wrapped"""
    gx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * F(.5)
    gy = (np.roll(h, -1, 0) - np.roll(h, 1, 0)) * F(.5)
    return gx, gy


def normal_from(h, relief, tile):
    """h * relief metres over a tile of `tile` metres -> tangent normal (+Y up)"""
    k = F(relief * h.shape[0] / tile)
    gx, gy = slopes(h)
    nx, ny = -gx * k, gy * k
    l = 1 / np.sqrt(nx * nx + ny * ny + 1)
    return np.stack([nx * l, ny * l, l], -1)


def occlusion(h, relief, tile, strength=1.0, radii=(0.004, 0.012, 0.035)):
    """soft ambient occlusion: how far a point sits below its surroundings"""
    n = h.shape[0]
    ao = np.ones_like(h)
    for r in radii:
        s = max(r * n, .7)
        below = np.maximum(blur(h, s) - h, 0) * F(relief / (r * tile))
        ao *= 1 / (1 + below * F(1.6 * strength))
    return clamp(ao)


def curvature(h, r):
    """positive on edges and bumps, negative in cracks; r = fraction of the tile; unit-ish range"""
    c = h - blur(h, max(r * h.shape[0], .7))
    return c / (np.abs(c).mean() * 4 + F(1e-6))


# ---------------------------------------------------------------- paint
def kuwahara(c, r, sharp=6.0):
    """painterly filter: every pixel takes the colour of its calmest neighbourhood (8 sectors, periodic)"""
    n = c.shape[0]
    l = lum(c)
    fc = [np.fft.rfft2(c[..., k]) for k in range(3)] + [np.fft.rfft2(l), np.fft.rfft2(l * l)]
    y = np.fft.fftfreq(n)[:, None] * n
    x = np.fft.fftfreq(n)[None, :] * n
    out = np.zeros_like(c)
    tot = np.zeros((n, n), F)
    d2 = (x * x + y * y) / (r * r)
    for s in range(8):
        a = s * TAU / 8
        px, py = np.cos(a), np.sin(a)
        ang = np.arctan2(x * py - y * px, x * px + y * py)
        w = np.exp(-d2 * 2.0) * np.exp(-(ang / .55) ** 2)
        w[0, 0] = 1
        w = np.fft.rfft2((w / w.sum()).astype(F))
        m = [np.fft.irfft2(f * w, s=(n, n)).astype(F) for f in fc]
        var = np.maximum(m[4] - m[3] * m[3], 0)
        q = 1 / (1e-5 + np.power(var + F(1e-6), F(sharp * .25)) * F(1e3))
        for k in range(3):
            out[..., k] += m[k] * q
        tot += q
    return out / tot[..., None]


def window(n, x, y, r):
    """wrapped pixel window around (x, y) pixels: index arrays and local coordinates (Y down)"""
    x0, y0 = int(np.floor(x - r)), int(np.floor(y - r))
    s = int(np.ceil(2 * r)) + 2
    ix = np.arange(x0, x0 + s)
    iy = np.arange(y0, y0 + s)
    return np.ix_(iy % n, ix % n), (ix + .5 - x).astype(F)[None, :], (iy + .5 - y).astype(F)[:, None]


def strokes(c, length, width, count, seed, angle=None, jitter=.03, spread=.35, opacity=.85, bristle=.5):
    """repaint a picture with brush strokes that pick up its own colours.
    angle: field in radians (image space) or a number."""
    n = c.shape[0]
    r = np.random.default_rng(seed)
    src = blur(c, max(width * .3, .7))
    out = c.copy()
    xs, ys = r.random(count) * n, r.random(count) * n
    an = r.normal(0, spread, count)
    ln = length * r.uniform(.6, 1.4, count)
    wd = width * r.uniform(.6, 1.35, count)
    jt = r.normal(0, jitter, (count, 1)) + r.normal(0, jitter * .35, (count, 3))
    ph = r.random(count) * 100
    cur = r.normal(0, .25, count)
    for i in range(count):
        px, py = int(xs[i]) % n, int(ys[i]) % n
        a = an[i] + (0 if angle is None else (angle[py, px] if np.ndim(angle) else angle))
        ca, sa = np.cos(a), np.sin(a)
        L, W = ln[i], wd[i]
        ix, dx, dy = window(n, xs[i], ys[i], L * .5 + W)
        u = (dx * ca + dy * sa) / F(L * .5)
        v = (dy * ca - dx * sa) / F(W * .5)
        v = v + F(cur[i] * L / W * .5) * (u * u - F(.4))
        m = np.clip((1 - np.abs(v)) * F(W * .35), 0, 1) * np.clip((1 - np.abs(u)) * F(L * .12), 0, 1)
        b = np.sin(v * 7 + ph[i]) * F(.5) + np.sin(v * 17 + ph[i] * 3) * F(.5)
        m = m * F(opacity) * np.clip(1 - F(bristle) * (u * F(.5) + F(.5)) * (b * F(.5) + F(.5)) * F(1.3), 0, 1)
        col = src[py, px] * (1 + jt[i]).astype(F) + b[..., None] * F(.012)
        m = m[..., None]
        out[ix] = out[ix] * (1 - m) + col * m
    return out


def segment_max(M, n, ax, ay, bx, by, w0, w1, v=1.0, soft=1.0):
    """draw a tapered line into a mask by maximum; pixels, wrapped; V-shaped profile when soft = 0"""
    L = float(np.hypot(bx - ax, by - ay)) + 1e-6
    w = max(w0, w1) + 1
    ix, dx, dy = window(n, (ax + bx) / 2, (ay + by) / 2, L / 2 + w)
    ex, ey = (bx - ax) / L, (by - ay) / L
    u = np.clip((dx * F(ex) + dy * F(ey)) / F(L) + F(.5), 0, 1)
    d = np.hypot(dx + F((bx - ax) * .5) - u * F(bx - ax), dy + F((by - ay) * .5) - u * F(by - ay))
    ww = F(w0) + F(w1 - w0) * u
    m = np.clip(1 - d / np.maximum(ww, F(.35)), 0, 1)
    if soft:
        m = np.clip(m * 2, 0, 1)
    M[ix] = np.maximum(M[ix], m * F(v))


def crack_lines(n, count, length, width, seed, angle=None, wild=.5, branch=.16, soft=0.0, mask=None):
    """hand-drawn branching cracks. length, width in tile units; angle = main direction or None.
    Returns 0..1 (1 = bottom of the crack)."""
    r = np.random.default_rng(seed)
    M = np.zeros((n, n), F)

    def walk(x, y, a, L, w, depth):
        st = max(6.0, n * .006)
        steps = max(3, int(L * n / st))
        home = a
        for i in range(steps):
            t = i / steps
            a += r.normal(0, wild * .55) + (home - a) * .22
            s = st * r.uniform(.6, 1.5)
            nx, ny = x + np.cos(a) * s, y + np.sin(a) * s
            if mask is not None and mask[int(ny) % n, int(nx) % n] < .5:
                return
            prof = lambda q: w * n * (1 - q) ** .7 * (.55 + .45 * min(1, q * 8)) * r.uniform(.7, 1.2)
            segment_max(M, n, x, y, nx, ny, prof(t), prof(min(t + 1 / steps, 1)), 1.0, soft)
            x, y = nx, ny
            if depth < 2 and r.random() < branch:
                walk(x, y, a + r.choice([-1, 1]) * r.uniform(.5, 1.1), L * (1 - t) * r.uniform(.3, .7), w * (1 - t) * .7, depth + 1)

    for _ in range(count):
        a = r.random() * TAU if angle is None else angle + r.normal(0, .25) + (np.pi if r.random() < .5 else 0)
        walk(r.random() * n, r.random() * n, a, length * r.uniform(.5, 1.4), width * r.uniform(.6, 1.3), 0)
    return M


# ---------------------------------------------------------------- output
def save_rgb(a, path):
    Image.fromarray((np.clip(a, 0, 1) * 255 + .5).astype(np.uint8)).save(path, compress_level=6)


def light(albedo, nrm, ao, smooth, metal, sun=(-.55, .6, .58), tile2=True, size=None):
    """simple lit preview: warm sun, cool sky, ao, blinn highlight. Returns sRGB."""
    s = np.array(sun, F)
    s /= np.linalg.norm(s)
    a = to_lin(albedo)
    nl = np.clip(nrm @ s, 0, 1)
    sky = (nrm[..., 1] * F(.25) + F(.75)) * ao
    h = s + np.array([0, 0, 1], F)
    h /= np.linalg.norm(h)
    p = np.exp2(smooth * 9 + 1)
    sp = np.power(np.clip(nrm @ h, 1e-4, 1), p) * (p + 2) / 8 * np.clip(nl * 4, 0, 1)
    f0 = lerp(np.full(3, .04, F), a, metal)
    dif = a * (1 - metal[..., None])
    c = dif * (nl[..., None] * np.array([2.3, 2.05, 1.65], F) + sky[..., None] * np.array([.42, .5, .64], F))
    c = c + f0 * (sp * ao)[..., None] * F(2) + f0 * metal[..., None] * sky[..., None] * np.array([.8, .85, .9], F)
    c = c / (1 + c * F(.22)) * F(1.05)
    return to_srgb(c)
