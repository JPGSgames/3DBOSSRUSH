"""C의 전력질주 클립 GunSprint (Assets/Characters/C/C_sprint.fbx). docs/intent/sprint-clip.md

    blender -b --factory-startup --python Tools/Blender/build_sprint.py -- <c-unity 폴더> [fbx=<out.fbx>]
        [render=<폴더>] [views=side_free,front,rear34] [before]

리그 · 손 모양 · 발 접지 계산은 원본 프로젝트(c-unity)의 Tools/gunrun/build_gunrun.py를 불러다 쓰고, 그 파일은
고치지 않습니다. 달리기(GunRunLean)와 같이 0프레임이 왼발 착지, 절반이 오른발 착지라 발 위상은 같고,
한 걸음은 더 길어(2.22 m, 달리기 1.75 m) 땅을 차고 날아가는 시간이 있습니다(접지 3프레임, 체공 11프레임).

몸의 자세는 곡선 식이 아니라 아래의 프레임별 표로 정합니다(붙잡는 자세와 빠르게 넘기는 구간을 프레임마다 적음).

`before`는 비교용: 지금 게임의 모습(GunRunLean을 9.5 m/s에서 1.36배속)을 같은 카메라로 렌더합니다. fbx는 쓰지 않습니다.
"""
import bpy, os, sys, math
from math import sin, cos, pi, radians as D
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:]
CUNITY = os.path.abspath(argv[0])
ARG = dict(a.split("=", 1) if "=" in a else (a, True) for a in argv[1:])
BEFORE = "before" in ARG
FRAMES, SPEED_GAME = 28, 9.5          # 한 주기(두 걸음) 프레임 수, 만든 속도(m/s, 키 1.8 m 기준)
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

# ---------------------------------------------------------------- 전력질주 모양 (모두 임시 값)
# 표는 0프레임 = 왼발 착지인 28프레임. 오른쪽 다리 · 팔은 14프레임 뒤 값을 씀. 각도는 도, 높이는 게임 cm
HALF = FRAMES // 2
CONTACT = 3                          # 접지 프레임 수 (0~3프레임이 땅, 3프레임에 발을 뗌)
LEAN_PELVIS, LEAN_CHEST, LEAN_HEAD = 28.0, 46.0, 12.0
HIPS_DROP, HIPS_BACK = 0.035, 0.016  # 모델 단위
B0 = 0.02                            # 착지 때 발볼이 몸 중심보다 앞선 거리 (달리기 0.26): 몸 뒤에서 밀어냄

STANCE_PITCH = [14, 10, 34, 70]      # 접지 프레임의 발 각도 (+ 발끝이 아래): 앞꿈치로 닿아 발끝까지 밈

# 골반 높이 (한 걸음 14프레임): 착지에 눌렸다가, 차며 빠르게 오르고, 꼭대기에 잠깐 머문 뒤 떨어짐
HIPS_CM = [-0.5, -2.2, -1.0, 1.2, 3.2, 5.0, 6.2, 6.8, 6.6, 5.8, 4.4, 2.8, 1.2, 0.0]
# 가슴 숙임의 변화: 착지에 조금 펴고 날 때 조금 더 숙여, 머리는 골반보다 덜 오르내림
CHEST_ADD = [-1.0, -3.0, -2.0, 0.0, 1.0, 2.0, 2.0, 2.0, 1.0, 1.0, 0.0, 0.0, 0.0, -1.0]
# 어깨 비틀기 (앞으로 나간 팔의 어깨가 따라 나감). 뒤 14프레임은 부호를 뒤집음
CHEST_YAW = [-15, -17, -18, -18, -17, -15, -12, -8, -2, 4, 9, 13, 15, 15]

