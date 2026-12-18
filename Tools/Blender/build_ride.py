# C 캐릭터 지렁이 올라타기 클립 만들기 (Blender 5.3, 배경 실행). 설명: docs/CHARACTER_C.md "올라타기 클립"
#   blender -b --python Tools/Blender/build_ride.py -- <out_dir> sheet=RideGrab [step=2]   클립 하나를 프레임별 PNG로
#   blender -b --python Tools/Blender/build_ride.py -- <out_dir> preview [fps=30]          게임처럼 이어 붙인 미리보기 PNG
#   blender -b --python Tools/Blender/build_ride.py -- Assets/Resources/Climb export       게임에 넣을 클립 FBX
#   blender -b --python Tools/Blender/build_ride.py -- <out_dir> slip                      짚은 손발이 미끄러지는 속도
# 캐릭터는 -Y를 보고, 살갗은 y = WALL 평면. 제자리 클립(몸의 이동은 게임 코드가 함). 단위는 모델 단위(게임에서 x1.4754), 60 fps.
# 키는 ride_clips.py, 확인용 그림은 ride_preview.py.
# 열려 있는 Blender(MCP)에서도 됨: RIDE_FILE(이 파일 경로) · RIDE_ARGS(위 인자 목록)를 넣고 exec. 장면 C_Ride를 만들어 그 안에서만 일하고,
# bake를 주면 이어 붙인 동작을 액션(RidePreview)으로 구워 타임라인에서 돌려 볼 수 있음.
import bpy, math, sys, os
from mathutils import Vector, Matrix, Quaternion

LIVE = "RIDE_ARGS" in globals()
argv = list(RIDE_ARGS) if LIVE else sys.argv[sys.argv.index("--") + 1:]
OUT = os.path.abspath(argv[0]); os.makedirs(OUT, exist_ok=True)
OPT = dict((a.split("=", 1) + ["1"])[:2] for a in argv[1:])
HERE = os.path.dirname(os.path.abspath(RIDE_FILE if LIVE else __file__))
C_FBX = os.path.join(HERE, "..", "..", "Assets", "Characters", "C", "C.fbx")
GAME = 1.8 / 1.22            # 모델 단위 -> m
SCENE = "C_Ride"

if not LIVE: bpy.ops.wm.read_factory_settings(use_empty=True)
sc = bpy.data.scenes.get(SCENE)
NEW = sc is None
OLD_ACTIONS = set(bpy.data.actions)
if NEW: sc = bpy.data.scenes.new(SCENE)
if bpy.context.window: bpy.context.window.scene = sc
if NEW:   # 열려 있던 파일에 같은 이름의 재질이 있어도 C의 재질 이름이 밀리지 않게 잠시 비켜 둠
    before = [(m, m.name) for m in bpy.data.materials]
    for m, n in before: m.name = "ride_keep_" + n
    bpy.ops.import_scene.fbx(filepath=C_FBX)
    for m in [m for m in bpy.data.materials if m not in [k for k, _ in before]]: m["ride_src"] = m.name; m.name = "C_" + m.name
    for m, n in before: m.name = n
arm = next(o for o in sc.objects if o.type == 'ARMATURE')
sc.render.fps = 60
meshes = [o for o in sc.objects if o.type == 'MESH' and o.parent == arm]
for o in meshes:
    for m in o.modifiers: m.show_viewport = False
P, B = arm.pose.bones, arm.data.bones
REST = {b.name: b.matrix_local.to_3x3().normalized() for b in B}
SIDES = {"L": 1.0, "R": -1.0}   # L이 +x

def upd(): sc.view_layers[0].update()
def head(n): return P[n].head.copy()
def rot(n): return P[n].matrix.to_3x3().normalized()
def Q(axis, deg): return Quaternion(Vector(axis).normalized(), math.radians(deg))
X, Y, Z = (1, 0, 0), (0, 1, 0), (0, 0, 1)

# 게임 클립의 자세 (앞뒤로 이어질 자세): 모든 뼈의 로컬 회전 + 위치
def snap(): return {pb.name: (pb.rotation_quaternion.copy(), pb.location.copy()) for pb in P}
def from_action(name, f):
    arm.animation_data_create()
    a = bpy.data.actions["Armature|" + name]; arm.animation_data.action = a
    if a.slots: arm.animation_data.action_slot = a.slots[0]
    sc.frame_set(int(f)); s = snap(); arm.animation_data.action = None
    return s
for pb in P: pb.rotation_mode = 'QUATERNION'
CACHE = bpy.app.driver_namespace
if NEW:
    CACHE["ride_idle"], CACHE["ride_air"] = from_action("Idle", 0), from_action("JumpAir", 14)
    for o in meshes:
        if o.data.shape_keys: o.data.shape_keys.animation_data_clear()
    for a in [a for a in bpy.data.actions if a not in OLD_ACTIONS and a.name not in globals().get("KEEP_ACTIONS", ())]: bpy.data.actions.remove(a)
IDLE, AIR = CACHE["ride_idle"], CACHE["ride_air"]
arm.animation_data_clear()

