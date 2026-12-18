# C 캐릭터 제자리 착지 클립 만들기 (Blender 5.3). 설명: docs/CHARACTER_C.md "착지 클립"
#   blender -b --python Tools/Blender/build_land.py -- <out_dir> preview               게임처럼 뛰었다 닿는 미리보기 PNG (지금 · 새 동작)
#   blender -b --python Tools/Blender/build_land.py -- Assets/Characters/C export      게임에 넣을 C_land.fbx (그다음 Unity에서 Tools > Player > Set Up Land Clip)
#   blender -b --python Tools/Blender/build_land.py -- <out_dir> check                 발 미끄러짐 · 바닥 묻힘 · 튐
# 뼈대와 IK는 build_ride.py의 앞부분(클립을 읽기 전까지)을 그대로 씀. 캐릭터는 -Y를 보고, 바닥은 z = 0. 단위는 모델 단위(게임에서 x1.4754), 60 fps.
# 열려 있는 Blender(MCP)에서도 됨: LAND_FILE(이 파일 경로) · LAND_ARGS(위 인자 목록)를 넣고 exec.
import os, sys
LAND_LIVE = "LAND_ARGS" in globals()
LAND_FILE = os.path.abspath(LAND_FILE if LAND_LIVE else __file__)
RIDE_FILE = os.path.join(os.path.dirname(LAND_FILE), "build_ride.py"); __file__ = RIDE_FILE
if LAND_LIVE: RIDE_ARGS = LAND_ARGS
OLD_CLIPS = ("Idle", "JumpAir", "Land", "LandMid", "LandDeep")
KEEP_ACTIONS = ["Armature|" + n for n in OLD_CLIPS]
exec(compile(open(RIDE_FILE, encoding="utf-8").read().split("\nfor part in (")[0], RIDE_FILE, "exec"))
exec(compile(open(os.path.join(os.path.dirname(LAND_FILE), "ride_preview.py"), encoding="utf-8").read().split("\nif \"bake\" in OPT")[0].replace("GAP = -WALL", "GAP = 0"), "ride_preview.py", "exec"))

def unit(x): return max(0.0, min(1.0, x))
def old(name, f):
    """지금 게임에 있는 클립의 자세 (0프레임부터, 소수 프레임도 됨)"""
    a = bpy.data.actions["Armature|" + name]; arm.animation_data_create(); arm.animation_data.action = a
    if a.slots: arm.animation_data.action_slot = a.slots[0]
    f = max(0.0, f) + a.frame_range[0]; sc.frame_set(int(f), subframe=f - int(f)); s = snap(); arm.animation_data.action = None
    return s

# 발: 대기 자세의 발을 기준으로, 앞꿈치(발가락 관절)를 축으로 뒤꿈치를 듦. 디딘 동안 앞꿈치가 움직이지 않음
restore(old("Idle", 0)); REST_FOOT = {}
for s in SIDES:
    M, ball = P["foot." + s].matrix.copy(), head("toe." + s); d = ball - M.translation; d.z = 0
    REST_FOOT[s] = M, ball, Vector((-d.y, d.x, 0)).normalized()
def foot_at(s, pitch, shift):
    """pitch = 뒤꿈치를 든 각도(도), shift = 대기 자세에서 옮긴 거리 -> 발 행렬"""
    M, ball, ax = REST_FOOT[s]
    up = Vector((0, 0, 0.024 * math.sin(math.radians(pitch))))   # 발가락이 꺾이지 않으므로 든 만큼 조금 올려 앞꿈치가 바닥에 묻히지 않게
    return Matrix.Translation(ball + up + Vector(shift)) @ Q(ax, pitch).to_matrix().to_4x4() @ Matrix.Translation(-ball) @ M

# ── 제자리 착지 (60 fps, 36프레임). 오른발이 앞에서 체중을 받고 왼발은 뒤에 앞꿈치로 닿음. 몸 → 머리 → 팔 순서로 늦게 가라앉고, 일어나며 왼발을 모아 대기로
FRAMES, BACK, IN = 36, 0.23, 0.045  # 왼발이 대기 자리보다 뒤 · 안쪽에 닿는 거리 (두 발이 한 줄에 가깝게)
READY = dict(hips=(-0.025, 0.035, -0.010), hr=(5, 0, 4), s1=(3, 0, -3), s2=(1, 0, -3), nk=(0, 0), hd=(2, 0, 0), shL=(4,), shR=(4,),
             hL=(0.28, -0.05, 0.72), hR=(-0.29, 0.08, 0.69), pL=(0.8, 0.9, -0.1), pR=(-0.8, 0.9, -0.1), gL=(0, 0.2, 0), gR=(0, 0.3, 0), ck=(6, 0))
