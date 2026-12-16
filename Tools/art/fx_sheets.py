"""Animated effect sheets for Potion Giant, made with a small 2D fluid simulation (numpy + Pillow only).

Writes 8 x 8 frame sheets to Assets/Game/Textures/fx:
  fx_flame.png      one lick of flame: ignites, rises, tears apart            (colour + alpha)
  fx_smoke.png      one puff of smoke / dust / steam / foam, lit from the top (grey + alpha, tint it)
  fx_fireball.png   an explosion: white-hot burst turning into dark smoke     (colour + alpha)
  fx_spark.png      single soft streak for embers, sparks and droplets        (one frame)
Run: python Tools/art/fx_sheets.py [preview folder]
"""
import os
import sys
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "Assets", "Game", "Textures", "fx")
N = 256
FRAMES = 64
yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
U, V = (xx + 0.5) / N, 1.0 - (yy + 0.5) / N          # V up, 0 at the bottom of the frame
kx = np.fft.rfftfreq(N)[None, :] * 2 * np.pi
ky = np.fft.fftfreq(N)[:, None] * 2 * np.pi
K2 = kx * kx + ky * ky
K2[0, 0] = 1.0


def sstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def sample(f, x, y):
    x0, y0 = np.floor(x).astype(np.int32), np.floor(y).astype(np.int32)
    fx, fy = x - x0, y - y0
    x0 %= N
    y0 %= N
    x1, y1 = (x0 + 1) % N, (y0 + 1) % N
    return (f[y0, x0] * (1 - fx) + f[y0, x1] * fx) * (1 - fy) + (f[y1, x0] * (1 - fx) + f[y1, x1] * fx) * fy


def blur(f, s):
    return np.fft.irfft2(np.fft.rfft2(f) * np.exp(-0.5 * K2 * s * s), s=(N, N)).astype(np.float32)


def noise(rng, scale, octaves=4):
    out, amp = np.zeros((N, N), np.float32), 1.0
    for _ in range(octaves):
        n = blur(rng.standard_normal((N, N)).astype(np.float32), scale)
        out += amp * n / (n.std() + 1e-6)
        amp *= 0.5
        scale *= 0.5
    return out / out.std()


def project(u, v, div=None):
    fu, fv = np.fft.rfft2(u), np.fft.rfft2(v)
    d = 1j * kx * fu + 1j * ky * fv
    if div is not None:
        d = d - np.fft.rfft2(div)
    p = -d / K2
    return (np.fft.irfft2(fu - 1j * kx * p, s=(N, N)).astype(np.float32),
            np.fft.irfft2(fv - 1j * ky * p, s=(N, N)).astype(np.float32))


def grad(f):
    return (np.roll(f, -1, 1) - np.roll(f, 1, 1)) * 0.5, (np.roll(f, -1, 0) - np.roll(f, 1, 0)) * 0.5


def confine(u, v, eps):
    _, duy = grad(u)
    dvx, _ = grad(v)
    w = dvx - duy
    gx, gy = grad(np.abs(w))
    m = np.sqrt(gx * gx + gy * gy) + 1e-5
    return u + eps * (gy / m) * w, v - eps * (gx / m) * w


WALL = sstep(0.0, 0.10, np.minimum(np.minimum(U, 1 - U), np.minimum(V, 1 - V))) * 0.12 + 0.88      # nothing leaves the frame


def simulate(seed, source, buoy, cool, eps, drag=0.995, sub=3, dt=1.0, smoke_fade=0.998):
    """source(t, rng) -> (heat, smoke, divergence) added this step, t = 0..1 over the sheet. Velocities in pixels per step."""
    rng = np.random.default_rng(seed)
    u = noise(rng, 18) * 0.25
    v = noise(rng, 18) * 0.25
    T, S = np.zeros((N, N), np.float32), np.zeros((N, N), np.float32)
    frames = []
    for f in range(FRAMES):
        for k in range(sub):
            t = (f + k / sub) / FRAMES
            h, s, d = source(t, rng)
            T = np.maximum(T, h) if h is not None else T
            S = np.maximum(S, s) if s is not None else S
            v -= buoy * T * dt                         # y grows downwards
            u, v = confine(u, v, eps)
            u, v = project(u, v, d)
            x, y = xx - u * dt, yy - v * dt
            nu, nv = sample(u, x, y), sample(v, x, y)
            T, S = sample(T, x, y), sample(S, x, y)
            u, v = nu * drag, nv * drag
            T = np.maximum(0.0, T - cool * (0.25 + T * T)) * 0.997
            S *= smoke_fade
            T *= WALL
            S *= WALL
        frames.append((T.copy(), S.copy()))
    return frames


def ramp(x, stops):
    xs = [s[0] for s in stops]
    return np.stack([np.interp(x, xs, [s[1][c] for s in stops]) for c in range(3)], -1)


def edge():
    d = np.minimum(np.minimum(U, 1 - U), np.minimum(V, 1 - V))
    return sstep(0.0, 0.06, d)


