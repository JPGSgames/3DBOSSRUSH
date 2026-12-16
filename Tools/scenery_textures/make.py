"""Hand-painted stone texture drafts for the temple scenery.

    python Tools/scenery_textures/make.py            # textures + sheets
    python Tools/scenery_textures/make.py floor_A    # one texture only

Output: logs/scenery-look/tex/<name>.png and logs/scenery-look/sheet_*.png.
All numbers are temporary values picked by eye.
"""
import sys
import zlib
from pathlib import Path

import numpy as np

from paint import NEUTRAL, Canvas, Noise, smooth

ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "logs" / "scenery-look"
TAU = np.pi * 2
STAIN = 1.0  # strength of floor B's stains; export.py lowers it for the game


def gray(v, tint=(0.0, 0.0, 0.0)):
    return np.clip(np.array([v, v, v]) + tint, 0, 1)


# near-neutral hues; the game multiplies the map colour on top
WARM = np.array((0.025, 0.004, -0.022))
COOL = np.array((-0.018, -0.004, 0.022))
MOSS = np.array((-0.085, 0.02, -0.13))


# ------------------------------------------------------------------ blocks
class Block:
    """A hand-cut stone: a chamfered, wobbly rectangle on the torus."""

    def __init__(self, c, x0, y0, x1, y1, gap=7, chamfer=(6, 26), wobble=3.5, seed=0):
        rng = c.rng
        self.c, self.box = c, (x0, y0, x1, y1)
        self.w, self.h = x1 - x0, y1 - y0
        self.cx, self.cy = (x0 + x1) / 2, (y0 + y1) / 2
        self.gap = gap
        self.cut = rng.uniform(*chamfer, 4)
        self.wobble = wobble
        self.nx = Noise(c.h, c.w, 90, seed * 7 + 1)
        self.ny = Noise(c.h, c.w, 90, seed * 7 + 2)
        self.fine = Noise(c.h, c.w, 34, seed * 7 + 3)
        self.tilt = rng.uniform(-3, 3, 4)

    def edges(self, X, Y):
        """Signed distance to the left, top, right, bottom edge (inside > 0)."""
        x0, y0, x1, y1 = self.box
        X = X + self.nx.at(Y, X) * self.wobble + self.fine.at(Y, X) * self.wobble * 0.25
        Y = Y + self.ny.at(Y, X) * self.wobble + self.fine.at(X % self.c.h, Y % self.c.w) * self.wobble * 0.25
        g = self.gap / 2
        u = (X - self.cx) / max(self.w, 1)
        v = (Y - self.cy) / max(self.h, 1)
        t = self.tilt
        return (X - x0 - g - t[0] * v * 2, Y - y0 - g - t[1] * u * 2,
                x1 - g - X - t[2] * v * 2, y1 - g - Y - t[3] * u * 2)

    def sdf(self, X, Y):
        l, t, r, b = self.edges(X, Y)
        d = np.minimum(np.minimum(l, r), np.minimum(t, b))
        for (a, e), cut in zip(((l, t), (r, t), (r, b), (l, b)), self.cut):
            d = np.minimum(d, (a + e - cut) * 0.7071)
        return d

    def mask(self, X, Y, inset=0.0):
        return smooth(-0.8, 0.8, self.sdf(X, Y) - inset)

    def point(self, fx, fy):
        return np.array((self.box[0] + self.w * fx, self.box[1] + self.h * fy))


class Flag(Block):
    """An irregular flagstone: the Voronoi cell of one seed on the torus."""

    def __init__(self, c, seeds, i, gap=10, wobble=5, seed=0):
        me = seeds[i]
        size = np.array((c.w, c.h), float)
        planes_, corners = [], []
        for j, q in enumerate(seeds):
            for off in np.array([(a, b) for a in (-1, 0, 1) for b in (-1, 0, 1)]) * size:
                d = q + off - me
                dist = np.linalg.norm(d)
                if 1 < dist < size[0] * 0.75:
                    planes_.append((d / dist, dist / 2))
        for a in range(len(planes_)):
            for e in range(a + 1, len(planes_)):
                m = np.array((planes_[a][0], planes_[e][0]))
                if abs(np.linalg.det(m)) < 1e-3:
                    continue
                v = np.linalg.solve(m, (planes_[a][1], planes_[e][1]))
                if all(v @ n <= h + 0.5 for n, h in planes_):
                    corners.append(v)
        corners = np.array(corners) + me
        lo, hi = corners.min(0), corners.max(0)
        super().__init__(c, lo[0], lo[1], hi[0], hi[1], gap=gap, wobble=wobble, seed=seed)
        self.me = me
        self.planes = [(n, h) for n, h in planes_ if h < np.hypot(*(hi - lo))]
        self.cut = c.rng.uniform(4, 20, len(self.planes))

    def _warp(self, X, Y):
        dx = self.nx.at(Y, X) * self.wobble + self.fine.at(Y, X) * self.wobble * 0.25
        dy = self.ny.at(Y, X) * self.wobble + self.fine.at(X % self.c.h, Y % self.c.w) * self.wobble * 0.25
        return X + dx - self.me[0], Y + dy - self.me[1]

    def edges(self, X, Y):
        x, y = self._warp(X, Y)
        out = [np.full(X.shape, 1e4) for _ in range(4)]  # left, top, right, bottom
        for n, h in self.planes:
            d = h - self.gap / 2 - (x * n[0] + y * n[1])
            k = (0 if n[0] < 0 else 2) if abs(n[0]) > abs(n[1]) else (1 if n[1] < 0 else 3)
            out[k] = np.minimum(out[k], d)
        return tuple(out)

    def sdf(self, X, Y):
        return np.minimum.reduce(self.edges(X, Y))


