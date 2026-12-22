# 디테일 지렁이 만들기.  blender -b --factory-startup --python worm.py -- <원본 fbx> <출력 폴더>
# 원본 FBX를 불러와 뼈대만 그대로 쓰고, 같은 이름(body · eye · head · tail)의 새 메시를 만들어 다른 파일로 저장함. 원본은 읽기만 함.
import bpy, sys, os, math, time, numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from core import *
SRC, OUT = sys.argv[sys.argv.index('--') + 1:][:2]
os.makedirs(OUT, exist_ok=True); T0 = time.time()
rng = np.random.default_rng(11)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
arm = next(o for o in bpy.data.objects if o.type == 'ARMATURE')
for o in [o for o in bpy.data.objects if o.type == 'MESH']: bpy.data.objects.remove(o)
for m in list(bpy.data.meshes): bpy.data.meshes.remove(m)

BONES = ['head'] + ['body' if i == 0 else f'body.{i:03d}' for i in range(16)] + ['tail']
def bones(y):
    """몸을 따라 이웃한 두 뼈를 섞어 마디가 부드럽게 휨 (원본은 마디마다 뼈 하나)"""
    y = np.asarray(y); q = (y - Y0) / SEG; k = np.floor(q).astype(int); t = q - k; out = []
    for a, s, yy in zip(k, t, y):
        if yy >= SPIKE: out.append([(SPIKES[int(yy - SPIKE)][0], 1.0)]); continue
        pair = ((a - 1, .5 - s), (a, .5 + s)) if s < .5 else ((a, 1.5 - s), (a + 1, s - .5)); w = {}
        for b, x in pair: b = BONES[int(np.clip(b + 1, 0, 17))]; w[b] = w.get(b, 0) + x
        out.append(list(w.items()))
    return out
def rigid(name): return lambda y: [[(SPIKES[int(a - SPIKE)][0] if a >= SPIKE else name, 1.0)] for a in y]
# 따로 움직이는 가시: 뼈 하나씩. 정점의 anchor에 SPIKE + 번호를 넣어 그 뼈에만 붙임. 이름은 body · tail로 시작하면 안 됨 (WormBoss.NextBone이 등뼈로 착각함)
SPIKE = 10000; SPIKES = []      # (뼈 이름, 부모 뼈, 밑동, 끝)
def spike(name, parent, base, tip): SPIKES.append((name, parent, base, tip)); return SPIKE + len(SPIKES) - 1
def spike_bones():
    bpy.context.view_layer.objects.active = arm; bpy.ops.object.mode_set(mode='EDIT'); E = arm.data.edit_bones
    for name, parent, base, tip in SPIKES:
        b = E.new(name); b.head = base; b.tail = base + (tip - base) * .6; b.parent = E[parent]; b.use_connect = False; b.use_deform = True
    bpy.ops.object.mode_set(mode='OBJECT')

def material(name):
    m = bpy.data.materials.new(name); return m
MAT = {n: material('WormD_' + n) for n in ('Flesh', 'Head', 'Tail', 'Horn', 'Eye', 'Pupil', 'Plate', 'Stone', 'Metal')}
FLESH, HORN, PLATE, STONE, METAL = 0, 1, 2, 3, 4

# ═════════ 몸통 마디 ═════════
BP = Profile([(.80, .93), (.90, 1.03), (1.08, 1.09), (1.32, 1.14), (1.6, 1.165), (1.9, 1.185), (2.12, 1.215), (2.32, 1.285), (2.48, 1.365),
              (2.6, 1.415), (2.69, 1.41), (2.75, 1.35), (2.765, 1.26), (2.74, 1.17), (2.68, 1.07)])
LIP = BP.find(2.76)            # 뒤쪽 테가 안으로 말리는 자리
CREASE = [1.19, 1.43, 1.69, 1.95, 2.2]
VAR = 4                        # 마디 모양 가짓수 (짝수 = 위아래 뿔, 홀수 = 양옆 뿔)
NU = 72
def horn_angles(k): return (.25, .75) if k % 2 == 0 else (0., .5)

