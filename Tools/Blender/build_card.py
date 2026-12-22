# C 캐릭터 카드 던지기 클립 만들기 (Blender 5.3). 설명: docs/CHARACTER_C.md "카드 던지기 클립"
#   blender -b --python Tools/Blender/build_card.py -- <out_dir> preview [step=2] [views=game,front,side,bust,back,hand] [only=0,14,31]   프레임별 PNG
#   blender -b --python Tools/Blender/build_card.py -- Assets/Resources/EyeCard export                                     게임에 넣을 CardFlick.fbx
#   blender -b --python Tools/Blender/build_card.py -- <out_dir> check                                                     발 미끄러짐 · 튐 · 팔 길이
# 카드를 왼손 검지와 중지 끝에 끼워 얼굴 옆에 세웠다가, 팔꿈치가 먼저 나가고 손목이 마지막에 넘어가며 앞 위로 날림. 이어서 가슴이 되돌며 총 든 팔이 나옴.
# 자연스러움의 원칙: (1) 시선 → 골반 → 가슴 → 어깨 → 팔꿈치 → 손목 → 손가락 순서로 늦게 떠나고 늦게 도착함: 채널마다 키 프레임이 어긋나 있음.
#   (2) 손의 자리는 가슴에 실어 적음(idle 자세의 가슴 기준) → 몸이 돌면 팔이 따라감. (3) 완전히 멈추는 구간이 없음: 멈춰 보이는 곳도 조금씩 흐름.
# 오른손(총)은 대기 자세 그대로 두고 게임(GunFirePose)이 겨눔.
# 뼈대와 IK는 build_ride.py의 앞부분을, 그림은 ride_preview.py의 앞부분을 그대로 씀. 캐릭터는 -Y를 보고, 왼쪽이 +X. 단위는 모델 단위(게임에서 x1.4754), 60 fps.
import os, sys
CARD_FILE = os.path.abspath(__file__)
RIDE_FILE = os.path.join(os.path.dirname(CARD_FILE), "build_ride.py"); __file__ = RIDE_FILE
exec(compile(open(RIDE_FILE, encoding="utf-8").read().split("\nfor part in (")[0], RIDE_FILE, "exec"))
exec(compile(open(os.path.join(os.path.dirname(CARD_FILE), "ride_preview.py"), encoding="utf-8").read().split("\nif \"bake\" in OPT")[0].replace("GAP = -WALL", "GAP = 0"), "ride_preview.py", "exec"))

def unit(x): return max(0.0, min(1.0, x))

# 게임 코드(EyeCardThrow.cs)와 같은 값 (프레임)
SHOW, RELEASE, GUN, SHOT, FRAMES = 15, 42, 66, 99, 139   # 카드가 나타남, 손을 떠남, 총 든 팔이 올라오기 시작, 쏨, 끝
CARD = 0.17 / GAME                       # 손에 든 카드의 높이

restore(IDLE)
IDLE_FEET = {s: P["foot." + s].matrix.copy() for s in SIDES}
IDLE_KNEE = {s: (head("leg." + s) - (head("tight." + s) + head("foot." + s)) / 2) for s in SIDES}
def hand_axes(s):
    """손가락이 뻗은 쪽, 새끼 → 검지 쪽"""
    f = head("f_middle.01." + s) - head("hand." + s); a = head("f_index.01." + s) - head("f_pinky.01." + s)
    return f.normalized(), (a - f.normalized() * a.dot(f.normalized())).normalized()
F0, A0 = hand_axes("L"); H0 = head("hand.L")
IDLE_CHEST, IDLE_HEAD, IDLE_TOE = P["spine"].matrix.copy(), P["head"].matrix.to_3x3().normalized(), P["toe.R"].matrix.to_3x3().normalized()
TOE_R = head("toe.R")

