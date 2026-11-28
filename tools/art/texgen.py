"""Seamless texture helpers and original procedural generators for the unit detail atlas (DEV_GUIDE "Texture library
and detail atlas"). numpy + PIL only; every array is float32 HxW in [0,1], periodic (tiles in x and y).

A generator returns a dict {R: albedo detail, G: height, B: cavity, A: mask} at 1024 px; all are seeded and
deterministic. The builder (build_detail_atlas.py) normalises and downsamples them; parameters live in
detail_manifest.json.
"""
import numpy as np
from PIL import Image, ImageDraw

N = 1024


# ---------------------------------------------------------------- periodic helpers
def blur(a, s):
    """Gaussian blur with wrap-around (FFT), sigma s px."""
    if s <= 0:
        return a
    fy, fx = np.fft.fftfreq(a.shape[0])[:, None], np.fft.rfftfreq(a.shape[1])[None, :]
    g = np.exp(-2 * (np.pi * s) ** 2 * (fx * fx + fy * fy))
    return np.fft.irfft2(np.fft.rfft2(a) * g, a.shape).astype(np.float32)


def noise(seed, beta=2.0, ax=1.0, ay=1.0, n=N, lo=2.0):
    """Periodic fractal noise (spectral synthesis), mean 0 std 1; ax/ay > 1 stretches it along x/y."""
    r = np.random.default_rng(seed)
    fy, fx = np.fft.fftfreq(n)[:, None] * n, np.fft.rfftfreq(n)[None, :] * n
    f = np.sqrt((fx / ax) ** 2 + (fy / ay) ** 2)
    amp = 1 / np.maximum(f, lo) ** (beta / 2)
    amp[0, 0] = 0
    sp = (r.standard_normal(amp.shape) + 1j * r.standard_normal(amp.shape)) * amp
    a = np.fft.irfft2(sp, (n, n))
    return ((a - a.mean()) / (a.std() + 1e-9)).astype(np.float32)


def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def cavity(h, r=6, k=6.0):
    """1 = open, darker where the surface is below its neighbourhood (seams, recesses)."""
    return np.clip(1 - k * np.maximum(blur(h, r) - h, 0), 0, 1)


def height_from_normal(nrm):
    """GL normal map (HxWx3 in [0,1]) -> height (periodic Poisson solve), unnormalised."""
    n = nrm * 2 - 1
    nz = np.maximum(n[..., 2], 0.2)
    gx, gy = -n[..., 0] / nz, n[..., 1] / nz  # dh/dx, dh/d(row) for the GL (green-up) convention
    hgt, wid = gx.shape
    kx = np.exp(2j * np.pi * np.fft.fftfreq(wid))[None, :] - 1
    ky = np.exp(2j * np.pi * np.fft.fftfreq(hgt))[:, None] - 1
    den = np.abs(kx) ** 2 + np.abs(ky) ** 2
    den[0, 0] = 1
    H = (np.conj(kx) * np.fft.fft2(gx) + np.conj(ky) * np.fft.fft2(gy)) / den
    H[0, 0] = 0
    return np.real(np.fft.ifft2(H)).astype(np.float32)


def seam_score(a):
    """Jump across the wrap edges / mean jump between neighbours (1 = invisible seam)."""
    inner = (np.abs(np.diff(a, axis=0)).mean() + np.abs(np.diff(a, axis=1)).mean()) / 2 + 1e-6
    edge = (np.abs(a[0] - a[-1]).mean() + np.abs(a[:, 0] - a[:, -1]).mean()) / 2
    return float(edge / inner)


