# 지렁이 보스 디테일 모델: 공용 도구 (잡음 · 회전체 · 뿔 · 텍스처 칠하기 · 메시 만들기)
import bpy, math, os, numpy as np
TAU = 2 * math.pi
CZ = 1.721      # 몸 중심축 높이 (원본과 같음)
SEG = 1.7       # 마디 뼈 사이 거리
Y0 = 1.084      # 첫 몸 뼈 자리

def sstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def mix(a, b, t):
    return a + (b - a) * t

class Noise:
    """둘레(u 0..1)로는 이어지고 길이(y, m)로는 자유로운 부드러운 잡음 (대략 -1..1)"""
    def __init__(s, seed, m0, m1, kmax, n=16, power=0.7):
        r = np.random.default_rng(seed)
        s.m = r.integers(m0, m1 + 1, n) * r.choice([-1, 1], n)
        s.k = r.uniform(-kmax, kmax, n); s.p = r.uniform(0, TAU, n)
        a = 1 / np.maximum(1, np.abs(s.m) / max(1, m0)) ** power
        s.a = a / math.sqrt((a * a).sum() * 0.5) * 0.6
    def __call__(s, u, y):
        u = np.asarray(u, np.float32); y = np.asarray(y, np.float32); o = 0
        for m, k, p, a in zip(s.m, s.k, s.p, s.a): o = o + np.float32(a) * np.cos(np.float32(TAU * m) * u + np.float32(k) * y + np.float32(p))
        return o

class Profile:
    """(y, r) 점들을 잇는 부드러운 곡선. side = 바깥쪽 법선의 부호"""
    def __init__(s, pts, side=1, n=1600):
        P = np.array(pts, float); Q = np.vstack([2 * P[0] - P[1], P, 2 * P[-1] - P[-2]]); out = []
        for i in range(1, len(Q) - 2):
            a, b, c, d = Q[i - 1:i + 3]
            k0 = np.linalg.norm(b - a) ** .5; k1 = np.linalg.norm(c - b) ** .5; k2 = np.linalg.norm(d - c) ** .5
            t = np.linspace(0, 1, 40, endpoint=False)[:, None]
            m1 = (c - b) + k1 * ((b - a) / k0 - (c - a) / (k0 + k1)); m2 = (c - b) + k1 * ((d - c) / k2 - (d - b) / (k1 + k2))
            out.append((2 * t**3 - 3 * t**2 + 1) * b + (t**3 - 2 * t**2 + t) * m1 + (-2 * t**3 + 3 * t**2) * c + (t**3 - t**2) * m2)
        C = np.vstack(out + [P[-1:]]); L = np.r_[0, np.cumsum(np.linalg.norm(np.diff(C, axis=0), axis=1))]
        s.length = L[-1]; s.t = np.linspace(0, 1, n)
        s.c = np.stack([np.interp(s.t * L[-1], L, C[:, i]) for i in (0, 1)], 1)
        T = np.gradient(s.c, axis=0); T /= np.linalg.norm(T, axis=1)[:, None] + 1e-9
        s.n = np.stack([-T[:, 1], T[:, 0]], 1) * side
    def at(s, v):
        v = np.clip(v, 0, 1)
        return tuple(np.interp(v, s.t, a) for a in (s.c[:, 0], s.c[:, 1], s.n[:, 0], s.n[:, 1]))
    def y(s, v): return np.interp(v, s.t, s.c[:, 0])
    def find(s, y, first=True):
        """y를 지나는 자리(0..1). first=False면 마지막으로 지나는 곳"""
        d = s.c[:, 0] - y; i = np.nonzero(d[:-1] * d[1:] <= 0)[0]
        return float(s.t[i[0] if first else i[-1]])

def xyz(u, y, r):
    a = TAU * np.asarray(u); return np.stack([r * np.cos(a), np.broadcast_to(y, np.shape(r)), r * np.sin(a) + CZ], -1)

def rows_for(prof, D, warp, n, samples=24):
    """굴곡이 심한 곳에 촘촘하게 놓은 세로 줄 자리"""
    w = np.linspace(0, 1, 800); u = (np.arange(samples) + .5) / samples
    W, U = np.meshgrid(w, u, indexing='ij'); y, r, ny, nr = prof.at(W + warp(U, W)); d = D(U, W)
    Y = y + ny * d; R = r + nr * d
    ty = np.gradient(Y, axis=0); tr = np.gradient(R, axis=0); a = np.unwrap(np.arctan2(tr, ty), axis=0)
    turn = np.abs(np.gradient(a, axis=0)).mean(1); step = np.hypot(ty, tr).mean(1)
    k = np.ones(25) / 25; turn = np.convolve(np.pad(turn, 12, 'edge'), k, 'valid')
    dens = step / step.sum() + 1.1 * turn / turn.sum(); c = np.r_[0, np.cumsum(dens)[:-1]]; c /= c[-1]
    return np.interp(np.linspace(0, 1, n), c, w)