def flag_seeds(rng, size, n):
    """n x n jittered grid: evenly sized but never aligned."""
    step = size / n
    return np.array([((i + 0.5 + (j % 2) * 0.5 + rng.uniform(-0.3, 0.3)) * step % size,
                      (j + 0.5 + rng.uniform(-0.3, 0.3)) * step)
                     for j in range(n) for i in range(n)])


def rows_layout(c, size_h, size_w, row_h, col_w, split=0.0):
    """Courses of stones with varied heights / widths that wrap around."""
    rng = c.rng
    heights = []
    while sum(heights) < size_h - row_h[0]:
        heights.append(rng.uniform(*row_h))
    heights = np.array(heights) * size_h / sum(heights)
    boxes, y, prev = [], 0.0, []
    for h in heights:
        best, best_score = None, -1
        for _ in range(30):
            widths = []
            while sum(widths) < size_w - col_w[0]:
                widths.append(rng.uniform(*col_w))
            widths = np.array(widths) * size_w / sum(widths)
            off = rng.uniform(0, size_w)
            joints = (off + np.cumsum(widths)) % size_w
            # keep vertical joints away from the course above
            score = min((min(abs(j - p), size_w - abs(j - p)) for j in joints for p in prev),
                        default=999)
            if score > best_score:
                best, best_score = (off, widths, joints), score
        off, widths, prev = best[0], best[1], list(best[2])
        x = off
        for w in widths:
            if rng.random() < split:
                f = rng.uniform(0.38, 0.62)
                if w > h * 1.15:
                    boxes += [(x, y, x + w * f, y + h), (x + w * f, y, x + w, y + h)]
                else:
                    boxes += [(x, y, x + w, y + h * f), (x, y + h * f, x + w, y + h)]
            else:
                boxes.append((x, y, x + w, y + h))
            x += w
        y += h
    return boxes


# ------------------------------------------------------------- paint passes
def planes(c, b, base, n, amp, width, angle, spread, alpha=(0.5, 0.9), tint_amp=1.0, clip=None):
    """Broad flat brush strokes: the painted value planes of one stone."""
    rng = c.rng
    clip = clip or b.mask
    size = np.hypot(b.w, b.h)
    for _ in range(n):
        a = angle + rng.normal(0, spread)
        d = np.array((np.cos(a), np.sin(a)))
        mid = b.point(rng.uniform(0.02, 0.98), rng.uniform(0.02, 0.98))
        length = size * rng.uniform(0.2, 0.55)
        bend = np.array((-d[1], d[0])) * rng.normal(0, length * 0.07)
        tint = (WARM if rng.random() < 0.5 else COOL) * rng.uniform(0, tint_amp)
        col = gray(base + rng.normal(0, amp), tint)
        c.stroke(mid - d * length / 2, mid + bend, mid + d * length / 2,
                 rng.uniform(*width), col, rng.uniform(*alpha), clip,
                 bristle=rng.uniform(0.25, 0.6), dry=rng.uniform(0, 0.5),
                 head=rng.uniform(0.04, 0.2), tail=rng.uniform(0.4, 0.85))


def body(c, b, base, light=0.05, tint=(0, 0, 0)):
    """Flat fill with a soft top-left light."""
    x0, y0, x1, y1 = b.box
    idx, X, Y = c.window(x0 - 8, y0 - 8, x1 + 8, y1 + 8)
    g = ((X - b.cx) / b.w * 0.7 + (Y - b.cy) / b.h)
    c.blend(idx, gray(base, tint), b.mask(X, Y))
    c.shift(idx, -g * light, b.mask(X, Y))
    d = b.sdf(X, Y)
    face = 0.55 + 0.45 * np.sqrt(np.clip(d / 18, 0, 1))
    c.raise_(idx, face, b.mask(X, Y))


