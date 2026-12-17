"""Comparison sheets for the drafts made by make.py.

    python Tools/scenery_textures/sheet.py

The colour and normal-map panels are an approximation of the game (colours
picked from a game capture, one sun from the upper left), not a Unity render.
"""
import numpy as np
from PIL import Image, ImageDraw, ImageFont

from make import KINDS, OUT
from paint import NEUTRAL

# lit screen colours picked from the warm-colour capture, and the map shadow tint
BASE = {"floor": (189, 166, 141), "wall": (178, 150, 134), "pillar": (137, 111, 134), "trim": (133, 108, 128)}
SHADE = np.array((0.58, 0.52, 0.74))
SUN = np.array((-0.45, 0.55, 0.70))
SUN = SUN / np.linalg.norm(SUN)
TILE_M = {"floor": 8.0, "wall": 8.0, "pillar": 6.0}
P = 440


def font(size):
    return ImageFont.truetype("C:/Windows/Fonts/malgunbd.ttf", size)


def load(name):
    col = np.asarray(Image.open(OUT / "tex" / f"{name}.png"), float) / 255
    n = np.asarray(Image.open(OUT / "tex" / f"{name}_n.png"), float) / 255 * 2 - 1
    return col, n


def shaded(col, n, kind, normal):
    """Map colour times the texture; optionally relit by the normal map."""
    out = col / NEUTRAL * (np.array(BASE[kind]) / 255)
    if normal:
        nn = n / np.maximum(np.linalg.norm(n, axis=2, keepdims=True), 1e-4)
        k = np.clip(1 + 0.75 * (nn @ SUN - SUN[2]), 0.6, 1.3)
        out = out * k[..., None]
    return np.clip(out, 0, 1)


def img(a, size):
    return Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)).resize(size, Image.LANCZOS)


def with_shadow(a):
    """Lower-right part in shadow, so both tones can be judged."""
    h, w = a.shape[:2]
    y, x = np.mgrid[0:h, 0:w]
    mask = (x / w + y / h) > 1.25
    a = a.copy()
    a[mask] *= SHADE
    return a


def sample(tex, u, v):
    h, w = tex.shape[:2]
    return tex[(v * h).astype(int) % h, (u * w).astype(int) % w]


def floor_view(tex, w, h):
    """Ground plane seen from a camera roughly like the game's (behind, a bit above)."""
    ss = 3
    W, H = w * ss, h * ss
    f = 0.5 * H / np.tan(np.radians(30))
    pitch = np.radians(14)
    y, x = np.mgrid[0:H, 0:W].astype(float)
    dx, dy = (x - W / 2) / f, (y - H / 2) / f
    down = dy * np.cos(pitch) + np.sin(pitch)
    fwd = np.cos(pitch) - dy * np.sin(pitch)
    ground = down > 0.005
    t = 3.4 / np.where(ground, down, 1)
    out = sample(tex, t * dx / TILE_M["floor"], -t * fwd / TILE_M["floor"])
    fog = np.clip((t * fwd - 12) / 60, 0, 0.75)[..., None]
    out = out * (1 - fog) + np.array((0.62, 0.53, 0.56)) * fog
    out[~ground] = (0.45, 0.37, 0.45)
    return img(out, (w, h))


def pillar_view(tex, w, h):
    """The texture wrapped on a column with two-tone toon light."""
    ss = 2
    W, H = w * ss, h * ss
    y, x = np.mgrid[0:H, 0:W].astype(float)
    r = W * 0.2
    s = (x - W / 2) / r
    on = np.abs(s) < 1
    ang = np.arcsin(np.clip(s, -1, 1))
    out = sample(tex, ang * 1.2 / TILE_M["pillar"], y / H * 7.0 / TILE_M["pillar"])
    lit = np.clip((np.sin(ang) * -0.55 + np.cos(ang) * 0.6 - 0.12) / 0.1, 0, 1)[..., None]
    out = out * (SHADE * (1 - lit) + lit)
    out[~on] = (0.45, 0.37, 0.45)
    return img(out, (w, h))


def caption(d, x, y, text, size=20):
    d.text((x, y), text, font=font(size), fill=(240, 236, 230))


