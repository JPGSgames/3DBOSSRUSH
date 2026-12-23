# C가 열린 문으로 걸어 들어와, 닫힌 문을 돌아보고, 총을 들어 총 컷신으로 이어지는 클립 만들기 (Blender 5.3, 배경 실행). 설명: docs/CHARACTER_C.md "문으로 들어오는 컷신 클립"
#   blender -b --factory-startup --python Tools/Blender/build_gate_walk.py -- <out_dir> sheet [step=4] [range=0-99] [view=side,front]   프레임별 그림
#   blender -b --factory-startup --python Tools/Blender/build_gate_walk.py -- <out_dir> check                                          수치 검사
#   blender -b --factory-startup --python Tools/Blender/build_gate_walk.py -- Assets/Resources/Cutscenes export                        게임에 넣을 클립 FBX 두 개
#     GateWalk.fbx      걸어 나와 멈출 때까지. 플레이어와 같은 모델(C.fbx)의 클립
#     GunIntroLead.fbx  돌아보고 총을 들 때까지. 총 컷신 모델(GunIntro.fbx)의 클립이고, 마지막 프레임이 GunIntro의 첫 프레임과 똑같음
#       총 컷신은 모델을 좌우로 뒤집어 보여 주므로, 같은 동작을 좌우로 뒤집어 옮김
# 걸음은 손으로 흔들지 않고 계산함: 발 디딜 자리와 때만 적으면 (gate_takes.py)
#   1) 발: 뒤꿈치 → 발바닥 → 앞꿈치로 구르는 지점이 땅에 붙어 있음
#   2) 골반: 그 발들 위로 넘어지지 않고 가는 몸무게 중심의 길 (선형 도립진자를 처음부터 끝까지 한 번에 품)
#   3) 가슴 · 머리 · 팔: 골반에 매달린 용수철과 진자라 늦게 따라오고, 멈추면 앞으로 쏠렸다 돌아옴
# 캐릭터는 -Y를 보고 -Y로 걸어감. 앞으로 간 거리 s = -y. 단위는 모델 단위(게임에서 x1.4754), 60 fps.
import os, sys, math
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__))
_f = os.path.join(HERE, "build_ride.py"); __file__ = _f
exec(compile(open(_f, encoding="utf-8").read().split("\nfor part in (")[0].replace("0.035 * (a + b)", "SOFT * (a + b)"), _f, "exec"))
SOFT = 0.008     # 다리가 다 펴지기 직전에 멈추는 구간. 걷기는 거의 편 다리로 디디므로 등반보다 짧게

FPS, SUB = 60, 4
DT = 1.0 / (FPS * SUB)
SOLE = -0.019                                   # 부츠 바닥 높이
ANKLE = Vector((0.071, 0.041, 0.064))           # 바인드 자세의 왼발목
HEEL = (0.022, ANKLE.z - SOLE)                  # 발목에서 뒤꿈치 끝까지 (뒤로, 아래로)
BALL = (-0.084, ANKLE.z - 0.010)                # 발목에서 발가락 관절까지. 뒤꿈치가 들릴 때 코는 바닥에 붙어 있고 발이 이 관절을 축으로 돎
TIP = (0.046, 0.010 - SOLE)                     # 발가락 관절에서 부츠 코끝까지 (앞으로, 아래로)
HIP = B["tight.L"].head_local - B["hips"].head_local      # 골반 뼈에서 왼 고관절까지
LEG = (B["leg.L"].head_local - B["tight.L"].head_local).length + (B["foot.L"].head_local - B["leg.L"].head_local).length
GRAV = 9.81 / GAME
TOE_MAX = 38.0                                  # 부츠 코가 꺾이는 한계 (도)

def smooth(x): x = min(1.0, max(0.0, x)); return x * x * (3 - 2 * x)
def smoother(x): x = min(1.0, max(0.0, x)); return x * x * x * (x * (6 * x - 15) + 10)
def skew(x, k=0.42):
    """빨리 출발해 천천히 도착하는 고개 돌림. k = 가장 빠른 때(0~1)"""
    x = min(1.0, max(0.0, x)); return smoother(x ** (math.log(0.5) / math.log(k)))

# ───────────────────────── 걸음 표 ─────────────────────────
class Step:
    """발 하나를 디딤. t = 닿는 때(초), s = 앞으로 간 자리, x = 옆(+왼쪽), yaw = 발끝이 바깥으로 도는 각도, heel = 닿을 때 발끝이 들린 각도"""
    def __init__(self, side, t, s, x, yaw=5.0, heel=17.0, push=50.0, toe=0.0):
        self.side, self.t, self.s, self.x, self.yaw, self.heel, self.push = side, t, s, x, yaw, heel, push
        self.toe = toe         # 뒤꿈치를 든 채 앞꿈치로만 디디고 쉬는 각도 (힘을 뺀 다리)
        self.off = None        # 뗄 때 (다음 발이 닿은 뒤)
        self.flat = 0.085      # 뒤꿈치가 닿고 발바닥이 다 붙을 때까지
        self.rise = 0.60       # 디딘 시간의 이 비율부터 뒤꿈치가 들림

def rot2(b, z, p):
    """뒤 b, 위 z를 발끝이 p도 들리게 돌림"""
    a = math.radians(p); return b * math.cos(a) + z * math.sin(a), -b * math.sin(a) + z * math.cos(a)

def on_toe(st, p):
    b, z = rot2(-BALL[0], BALL[1], -p); return st.s - BALL[0] - b, TIP[1] + z, -p, p
