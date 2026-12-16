"""Stroke-based painting on a wrapping (seamless) canvas.

Everything is drawn with modular pixel indices or periodic noise, so any
canvas tiles without seams. Values are sRGB floats; NEUTRAL is the gray that
means "leave the map colour unchanged" when the game multiplies it in.
"""
import numpy as np

NEUTRAL = 0.72


def smooth(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


class Noise:
    """Periodic value noise over a (h, w) torus."""

    def __init__(self, h, w, cell, seed):
        rng = np.random.default_rng(seed)
        self.gh, self.gw = max(1, round(h / cell)), max(1, round(w / cell))
        self.h, self.w = h, w
        self.g = rng.random((self.gh, self.gw)) * 2 - 1

    def at(self, y, x):
        fy, fx = y / self.h * self.gh, x / self.w * self.gw
        iy, ix = np.floor(fy).astype(int), np.floor(fx).astype(int)
        ty, tx = fy - iy, fx - ix
        ty, tx = ty * ty * (3 - 2 * ty), tx * tx * (3 - 2 * tx)
        y0, x0 = iy % self.gh, ix % self.gw
        y1, x1 = (iy + 1) % self.gh, (ix + 1) % self.gw
        g = self.g
        return ((g[y0, x0] * (1 - tx) + g[y0, x1] * tx) * (1 - ty)
                + (g[y1, x0] * (1 - tx) + g[y1, x1] * tx) * ty)


class Canvas:
    def __init__(self, h, w, color, seed):
        self.h, self.w = h, w
        self.rgb = np.empty((h, w, 3))
        self.rgb[:] = color
        self.height = np.zeros((h, w))  # 0 = joint, 1 = stone face
        self.rng = np.random.default_rng(seed)

    # ---- windows --------------------------------------------------------
    def window(self, x0, y0, x1, y1):
        """Pixel grid of a box (may cross the border): index + coordinates."""
        x0, y0 = int(np.floor(x0)), int(np.floor(y0))
        x1, y1 = int(np.ceil(x1)), int(np.ceil(y1))
        x1, y1 = min(x1, x0 + self.w), min(y1, y0 + self.h)
        xs, ys = np.arange(x0, max(x1, x0 + 1)), np.arange(y0, max(y1, y0 + 1))
        X, Y = np.meshgrid(xs.astype(float), ys.astype(float))
        return np.ix_(ys % self.h, xs % self.w), X, Y

    def raise_(self, idx, value, cover):
        region = self.height[idx]
        self.height[idx] = region * (1 - cover) + value * cover

    def dent(self, idx, depth, cover):
        self.height[idx] = np.minimum(self.height[idx], 1 - depth * np.clip(cover, 0, 1))

    def blend(self, idx, color, alpha):
        region = self.rgb[idx]
        a = np.clip(alpha, 0, 1)[..., None]
        self.rgb[idx] = region * (1 - a) + np.asarray(color) * a

    def shift(self, idx, delta, alpha=1.0):
        """Lighten (+) or darken (-) keeping hue."""
        region = self.rgb[idx]
        self.rgb[idx] = np.clip(region + (np.asarray(delta) * alpha)[..., None], 0, 1)

    # ---- strokes --------------------------------------------------------
    def stroke(self, p0, p1, p2, width, color, alpha=1.0, clip=None,
               bristle=0.5, dry=0.35, head=0.12, tail=0.7, add=False):
        """One brush stroke along the quadratic curve p0 -> p1 -> p2 (x, y).

        clip: function(X, Y) -> coverage that keeps paint inside a shape.
        add:  color is a brightness delta instead of a paint colour.
        """
        p = np.array([p0, p1, p2], float)
        length = np.linalg.norm(p[1] - p[0]) + np.linalg.norm(p[2] - p[1])
        n = int(np.clip(length / max(width, 6) * 3, 4, 22))
        t = np.linspace(0, 1, n + 1)[:, None]
        pts = (1 - t) ** 2 * p[0] + 2 * (1 - t) * t * p[1] + t ** 2 * p[2]
        m = width + 2
        idx, X, Y = self.window(pts[:, 0].min() - m, pts[:, 1].min() - m,
                                pts[:, 0].max() + m, pts[:, 1].max() + m)
        a = pts[:-1]
        d = pts[1:] - a
        len2 = np.maximum((d ** 2).sum(1), 1e-6)
        px = X[..., None] - a[:, 0]
        py = Y[..., None] - a[:, 1]
        raw = (px * d[:, 0] + py * d[:, 1]) / len2
        u = np.clip(raw, 0, 1)
        dx, dy = px - u * d[:, 0], py - u * d[:, 1]
        dist2 = dx * dx + dy * dy
        k = dist2.argmin(-1)
        take = k[..., None]
        along = (k + np.take_along_axis(u, take, -1)[..., 0]) / n
        cross = (d[k, 0] * np.take_along_axis(py, take, -1)[..., 0]
                 - d[k, 1] * np.take_along_axis(px, take, -1)[..., 0])
        side = cross / np.sqrt(len2[k])
        # flat brush: width swells a little then thins, both ends cut on a slant
        w = width * 0.5 * (0.82 + 0.18 * np.clip(along / head, 0, 1)) * (1 - tail * 0.6 * along ** 2)
        cover = smooth(-0.8, 0.8, w - np.abs(side))
        slant = self.rng.uniform(-0.8, 0.8, 2)
        rag = self.rng.random(9)
        v = np.clip((side / np.maximum(w, 1e-3) * 0.5 + 0.5) * 8, 0, 7.999)
        i = v.astype(int)
        h = rag[i] + (rag[i + 1] - rag[i]) * (v - i)
        start = raw[..., 0] * np.sqrt(len2[0]) + side * slant[0] + (h - 0.5) * width * 0.5
        stop = (1 - raw[..., -1]) * np.sqrt(len2[-1]) + side * slant[1] + (h - 0.5) * width * (0.3 + dry)
        cover = cover * smooth(-1.0, 1.0, start) * smooth(-1.0, 1.0 + width * dry * 0.4, stop)
        if bristle > 0:
            cover = cover * (1 - bristle * 0.55 * smooth(0.35, 0.9, 1 - h))
        cover = cover * alpha
        if clip is not None:
            cover = cover * clip(X, Y)
        if add:
            self.shift(idx, color * np.ones_like(cover), cover)
        else:
            self.blend(idx, color, cover)

    def dab(self, x, y, rx, ry, angle, color, alpha=1.0, clip=None, soft=0.9, add=False):
        r = max(rx, ry) + 2
        idx, X, Y = self.window(x - r, y - r, x + r, y + r)
        c, s = np.cos(angle), np.sin(angle)
        u = ((X - x) * c + (Y - y) * s) / rx
        v = (-(X - x) * s + (Y - y) * c) / ry
        cover = smooth(-soft, soft, (1 - np.sqrt(u * u + v * v)) * min(rx, ry)) * alpha
        if clip is not None:
            cover = cover * clip(X, Y)
        if add:
            self.shift(idx, color * np.ones_like(cover), cover)
        else:
            self.blend(idx, color, cover)

    def line(self, pts, w0, w1, color, alpha=1.0, clip=None, depth=0.0):
        """Crisp tapered polyline (cracks, carved grooves)."""
        pts = np.asarray(pts, float)
        n = len(pts) - 1
        for i in range(n):
            a, b = pts[i], pts[i + 1]
            wa, wb = w0 + (w1 - w0) * i / n, w0 + (w1 - w0) * (i + 1) / n
            m = max(wa, wb) + 2
            idx, X, Y = self.window(min(a[0], b[0]) - m, min(a[1], b[1]) - m,
                                    max(a[0], b[0]) + m, max(a[1], b[1]) + m)
            d = b - a
            u = np.clip(((X - a[0]) * d[0] + (Y - a[1]) * d[1]) / max(d @ d, 1e-6), 0, 1)
            dist = np.hypot(X - a[0] - u * d[0], Y - a[1] - u * d[1])
            cover = smooth(-0.8, 0.8, (wa + (wb - wa) * u) * 0.5 - dist) * alpha
            if clip is not None:
                cover = cover * clip(X, Y)
            if depth:
                self.dent(idx, depth, cover)
            # max-like blend so joints between segments do not double up
            region = self.rgb[idx]
            target = region * (1 - cover[..., None]) + np.asarray(color) * cover[..., None]
            darker = np.mean(color) < 0.5
            self.rgb[idx] = np.minimum(region, target) if darker else np.maximum(region, target)

    def image(self):
        from PIL import Image
        return Image.fromarray((np.clip(self.rgb, 0, 1) * 255 + 0.5).astype(np.uint8))

    def normal_image(self, strength=5.0):
        """Tangent-space normal map (OpenGL / Unity: green up)."""
        from PIL import Image
        h = self.height
        for _ in range(3):  # soften, wrapping
            h = (h * 2 + np.roll(h, 1, 0) + np.roll(h, -1, 0) + np.roll(h, 1, 1) + np.roll(h, -1, 1)) / 6
        dx = (np.roll(h, -1, 1) - np.roll(h, 1, 1)) * strength
        dy = (np.roll(h, 1, 0) - np.roll(h, -1, 0)) * strength
        n = np.dstack((-dx, -dy, np.ones_like(h)))
        n /= np.linalg.norm(n, axis=2, keepdims=True)
        return Image.fromarray(((n * 0.5 + 0.5) * 255 + 0.5).astype(np.uint8))
