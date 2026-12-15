# C 캐릭터 벽 타기 클립 만들기 (Blender 5.3, 배경 실행). 설명: docs/CHARACTER_C.md "벽 타기 클립"
#   blender -b --python Tools/Blender/build_climb.py -- <out_dir> [render]
#   <out_dir>에 ClimbUp.fbx, ClimbShake.fbx, climb.blend (render를 붙이면 미리보기 PNG도)를 만듦. 게임에 넣으려면 Assets/Resources/Climb/에 복사
# 캐릭터는 -Y를 보고, 벽(살갗)은 y = WALL 평면. 제자리 클립(골반은 제자리, 손발이 아래로 흘러감).
import bpy, math, sys, os
from mathutils import Vector, Matrix, Quaternion

argv = sys.argv[sys.argv.index("--") + 1:]
OUT = argv[0]
RENDER = "render" in argv
C_FBX = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "Assets", "Characters", "C", "C.fbx")

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=C_FBX)
arm = bpy.data.objects["Armature"]
for a in list(bpy.data.actions): bpy.data.actions.remove(a)
sc = bpy.context.scene
sc.render.fps = 60
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
for o in meshes:
    for m in o.modifiers: m.show_viewport = False  # 자세 계산 중에는 메시를 안 굽힘 (빠르게)

P = arm.pose.bones
B = arm.data.bones
for pb in P: pb.rotation_mode = 'QUATERNION'
REST = {b.name: b.matrix_local.to_3x3().normalized() for b in B}

def upd(): bpy.context.view_layer.update()
def head(n): return P[n].head.copy()
def rot(n): return P[n].matrix.to_3x3().normalized()
def set_rot(n, R):
    M = R.to_4x4(); M.translation = P[n].matrix.translation.copy()
    P[n].matrix = M; upd()
def turn(n, q): set_rot(n, q.to_matrix() @ rot(n))
def aim(n, child, target):
    turn(n, (head(child) - head(n)).rotation_difference(target - head(n)))
def ik(u, f, h, T, pole):
    A = head(u); a = (head(f) - A).length; b = (head(h) - head(f)).length
    d = T - A; L = max(min(d.length, a + b - 1e-4), abs(a - b) + 1e-4); dn = d.normalized()
    p = pole - dn * pole.dot(dn); p.normalize()
    ca = max(-1.0, min(1.0, (a * a + L * L - b * b) / (2 * a * L))); sa = math.sqrt(1 - ca * ca)
    aim(u, f, A + dn * (a * ca) + p * (a * sa))
    aim(f, h, A + dn * L)
def frame(fwd, across):
    f = fwd.normalized(); a = (across - f * across.dot(f)).normalized()
    return Matrix((a, f, f.cross(a))).transposed()
def Q(axis, deg): return Quaternion(Vector(axis).normalized(), math.radians(deg))
def reset():
    for pb in P:
        pb.rotation_quaternion = (1, 0, 0, 0); pb.location = (0, 0, 0); pb.scale = (1, 1, 1)
    upd()
def move_hips(dx, dz):
    M = P["hips"].matrix.copy(); M.translation += Vector((dx, 0, dz)); P["hips"].matrix = M; upd()

SIDES = {".L": 1.0, ".R": -1.0}  # L이 +x
WALL = -0.16      # 살갗 평면 (Blender 단위, 게임에서 x1.4754)
H = 0.24          # 반 주기마다 몸이 오르는 높이
HAND_HI = 1.02
FOOT_LO = 0.04
INTO = Vector((0, -1, 0))  # 벽 쪽

def hand_grip(s, curl=1.0):
    n = "hand" + s; sign = SIDES[s]
    fwd_r = B["f_middle.01" + s].head_local - B[n].head_local
    acr_r = B["f_index.01" + s].head_local - B["f_pinky.01" + s].head_local
    fwd_w = Vector((0.12 * sign, -0.35, 1.0))       # 손가락이 위로, 살짝 벽 쪽
    acr_w = Vector((-sign, 0, 0))                    # 검지가 몸 가운데 쪽 (엄지가 안쪽)
    Rq = frame(fwd_w, acr_w) @ frame(fwd_r, acr_r).inverted()
    set_rot(n, Rq @ REST[n])
    # 손가락을 오므려 살갗을 움켜쥠
    ax = (head("f_index.01" + s) - head("f_pinky.01" + s)).normalized()
    for fn in ("f_index", "f_middle", "f_ring", "f_pinky"):
        for seg, deg in (("01", 28), ("02", 42), ("03", 30)):
            bn = fn + "." + seg + s
            tip = (P[bn].tail - P[bn].head).normalized()
            q = Q(ax, deg * curl)
            if (q @ tip).dot(INTO) < (Q(ax, -deg * curl) @ tip).dot(INTO): q = Q(ax, -deg * curl)
            turn(bn, q)
    for seg, deg in (("01", 10), ("02", 18), ("03", 15)):
        bn = "thumb." + seg + s
        tip = (P[bn].tail - P[bn].head).normalized()
        q = Q(ax, deg * curl)
        if (q @ tip).dot(INTO) < (Q(ax, -deg * curl) @ tip).dot(INTO): q = Q(ax, -deg * curl)
        turn(bn, q)