def stance(st, t):
    """디딘 발: (발목의 s, 땅에서 발목 높이, 발 각도, 코 각도). 각도는 발끝이 들리면 +"""
    tau = t - st.t
    if st.toe: return on_toe(st, st.toe * (1 + 0.7 * math.exp(-tau / 0.13) * math.cos(tau * 9)))      # 앞꿈치로 닿아 뒤꿈치가 살짝 내려앉음
    if tau < st.flat:
        k = 1 - tau / st.flat; p = st.heel * (k ** 1.6)
        hb, hz = rot2(-HEEL[0], HEEL[1], p)      # 뒤꿈치 끝에서 본 발목 (뒤로, 위로)
        return st.s - HEEL[0] - hb, hz, p, 0.0
    if st.off is None: return st.s, HEEL[1], 0.0, 0.0
    dur = st.off - st.t; a = (tau / dur - st.rise) / (1 - st.rise)
    if a <= 0: return st.s, HEEL[1], 0.0, 0.0
    p = -st.push * (min(a, 1.0) ** 1.75)
    # 발가락 관절을 축으로 돌다가, 부츠 코가 다 꺾이면 코끝을 축으로 같이 넘어감
    over = max(0.0, -p - TOE_MAX); r = math.radians(over)
    js = st.s - BALL[0] + TIP[0] - (TIP[0] * math.cos(r) - TIP[1] * math.sin(r)); jz = TIP[0] * math.sin(r) + TIP[1] * math.cos(r)
    b, z = rot2(-BALL[0], BALL[1], p)
    return js - b, jz + z, p, min(-p, TOE_MAX)

def hermite(a, va, b, vb, h, x):
    return (2*x**3-3*x*x+1)*a + (x**3-2*x*x+x)*h*va + (-2*x**3+3*x*x)*b + (x**3-x*x)*h*vb

class Feet:
    def __init__(self, steps):
        self.of = {"L": [s for s in steps if s.side == "L"], "R": [s for s in steps if s.side == "R"]}
    def at(self, side, t):
        """(s, 땅에서 발목 높이, x, 발 각도, 코 각도, yaw, 떠 있는 정도: 0이면 디딤, 1에 가까우면 곧 닿음)"""
        ss = self.of[side]; i = 0
        while i < len(ss) - 1 and t >= ss[i + 1].t: i += 1
        st = ss[i]
        if t < st.t or st.off is None or t <= st.off:
            a = stance(st, max(t, st.t)); return a[0], a[1], st.x, a[2], a[3], st.yaw, 0.0
        nx = ss[i + 1]; h = nx.t - st.off; u = (t - st.off) / h; e = 1e-3
        a0, a1, b0, b1 = stance(st, st.off - e), stance(st, st.off), stance(nx, nx.t), stance(nx, nx.t + e)
        v0, w0 = (a1[0] - a0[0]) / e, (a1[1] - a0[1]) / e
        far = min(1.0, (nx.s - st.s) / 0.8)      # 짧은 걸음은 발을 덜 듦
        v1 = 0.10 * (nx.s - st.s) / h
        s = hermite(a1[0], v0, b0[0], v1, h, u)
        # 높이: 떼고 나서 조금 더 끌려 올라갔다가, 무릎이 펴지는 동안 바닥 가까이 낮게 지나감
        low = HEEL[1] + 0.012 * far; far = max(far, 0.45 if nx.toe else 0.0)
        z = pchip([0.0, 0.20, 0.38, 0.62, 0.84, 1.0], [a1[1], a1[1] + 0.034 * far, a1[1] + 0.022 * far, max(low + 0.010 * far, b0[1] + 0.016), max(low + 0.002, b0[1] + 0.012), b0[1]], u)
        # 발 각도: 뗀 뒤 잠깐 더 젖혀졌다가, 무릎이 지나갈 때 수평, 닿기 전에 발끝을 듦
        P0, P1 = a1[2], b0[2]
        ks = [0.0, 0.10, 0.34, 0.58, 0.80, 1.0]; vs = [P0, P0 * 1.10, P0 * 0.56, P0 * 0.06, P1 * 0.72 + 1.5, P1]
        p = pchip(ks, vs, u)
        x = st.x + (nx.x - st.x) * smooth(u) + (0.010 if side == "L" else -0.010) * math.sin(math.pi * u) * far   # 디딘 다리를 살짝 비켜 지나감
        return s, z, x, p, a1[3] * (1 - smooth(u / 0.35)) + b0[3] * smooth((u - 0.5) / 0.4), st.yaw + (nx.yaw - st.yaw) * smooth(u), max(u, 1e-3)

# ───────────────────────── 몸무게 중심 ─────────────────────────
def com_path(ref, h):
    """c - (h/g) c'' = p : 디딘 자리 p를 따라 넘어지지 않고 가는 몸무게 중심 (앞뒤를 다 보고 품)"""
    n = len(ref); k = h / GRAV / DT ** 2
    a = np.full(n, -k); b = np.full(n, 1 + 2 * k); c = np.full(n, -k); d = np.array(ref, float)
    b[0] = b[-1] = 1; c[0] = a[-1] = 0
    for i in range(1, n):
        m = a[i] / b[i - 1]; b[i] -= m * c[i - 1]; d[i] -= m * d[i - 1]
    x = np.zeros(n); x[-1] = d[-1] / b[-1]
    for i in range(n - 2, -1, -1): x[i] = (d[i] - c[i] * x[i + 1]) / b[i]
    return x