class Body:
    def __init__(s, i):
        s.i = i; q = 100 * (i + 1)
        s.w = Noise(q, 1, 4, 1.5, 8); s.lump = Noise(q + 1, 2, 7, 7); s.fold = [Noise(q + 10 + j, 1, 5, .5, 8) for j in range(5)]
        s.pl = Noise(q + 2, 1, 9, 1, 12); s.big = Noise(q + 3, 1, 3, 2, 6); s.half = Noise(q + 4, 1, 3, .3, 6)
    def warp(s, u, w):
        return s.w(u, 0 * u) * .028 * sstep(.04, .2, w) * (1 - sstep(.62, .85, w))
    def __call__(s, u, w):
        y = BP.y(np.minimum(w, LIP)); out = w < LIP; d = np.zeros(np.broadcast(u, w).shape, np.float32)
        for j, c in enumerate(CREASE):
            m = np.clip(.72 + .55 * s.fold[j](u, 0 * u), .18, 1.15); e = np.abs(y - c)
            d -= m * .062 * np.exp(-(e / .055) ** 1.15)
        for j in range(4):       # 주름 사이의 도톰한 살
            x = np.clip((y - CREASE[j]) / (CREASE[j + 1] - CREASE[j]), 0, 1); d += .036 * np.sqrt(np.clip(1 - (2 * x - 1) ** 2, 0, 1)) * (1 + .5 * s.half(u, y))
        p = np.abs(np.sin(math.pi * 18 * u)); a = sstep(2.16, 2.46, y)             # 뒤쪽 테의 세로 주름
        d += a * (.05 * (p - .75)) * (1 + .5 * s.pl(u, y))
        d += .016 * np.cos(TAU * 6 * u + s.i) * sstep(1.2, 1.6, y) * (1 - a) + .02 * s.lump(u, y) * (1 - .6 * a) + .025 * s.big(u, y)
        return d * sstep(.02, .14, w) * np.where(w < LIP, 1, 1 - .5 * sstep(LIP, 1, w))
BODY = [Body(i) for i in range(VAR)]
BROWS = [rows_for(BP, b, b.warp, 27) for b in BODY]
def body_uv(i): return (i / VAR + .002, (i + 1) / VAR - .002)

def surf_body(i, u, y):
    """마디 겉면의 자리: (w, 반지름)"""
    b = BODY[i]; w = BP.find(y); u = np.array([u % 1.0]); W = np.array([w])
    yy, r, ny, nr = BP.at(W + b.warp(u, W)); return w, float(r[0] + nr[0] * b(u, W)[0])

def dirs(u):
    a = TAU * u; return np.array([math.cos(a), 0, math.sin(a)]), np.array([-math.sin(a), 0, math.cos(a)])
AX = np.array([0, 1., 0]); C0 = np.array([0, 0, CZ])

def horn(part, u, base, mid, tip, r0, sides, rings, mat=HORN, dy=0., lean=0., rng=rng, flat=1.0, col=None, anchor=True, chip=False, rigs=7, bone=None):
    """base/mid/tip = (y, r). 나이테 같은 고리가 있는 뿔"""
    R, S = dirs(u); pts = [C0 + R * r + AX * (y + dy) + S * s for (y, r), s in zip((base, mid, tip), (0, lean * .5, lean))]
    an = (spike(bone[0], bone[1], pts[0] + R * bone[2] if len(bone) > 2 else pts[0], pts[2]) if bone else pts[0][1] if anchor else None)
    t = np.linspace(0, 1, rings) ** .92; C = bez(pts, t); prof = r0 * (1 - t) ** .8 * (1 + .06 * np.sin(math.pi * t)) * mix(.62, 1, sstep(0, .14, t)) + .006
    if chip: prof = np.maximum(prof, r0 * .2); C = C[: rings - 2]; prof = prof[: rings - 2]
    ph = rng.uniform(0, TAU)
    ridge = lambda tt, a: 1 + .055 * (1 - tt) * (np.mod(tt * rigs, 1) - .5) + .035 * np.cos(3 * a + ph) * (1 - tt)
    c = rng.integers(0, 4) if col is None else col
    tube(part, C, S, prof * flat, prof, sides, mat, (c / 4 + .01, (c + 1) / 4 - .01, .01, .99), anchor=an, ridge=ridge)
    if chip:                     # 부러진 끝
        e = C[-1]; n = len(C); T = C[-1] - C[-2]; T /= np.linalg.norm(T); tube(part, np.array([e, e + T * .03, e + T * .035]), S, [prof[-1], prof[-1] * .55, .001], [prof[-1], prof[-1] * .5, .001], sides, mat, (c / 4 + .01, (c + 1) / 4 - .01, .5, .6), anchor=an)