def bevel(c, b, hi=0.13, lo=0.15, width=9):
    """Worn edge: lit upper-left, shaded lower-right, width varying by hand."""
    x0, y0, x1, y1 = b.box
    idx, X, Y = c.window(x0 - 8, y0 - 8, x1 + 8, y1 + 8)
    l, t, r, bot = b.edges(X, Y)
    d = b.sdf(X, Y)
    inside = b.mask(X, Y)
    wob = 1 + 0.45 * b.ny.at(Y * 2.2 + 31, X * 2.2 + 57)
    top = smooth(0.8, -0.8, np.minimum(t, l * 1.25) - width * wob)
    low = smooth(0.8, -0.8, np.minimum(bot, r * 1.25) - width * wob * 1.25)
    low = low * (bot < t + 6) * 1.0 + low * (bot >= t + 6) * (r < l)
    c.shift(idx, hi, top * inside * (1 - np.clip(low, 0, 1)))
    c.shift(idx, -lo, np.clip(low, 0, 1) * inside)
    # thin bright crest just inside the lit edge
    crest = smooth(1.6, 0.2, np.abs(d - 2.5)) * ((t < bot) & (np.minimum(t, l) < width))
    c.shift(idx, hi * 0.8, crest * (b.fine.at(Y, X + 99) > -0.15))


def edge_dabs(c, b, base, n, length=(18, 70), width=(5, 13)):
    """Short strokes dragged along the edges, so the bevel is not ruler-straight."""
    rng = c.rng
    x0, y0, x1, y1 = b.box
    for _ in range(n):
        side = rng.integers(4)
        f = rng.random()
        inset = b.gap / 2 + rng.uniform(3, 12)
        if side in (0, 1):  # top, bottom
            p = np.array((x0 + b.w * f, y0 + inset if side == 0 else y1 - inset))
            d = np.array((1.0, rng.normal(0, 0.08)))
        else:
            p = np.array((x0 + inset if side == 2 else x1 - inset, y0 + b.h * f))
            d = np.array((rng.normal(0, 0.08), 1.0))
        half = d * rng.uniform(*length) / 2
        lit = side in (0, 2)
        v = base + (rng.uniform(0.07, 0.19) if lit else -rng.uniform(0.07, 0.17))
        c.stroke(p - half, p + rng.normal(0, 2, 2), p + half, rng.uniform(*width),
                 gray(v, WARM * 0.6 if lit else COOL), rng.uniform(0.45, 0.85), b.mask,
                 bristle=0.45, dry=0.5)


def chip(c, b, base, size):
    """A broken-off piece on the rim: dark facet with a lit lower lip."""
    rng = c.rng
    side = rng.integers(4)
    f = rng.uniform(0.08, 0.92)
    g = b.gap / 2
    x0, y0, x1, y1 = b.box
    p = {0: (x0 + b.w * f, y0 + g), 1: (x0 + b.w * f, y1 - g),
         2: (x0 + g, y0 + b.h * f), 3: (x1 - g, y0 + b.h * f)}[int(side)]
    p = np.array(p)
    inward = {0: (0, 1), 1: (0, -1), 2: (1, 0), 3: (-1, 0)}[int(side)]
    inward = np.array(inward, float)
    along = np.array((-inward[1], inward[0]))
    tip = p + inward * size * rng.uniform(0.6, 1.0) + along * rng.normal(0, size * 0.35)
    ends = (p - along * size * rng.uniform(0.7, 1.4), p + along * size * rng.uniform(0.7, 1.4))
    pts = np.array((ends[0] - inward * 4, tip, ends[1] - inward * 4))
    idx, X, Y = c.window(*(pts.min(0) - 6), *(pts.max(0) + 6))
    cover = np.ones_like(X)
    centroid = pts.mean(0)
    for i in range(3):
        a, e = pts[i], pts[(i + 1) % 3]
        nrm = np.array((-(e - a)[1], (e - a)[0]))
        nrm /= np.linalg.norm(nrm)
        if (centroid - a) @ nrm < 0:
            nrm = -nrm
        cover *= smooth(-0.8, 0.8, (X - a[0]) * nrm[0] + (Y - a[1]) * nrm[1])
    lit = side in (1, 3)
    inside = b.mask(X, Y)
    c.blend(idx, gray(base - (0.14 if lit else 0.22), COOL), cover * inside)
    c.dent(idx, 0.45, cover * inside)
    for end in ends:
        c.line((tip, end), 3.6, 1.2, gray(base + 0.19, WARM) if lit else gray(base - 0.3, COOL), 0.85,
               lambda X, Y: b.mask(X, Y))


def walk(rng, start, angle, length, step=16, jag=0.45):
    pts = [np.array(start, float)]
    a = angle
    for _ in range(max(2, int(length / step))):
        a = a * 0.6 + angle * 0.4 + rng.normal(0, jag)
        pts.append(pts[-1] + np.array((np.cos(a), np.sin(a))) * step * rng.uniform(0.6, 1.4))
    return np.array(pts)