STANDING = dict(hips=(-0.038, 0.007, -0.016), hr=(0, 0, 0), s1=(2, 0, 0), s2=(2, 0, 0), nk=(0, 0), hd=(-6, 0, 0), shL=(0,), shR=(0,),
                hL=(0.17, 0.0, 0.56), hR=(-0.23, 0.04, 0.57), pL=(0.8, 1, 0), pR=(-0.8, 1, 0), gL=(0, 0.25, 0), gR=(0, 0.3, 0), ck=(-12, 0))
KEYS = [
    (0, READY),
    (2, dict(hips=(-0.027, 0.045, -0.075), hd=(0, 0, 0))),
    (4, dict(hr=(6, 0, 12), s1=(8, 0, -4), s2=(5, 0, -4), hL=(0.28, -0.10, 0.61), hR=(-0.29, 0.12, 0.59), ck=(8, 0))),
    (6, dict(hips=(-0.032, 0.070, -0.205), hd=(-10, 0, 0))),
    (8, dict(hr=(8, 0, 20), s1=(13, 0, -5), s2=(9, 0, -5), nk=(-5, 0), hL=(0.235, -0.17, 0.46), hR=(-0.28, 0.15, 0.50), shL=(0,), shR=(0,))),
    (9, dict(hips=(-0.033, 0.072, -0.222))),
    (11, dict(hd=(-20, 0, 0), hL=(0.21, -0.19, 0.40), hR=(-0.27, 0.17, 0.47), ck=(-10, 0))),
    (14, dict(hips=(-0.034, 0.066, -0.208), hr=(8, 0, 19), s1=(13, 0, -5), s2=(9, 0, -5), hd=(-25, 0, 0), nk=(-7, 0))),
    (17, dict(hL=(0.205, -0.18, 0.415), hR=(-0.265, 0.16, 0.48))),
    (23, dict(hips=(-0.037, 0.026, -0.075), hr=(4, 0, 8), s1=(8, 0, -2), s2=(5, 0, -2), hd=(-16, 0, 0), nk=(-4, 0))),
    (26, dict(hL=(0.195, -0.08, 0.50), hR=(-0.245, 0.09, 0.53))),
    (30, dict(hips=(-0.038, 0.008, -0.013), hr=(0, 0, 0), s1=(2, 0, 0), s2=(1, 0, 0), hd=(-8, 0, 0), nk=(0, 0))),
    (FRAMES, STANDING)]
FEET = dict(L=([0, 2, 8, 16, 20, 26, 30], [50, 46, 44, 52, 56, 14, 0]), R=([0, 3], [26, 0]))   # 뒤꿈치 각도

class Landing:
    """깊이 amount(0~1)만큼 가라앉는 착지. 세 깊이를 게임이 섞으므로 발이 닿는 자리와 때는 모두 같음"""
    frames = FRAMES
    def __init__(self, name, amount):
        self.name, self.amount, self.tr = name, amount, {}
        for f, d in KEYS:
            for k, v in d.items():
                t = f / FRAMES; flat = [a + (b - a) * sm(t * 1.4) for a, b in zip(READY[k], STANDING[k])]
                self.tr.setdefault(k, []).append((f, tuple(a + (b - a) * amount for a, b in zip(flat, v))))
    def at(self, f):
        v = dict(HOLD, free=True, fL=(0.09, 0.1, 0.1), fR=(-0.07, 0.1, 0.1), qL=(-0.10, -1, 0.1), qR=(-0.05, -1, 0.1), aL=(0, 0), aR=(0, 0))
        v.update({k: tuple(pchip([a for a, _ in t], [b[i] for _, b in t], f) for i in range(len(t[0][1]))) for k, t in self.tr.items()})
        pose(v)
        # 일어나며 대기 자세로: 허리부터, 머리와 팔은 조금 늦게
        s = snap(); to = OLD["idle"]
        for n in s:
            late = 3 if any(k in n for k in ("arm", "hand", "shoulder", "f_", "thumb")) else 1 if n in ("head", "neck") else 0
            w = sm((f - 19 - late) / 14)
            if w > 0: s[n] = (s[n][0].slerp(to[n][0], w), s[n][1].lerp(to[n][1], w))
        restore(s)
        k = unit((f - 17) / 12); step = k * k * (3 - 2 * k)          # 왼발을 들어 모음
        lift = 0.045 * math.sin(math.pi * k) ** 0.9 if 0 < k < 1 else 0.018 * (1 - unit(f / 2))
        for side, shift in (("L", (-IN * (1 - step), BACK * (1 - step), lift)), ("R", (0, 0, 0))):
            M = foot_at(side, pchip(*FEET[side], f), shift)
            ik("tight." + side, "leg." + side, "foot." + side, M.translation, Vector(v["q" + side])); set_rot("foot." + side, M.to_3x3().normalized())
        s = snap(); w = sm((f - 29) / 7)                             # 끝 프레임은 대기의 첫 자세와 똑같음
        return mix(s, to, w)

