# 지렁이 보스 기절 클립 만들기 (Blender 5.3, 배경 실행). 설명: docs/GAME.md "지렁이 기절"
#   blender -b --python Tools/Blender/build_worm_stun.py -- <out_dir> [render]
#   <out_dir>에 WormStun.fbx, worm_stun.blend (render를 붙이면 미리보기 PNG도)를 만듦. 게임에 넣으려면 Assets/Resources/Worm/에 복사
# 지렁이는 바닥에 똬리를 틀고 누운 채(꼬리가 안쪽, 머리가 바깥 끝) 8초 동안:
#   0~1.8초 털썩 내려앉음 → 숨 쉬듯 들썩 · 군데군데 움찔 · 머리가 어지러운 듯 흔들림
#   3.6~5.1초 고개를 들어 일어나려다 힘이 빠져 털썩(4.68초) → 다시 숨 · 움찔
#   6.6~8초 몸을 떨며 고개를 높이 들고 깨어남 (이 자세에서 다시 쫓기 시작)
# 게임은 뼈 위치(마디 18개)만 읽어 쓰므로 회전은 Blender 미리보기용으로만 맞춤. 단위는 키우기 전 모델 단위.
import bpy, math, sys, os
from mathutils import Vector, Matrix, Quaternion

argv = sys.argv[sys.argv.index("--") + 1:]
OUT = argv[0]
RENDER = "render" in argv
WORM_FBX = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Characters", "WormBoss", "WormBoss.fbx")

FPS = 30
LENGTH = 8.0                 # 초 (게임의 stunTime과 같음; 다르면 게임이 늘이거나 줄여 재생)
FRAMES = int(LENGTH * FPS)

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=WORM_FBX)
arm = [o for o in bpy.data.objects if o.type == 'ARMATURE'][0]
for a in list(bpy.data.actions): bpy.data.actions.remove(a)
sc = bpy.context.scene
sc.render.fps = FPS
P = arm.pose.bones
B = arm.data.bones
for pb in P: pb.rotation_mode = 'QUATERNION'

# 마디: head, body, body.001 ~ body.015, tail (게임의 WormBoss.FindJoints와 같은 순서)
NAMES = ["head", "body"] + ["body.%03d" % k for k in range(1, 16)] + ["tail"]
REST = [B[n].head_local.copy() for n in NAMES]
OFFS = [0.0]
for i in range(1, len(REST)): OFFS.append(OFFS[-1] + (REST[i] - REST[i - 1]).length)
TOTAL = OFFS[-1]
Z0 = REST[0].z          # 누운 몸 가운데 높이 (쉬는 자세와 같음)
N = len(NAMES)

# ---------------- 똬리: 꼬리가 안쪽, 머리는 바깥 끝에서 살짝 뻗음 ----------------
R0, PITCH = 1.7, 3.4     # 안쪽 반지름, 한 바퀴마다 벌어지는 폭 (몸 지름 약 3)
b = PITCH / (2 * math.pi)
spiral = [Vector((R0, 0.0))]
lens = [0.0]
th = 0.0
while lens[-1] < TOTAL + 1:
    th += 0.01
    r = R0 + b * th
    p = Vector((r * math.cos(th), r * math.sin(th)))
    lens.append(lens[-1] + (p - spiral[-1]).length); spiral.append(p)
def on_spiral(s):
    for k in range(1, len(lens)):
        if lens[k] >= s:
            u = (s - lens[k - 1]) / max(1e-6, lens[k] - lens[k - 1]); return spiral[k - 1].lerp(spiral[k], u)
    return spiral[-1]
HEAD_STRAIGHT = 4.5      # 머리 쪽은 똬리에서 풀려 바깥으로 뻗음
base2 = []
for o in OFFS:
    s = TOTAL - o        # 꼬리에서 잰 거리
    if s <= TOTAL - HEAD_STRAIGHT: base2.append(on_spiral(s))
    else:
        e = on_spiral(TOTAL - HEAD_STRAIGHT); t = (on_spiral(TOTAL - HEAD_STRAIGHT) - on_spiral(TOTAL - HEAD_STRAIGHT - 0.3)).normalized()
        out = Vector((t.y, -t.x)) if Vector((t.y, -t.x)).dot(e) < 0 else Vector((-t.y, t.x))  # 바깥 쪽으로 살짝 휨
        d = s - (TOTAL - HEAD_STRAIGHT); base2.append(e + t * d + out * (0.08 * d * d))
# 머리가 쉬는 자세의 머리 자리에, 머리가 앞(-Y)을 보도록 옮김
fwd = (base2[0] - base2[2]).normalized()
ang = math.atan2(-1, 0) - math.atan2(fwd.y, fwd.x)
rot = Matrix.Rotation(ang, 2)
h0 = base2[0].copy()
BASE = [Vector((*(rot @ (p - h0)), 0)) + Vector((REST[0].x, REST[0].y, Z0)) for p in base2]

def smooth(u): u = max(0.0, min(1.0, u)); return u * u * (3 - 2 * u)
SPASMS = [(2.2, 9, 1, .25), (2.9, 4, -1, .2), (3.25, 14, 1, .15), (5.4, 12, 1, .28), (6.0, 6, -1, .18)]

