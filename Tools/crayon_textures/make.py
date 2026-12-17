"""Draw the crayon-grain textures in code (no image generation service).

    python Tools/crayon_textures/make.py          # writes Assets/Resources/Crayon/*.png
    python Tools/crayon_textures/make.py --sheet  # also writes logs/crayon-look/tex_sheet.png

Crayon.png  (RGBA, tiles seamlessly, sampled on world surfaces by AnimeSurface _SCENERY)
    R  paper tooth: pits and peaks of the paper, rank-equalised so a threshold = a coverage fraction
    G  wax strokes: short strokes, scattered directions, each with its own tone, laid over each other (rank-equalised)
    B  hatching dabs: smaller, thinner strokes for the mid tone (rank-equalised)
    A  ridge: bright along the edge of the topmost stroke of G (where one colour was laid over another)
Paper.png   (RGB, tiles seamlessly, sampled on screen by CrayonScreen at 1080p pixel scale)
    R  fine tooth, G  medium tooth (3-6 px), B  faint large mottling

All numbers are eyeballed placeholders.
"""
import argparse
import pathlib

import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter

ROOT = pathlib.Path(__file__).resolve().parents[2]
DEST = ROOT / "Assets" / "Resources" / "Crayon"
N = 1024


def blur(a, sy, sx=None):
    return gaussian_filter(a, (sy, sy if sx is None else sx), mode="wrap")


def equalize(a):
    """Rank transform to a uniform 0..1 distribution."""
    flat = a.ravel()
    order = np.argsort(flat, kind="stable")
    ranks = np.empty(flat.size)
    ranks[order] = np.linspace(0, 1, flat.size)
    return ranks.reshape(a.shape)


def fibres(rng, count, length, seed_angle=None, width=1.0):
    """Short wrapped line segments, accumulated then lightly blurred, 0..1."""
    img = np.zeros((N, N))
    for _ in range(count):
        cx, cy = rng.uniform(0, N, 2)
        ang = rng.uniform(0, np.pi) if seed_angle is None else seed_angle + rng.normal(0, 0.5)
        ln = rng.uniform(*length)
        t = np.linspace(-ln / 2, ln / 2, int(ln * 1.5))
        # slightly curved
        bend = rng.normal(0, 0.012)
        x = cx + np.cos(ang) * t - np.sin(ang) * t * t * bend
        y = cy + np.sin(ang) * t + np.cos(ang) * t * t * bend
        w = rng.uniform(0.5, 1.0)
        np.add.at(img, (np.round(y).astype(int) % N, np.round(x).astype(int) % N), w)
    img = blur(img, width * 0.7)
    return np.clip(img / max(img.max() * 0.45, 1e-6), 0, 1)


def strokes(rng, tooth, count, length, width, bases, spread, fine_k):
    """Draw short crayon strokes one over another on a wrapping canvas.

    Every stroke has its own tone, length, width and direction (bases +- spread), ragged edges (from the
    paper tooth), bristle streaks along its length and dry, broken ends. Later strokes cover earlier ones,
    so the stroke edges show where one colour was laid over another.
    Returns (tone 0..1, ridge 0..1): ridge is bright along the edge of the topmost stroke.
    """
    field = np.full((N, N), 0.5)
    ridge = np.zeros((N, N))
    for _ in range(count):
        cx, cy = rng.uniform(0, N, 2)
        ang = rng.choice(bases) + rng.normal(0, spread)
        L = rng.uniform(*length)
        W = rng.uniform(*width)
        h = int(L / 2 + W + 6)
        ys = (np.arange(-h, h + 1) + int(cy)) % N
        xs = (np.arange(-h, h + 1) + int(cx)) % N
        gy, gx = np.meshgrid(np.arange(-h, h + 1) - (cy - int(cy)), np.arange(-h, h + 1) - (cx - int(cx)), indexing="ij")
        c, s_ = np.cos(ang), np.sin(ang)
        u = gx * c + gy * s_
        v = -gx * s_ + gy * c
        t = tooth[np.ix_(ys, xs)]
        rag = (t - 0.5) * 0.30 * W
        half = L / 2
        # taper both ends, slightly narrower towards them
        wv = W / 2 * (1 - 0.35 * (np.abs(u) / half) ** 2)
        across = np.clip((wv - np.abs(v) + rag) / 1.6, 0, 1)
        along = np.clip((half - np.abs(u) + rag * 1.5) / 2.5, 0, 1)
        cov = across * along
        if not cov.any():
            continue
        # bristle streaks across the stroke width, dry ends
        k = max(3, int(W / fine_k))
        bristle = np.interp(v, np.linspace(-W, W, k * 2), rng.uniform(0.7, 1.0, k * 2))
        end = np.clip((np.abs(u) / half - 0.45) / 0.55, 0, 1)
        dry = rng.uniform(0.35, 0.8)
        gap = np.clip((t - dry * end * 0.9) / 0.12 + 0.5, 0, 1)
        op = rng.uniform(0.75, 1.0)
        cov = cov * gap * op
        tone = rng.uniform(0.08, 0.92)
        sl = np.ix_(ys, xs)
        field[sl] = field[sl] * (1 - cov) + (tone * 0.85 + 0.15 * bristle * tone + 0.075 * (1 - bristle)) * cov
        edge = 4 * across * (1 - across) * along * (cov > 0.4)
        ridge[sl] = np.maximum(ridge[sl] * (1 - cov), np.clip(edge, 0, 1) * op)
    return field, ridge


