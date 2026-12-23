# C 캐릭터 빔 쏘기 클립 만들기 (Blender 5.3). 설명: docs/CHARACTER_C.md "빔 쏘기 클립"
#   blender -b --python Tools/Blender/build_beam.py -- <out_dir> preview [only=0,29,43,...] [views=game,front,side,sideR,back] [w=480] [h=480]   프레임별 PNG
#   blender -b --python Tools/Blender/build_beam.py -- Assets/Resources/Beam export                                                          게임에 넣을 BeamShot.fbx
#   blender -b --python Tools/Blender/build_beam.py -- <out_dir> check                                                                       발 미끄러짐 · 튐 · 손목
# 총을 가슴께로 끌어안아 기운을 모으고, 왼발을 내디디며 두 손으로 내밀어 빔의 힘을 버팀. 빔이 끊기면 총구가 튀어 오르고, 총을 거두며 대기 자세로 돌아옴.
# 원칙: (1) 골반 → 가슴 → 팔 순서로 늦게 떠나고 늦게 도착함: 채널마다 키 프레임이 어긋나 있음.
#   (2) 흔들림은 손으로 넣지 않음. 빔이 총을 미는 힘(pressure)을 정하고, 팔 · 가슴 · 골반 · 머리가 서로 다른 용수철로 밀려났다 돌아오게 계산함.
#   (3) 힘이 불쑥 세지는 순간(SURGE)마다 몸이 밀리고 발이 바닥에서 조금 미끄러짐. 그래서 2초를 버티는 동안 멈춘 구간이 없음.
# 뼈대와 IK는 build_ride.py의 앞부분을, 그림은 ride_preview.py의 앞부분을 그대로 씀. 캐릭터는 -Y를 보고, 왼쪽이 +X. 단위는 모델 단위(게임에서 x1.4754), 60 fps.
# 클립은 정면 수평으로 쏨. 위아래로 겨누는 것은 게임(BeamPose)이 허리와 두 팔을 굽혀 맞춤.
import os, sys, random
BEAM_FILE = os.path.abspath(__file__); HERE_BEAM = os.path.dirname(BEAM_FILE)
RIDE_FILE = os.path.join(HERE_BEAM, "build_ride.py"); __file__ = RIDE_FILE
KEEP_ACTIONS = ("Armature|AimHold",)     # 두 손으로 총을 잡은 모양을 여기서 가져옴
exec(compile(open(RIDE_FILE, encoding="utf-8").read().split("\nfor part in (")[0], RIDE_FILE, "exec"))
exec(compile(open(os.path.join(HERE_BEAM, "ride_preview.py"), encoding="utf-8").read().split("\nif \"bake\" in OPT")[0].replace("GAP = -WALL", "GAP = 0"), "ride_preview.py", "exec"))

# 게임 코드(BeamPose.cs)와 같은 값 (프레임)
CHARGE, FIRE, STOP, END = 72, 120, 242, 316   # 다 모음, 발사, 빔이 끊김, 끝

def unit(x): return max(0.0, min(1.0, x))
restore(IDLE)
IDLE_M = {pb.name: pb.matrix.copy() for pb in P}; IDLE_FEET = {s: IDLE_M["foot." + s] for s in SIDES}; IDLE_TOE = {s: rot("toe." + s) for s in SIDES}; IDLE_HEAD = rot("head")
IDLE_KNEE = {s: (head("leg." + s) - (head("tight." + s) + head("foot." + s)) / 2) for s in SIDES}
IDLE_POLE = {s: tuple((head("fore_arm." + s) - (head("upper_arm." + s) + head("hand." + s)) / 2).normalized()) for s in SIDES}
IDLE_HAND = {s: rot("hand." + s).to_quaternion() for s in SIDES}
LEFT_FINGERS = [pb.name for pb in P if pb.name.endswith(".L") and pb.name.startswith(("f_", "thumb", "palm"))]
IDLE_FING = {n: P[n].rotation_quaternion.copy() for n in LEFT_FINGERS}
REACH_L = (head("fore_arm.L") - head("upper_arm.L")).length + (head("hand.L") - head("fore_arm.L")).length
GUN_IN_HAND = rot("hand.R").inverted() @ rot("gun.R")
def hand_axes(s):
    """손가락이 뻗은 쪽, 새끼 → 검지 쪽"""
    f = head("f_middle.01." + s) - head("hand." + s); a = head("f_index.01." + s) - head("f_pinky.01." + s)
    return f.normalized(), (a - f.normalized() * a.dot(f.normalized())).normalized()