def blur(v, sec):
    r = max(1, int(3 * sec / DT)); k = np.exp(-0.5 * (np.arange(-r, r + 1) * DT / sec) ** 2); k /= k.sum()
    return np.convolve(np.pad(np.asarray(v, float), r, mode="edge"), k, mode="valid")
def lag(v, hz, zeta, start=None):
    """용수철에 매달려 따라옴"""
    w = 2 * math.pi * hz; x = v[0] if start is None else start; u = 0.0; out = []
    for t in v:
        u += (w * w * (t - x) - 2 * zeta * w * u) * DT; x += u * DT; out.append(x)
    return np.array(out)
def spring(force, hz, zeta):
    """0으로 돌아가려는 용수철에 힘(가속)을 줌"""
    w = 2 * math.pi * hz; x = u = 0.0; out = []
    for f in force:
        u += (f - w * w * x - 2 * zeta * w * u) * DT; x += u * DT; out.append(x)
    return np.array(out)

# ───────────────────────── 총 컷신의 첫 자세 ─────────────────────────
GUN_FBX = os.path.join(HERE, "..", "..", "Assets", "Resources", "Cutscenes", "GunIntro.fbx")
BODY = ("hips", "spine", "neck", "head", "shoulder", "upper_arm", "fore_arm", "hand", "tight", "leg", "foot", "toe", "palm", "thumb", "f_index", "f_middle", "f_ring", "f_pinky", "eye")
MIR = Matrix.Diagonal((-1, 1, 1))
def is_body(n): return n.split(".")[0] in BODY and not n.endswith("_end")
def is_skirt(n): return n.startswith("skirt") and GUN["parent"][n] is None      # 총 컷신 모델의 치마는 골반에 붙어 있지 않아 따로 따라가게 함
def swap(n): return n.replace(".L", ".#").replace(".R", ".L").replace(".#", ".R")
def load_gun():
    """총 컷신 모델의 뼈대와 첫 프레임의 자세. 돌림은 바인드 자세에서 얼마나 돌았는지(D)로, 좌우를 뒤집어 C의 것과 바로 견줄 수 있게 함"""
    had = set(bpy.data.objects); bpy.ops.import_scene.fbx(filepath=GUN_FBX); sc.render.fps = FPS
    new = [o for o in bpy.data.objects if o not in had]; g = {}
    g["body"] = next(o for o in new if o.type == "ARMATURE" and "hips" in o.data.bones); g["gun"] = next(o for o in new if o.type == "ARMATURE" and "COG" in o.data.bones)
    sc.frame_set(2); upd(); b, W = g["body"], g["body"].matrix_world.copy()
    g["order"] = [x.name for x in b.data.bones]; g["order"].sort(key=lambda n: (len(b.data.bones[n].parent_recursive), n != "hips"))
    g["parent"] = {x.name: x.parent.name if x.parent else None for x in b.data.bones}
    g["rel"] = {x.name: (x.parent.matrix_local.inverted() @ x.matrix_local) if x.parent else x.matrix_local.copy() for x in b.data.bones}
    g["rest"] = {x.name: x.matrix_local.to_3x3().normalized() for x in b.data.bones}
    g["basis"] = {x.name: x.matrix_basis.copy() for x in b.pose.bones}; g["pose"] = {x.name: x.matrix.copy() for x in b.pose.bones}; g["W"] = W
    g["D"] = {swap(n): (MIR @ (g["pose"][n].to_3x3().normalized() @ g["rest"][n].transposed()) @ MIR).to_quaternion() for n in g["order"] if is_body(n)}
    k = g["size"] = B["hips"].head_local.z / b.data.bones["hips"].head_local.z      # 총 컷신 모델은 C.fbx보다 큼 (1.8 : 1.22). C의 크기로 맞춰 견줌
    print("SIZE %.5f = 1 / %.5f" % (k, 1 / k), "rest bone gap %.4f" % max((MIR @ b.data.bones[n].head_local * k - B[swap(n)].head_local).length for n in g["order"] if is_body(n) and swap(n) in B))
    g["at"] = {swap(n): MIR @ g["pose"][n].translation * k for n in g["order"] if is_body(n)}
    cog = g["gun"].pose.bones["COG"]; g["obj"] = g["gun"].matrix_world.copy(); g["grip"] = (W @ g["pose"]["hand.L"]).inverted() @ (g["obj"] @ cog.matrix)
    for o in new:
        if o.type != "ARMATURE": bpy.data.objects.remove(o)
    for o in (g["body"], g["gun"]): o.animation_data_clear()
    b.matrix_world = W; g["gun"].matrix_world = g["obj"]
    return g
GUN = load_gun()
def left_foot(a):
    """총 컷신의 오른발이 지금 디딘 오른발(a)과 같은 자리에 오도록 맞추고(K), 그때 왼발이 있을 자리"""
    toe = Vector((a.x, -a.s, 0)) + Q(Z, -a.yaw) @ (MIR @ (B["toe.L"].head_local - B["foot.L"].head_local))
    k = toe - GUN["at"]["toe.R"]; GUN["K"] = Vector((k.x, k.y, 0)); at = GUN["at"]["foot.L"] + GUN["K"]
    return -at.y, at.x, math.degrees(GUN["D"]["foot.L"].to_euler().z)

for _p in ("gate_takes.py",):
    exec(compile(open(os.path.join(HERE, _p), encoding="utf-8").read(), _p, "exec"))