# 채널마다 따로 (프레임, 값). 같은 프레임에 모두 모이지 않게 어긋나게 둠
TR = dict(
    # 골반 옮김: 오른발 뒤로 실었다가 왼발 앞으로 넘어감. 쏠 때는 가운데
    hips=[(0, (0, 0, 0)), (8, (-0.006, 0.004, -0.004)), (22, (-0.026, 0.012, -0.011)), (31, (-0.024, 0.012, -0.012)), (39, (0.000, -0.010, -0.009)), (47, (0.018, -0.026, -0.006)),
          (58, (0.013, -0.021, -0.008)), (72, (-0.008, -0.004, -0.007)), (86, (-0.010, -0.001, -0.006)), (91, (-0.011, 0.005, -0.009)), (106, (-0.004, 0.001, -0.003)), (126, (0, 0, 0))],
    # 골반 · 허리 · 가슴 돌림. z + = 왼 어깨가 뒤로(감음), - = 앞으로(풂). x + = 앞으로 숙임. 골반이 먼저, 가슴이 나중
    hr=[(0, (0, 0, 0)), (18, (5, -2, 0)), (29, (6.5, -3, -1)), (38, (-2, -1, 1)), (46, (-5.5, 2, 1.5)), (57, (-3.5, 1.5, 1)), (69, (4, -1, 0)), (86, (4.5, -1.5, 0)), (108, (1, 0, 0)), (126, (0, 0, 0))],
    s1=[(0, (0, 0, 0)), (20, (-1.5, 1.5, 4)), (32, (-3, 2, 5.5)), (40, (1, 0, -1)), (48, (4, -1.5, -5)), (60, (2.5, -1, -2.5)), (72, (-1.5, 0.5, 4.5)), (86, (-2, 0.5, 5)), (90, (-3, 0.5, 4.5)), (110, (0, 0, 1)), (126, (0, 0, 0))],
    s2=[(0, (0, 0, 0)), (6, (1, 0, -1)), (22, (-2, 1.5, 5)), (34, (-4, 2.5, 7.5)), (41, (2, 0, -1)), (49, (5, -2, -6.5)), (62, (3, -1, -2.5)), (75, (-2, 1, 6)), (86, (-2, 1, 6.5)), (90, (-4.5, 1, 5)), (112, (-0.5, 0, 1)), (126, (0, 0, 0))],
    # 머리는 세상 기준 (끄덕임 - = 위를 봄, 갸웃, 돌림): 몸이 감기고 풀리는 동안에도 눈을 보고 있음. 가장 먼저 움직임
    hw=[(0, (0, 0, 0)), (12, (-9, 2, -2)), (28, (-12, 5, -3)), (40, (-8, 3, -1)), (47, (-6, -1, 1)), (60, (-10, -2, 2)), (78, (-13, -1, 1)), (90, (-14, -1, 1)), (108, (-4, 0, 0)), (126, (0, 0, 0))],
    sh=[(0, (0, 0)), (4, (-1.5, 1)), (17, (4, 2)), (28, (5, 4)), (36, (7, 2)), (43, (8, -8)), (52, (5, -9)), (66, (-1, -2)), (80, (-2, 1)), (100, (0, 0)), (126, (0, 0))],   # 왼 어깨 (들기, 뒤로 +)
    # 손목 자리 (가슴 기준)
    h=[(0, tuple(H0)), (6, (0.116, 0.018, 0.553)), (14, (0.182, -0.040, 0.642)), (21, (0.236, -0.108, 0.790)), (28, (0.254, -0.100, 0.882)), (33, (0.260, -0.082, 0.904)), (37.5, (0.256, -0.040, 0.922)),
       (40, (0.260, -0.090, 0.944)), (42, (0.256, -0.143, 0.942)), (45, (0.242, -0.180, 0.912)), (52, (0.240, -0.176, 0.866)), (60, (0.230, -0.150, 0.786)), (70, (0.184, -0.080, 0.654)), (80, (0.122, 0.010, 0.566)),
       (90, (0.108, 0.020, 0.557)), (104, (0.101, 0.009, 0.556)), (126, tuple(H0))],
    # 팔꿈치 쪽: 손보다 먼저 바깥 → 앞으로
    p=[(0, (0.15, 1.0, 0.1)), (10, (0.80, 0.75, -0.1)), (18, (0.95, 0.35, -0.4)), (28, (0.85, 0.05, -0.75)), (35, (0.80, -0.45, -0.60)), (40, (0.85, -0.25, -0.60)), (46, (0.85, 0.10, -0.60)), (56, (0.80, 0.35, -0.65)),
       (68, (0.60, 0.80, -0.35)), (80, (0.30, 1.0, 0.0)), (126, (0.15, 1.0, 0.1))],
    # 손가락이 향하는 쪽: 올라갈 때는 늘어져 따라오고, 튕길 때는 뒤에 남았다가 마지막에 넘어감
    f=[(0, tuple(F0)), (8, (0.16, -0.25, -0.95)), (16, (0.02, -0.62, -0.72)), (23, (-0.05, -0.80, 0.45)), (30, (0.14, -0.20, 0.98)), (35, (0.18, 0.22, 0.96)), (38.5, (0.18, 0.66, 0.74)), (40.5, (0.16, 0.18, 0.98)),
       (42, (0.12, -0.48, 0.86)), (44, (0.10, -0.96, 0.22)), (48, (0.12, -0.97, -0.10)), (56, (0.14, -0.86, -0.42)), (66, (0.12, -0.55, -0.82)), (78, (0.14, -0.30, -0.95)), (92, (0.19, -0.40, -0.90)), (126, tuple(F0))],
    # 검지가 있는 쪽 (카드의 앞면)
    a=[(0, tuple(A0)), (10, (-0.35, -0.80, 0.30)), (17, (-0.60, -0.30, 0.55)), (24, (-0.35, 0.45, 0.75)), (31, (-0.12, 0.98, 0.18)), (37, (-0.08, 0.86, -0.40)), (40.5, (-0.06, 0.96, -0.12)), (43, (-0.12, 0.70, 0.66)),
       (47, (-0.42, 0.16, 0.90)), (57, (-0.62, -0.10, 0.72)), (68, (-0.55, -0.50, 0.50)), (80, (-0.25, -0.88, 0.38)), (126, tuple(A0))],
    own=[(0, (0,)), (6, (0.15,)), (16, (1,)), (60, (1,)), (72, (0.45,)), (86, (0.05,)), (94, (0,)), (126, (0,))],
    rest=[(0, (0,)), (9, (0.3,)), (20, (1,)), (47, (1,)), (58, (0.72,)), (72, (0.3,)), (88, (0,)), (126, (0,))],
    two=[(0, (0.3,)), (16, (0.55,)), (27, (0.18,)), (36, (0.30,)), (39.5, (0.45,)), (42.5, (-0.12,)), (47, (0.05,)), (58, (0.55,)), (74, (0.8,)), (126, (0.8,))],
    heel=[(0, (0,)), (36, (0,)), (47, (9,)), (58, (7,)), (72, (0,)), (126, (0,))])   # 오른발 뒤꿈치 들림 (도)