# 왼 다리, 발을 뗀 뒤 (4~27프레임): 허벅지 (+앞), 무릎 굽힘, 정강이 기준 발목 펴짐
#  4~6  뒤로 쭉 편 자세를 붙잡음 (이때 오른 무릎이 앞에 높이 있음)
#  7~10 뒤꿈치를 엉덩이까지 확 접어 올림
# 11~15 접은 다리를 뒤에서 앞으로 잡아채듯 넘김
# 16~19 무릎을 높이 든 자세를 붙잡음
# 20~27 다리를 펴며 내려 몸 가까이에 찍음
SWING = {
    4: (-36, 16, 34), 5: (-40, 18, 32), 6: (-39, 30, 28), 7: (-35, 58, 22), 8: (-30, 94, 14), 9: (-22, 114, 8),
    10: (-13, 128, 6), 11: (-2, 136, 4), 12: (20, 136, 2), 13: (44, 128, -2), 14: (62, 120, -6), 15: (71, 112, -8),
    16: (75, 104, -10), 17: (79, 98, -10), 18: (78, 93, -10), 19: (74, 86, -8), 20: (68, 74, -6), 21: (62, 60, -4),
    22: (56, 48, -2), 23: (50, 40, 0), 24: (44, 35, 0), 25: (38, 35, 0), 26: (34, 49, 0), 27: (32, 57, 0),
}
TO_STANCE = {25: 0.25, 26: 0.5, 27: 0.75}   # 착지 직전: 발 각도를 착지 각도로

# 왼팔 (가슴 기준 +앞 · -뒤, 팔꿈치 굽힘). 다리보다 2프레임쯤 먼저 끝까지 가서 붙잡음
ARM_SWING = [72, 79, 83, 84, 82, 78, 72, 62, 48, 30, 10, -8, -20, -28, -33, -35, -36, -35, -33, -29, -22, -12,
             0, 16, 33, 48, 60, 68]
ARM_BEND = [92, 96, 98, 98, 96, 94, 90, 88, 78, 68, 62, 62, 66, 72, 76, 80, 82, 82, 80, 76, 70, 66, 66, 72,
            78, 82, 86, 90]
ARM_AWAY = 16.0                                   # 몸에서 벌어짐
GUN_SWING_SCALE, GUN_SWING_SHIFT = 0.74, -6.0     # 총 든 팔은 왼팔보다 조금 작게
GUN_BEND_SCALE = 0.84
GUN_LOW = Vector((0.0, -0.62, -0.78))             # 총구가 향하려는 쪽: 앞 · 아래
GUN_LOW_SHARE, GUN_WRIST_MOST = 0.85, 66.0        # 그쪽으로 손목을 꺾는 비율, 최대 (도)

CM = 0.01 / (1.8 / 1.22)             # 게임 cm → 모델 단위


def at(table, frame):
    """프레임 값 표를 읽음 (표 길이로 돌고, 프레임 사이는 곧게 이음)"""
    n = len(table)
    i = int(math.floor(frame))
    a, b = table[i % n], table[(i + 1) % n]
    return a + (b - a) * (frame - i)


def late(table, u, frames=0.0):
    return at(table, u * FRAMES - frames)


def chest_yaw_at(frame):
    f = frame % FRAMES
    table = CHEST_YAW + [-v for v in CHEST_YAW]
    return at(table, f)


if not BEFORE:
    G["DUTY"] = CONTACT / FRAMES
    G["B0"] = B0
    G["STANCE_PITCH"] = [(k / FRAMES, p) for k, p in enumerate(STANCE_PITCH)]


def trunk(rig, u):
    """골반이 먼저, 가슴 · 머리가 뒤따름"""
    rig.P = {}
    frame = (u % 1.0) * FRAMES
    pelvis_yaw = -0.7 * chest_yaw_at(frame + 1.0)
    pelvis = wrot(pelvis_yaw, LEAN_PELVIS + 0.5 * at(CHEST_ADD, frame), -4 * cos(2 * pi * (u - 0.08)))
    chest_yaw = -2 + chest_yaw_at(frame - 0.5)
    chest_pitch = LEAN_CHEST + at(CHEST_ADD, frame - 1.0)
    chest_roll = 2.5 * cos(2 * pi * (u - 0.16))
    chest = wrot(chest_yaw, chest_pitch, chest_roll)
    head = wrot(-1.0 + 0.12 * chest_yaw_at(frame - 2.0), LEAN_HEAD + 0.4 * at(CHEST_ADD, frame - 2.0),
                2.0 * cos(2 * pi * (u - 0.2)))
    rest = rig.rest["hips"].translation
    hips = Vector((0.010 * cos(2 * pi * (u - 0.11)), rest.y + HIPS_BACK, rest.z - HIPS_DROP + at(HIPS_CM, frame) * CM))
    rig.set_rot("hips", pelvis @ rig.rest["hips"].to_3x3(), hips)
    rig.turn("spine.001", mix(pelvis, chest, 0.5))
    rig.turn("spine", chest)
    rig.turn("neck", mix(chest, head, 0.55))
    rig.turn("head", head)
    return chest_yaw, chest_pitch, chest_roll, chest