def crack(c, b, base, width=4.5, length=0.6):
    rng = c.rng
    side = rng.integers(4)
    f = rng.uniform(0.2, 0.8)
    start = [b.point(f, 0), b.point(f, 1), b.point(0, f), b.point(1, f)][int(side)]
    target = b.point(rng.uniform(0.3, 0.7), rng.uniform(0.3, 0.7))
    ang = np.arctan2(*(target - start)[::-1])
    pts = walk(rng, start, ang, np.hypot(*(target - start)) * length * 1.6)
    c.line(pts + (1.5, 2.5), width * 0.9, 0.3, gray(base + 0.15, WARM), 0.75, b.mask)
    c.line(pts, width, 0.6, gray(base - 0.3, COOL), 0.9, b.mask, depth=0.4)
    if len(pts) > 4:
        k = rng.integers(2, len(pts) - 1)
        br = walk(rng, pts[k], ang + rng.choice((-1, 1)) * rng.uniform(0.6, 1.2),
                  rng.uniform(30, 90))
        c.line(br, width * 0.55, 0.3, gray(base - 0.25, COOL), 0.8, b.mask, depth=0.25)


def pits(c, b, base, clusters, per=(3, 8)):
    rng = c.rng
    for _ in range(clusters):
        o = b.point(rng.uniform(0.1, 0.9), rng.uniform(0.1, 0.9))
        for _ in range(rng.integers(*per)):
            p = o + rng.normal(0, 16, 2)
            r = rng.uniform(1.5, 5.5)
            a = rng.uniform(0, np.pi)
            c.dab(p[0] + 1, p[1] + 1.8, r, r * 0.65, a, gray(base + 0.14, WARM), 0.8, b.mask)
            c.dab(p[0], p[1], r, r * 0.6, a, gray(base - 0.2, COOL), 0.85, b.mask)


def stain(c, x, y, r, delta, tint, n=40, clip=None):
    """Soft uneven patch built from many faint dabs."""
    rng = c.rng
    for _ in range(n):
        p = np.array((x, y)) + rng.normal(0, r * 0.45, 2)
        rr = r * rng.uniform(0.18, 0.5)
        idx, X, Y = c.window(p[0] - rr, p[1] - rr, p[0] + rr, p[1] + rr)
        wob = 1 + 0.22 * np.sin(np.arctan2(Y - p[1], X - p[0]) * rng.integers(3, 7) + rng.uniform(0, TAU))
        cov = smooth(1.0, 0.88, np.hypot(X - p[0], Y - p[1]) / (rr * wob)) * rng.uniform(0.05, 0.13)
        if clip is not None:
            cov = cov * clip(X, Y)
        c.blend(idx, np.clip(c.rgb[idx] + delta + tint, 0, 1), cov)


def moss(c, x, y, r, along=0.0, n=240):
    """Clump of small leaf dabs: dark under-layer, mid leaves, a few lit tips."""
    rng = c.rng
    d = np.array((np.cos(along), np.sin(along)))
    nrm = np.array((-d[1], d[0]))
    for layer, (v, frac, scale) in enumerate(((0.48, 0.5, 2.2), (0.61, 0.38, 1.2), (0.78, 0.12, 0.7))):
        for _ in range(int(n * frac)):
            p = (np.array((x, y)) + d * rng.normal(0, r * 0.4) + nrm * rng.normal(0, r * 0.11)
                 - np.array((1, 2)) * layer * 2)
            s = rng.uniform(3, 8) * scale
            c.dab(p[0], p[1], s, s * rng.uniform(0.45, 0.75), rng.uniform(0, np.pi),
                  gray(v + rng.normal(0, 0.035), MOSS * (1.0 if layer < 2 else 0.8)),
                  rng.uniform(0.75, 0.97))


def mortar(c, base, angle=0.3, n=500):
    """The joint between stones: dark, loosely brushed."""
    rng = c.rng
    for _ in range(n):
        p = np.array((rng.uniform(0, c.w), rng.uniform(0, c.h)))
        a = angle + rng.normal(0, 0.5)
        d = np.array((np.cos(a), np.sin(a))) * rng.uniform(15, 55)
        c.stroke(p - d, p, p + d, rng.uniform(8, 24),
                 gray(base + rng.normal(0, 0.06), COOL), 0.7, bristle=0.4)


def outline(c, b, v, width=2.6, alpha=0.55):
    """Broken dark line on the shadow sides of a stone."""
    x0, y0, x1, y1 = b.box
    idx, X, Y = c.window(x0 - 10, y0 - 10, x1 + 10, y1 + 10)
    l, t, r, bot = b.edges(X, Y)
    d = b.sdf(X, Y)
    line = smooth(width, width * 0.35, np.abs(d + 1.0))
    shade = np.where(np.minimum(bot, r) < np.minimum(t, l), 1.0, 0.25)
    breakup = smooth(-0.55, 0.0, b.fine.at(Y + 71, X + 13))
    c.blend(idx, gray(v, COOL), line * shade * breakup * alpha)


