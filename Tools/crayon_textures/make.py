"""Draw the crayon-grain textures in code (no image generation service).

    python Tools/crayon_textures/make.py          # writes Assets/Resources/Crayon/*.png
    python Tools/crayon_textures/make.py --sheet  # also writes logs/crayon-look/tex_sheet.png

Crayon.png  (RGBA, tiles seamlessly, sampled on world surfaces by AnimeSurface _SCENERY)
    R  paper tooth: pits and peaks of the paper, rank-equalised so a threshold = a coverage fraction
    G  wax stroke A: streaks along +u (long, slightly broken), rank-equalised
    B  wax stroke B: shorter, thinner streaks, used rotated against A for over-painted hatching
    A  broad sweeps: very long, wide streaks along +u (value variation between whole strokes)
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


def crayon(seed=11):
    rng = np.random.default_rng(seed)
    # paper tooth: bumpy at three scales (pits ~3-8 px)
    tooth = (blur(rng.random((N, N)), 1.0) * 1.0 + blur(rng.random((N, N)), 2.2) * 1.6
             + blur(rng.random((N, N)), 4.5) * 1.8)
    # normalise each octave's visual weight roughly (blur lowers variance) before equalising
    tooth = equalize(tooth)

    def streaks(sy, sx, seed_off, mix):
        r = np.random.default_rng(seed + seed_off)
        base = blur(r.random((N, N)), sy, sx)
        fine = blur(r.random((N, N)), sy * 0.45, sx * 0.5)
        # break the streak ends: slow variation across the stroke direction too
        gate = blur(r.random((N, N)), sy * 5.0, sx * 0.6)
        rough = blur(r.random((N, N)), sy * 0.22, sx * 0.10)  # ragged, bristly edges
        v = equalize(base) * (1 - mix) + equalize(fine) * mix
        v = equalize(v) * 0.70 + equalize(gate) * 0.12 + equalize(rough) * 0.18
        return equalize(v)

    g = streaks(5.5, 80.0, 1, 0.22)   # long, ~20 px wide
    b = streaks(3.0, 34.0, 2, 0.30)   # shorter, thinner
    r = np.random.default_rng(seed + 3)
    a = equalize(equalize(blur(r.random((N, N)), 24.0, 230.0)) * 0.85 + equalize(blur(r.random((N, N)), 9.0, 120.0)) * 0.15)
    out = np.stack([tooth, g, b, a], axis=-1)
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
