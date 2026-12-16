"""C의 전력질주 클립 GunSprint (Assets/Characters/C/C_sprint.fbx). docs/intent/sprint-clip.md

    blender -b --factory-startup --python Tools/Blender/build_sprint.py -- <c-unity 폴더> [fbx=<out.fbx>]
        [render=<폴더>] [views=side_free,front,rear34] [before]

리그 · 손 모양 · 발 접지 계산은 원본 프로젝트(c-unity)의 Tools/gunrun/build_gunrun.py를 불러다 쓰고, 그 파일은
고치지 않습니다. 달리기(GunRunLean)와 같이 0프레임이 왼발 착지, 절반이 오른발 착지이고 한 걸음 길이도 같아
(약 1.75 m) 두 클립은 이동 거리에 대한 위상이 어긋나지 않습니다.

`before`는 비교용: 지금 게임의 모습(GunRunLean을 9.5 m/s에서 1.36배속)을 같은 카메라로 렌더합니다. fbx는 쓰지 않습니다.
"""
import bpy, os, sys, math
from math import sin, cos, pi, radians as D
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:]
CUNITY = os.path.abspath(argv[0])
ARG = dict(a.split("=", 1) if "=" in a else (a, True) for a in argv[1:])
BEFORE = "before" in ARG
FRAMES, SPEED_GAME = 22, 9.5          # 한 주기(두 걸음) 프레임 수, 만든 속도(m/s, 키 1.8 m 기준)
RUN_FRAMES, RUN_SPEED = 30, 7.0       # 달리기 GunRunLean
CLIP = "GunSprint"

# ---------------------------------------------------------------- build_gunrun.py를 main() 없이 불러옴
gunrun = os.path.join(CUNITY, "Tools", "gunrun", "build_gunrun.py")
with open(gunrun, encoding="utf-8") as f:
    source = f.read().rstrip()
assert source.endswith("main()"), "build_gunrun.py의 끝이 바뀌었습니다"
options = ["newmodel", "src=" + os.path.join(CUNITY, "Tools", "gunrun", "source", "C_new.fbx"), "nocheck"]
options += (["runcycle=%d" % RUN_FRAMES, "runspeed=%g" % RUN_SPEED, "runform=lean"] if BEFORE
            else ["runcycle=%d" % FRAMES, "runspeed=%g" % SPEED_GAME])
sys.argv = [sys.argv[0], "--"] + options
G = {"__file__": gunrun, "__name__": "gunrun"}
exec(compile(source[:-len("main()")], gunrun, "exec"), G)

wrot, rot3, mix = G["wrot"], G["rot3"], G["mix"]
wave, cyc, linger, span, sprung = G["wave"], G["cyc"], G["linger"], G["span"], G["sprung"]

# ---------------------------------------------------------------- 전력질주 모양 (모두 임시 값, 도 · 모델 단위)
LEAN_PELVIS, LEAN_CHEST, LEAN_HEAD = 30.0, 49.0, 12.0
HIPS_DROP, HIPS_BACK = 0.074, 0.022
B0 = 0.19   # 착지 때 발볼이 몸 중심보다 앞선 거리. 작을수록 몸 뒤에서 밀어냄 (달리기 0.26)

# 앞꿈치로 닿아 뒤꿈치를 바닥에 붙이지 않고 발끝까지 밀어냄 (접지 구간의 0~1에 가까운 시각, 발 각도)
STANCE = [(0.0, 16), (0.03, 10), (0.07, 13), (0.11, 30), (0.145, 54), (0.18, 76)]
# 공중의 다리: (주기 시각, 허벅지 각도 +앞, 무릎 굽힘). 찬 다리는 뒤로 곧게 뻗었다가 뒤꿈치를 엉덩이까지 접고
# 무릎을 높이 올려 앞으로 가져옴
THIGH = [(0.26, -32), (0.35, -22), (0.46, 12), (0.58, 52), (0.70, 66), (0.81, 52), (0.91, 38)]
KNEE = [(0.26, 30), (0.35, 84), (0.46, 132), (0.58, 128), (0.70, 106), (0.81, 74), (0.91, 60)]
BOUNCE = 0.85   # 달리기의 골반 오르내림에 곱함
LIFT, LIFT_FROM = 0.022, 0.84