def block_sheet(kind):
    title = KINDS[kind][1]
    heads = ["한 장 (원본)", "3×3 타일", "지금 맵 색 · 노말 끔", "지금 맵 색 · 노말 켬",
             "게임 시점 흉내" if kind == "floor" else "기둥에 두른 모습" if kind == "pillar" else "가까이 (노말 켬)"]
    cols = len(heads)
    sheet = Image.new("RGB", (cols * (P + 10) + 10, 90 + 3 * (P + 44)), (28, 24, 32))
    d = ImageDraw.Draw(sheet)
    caption(d, 14, 10, f"{title} 시안 — 오른쪽 아래 삼각형은 그림자 색 (Unity 화면이 아니라 근사 미리보기)", 24)
    for i, h in enumerate(heads):
        caption(d, 14 + i * (P + 10), 52, h)
    for row, v in enumerate("ABC"):
        name = f"{kind}_{v}"
        col, n = load(name)
        y = 90 + row * (P + 44)
        caption(d, 14, y, f"{title} {v}", 22)
        y += 32
        three = lambda a: np.tile(a, (3, 3, 1))
        off, on = shaded(col, n, kind, False), shaded(col, n, kind, True)
        panels = [img(col, (P, P)), img(three(col), (P, P)),
                  img(with_shadow(three(off)), (P, P)), img(with_shadow(three(on)), (P, P))]
        if kind == "floor":
            panels.append(floor_view(on, P, P))
        elif kind == "pillar":
            panels.append(pillar_view(on, P, P))
        else:
            panels.append(img(on[:600, :600], (P, P)))
        for i, p in enumerate(panels):
            sheet.paste(p, (10 + i * (P + 10), y))
    sheet.save(OUT / f"sheet_{kind}.png")


def trim_sheet():
    W, H = 880, 220
    sheet = Image.new("RGB", (2 * (W + 10) + 10, 60 + 3 * (H + 34 + W // 8 + 34 + 20)), (28, 24, 32))
    d = ImageDraw.Draw(sheet)
    caption(d, 14, 10, "장식 띠 시안 (Unity 화면이 아니라 근사 미리보기)", 24)
    for row, v in enumerate("ABC"):
        col, n = load(f"trim_{v}")
        y = 60 + row * (H + 34 + W // 8 + 34 + 20)
        panels = [("한 장 (원본)", img(col, (W, H))),
                  ("3×3 타일", img(np.tile(col, (3, 3, 1)), (W, H))),
                  ("지금 맵 색 · 노말 끔", img(with_shadow(np.tile(shaded(col, n, "trim", False), (1, 2, 1))), (W, H // 1))),
                  ("지금 맵 색 · 노말 켬", img(with_shadow(np.tile(shaded(col, n, "trim", True), (1, 2, 1))), (W, H // 1)))]
        for i, (head, p) in enumerate(panels):
            px, py = 10 + (i % 2) * (W + 10), y + (i // 2) * (H + 34)
            caption(d, px + 4, py, f"장식 띠 {v} · {head}")
            if i >= 2:  # two tiles side by side keep their proportion
                p = p.resize((W, W // 8))
            sheet.paste(p, (px, py + 30))
    sheet.save(OUT / "sheet_trim.png")


def normal_sheet():
    """Close-up, normal map off / on."""
    S = 700
    names = ["floor_B", "wall_A", "trim_A"]
    sheet = Image.new("RGB", (2 * (S + 10) + 10, 60 + 34 + S + 34 + S + 34 + 230), (28, 24, 32))
    d = ImageDraw.Draw(sheet)
    caption(d, 14, 10, "노말맵 가까이 비교 — 왼쪽 끔, 오른쪽 켬 (근사 미리보기)", 24)
    y = 60
    for name in names:
        kind = name.split("_")[0]
        col, n = load(name)
        size = (S, 220) if kind == "trim" else (S, S)
        crop = (slice(0, 256), slice(0, 815)) if kind == "trim" else (slice(60, 572), slice(60, 572))
        for i, on in enumerate((False, True)):
            x = 10 + i * (S + 10)
            caption(d, x + 4, y, f"{KINDS[kind][1]} {name[-1]} · 노말 {'켬' if on else '끔'}")
            sheet.paste(img(shaded(col, n, kind, on)[crop], size), (x, y + 30))
        y += size[1] + 34
    sheet.save(OUT / "sheet_normal.png")


if __name__ == "__main__":
    for kind in ("floor", "wall", "pillar"):
        block_sheet(kind)
    trim_sheet()
    normal_sheet()
    print("sheets saved to", OUT)