# ───────────────────────── 한 테이크 계산 ─────────────────────────
def solve(tk):
    PRE = tk.steps[0].t                                          # 앞의 걸음까지 넣고 풀어 처음부터 이미 걷고 있게
    T = np.arange(PRE, tk.length + 0.8, DT); n = len(T); feet = Feet(tk.steps)
    order = sorted(tk.steps, key=lambda s: s.t)
    for a, b in zip(order, order[1:]):
        if a.off is None and a is not order[-1] and any(s.side == a.side and s.t > a.t for s in order): a.off = b.t + b.double
    # 디딘 자리: 한 발일 때는 뒤꿈치에서 앞꿈치로, 두 발일 때는 뒷발 앞꿈치에서 앞발 뒤꿈치로
    ps, px, wl = np.zeros(n), np.zeros(n), np.zeros(n)
    for i, t in enumerate(T):
        k = max(0, max([j for j, s in enumerate(order) if s.t <= t] or [0])); st = order[k]; prev = order[k - 1] if k else None
        # 이 발에 실린 채 다음 발이 닿을 때까지
        nxt = order[k + 1] if k + 1 < len(order) else None
        start = st.t + (st.double if prev else 0); end = nxt.t if nxt else start + 0.5
        roll = min(1.0, max(0.0, (t - start) / max(1e-3, end - start)))
        here = (st.s - 0.012 + (0.080 if nxt else 0.030) * roll, st.x)
        me = 1.0 if st.side == "L" else 0.0
        if prev and t < start and prev.off is not None:
            a = smooth((t - st.t) / st.double); was = (prev.s + 0.068, prev.x)
            here = tuple(p + (q - p) * a for p, q in zip(was, here)); me = me * a + (1 - me) * (1 - a) if prev.side != st.side else me
            me = a if st.side == "L" else 1 - a
        ps[i], px[i], wl[i] = here[0], here[1], me
    # 멈춘 뒤: 몸무게를 한쪽 다리에 더 싣고 섬
    for t0, dur, side, share in tk.rests:
        lst = {s.side: s for s in order if s.t <= t0 + dur}
        tgt = share if side == "L" else 1 - share
        e = np.array([smoother((t - t0) / dur) for t in T])
        S = lst["L"].s * tgt + lst["R"].s * (1 - tgt) + 0.028; Xx = lst["L"].x * tgt + lst["R"].x * (1 - tgt)
        ps, px, wl = ps + (S - ps) * e, px + (Xx - px) * e, wl + (tgt - wl) * e
    ps, px = blur(ps, 0.02), blur(px, 0.02)
    drift = lambda a, f1, f2, ph: a * np.array([math.sin(2 * math.pi * f1 * t + ph) + 0.6 * math.sin(2 * math.pi * f2 * t + 2 * ph) for t in T])
    ps, px = ps + drift(0.0022, 0.31, 0.53, 1.0), px + drift(0.0018, 0.27, 0.47, 2.2)      # 서 있어도 몸무게는 조금씩 옮겨 다님
    cs, cx = com_path(ps, 0.64), com_path(px, 0.64); cs = 0.7 * cs + 0.3 * blur(cs, 0.16)
    V = np.gradient(cs, DT); walk = np.clip(blur(V, 0.12) / 0.8, 0, 1)      # 걷는 정도 0~1
    load = lag(wl * 2 - 1, 5.0, 0.8)                                          # +1 = 왼발에 다 실림
    F = {s: [feet.at(s, t) for t in T] for s in "LR"}
    apart = np.array([a[0] - b[0] for a, b in zip(F["L"], F["R"])]) / 0.45       # 왼발이 앞이면 +
    st = tk.style
    sway = st["sway"] * walk + st["stand_sway"] * (1 - walk)
    out = {}
    pelvis_x = cx + 0.012 * sway * blur(load, 0.03)
    yaw = -st["hip_yaw"] * lag(apart, 6.0, 0.9)
    roll = -st["hip_roll"] * (blur(load, 0.03) * (0.35 + 0.65 * walk)) * np.where(walk > 0, 1, 1) - st["stand_roll"] * (1 - walk) * blur(load, 0.06)
    # 땅이 튐: 문이 내리꽂힐 때 (무릎이 받아 냄)
    kick = np.zeros(n)
    for tt, size in tk.jolts: kick += size * np.exp(-0.5 * ((T - tt - 0.02) / 0.012) ** 2) / (0.012 * math.sqrt(2 * math.pi))
    dip = spring(-kick, 3.1, 0.42)
    # 골반 높이: 디딘 다리가 거의 펴질 만큼. 뒤꿈치로 받을 때는 무릎이 조금 접힘
    hip = np.zeros(n); top = np.zeros(n)
    bend = st["bend"]
    for i, t in enumerate(T):
        tops, ws = [], []; top[i] = 9.0
        for s, sg in SIDES.items():
            a = F[s][i]; w = wl[i] if s == "L" else 1 - wl[i]
            yy = math.radians(yaw[i]); hs = cs[i] - 0.006 - HIP.y + sg * HIP.x * -math.sin(yy); hx = pelvis_x[i] + sg * HIP.x * math.cos(yy)
            lift = -sg * HIP.x * math.sin(math.radians(roll[i]))
            reach = LEG * (0.9990 - bend * 0.010); d2 = (a[0] - hs) ** 2 + (a[2] - hx) ** 2
            if a[6] == 0 or a[6] > 0.55: top[i] = min(top[i], SOLE + a[1] + math.sqrt(max(1e-6, (LEG * 0.9975) ** 2 - d2)) - lift - HIP.z + (0.10 * ((1 - a[6]) / 0.45) ** 1.5 if a[6] else 0))
            tops.append(SOLE + a[1] + math.sqrt(max(1e-6, reach ** 2 - d2)) - lift - HIP.z); ws.append(max(1e-3, w) ** (1 + 3 * (1 - walk[i])))   # 서 있을 때는 실은 다리가 높이를 정함
        hip[i] = (tops[0] * ws[0] + tops[1] * ws[1]) / (ws[0] + ws[1])
    low = blur(hip, 0.35); hip = low + (blur(hip, 0.040) - low) * st["bounce"] - st["drop"]
    # 다리가 닿는 높이를 넘지 않게: 곧 디딜 발도 셈에 넣어, 발이 닿기 전에 몸이 먼저 내려가기 시작함
    for _ in range(6): hip = hip - 1.25 * blur(np.maximum(0, hip - top), 0.045)
    hip = blur(np.minimum(hip, top + 0.0006), 0.007) + dip
    acc = np.gradient(blur(V, 0.02), DT); accz = np.gradient(np.gradient(blur(hip, 0.008), DT), DT)
    accx = np.gradient(np.gradient(blur(pelvis_x, 0.015), DT), DT)
    # 가슴: 골반과 반대로 비틀리고, 골반이 빨라지고 느려지면 뒤로 · 앞으로 쏠림
    cyaw = lag(-st["chest_yaw"] * yaw, 3.4, 0.62); croll = lag(-st["chest_roll"] * roll, 3.0, 0.6) + spring(-accx * 9.0, 2.2, 0.55)
    cpit = st["lean"] + 1.6 * walk + spring(-acc * 62.0, 1.5, 0.5) + spring(-accz * 22.0, 2.6, 0.5)
    breath = np.array([math.sin(2 * math.pi * (t / 3.3 + 0.12)) for t in T])
    cpit = cpit - 0.55 * breath
    G = tk.glance(T) if tk.glance else {k: np.zeros(n) for k in ("eye", "head", "chest", "hips", "nod", "tilt", "blink", "gaze_up")}
    # 머리: 눈길을 붙들어 두어 몸통보다 훨씬 덜 흔들림
    hyaw = lag(cyaw * 0.16, 3.0, 0.8); hroll = lag(croll * 0.22, 2.6, 0.7); hpit = st["chin"] + lag(cpit - st["lean"], 2.2, 0.6) * 0.38 + spring(-accz * 26.0, 3.4, 0.45)
    # 팔: 반대쪽 다리를 따라 흔들리는 진자. 총 든 오른팔은 무거워 작고 늦음
    arms = {}
    for s, sg in SIDES.items():
        drive = -sg * apart                                            # 오른발이 앞이면 왼팔이 앞
        amp, hz = (st["armL"], 2.1) if s == "L" else (st["armR"], 1.7)
        a = lag(drive * amp, hz, 0.50) + spring(-acc * (70 if s == "L" else 55), 1.05, 0.28)
        e = lag(np.clip(0.5 + a / (2.0 * amp), -0.2, 1.4), 2.6, 0.6) * (st["elbowL"] if s == "L" else st["elbowR"]) + spring(-accz * 30, 2.4, 0.4)
        w = lag(-np.gradient(a + e, DT) * 0.045, 3.2, 0.45)              # 손목은 끌려옴
        arms[s] = (a + (st["restL"] if s == "L" else st["restR"]), e, w, spring(-accx * 10.0, 1.6, 0.35))
    shr = -spring(-accz * 5.0, 3.0, 0.5) + 0.5 * breath
    W = {}
    for k, (a, d, fast, hz, zeta) in RAISE.items():      # 총 컷신 자세로 넘어간 정도 (0 → 1). 용수철을 거쳐 조금 지나쳤다가 가라앉음
        w = np.array([skew((t - a) / d, fast) for t in T])
        if k in ("upper", "fore", "hand"): w = w - DIP[2] * np.array([math.sin(math.pi * min(1, max(0, (t - DIP[0]) / DIP[1]))) ** 2 for t in T])
        if hz: w = lag(w, hz, zeta)
        e = np.array([smooth((t - (tk.length - 0.14)) / 0.14) for t in T]); W[k] = w + (1 - w) * e
    return dict(W=W, T=T, feet=F, s=cs, x=pelvis_x, z=hip, yaw=yaw, roll=roll, walk=walk, cyaw=cyaw, croll=croll, cpit=cpit, hyaw=hyaw, hroll=hroll, hpit=hpit, arms=arms, shr=shr, G=G, V=V, load=load, wl=wl, cx=cx, style=st)