def tileable(chans):
    """Make channels tile: cross-fade each with itself rolled by half, variance-preserving weights."""
    h, w = chans[0].shape
    wy, wx = np.sin(np.pi * (np.arange(h) + .5) / h) ** 2, np.sin(np.pi * (np.arange(w) + .5) / w) ** 2
    t = np.sqrt(np.outer(wy, wx)).astype(np.float32)
    out = []
    for a in chans:
        b = np.roll(a, (h // 2, w // 2), (0, 1))
        m = a.mean()
        out.append(m + ((a - m) * t + (b - m) * (1 - t)) / np.sqrt(t * t + (1 - t) ** 2))
    return out


def down2(a):
    return a.reshape(a.shape[0] // 2, 2, a.shape[1] // 2, 2).mean((1, 3))


def fit(a, mean, std, lo=0.0, hi=1.0):
    return np.clip(mean + (a - a.mean()) / (a.std() + 1e-9) * std, lo, hi).astype(np.float32)


class Canvas:
    """PIL drawing with wrap-around: every primitive is drawn 9 times (offsets of +-n), so strokes cross the edges."""

    def __init__(self, n=N, scale=1):
        self.n, self.s = n, scale
        self.im = Image.new("F", (n * scale, n * scale), 0.0)
        self.d = ImageDraw.Draw(self.im)

    def _each(self, pts):
        for ox in (-self.n, 0, self.n):
            for oy in (-self.n, 0, self.n):
                yield [((x + ox) * self.s, (y + oy) * self.s) for x, y in pts]

    def line(self, pts, w, v=1.0):
        for p in self._each(pts):
            self.d.line(p, fill=v, width=max(1, int(w * self.s)), joint="curve")
            for x, y in (p[0], p[-1]):
                r = w * self.s / 2
                self.d.ellipse((x - r, y - r, x + r, y + r), fill=v)

    def poly(self, pts, v=1.0):
        for p in self._each(pts):
            self.d.polygon(p, fill=v)

    def disc(self, x, y, r, v=1.0):
        for p in self._each([(x, y)]):
            (px, py), rr = p[0], r * self.s
            self.d.ellipse((px - rr, py - rr, px + rr, py + rr), fill=v)

    def array(self):
        a = np.asarray(self.im, np.float32)
        if self.s > 1:
            a = a.reshape(self.n, self.s, self.n, self.s).mean((1, 3))
        return a


def _wear(h, seed, amount=0.5):
    """Edge wear: where the height bends (bevels, rivets), broken up by noise."""
    gy, gx = np.gradient(blur(h, 1.0))
    e = np.sqrt(gx * gx + gy * gy)
    e = e / (np.percentile(e, 99) + 1e-6)
    nz = noise(seed, 1.6) * 0.5 + noise(seed + 1, 2.4) * 0.5
    return smooth(0.5, 0.9, e * (0.6 + amount) + 0.35 * nz - 0.3 + 0.25 * amount * smooth(1.2, 2.2, nz))


def _finish(h, seed, tone=None, wear=0.5, grain=0.03, cav_r=6):
    cav = cavity(h, cav_r)
    r = 0.5 + grain * noise(seed + 7, 2.2) + (tone if tone is not None else 0) - 0.18 * (1 - cav)
    return dict(R=r, G=h, B=cav, A=_wear(h, seed + 11, wear))


# ---------------------------------------------------------------- generators
def panels(seed, depth=6, min_size=48, snap=8, seam=2.5, bevel=5, inset=0.35, rivets=0.35, vents=0.12, stop=0.12,
           wear=0.5):
    """Sci-fi panel layout: recursive rectangle subdivision, seams, bevels, recessed/raised insets, rivets, slot vents."""
    rng = np.random.default_rng(seed)
    rects = []

    def split(x0, y0, x1, y1, d):
        w, h = x1 - x0, y1 - y0
        can_v, can_h = w >= 2 * min_size, h >= 2 * min_size
        if d >= depth or not (can_v or can_h) or (d > 1 and rng.random() < stop):
            rects.append((x0, y0, x1, y1))
            return
        vert = can_v and (not can_h or (w > h * 1.3) or (h <= w * 1.3 and rng.random() < 0.5))
        lo, hi = (x0, x1) if vert else (y0, y1)
        s = int(snap * round(rng.uniform(lo + min_size, hi - min_size) / snap))
        if vert:
            split(x0, y0, s, y1, d + 1), split(s, y0, x1, y1, d + 1)
        else:
            split(x0, y0, x1, s, d + 1), split(x0, s, x1, y1, d + 1)
    split(0, 0, N, N, 0)
    H = np.zeros((N, N), np.float32)
    T = np.zeros((N, N), np.float32)
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
    cv, rv = Canvas(), Canvas()  # slot vents (recessed), rivets (raised)
    for (x0, y0, x1, y1) in rects:
        X, Y = xx[y0:y1, x0:x1], yy[y0:y1, x0:x1]
        dist = np.minimum.reduce([X - x0, x1 - 1 - X, Y - y0, y1 - 1 - Y])
        lvl = 0.62 + rng.uniform(-0.06, 0.06)
        h = lvl * smooth(seam, seam + bevel, dist)
        w, hh = x1 - x0, y1 - y0
        m = int(rng.integers(10, 22))
        if rng.random() < inset and w > 3 * m and hh > 3 * m:  # inset panel, recessed or raised
            di = np.minimum.reduce([X - x0 - m, x1 - 1 - m - X, Y - y0 - m, y1 - 1 - m - Y])
            h = h + (0.12 if rng.random() < 0.3 else -0.14) * smooth(0, bevel * 0.8, di)
        if rng.random() < vents and w > 60 and hh > 60:  # slot vent block
            k, p = int(rng.integers(3, 7)), int(rng.choice([8, 10, 12]))
            vx0, vy0 = x0 + m + 6, y0 + m + 6
            vlen = min(w - 2 * m - 12, int(rng.integers(30, 90)))
            for i in range(k):
                if vy0 + i * p + 4 < y1 - m:
                    cv.line([(vx0, vy0 + i * p), (vx0 + vlen, vy0 + i * p)], p * 0.45)
        if rng.random() < rivets:
            sp, o = int(rng.choice([12, 16, 20])), seam + bevel + 4
            for xs in np.arange(x0 + o, x1 - o + 1, sp):
                rv.disc(xs, y0 + o, 2.4), rv.disc(xs, y1 - 1 - o, 2.4)
            for ys in np.arange(y0 + o + sp, y1 - o - sp + 1, sp):
                rv.disc(x0 + o, ys, 2.4), rv.disc(x1 - 1 - o, ys, 2.4)
        H[y0:y1, x0:x1] = h
        T[y0:y1, x0:x1] = rng.uniform(-0.035, 0.035)
    H = H - 0.25 * blur(np.clip(cv.array(), 0, 1), 0.8) + 0.1 * blur(np.clip(rv.array(), 0, 1), 1.0)
    sh = tuple(int(v) for v in rng.integers(0, N, 2))
    H, T = np.roll(H, sh, (0, 1)), np.roll(T, sh, (0, 1))
    return _finish(H + 0.004 * noise(seed + 3, 2.5), seed, T, wear)


def hexes(seed, nx=16, ny=18, wall=3.0, bevel=5.0, inset=0.3, glow=0.08):
    """Hex armour cells (periodic hex lattice, slightly stretched to tile), bevels, recessed cells, glowing rings (A)."""
    rng = np.random.default_rng(seed)
    px, py = N / nx, N / ny
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
    best = [np.full((N, N), 1e9, np.float32), np.full((N, N), 1e9, np.float32)]
    cell = np.zeros((N, N), np.int32)
    j0 = np.floor(yy / py).astype(np.int32)
    for dj in (-1, 0, 1, 2):
        j = j0 + dj
        off = (j % 2) * px / 2
        i0 = np.floor((xx - off) / px).astype(np.int32)
        for di in (-1, 0, 1, 2):
            i = i0 + di
            cx, cy = i * px + off, j * py
            dx, dy = xx - cx, yy - cy
            d = dx * dx + dy * dy
            idx = (i % nx) + nx * (j % ny)
            closer = d < best[0]
            best[1] = np.where(closer, best[0], np.minimum(best[1], d))
            cell = np.where(closer, idx, cell)
            best[0] = np.where(closer, d, best[0])
    edge = (np.sqrt(best[1]) - np.sqrt(best[0])) / 2  # ~ distance to the cell wall
    kind = rng.random(nx * ny)
    lvl = 0.62 + rng.uniform(-0.04, 0.04, nx * ny)
    h = lvl[cell] * smooth(wall, wall + bevel, edge)
    rec = kind[cell] < inset
    h = h - 0.16 * rec * smooth(wall + bevel + 6, wall + bevel + 10, edge)
    lit = (kind[cell] > 1 - glow)
    ring = lit * smooth(wall + bevel + 3, wall + bevel + 5, edge) * (1 - smooth(wall + bevel + 7, wall + bevel + 9, edge))
    h = h - 0.05 * ring
    out = _finish(h + 0.004 * noise(seed + 3, 2.5), seed, rng.uniform(-0.03, 0.03, nx * ny)[cell], 0.3)
    out["A"] = np.clip(ring, 0, 1)
    return out


def louvres(seed, cols=2, rows=4, pitch=14, frame=14, bevel=4):
    """Framed louvre panels: angled slats (saw profile) inside bevelled frames."""
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
    cw, ch = N / cols, N / rows
    lx, ly = xx % cw, yy % ch
    dist = np.minimum.reduce([lx, cw - 1 - lx, ly, ch - 1 - ly])
    frame_h = 0.75 * smooth(1.5, 1.5 + bevel, dist)
    inner = smooth(frame, frame + 2, dist)
    t = (ly % pitch) / pitch
    slat = 0.15 + 0.45 * smooth(0.0, 0.75, t) * (1 - smooth(0.8, 1.0, t))
    h = frame_h * (1 - inner) + slat * inner
    return _finish(h, seed, None, 0.3, cav_r=4)


def tread(seed, period=64, length=22, width=6):
    """Diamond-plate tread: lens bars at +-45 degrees, alternating per cell of a periodic lattice."""
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
    ci, cj = np.floor(xx / period), np.floor(yy / period)
    lx, ly = xx % period - period / 2, yy % period - period / 2
    s = np.where((ci + cj) % 2 == 0, 1.0, -1.0)
    u, v = (lx + s * ly) / np.sqrt(2), (lx - s * ly) / np.sqrt(2)
    lens = np.clip(1 - (u / length) ** 2 - (v / width) ** 2, 0, 1)
    h = 0.35 + 0.4 * np.sqrt(lens) + 0.01 * noise(seed, 2.5)
    return _finish(h, seed, None, 0.6, cav_r=3)


def circuit(seed, grid=16, walks=140, width=3.0):
    """Circuit / energy lines on a 45-degree grid with pads; A = emissive traces."""
    rng = np.random.default_rng(seed)
    g = N // grid
    used = np.zeros((g, g), bool)
    cv, pads = Canvas(), Canvas()
    dirs = [(1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0), (-1, -1), (0, -1), (1, -1)]
    for _ in range(walks):
        i, j = int(rng.integers(g)), int(rng.integers(g))
        if used[j, i]:
            continue
        d, pts = int(rng.integers(8)), [(i, j)]
        for _ in range(int(rng.integers(4, 26))):
            if rng.random() < 0.25:
                d = (d + rng.choice([-1, 1])) % 8
            ni, nj = (i + dirs[d][0]), (j + dirs[d][1])
            if used[nj % g, ni % g]:
                break
            used[nj % g, ni % g] = True
            i, j = ni, nj
            pts.append((i, j))
        if len(pts) > 2:
            P = [(x * grid + grid / 2, y * grid + grid / 2) for x, y in pts]
            w = width * rng.choice([1, 1, 1.6])
            cv.line(P, w)
            for x, y in (P[0], P[-1]):
                pads.disc(x, y, w * 1.4)
    tr, pd = np.clip(cv.array(), 0, 1), np.clip(pads.array(), 0, 1)
    h = 0.45 + 0.12 * blur(np.maximum(tr, pd), 0.7)
    out = _finish(h, seed, None, 0.2, cav_r=3)
    out["A"] = np.clip(np.maximum(tr, pd * 0.8), 0, 1)
    return out


def hazard(seed, stripes=8, chips=0.5):
    """Diagonal hazard stripes (period divides the tile), chipped; A = decal (painted stripe)."""
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
    p = N / stripes
    t = ((xx + yy) % p) / p
    m = smooth(0.0, 0.01, t) * (1 - smooth(0.49, 0.5, t))
    nz = noise(seed, 1.8) * 0.6 + noise(seed + 1, 2.6) * 0.4
    chip = smooth(1.3 - chips, 1.5 - chips, nz)
    a = m * (1 - chip)
    h = 0.5 + 0.03 * blur(a, 1.0)
    return dict(R=0.5 + 0.02 * noise(seed + 2, 2.2) - 0.06 * chip, G=h, B=np.ones_like(h), A=a)


# Original stroke glyphs on a 4 x 6 grid (x right, y down): angular, chamfered digits, not taken from any font.
GLYPHS = {
    "0": [[(1, 0), (3, 0), (4, 1), (4, 5), (3, 6), (1, 6), (0, 5), (0, 1), (1, 0)], [(1, 5), (3, 1)]],
    "1": [[(1, 1), (2.5, 0), (2.5, 6)], [(1, 6), (4, 6)]],
    "2": [[(0, 1), (1, 0), (3, 0), (4, 1), (4, 2.5), (0, 6), (4, 6)]],
    "3": [[(0, 0), (4, 0), (2, 2.6), (3, 2.6), (4, 3.6), (4, 5), (3, 6), (0, 6)]],
    "4": [[(3, 6), (3, 0), (0, 4), (4, 4)]],
    "5": [[(4, 0), (0, 0), (0, 2.6), (3, 2.6), (4, 3.6), (4, 5), (3, 6), (0, 6)]],
    "6": [[(3.5, 0), (1, 0), (0, 1), (0, 5), (1, 6), (3, 6), (4, 5), (4, 3.6), (3, 2.6), (0, 2.6)]],
    "7": [[(0, 0), (4, 0), (4, 1), (1.5, 6)]],
    "8": [[(1, 0), (3, 0), (4, 1), (4, 1.8), (3, 2.8), (1, 2.8), (0, 3.8), (0, 5), (1, 6), (3, 6), (4, 5), (4, 3.8),
           (3, 2.8)], [(1, 2.8), (0, 1.8), (0, 1), (1, 0)]],
    "9": [[(4, 3.4), (1, 3.4), (0, 2.4), (0, 1), (1, 0), (3, 0), (4, 1), (4, 5), (3, 6), (0.5, 6)]],
}


def glyphs(seed, cells=4, stroke=0.11, chips=0.35):
    """Markings: unit numbers in the stroke glyphs above, chevrons, arrows, roundels, tick strips; A = decal."""
    rng = np.random.default_rng(seed)
    cv = Canvas(scale=2)
    c = N / cells
    kinds = ["number", "chevrons", "arrow", "roundel", "ticks", "number", "triangle", "number"]
    for gi in range(cells):
        for gj in range(cells):
            x0, y0, k = gi * c, gj * c, kinds[int(rng.integers(len(kinds)))]
            if k == "number":
                s = c / 12
                txt = "".join(str(v) for v in rng.integers(0, 10, int(rng.integers(2, 4))))
                w = len(txt) * 5 * s
                ox, oy = x0 + (c - w) / 2, y0 + (c - 6 * s) / 2
                for n, ch in enumerate(txt):
                    for stroke_pts in GLYPHS[ch]:
                        cv.line([(ox + n * 5 * s + x * s, oy + y * s) for x, y in stroke_pts], stroke * c / 2.2)
            elif k == "chevrons":
                for n in range(3):
                    x = x0 + c * (0.22 + 0.2 * n)
                    cv.poly([(x, y0 + c * .25), (x + c * .12, y0 + c * .25), (x + c * .3, y0 + c * .5),
                             (x + c * .12, y0 + c * .75), (x, y0 + c * .75), (x + c * .18, y0 + c * .5)])
            elif k == "arrow":
                cv.poly([(x0 + c * .2, y0 + c * .42), (x0 + c * .55, y0 + c * .42), (x0 + c * .55, y0 + c * .3),
                         (x0 + c * .82, y0 + c * .5), (x0 + c * .55, y0 + c * .7), (x0 + c * .55, y0 + c * .58),
                         (x0 + c * .2, y0 + c * .58)])
            elif k == "roundel":
                cx, cy = x0 + c / 2, y0 + c / 2
                cv.disc(cx, cy, c * .32), cv.disc(cx, cy, c * .24, 0.0), cv.disc(cx, cy, c * .1)
                cv.line([(cx - c * .4, cy), (cx - c * .28, cy)], c * .04), cv.line([(cx + c * .28, cy), (cx + c * .4, cy)], c * .04)
            elif k == "ticks":
                for n in range(11):
                    x = x0 + c * (0.15 + 0.07 * n)
                    cv.line([(x, y0 + c * .35), (x, y0 + c * (.65 if n % 5 == 0 else .52))], c * .025)
                cv.line([(x0 + c * .15, y0 + c * .35), (x0 + c * .85, y0 + c * .35)], c * .025)
            else:  # triangle
                cv.poly([(x0 + c * .5, y0 + c * .18), (x0 + c * .85, y0 + c * .8), (x0 + c * .15, y0 + c * .8)])
                cv.poly([(x0 + c * .5, y0 + c * .32), (x0 + c * .72, y0 + c * .72), (x0 + c * .28, y0 + c * .72)], 0.0)
                cv.line([(x0 + c * .5, y0 + c * .42), (x0 + c * .5, y0 + c * .58)], c * .05)
                cv.disc(x0 + c * .5, y0 + c * .65, c * .03)
    m = np.clip(cv.array(), 0, 1)
    nz = noise(seed + 1, 2.0) * 0.6 + noise(seed + 2, 2.8) * 0.4
    a = m * (1 - smooth(1.4 - chips, 1.6 - chips, nz))
    return dict(R=0.5 + 0.015 * noise(seed + 3, 2.2) + np.zeros_like(a), G=0.5 + 0.03 * blur(a, 1.0),
                B=np.ones_like(a), A=a)


def tracks(seed, links=8, horn=0.09):
    """Track links along y (links per tile), across x: plate, grouser bar, centre guide horn, hinge pins, end blocks."""
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
    p = N / links
    ly, u = (yy % p) / p, xx / N  # 0..1 along a link, 0..1 across the track

    def band(x, a, b, s):
        return smooth(a - s, a, x) * (1 - smooth(b, b + s, x))
    plate = band(ly, 0.08, 0.86, 0.03) * band(u, 0.03, 0.97, 0.01)
    grouser = band(ly, 0.3, 0.52, 0.06) * band(u, 0.08, 0.92, 0.03)
    guide = band(ly, 0.18, 0.7, 0.05) * band(u, 0.5 - horn / 2, 0.5 + horn / 2, 0.015)
    pin = np.clip(1 - ((((ly + 0.03) % 1) - 0.0) / 0.05) ** 2, 0, 1) ** 0.5 * band(u, 0.0, 1.0, 0.001)
    ends = band(u, 0.0, 0.05, 0.01) + band(u, 0.95, 1.0, 0.01)
    bolt = np.clip(1 - (((ly - 0.6) / 0.06) ** 2 + ((np.minimum(u, 1 - u) - 0.025) / 0.012) ** 2), 0, 1)
    h = 0.08 + 0.35 * plate + 0.3 * grouser + 0.45 * guide + 0.25 * pin + 0.15 * ends * band(ly, 0.1, 0.84, 0.02) + 0.08 * bolt
    h = h + 0.008 * noise(seed, 2.3)
    return _finish(h, seed, None, 0.8, cav_r=5)


def brushed(seed, stretch=40.0, scratches=900):
    """Brushed metal grain (noise stretched along x) + fine random scratches."""
    rng = np.random.default_rng(seed)
    g = noise(seed, 1.8, ax=stretch, ay=1.0, lo=1.0)
    cv = Canvas()
    for _ in range(scratches):
        x, y, L, a = rng.uniform(0, N), rng.uniform(0, N), rng.uniform(20, 220), rng.normal(0, 0.25)
        cv.line([(x, y), (x + L * np.cos(a), y + L * np.sin(a))], 1, float(rng.uniform(0.3, 1.0)))
    s = np.clip(cv.array(), 0, 1)
    h = 0.5 + 0.03 * g - 0.08 * s
    return dict(R=0.5 + 0.06 * g + 0.08 * s, G=h, B=1 - 0.15 * s, A=np.ones_like(h))


def grime(seed, drips=700):
    """Vertical grime streaks and drips: R darkens, B = soot in recesses; A unused (1)."""
    rng = np.random.default_rng(seed)
    cv = Canvas()
    for _ in range(drips):
        x, y, L = rng.uniform(0, N), rng.uniform(0, N), rng.uniform(30, 380)
        w, v = rng.uniform(1, 7), rng.uniform(0.2, 1)
        steps = 6
        pts = [(x + rng.normal(0, 1.5) * k, y + L * k / steps) for k in range(steps + 1)]
        for k in range(steps):
            cv.line(pts[k:k + 2], w * (1 - 0.12 * k), v * (1 - k / steps))
    s = blur(np.clip(cv.array(), 0, 1), 1.5) + 0.15 * smooth(0.5, 2.0, noise(seed + 1, 2.0, ax=1, ay=6))
    s = np.clip(s, 0, 1)
    return dict(R=0.55 - 0.3 * s, G=0.5 - 0.02 * s, B=1 - 0.4 * s, A=np.ones_like(s))


def _rects(rng, depth, min_size, snap, stop):
    """Recursive rectangle subdivision of the whole tile (covers [0,N)^2 exactly, so the layout tiles)."""
    rects = []

    def split(x0, y0, x1, y1, d):
        w, h = x1 - x0, y1 - y0
        can_v, can_h = w >= 2 * min_size, h >= 2 * min_size
        if d >= depth or not (can_v or can_h) or (d > 1 and rng.random() < stop):
            rects.append((x0, y0, x1, y1))
            return
        vert = can_v and (not can_h or (w > h * 1.3) or (h <= w * 1.3 and rng.random() < 0.5))
        lo, hi = (x0, x1) if vert else (y0, y1)
        s = int(snap * round(rng.uniform(lo + min_size, hi - min_size) / snap))
        if vert:
            split(x0, y0, s, y1, d + 1), split(s, y0, x1, y1, d + 1)
        else:
            split(x0, y0, x1, s, d + 1), split(x0, s, x1, y1, d + 1)
    split(0, 0, N, N, 0)
    return rects


def angular(seed, depth=5, min_size=80, snap=16, seam=2.5, bevel=6, chamfer=0.45, diag=0.35, groove=0.3, wear=0.5):
    """(V3) Cybran angular armour: rectangle plates with 45-degree chamfered corners (the corner becomes its own wedge
    plate), some plates cut by a diagonal seam into two levels, engraved chevron grooves. Heights only, no rivets."""
    rng = np.random.default_rng(seed)
    H = np.zeros((N, N), np.float32)
    T = np.zeros((N, N), np.float32)
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
    r2 = np.float32(np.sqrt(2))
    for (x0, y0, x1, y1) in _rects(rng, depth, min_size, snap, 0.1):
        X, Y = xx[y0:y1, x0:x1], yy[y0:y1, x0:x1]
        w, hh = x1 - x0, y1 - y0
        dist = np.minimum.reduce([X - x0, x1 - 1 - X, Y - y0, y1 - 1 - Y])
        lvl = 0.6 + rng.uniform(-0.05, 0.05)
        level = np.full(X.shape, lvl, np.float32)
        for cx, cy, sx, sy in ((x0, y0, 1, 1), (x1 - 1, y0, -1, 1), (x0, y1 - 1, 1, -1), (x1 - 1, y1 - 1, -1, -1)):
            if rng.random() < chamfer:
                c = rng.uniform(0.18, 0.42) * min(w, hh)
                u = sx * (X - cx) + sy * (Y - cy) - c
                dist = np.minimum(dist, np.abs(u) / r2)
                level = np.where(u < 0, lvl + rng.choice([-0.12, 0.09]), level)
        if rng.random() < diag and min(w, hh) > 2 * min_size * 0.8:
            s = rng.choice([-1.0, 1.0])
            u = (X - (x0 + x1) / 2) + s * (Y - (y0 + y1) / 2) - rng.uniform(-0.2, 0.2) * min(w, hh)
            dist = np.minimum(dist, np.abs(u) / r2)
            level = np.where(u > 0, level + 0.07, level - 0.04)
        h = level * smooth(seam, seam + bevel, dist)
        if rng.random() < groove and w > 120 and hh > 120:  # engraved chevron: two 45-degree strokes
            m, cxm = rng.uniform(0.25, 0.4) * hh, (x0 + x1) / 2
            cym = y0 + rng.uniform(0.35, 0.65) * hh
            v = np.abs(np.abs(X - cxm) - (Y - cym + m) * 0.9)
            g = (1 - smooth(1.2, 2.6, v)) * (np.abs(X - cxm) < 0.35 * w) * (Y > cym - m) * (Y < cym + m * 0.3)
            h = h - 0.06 * g
        H[y0:y1, x0:x1] = h
        T[y0:y1, x0:x1] = rng.uniform(-0.03, 0.03)
    sh = tuple(int(v) for v in rng.integers(0, N, 2))
    H, T = np.roll(H, sh, (0, 1)), np.roll(T, sh, (0, 1))
    return _finish(H + 0.004 * noise(seed + 3, 2.5), seed, T, wear)


def ribbed(seed, pitch=32, band=8, bolt_pitch=64, wear=0.4):
    """(V3) Ribbed pipes / conduits: rounded ribs along y (pitch px, divides N), every `band`-th rib a flat clamp
    with bolts; faint seam along x every quarter tile."""
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
    ys = yy + pitch / 2  # the wrap edge falls mid-rib
    t = (ys % pitch) / pitch
    rib = 0.3 + 0.38 * np.sin(np.pi * t) ** 0.6
    clamp = (np.floor(ys / pitch) % band) == 0
    ct = smooth(0.0, 0.12, t) * (1 - smooth(0.88, 1.0, t))
    bx = (xx % bolt_pitch) - bolt_pitch / 2
    bolt = np.clip(1 - ((bx / 6.0) ** 2 + ((t - 0.5) * pitch / 6.0) ** 2), 0, 1) ** 0.5
    h = np.where(clamp, 0.3 + 0.42 * ct + 0.12 * bolt, rib)
    q = (xx + N / 8) % (N / 4)
    seamx = 1 - smooth(1.0, 3.0, np.minimum(q, N / 4 - q))
    h = h - 0.05 * seamx + 0.006 * noise(seed, 2.4)
    return _finish(h.astype(np.float32), seed, None, wear, cav_r=4)


GENERATORS = dict(panels=panels, hexes=hexes, louvres=louvres, tread=tread, circuit=circuit, hazard=hazard,
                  glyphs=glyphs, tracks=tracks, brushed=brushed, grime=grime, angular=angular, ribbed=ribbed)