def gum(part, c, axis, R, thick, uvbox, mat, sides=16, anchor=None, seed=0, folds=8, surf=None, sink=.5):
    """뿔 밑동을 감싼 살 고리 (방사형 주름). surf(X축 거리, Z축 거리) = 그 자리의 살 표면: 고리가 뜨지 않게 표면을 따라 앉음"""
    axis = axis / np.linalg.norm(axis); ref = np.array([0, 1., 0]) if abs(axis[1]) < .8 else np.array([1., 0, 0])
    X = ref - (ref @ axis) * axis; X /= np.linalg.norm(X); Z = np.cross(axis, X); r = np.random.default_rng(seed)
    a = TAU * np.arange(sides) / sides; w = 1 + .10 * np.cos(folds * a + r.uniform(0, 6)) + .07 * np.cos(2 * a + r.uniform(0, 6)); P = []
    for q, h in ((1.55, -sink), (1.40, .22), (1.22, .82), (1.02, 1.0), (.86, .72), (.76, -.1)):
        rr = R * (1 + (q - 1) * w); x, z = np.cos(a) * rr, np.sin(a) * rr; base = surf(x, z) if surf else c + x[:, None] * X + z[:, None] * Z
        P.append(base + axis * (thick * h * (.62 + .38 * w))[:, None])
    u0, u1, v0, v1 = uvbox; U = np.linspace(u0, u1, sides + 1); V = np.linspace(v0, v1, 6); VV, UU = np.meshgrid(V, U, indexing='ij')
    part.grid(np.array(P), np.stack([UU, VV], -1), mat, wrap=True, anchor=anchor)

def dome(part, c, n, r, h, uv, mat, anchor=None, sides=9):
    """사마귀 · 혹"""
    n = n / np.linalg.norm(n); X = np.cross(n, [0.3, 1, .2]); X /= np.linalg.norm(X); Z = np.cross(n, X); a = TAU * np.arange(sides) / sides; P = []
    for q, k in ((1.3, -.2), (1.0, .25), (.78, .62), (.45, .9), (.01, 1.0)): P.append(c + r * q * (np.cos(a)[:, None] * X + np.sin(a)[:, None] * Z) + n * h * k)
    U = np.linspace(uv[0] - .008, uv[0] + .008, sides + 1); V = np.linspace(uv[1] - .008, uv[1] + .008, 5); VV, UU = np.meshgrid(V, U, indexing='ij')
    part.grid(np.array(P), np.stack([UU, VV], -1), mat, wrap=True, anchor=anchor)