def swing_at(frame):
    """발을 뗀 뒤 frame(3~28)의 (허벅지, 무릎, 발목). 3 = 발을 떼는 순간, 28 = 착지: 땅 자세에서 잰 값"""
    keys = dict(SWING)
    keys[CONTACT], keys[FRAMES] = SWING_ENDS[0], SWING_ENDS[1]
    i = int(math.floor(frame))
    a, b = keys[i], keys[min(i + 1, FRAMES)]
    t = frame - i
    return tuple(x + (y - x) * t for x, y in zip(a, b))


SWING_ENDS = [None, None]


def shin_angle(rig, shin, direction):
    s0 = rig.rest[shin].to_3x3().col[1].normalized()
    phi = math.degrees(math.atan2(direction.y, -direction.z) - math.atan2(s0.y, -s0.z))
    return (phi + 180) % 360 - 180


def measure_ends(rig):
    """발을 떼는 순간과 착지 순간의 다리 자세 (땅의 길을 두 뼈 IK로 푼 값): 공중 표와 이어지게"""
    for slot, uu in ((0, CONTACT / FRAMES), (1, 0.0)):
        trunk(rig, uu)
        f, z, p = G["stance"](rig, uu)
        hip = rig.carried("tight.L").translation
        thigh, knee = G["leg_angles"](rig, hip, 0.015 - f, z)
        y, zz = G["ankle_from"](rig, hip, thigh, knee)
        shin = Vector((0.0, -sin(D(thigh - knee)), -cos(D(thigh - knee))))
        SWING_ENDS[slot] = (thigh, knee, p - shin_angle(rig, "leg.L", shin))
    print("CHECK toe-off thigh %.0f knee %.0f, touchdown thigh %.0f knee %.0f" % (SWING_ENDS[0][:2] + SWING_ENDS[1][:2]))