# 표는 86프레임에 쏘는 것으로 적었음. 꽂힌 카드가 잠잠해진 것이 보이도록 50~86프레임을 늘여 99프레임에 쏨
def later(f): return f if f <= 50 else 50 + (f - 50) * 49 / 36 if f <= 86 else f + 13
TR = {k: [(later(f), v) for f, v in t] for k, t in TR.items()}

def flow(keys, i, x):
    """키 사이를 멈추지 않고 지나감: 기울기를 양쪽 구간에서 구함(짧은 구간을 더 따름). 처음과 끝만 멈춤"""
    xs = [k for k, _ in keys]; ys = [v[i] for _, v in keys]; n = len(xs)
    if n == 1: return ys[0]
    x = max(xs[0], min(xs[-1], x)); h = [xs[j + 1] - xs[j] for j in range(n - 1)]; d = [(ys[j + 1] - ys[j]) / h[j] for j in range(n - 1)]
    m = [0.0] + [(d[j - 1] * h[j] + d[j] * h[j - 1]) / (h[j - 1] + h[j]) for j in range(1, n - 1)] + [0.0]
    j = 0
    while j < n - 2 and x > xs[j + 1]: j += 1
    t = (x - xs[j]) / h[j]
    return (2*t**3-3*t*t+1)*ys[j] + (t**3-2*t*t+t)*h[j]*m[j] + (-2*t**3+3*t*t)*ys[j+1] + (t**3-t*t)*h[j]*m[j+1]
def values(f): return {k: tuple(flow(t, i, f) for i in range(len(t[0][1]))) for k, t in TR.items()}