body = Part(); ORDER = [0, 1, 2, 3, 2, 1, 0, 3, 2, 3, 0, 1, 2, 1, 0]
for k in range(15):
    i = ORDER[k]; dy = SEG * k; b = BODY[i]; uvb = body_uv(i)
    lathe(body, BP, b, b.warp, NU, BROWS[i], FLESH, uvb, dy=dy)
    V = lambda w: mix(uvb[0], uvb[1], w)
    for h, u in enumerate(horn_angles(i)):
        w, r = surf_body(i, u, 1.70); big = 1 + rng.uniform(-.1, .07)
        horn(body, u, (1.80, r - .22), (1.74, r + .52 * big), (1.80 - 1.33 * big, r + 1.03 * big), .335, 12, 13, dy=dy, lean=rng.uniform(-.1, .1), rigs=8, bone=(f'spike.{k * 2 + h:02d}', BONES[k + 1], .18))
        R, S = dirs(u); ax = R + AX * -.12
        def skin(x, z, u=u, S=S):       # x = 몸 길이 방향, z = 둘레 방향
            yy = np.clip(1.775 + x, 1.0, 2.6); uu = u + np.asarray(z) * float(np.sign(np.cross(ax, AX) @ S)) / (TAU * r); ww = np.interp(yy, BP.c[:, 0][:int(LIP * 1599)], BP.t[:int(LIP * 1599)])
            y0, rr, ny, nr = BP.at(ww + b.warp(uu, ww)); d = b(uu, ww); return xyz(uu, y0 + ny * d + dy, rr + nr * d - .012)
        gum(body, C0, ax, .345, .125, (u - .11, u + .11, V(BP.find(2.3)), V(BP.find(2.62))), FLESH, sides=20, anchor=1.775 + dy, seed=k * 2 + h, folds=9, surf=skin)
    # 뒤쪽 테를 따라 난 작은 가시: 등과 옆구리에만
    r2 = np.random.default_rng(500 + k); side = np.linspace(-.03, .53, 8) + r2.uniform(-.016, .016, 8)
    for n, u in enumerate(side):
        if min(abs((u - a + .5) % 1 - .5) for a in horn_angles(i)) < .035 or r2.random() < .2: continue
        L = r2.uniform(.24, .4) * (1.15 if .12 < u < .38 else .85); w, r = surf_body(i, u, 2.57)
        horn(body, u, (2.60, r - .09), (2.56, r + L * .55), (2.36, r + L), .095, 7, 6, dy=dy, lean=r2.uniform(-.05, .05), rng=r2, rigs=3)
    for n in range(9):           # 사마귀
        u = r2.uniform(-.08, .58); y = r2.choice([1.31, 1.56, 1.82, 2.07]) + r2.uniform(-.05, .05)
        if min(abs((u - a + .5) % 1 - .5) for a in horn_angles(i)) < .075 and y > 1.35: continue
        w, r = surf_body(i, u, y); R, S = dirs(u); q = r2.uniform(.055, .12)
        dome(body, C0 + R * (r - .01) + AX * (y + dy), R, q, q * .62, (u % 1, V(w)), FLESH, anchor=y + dy)

# ═════════ 머리 ═════════
HP = Profile([(1.04, .66), (1.02, .86), (.95, 1.08), (.80, 1.28), (.58, 1.44), (.28, 1.56), (-.05, 1.625), (-.38, 1.65), (-.62, 1.64), (-.80, 1.585), (-.90, 1.49), (-.905, 1.39),
              (-.83, 1.31), (-.66, 1.215), (-.40, 1.10), (-.12, 1.0), (.12, .94), (.32, .87), (.5, .76)], side=-1)
RIM = HP.find(-.90, False); HN = 96
HC = [.86, .66, .44, .20]       # 바깥쪽 주름 (뒤 → 앞)
TC = [-.70, -.50, -.30, -.10]   # 목구멍 주름
class Head:
    def __init__(s): s.w = Noise(900, 1, 4, 1.2, 8); s.f = [Noise(910 + j, 1, 5, .5, 8) for j in range(9)]; s.lump = Noise(930, 2, 8, 6); s.pl = Noise(931, 2, 9, 2, 12)
    def warp(s, u, w): return .016 * s.w(u, 0 * u) * sstep(.05, .15, w) * (1 - sstep(.30, .42, w))
    def lobe(s, u): return np.cos(TAU * 8 * u)
    def gap(s, u, y): q = 8 * u - .5; return np.abs(q - np.round(q)) / 8 * TAU * 1.6     # 살덩이 사이 골까지 거리 (m)
    def shift(s, u, w): return -.085 * s.lobe(u) * np.exp(-((w - RIM) / .09) ** 2)
    def __call__(s, u, w):
        y = HP.y(w); o = w < RIM; d = np.zeros(np.broadcast(u, w).shape, np.float32)
        for j, c in enumerate(HC): d -= o * np.clip(.75 + .5 * s.f[j](u, 0 * u), .2, 1.1) * .07 * np.exp(-(np.abs(y - c) / .055) ** 1.15)
        for j in range(3): x = np.clip((HC[j] - y) / (HC[j] - HC[j + 1]), 0, 1); d += o * .045 * np.sqrt(np.clip(1 - (2 * x - 1) ** 2, 0, 1))
        front = np.where(o, 1 - sstep(-.05, .3, y), 1 - sstep(-.55, -.2, y)); g = s.gap(u, y)
        d += front * (.05 * np.sqrt(np.clip(1 - (g / .63 - 1) ** 2, 0, 1)) - .085 * np.exp(-(g / .06) ** 1.2))   # 입술이 여덟 덩이로 갈라짐
        rim = np.exp(-((w - RIM) / .085) ** 2); d += rim * .035 * (np.abs(np.sin(math.pi * 24 * u)) - .7) * (1 + .5 * s.pl(u, y))
        for j, c in enumerate(TC): d -= (~o) * np.clip(.8 + .4 * s.f[4 + j](u, 0 * u), .3, 1.1) * .06 * np.exp(-(np.abs(y - c) / .05) ** 1.2)
        d += (~o) * (1 - rim) * .022 * (np.abs(np.sin(math.pi * 16 * u)) - .6)
        return (d + .02 * s.lump(u, y)) * sstep(.02, .1, w) * (1 - sstep(.92, 1, w))