def legs(rig, u, info):
    """땅에서는 발볼이 지나가는 길을 두 뼈 IK로, 공중에서는 표의 관절 각도로"""
    DUTY = G["DUTY"]
    for S, sg, off in (("L", 1, 0.0), ("R", -1, 0.5)):
        uu = (u + off) % 1.0
        x = sg * (0.052 if uu <= DUTY else at([0.054, 0.060, 0.064, 0.062, 0.054], uu * 4))
        thigh, shin = "tight." + S, "leg." + S
        hip = rig.carried(thigh).translation
        grounded = uu <= DUTY + 1e-6
        l1, l2 = rig.length(thigh), rig.length(shin)
        if grounded:          # 발볼이 지나가는 길에 맞춘 두 뼈 IK
            f, z, pitch = G["stance"](rig, uu)
            v = Vector((x, 0.015 - f, z)) - hip
            d = min(max(v.length, abs(l1 - l2) + 1e-4), l1 + l2 - 1e-4)
            axis = v.normalized()
            pole = G["run_pole"](u, sg)
            pole = (pole - axis * pole.dot(axis)).normalized()
            a = (l1 * l1 - l2 * l2 + d * d) / (2 * d)
            knee = hip + axis * a + pole * math.sqrt(max(l1 * l1 - a * a, 0.0))
            end = hip + axis * d
            normal = axis.cross(pole)
            reach = v.length / (l1 + l2)
        else:                 # 표의 관절 각도 그대로 (뒤로 높이 접혀도 무릎이 뒤집히지 않음)
            angle, knee_bend, rel = swing_at(uu * FRAMES)
            lean = (x - hip.x) / (l1 + l2)           # 발이 모이는 쪽으로 조금 기움
            to_knee = Vector((lean, -sin(D(angle)), -cos(D(angle)))).normalized()
            to_end = Vector((lean, -sin(D(angle - knee_bend)), -cos(D(angle - knee_bend)))).normalized()
            knee = hip + to_knee * l1
            end = knee + to_end * l2
            normal = Vector((-1.0, 0.0, 0.0))
            pole = Vector((0.0, -1.0, 0.0))
            reach = (end - hip).length / (l1 + l2)
        if info is not None:
            info.setdefault("reach", []).append(reach)
            if grounded:
                info.setdefault("stance", []).append((round(u, 3), S, round(reach, 3)))
        rig.set_rot(thigh, rig.orient(thigh, knee - hip, pole, normal))
        rig.set_rot(shin, rig.orient(shin, end - knee, pole, normal))
        if not grounded:
            frame = uu * FRAMES
            pitch = shin_angle(rig, shin, (end - knee).normalized()) + rel
            share = at([TO_STANCE.get(k, 0.0) for k in range(FRAMES)] + [1.0], min(frame, FRAMES - 1e-3))
            pitch = pitch * (1 - share) + STANCE_PITCH[0] * share
        toe = min(pitch, 0.0) if grounded else min(pitch, 0.0) + 0.5 * max(pitch, 0.0)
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
    frame = u * FRAMES

    # 빈 왼팔: 어깨 → 위팔 → 아래팔 → 손목 순서로 한 프레임씩 늦게
    lead = at(ARM_SWING, frame + 1.0)
    rig.turn("shoulder.L", chest @ rot3('Z', -(2.0 + 0.11 * lead)) @ rot3('Y', -2.0 - 0.03 * lead))
    arm_chain(rig, "L", chest, at(ARM_SWING, frame), ARM_AWAY, -12.0, at(ARM_BEND, frame - 1.0))
    nat = rig.rot("fore_arm.L") @ rig.rel("fore_arm.L", "hand.L")
    flop = (at(ARM_SWING, frame - 3.0) - at(ARM_SWING, frame - 1.0)) * 0.25
    rig.set_rot("hand.L", nat @ rot3('Y', 8) @ rot3('Z', -flop) @ rot3('X', -4))
    curl(rig, "L", {"index": (50, 72, 46), "middle": (60, 82, 50), "ring": (64, 84, 50), "pinky": (68, 84, 50)})
    thumb(rig, "L", [(0.37, 0.89, 0.25), (0.59, 0.81, -0.02), (0.65, 0.71, -0.27)])

    # 총 든 오른팔: 반 주기 뒤, 총의 무게만큼 아래팔이 더 늦게
    w = frame + HALF
    lead = at(ARM_SWING, w + 1.0)
    rig.turn("shoulder.R", chest @ rot3('Z', 2.0 + 0.09 * lead) @ rot3('Y', 2.0 + 0.03 * lead))
    swing = GUN_SWING_SCALE * at(ARM_SWING, w - 0.5) + GUN_SWING_SHIFT
    bend = GUN_BEND_SCALE * at(ARM_BEND, w - 2.0)
    df = arm_chain(rig, "R", chest, swing, ARM_AWAY + 5.0, -10.0, bend)

    # 총구는 아래팔에서 앞 · 아래로 조금 꺾음, 조준기는 위 · 바깥
    low = GUN_LOW.normalized()
    turn = df.rotation_difference(low)
    angle = math.degrees(turn.angle)
    share = min(GUN_LOW_SHARE, GUN_WRIST_MOST / angle) if angle > 1e-3 else 0.0
    barrel = (Matrix.Rotation(turn.angle * share, 3, turn.axis) @ df if share > 0 else df.copy()).normalized()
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
    measure_ends(rig)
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
    print("CHECK step %.3f m, cycle %d frames, %.2f steps/s, contact %d flight %d frames" % (
        SPEED_GAME * N / 60 / 2, N, 120.0 / N, CONTACT, N // 2 - CONTACT))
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
        for i in range(FRAMES):                    # before도 9.5 m/s의 실시간 60fps로
            frame = i * N / FRAMES
            scn.frame_set(int(frame), subframe=frame - int(frame))
            ground.location.y = (SPEED_GAME / scale * i / 60.0) % tile
            scn.render.filepath = os.path.join(out, "%s_%02d.png" % (view, i))
            bpy.ops.render.render(write_still=True)
    print("RENDER_DONE " + out)