F0, A0 = hand_axes("L"); H0, R0 = head("hand.L"), head("hand.R")
G0 = rot("gun.R") @ Vector((0, 1, 0)); U0 = rot("gun.R") @ Vector((0, 0, -1))
F0, A0 = map(tuple, hand_axes("L")); H0, R0 = tuple(head("hand.L")), tuple(head("hand.R"))
restore(from_action("AimHold", 0))       # 두 손 조준: 총 든 손을 기준으로 한 왼손의 자리 · 방향, 손가락, 팔꿈치 쪽
GRIP = P["hand.R"].matrix.inverted() @ P["hand.L"].matrix; GRIP_FING = {n: P[n].rotation_quaternion.copy() for n in LEFT_FINGERS}
GRIP_POLE = (head("fore_arm.L") - (head("upper_arm.L") + head("hand.L")) / 2).normalized()
arm.animation_data_clear(); restore(IDLE)
TL, TR = tuple(IDLE_M["toe.L"].translation)[:2], tuple(IDLE_M["toe.R"].translation)[:2]
E, PR, PL = STOP, IDLE_POLE["R"], IDLE_POLE["L"]

# 채널마다 따로 (프레임, 값). 같은 프레임에 모두 모이지 않게 어긋나게 둠
KEYS = dict(
    # 골반 옮김: 오른발에 실어 감았다가, 왼발로 옮기며 낮아짐. 쏘는 동안 차츰 더 낮고 앞으로
    hips=[(0,(0,0,0)),(16,(-.018,.022,-.014)),(28,(-.012,.018,-.034)),(43,(.002,-.040,-.036)),(56,(0,-.032,-.048)),(CHARGE, (0,-.030,-.050)),(FIRE,(0,-.028,-.055)),(FIRE+30,(0,-.058,-.066)),(FIRE+66,(.004,-.066,-.074)),(E,(-.002,-.080,-.090)),(E+16,(-.004,-.040,-.036)),(E+36,(-.004,-.010,-.014)),(E+60,(0,0,0))],
    # 골반 돌림 (Z, Y, X)
    hr=[(0,(0,0,0)),(18,(-13,0,0)),(29,(-19,0,3)),(43,(-5,0,6)),(56,(-8,0,7)),(FIRE,(-9,0,7)),(FIRE+28,(-9,0,11)),(E,(-9,0,11)),(E+18,(-8,0,3)),(E+60,(0,0,0))],
    # 허리 (X, Y, Z). x + = 앞으로 숙임
    s1=[(0,(0,0,0)),(20,(3,0,-4)),(31,(4,0,-6)),(47,(4,0,-1)),(60,(5,0,-2)),(FIRE,(6,0,-2)),(FIRE+28,(12,0,-2)),(FIRE+66,(14,0,-3)),(E,(18,0,-1)),(E+20,(-1,0,-3)),(E+64,(0,0,0))],
    # 가슴
    s2=[(0,(0,0,0)),(22,(4,0,-4)),(33,(5,0,-6)),(48,(3,0,-1)),(62,(4,0,-2)),(FIRE,(5,0,-2)),(FIRE+28,(7,0,-2)),(E,(7,0,-2)),(E+22,(-2,0,-3)),(E+66,(0,0,0))],
    # 머리 (세상 기준): 눈은 늘 겨눈 곳
    hw=[(0,(0,0,0)),(10,(-2,0,2)),(28,(9,2,-4)),(44,(3,0,0)),(FIRE,(6,0,0)),(FIRE+30,(9,0,0)),(E,(9,0,0)),(E+16,(-6,0,-2)),(E+40,(2,0,0)),(E+66,(0,0,0))],
    # 어깨 (들기, 뒤로 +)
    shR=[(0,(0,0)),(26,(6,4)),(43,(4,-12)),(FIRE,(5,-9)),(E,(7,-7)),(E+24,(3,-2)),(E+60,(0,0))], shL=[(0,(0,0)),(28,(3,2)),(43,(2,10)),(FIRE,(3,8)),(E,(6,7)),(E+30,(0,0)),(E+60,(0,0))],
    # 발 (발가락 자리 x · y, 돌림, 뒤꿈치 들기, 띄움): 왼발을 내디디고 오른발은 발끝으로 버팀
    fL=[(0,TL+(0,0,0)),(27,TL+(0,4,0)),(34,(.078,-.095,3,14,.030)),(41,(.075,-.170,5,-4,.004)),(44,(.075,-.172,5,0,0)),(E+20,(.075,-.172,5,0,0)),(E+25,(.076,-.150,5,16,.008)),(E+32,(.078,-.080,3,10,.026)),(E+40,TL+(0,0,.003)),(E+43,TL+(0,0,0))],
    fR=[(0,TR+(0,0,0)),(26,TR+(0,2,0)),(33,(-.090,.060,-10,16,.018)),(44,(-.112,.150,-26,18,.004)),(50,(-.115,.155,-28,20,0)),(E+34,(-.115,.155,-28,22,0)),(E+41,(-.095,.080,-14,26,.022)),(E+50,TR+(-2,4,.003)),(E+54,TR+(0,0,0))],
    # 무릎을 안으로 모음
    knee=[(0,(0,)),(44,(.05,)),(E,(.05,)),(E+50,(0,))],
    # 총 든 손의 자리
    r=[(0,R0),(14,(-.200,-.040,.640)),(28,(-.062,-.118,.775)),(34,(-.058,-.132,.792)),(43,(-.045,-.252,.826)),(52,(-.045,-.232,.816)),(CHARGE, (-.045,-.226,.812)),(FIRE,(-.045,-.214,.808)),(FIRE+30,(-.045,-.268,.806)),(FIRE+66,(-.045,-.288,.796)),(E,(-.045,-.318,.780)),(E+8,(-.050,-.305,.815)),(E+20,(-.090,-.195,.905)),(E+30,(-.125,-.170,.880)),(E+46,(-.205,-.090,.680)),(E+62,R0)],
    # 팔꿈치 쪽
    rp=[(0,PR),(28,(-.8,.3,-.5)),(E+24,(-.8,.3,-.6)),(E+62,PR)],
    # 총 든 손의 방향: gi = 대기 자세에 가까운 정도, g = 총구 (왼쪽 +, 위 +)
    gi=[(0,(1,)),(20,(0,)),(E+30,(0,)),(E+62,(1,))], g=[(0,(-40,-50,0)),(16,(-14,-6,0)),(29,(6,46,0)),(35,(4,38,0)),(44,(0,-3,0)),(53,(0,0,0)),(E,(0,0,0)),(E+8,(0,14,0)),(E+20,(-2,48,0)),(E+30,(-8,40,0)),(E+46,(-34,-24,0)),(E+62,(-66,-52,0))],
    # 왼손이 총을 감싼 정도 (AimHold 클립의 잡은 모양)
    two=[(0,(0,)),(14,(0,)),(30,(1,)),(E+10,(1,)),(E+26,(0,))], li=[(0,(1,)),(18,(0,)),(E+30,(0,)),(E+58,(1,))],
    l=[(0,H0),(16,(.085,-.105,.690)),(28,(.0,-.130,.780)),(E+10,(.0,-.20,.83)),(E+26,(.080,-.165,.720)),(E+42,(.120,-.060,.600)),(E+58,H0)], lf=[(0,F0),(16,(-.35,-.75,.45)),(E+26,(-.1,-.75,-.4)),(E+58,F0)], la=[(0,A0),(16,(-.3,.3,.9)),(E+26,(-.75,-.2,.4)),(E+58,A0)],
    lp=[(0,PL),(26,(.8,.3,-.6)),(E+20,(.8,.3,-.6)),(E+58,PL)], curl=[(0,(.35,0)),(E+26,(.30,2)),(END,(.35,0))])