def set_rot(n, R):
    M = R.to_4x4(); M.translation = P[n].matrix.translation.copy(); P[n].matrix = M; upd()
def turn(n, q): set_rot(n, q.to_matrix() @ rot(n))
def ik(u, f, h, T, pole):
    A = head(u); a = (head(f) - A).length; b = (head(h) - head(f)).length
    d = T - A; dn = d.normalized(); L, soft = d.length, 0.035 * (a + b)
    if L > a + b - soft: L = a + b - soft * math.exp(-(L - (a + b - soft)) / soft)   # 다 펴지기 직전에 서서히 멈춤 (무릎 · 팔꿈치가 튀지 않게)
    L = max(min(L, (a + b) * 0.9985), abs(a - b) + 1e-4)
    p = pole - dn * pole.dot(dn); p.normalize()
    ca = max(-1.0, min(1.0, (a * a + L * L - b * b) / (2 * a * L))); sa = math.sqrt(1 - ca * ca)
    # 굽는 축(무릎 · 팔꿈치)까지 맞춰 놓음: 뼈가 축을 따라 비틀리는 값이 클립마다 달라지지 않아야 게임에서 섞을 때 팔다리가 뒤집히지 않음
    K = A + dn * (a * ca) + p * (a * sa); n = dn.cross(p); back = Vector((0, 1, 0)) if u.startswith("upper_arm") else Vector((0, -1, 0))
    for bone, d, tip in ((u, K - A, f), (f, A + dn * L - K, h)):
        r = B[tip].head_local - B[bone].head_local
        set_rot(bone, frame(d, n) @ frame(r, r.cross(back)).inverted() @ REST[bone])
def frame(fwd, across):
    f = fwd.normalized(); a = (across - f * across.dot(f)).normalized()
    return Matrix((a, f, f.cross(a))).transposed()

WALL = -0.20                         # 살갗 평면
W, FW = WALL + 0.045, WALL + 0.085   # 살갗을 쥔 손목, 디딘 발목의 y

FINGERS = (("f_index", (28, 42, 30)), ("f_middle", (28, 42, 30)), ("f_ring", (28, 42, 30)), ("f_pinky", (28, 42, 30)), ("thumb", (10, 18, 15)))
def hand_pose(s, roll, curl, grip):
    """grip 1 = 손가락을 위로 세워 살갗을 움켜쥠, 0 = 아래팔을 따라 힘을 뺀 손"""
    n, sign = "hand." + s, SIDES[s]
    free = rot("fore_arm." + s) @ REST["fore_arm." + s].inverted() @ REST[n]
    fr = B["f_middle.01." + s].head_local - B[n].head_local
    ar = B["f_index.01." + s].head_local - B["f_pinky.01." + s].head_local
    held = Q(Y, roll).to_matrix() @ frame(Vector((0.12 * sign, -0.35, 1.0)), Vector((-sign, 0, 0))) @ frame(fr, ar).inverted() @ REST[n]
    q = free.to_quaternion().slerp(held.to_quaternion(), max(0.0, min(1.0, grip)))
    # 쥐었을 때 손바닥이 향하는 쪽(살갗)을 손의 로컬 방향으로 기억해, 어떤 손 방향에서도 같은 쪽으로 오므림
    palm = q.to_matrix() @ held.inverted() @ Vector((0, -1, 0))
    set_rot(n, q.to_matrix())
    ax = (head("f_index.01." + s) - head("f_pinky.01." + s)).normalized()
    for fn, segs in FINGERS:
        for seg, deg in zip(("01", "02", "03"), segs):
            bn = fn + "." + seg + "." + s
            tip = (P[bn].tail - P[bn].head).normalized()
            c = Q(ax, deg * curl)
            if (c @ tip).dot(palm) < (c.inverted() @ tip).dot(palm): c = c.inverted()
            turn(bn, c)

# 자세 값: 항목마다 따로 키를 잡음 (몸의 부분마다 시작 · 도착하는 때가 다르게)
HOLD = dict(hips=(-0.035, 0.04, 0.0), hr=(-12, -9, 0), s1=(9, 9, 0), s2=(6, 0, 0), nk=(-8, 0), hd=(-14, 16, -6),
            shL=(18,), shR=(2,), hL=(0.15, W, 1.12), hR=(-0.27, W, 0.86), pL=(1, 0.6, -0.5), pR=(-1, 0.7, -0.8),
            gL=(-6, 0.8, 1), gR=(20, 0.8, 1), fL=(0.12, FW, 0.36), fR=(-0.08, FW + 0.01, 0.09),
            qL=(0.6, -1, 0.4), qR=(-0.1, -1, 0.2), aL=(0, 12), aR=(20, 0), ck=(-18, -4))