# ───────────────────────── 자세 잡기 ─────────────────────────
def restore(s):
    for pb in P: pb.rotation_quaternion, pb.location = s[pb.name][0], s[pb.name][1]
    upd()
restore(IDLE)
CH0 = rot("spine")
ARM0 = {}
for s in SIDES:
    U, Fo, H = (CH0.inverted() @ rot(b + s) for b in ("upper_arm.", "fore_arm.", "hand."))
    u = REST["spine"] @ CH0.inverted() @ (head("fore_arm." + s) - head("upper_arm." + s)); f = REST["spine"] @ CH0.inverted() @ (head("hand." + s) - head("fore_arm." + s))
    ARM0[s] = (REST["spine"] @ U, REST["spine"] @ Fo, REST["spine"] @ H, u.normalized(), f.normalized())
FINGERS = {s: [b.name for b in B if b.name.split(".")[0] in ("palm", "thumb", "f_index", "f_middle", "f_ring", "f_pinky") and "." + s in b.name and not b.name.endswith("_end") and b.name in GUN["D"]] for s in SIDES}
def E(yaw=0, roll=0, pitch=0): return (Q(Z, yaw) @ Q(Y, roll) @ Q(X, pitch)).to_matrix()

def toward(n, M3, w, D=None):
    """바인드에서 돈 만큼(D)끼리 섞어 총 컷신의 자세로 w만큼 다가감 (w가 1을 넘거나 0보다 작아도 됨)"""
    if abs(w) < 1e-5: return M3
    a = (M3 @ REST[n].transposed()).to_quaternion(); b = GUN["D"][n] if D is None else D; q = b @ a.inverted()
    if q.w < 0: q.negate()
    axis, ang = q.to_axis_angle(); return (Quaternion(axis, ang * w) @ a).to_matrix() @ REST[n]