# 팔: (자기 팔이 가장 앞에 오는 때를 0.24로 본 시각, 값). 가슴 기준 앞(+) · 뒤(-) 흔들기와 팔꿈치 굽힘
ARM_SWING = [(0.03, 30), (0.13, 65), (0.24, 79), (0.36, 63), (0.50, 24), (0.62, -12), (0.74, -30), (0.88, -10)]
ARM_BEND = [(0.03, 84), (0.24, 98), (0.50, 86), (0.62, 68), (0.74, 62), (0.88, 72)]
ARM_AWAY = 16.0                  # 몸에서 벌어짐
GUN_SWING_SCALE, GUN_SWING_SHIFT = 0.64, -6.0     # 총 든 팔은 왼팔보다 조금 작게
GUN_BEND_SCALE = 0.98
GUN_LOW = Vector((0.0, -0.82, -0.57))             # 총구가 향하려는 쪽: 앞 · 아래
GUN_LOW_SHARE, GUN_WRIST_MOST = 0.75, 58.0         # 그쪽으로 손목을 꺾는 비율, 최대 (도)

if not BEFORE:
    G["LEAN_PELVIS"] = LEAN_PELVIS          # swing_ends · stance가 읽는 값들
    G["B0"] = B0
    G["STANCE_PITCH"] = [(G["on_stance"](a), p) for a, p in STANCE]
    G["THIGH"] = [(G["on_swing"](a), d) for a, d in THIGH]
    G["KNEE"] = [(G["on_swing"](a), d) for a, d in KNEE]

    SECONDS = FRAMES / 60.0
    BASE_BOUNCE = G["PELVIS_BOUNCE"]
    G["PELVIS_BOUNCE"] = [(a, v * BOUNCE) for a, v in BASE_BOUNCE]
    MEAN = sum(v for _, v in G["PELVIS_BOUNCE"]) / len(BASE_BOUNCE)

    def give(u):
        """착지가 몸을 눌러 내린 정도: 아래 +1, 위 -1"""
        return (MEAN - cyc(G["PELVIS_BOUNCE"], u, 0.5)) / (0.0174 * BOUNCE)

    NOD = sprung(give, SECONDS, 6.0, 0.45)
    NOD_HEAD = sprung(give, SECONDS, 4.6, 0.35)
    LIMP = sprung(give, SECONDS, 3.8, 0.30)


def trunk(rig, u):
    """골반 → 가슴 → 머리 순서로 늦게 따라감"""
    rig.P = {}
    bounce = cyc(G["PELVIS_BOUNCE"], u, 0.5)
    pelvis = wrot(9 * wave(linger(u, 0.34, 0.40), 0.34), LEAN_PELVIS + 1.5 * wave(u, 0.08, 2), -4 * wave(u, 0.10))
    chest_yaw = -3 - 10 * wave(linger(u - 0.02, 0.24, 0.40), 0.24)     # 앞으로 나간 팔의 어깨가 따라 나감
    chest_pitch = LEAN_CHEST + 2.6 * NOD(u - 0.04)
    chest_roll = 2.6 * wave(u - 0.05, 0.12)
    chest = wrot(chest_yaw, chest_pitch, chest_roll)
    head = wrot(-1.0 - 2.0 * wave(u - 0.07, 0.28), LEAN_HEAD + 2.4 * NOD_HEAD(u - 0.08), 2.0 * wave(u - 0.11, 0.18))
    rest = rig.rest["hips"].translation
    at = Vector((0.010 * wave(u, 0.11), rest.y + HIPS_BACK, rest.z - HIPS_DROP + bounce))
    rig.set_rot("hips", pelvis @ rig.rest["hips"].to_3x3(), at)
    rig.turn("spine.001", mix(pelvis, chest, 0.5))
    rig.turn("spine", chest)
    rig.turn("neck", mix(chest, head, 0.55))
    rig.turn("head", head)
    return chest_yaw, chest_pitch, chest_roll, chest