STRAIGHT = dict(f_index=(3, 5, 4), f_middle=(9, 7, 5), f_ring=(74, 92, 60), f_pinky=(80, 92, 60), thumb=(0.35, 0.55, 0.6))   # 카드를 끼운 손
BEND = dict(f_index=(22, 30, 14), f_middle=(22, 30, 14))
def card_hand(v):
    """왼손: 손가락이 v.f, 검지가 v.a 쪽을 보게 놓고, 검지 · 중지는 펴고 나머지는 접음"""
    n, s = "hand.L", "L"; own, rest, two = unit(v["own"][0]), unit(v["rest"][0]), v["two"][0]
    fr = B["f_middle.01.L"].head_local - B[n].head_local; ar = B["f_index.01.L"].head_local - B["f_pinky.01.L"].head_local
    set_rot(n, frame(Vector(v["f"]), Vector(v["a"])) @ frame(fr, ar).inverted() @ REST[n])
    if own <= 0 and rest <= 0: return
    fwd, side = hand_axes(s); palm = fwd.cross(side)
    keep = {pb.name: pb.rotation_quaternion.copy() for pb in P if pb.name.startswith(("f_", "thumb")) and pb.name.endswith(".L")}
    for k in keep: P[k].rotation_quaternion = (1, 0, 0, 0)
    upd(); ax = side
    for fn, segs in STRAIGHT.items():
        for i, seg in enumerate(("01", "02", "03")):
            bn = "%s.%s.L" % (fn, seg); deg = segs[i] + (BEND[fn][i] * two if fn in BEND else 0)
            if fn == "thumb":   # 엄지는 접은 약지 위로 눕힘 (값은 그쪽으로 돌리는 비율)
                d = (P[bn].tail - P[bn].head).normalized(); to = (palm * 0.55 - side * 0.75 + fwd * 0.45).normalized()
                turn(bn, Quaternion().slerp(d.rotation_difference(to), segs[i])); continue
            tip = (P[bn].tail - P[bn].head).normalized(); c = Quaternion(ax, math.radians(deg))
            if (c @ tip).dot(palm) < (c.inverted() @ tip).dot(palm): c = Quaternion(ax, math.radians(-deg))
            turn(bn, c)
    for k, q in keep.items():
        w = own if k.startswith(("f_index", "f_middle")) else max(rest * own, 0)
        P[k].rotation_quaternion = q.slerp(P[k].rotation_quaternion, w)
    upd()

def at(f):
    v = values(f)
    restore(IDLE)
    M = P["hips"].matrix.copy(); M.translation += Vector(v["hips"]); P["hips"].matrix = M; upd()
    for ax, deg in zip((Z, Y, X), v["hr"]): turn("hips", Q(ax, deg))
    for n, k in (("spine.001", "s1"), ("spine", "s2")):
        for ax, deg in zip((X, Y, Z), v[k]): turn(n, Q(ax, deg))
    # 머리: 목이 절반을 맡고, 머리는 세상 기준으로 정한 쪽을 봄
    look = (Q(Z, v["hw"][2]) @ Q(Y, v["hw"][1]) @ Q(X, v["hw"][0])).to_matrix() @ IDLE_HEAD
    now = P["head"].matrix.to_3x3().normalized(); d = (look @ now.inverted()).to_quaternion()
    if d.w < 0: d.negate()
    turn("neck", Quaternion().slerp(d, 0.45)); set_rot("head", look)
    turn("shoulder.L", Q(Y, -v["sh"][0])); turn("shoulder.L", Q(Z, v["sh"][1]))
    for s in SIDES:   # 발은 대기 자세의 자리에 그대로. 오른발은 발가락을 축으로 뒤꿈치만 듦
        F = IDLE_FEET[s].copy()
        if s == "R" and v["heel"][0] > 0:
            r = Q(X, v["heel"][0]).to_matrix().to_4x4(); up = Matrix.Translation(TOE_R) @ r @ Matrix.Translation(-TOE_R) @ F
            if up.translation.z < F.translation.z: up = Matrix.Translation(TOE_R) @ r.inverted() @ Matrix.Translation(-TOE_R) @ F
            F = up
        ik("tight." + s, "leg." + s, "foot." + s, F.translation, IDLE_KNEE[s]); set_rot("foot." + s, F.to_3x3().normalized())
        if s == "R": set_rot("toe.R", IDLE_TOE)
    if 0 < f < FRAMES:
        C = P["spine"].matrix @ IDLE_CHEST.inverted(); R = C.to_3x3().normalized()   # 가슴이 대기 자세에서 움직인 만큼 팔도 같이 감
        v["h"] = C @ Vector(v["h"]); v["f"] = R @ Vector(v["f"]).normalized(); v["a"] = R @ Vector(v["a"]).normalized()
        ik("upper_arm.L", "fore_arm.L", "hand.L", v["h"], R @ Vector(v["p"])); card_hand(v)
        # 시작과 끝은 대기 자세의 팔 그대로 이어지게
        w = sm(f / 8) * sm((FRAMES - f) / 30)
        if w < 1:
            s = snap(); restore(IDLE); i = snap()
            restore({n: (i[n][0].slerp(q, w), i[n][1].lerp(l, w)) if any(k in n for k in ("arm.L", "hand.L", "f_", "thumb", "palm")) and n.endswith(".L") else (q, l) for n, (q, l) in s.items()})
    return snap()