def show(R, i):
    """i번째 계산값으로 뼈를 놓음"""
    restore(IDLE); st = R["style"]; w = {k: float(v[i]) for k, v in R["W"].items()}
    g = {k: float(v[i]) for k, v in R["G"].items()}
    def put(n, M3, k): set_rot(n, toward(n, M3, w[k]))
    qp = E(R["yaw"][i] + g["hips"], R["roll"][i], st["tilt"])
    qc = E(R["cyaw"][i] + g["chest"], R["croll"][i] + g["tilt"] * 0.25, R["cpit"][i])
    qh = E(R["hyaw"][i] + g["head"], R["hroll"][i] + g["tilt"], R["hpit"][i] + g["nod"])
    M = toward("hips", qp @ REST["hips"], w["hips"]).to_4x4(); M.translation = Vector((R["x"][i], -R["s"][i] + 0.006, R["z"][i])).lerp(GUN["at"]["hips"] + GUN["K"], w["hips"]); P["hips"].matrix = M; upd()
    a, b, c = qp.to_quaternion(), qc.to_quaternion(), qh.to_quaternion()
    put("spine.001", a.slerp(b, 0.52).to_matrix() @ REST["spine.001"], "chest"); put("spine", qc @ REST["spine"], "chest")
    put("neck", b.slerp(c, 0.42).to_matrix() @ REST["neck"], "head"); put("head", qh @ REST["head"], "head")
    for s, sg in SIDES.items():
        sw, el, wr, ab = (v[i] for v in R["arms"][s])
        look = g["chest"] * sg                                        # 돌아보는 쪽 어깨는 뒤로, 반대쪽은 앞으로
        up_, fo_, ha_, fi_ = ("upper", "fore", "hand", "finger") if s == "R" else ("free",) * 4
        put("shoulder." + s, qc @ E(yaw=-sg * (0.10 * sw) + 0.12 * g["chest"], roll=-sg * (st["shoulder"] + R["shr"][i] * 0.6 + max(0, look) * 0.05)) @ REST["shoulder." + s], up_)
        A0, F0, H0, u, f = ARM0[s]
        body = qc @ E(yaw=-0.55 * g["chest"])                           # 팔은 늘어져 있어 가슴이 도는 만큼 다 따라가지 않음
        up = body @ E(roll=-sg * (st["wide" + s] + ab)) @ E(pitch=-sw); hinge = u.cross(f).normalized().lerp(Vector((-1, 0, 0)), 0.5 if s == "R" else 0.15).normalized()
        put("upper_arm." + s, up @ A0, up_)
        fo = up @ Q(hinge, el).to_matrix(); put("fore_arm." + s, fo @ F0, fo_)
        put("hand." + s, fo @ Q(hinge, wr).to_matrix() @ H0, ha_)
        if w[fi_] > 0:      # 손가락은 손에 붙은 채로 쥔 모양만 바뀜
            now = (rot("hand." + s) @ REST["hand." + s].transposed()).to_quaternion() @ GUN["D"]["hand." + s].inverted()
            for n in FINGERS[s]: set_rot(n, toward(n, rot(n), min(1, w[fi_]), now @ GUN["D"][n]))
        fs, fz, fx, fp, toe, fy, on = R["feet"][s][i]
        yw = sg * fy
        T = Vector((fx, -fs, SOLE + fz)).lerp(GUN["at"]["foot." + s] + GUN["K"], w["legs"]); kn = Q(Z, yw * 0.6 - sg * st["knee_in"]) @ Vector((0, -1, 0.0))
        ik("tight." + s, "leg." + s, "foot." + s, T, kn)
        for n in ("tight." + s, "leg." + s): put(n, rot(n), "legs")
        Rf = (Q(Z, yw) @ Q(X, -fp)).to_matrix(); put("foot." + s, Rf @ REST["foot." + s], "legs")
        Rt = (Q(Z, yw) @ Q(X, -fp - toe)).to_matrix()
        for tb in ("toe." + s, "toe." + s + ".001"): put(tb, Rt @ REST[tb], "legs")
    for s in SIDES:
        P["eye." + s].rotation_quaternion = (1, 0, 0, 0); upd(); turn("eye." + s, Q(Z, g["eye"]) @ Q(X, g["gaze_up"])); put("eye." + s, rot("eye." + s), "head")
    upd()