class Part:
    """면 · UV · 재질 · 뼈 무게를 모으는 통"""
    def __init__(s): s.v = []; s.f = []; s.uv = []; s.m = []; s.anchor = []; s.n = 0
    def grid(s, P, UV, mat, wrap=False, flip=False, anchor=None):
        """P: 줄×칸×3. wrap이면 칸 방향으로 닫힘(UV는 칸+1). anchor = 이 조각이 통째로 따라갈 y"""
        R, C = P.shape[:2]; i = np.arange(R - 1)[:, None]; j = np.arange(C if wrap else C - 1)[None]
        k = (j + 1) % C; a = i * C + j; b = i * C + k; c = (i + 1) * C + k; d = (i + 1) * C + j
        q = np.stack(np.broadcast_arrays(a, b, c, d), -1).reshape(-1, 4) + s.n
        t = np.stack(np.broadcast_arrays(UV[i, j, 0], UV[i, j + 1, 0], UV[i + 1, j + 1, 0], UV[i + 1, j, 0],
                                         UV[i, j, 1], UV[i, j + 1, 1], UV[i + 1, j + 1, 1], UV[i + 1, j, 1]), -1).reshape(-1, 2, 4).transpose(0, 2, 1)
        if flip: q = q[:, ::-1]; t = t[:, ::-1]
        V = P.reshape(-1, 3); s.v.append(V); s.f.append(q); s.uv.append(t); s.m.append(np.full(len(q), mat))
        s.anchor.append(V[:, 1].copy() if anchor is None else np.full(len(V), anchor)); s.n += len(V)
    def build(s, name, mats, arm, bones):
        V = np.vstack(s.v); F = np.vstack(s.f); T = np.vstack(s.uv); M = np.concatenate(s.m); A = np.concatenate(s.anchor)
        me = bpy.data.meshes.new(name); me.vertices.add(len(V)); me.vertices.foreach_set('co', V.astype(np.float32).ravel())
        me.loops.add(F.size); me.loops.foreach_set('vertex_index', F.astype(np.int32).ravel())
        me.polygons.add(len(F)); me.polygons.foreach_set('loop_start', np.arange(0, F.size, 4, dtype=np.int32))
        me.polygons.foreach_set('material_index', M.astype(np.int32)); me.polygons.foreach_set('use_smooth', np.ones(len(F), bool))
        me.uv_layers.new(name='UVMap').data.foreach_set('uv', T.astype(np.float32).ravel())
        for m in mats: me.materials.append(m)
        me.attributes.new('anchor', 'FLOAT', 'POINT').data.foreach_set('value', A.astype(np.float32))
        me.update(); me.validate()
        import bmesh
        bm = bmesh.new(); bm.from_mesh(me); bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5); bmesh.ops.dissolve_degenerate(bm, dist=1e-6, edges=bm.edges)
        bmesh.ops.triangulate(bm, faces=bm.faces); bm.to_mesh(me); bm.free()
        o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o); o.parent = arm
        # 어느 뼈를 따라갈지는 정점 속성으로 들고 다님 (점을 합치면 번호가 바뀜)
        ay = np.empty(len(me.vertices), np.float32); me.attributes['anchor'].data.foreach_get('value', ay); me.attributes.remove(me.attributes['anchor'])
        W = bones(ay); groups = {}
        for b in sorted({b for w in W for b, _ in w}): groups[b] = o.vertex_groups.new(name=b)
        for i, w in enumerate(W):
            for b, x in w:
                if x > .002: groups[b].add([i], float(x), 'REPLACE')
        o.modifiers.new('Armature', 'ARMATURE').object = arm
        return o

def lathe(part, prof, D, warp, nu, rows, mat, uvbox, dy=0.0, side=1, rot=0.0, shift=None):
    """회전체 조각. uvbox = (v0, v1): 텍스처에서 쓰는 세로 범위. shift(u, w) = y로 더 미는 양"""
    u = np.arange(nu) / nu; W, U = np.meshgrid(rows, u, indexing='ij'); y, r, ny, nr = prof.at(W + warp(U, W)); d = D(U, W)
    Y = y + ny * d + (shift(U, W) if shift else 0) + dy
    P = xyz(U + rot, Y, r + nr * d)
    uu = np.arange(nu + 1) / nu; Wt, Ut = np.meshgrid(rows, uu, indexing='ij')
    part.grid(P, np.stack([Ut, mix(uvbox[0], uvbox[1], Wt)], -1), mat, wrap=True, flip=side > 0)

def bez(P, t):
    P = np.array(P, float); t = np.asarray(t)[:, None]
    if len(P) == 3: return (1 - t)**2 * P[0] + 2 * t * (1 - t) * P[1] + t * t * P[2]
    return (1 - t)**3 * P[0] + 3 * t * (1 - t)**2 * P[1] + 3 * t * t * (1 - t) * P[2] + t**3 * P[3]