# ───────────────────────── 빔이 미는 힘 ─────────────────────────
SURGE = ((36, .55), (70, .75), (98, .95))   # (발사 뒤 프레임, 세기)
def pressure():
    """빔이 총을 뒤로 미는 힘 (1 = 유지할 때의 평균). 터져 나올 때 세고, 유지하는 동안 고르지 않으며, 끊기면 0"""
    r = random.Random(4); knots = [r.uniform(-1, 1) for _ in range(200)]; out = []
    for i in range(END * 4 + 1):
        f = i / 4; t = f - FIRE
        if t < 0: out.append(0.0); continue
        k = f / 7.0; j = int(k); u = k - j; u = u * u * (3 - 2 * u); n = knots[j] * (1 - u) + knots[j + 1] * u
        F = min(1, t / 1.5) * (1 + 1.1 * math.exp(-t / 5.0) + 0.16 * n)
        for a, big in SURGE: u2 = (t - a) / 4.0; F += big * u2 * math.exp(1 - u2) if u2 > 0 else 0   # 빔이 불쑥 세지는 순간: 몸이 밀리고 발이 미끄러짐
        if f > STOP: F *= max(0, 1 - (f - STOP) / 9)
        out.append(F)
    return out
FORCE = pressure()
def spring(hz, zeta):
    """그 힘에 밀리는 부위 하나. 1 = 힘과 버티는 힘이 비긴 자리"""
    w = 2 * math.pi * hz; x = v = 0.0; dt = 1 / 240; out = []
    for i, F in enumerate(FORCE):
        if i % 4 == 0: out.append(x)
        v += (w * w * (F - x) - 2 * zeta * w * v) * dt; x += v * dt
    return out