hd = Head(); head = Part(); HROW = rows_for(HP, hd, hd.warp, 46)
lathe(head, HP, hd, hd.warp, HN, HROW, 0, (.002, .998), side=-1, shift=hd.shift)
def surf_head(u, y, inner=False):
    w = HP.find(y, not inner); U = np.array([u % 1.]); W = np.array([w]); yy, r, ny, nr = HP.at(W + hd.warp(U, W)); d = hd(U, W)
    return w, float(r[0] + nr[0] * d[0]), float(yy[0] + ny[0] * d[0])
LIPV = (HP.find(-.80), HP.find(-.80, False))
for n in range(8):               # 바깥 이빨 8개 (자리는 원본과 같음)
    u = n / 8; r0 = np.random.default_rng(600 + n); z = 1 + r0.uniform(-.08, .1)
    horn(head, u, (-.68, 1.445), (-1.12, 1.63), (-1.10 - .56 * z, 1.27), .235, 11, 11, dy=0, rng=r0, anchor=False, lean=r0.uniform(-.05, .05), rigs=6, bone=(f'tooth.{n:02d}', 'head'))
    R, S = dirs(u); gum(head, C0 + R * 1.45 + AX * -.955, -AX + R * .25, .215, .085, (u - .06, u + .06, LIPV[0], LIPV[1]), 0, sides=18, seed=n, folds=8, sink=1.6)
    # 살덩이 사이에서 뒤로 누운 뿔: 원본의 밋밋한 통 옆면을 채움
    v = u + 1 / 16; w, r, _ = surf_head(v, .36); L = (.62 if n in (1, 2) else .5) * z if 0 < v < .5 else .36
    if v < .55 or v > .95: horn(head, v, (.30, r - .1), (.36, r + L * .6), (.36 + L * .95, r + L * .8), .15, 9, 9, rng=r0, anchor=False, rigs=5, bone=(f'spike.{40 + n:02d}', 'head', .1)); R, S = dirs(v); gum(head, C0 + R * (r + .0) + AX * .32, R, .155, .06, (v - .05, v + .05, LIPV[0], LIPV[1]), 0, sides=14, seed=20 + n, folds=7, sink=1.3)
for n in range(4):               # 눈을 붙잡은 안쪽 송곳니 4개
    u = n / 4 + .125; r0 = np.random.default_rng(650 + n)
    horn(head, u, (-.08, 1.09), (-.42, 1.02), (-.75, .34 + r0.uniform(-.02, .03)), .185, 10, 11, rng=r0, anchor=False, rigs=6)
    R, S = dirs(u); gum(head, C0 + R * .985 + AX * -.17, -R - AX * .55, .18, .08, (u - .06, u + .06, LIPV[0], LIPV[1]), 0, sides=16, seed=40 + n, folds=7, sink=1.4)
for row, (y, cnt, L, br) in enumerate(((-.60, 24, .21, .062), (-.40, 24, .17, .05), (-.20, 20, .13, .042))):   # 목구멍으로 줄지어 난 잔이빨
    for n in range(cnt):
        u = (n + .5 * (row % 2) + .25) / cnt; r0 = np.random.default_rng(700 + row * 50 + n)
        if row and min(abs((u - .125 - q / 4 + .5) % 1 - .5) for q in range(4)) < .04: continue
        w, r, yy = surf_head(u, y, True); z = L * r0.uniform(.75, 1.15)
        horn(head, u, (y + .02, r + .03), (y - z * .35, r - z * .45), (y - z * .75, r - z * .95), br, 6, 5, rng=r0, anchor=False, rigs=2)