OLD = {"idle": old("Idle", 0)}
CLIPS = {n: Landing("Land" + n, a) for n, a in (("Light", 0.35), ("Mid", 0.68), ("Deep", 1.0))}
TOUCH = CLIPS["Deep"].at(0)
def air(f):
    """JumpAir: 꼭대기까지는 C.fbx 그대로, 내려오면서 다리를 앞뒤로 나눠 착지 첫 자세로. 더 떨어지면 C.fbx의 흔들림을 얹음"""
    s = mix(old("JumpAir", min(f, 20)), TOUCH, sm((f - 19) / 14))
    if f > 37:
        a, b = old("JumpAir", 37), old("JumpAir", f)
        s = {n: (q @ a[n][0].inverted() @ b[n][0], l + b[n][1] - a[n][1]) for n, (q, l) in s.items()}
    return s

# ---------------------------------------------------------------- 확인
G1 = 2 * 1.5 / 0.35 ** 2; AIR_TIME = 0.35 + math.sqrt(2 * 1.5 / (G1 * 1.6))     # 점프 1.5 m, 꼭대기 0.35초, 내려올 때 중력 1.6배
def height(t): return (G1 * 0.35 * t - G1 * t * t / 2 if t < 0.35 else 1.5 - 0.8 * G1 * (t - 0.35) ** 2) / GAME
def depth(): return unit((G1 * 1.6 * (AIR_TIME - 0.35) - 6) / 6)
def blend3(a, b, c, w): return mix(a, b, w * 2) if w < 0.5 else mix(b, c, w * 2 - 1)
LENGTH = 0.40, 0.60                                                             # 착지 길이 (얕음, 깊음) 초. 지금은 0.28, 0.38
def jump(new):
    out = [(OLD["idle"], 0.0, "대기")] * 14; w = depth(); last = OLD["idle"]
    for n in range(int(AIR_TIME * 60) + 1):
        s = air(n) if new else old("JumpAir", n); out.append((mix(last, s, n / 3.6), height(n / 60), "공중"))
    last = out[-1][0]; T = (LENGTH if new else (0.28, 0.38)); T = T[0] + (T[1] - T[0]) * w
    for n in range(int(T * 60) + 1):
        u = min(1.0, n / 60 / T)
        s = blend3(*(CLIPS[k].at(u * FRAMES) for k in ("Light", "Mid", "Deep")), w) if new else blend3(*(old(k, u * 22) for k in ("Land", "LandMid", "LandDeep")), w)
        out.append((mix(last, s, n / 2.4), 0.0, "착지"))
    return out + [(OLD["idle"], 0.0, "대기")] * (110 - len(out))

def land_scene():
    w, g, cam = scene(); w.hide_render = True; sc.objects["slice"].hide_render = True; g.hide_render = False
    sc.render.resolution_x, sc.render.resolution_y = 420, 460; return cam