# ------------------------------------------------------------------- floors
def floor(variant, seed):
    S = 1024
    c = Canvas(S, S, gray(0.46, COOL), seed)
    rng = c.rng
    if variant == "A":      # big bold brush planes
        mortar(c, 0.45)
        for i, box in enumerate(rows_layout(c, S, S, (250, 380), (270, 470), split=0.22)):
            b = Block(c, *box, gap=10, chamfer=(10, 40), wobble=6, seed=seed + i)
            base = NEUTRAL + rng.normal(0, 0.035)
            body(c, b, base, light=0.05)
            ang = rng.uniform(-0.9, 0.9)
            planes(c, b, base, 9, 0.06, (70, 150), ang, 0.18, alpha=(0.55, 0.9))
            planes(c, b, base, 7, 0.055, (16, 36), ang + 0.1, 0.16, alpha=(0.4, 0.75))
            bevel(c, b, hi=0.12, lo=0.14, width=10)
            edge_dabs(c, b, base, 20, (24, 90), (7, 17))
            outline(c, b, 0.38)
            if rng.random() < 0.55:
                chip(c, b, base, rng.uniform(20, 42))
    elif variant == "B":    # irregular flagstones: cracks, chips, stains
        mortar(c, 0.42)
        seeds = flag_seeds(rng, S, 3)
        cracked = set(rng.choice(len(seeds), len(seeds) // 2, replace=False))
        for i in range(len(seeds)):
            b = Flag(c, seeds, i, gap=10, wobble=6, seed=seed + i)
            base = NEUTRAL + rng.normal(0, 0.04)
            body(c, b, base, light=0.035)
            planes(c, b, base, 7, 0.035, (60, 140), rng.uniform(-1.5, 1.5), 0.3, alpha=(0.4, 0.7))
            for _ in range(rng.integers(1, 3)):
                p = b.point(rng.random(), rng.random())
                dark = rng.random() < 0.65
                stain(c, *p, rng.uniform(50, 120), (-0.11 if dark else 0.09) * STAIN,
                      COOL if dark else WARM, clip=b.mask)
            bevel(c, b, hi=0.14, lo=0.15, width=8)
            edge_dabs(c, b, base, 12)
            pits(c, b, base, rng.integers(1, 4))
            if i in cracked:
                crack(c, b, base, rng.uniform(4, 6.5), rng.uniform(0.6, 1.0))
            outline(c, b, 0.34, 2.8, 0.7)
    else:                   # "C": calm large slabs, moss in the joints
        mortar(c, 0.47)
        boxes = rows_layout(c, S, S, (320, 440), (360, 520), split=0.12)
        for i, box in enumerate(boxes):
            b = Block(c, *box, gap=12, chamfer=(24, 62), wobble=8, seed=seed + i)
            base = NEUTRAL + rng.normal(0, 0.025)
            body(c, b, base, light=0.075)
            planes(c, b, base, 11, 0.045, (80, 180), -0.6, 0.18, alpha=(0.35, 0.7))
            bevel(c, b, hi=0.12, lo=0.12, width=13)
            edge_dabs(c, b, base, 8, (40, 110), (8, 18))
            if rng.random() < 0.3:
                crack(c, b, base, 4, 0.5)
        for i in rng.choice(len(boxes), 4, replace=False):
            x0, y0, x1, y1 = boxes[i]
            if rng.random() < 0.5:
                moss(c, x0 + rng.uniform(0.2, 0.8) * (x1 - x0), y0, rng.uniform(50, 100), 0.0)
            else:
                moss(c, x0, y0 + rng.uniform(0.2, 0.8) * (y1 - y0), rng.uniform(50, 90), np.pi / 2)
    return c


# -------------------------------------------------------------------- walls
def wall(variant, seed):
    S = 1024
    c = Canvas(S, S, gray(0.47, COOL), seed)
    rng = c.rng
    mortar(c, 0.46 if variant != "B" else 0.42, angle=0.0)
    if variant == "A":      # chunky ashlar, bold strokes
        boxes = rows_layout(c, S, S, (150, 230), (220, 420))
        for i, box in enumerate(boxes):
            b = Block(c, *box, gap=10, chamfer=(10, 36), wobble=5.5, seed=seed + i)
            base = NEUTRAL + rng.normal(0, 0.045)
            body(c, b, base, light=0.07)
            planes(c, b, base, 9, 0.065, (44, 90), rng.normal(0, 0.18), 0.1, alpha=(0.55, 0.9))
            planes(c, b, base, 5, 0.055, (12, 26), rng.normal(0.4, 0.25), 0.12, alpha=(0.4, 0.7))
            bevel(c, b, hi=0.14, lo=0.17, width=11)
            edge_dabs(c, b, base, 16, (20, 80), (6, 15))
            outline(c, b, 0.36, 3.0, 0.65)
            if rng.random() < 0.45:
                chip(c, b, base, rng.uniform(18, 34))
    elif variant == "B":    # old brickwork: cracks, water streaks, broken corners
        boxes = rows_layout(c, S, S, (120, 180), (170, 340), split=0.08)
        cracked = set(rng.choice(len(boxes), len(boxes) // 6, replace=False))
        for i, box in enumerate(boxes):
            b = Block(c, *box, gap=8, chamfer=(4, 30), wobble=4, seed=seed + i)
            base = NEUTRAL + rng.normal(0, 0.055)
            body(c, b, base, light=0.04, tint=(WARM if rng.random() < 0.5 else COOL) * 0.8)
            planes(c, b, base, 8, 0.04, (30, 90), rng.normal(0, 0.3), 0.3, alpha=(0.4, 0.75))
            bevel(c, b, hi=0.14, lo=0.16, width=7)
            edge_dabs(c, b, base, 9, (14, 55), (4, 11))
            pits(c, b, base, rng.integers(0, 3))
            for _ in range(rng.integers(0, 3)):
                chip(c, b, base, rng.uniform(12, 30))
            if i in cracked:
                crack(c, b, base, 4.5, 0.9)
            outline(c, b, 0.32, 2.6, 0.75)
        for _ in range(16):  # vertical water stains over several courses
            x, y = rng.uniform(0, S), rng.uniform(0, S)
            ln = rng.uniform(140, 340)
            c.stroke((x, y), (x + rng.normal(0, 8), y + ln / 2), (x + rng.normal(0, 12), y + ln),
                     rng.uniform(26, 70), -0.085, rng.uniform(0.4, 0.8),
                     bristle=0.7, dry=0.5, head=0.03, tail=0.9, add=True)
    else:                   # "C": large calm blocks, soft top light, a little moss
        boxes = rows_layout(c, S, S, (240, 300), (340, 520))
        for i, box in enumerate(boxes):
            b = Block(c, *box, gap=11, chamfer=(18, 44), wobble=6, seed=seed + i)
            base = NEUTRAL + rng.normal(0, 0.025)
            body(c, b, base, light=0.11)
            planes(c, b, base, 9, 0.04, (60, 140), 0.0, 0.12, alpha=(0.35, 0.65))
            bevel(c, b, hi=0.13, lo=0.14, width=13)
            edge_dabs(c, b, base, 7, (40, 120), (8, 16))
            if rng.random() < 0.25:
                crack(c, b, base, 4, 0.7)
        for i in rng.choice(len(boxes), 3, replace=False):
            x0, y0, x1, y1 = boxes[i]
            moss(c, x0 + rng.uniform(0.2, 0.8) * (x1 - x0), y1, rng.uniform(60, 110), 0.0)
    return c


# ------------------------------------------------------------------ pillars
def pillar(variant, seed):
    S = 1024
    c = Canvas(S, S, gray(NEUTRAL), seed)
    c.height[:] = 1
    rng = c.rng
    whole = lambda X, Y: np.ones_like(X)

    def vertical(n, amp, width, length, alpha, base=NEUTRAL, bristle=(0.35, 0.7)):
        for _ in range(n):
            x, y = rng.uniform(0, S), rng.uniform(0, S)
            ln = rng.uniform(*length)
            tint = (WARM if rng.random() < 0.5 else COOL) * rng.random()
            c.stroke((x, y), (x + rng.normal(0, 7), y + ln / 2), (x + rng.normal(0, 10), y + ln),
                     rng.uniform(*width), gray(base + rng.normal(0, amp), tint),
                     rng.uniform(*alpha), bristle=rng.uniform(*bristle), dry=rng.uniform(0.1, 0.6))

    vertical(70, 0.045, (90, 180), (240, 520), (0.4, 0.75), bristle=(0.15, 0.35))
    if variant == "A":      # drum stones with vertical brushwork
        vertical(60, 0.065, (20, 46), (110, 320), (0.4, 0.7), bristle=(0.2, 0.45))
        for k, y in enumerate((0, 512)):
            seam_noise = Noise(S, S, 120, seed + 40 + k)
            yy = y + rng.uniform(-20, 20)
            pts = np.array([(x, yy + seam_noise.at(0, x) * 6) for x in range(-16, S + 17, 32)])
            pts[:, 1] = yy + seam_noise.at(np.zeros(len(pts)), pts[:, 0] % S) * 7
            c.line(pts - (0, 9), 5, 5, gray(NEUTRAL + 0.17, WARM), 0.8)
            c.line(pts + (0, 1), 11, 11, gray(0.36, COOL), 0.9, depth=0.6)
            c.line(pts + (0, 14), 6, 6, gray(NEUTRAL + 0.12, WARM), 0.6)
            for _ in range(46):     # shade and light dragged along the joint
                x = rng.uniform(0, S)
                lit = rng.random() < 0.5
                dy = -rng.uniform(10, 26) if lit else rng.uniform(8, 30)
                c.stroke((x, yy + dy), (x + 30, yy + dy + rng.normal(0, 3)), (x + rng.uniform(50, 120), yy + dy),
                         rng.uniform(7, 20), gray(NEUTRAL + (0.13 if lit else -0.13), WARM if lit else COOL),
                         rng.uniform(0.4, 0.75), bristle=0.5, dry=0.5)
    elif variant == "B":    # weathered: long cracks, veins, streaks
        vertical(26, 0.045, (14, 34), (100, 260), (0.35, 0.65))
        for _ in range(9):
            x, y = rng.uniform(0, S), rng.uniform(0, S)
            stain(c, x, y, rng.uniform(70, 150), -0.1, COOL)
        for _ in range(11):   # veins
            pts = walk(rng, (rng.uniform(0, S), rng.uniform(0, S)), rng.uniform(1.0, 2.1),
                       rng.uniform(150, 420), 26, 0.35)
            c.line(pts, rng.uniform(2.5, 4.5), 0.5, gray(NEUTRAL + 0.17, WARM), 0.6)
        for _ in range(6):    # cracks
            pts = walk(rng, (rng.uniform(0, S), rng.uniform(0, S)), np.pi / 2 + rng.normal(0, 0.25),
                       rng.uniform(180, 400), 22, 0.5)
            c.line(pts + (2.5, 1), 4.5, 0.4, gray(NEUTRAL + 0.17, WARM), 0.8)
            c.line(pts, 5.5, 0.6, gray(0.37, COOL), 0.9, depth=0.4)
        dummy = type("B", (), {"mask": staticmethod(whole),
                               "point": staticmethod(lambda fx, fy: np.array((fx * S, fy * S)))})
        pits(c, dummy, NEUTRAL, 16)
    else:                   # "C": painted fluting
        flutes = 6
        idx, X, Y = c.window(0, 0, S, S)
        phase = (X * flutes / S) % 1.0          # groove spans 0.12..0.88
        groove = smooth(0.08, 0.16, phase) * smooth(0.92, 0.84, phase)
        across = np.clip((phase - 0.12) / 0.76, 0, 1)
        shade = -0.15 + 0.23 * smooth(0.25, 0.9, across)   # dark left wall, lit right wall
        ridge = 0.1 * (1 - groove)
        wob = Noise(S, S, 130, seed + 9).at(Y, X)
        c.shift(idx, shade * groove * (1 + 0.25 * wob) + ridge)
        for i in range(flutes):
            x = (i + 0.12) * S / flutes
            for off, w, v, tint in ((2, 9, -0.2, COOL), (S / flutes * 0.76, 7, 0.19, WARM)):
                y = rng.uniform(0, S)
                for seg in range(3):
                    y0 = y + seg * S / 3 + rng.uniform(-20, 20)
                    ln = S / 3 * rng.uniform(0.85, 1.1)
                    c.stroke((x + off, y0), (x + off + rng.normal(0, 3), y0 + ln / 2), (x + off, y0 + ln),
                             w, gray(NEUTRAL + v, tint), 0.85, bristle=0.2, dry=0.2)
        vertical(30, 0.055, (10, 28), (60, 190), (0.25, 0.5))
        c.height[:] = 1 - 0.55 * np.sin(np.pi * np.clip((np.arange(S) * flutes / S % 1.0 - 0.12) / 0.76, 0, 1))
    return c


# --------------------------------------------------------------------- trim
def trim(variant, seed):
    """Horizontal carved band, 1024 x 256, repeats sideways."""
    W, H = 1024, 256
    c = Canvas(H, W, gray(NEUTRAL), seed)
    c.height[:] = 1
    rng = c.rng
    whole = lambda X, Y: np.ones_like(X)

    def strokes(n, amp, y0, y1, width, base=NEUTRAL):
        for _ in range(n):
            x, y = rng.uniform(0, W), rng.uniform(y0, y1)
            ln = rng.uniform(50, 200)
            tint = (WARM if rng.random() < 0.5 else COOL) * rng.random()
            c.stroke((x, y), (x + ln / 2, y + rng.normal(0, 4)), (x + ln, y + rng.normal(0, 6)),
                     rng.uniform(*width), gray(base + rng.normal(0, amp), tint),
                     rng.uniform(0.4, 0.8), clip=lambda X, Y: smooth(y0 - 9, y0 - 7, Y) * smooth(y1 + 9, y1 + 7, Y),
                     bristle=0.45, dry=0.35)

    strokes(150, 0.07, 8, H - 8, (16, 46))

    def carve(pts, w=13):
        """Incised groove: shadow, then a lit lower lip."""
        pts = np.array(pts, float)
        dense = []
        for a, b in zip(pts[:-1], pts[1:]):
            n = max(1, int(np.linalg.norm(b - a) / 22))
            for k in range(n):
                dense.append(a + (b - a) * k / n + rng.normal(0, 1.1, 2))
        dense.append(pts[-1])
        dense = np.array(dense)
        c.line(dense + (w * 0.42, w * 0.55), w * 0.55, w * 0.55, gray(NEUTRAL + 0.17, WARM), 0.9)
        c.line(dense, w, w, gray(0.42, COOL), 0.95, depth=0.55)
        c.line(dense - (w * 0.18, w * 0.22), w * 0.45, w * 0.45, gray(0.33, COOL), 0.8)

    def rail(y, lit=True):
        x = 0
        while x < W:
            ln = rng.uniform(150, 330)
            c.stroke((x - 10, y + rng.normal(0, 1)), (x + ln / 2, y + rng.normal(0, 1.5)),
                     (x + ln + 10, y + rng.normal(0, 1)), 15,
                     gray(NEUTRAL + (0.16 if lit else -0.2), WARM if lit else COOL), 0.92,
                     bristle=0.25, dry=0.15, head=0.03, tail=0.25)
            x += ln

    for y, lit in ((14, True), (30, False), (226, True), (243, False)):
        rail(y, lit)
    top, bot, mid = 62, 196, 129
    if variant == "A":      # key-fret meander
        unit = W / 6
        for i in range(6):
            x = i * unit
            u = unit / 6
            carve(((x, bot), (x, top), (x + 4.6 * u, top), (x + 4.6 * u, bot - 38),
                   (x + 2.2 * u, bot - 38), (x + 2.2 * u, mid - 6), (x + 3.3 * u, mid - 6)), 14)
            carve(((x, bot), (x + unit, bot)), 14)
    elif variant == "B":    # sun medallions between diamonds
        unit = W / 4
        for i in range(4):
            x = i * unit + unit * 0.3
            ring = [(x + np.cos(a) * 62, mid + np.sin(a) * 62) for a in np.linspace(0, TAU, 25)]
            carve(ring, 12)
            inner = [(x + np.cos(a) * 26, mid + np.sin(a) * 26) for a in np.linspace(0, TAU, 15)]
            carve(inner, 9)
            for a in np.arange(8) * TAU / 8:
                carve(((x + np.cos(a) * 34, mid + np.sin(a) * 34), (x + np.cos(a) * 49, mid + np.sin(a) * 49)), 9)
            d = x + unit / 2
            carve(((d - 42, mid), (d, mid - 56), (d + 42, mid), (d, mid + 56), (d - 42, mid)), 12)
            c.dab(d, mid, 13, 16, 0, gray(NEUTRAL + 0.15, WARM), 0.95)
    else:                   # "C": running scroll waves
        unit = W / 5
        for i in range(5):
            x = i * unit
            curl = [(x + unit * 0.58 + np.cos(a) * r, mid - 4 + np.sin(a) * r)
                    for a, r in zip(np.linspace(np.pi * 0.5, -np.pi * 2.0, 40), np.linspace(64, 12, 40))]
            sweep = [(x - unit * 0.42 + unit * t, bot - 4 - np.sin(t * np.pi / 2) ** 2 * 3 - t ** 3 * 0)
                     for t in np.linspace(0, 1, 10)]
            start = np.array(curl[0])
            sweep.append(tuple(start))
            carve(sweep + curl[1:], 13)

    for _ in range(14):
        x = rng.uniform(0, W)
        stain(c, x, rng.uniform(40, 216), rng.uniform(30, 70), -0.08, COOL, n=22)
    dummy = type("B", (), {"mask": staticmethod(whole),
                           "point": staticmethod(lambda fx, fy: np.array((fx * W, 20 + fy * (H - 40))))})
    pits(c, dummy, NEUTRAL, 9)
    for _ in range(3):
        pts = walk(rng, (rng.uniform(0, W), 6), np.pi / 2 + rng.normal(0, 0.4), rng.uniform(60, 180), 14)
        c.line(pts, 4, 0.5, gray(0.36, COOL), 0.85, depth=0.35)
    return c


KINDS = {"floor": (floor, "바닥 돌판"), "wall": (wall, "벽돌"), "pillar": (pillar, "기둥"), "trim": (trim, "장식 띠")}


def build(name):
    kind, variant = name.split("_")
    canvas = KINDS[kind][0](variant, zlib.crc32(name.encode()) % 100000)
    (OUT / "tex").mkdir(parents=True, exist_ok=True)
    canvas.image().save(OUT / "tex" / f"{name}.png")
    canvas.normal_image().save(OUT / "tex" / f"{name}_n.png")
    print("saved", name, flush=True)


if __name__ == "__main__":
    names = sys.argv[1:] or [f"{k}_{v}" for k in KINDS for v in "ABC"]
    for n in names:
        build(n)