# 눈을 조이는 살 테
RP = Profile([(.36, .97), (.20, .985), (.07, .955), (.02, .88), (.07, .81), (.18, .80), (.28, .84)], side=-1)
ring = lambda u, w: .03 * (np.abs(np.sin(math.pi * 20 * u)) - .6) * np.sin(math.pi * w)
lathe(head, RP, ring, lambda u, w: 0 * u, 80, np.linspace(0, 1, 9), 0, LIPV, side=-1)
r2 = np.random.default_rng(77)
for n in range(26):              # 머리 뒤쪽 사마귀
    u = r2.uniform(0, 1); y = r2.choice([.76, .55, .32, .08]) + r2.uniform(-.05, .05); w, r, _ = surf_head(u, y); R, S = dirs(u); q = r2.uniform(.05, .115)
    if min(abs((u - 1 / 16 - m / 8 + .5) % 1 - .5) for m in range(8)) < .025 and y < .5: continue
    dome(head, C0 + R * (r - .01) + AX * y, R + AX * .3 * (y > .4), q, q * .62, (u, w), 0)

# ═════════ 꼬리 ═════════
TP = Profile([(26.20, 1.22), (26.32, 1.40), (26.55, 1.56), (26.85, 1.67), (27.15, 1.74), (27.45, 1.83), (27.75, 1.95), (28.0, 2.06), (28.15, 2.1), (28.25, 2.05), (28.29, 1.93),
              (28.24, 1.76), (28.18, 1.5), (28.2, 1.2), (28.27, .92), (28.4, .66), (28.6, .45)])
TL = TP.find(28.27); TCR = [26.72, 27.0, 27.3, 27.6]
class Tail:
    def __init__(s): s.w = Noise(800, 1, 4, 1.2, 8); s.f = [Noise(810 + j, 1, 5, .5, 8) for j in range(4)]; s.lump = Noise(820, 2, 8, 5); s.pl = Noise(821, 1, 9, 2, 12)
    def warp(s, u, w): return .018 * s.w(u, 0 * u) * sstep(.05, .2, w) * (1 - sstep(.4, .52, w))
    def __call__(s, u, w):
        y = TP.y(np.minimum(w, TL)); o = w < TL; d = np.zeros(np.broadcast(u, w).shape, np.float32)
        for j, c in enumerate(TCR): d -= o * np.clip(.75 + .5 * s.f[j](u, 0 * u), .2, 1.1) * .075 * np.exp(-(np.abs(y - c) / .06) ** 1.15)
        for j in range(3): x = np.clip((y - TCR[j]) / (TCR[j + 1] - TCR[j]), 0, 1); d += .045 * np.sqrt(np.clip(1 - (2 * x - 1) ** 2, 0, 1))
        d += sstep(27.55, 28.0, y) * .06 * (np.abs(np.sin(math.pi * 22 * u)) - .72) * (1 + .4 * s.pl(u, y)) * (1 - .5 * sstep(.75, 1, w))
        return (d + .024 * s.lump(u, y)) * sstep(.02, .1, w) * (1 - sstep(.93, 1, w))
tl = Tail(); tail = Part(); lathe(tail, TP, tl, tl.warp, 88, rows_for(TP, tl, tl.warp, 34), 0, (.002, .998))
# 꼬리 칼날: 겉모양은 원본과 비슷하게, 두꺼운 등줄기와 물결 진 날
t = np.linspace(0, 1, 26); C = bez([(0, 27.7, CZ - .05), (0, 28.8, CZ - .45), (0, 30.0, CZ + .25), (0, 30.42, CZ + 1.78)], t)
hgt = 1.0 * (1 - t) ** .62 * (1 + .10 * np.sin(t * 6)) + .01; wid = .30 * (1 - t) ** .7 + .008
serr = lambda tt, a: 1 + .09 * np.clip(-np.sin(a), 0, 1) ** 4 * (np.mod(tt * 9, 1) - .5) * (1 - tt) + .03 * (np.mod(tt * 13, 1) - .5) * (1 - tt)
tube(tail, C, np.array([1., 0, 0]), wid, hgt, 18, 1, (.01, .24, .01, .99), lens=1.5, ridge=serr)
for s in (-1, 1):                # 칼날 양옆의 작은 갈고리
    c = bez([(s * .25, 28.2, CZ - .1), (s * .75, 28.65, CZ - .15), (s * .85, 29.35, CZ + .2)], np.linspace(0, 1, 10)); q = .17 * (1 - np.linspace(0, 1, 10)) ** .8 + .006
    tube(tail, c, np.array([0, 0, 1.]), q, q, 9, 1, (.26, .49, .01, .99), ridge=lambda tt, a: 1 + .06 * (np.mod(tt * 6, 1) - .5))