ARM, CHEST, HIP, HEADX = spring(4.2, 0.42), spring(2.6, 0.5), spring(1.8, 0.62), spring(3.0, 0.45)
def slip(f):   # 발이 바닥에서 밀리는 거리: 터질 때 크게, 그 뒤로는 버티다 조금씩
    t = max(0, min(f, STOP) - FIRE); return 0.055 * (1 - math.exp(-t / 7)) + sum(0.026 * big * (1 - math.exp(-max(0, t - a - 4) / 5)) for a, big in SURGE)
GIVE = dict(arm=.030, lift=.022, up=4.0, chest=9.0, hip=.036)   # 부위마다 밀리는 정도

def flow(keys, i, x):
    """키 사이를 넘치지 않는 곡선으로 이음"""
    xs = [k for k, _ in keys]; ys = [v[i] for _, v in keys]; n = len(xs)
    if n == 1: return ys[0]
    x = max(xs[0], min(xs[-1], x)); h = [xs[j + 1] - xs[j] for j in range(n - 1)]; d = [(ys[j + 1] - ys[j]) / h[j] for j in range(n - 1)]
    def slope(a, b, ha, hb):   # 키를 넘치지 않게: 방향이 바뀌는 키에서는 0, 아니면 양쪽 기울기의 3배까지만
        if a * b <= 0: return 0.0
        k = (a * hb + b * ha) / (ha + hb); lim = 3 * min(abs(a), abs(b)); return max(-lim, min(lim, k))
    m = [0.0] + [slope(d[j - 1], d[j], h[j - 1], h[j]) for j in range(1, n - 1)] + [0.0]
    j = 0
    while j < n - 2 and x > xs[j + 1]: j += 1
    t = (x - xs[j]) / h[j]
    return (2*t**3-3*t*t+1)*ys[j] + (t**3-2*t*t+t)*h[j]*m[j] + (-2*t**3+3*t*t)*ys[j+1] + (t**3-t*t)*h[j]*m[j+1]

def values(f):
    v = {k: tuple(flow(keys, i, f) for i in range(len(keys[0][1]))) for k, keys in KEYS.items()}
    i = max(0, min(END, int(round(f)))); a, c, h, hd = ARM[i], CHEST[i], HIP[i], HEADX[i]; s = slip(f); back = {}
    for side, base in (("L", TL), ("R", TR)):   # 밀린 만큼 뒤로. 빔이 끊긴 뒤에는 발을 거두며 제자리로
        away = lambda x: math.hypot(x[0] - base[0], x[1] - base[1])
        back[side] = s * unit(away(v["f" + side]) / max(away(k) for _, k in KEYS["f" + side])) if f > STOP else s
        x = list(v["f" + side]); x[1] += back[side]; v["f" + side] = tuple(x)
    both = (back["L"] + back["R"]) / 2; add = lambda n, d: v.__setitem__(n, tuple(p + q for p, q in zip(v[n], d)))
    over = max(0, a - 1); push = both + GIVE["hip"] * h * .8
    add("hips", (0, both + GIVE["hip"] * h, -.006 * h)); add("hr", (0, 0, -1.2 * c)); add("s1", (-GIVE["chest"] * .45 * c, 0, 0)); add("s2", (-GIVE["chest"] * .55 * c, 0, 0))
    if FIRE + 12 < f < STOP: add("hw", (-7.0 * (hd - 1), 0, 0))
    add("r", (0, push + GIVE["arm"] * a, -.006 * h + GIVE["lift"] * over)); add("g", (0, GIVE["up"] * (over * 1.6 + ((a - 1) * .35 if FIRE + 20 < f < STOP else 0)), 0))
    if f > STOP + 10 or f < FIRE: add("l", (0, push, -.006 * h))
    return v