def legs(rig, u, info):
    """달리기와 같은 두 뼈 IK: 땅에서는 발볼이 지나가는 길, 공중에서는 관절 각도"""
    DUTY, on_swing = G["DUTY"], G["on_swing"]
    for S, sg, off in (("L", 1, 0.0), ("R", -1, 0.5)):
        uu = (u + off) % 1.0
        path, p, w, rel, follow = G["foot_curve"](rig, uu, rig.ends[S])
        x = sg * cyc([(0.0, 0.050), (DUTY, 0.054), (on_swing(0.50), 0.064), (on_swing(0.75), 0.060)], uu)
        thigh, shin = "tight." + S, "leg." + S
        hip = rig.carried(thigh).translation
        ankle = Vector((x, 0.015 - path[1], path[2])) if path[0] == "stance" \
            else Vector((x, *G["ankle_from"](rig, hip, path[1], path[2])))
        if uu > LIFT_FROM:   # 착지 직전에 앞으로 가며 바닥을 스치지 않게 발목을 살짝 들었다가 내려놓음 (양 끝 기울기 0)
            ankle.z += LIFT * sin(pi * (uu - LIFT_FROM) / (1.0 - LIFT_FROM)) ** 2
        l1, l2 = rig.length(thigh), rig.length(shin)
        v = ankle - hip
        d = min(max(v.length, abs(l1 - l2) + 1e-4), l1 + l2 - 1e-4)
        if info is not None:
            info.setdefault("reach", []).append(v.length / (l1 + l2))
            if path[0] == "stance":
                info.setdefault("stance", []).append((round(u, 3), S, round(v.length / (l1 + l2), 3)))
        axis = v.normalized()
        pole = G["run_pole"](u, sg)
        pole = (pole - axis * pole.dot(axis)).normalized()
        a = (l1 * l1 - l2 * l2 + d * d) / (2 * d)
        knee = hip + axis * a + pole * math.sqrt(max(l1 * l1 - a * a, 0.0))
        end = hip + axis * d
        normal = axis.cross(pole)
        rig.set_rot(thigh, rig.orient(thigh, knee - hip, pole, normal))
        rig.set_rot(shin, rig.orient(shin, end - knee, pole, normal))
        sd = (end - knee).normalized()
        s0 = rig.rest[shin].to_3x3().col[1].normalized()
        phi = math.degrees(math.atan2(sd.y, -sd.z) - math.atan2(s0.y, -s0.z))
        phi = (phi + 180) % 360 - 180
        pitch = p * (1 - w) + (phi + rel) * w
        toe = min(p, 0.0) if uu <= DUTY else min(p, 0.0) * (1 - follow) + (pitch * 0.9) * follow
        rig.turn("foot." + S, wrot(sg * 5, pitch))
        rig.turn("toe." + S, wrot(sg * 5, toe))
        rig.turn("toe." + S + ".001", wrot(sg * 5, toe))


def arm_chain(rig, S, chest, swing, away, inward, bend):
    """위팔 · 아래팔을 가슴 기준 흔들기 각도로 놓고 아래팔 방향을 돌려줌. 팔꿈치는 앞으로 접힘"""
    sg = 1 if S == "L" else -1
    Q = chest @ rot3('X', -swing) @ rot3('Y', -sg * away)
    du = Q @ Vector((0, 0, -1))
    pole = Q @ rot3('Z', -sg * inward) @ Vector((0, -1, 0))
    pole = (pole - du * pole.dot(du)).normalized()
    df = du * cos(D(bend)) + pole * sin(D(bend))
    rig.set_rot("upper_arm." + S, rig.orient("upper_arm." + S, du, pole))
    rig.set_rot("fore_arm." + S, rig.orient("fore_arm." + S, df, du * -sin(D(bend)) + pole * cos(D(bend))))
    return df