FIRE = [(0.0, (0.28, 0.03, 0.02)), (0.22, (0.72, 0.11, 0.02)), (0.42, (0.98, 0.34, 0.04)), (0.62, (1.0, 0.62, 0.12)),
        (0.80, (1.0, 0.86, 0.38)), (1.0, (1.0, 0.98, 0.82))]


def flame():
    shape = np.exp(-(((U - 0.5) / 0.15) ** 2 + ((V - 0.17) / 0.09) ** 2))

    def src(t, rng):
        k = sstep(0.0, 0.10, t) * (1 - sstep(0.42, 0.62, t))
        if k <= 0.01:
            return None, None, None
        wob = 0.05 * np.sin(t * 37.0) + 0.03 * np.sin(t * 71.0)
        s = np.exp(-(((U - 0.5 - wob * 0.5) / (0.17 + wob)) ** 2 + ((V - 0.19) / 0.10) ** 2))
        n = blur(rng.standard_normal((N, N)).astype(np.float32), 7)
        n = np.clip(0.75 + 0.45 * n / n.std(), 0, 1.3)
        return np.clip(s * n * k * 1.15, 0, 1.15), None, None

    out = []
    for i, (T, _) in enumerate(simulate(5, src, 0.085, 0.0105, 0.17)):
        t = i / (FRAMES - 1)
        T = T * 0.75 + blur(T, 1.2) * 0.25
        # a little posterised: crisp toon tongues instead of a photographic haze
        soft = np.clip(T * 1.08, 0, 1)
        band = np.floor(soft * 6 + 0.5) / 6
        c = ramp(soft * 0.6 + band * 0.4, FIRE)
        a = sstep(0.10, 0.24, T) * (1 - sstep(0.88, 1.0, t)) * edge()
        out.append((c, a))
    return out


def billow(seed, count, frames, place, rough=0.16):
    """A cauliflower cloud of overlapping lumpy balls, z-buffered. place(i, t, rnd) -> (x, y, z, radius) in frame units (0..1).
    Yields per frame: normal (3), depth 0..1 (1 = nearest), crevice 0..1 (1 = deep between balls), coverage, noise."""
    rng = np.random.default_rng(seed)
    fine = noise(rng, 9, 4)
    big = noise(rng, 26, 3)
    rnd = rng.random((count, 8)).astype(np.float32)
    gx, gy = grad(fine)
    for f in range(frames):
        t = f / (frames - 1)
        Z = np.full((N, N), -9.0, np.float32)
        Z2 = np.full((N, N), -9.0, np.float32)
        nrm = np.zeros((N, N, 3), np.float32)
        cov = np.zeros((N, N), np.float32)
        for i in range(count):
            x, y, z, r = place(i, t, rnd[i])
            if r <= 0.004:
                continue
            ox, oy = int(rnd[i, 5] * N), int(rnd[i, 6] * N)
            n = np.roll(np.roll(fine, oy, 0), ox, 1)
            dx, dy = (U - x) / r, (V - y) / r
            d = np.sqrt(dx * dx + dy * dy) * (1 + rough * 0.35 * n)
            inside = d < 1
            zz = z + r * np.sqrt(np.clip(1 - d * d, 0, 1))
            cov = np.maximum(cov, np.clip((1 - d) * r * N / 1.6, 0, 1))
            win = inside & (zz > Z)
            Z2 = np.where(win, Z, np.where(inside & (zz > Z2), zz, Z2))
            Z = np.where(win, zz, Z)
            k = np.sqrt(np.clip(1 - d * d, 0, 1))
            bx = dx - np.roll(np.roll(gx, oy, 0), ox, 1) * rough * 9
            by = dy + np.roll(np.roll(gy, oy, 0), ox, 1) * rough * 9
            nrm[win] = np.stack([bx, by, k + 0.15], -1)[win]
        nrm /= np.sqrt((nrm ** 2).sum(-1, keepdims=True)) + 1e-5
        solid = np.where(Z > -8, Z, 0.0)
        soft = blur(solid, 7)
        crevice = np.clip((soft - solid) * 14 + 0.25, 0, 1)
        yield nrm, solid, crevice, cov, (big - big.min()) / (big.max() - big.min()), t


LIGHT = np.array([-0.42, 0.74, 0.52])


def toon_light(nrm, crevice):
    lam = np.clip((nrm * LIGHT).sum(-1), -0.3, 1)
    soft = 0.5 + 0.5 * lam
    band = np.floor(soft * 5 + 0.5) / 5                  # gentle steps, like the tornado's clouds
    rim = np.clip(1 - nrm[..., 2], 0, 1) ** 3 * 0.10
    return np.clip((soft * 0.55 + band * 0.45) * (1 - 0.55 * crevice) + rim, 0.05, 1.0)


def ease(t, k):
    return 1 - (1 - np.clip(t, 0, 1)) ** k