def two_axis(f, a):
    """손가락 쪽 f, 검지 쪽 a를 향한 왼손의 방향"""
    n = "hand.L"; fr = B["f_middle.01.L"].head_local - B[n].head_local; ar = B["f_index.01.L"].head_local - B["f_pinky.01.L"].head_local
    return frame(Vector(f), Vector(a)) @ frame(fr, ar).inverted() @ REST[n]
def gun_rot(yaw, pitch, roll):
    """총구 쪽: 0 = 정면(-Y), yaw + = 캐릭터의 왼쪽, pitch + = 위"""
    g = Q(Z, yaw) @ (Q(X, -pitch) @ Vector((0, -1, 0))); u = Q(Z, yaw) @ (Q(X, -pitch) @ Vector((0, 0, 1))); u = Quaternion(g, math.radians(roll)) @ u
    y, z = g.normalized(), -u.normalized(); x = y.cross(z).normalized(); z = x.cross(y)
    return Matrix((x, y, z)).transposed()
def curl(amount, spread=0.0):
    """왼손가락 접기 (0 = 폄, 1 = 주먹), 벌리기 (도)"""
    fwd, side = hand_axes("L"); palm = fwd.cross(side)
    for k in [pb.name for pb in P if pb.name.startswith(("f_", "thumb")) and pb.name.endswith(".L")]: P[k].rotation_quaternion = (1, 0, 0, 0)
    upd()
    for j, fn in enumerate(("f_index", "f_middle", "f_ring", "f_pinky")):
        for seg, deg in zip(("01", "02", "03"), (70, 85, 50)):
            bn = "%s.%s.L" % (fn, seg); tip = (P[bn].tail - P[bn].head).normalized(); deg = deg * unit(amount + 0.05 * j)
            c = Quaternion(side, math.radians(deg))
            if (c @ tip).dot(palm) < (c.inverted() @ tip).dot(palm): c = c.inverted()
            turn(bn, c)
        if spread: turn("%s.01.L" % fn, Quaternion(palm, math.radians(spread * (1.5 - j))))
def near(a, b):
    """b와 같은 반구에 있는 a (섞을 때 먼 길로 돌지 않게)"""
    a = a.copy()
    if a.dot(b) < 0: a.negate()
    return a