def card_place(f):
    """끼운 카드: 검지와 중지 끝마디 사이. 위 = 손가락 방향(바깥으로 조금 기욺), 앞면 = 검지 쪽"""
    a, b = head("f_index.03.L"), head("f_middle.03.L"); up = ((a - head("f_index.02.L")).normalized() + (b - head("f_middle.02.L")).normalized()).normalized()
    n = hand_axes("L")[1]; n = (n - up * n.dot(up)).normalized(); up = Quaternion(n, math.radians(-14)) @ up
    out = sm((f - SHOW) / 6)
    m = Matrix((up.cross(n), up, n)).transposed().to_4x4(); m.translation = (a + b) / 2 + up * CARD * (0.5 * out - 0.12 + 0.02)
    return m, out

def card_object():
    if sc.objects.get("card"): return sc.objects["card"]
    w, h = CARD * 0.36, CARD * 0.5; me = bpy.data.meshes.new("card")
    me.from_pydata([(-w, -h, 0), (w, -h, 0), (w, h, 0), (-w, h, 0)], [], [(0, 1, 2, 3)]); l = me.uv_layers.new()
    for lp, c in zip(l.data, ((0, 0), (1, 0), (1, 1), (0, 1))): lp.uv = c
    def face(u, v):
        x, y = (u - 0.5) * 2.6, (v - 0.5) * 3.6 + 0.1; inside = (x * x + y * y - 0.3) ** 3 - x * x * y * y * y < 0
        return (0.03, 0.03, 0.04) if min(u, 1 - u) < 0.05 or min(v, 1 - v) < 0.036 else (0.9, 0.05, 0.2) if inside else (0.98, 0.96, 0.97)
    im = bpy.data.images.new("cardface", 96, 128); im.pixels = [c for j in range(128) for i in range(96) for c in face(i / 96, j / 128) + (1,)]
    m = bpy.data.materials.new("cardface"); m.use_nodes = True; t = m.node_tree.nodes.new("ShaderNodeTexImage"); t.image = im; m.node_tree.nodes.active = t; me.materials.append(m)
    o = bpy.data.objects.new("card", me); sc.collection.objects.link(o); return o

def card_preview():
    w, g, cam = scene(); w.hide_render = True; sc.objects["slice"].hide_render = True; g.hide_render = False; card = card_object()
    size = int(OPT.get("size", 360)); sc.render.resolution_x = sc.render.resolution_y = size; cam.data.type = 'PERSP'
    only = [int(x) for x in OPT["only"].split(",")] if "only" in OPT else range(0, FRAMES + 1, int(OPT.get("step", 2)))
    for f in only:
        at(f); place(Vector((0, 0, PIVOT)), Quaternion()); M, out = card_place(f)
        card.hide_render = not (SHOW < f <= RELEASE + 3)
        if f > RELEASE: d = Vector((-0.05, -0.85, 0.5)).normalized(); M = Matrix.Translation(d * 0.42 * (f - RELEASE)) @ M
        card.matrix_world = M
        for v in OPT.get("views", "game,front,side").split(","):
            look = Vector((0, 0, 0.72)); cam.data.lens = 50
            if v == "game": cam.location = Vector((-0.55, 2.55, 1.15))
            elif v == "front": cam.location = Vector((1.1, -2.3, 0.95))
            elif v == "bust": look = Vector((0.08, -0.03, 0.86)); cam.location = look + Vector((1.05, -1.25, 0.12)); cam.data.lens = 75
            elif v == "back": look = Vector((0.08, -0.03, 0.88)); cam.location = look + Vector((-0.25, 1.6, 0.02)); cam.data.lens = 75
            elif v == "side": cam.location = Vector((2.7, 0.1, 0.85))
            elif v == "hand": look = head("hand.L") + Vector((0, 0, 0.05)); cam.location = look + Vector((0.55, 0.75, 0.1)); cam.data.lens = 90
            elif v == "handf": look = head("hand.L") + Vector((0, 0, 0.05)); cam.location = look + Vector((0.3, -0.9, 0.1)); cam.data.lens = 90
            cam.rotation_euler = (look - cam.location).to_track_quat('-Z', 'Y').to_euler()
            sc.render.filepath = os.path.join(OUT, "%s_%03d.png" % (v, f)); bpy.ops.render.render(write_still=True, scene=sc.name)
    print("PREVIEW", len(list(only)))