def arms(rig, u, chest):
    curl, thumb = G["curl"], G["thumb"]
    limp = LIMP(u)

    # 빈 왼팔: 어깨 → 위팔 → 아래팔 → 손목 순서로 늦게
    shoulder = cyc(ARM_SWING, u + 0.02)
    v = linger(u - 0.03, 0.24, 0.30)
    e = linger(u - 0.08, 0.24, 0.20)
    rig.turn("shoulder.L", chest @ rot3('Z', -(2.0 + 0.11 * shoulder)) @ rot3('Y', -2.0 - 0.02 * shoulder + 4.0 * limp))
    arm_chain(rig, "L", chest, cyc(ARM_SWING, v), ARM_AWAY, -5.0 + 4.0 * wave(v, 0.24), cyc(ARM_BEND, e) - 5.0 * limp)
    nat = rig.rot("fore_arm.L") @ rig.rel("fore_arm.L", "hand.L")
    flop = 1.5 * cyc(G["L_WRIST"], u - 0.14) + 7.0 * limp
    rig.set_rot("hand.L", nat @ rot3('Y', 8) @ rot3('Z', -flop) @ rot3('X', -4))
    c = 4 * wave(u, 0.20)
    curl(rig, "L", {"index": (50 + c, 72 + c, 46), "middle": (60 + c, 82 + c, 50),
                    "ring": (64 + c, 84 + c, 50), "pinky": (68 + c, 84 + c, 50)})
    thumb(rig, "L", [(0.37, 0.89, 0.25), (0.59, 0.81, -0.02), (0.65, 0.71, -0.27)])

    # 총 든 오른팔: 반대 박자. 총의 무게로 왼팔보다 반 박자 더 늦게
    w = u + 0.5
    shoulder = cyc(ARM_SWING, w)
    v = linger(w - 0.05, 0.24, 0.30)
    e = linger(w - 0.11, 0.24, 0.20)
    rig.turn("shoulder.R", chest @ rot3('Z', 2.0 + 0.09 * shoulder) @ rot3('Y', 2.0 + 0.02 * shoulder - 4.0 * limp))
    swing = GUN_SWING_SCALE * cyc(ARM_SWING, v) + GUN_SWING_SHIFT
    bend = GUN_BEND_SCALE * cyc(ARM_BEND, e) + 6.0 * LIMP(u - 0.03)
    df = arm_chain(rig, "R", chest, swing, ARM_AWAY + 2.0, -5.0, bend)

    # 총구는 아래팔에서 앞 · 아래로 조금 꺾음, 조준기는 위 · 바깥
    low = GUN_LOW.normalized()
    turn = df.rotation_difference(low)
    angle = math.degrees(turn.angle)
    share = min(GUN_LOW_SHARE, GUN_WRIST_MOST / angle) if angle > 1e-3 else 0.0
    barrel = Matrix.Rotation(turn.angle * share, 3, turn.axis) @ df if share > 0 else df.copy()
    barrel = (rot3('X', -5.0 * LIMP(u - 0.07)) @ barrel).normalized()
    out = G["R_SIGHTS_OUT"] * 0.6
    up = Vector((-sin(D(out)), 0.05, cos(D(out))))
    up = (up - barrel * up.dot(barrel)).normalized()
    H = Matrix((barrel.cross(up), barrel, up)).transposed()
    Rf = rig.rot("fore_arm.R")
    Hn = Rf @ rig.rel("fore_arm.R", "hand.R")
    q = (H @ Hn.transposed()).to_quaternion()
    twist = 2 * math.atan2(Vector((q.x, q.y, q.z)).dot(df), q.w)
    twist = (twist + pi) % (2 * pi) - pi
    rig.set_rot("fore_arm.R", Matrix.Rotation(twist * 0.62, 3, df) @ Rf)
    rig.set_rot("hand.R", H)
    curl(rig, "R", {"index": (0, 45, 27), "middle": (42, 65, 42), "ring": (48, 69, 43), "pinky": (44, 64, 38)})
    thumb(rig, "R", [(-0.68, 0.36, 0.64), (-0.60, 0.75, 0.29), (-0.28, 0.95, 0.14)])
    rig.P["gun.R"] = rig.carried("gun.R")