def at(f):
    v = values(f); restore(IDLE)
    m = P["hips"].matrix.copy(); m.translation += Vector(v["hips"]); P["hips"].matrix = m; upd()
    for ax, deg in zip((Z, Y, X), v["hr"]): turn("hips", Q(ax, deg))
    for n, k in (("spine.001", "s1"), ("spine", "s2")):
        for ax, deg in zip((X, Y, Z), v[k]): turn(n, Q(ax, deg))
    look = (Q(Z, v["hw"][2]) @ Q(Y, v["hw"][1]) @ Q(X, v["hw"][0])).to_matrix() @ IDLE_HEAD
    d = near((look @ rot("head").inverted()).to_quaternion(), Quaternion())
    turn("neck", Quaternion().slerp(d, 0.45)); set_rot("head", look)
    for s, sign in SIDES.items(): turn("shoulder." + s, Q(Y, -sign * v["sh" + s][0])); turn("shoulder." + s, Q(Z, sign * v["sh" + s][1]))
    for s, sign in SIDES.items():
        x, y, yaw, heel, lift = v["f" + s]; toe0 = IDLE_M["toe." + s].translation   # 발가락 자리를 축으로: 돌리고, 뒤꿈치를 들고, 통째로 띄움
        q = Q(Z, yaw); r = (Quaternion(q @ Vector((1, 0, 0)), math.radians(heel)) @ q).to_matrix().to_4x4()
        F = Matrix.Translation(Vector((x, y, toe0.z + lift))) @ r @ Matrix.Translation(-toe0) @ IDLE_FEET[s]
        ik("tight." + s, "leg." + s, "foot." + s, F.translation, Q(Z, yaw * 0.7) @ IDLE_KNEE[s] + Vector((-sign * v["knee"][0], 0, 0)))
        set_rot("foot." + s, F.to_3x3().normalized()); set_rot("toe." + s, Q(Z, yaw).to_matrix() @ IDLE_TOE[s])
    ik("upper_arm.R", "fore_arm.R", "hand.R", Vector(v["r"]), Vector(v["rp"]))
    G = (gun_rot(*v["g"]) @ GUN_IN_HAND.inverted()).to_quaternion(); set_rot("hand.R", G.slerp(near(IDLE_HAND["R"], G), unit(v["gi"][0])).to_matrix())
    two, li = unit(v["two"][0]), unit(v["li"][0]); T, R = Vector(v["l"]), two_axis(v["lf"], v["la"]).to_quaternion(); pole = Vector(v["lp"])
    R = R.slerp(near(IDLE_HAND["L"], R), li)
    if two > 0: K = P["hand.R"].matrix @ GRIP; T = T.lerp(K.translation, two); R = R.slerp(near(K.to_quaternion(), R), two); pole = pole.lerp(GRIP_POLE, two)
    elif li < 0.5:   # 팔이 끝까지 펴져 굳지 않게
        S0 = head("upper_arm.L"); d = T - S0; most = 0.955 * REACH_L
        if d.length > most * 0.94: T = S0 + d.normalized() * (most - most * 0.06 * math.exp(-(d.length - most * 0.94) / (most * 0.06)))
    ik("upper_arm.L", "fore_arm.L", "hand.L", T, pole); set_rot("hand.L", R.to_matrix())
    if two < 1:      # 손목은 58도까지만
        fw = hand_axes("L")[0]; fa = (head("hand.L") - head("fore_arm.L")).normalized(); bend = math.degrees(fa.angle(fw))
        if bend > 46: turn("hand.L", Quaternion(fw.cross(fa).normalized(), math.radians((1 - two) * (bend - (58 - 12 * math.exp(-(bend - 46) / 12))))))
    curl(*v["curl"])
    for other, k in ((IDLE_FING, li), (GRIP_FING, two)):
        if k > 0:
            for n, q in other.items(): P[n].rotation_quaternion = P[n].rotation_quaternion.slerp(q, k)
            upd()
    return snap()

# ───────────────────────── 확인용 그림 · 점검 ─────────────────────────
def gun_model():
    if sc.objects.get("revolver_view"): return sc.objects["revolver_view"]
    had = set(bpy.data.objects); bpy.ops.import_scene.fbx(filepath=os.path.join(HERE_BEAM, "..", "..", "Assets", "Weapons", "Revolver", "Revolver.fbx"))
    new = [o for o in bpy.data.objects if o not in had]; m = next(o for o in new if o.type == 'MESH'); me = m.data.copy(); o = bpy.data.objects.new("revolver_view", me)
    me.transform(m.matrix_world)
    for x in new: bpy.data.objects.remove(x)
    k = 0.12987466; me.transform(Matrix(((0, -k, 0, 0), (-k, 0, 0, -0.0333), (0, 0, -k, 0.0506), (0, 0, 0, 1)))); sc.collection.objects.link(o)
    im = bpy.data.images.load(os.path.join(HERE_BEAM, "..", "..", "Assets", "Weapons", "Revolver", "Revolver.png")); mt = bpy.data.materials.new("rev"); mt.use_nodes = True; t = mt.node_tree.nodes.new("ShaderNodeTexImage"); t.image = im; mt.node_tree.nodes.active = t
    me.materials.clear(); me.materials.append(mt); return o
def beam_model():
    if sc.objects.get("beam_view"): return sc.objects["beam_view"]
    n = 12; vs = [(0.05 * math.cos(2 * math.pi * i / n), y, 0.05 * math.sin(2 * math.pi * i / n)) for y in (0, -8) for i in range(n)]
    me = bpy.data.meshes.new("beam_view"); me.from_pydata(vs, [], [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]); me.uv_layers.new(); o = bpy.data.objects.new("beam_view", me); sc.collection.objects.link(o)
    im = bpy.data.images.new("pink", 8, 8); im.pixels = [0.95, 0.45, 0.75, 1] * 64; mt = bpy.data.materials.new("pink"); mt.use_nodes = True; t = mt.node_tree.nodes.new("ShaderNodeTexImage"); t.image = im; mt.node_tree.nodes.active = t; me.materials.append(mt); return o