for n in range(12):              # 꼬리 테의 가시
    u = (n + .5) / 12; r0 = np.random.default_rng(850 + n); L = r0.uniform(.34, .55)
    horn(tail, u, (28.02, 1.92), (28.12, 2.02 + L * .5), (28.12 + L, 2.0 + L * .75), .13, 8, 7, rng=r0, anchor=False, rigs=4)

# ═════════ 눈 ═════════
EP = Profile([(-.165, .001), (-.16, .10), (-.145, .20), (-.12, .30), (-.08, .42), (-.03, .53), (.03, .61), (.12, .71), (.27, .81), (.44, .88), (.62, .92), (.75, .905), (.85, .76), (.888, .35), (.888, .001)], side=-1)
eye = Part(); EN = 96
def pupil(u):
    a = TAU * u
    return .335 * (1 + .022 * np.cos(11 * a + 1) + .020 * np.cos(17 * a))
def eye_grid(r, mat):            # r: 줄×칸 반지름 (앞면)
    P = []
    w = np.interp(r, EP.c[:900, 1], EP.t[:900]); y, rr, ny, nr = EP.at(w); u = np.broadcast_to(np.arange(EN) / EN, r.shape); P = xyz(u, y, rr)
    ue = np.arange(EN + 1) / EN; Re = np.concatenate([r, r[:, :1]], 1); UV = np.stack([.5 + Re * np.cos(TAU * ue) / 1.9, .5 + Re * np.sin(TAU * ue) / 1.9], -1); eye.grid(P, UV, mat, wrap=True, flip=True)
u = np.arange(EN) / EN; pr = pupil(u)
eye_grid(np.linspace(.002, 1, 6)[:, None] * pr[None], 1); q = np.linspace(0, 1, 12)[:, None]; eye_grid(mix(pr[None], .80, q), 0)
w = np.linspace(float(np.interp(.80, EP.c[:900, 1], EP.t[:900])), 1, 12); y, r, _, _ = EP.at(w); P = xyz(np.broadcast_to(u, (12, EN)), np.repeat(y[:, None], EN, 1), np.repeat(r[:, None], EN, 1))
ue = np.arange(EN + 1) / EN; q = np.linspace(.80, .94, 12)[:, None]; eye.grid(P, np.stack([.5 + q * np.cos(TAU * ue) / 1.9, .5 + q * np.sin(TAU * ue) / 1.9], -1), 0, wrap=True, flip=True)
print('MESH %.1fs' % (time.time() - T0))

spike_bones(); print('SPIKES', len(SPIKES))
obs = [body.build('body', [MAT[n] for n in ('Flesh', 'Horn', 'Plate', 'Stone', 'Metal')], arm, bones),
       eye.build('eye', [MAT['Eye'], MAT['Pupil']], arm, rigid('eye')),
       head.build('head', [MAT[n] for n in ('Head', 'Horn', 'Plate', 'Stone', 'Metal')], arm, rigid('head')),
       tail.build('tail', [MAT[n] for n in ('Tail', 'Horn', 'Plate', 'Stone', 'Metal')], arm, bones)]
for o in obs:                    # 안 쓰는 재질 칸은 뺌
    used = {p.material_index for p in o.data.polygons}
    for i in reversed(range(len(o.data.materials))):
        if i not in used: o.data.materials.pop(index=i)
    print('OBJ', o.name, 'verts', len(o.data.vertices), 'tris', len(o.data.polygons), [m.name for m in o.data.materials])
print('BUILT %.1fs' % (time.time() - T0))
exec(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'paint.py'), encoding='utf-8').read())
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, 'WormBossDetail.fbx'), use_selection=False, object_types={'ARMATURE', 'MESH'}, use_mesh_modifiers=False,
    mesh_smooth_type='OFF', add_leaf_bones=False, bake_anim=False, path_mode='STRIP', embed_textures=False)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, 'worm_detail.blend'))
print('DONE %.1fs' % (time.time() - T0))