def tube(part, C, side_dir, rx, rz, sides, mat, uv, anchor=None, lens=1.0, ridge=None, seed=0):
    """곡선 C(점들)를 따라가는 뿔 · 막대. side_dir = 납작한 쪽 방향. uv = (u0, u1, v0, v1)"""
    C = np.asarray(C, float); T = np.gradient(C, axis=0); T /= np.linalg.norm(T, axis=1)[:, None]
    X = side_dir - (T @ side_dir)[:, None] * T; X /= np.linalg.norm(X, axis=1)[:, None]; Z = np.cross(T, X)
    a = TAU * np.arange(sides) / sides; ca = np.cos(a); sa = np.sin(a)
    cx = np.sign(ca) * np.abs(ca) ** lens; k = np.ones((len(C), sides))
    if ridge is not None: k = ridge(np.linspace(0, 1, len(C))[:, None], a[None])
    P = C[:, None] + X[:, None] * (np.asarray(rx)[:, None] * cx * k)[..., None] + Z[:, None] * (np.asarray(rz)[:, None] * sa * k)[..., None]
    U = np.linspace(uv[0], uv[1], sides + 1); V = np.linspace(uv[2], uv[3], len(C))
    VV, UU = np.meshgrid(V, U, indexing='ij'); part.grid(P, np.stack([UU, VV], -1), mat, wrap=True, anchor=anchor)

# ───────── 텍스처 ─────────
def gauss(F, sx, sy):
    """가로로는 이어지는 흐리기 (FFT). F: 줄×칸"""
    H, W = F.shape; p = min(H, int(4 * sy) + 1); G = np.pad(F, ((p, p), (0, 0)), 'reflect')
    fy = np.fft.fftfreq(G.shape[0])[:, None]; fx = np.fft.rfftfreq(W)[None]
    k = np.exp(-2 * math.pi**2 * ((fy * sy)**2 + (fx * sx)**2))
    return np.fft.irfft2(np.fft.rfft2(G) * k, s=G.shape)[p:p + H]

def splat(H, W, xs, ys, rs, strength=1.0):
    """둥근 점들을 찍은 그림 (0..1)"""
    out = np.zeros((H, W), np.float32)
    for x, y, r in zip(xs, ys, rs):
        n = int(r * 2) + 2; yy = np.arange(max(0, int(y) - n), min(H, int(y) + n + 1)); xx = np.arange(int(x) - n, int(x) + n + 1)
        if not len(yy): continue
        d = np.hypot(yy[:, None] - y, xx[None] - x) / r; s = strength * np.clip(1.4 - d, 0, 1)
        ix = np.ix_(yy, xx % W); out[ix] = np.maximum(out[ix], s)
    return out

def strokes(H, W, seed, n, length, width, slope, wander=.25, taper=True):
    """손으로 그은 가는 선들 (0..1). slope = 가로 방향 기준 각도(rad) 범위"""
    r = np.random.default_rng(seed); xs = []; ys = []; rs = []
    for _ in range(n):
        x, y = r.uniform(0, W), r.uniform(0, H); a = r.uniform(*slope); L = r.uniform(*length); w = r.uniform(*width); m = max(3, int(L / max(1, w)))
        for i in range(m):
            t = i / (m - 1); xs.append(x); ys.append(y); rs.append(max(.6, w * (math.sin(math.pi * t) if taper else 1 - .8 * t)))
            a += r.normal(0, wander) * .3; x += math.cos(a) * L / m; y += math.sin(a) * L / m
    return splat(H, W, xs, ys, rs)

def branches(H, W, seed, n, length, width, a0=(0, TAU), depth=3):
    """갈라지는 핏줄 (0..1)"""
    r = np.random.default_rng(seed); xs = []; ys = []; rs = []
    def go(x, y, a, L, w, d):
        m = max(3, int(L / 2.5))
        for i in range(m):
            t = i / m; xs.append(x); ys.append(y); rs.append(max(.7, w * (1 - .55 * t)))
            a += r.normal(0, .16); x += math.cos(a) * 2.5; y += math.sin(a) * 2.5
            if d and r.random() < 2.2 / m: go(x, y, a + r.choice([-1, 1]) * r.uniform(.5, .9), L * .55, w * .6, d - 1)
    for _ in range(n): go(r.uniform(0, W), r.uniform(0, H), r.uniform(*a0), r.uniform(*length), r.uniform(*width), depth)
    return splat(H, W, xs, ys, rs)

def tint(img, color, mask):
    return img * (1 + (np.array(color, np.float32) - 1) * mask[..., None])

def save_png(path, T, half=0.5, even=False):
    """T: 곱하는 색(1 = 재질 색 그대로, 선형). 평균 밝기를 1로 맞춰 셰이더의 평균 나누기와 맞음"""
    if even: T = T / T.reshape(-1, 3).mean(0)      # 평균 색이 원본 재질 색과 같게 (살이 더 붉어지지 않게)
    L = (T @ np.array([.299, .587, .114])).mean(); S = np.clip(T / L * half, 0, 1); S = np.where(S <= .0031308, S * 12.92, 1.055 * S ** (1 / 2.4) - .055)
    H, W = S.shape[:2]; im = bpy.data.images.new(os.path.basename(path), W, H, alpha=False)
    im.pixels.foreach_set(np.concatenate([S, np.ones((H, W, 1))], -1).astype(np.float32).ravel())
    im.filepath_raw = path; im.file_format = 'PNG'; im.save(); return im