def smoke():
    def place(i, t, q):
        a, ring = q[0] * 2 * np.pi, np.sqrt(q[1])
        out = 0.06 + 0.20 * ease(t * 1.15, 2.2)
        x = 0.5 + np.cos(a) * ring * out * 1.1
        y = 0.40 + np.sin(a) * ring * out * 0.95 + 0.10 * ease(t, 1.5) + 0.03 * np.sin(q[7] * 6.28 + t * 3)
        r = (0.055 + 0.075 * q[2]) * (0.55 + 0.75 * ease(t * 1.4, 2.0)) * (1.25 - 0.5 * ring)
        return x, y, (q[3] - 0.5) * 0.16 * (1 - ring), r * (1 - 0.45 * sstep(0.55, 1.0, t) * (0.5 + q[4]))

    out = []
    for nrm, z, crev, cov, er, t in billow(4, 46, FRAMES, place, 0.035):
        nrm = np.stack([blur(nrm[..., i], 5) for i in range(3)], -1)
        L = 0.64 + 0.38 * blur(toon_light(nrm, blur(crev, 4) * 0.7), 2)
        cov = sstep(0.12, 0.95, blur(cov, 7))
        k = sstep(0.42, 1.0, t)
        a = cov * sstep(k * 1.15 - 0.16, k * 1.15, er) * (1 - sstep(0.80, 1.0, t)) * edge()
        out.append((np.repeat(L[..., None], 3, -1), a))
    return out


def fireball():
    def place(i, t, q):
        a, ring = q[0] * 2 * np.pi, np.sqrt(q[1])
        out = 0.03 + 0.27 * ease(t * 2.4, 3.0)
        x = 0.5 + np.cos(a) * ring * out * (0.9 + 0.35 * q[7])
        y = 0.42 + np.sin(a) * ring * out * (0.85 + 0.25 * q[7]) + 0.13 * ease(t, 1.4)
        r = (0.06 + 0.085 * q[2]) * (0.35 + 1.0 * ease(t * 3.2, 2.0)) * (1.3 - 0.6 * ring)
        return x, y, (q[3] - 0.5) * 0.2 * (1 - ring), r * (1 - 0.5 * sstep(0.5, 1.0, t) * (0.5 + q[4]))

    out = []
    for nrm, z, crev, cov, er, t in billow(17, 54, FRAMES, place):
        L = toon_light(nrm, crev)
        # The skin cools from the outside: lit tops turn to soot first, the folds between the puffs keep glowing.
        heat = 1.35 - 2.5 * t + 0.75 * crev * (1 - 0.6 * t) + 0.30 * (er - 0.5) - 0.18 * L
        heat = np.clip(heat, 0, 1)
        fire = ramp(heat * 0.6 + np.floor(heat * 6 + 0.5) / 6 * 0.4, FIRE)
        L = blur(L, 2)
        soot = (0.14 + 0.42 * L)[..., None] * np.array([1.0, 0.90, 0.84])
        k = sstep(0.06, 0.34, heat)[..., None]
        c = fire * k + soot * (1 - k)
        e = sstep(0.50, 1.0, t)
        a = cov * sstep(e * 1.15 - 0.16, e * 1.15, er) * (1 - sstep(0.85, 1.0, t)) * edge()
        out.append((c, a))
    return out


def sheet(frames, name, size=2048):
    cell = size // 8
    img = np.zeros((size, size, 4), np.float32)
    for i, (c, a) in enumerate(frames):
        # colour bleeds past the alpha edge, so mipmaps do not get dark rims
        w = np.maximum(a, 1e-4)[..., None]
        fill = np.stack([blur(c[..., k] * w[..., 0], 6) for k in range(3)], -1) / np.maximum(blur(w[..., 0], 6)[..., None], 1e-4)
        m = np.clip(a * 6, 0, 1)[..., None]
        f = np.concatenate([np.clip(c * m + fill * (1 - m), 0, 1), a[..., None]], -1)
        r, q = divmod(i, 8)
        img[r * cell:(r + 1) * cell, q * cell:(q + 1) * cell] = f
    im = Image.fromarray((np.clip(img, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA")
    im.save(os.path.join(OUT, name + ".png"))
    return im


def spark():
    s = 64
    y, x = np.mgrid[0:s, 0:s].astype(np.float32)
    x, y = (x + 0.5) / s * 2 - 1, (y + 0.5) / s * 2 - 1
    r = np.sqrt(x * x + y * y)
    a = np.clip(np.exp(-(r / 0.22) ** 2) + 0.35 * np.exp(-(r / 0.5) ** 2) * (r < 1), 0, 1) * (1 - sstep(0.75, 1.0, r))
    img = np.ones((s, s, 4), np.float32)
    img[..., 3] = a
    Image.fromarray((img * 255 + 0.5).astype(np.uint8), "RGBA").save(os.path.join(OUT, "fx_spark.png"))


def preview(im, path):
    bg = Image.new("RGBA", im.size, (88, 112, 140, 255))
    bg.alpha_composite(im)
    bg.convert("RGB").resize((1024, 1024), Image.LANCZOS).save(path)


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    spark()
    for name, fn in (("fx_flame", flame), ("fx_smoke", smoke), ("fx_fireball", fireball)):
        im = sheet(fn(), name)
        if len(sys.argv) > 1:
            preview(im, os.path.join(sys.argv[1], name + ".png"))
        print(name, "ok")