def photo(cam, s, z, view, path):
    restore(s); place(Vector((0, 0, PIVOT + z)), Quaternion()); at = Vector((0, 0, 0.62 + 0.55 * z))
    if view == "side": cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.35; at.z = 1.02; cam.location = at + Vector((9, 0, 0))
    else: cam.data.type = 'PERSP'; cam.location = at + (Vector((1.6, -2.7, 0.35)) if view == "front" else Vector((0.95, 3.0, 0.75)))
    cam.rotation_euler = (at - cam.location).to_track_quat('-Z', 'Y').to_euler(); sc.render.filepath = path; bpy.ops.render.render(write_still=True, scene=sc.name)
def land_preview():
    cam = land_scene()
    for tag, new in (("now", False), ("new", True)):
        fr = jump(new); lab = []
        for i in range(0, len(fr), int(OPT.get("step", 1))):
            lab.append("%03d\t%s" % (i, fr[i][2]))
            for v in OPT.get("views", "side,front,back").split(","): photo(cam, fr[i][0], fr[i][1], v, os.path.join(OUT, "%s_%s_%03d.png" % (tag, v, i)))
        open(os.path.join(OUT, tag + "_labels.tsv"), "w", encoding="utf-8").write("\n".join(lab) + "\n")
def land_check():
    """디딘 앞꿈치가 움직이는 거리, 발바닥이 바닥 밑으로 내려간 깊이(대기 자세와의 차이), 한 프레임에 튀는 관절"""
    J = ["hips", "head"] + [a + "." + s for a in ("fore_arm", "hand", "leg", "foot") for s in SIDES]; rep = {}
    for c in CLIPS.values():
        at, ball = [], {"L": [], "R": []}
        for f in range(FRAMES + 1):
            restore(c.at(f)); at.append([head(n) for n in J])
            for s in SIDES:
                if s == "R" or 2 <= f <= 17 or f >= 29: ball[s].append((f, head("toe." + s)))
        slide = {s: round(max((a[1] - b[1]).length for a, b in zip(v, v[1:]) if b[0] == a[0] + 1) * 60 * GAME, 3) for s, v in ball.items()}
        v = [[(b - a).length for a, b in zip(x, y)] for x, y in zip(at, at[1:])]; pop = []
        for i in range(1, len(v) - 1):
            for n, a, b, d in zip(J, v[i - 1], v[i], v[i + 1]):
                if b > 0.02 and b > 1.9 * max(a, d): pop.append("f%d %s %.3f" % (i, n, b))
        end = max((x - y.head).length for x, y in zip(at[-1], [P[n] for n in J])); restore(OLD["idle"])
        rep[c.name] = dict(slide=slide, pops=pop, fastest=round(max(max(r) for r in v) * 60 * GAME, 1), end=round(max((x - head(n)).length for x, n in zip(at[-1], J)), 5))
    print("CHECK", rep); return rep
# ---------------------------------------------------------------- 게임에 넣는 FBX: 네 클립을 한 타임라인에 이어 붙임 (LandClipSetup.cs가 같은 프레임으로 나눔)
PARTS = (("JumpAirStep", 0, 72), ("LandStep", 80, FRAMES), ("LandStepMid", 120, FRAMES), ("LandStepDeep", 160, FRAMES))
def land_export():
    """<out_dir>/C_land.fbx (뼈만). 빈 오브젝트 LandRoot를 같이 넣어 Armature가 뿌리로 합쳐지지 않게 함 -> 뼈 경로가 C.fbx와 같음"""
    poses = []
    for name, start, count in PARTS:
        poses += [poses[-1]] * (start - len(poses)) if poses else []
        for f in range(count + 1): poses.append(air(f) if name == "JumpAirStep" else CLIPS[{"LandStep": "Light", "LandStepMid": "Mid", "LandStepDeep": "Deep"}[name]].at(f))
    if bpy.context.window: bpy.context.window.scene = sc
    root = bpy.data.objects.new("LandRoot", None); sc.collection.objects.link(root)
    use_action(write_action("C_land", [(p, Vector((0, 0, PIVOT)), Quaternion()) for p in poses], root=False)); sc.frame_start, sc.frame_end = 0, len(poses) - 1; sc.frame_set(0)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "C_land.fbx"), use_selection=False, object_types={"ARMATURE", "EMPTY"}, add_leaf_bones=False,
        apply_scale_options="FBX_SCALE_ALL", bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.05)
    bpy.data.objects.remove(root); print("EXPORTED C_land", len(poses))
if "export" in OPT: land_export()
if "preview" in OPT: land_preview()
if "check" in OPT: REPORT = land_check()
