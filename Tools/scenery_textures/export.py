"""Write the approved drafts into the Unity project.

    python Tools/scenery_textures/export.py

Choices made by the user (2026-12-16): floor B, wall A, pillar C, trim C.
Also paints Brush.png, the mask of brush marks used on shadow sides.
"""
import numpy as np

import make
from make import KINDS, ROOT, zlib
from paint import Canvas

DEST = ROOT / "Assets" / "Arena" / "Scenery"
CHOSEN = {"Floor": "floor_B", "Wall": "wall_A", "Pillar": "pillar_C", "Trim": "trim_C"}


def brush(size=512, seed=7):
    """Mid gray with loose slanted strokes, lighter and darker."""
    c = Canvas(size, size, (0.5, 0.5, 0.5), seed)
    rng = c.rng
    for _ in range(260):
        p = np.array((rng.uniform(0, size), rng.uniform(0, size)))
        a = -1.05 + rng.normal(0, 0.16)
        d = np.array((np.cos(a), np.sin(a))) * rng.uniform(30, 110)
        v = 0.5 + rng.choice((-1, 1)) * rng.uniform(0.12, 0.34)
        c.stroke(p - d, p + rng.normal(0, 8, 2), p + d, rng.uniform(10, 34), (v, v, v),
                 rng.uniform(0.45, 0.85), bristle=0.55, dry=0.55, head=0.08, tail=0.75)
    return c


if __name__ == "__main__":
    # at game scale the draft's stains read as dirt and show the repeat: halve them
    make.STAIN = 0.45
    DEST.mkdir(parents=True, exist_ok=True)
    for out, name in CHOSEN.items():
        kind, variant = name.split("_")
        canvas = KINDS[kind][0](variant, zlib.crc32(name.encode()) % 100000)
        canvas.image().save(DEST / f"{out}.png", optimize=True)
        canvas.normal_image().save(DEST / f"{out}_Normal.png", optimize=True)
        print("exported", name, flush=True)
    brush().image().convert("L").save(DEST / "Brush.png", optimize=True)
    print("exported brush")