def card_check():
    prev = None; marks = []
    for f in range(FRAMES + 1):   # 팔 점검: 팔만 움직이는 프레임, 팔꿈치 뒤집힘, 손목 꺾임
        at(f); S, E, H = head("upper_arm.L"), head("fore_arm.L"), head("hand.L"); u, l = (E - S).normalized(), (H - E).normalized(); fw = hand_axes("L")[0]
        chest = P["spine"].matrix.to_quaternion(); pole = (E - (S + (H - S) * max(0, min(1, (E - S).dot(H - S) / (H - S).length_squared)))); now = (H.copy(), chest.copy(), pole.normalized(), pole.length)
        wrist, flex = math.degrees(l.angle(fw)), math.degrees(u.angle(l))
        if prev:
            dh = (H - prev[0]).length * GAME; dc = math.degrees(chest.rotation_difference(prev[1]).angle)
            if dh > 0.05 and min(dc, 360 - dc) < 0.25: marks.append("f%d 팔만 %.2fm" % (f, dh))
            if min(pole.length, prev[3]) > 0.02 and math.degrees(now[2].angle(prev[2])) > 35: marks.append("f%d 팔꿈치 %d도" % (f, math.degrees(now[2].angle(prev[2]))))
        if wrist > 62: marks.append("f%d 손목 %d도" % (f, wrist))
        if f % 6 == 0 or 38 <= f <= 46: print("ARM f%03d hand (%.3f %.3f %.3f) flex %3d wrist %3d" % ((f,) + tuple(H) + (flex, wrist)))
        prev = now
    print("MARKS", marks)
    J = ["hips", "head"] + [a + "." + s for a in ("fore_arm", "hand", "leg", "foot") for s in SIDES] + ["f_index.03.L"]; at_, feet, reach = [], [], 0
    for f in range(FRAMES + 1):
        at(f); at_.append([head(n) for n in J]); feet.append([head("foot.L"), head("toe.R")])   # 오른발은 발가락을 축으로 뒤꿈치가 들림
        if 10 <= f <= 95: reach = max(reach, (head("hand.L") - (P["spine"].matrix @ IDLE_CHEST.inverted()) @ Vector(values(f)["h"])).length)
    slide = max((a - b).length for x in feet for a, b in zip(x, feet[0])); v = [[(b - a).length for a, b in zip(x, y)] for x, y in zip(at_, at_[1:])]; pop = []
    for i in range(1, len(v) - 1):
        for n, a, b, d in zip(J, v[i - 1], v[i], v[i + 1]):
            if b > 0.02 and b > 1.9 * max(a, d): pop.append("f%d %s %.3f" % (i, n, b))
    restore(IDLE); print("CHECK feet %.4f reach %.4f start %.4f end %.4f fastest hand %.1f m/s pops %s" % (slide, reach, max((x - head(n)).length for x, n in zip(at_[0], J)),
        max((x - head(n)).length for x, n in zip(at_[-1], J)), max(r[J.index("hand.L")] for r in v) * 60 * GAME, pop))

def card_export():
    """<out_dir>/CardFlick.fbx (뼈만). 빈 오브젝트 CardRoot를 같이 넣어 Armature가 뿌리로 합쳐지지 않게 함 -> 뼈 경로가 C.fbx와 같음"""
    poses = [(at(f), Vector((0, 0, PIVOT)), Quaternion()) for f in range(FRAMES + 1)]
    root = bpy.data.objects.new("CardRoot", None); sc.collection.objects.link(root)
    use_action(write_action("CardFlick", poses, root=False)); sc.frame_start, sc.frame_end = 0, FRAMES; sc.frame_set(0)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "CardFlick.fbx"), use_selection=False, object_types={"ARMATURE", "EMPTY"}, add_leaf_bones=False,
        apply_scale_options="FBX_SCALE_ALL", bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.05)
    print("EXPORTED CardFlick", len(poses))
if "check" in OPT: card_check()
if "export" in OPT: card_export()
if "preview" in OPT: card_preview()