def shots(f, views):
    w, g, cam = scene(); w.hide_render = True; sc.objects["slice"].hide_render = True; g.hide_render = False; gun, beam = gun_model(), beam_model()
    place(Vector((0, 0, PIVOT)), Quaternion()); gm = arm.matrix_world @ P["gun.R"].matrix; gun.matrix_world = gm
    mz = gm @ Vector((0, 0.177, -0.066)); beam.location = mz; beam.hide_render = not FIRE < f < STOP + 8
    sc.render.resolution_x, sc.render.resolution_y = int(OPT.get("w", 480)), int(OPT.get("h", 480)); cam.data.type = 'PERSP'
    for v in views:
        look = Vector((0, 0, 0.66)); cam.data.lens = 50
        if v == "game": piv = Vector((-0.62, 0, 0.98)); cam.location = piv + Vector((0, 3.0, 0.25)); look = piv + Vector((0, -3, 0.2)); cam.data.lens = 36
        elif v == "back": cam.location = Vector((-0.9, 2.5, 1.2))
        elif v == "front": cam.location = Vector((1.5, -2.1, 0.95))
        elif v == "side": cam.location = Vector((2.7, -0.1, 0.8))
        elif v == "sideR": cam.location = Vector((-2.7, 0.1, 0.8))
        cam.rotation_euler = (look - cam.location).to_track_quat('-Z', 'Y').to_euler()
        sc.render.filepath = os.path.join(OUT, "beam_%s_%03d.png" % (v, f)); bpy.ops.render.render(write_still=True, scene=sc.name)

def beam_check():
    J = ["hips", "head"] + [a + "." + s for a in ("fore_arm", "hand", "leg", "foot", "toe") for s in SIDES]; pos, miss, flip, last, bent = [], [], [], {}, {}
    for f in range(END + 1):
        at(f); v = values(f); pos.append([head(j) for j in J])
        for s in SIDES:
            x = v["f" + s]; e = (head("toe." + s) - Vector((x[0], x[1], IDLE_M["toe." + s].translation.z + x[4]))).length
            if e > .005: miss.append("f%d 발.%s %.3f" % (f, s, e))
            S0, M0, H = head("upper_arm." + s), head("fore_arm." + s), head("hand." + s); w = math.degrees((H - M0).angle(hand_axes(s)[0])); pole = M0 - (S0 + H) / 2
            bent[s] = max(bent.get(s, (0, 0)), (round(w), f))
            if s in last and min(pole.length, last[s].length) > .02 and math.degrees(pole.angle(last[s])) > 22: flip.append("f%d %s" % (f, s))
            last[s] = pole
    v = [[(b - a).length for a, b in zip(x, y)] for x, y in zip(pos, pos[1:])]; pop = []
    for i in range(1, len(v) - 1):
        for n, a, b, d in zip(J, v[i - 1], v[i], v[i + 1]):
            if b > .014 and b > 1.9 * max(a, d): pop.append("f%d %s %.3f" % (i, n, b))
    print("CHECK 발", miss, "튐", pop, "팔꿈치", flip, "손목이 가장 꺾일 때 (도, 프레임)", bent, "처음과 끝 %.4f" % max((a - b).length for a, b in zip(pos[0], pos[-1])))

def beam_export():
    """<out_dir>/BeamShot.fbx (뼈만). 빈 오브젝트 BeamRoot를 같이 넣어 Armature가 뿌리로 합쳐지지 않게 함 -> 뼈 경로가 C.fbx와 같음"""
    poses = [(at(f), Vector((0, 0, PIVOT)), Quaternion()) for f in range(END + 1)]
    root = bpy.data.objects.new("BeamRoot", None); sc.collection.objects.link(root)
    use_action(write_action("BeamShot", poses, root=False)); sc.frame_start, sc.frame_end = 0, END; sc.frame_set(0)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "BeamShot.fbx"), use_selection=False, object_types={"ARMATURE", "EMPTY"}, add_leaf_bones=False,
        apply_scale_options="FBX_SCALE_ALL", bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.05)
    print("EXPORTED BeamShot", len(poses))
if "check" in OPT: beam_check()
if "export" in OPT: beam_export()
if "preview" in OPT:
    for f in ([int(x) for x in OPT["only"].split(",")] if "only" in OPT else range(0, END + 1, int(OPT.get("step", 4)))): at(f); shots(f, OPT.get("views", "game,front").split(","))