def foot_on_wall(s, toe_down):
    n = "foot" + s
    set_rot(n, Q((1, 0, 0), toe_down).to_matrix() @ REST[n])

def smooth(u): return u * u * (3 - 2 * u)
def swing(t, t0, t1):
    if t <= t0: return 0.0, 0.0
    if t >= t1: return 1.0, 0.0
    u = (t - t0) / (t1 - t0); return smooth(u), math.sin(math.pi * u)

# ---------------- 기어오르기 (제자리 반복, 한 주기 = 오른손·왼발 → 왼손·오른발) ----------------
def pose_climb(t):
    reset()
    b = 2 * H * t
    hands = {".R": (HAND_HI - H, 0.00, 0.30), ".L": (HAND_HI, 0.50, 0.80)}
    feet = {".L": (FOOT_LO, 0.02, 0.27), ".R": (FOOT_LO + H, 0.52, 0.77)}
    hand, foot = {}, {}
    for s, (w0, t0, t1) in hands.items():
        k, lift = swing(t, t0, t1); hand[s] = (w0 + 2 * H * k - b, lift)
    for s, (w0, t0, t1) in feet.items():
        k, lift = swing(t, t0, t1); foot[s] = (w0 + 2 * H * k - b, lift)
    two = 2 * math.pi * t
    # 골반: 디딘(높은) 발 쪽으로 무게가 쏠리고, 올린 무릎 쪽으로 열림
    shift = 0.035 * max(-1.0, min(1.0, (foot[".L"][0] - foot[".R"][0]) / (1.3 * H)))
    move_hips(shift, 0.012 * math.sin(2 * two) - 0.01)
    yaw = 9 * math.sin(two + 0.6)
    turn("hips", Q((0, 0, 1), yaw))
    turn("hips", Q((1, 0, 0), -8))                   # 엉덩이를 살짝 뒤로 뺌
    turn("spine.001", Q((0, 0, 1), -yaw * 0.6))
    turn("spine.001", Q((1, 0, 0), 10))               # 가슴을 벽 쪽으로
    turn("spine", Q((1, 0, 0), 7))
    turn("spine", Q((0, 1, 0), -shift * 120))        # 골반이 옮긴 반대로 상체가 균형
    # 고개: 위를 보고 뻗는 손 쪽으로
    reach = ".R" if t < 0.5 else ".L"
    look = SIDES[reach] * 12 * math.sin(math.pi * ((t * 2) % 1))
    turn("neck", Q((1, 0, 0), -10)); turn("head", Q((1, 0, 0), -14))
    turn("head", Q((0, 0, 1), look))
    for s, sign in SIDES.items():
        rel, lift = hand[s]
        hi = max(0.0, min(1.0, (rel - (HAND_HI - H)) / (1.4 * H)))
        turn("shoulder" + s, Q((0, 1, 0), -sign * 12 * hi))     # 높이 뻗을 때 어깨가 올라감
        T = Vector((sign * (0.17 - 0.04 * hi), WALL + 0.045 + 0.08 * lift, rel))
        ik("upper_arm" + s, "fore_arm" + s, "hand" + s, T, Vector((sign * 0.9, 0.35, -1.0)))
        hand_grip(s, 1.0 - 0.7 * lift)
    for s, sign in SIDES.items():
        rel, lift = foot[s]
        up = max(0.0, min(1.0, (rel - FOOT_LO) / (1.5 * H)))
        T = Vector((sign * (0.075 + 0.015 * up), WALL + 0.10 + 0.1 * lift, rel))  # 두 발을 몸 가까이 (벌리지 않게)
        ik("tight" + s, "leg" + s, "foot" + s, T, Vector((sign * (0.15 + 0.2 * up), -1.0, 0.25)))
        foot_on_wall(s, 8 - 18 * up)