def crayon(seed=11):
    rng = np.random.default_rng(seed)
    # paper tooth: bumpy at three scales (pits ~3-8 px)
    tooth = (blur(rng.random((N, N)), 1.0) * 1.0 + blur(rng.random((N, N)), 2.2) * 1.6
             + blur(rng.random((N, N)), 4.5) * 1.8)
    tooth = equalize(tooth)
    # G: main strokes, short and in scattered directions around two hand angles (layered, not parallel)
    g, ridge = strokes(np.random.default_rng(seed + 1), tooth, 1700, (50, 150), (12, 22), [0.1, 1.15], 0.40, 5)
    # B: smaller hatching dabs for the mid tone, again scattered
    b, _ = strokes(np.random.default_rng(seed + 2), tooth, 2000, (40, 100), (8, 14), [-0.45, 0.5], 0.22, 4)
    g = equalize(g + (tooth - 0.5) * 0.02)
    b = equalize(b + (tooth - 0.5) * 0.02)
    out = np.stack([tooth, g, b, np.clip(ridge, 0, 1)], axis=-1)
    return (out * 255 + 0.5).astype(np.uint8)


def paper(seed=23):
    rng = np.random.default_rng(seed)
    tooth = blur(rng.random((N, N)), 0.7) * 1.0 + blur(rng.random((N, N)), 1.5) * 1.3 + blur(rng.random((N, N)), 3.0) * 1.0
    tooth = equalize(tooth)
    fib = equalize(blur(rng.random((N, N)), 2.0) + blur(rng.random((N, N)), 3.4) * 0.8)
    mott = equalize(blur(rng.random((N, N)), 22))
    out = np.stack([tooth, fib, mott], axis=-1)
    return (out * 255 + 0.5).astype(np.uint8)


def sheet(c, p):
    """Contact sheet: each channel of both textures, 2x2 tiles of the stroke maps."""
    cells = []
    for img, names in ((c, "tooth strokeA strokeB fibres"), (p, "tooth fibres mottling")):
        for i, name in enumerate(names.split()):
            cells.append(Image.fromarray(img[..., i]).resize((384, 384), Image.LANCZOS))
    w = 4 * 388
    s = Image.new("L", (w, 2 * 388), 255)
    for i, cell in enumerate(cells):
        s.paste(cell, ((i % 4) * 388, (i // 4) * 388))
    out = ROOT / "logs" / "crayon-look"
    out.mkdir(parents=True, exist_ok=True)
    s.save(out / "tex_sheet.png")


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--sheet", action="store_true")
    args = ap.parse_args()
    DEST.mkdir(parents=True, exist_ok=True)
    c, p = crayon(), paper()
    Image.fromarray(c, "RGBA").save(DEST / "Crayon.png", optimize=True)
    Image.fromarray(p, "RGB").save(DEST / "Paper.png", optimize=True)
    if args.sheet:
        sheet(c, p)
    print("wrote", DEST)