def pose(rig, u, info=None):
    _, _, _, chest = trunk(rig, u)
    legs(rig, u, info)
    arms(rig, u, chest)
    # 머리카락 (게임에서는 CCostumeSprings가 움직임, 미리보기용)
    styles = {"hair-back": (20.0, 4.0), "hair-side": (9.0, 2.5), "hair-front": (3.0, 1.5), "hair-babo": (9.0, 7.0)}
    for b in G["hair_chains"](rig):
        base, amp = next(v for k, v in styles.items() if b.name.startswith(k))
        chain, i = b, 0
        while chain is not None and not chain.name.endswith("_end"):
            angle = base * (0.8 if i == 0 else 1.0) + amp * wave(u, 0.36 + 0.055 * i, 2) + 1.5 * wave(u, 0.2 + 0.05 * i)
            rig.set_rot(chain.name, rot3('X', angle) @ rig.carried(chain.name).to_3x3())
            chain = chain.children[0] if chain.children else None
            i += 1
    return rig


# ---------------------------------------------------------------- 굽기 · 내보내기 · 렌더
if BEFORE:
    G["apply_form"]()
arm, meshes = G["load"]()
G["materials"]()
gun = G["build_gun"](arm)
rig = G["Rig"](arm)
if BEFORE:
    N, poser = RUN_FRAMES, G["pose"]
    rig.ends = G["swing_ends"](rig)
else:
    N, poser = FRAMES, pose
    G["trunk"] = trunk
    rig.ends = G["swing_ends"](rig)
act, info, keys = G["bake"](arm, rig, CLIP, N, poser)

if not BEFORE:
    # 발볼이 바닥을 딛는 동안 땅에 대해 멈춰 있는지 (이동한 거리를 더해서 잼), 다리를 다 편 정도
    speed = G["SPEED"]
    worst = 0.0
    for S in "LR":
        prev = None
        for i in range(400):
            u = i / 400.0
            uu = (u + (0.5 if S == "R" else 0.0)) % 1.0
            if uu > G["DUTY"]:
                prev = None
                continue
            trunk(rig, u)
            f, z, p = G["stance"](rig, uu)
            f0, z0 = G["ankle_to_ball"](rig)
            ball = f + f0 * cos(D(p)) + z0 * sin(D(p)) + speed * G["T"] * uu
            if prev is not None:
                worst = max(worst, abs(ball - prev))
            prev = ball
    print("CHECK planted ball drift %.4f mm, leg reach max %.3f (stance max %.3f)" % (
        worst * G["GAME_SCALE"] * 1000, max(info["reach"]), max(r for _, _, r in info["stance"])))
    print("CHECK step %.3f m, cycle %d frames, %.2f steps/s" % (
        SPEED_GAME * N / 60 / 2, N, 120.0 / N))
    if "fbx" in ARG:
        path = os.path.abspath(ARG["fbx"])
        G["export_fbx"](arm, [], [(act, N)], path)
        print("FBX " + path)

if "render" in ARG:
    out = os.path.abspath(ARG["render"])
    os.makedirs(out, exist_ok=True)
    G["stage"]()
    G["use"](arm, act)
    G["outline"](meshes + [gun])
    arm.hide_set(True)
    scn = bpy.context.scene
    scn.eevee.taa_render_samples = 16
    ground = bpy.data.objects["ground"]
    ground.animation_data_clear()
    tile = 2.0 * G["SPEED"] * G["T"] / 8          # 바닥 무늬 한 반복
    scale = G["GAME_SCALE"]
    for view in ARG.get("views", "side_free,front,rear34").split(","):
        scn.camera = bpy.data.objects["cam_" + view]
        for i in range(FRAMES):                    # before도 9.5 m/s의 실시간 60fps로: 30프레임을 22장에
            frame = i * N / FRAMES
            scn.frame_set(int(frame), subframe=frame - int(frame))
            ground.location.y = (SPEED_GAME / scale * i / 60.0) % tile
            scn.render.filepath = os.path.join(out, "%s_%02d.png" % (view, i))
            bpy.ops.render.render(write_still=True)
    print("RENDER_DONE " + out)