def stun_points(t):
    pts = [p.copy() for p in BASE]
    settle = smooth((t - 1.4) / 0.6)
    # 0~1.8초: 내려앉음 (앞쪽이 떠 있다가 털썩, 작게 튐)
    fall = 1.0 - smooth(t / 1.5)
    bounce = 0.18 * math.sin(max(0.0, min(1.0, (t - 1.5) / 0.4)) * math.pi) if 1.5 < t < 1.9 else 0.0
    # 버둥: 고개를 들었다가 털썩
    k = (t - 3.6) / 1.5; lift = 0.0; shiver = 0.0
    if 0 < k < 1:
        lift = smooth(k / 0.55) * 0.75 if k < 0.55 else 0.75 * (1 - smooth((k - 0.55) / 0.17)) if k < 0.72 else 0.12 * math.sin((k - 0.72) / 0.28 * math.pi)
        shiver = k / 0.55 if k < 0.55 else 0.0
    # 깨어남
    w = (t - 6.6) / 1.4
    if w > 0:
        lift = max(lift, smooth(w)); shiver = max(shiver, 0.7 * (1 - w * 0.5))
    dizzy = smooth((t - 1.8) / 0.5) * (1 - smooth((t - 6.4) / 0.4))
    for i in range(N):
        along = (pts[i] - pts[i + 1]) if i + 1 < N else (pts[i - 1] - pts[i])
        side = Vector((0, 0, 1)).cross(along); side = side.normalized() if side.length > 1e-6 else Vector((1, 0, 0))
        head = max(0.0, 1.0 - OFFS[i] / 6.0) ** 2
        o = Vector((0, 0, 0.07 * math.sin(t * 2.4 - i * 0.45) * settle))                     # 숨
        o += Vector((0, 0, 1.0)) * ((1.3 * fall - bounce * 0.4) * max(0.0, 1.0 - OFFS[i] / 9.0) ** 2 - bounce * 0.15)
        for (at, c, sg, pw) in SPASMS:                                                   # 움찔
            e = math.sin(max(0.0, min(1.0, (t - at) / 0.45)) * math.pi) if t > at else 0.0
            g = math.exp(-(i - c) ** 2 / 2.5)
            o += (side * sg + Vector((0, 0, 0.6))) * (pw * e * g)
        o += side * (0.35 * math.sin(t * 1.6) * dizzy * head)                            # 어지러워 고개가 흔들림
        o += Vector((0, 0, lift * 2.4 * head)) + side * (math.sin(t * 38 + i) * 0.1 * shiver * head)
        pts[i] = pts[i] + o
    pts[1] = pts[0].copy()  # 머리 뼈와 첫 몸 뼈는 같은 자리
    return pts

# ---------------- 뼈 잡기 (미리보기용 회전 + 위치) ----------------
def upd(): bpy.context.view_layer.update()
def reset():
    for pb in P: pb.rotation_quaternion = (1, 0, 0, 0); pb.location = (0, 0, 0)
    upd()
def place(n, at, to):
    # 뼈 머리를 at에, 뼈 방향(Y)을 to 쪽으로, 등(Z)은 위쪽으로
    y = (to - at).normalized()
    x = y.cross(Vector((0, 0, 1)))
    x = x.normalized() if x.length > 1e-5 else Vector((1, 0, 0))
    z = x.cross(y).normalized()
    M = Matrix((x, y, z)).transposed().to_4x4(); M.translation = at
    P[n].matrix = M; upd()
def pose(pts):
    reset()
    place("head", pts[0], pts[0] + (pts[0] - pts[2]).normalized())
    for i in range(1, N):
        nxt = pts[i + 1] if i + 1 < N else pts[i] + (pts[i] - pts[i - 1])
        if i == 1: nxt = pts[2]
        place(NAMES[i], pts[i], nxt)


act = bpy.data.actions.new("WormStun")
arm.animation_data_create(); arm.animation_data.action = act
for f in range(FRAMES + 1):
    pose(stun_points(f / FPS))
    for pb in P:
        pb.keyframe_insert("rotation_quaternion", frame=f)
        if pb.name == "head": pb.keyframe_insert("location", frame=f)
print("BAKED", FRAMES)

os.makedirs(OUT, exist_ok=True)
root = bpy.data.objects.new("StunRoot", None); sc.collection.objects.link(root)
sc.frame_start, sc.frame_end = 0, FRAMES
sc.frame_set(0)
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "WormStun.fbx"), use_selection=False,
    object_types={"ARMATURE", "EMPTY"}, add_leaf_bones=False,
    bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
    bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0)
print("EXPORTED")
bpy.data.objects.remove(root)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "worm_stun.blend"))

if RENDER:
    bpy.ops.mesh.primitive_plane_add(size=60, location=(0, 0, 0))
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'; sc.display.shading.show_cavity = True
    sc.render.resolution_x, sc.render.resolution_y = 480, 320
    c = sum((p for p in BASE), Vector()) / N
    def look(pos):
        cam.location = pos; cam.rotation_euler = (c - Vector(pos)).to_track_quat('-Z', 'Y').to_euler()
    for f in [0, 30, 66, 120, 140, 180, 220, 240]:
        sc.frame_set(f)
        for vname, pos in {"top": c + Vector((0.01, 0, 34)), "side": c + Vector((26, -14, 9))}.items():
            look(pos)
            sc.render.filepath = os.path.join(OUT, "s_%s_%03d.png" % (vname, f))
            bpy.ops.render.render(write_still=True)
    print("RENDERED")