def frames(tk):
    R = solve(tk); i0 = int(round((0 - R["T"][0]) / DT)); n = int(round(tk.length * FPS))
    return R, [i0 + f * SUB for f in range(n + 1)]
def snap(): return {pb.name: (pb.rotation_quaternion.copy(), pb.location.copy()) for pb in P}

def check(tk):
    for o in meshes: o.hide_viewport = True
    R, idx = frames(tk); prev = None; worst = {}; knees = []; gap = []
    J = ["head", "hips", "hand.L", "hand.R", "leg.L", "leg.R", "foot.L", "foot.R", "fore_arm.L", "fore_arm.R"]; tr = []
    for f, i in enumerate(idx):
        show(R, i); row = {}
        for s in SIDES:
            a, k, h = head("tight." + s), head("leg." + s), head("foot." + s)
            row["knee" + s] = math.degrees((k - a).angle(h - k)); d = R["feet"][s][i]
            row["miss" + s] = (h - Vector((d[2], -d[0], SOLE + d[1])).lerp(GUN["at"]["foot." + s] + GUN["K"], float(R["W"]["legs"][i]))).length
            M = P["foot." + s].matrix @ B["foot." + s].matrix_local.inverted(); sg = SIDES[s]
            low = min((M @ Vector((sg * 0.071, y, SOLE))).z for y in (0.060, 0.02, -0.040)); T_ = P["toe." + s].matrix @ B["toe." + s].matrix_local.inverted()
            row["low" + s] = min(low, (T_ @ Vector((sg * 0.06, -0.088, SOLE))).z) - SOLE
            th = (h - a); row["hipflex" + s] = math.degrees(math.atan2(-(k - a).y, -(k - a).z))
        tr.append([head(j) for j in J]); knees.append(row)
    for s in SIDES:
        print("K %s knee min %.0f max %.0f | miss max %.4f | sole lowest %.4f" % (s, min(r["knee" + s] for r in knees), max(r["knee" + s] for r in knees), max(r["miss" + s] for r in knees), min(r["low" + s] for r in knees)))
    for f in range(0, len(idx), int(OPT.get("every", 3))):
        i = idx[f]; r = knees[f]
        print("F%03d V%.2f z%.3f x%+.3f yaw%+.0f roll%+.1f | chest y%+.1f r%+.1f p%+.1f | head y%+.0f p%+.1f | armL %+.0f/%+.0f armR %+.0f/%+.0f | knee L%.0f R%.0f hip L%+.0f R%+.0f low L%.3f R%.3f" % (f, R["V"][i] * GAME, R["z"][i], R["x"][i], R["yaw"][i], R["roll"][i], R["cyaw"][i], R["croll"][i], R["cpit"][i], R["hyaw"][i] + R["G"]["head"][i], R["hpit"][i],
            R["arms"]["L"][0][i], R["arms"]["L"][1][i], R["arms"]["R"][0][i], R["arms"]["R"][1][i], r["kneeL"], r["kneeR"], r["hipflexL"], r["hipflexR"], r["lowL"], r["lowR"]))
    v = [[(b - a).length for a, b in zip(x, y)] for x, y in zip(tr, tr[1:])]
    for q in range(1, len(v) - 1):
        for j, a, b, c in zip(J, v[q - 1], v[q], v[q + 1]):
            if b > 0.012 and b > 1.7 * max(a, c): print("POP f%d %s %.3f %.3f %.3f" % (q, j, a, b, c))
    # 관절 속도의 갑작스러운 변화 (가속)
    for j, name in enumerate(J):
        ac = [((tr[q + 1][j] - tr[q][j]) - (tr[q][j] - tr[q - 1][j])).length * 3600 * GAME for q in range(1, len(tr) - 1)]
        q = int(np.argmax(ac)); print("ACC %-10s max %.0f m/s2 at f%d, mean %.1f" % (name, ac[q], q + 1, sum(ac) / len(ac)))

PIVOT = 0.725
exec(compile(open(os.path.join(HERE, "ride_preview.py"), encoding="utf-8").read().split('\nif "bake" in OPT')[0], "ride_preview.py", "exec"))
def sheet(tk):
    w, g, cam = scene(); w.hide_render = True; sc.objects["slice"].hide_render = True; g.location.z = SOLE
    sc.render.resolution_x, sc.render.resolution_y = int(OPT.get("w", 300)), int(OPT.get("h", 400))
    R, idx = frames(tk); arm.rotation_mode = 'QUATERNION'
    a, b = (int(v) for v in OPT.get("range", "0-9999").split("-"))
    for f in range(a, min(b, len(idx) - 1) + 1, int(OPT.get("step", 4))):
        i = idx[f]; show(R, i); at = Vector((0, -R["s"][i], float(OPT.get("look", 0.6))))
        bl = [k for k in bpy.data.shape_keys if "blink" in k.key_blocks]
        for k in bl: k.key_blocks["blink"].value = float(R["G"]["blink"][i])
        for v in OPT.get("view", "side,front").split(","):
            off, sc_ = {"side": ((6, 0, 0), 1.5), "front": ((0, -6, 0), 1.5), "back": ((0, 6, 0), 1.5), "q": ((3.6, -4.4, 0.8), 1.5), "ql": ((4.4, -3.2, 0.2), 1.5), "face": ((1.2, -3.4, 0.35), 0.75), "r": ((-6, 0, 0), 1.5)}[v]
            look = at + Vector((R["x"][i] * 0, 0, 0.32 if v == "face" else 0)); cam.data.type = 'ORTHO'; cam.data.ortho_scale = sc_
            cam.location = look + Vector(off); cam.rotation_euler = (look - cam.location).to_track_quat('-Z', 'Y').to_euler()
            sc.render.filepath = os.path.join(OUT, "%s_%03d.png" % (v, f)); bpy.ops.render.render(write_still=True, scene=sc.name)