# ---------------- 몸부림 버티기 (두 손으로 꽉, 발은 허공에서 버둥) ----------------
def pose_shake(t):
    reset()
    two = 2 * math.pi * t
    move_hips(0.04 * math.sin(2 * two), -0.07 + 0.015 * math.sin(4 * two + 1))
    turn("hips", Q((0, 0, 1), 14 * math.sin(2 * two + 0.5)))
    turn("hips", Q((0, 1, 0), 6 * math.sin(2 * two)))
    turn("spine.001", Q((1, 0, 0), 10)); turn("spine", Q((1, 0, 0), 8))
    turn("spine.001", Q((0, 0, 1), -8 * math.sin(2 * two + 0.5)))
    turn("neck", Q((1, 0, 0), 12)); turn("head", Q((1, 0, 0), 10))   # 고개를 숙여 버팀
    turn("head", Q((0, 0, 1), 10 * math.sin(2 * two + 2)))
    for s, sign in SIDES.items():
        T = Vector((sign * 0.13, WALL + 0.045, HAND_HI - 0.03 - (0.04 if s == ".R" else 0.0) + 0.015 * math.sin(4 * two + sign)))
        ik("upper_arm" + s, "fore_arm" + s, "hand" + s, T, Vector((sign * 1.0, 0.3, -0.8)))
        hand_grip(s, 1.25)
    for s, sign in SIDES.items():
        ph = 2 * two + (0 if s == ".L" else 2.2)
        T = Vector((sign * (0.08 + 0.02 * math.sin(ph + 1)), 0.15 + 0.09 * math.sin(ph), 0.10 + 0.10 * max(0.0, math.sin(ph + 0.8))))
        ik("tight" + s, "leg" + s, "foot" + s, T, Vector((sign * 0.15, -1.0, 0.3)))
        foot_on_wall(s, 35 + 15 * math.sin(ph))

def bake(name, frames, fn):
    act = bpy.data.actions.new(name)
    arm.animation_data_create(); arm.animation_data.action = act
    for f in range(frames + 1):
        fn((f % frames) / frames)
        for pb in P:
            pb.keyframe_insert("rotation_quaternion", frame=f)
            if pb.name == "hips": pb.keyframe_insert("location", frame=f)
    print("BAKED", name, frames)
    return act

CLIPS = [("ClimbUp", 72, pose_climb), ("ClimbShake", 60, pose_shake)]
acts = {n: bake(n, fr, fn) for n, fr, fn in CLIPS}

os.makedirs(OUT, exist_ok=True)
root = bpy.data.objects.new("ClimbRoot", None); sc.collection.objects.link(root)
for n, fr, fn in CLIPS:
    arm.animation_data.action = acts[n]
    sc.frame_start, sc.frame_end = 0, fr
    sc.frame_set(0)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, n + ".fbx"), use_selection=False,
        object_types={"ARMATURE", "EMPTY"}, add_leaf_bones=False, apply_scale_options="FBX_SCALE_ALL",
        bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.0)
    print("EXPORTED", n)
bpy.data.objects.remove(root)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, "climb.blend"))

if RENDER:
    for o in meshes:
        for m in o.modifiers: m.show_viewport = True
    bpy.ops.mesh.primitive_plane_add(size=1, location=(0, WALL - 0.004, 0.7), rotation=(math.pi / 2, 0, 0))
    wall = bpy.context.active_object; wall.scale = (0.5, 1.6, 1)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.lens = 50
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.display.shading.light = 'STUDIO'; sc.display.shading.color_type = 'MATERIAL'
    sc.display.shading.show_cavity = True
    sc.render.resolution_x, sc.render.resolution_y = 360, 480
    views = {"back": (0.6, 2.2, 1.0), "side": (2.4, -0.3, 0.9), "front3q": (1.6, -1.5, 0.8)}
    def look(pos, at=Vector((0, -0.05, 0.65))):
        cam.location = pos; cam.rotation_euler = (at - Vector(pos)).to_track_quat('-Z', 'Y').to_euler()
    for n, fr, fn in CLIPS:
        arm.animation_data.action = acts[n]
        steps = [0, fr // 4, fr // 2, 3 * fr // 4]
        for vname, pos in views.items():
            if n == "ClimbShake" and vname == "front3q": continue
            look(Vector(pos))
            wall.hide_render = vname == "front3q"
            for f in steps:
                sc.frame_set(f)
                sc.render.filepath = os.path.join(OUT, "r_%s_%s_%03d.png" % (n, vname, f))
                bpy.ops.render.render(write_still=True)
    print("RENDERED")