LEAN = 0.0   # 몸이 살갗 쪽으로 엎드린 각도(도). 그만큼 망토가 등 쪽으로 처짐
def apply(v, tries=6):
    """자세를 잡음. 짚은 손발이 안 닿으면 닿을 만큼 골반을 옮겨 다시 잡음 (떼는 동안은 그 정도를 서서히 줄임)"""
    pose(v); first = {}
    if v.get("free"): return v["hips"]
    for _ in range(tries):
        push = Vector()
        for s in SIDES:
            for k, b, top in (("h", "hand.", W), ("f", "foot.", FW)):
                y = v[k + s][1]; on = max(0.0, min(1.0, 1 - (y - top - 0.012) / 0.04)) * max(0.0, min(1.0, 1 - (top - 0.02 - y) / 0.04))
                if k == "h": on *= max(0.0, min(1.0, (v["g" + s][2] - 0.6) / 0.35))
                e = Vector(v[k + s]) - head(b + s); first.setdefault(k + s, e.length)
                left = e.length - (1 - on) * first[k + s]     # 덜 쥔 만큼은 안 닿은 채로 둠 (되풀이해도 서서히 풀리게)
                if on > 0 and left > 0 and e.length > 1e-6: push += e * (left / e.length)
        if push.length < 0.002: break
        v = dict(v); v["hips"] = tuple(a + b * 1.05 for a, b in zip(v["hips"], push)); pose(v)
    return v["hips"]

def pose(v):
    for pb in P: pb.rotation_quaternion = (1, 0, 0, 0); pb.location = (0, 0, 0); pb.scale = (1, 1, 1)
    upd()
    M = P["hips"].matrix.copy(); M.translation += Vector(v["hips"]); P["hips"].matrix = M; upd()
    hz, hy, hx = v["hr"]; turn("hips", Q(Z, hz)); turn("hips", Q(Y, hy)); turn("hips", Q(X, hx))
    for n, k in (("spine.001", "s1"), ("spine", "s2")):
        a, b, c = v[k]; turn(n, Q(X, a)); turn(n, Q(Y, b)); turn(n, Q(Z, c))
    a, b = v["nk"]; turn("neck", Q(X, a)); turn("neck", Q(Z, b))
    a, b, c = v["hd"]; turn("head", Q(X, a)); turn("head", Q(Z, b)); turn("head", Q(Y, c))
    for s, sign in SIDES.items():
        turn("shoulder." + s, Q(Y, -sign * v["sh" + s][0]))
        ik("upper_arm." + s, "fore_arm." + s, "hand." + s, Vector(v["h" + s]), Vector(v["p" + s]))
        hand_pose(s, *v["g" + s])
        ik("tight." + s, "leg." + s, "foot." + s, Vector(v["f" + s]), Vector(v["q" + s]))
        pitch, yaw, roll = (tuple(v["a" + s]) + (0,))[:3]
        set_rot("foot." + s, (Q(Y, roll) @ Q(Z, yaw) @ Q(X, pitch)).to_matrix() @ REST["foot." + s])
    a, b = v["ck"]; a = max(a - LEAN, min(a, -27)); turn("cloak-root", Q(X, a)); turn("cloak-root", Q(Y, b))

def pchip(xs, ys, x):
    """키 사이를 넘치지 않게 잇는 곡선"""
    n = len(xs)
    if n == 1: return ys[0]
    x = max(xs[0], min(xs[-1], x))
    h = [xs[i + 1] - xs[i] for i in range(n - 1)]; d = [(ys[i + 1] - ys[i]) / h[i] for i in range(n - 1)]
    m = [0.0] * n
    for i in range(1, n - 1):
        if d[i - 1] * d[i] > 0:
            w1, w2 = 2 * h[i] + h[i - 1], h[i] + 2 * h[i - 1]; m[i] = (w1 + w2) / (w1 / d[i - 1] + w2 / d[i])
    i = 0
    while i < n - 2 and x > xs[i + 1]: i += 1
    t = (x - xs[i]) / h[i]
    return ((2*t**3-3*t*t+1)*ys[i] + (t**3-2*t*t+t)*h[i]*m[i] + (-2*t**3+3*t*t)*ys[i+1] + (t**3-t*t)*h[i]*m[i+1])

class Clip:
    """키로 만든 클립. keys = [(프레임, {항목: 값}), ...], 적지 않은 항목은 그 사이를 이어 감"""
    def __init__(self, name, frames, keys, loop=False):
        self.name, self.frames, self.loop = name, frames, loop
        self.tr = {k: [(0, v)] for k, v in HOLD.items()}
        for f, d in keys:
            for k, v in d.items():
                if f == 0: self.tr[k][0] = (0, v)
                else: self.tr[k].append((f, v))
        if loop:   # 앞뒤로 한 주기씩 더 붙여 이음매의 속도도 이어지게
            for k, t in self.tr.items():
                if len(t) > 1: self.tr[k] = [(f - frames, v) for f, v in t] + t + [(f + frames, v) for f, v in t]
    def at(self, f):
        if self.loop: f = f % self.frames
        return {k: tuple(pchip([a for a, _ in t], [b[i] for _, b in t], f) for i in range(len(t[0][1]))) for k, t in self.tr.items()}

for part in ("ride_clips.py", "ride_preview.py"):
    exec(compile(open(os.path.join(HERE, part), encoding="utf-8").read(), part, "exec"))