def on_gun(R, i):
    """지금 C의 자세를 좌우로 뒤집어 총 컷신 뼈대의 로컬 자세로 옮김. 옷 · 머리카락 뼈는 총 컷신 첫 프레임 그대로 (흔들림은 게임이 계산)"""
    show(R, i); pose, basis = {}, {}
    for n in GUN["order"]:
        p = GUN["parent"][n]; base = pose[p] @ GUN["rel"][n] if p else GUN["rel"][n]; m = GUN["basis"][n].copy()
        if is_body(n):
            D = MIR @ (rot(swap(n)) @ REST[swap(n)].transposed()) @ MIR; loc, _, sca = m.decompose()
            q = (base.to_3x3().normalized().transposed() @ D @ GUN["rest"][n]).to_quaternion()
            if n == "hips": loc = base.inverted() @ (MIR @ (head("hips") - GUN["K"]) / GUN["size"])
            m = Matrix.LocRotScale(loc, q, sca)
        elif is_skirt(n): m = base.inverted() @ pose["hips"] @ GUN["pose"]["hips"].inverted() @ GUN["pose"][n]
        basis[n] = m; pose[n] = base @ m
    gun = GUN["gun"].data.bones["COG"].matrix_local.inverted() @ GUN["obj"].inverted() @ GUN["W"] @ pose["hand.L"] @ GUN["grip"]
    return basis, pose, gun

def export_takes(tk):
    for o in meshes: o.hide_viewport = True
    opts = dict(object_types={"ARMATURE", "EMPTY"}, add_leaf_bones=False, bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.02, use_selection=True)
    def pick(*objs):
        for o in sc.objects: o.select_set(o in objs)
        sc.view_layers[0].objects.active = objs[0]
    R, idx = frames(tk); a, b = int(round((CUT - WARM) * FPS)), int(round((CUT + 0.1) * FPS)); poses = []
    for i in idx[:b + 1]: show(R, i); poses.append((snap(), Vector((0, 0, PIVOT)), Quaternion()))
    root = bpy.data.objects.new("GateRoot", None); sc.collection.objects.link(root)      # 뼈대가 하나뿐이면 Unity가 뿌리를 합쳐 경로가 달라지므로
    use_action(write_action("GateWalk", poses, root=False)); sc.frame_start, sc.frame_end = 0, b; sc.frame_set(0); pick(arm, root)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "GateWalk.fbx"), apply_scale_options="FBX_SCALE_ALL", **opts); print("EXPORTED GateWalk", b, "frames")
    # 총 컷신 뼈대: 이름과 놓인 자리가 GunIntro.fbx와 같아야 같은 경로로 붙음
    body, gun = GUN["body"], GUN["gun"]; last = {}; arm.name = "C_arm"; gun.name, body.name = "Armature", "Armature.001"
    for o, nm in ((body, "LeadBody"), (gun, "LeadGun")): o.animation_data_create(); o.animation_data.action = bpy.data.actions.new(nm)
    for f, i in enumerate(idx[a:]):
        basis, _, cog = on_gun(R, i)
        for pb, m in [(body.pose.bones[n], m) for n, m in basis.items() if is_body(n) or is_skirt(n) or f == 0] + [(gun.pose.bones["COG"], cog)]:
            pb.rotation_mode = "QUATERNION"; loc, q, sca = m.decompose()
            if pb.name in last and last[pb.name].dot(q) < 0: q.negate()
            last[pb.name] = q; pb.rotation_quaternion, pb.location, pb.scale = q, loc, sca
            pb.keyframe_insert("rotation_quaternion", frame=f)
            if f == 0 or pb.name in ("hips", "COG") or pb.name.startswith("skirt"): pb.keyframe_insert("location", frame=f)
            if f == 0: pb.keyframe_insert("scale", frame=f)
    sc.frame_start, sc.frame_end = 0, len(idx) - 1 - a; sc.frame_set(0); pick(body, gun)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "GunIntroLead.fbx"), **opts); print("EXPORTED GunIntroLead", len(idx) - 1 - a, "frames")

def check_join(tk):
    """마지막 프레임이 총 컷신 첫 프레임과 같은지"""
    R, idx = frames(tk); _, pose, cog = on_gun(R, idx[-1])
    d = max((pose[n].translation - GUN["pose"][n].translation).length for n in GUN["order"]); r = max(math.degrees(pose[n].to_quaternion().rotation_difference(GUN["pose"][n].to_quaternion()).angle) % 360 for n in GUN["order"])
    c0 = GUN["W"] @ GUN["pose"]["hand.L"] @ GUN["grip"]; c1 = GUN["obj"] @ GUN["gun"].data.bones["COG"].matrix_local @ cog
    print("JOIN worst bone %.5f, %.3f deg, gun %.5f" % (d, min(r, 360 - r), (c0.translation - c1.translation).length))

take = entrance(left_foot)
if "check" in OPT: check(take); check_join(take)
if "sheet" in OPT: sheet(take)
if "export" in OPT: export_takes(take)
