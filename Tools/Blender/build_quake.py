# C가 흔들리는 땅에 떠밀려 비틀거리는 클립 만들기 (보스 등장, Blender 5.3). 설명: docs/CHARACTER_C.md "휘청이는 클립"
#   blender -b --python Tools/Blender/build_quake.py -- Assets/Characters/C export     게임에 넣을 C_quake.fbx (그다음 Unity에서 Tools > Player > Set Up Quake Clip)
#   blender -b --python Tools/Blender/build_quake.py -- <out_dir> check                발 미끄러짐 · 다리 길이 · 튐
#   blender -b --python Tools/Blender/build_quake.py -- <out_dir> look [at=0.8,1.4]    그 시각의 앞 · 뒤 모습 PNG
# 움직임은 quake_sim.py가 땅의 충격(JOLTS)에서 계산하고, 여기서는 그 결과를 뼈대에 옮김. 뼈대와 IK는 build_ride.py의 앞부분을 그대로 씀.
# 시각은 등장 연출(BossEntrance)의 초와 같음: 1.8 = 보스가 솟음, 3.0 = 머리가 떨어짐, 3.3 이후 C는 화면 밖, 5.9 뒤에 다시 보임
import os, sys
QUAKE_FILE = os.path.abspath(__file__)
TOOLS = os.environ.get("C_TOOLS") or os.path.dirname(QUAKE_FILE)
RIDE_FILE = os.path.join(TOOLS, "build_ride.py"); __file__ = RIDE_FILE
KEEP_ACTIONS = ["Armature|Idle"]
exec(compile(open(RIDE_FILE, encoding="utf-8").read().split("\nfor part in (")[0], RIDE_FILE, "exec"))
exec(compile(open(os.path.join(TOOLS, "ride_preview.py"), encoding="utf-8").read().split("\nif \"bake\" in OPT")[0].replace("GAP = -WALL", "GAP = 0"), "ride_preview.py", "exec"))
def unit(x): return max(0.0, min(1.0, x))
restore(IDLE); REST_FOOT = {}
for s in SIDES:
    M, ball = P["foot." + s].matrix.copy(), head("toe." + s); d = ball - M.translation; d.z = 0
    REST_FOOT[s] = M, ball, Vector((-d.y, d.x, 0)).normalized()
def foot_at(s, pitch, shift, yaw=0):
    """pitch = 뒤꿈치를 든 각도, shift = 대기 자세에서 옮긴 거리. 앞꿈치가 축"""
    M, ball, ax = REST_FOOT[s]
    up = Vector((0, 0, 0.024 * math.sin(math.radians(max(0, pitch)))))
    return Matrix.Translation(ball + up + Vector(shift)) @ (Q(Z, yaw) @ Q(ax, pitch)).to_matrix().to_4x4() @ Matrix.Translation(-ball) @ M

LENGTH = 4.7; N = round(LENGTH * 60)
STAND = dict(hips=(-0.038, 0.007, -0.016), hr=(0, 0, 0), s1=(2, 0, 0), s2=(2, 0, 0), nk=(0, 0), hd=(-6, 0, 0), shL=(0,), shR=(0,),
             hL=(0.17, 0.0, 0.56), hR=(-0.23, 0.04, 0.57), pL=(0.8, 1, 0), pR=(-0.8, 1, 0), gL=(0, 0.25, 0), ck=(-12, 0), heL=(0,), heR=(0,))
sys.path.insert(0, os.path.dirname(QUAKE_FILE))
sys.dont_write_bytecode = True   # 저장소에 __pycache__를 남기지 않음
import quake_sim
restore(IDLE); HIP0 = head("hips"); SHO0 = {s: head("upper_arm." + s) for s in SIDES}; ARM = {s: (head("fore_arm." + s) - SHO0[s]).length + (head("hand." + s) - head("fore_arm." + s)).length for s in SIDES}
class Shaken:
    """땅의 충격에 떠밀리는 몸 (quake_sim.py의 계산 결과를 뼈대에 옮김)"""
    def __init__(self):
        self.r, self.steps = quake_sim.simulate(LENGTH); self.drop = [0.0] * (N + 1)
        need = []                                   # 다리가 닿지 않는 순간에는 골반을 미리 낮춤
        for f in range(N + 1):
            h = Vector(self.r[f]["hips"]) + Vector(STAND["hips"]); d = 0.0
            for s in SIDES:
                hip = REST_LEG[s] + h; a = REST_FOOT[s][0].translation + self.foot(s, f / 60)[0]; flat = (hip - a).to_2d().length
                d = max(d, hip.z - a.z - math.sqrt(max(.01, (LEG[s] * .985) ** 2 - flat ** 2)))
            need.append(d)
        for f in range(N + 1):
            wide = [max(need[max(0, g - 5):g + 6]) for g in range(max(0, f - 5), min(N, f + 5) + 1)]; self.drop[f] = sum(wide) / len(wide)
    def foot(self, s, t):
        at, yaw, z = Vector((0, 0, 0)), 0.0, 0.0
        for side, a, b, x, y, h, w in self.steps:
            if side != s or t <= a: continue
            k = unit((t - a) / (b - a)); e = k * k * (3 - 2 * k)
            at = at.lerp(Vector((x, y, 0)), e); yaw += (w - yaw) * e; z = h * math.sin(math.pi * k) ** 0.8 if 0 < k < 1 else 0.0
        return at + Vector((0, 0, z)), yaw
    def heel(self, s, t):
        """뒤로 디딜 때 앞꿈치부터 닿고 뒤꿈치가 늦게 내려옴"""
        h = 0.0
        for side, a, b, x, y, _, w in self.steps:
            if side == s and t > a and w: h = max(h, 26 * sm((t - a) / (b - a) * 1.3) * (1 - sm((t - b) / .16)))
        return h
    def at(self, f):
        t = f / 60; r = self.r[f]; D = math.degrees; al = r["alarm"]; out = 1 - sm((t - 3.6) / .6)
        soft = lambda a, m: m * math.tanh(D(a) / m) * out
        p, q, y = soft(r["pitch"], 24), soft(r["roll"], 20), soft(r["yaw"], 26); hp, hq = soft(r["hp"], 20), soft(r["hr"], 16)
        v = dict(HOLD, free=True, fL=(0.09, 0.1, 0.1), fR=(-0.07, 0.1, 0.1), aL=(0, 0), aR=(0, 0), gR=(0, 0.3, 0)); v.update(STAND)
        a = .0022 * unit((t - .25) / 1.2) * (1 if t < 1.8 else math.exp(-(t - 1.8) * 1.8)); n = math.sin(t * 83) * .6 + math.sin(t * 121 + 1) * .4   # 발밑에서 올라오는 잔떨림
        h = Vector(STAND["hips"]) + Vector(r["hips"]) + Vector((a * .4 * n, 0, a * n - self.drop[f])); v["hips"] = tuple(h)
        v["hr"] = (y * .6, q * .40, p * .30); v["s1"] = (2 + p * .38, q * .32, y * .22); v["s2"] = (2 + p * .32, q * .28, y * .18)
        look = -6 - 8 * unit((t - 1.85) / .3) * out        # 솟은 뒤에는 보스를 올려다봄
        v["nk"] = (hp * .4, 0); v["hd"] = (look + hp * .6, -y * .6, hq); v["ck"] = (-12 + 18 * unit((t - .4) / .3) * unit((3.9 - t) / .5) + 16 * unit((t - 1.7) / .15) * unit((2.6 - t) / .3), 0); v["gL"] = (0, .25 - .2 * min(1, al * 1.4), 0)
        R = Q(Z, y) @ Quaternion((1, 0, 0), math.radians(p)) @ Quaternion((0, 1, 0), math.radians(q)); w = sm(al / .3) * out
        for s in SIDES:
            sg = 1 if s == "L" else -1; up, fw = r["arm"][s]; up = max(.08, min(1.35, up)); fw = max(-.5, min(1.0 if s == "L" else .12, fw))
            d = Vector((sg * math.sin(up), -math.sin(fw) * math.cos(up * .7), -math.cos(up) * math.cos(fw))).normalized()
            to = HIP0 + h + R @ (SHO0[s] - HIP0) + (Q(Z, y * .7) @ d) * ARM[s] * (.90 - .10 * al)
            v["h" + s] = tuple((Vector(STAND["h" + s]) + Vector((h.x + .038, h.y, h.z + .016))).lerp(to, w)); v["sh" + s] = (12 * max(0, al - .3) * out,)
        v["qL"], v["qR"] = (-0.20, -1, 0.1), (0.10, -1, 0.1); pose(v)
        for s in SIDES:
            shift, yaw = self.foot(s, t); M = foot_at(s, self.heel(s, t), shift, yaw)
            ik("tight." + s, "leg." + s, "foot." + s, M.translation, Q(Z, yaw) @ Vector(v["q" + s])); set_rot("foot." + s, M.to_3x3().normalized())
        s = snap()
        for n_ in s:
            if n_.endswith(".R") and (n_.startswith("f_") or n_.startswith("thumb")): s[n_] = IDLE[n_]
        s = mix(s, IDLE, max(1 - sm(t / .3), sm((t - (LENGTH - .5)) / .45))); restore(s)
        return s
REST_LEG = {s: head("tight." + s) for s in SIDES}; LEG = {s: (head("leg." + s) - head("tight." + s)).length + (head("foot." + s) - head("leg." + s)).length for s in SIDES}
def quake_look():
    c = Shaken(); w, g, cam = scene(); w.hide_render = True; sc.objects["slice"].hide_render = True; g.hide_render = False
    sc.render.resolution_x, sc.render.resolution_y = 300, 330; sc.display.render_aa = 'FXAA'; place(Vector((0, 0, PIVOT)), Quaternion()); cam.data.type = 'PERSP'
    times = [float(x) for x in OPT["at"].split(",")] if "at" in OPT else [i * float(OPT.get("step", .1)) for i in range(int(4.6 / float(OPT.get("step", .1))))]
    for i, t in enumerate(times):
        c.at(round(t * 60))
        for v in ("back", "front"):
            at = Vector((0, .1, .62)); cam.location = at + (Vector((-1.35, 2.5, .25)) if v == "back" else Vector((1.7, -2.3, .3))); cam.data.lens = 46
            cam.rotation_euler = (at - cam.location).to_track_quat('-Z', 'Y').to_euler(); sc.render.filepath = os.path.join(OUT, "quake_%s_%03d.png" % (v, i)); bpy.ops.render.render(write_still=True, scene=sc.name)
    print("LOOKED", ["%.2f" % t for t in times])
def quake_check():
    c = Shaken(); J = ["hips", "head"] + [a + "." + s for a in ("fore_arm", "hand", "leg", "foot") for s in SIDES]; at, low, short, slide = [], 9, 0, 0; prev = {}
    for f in range(N + 1):
        restore(c.at(f)); at.append([head(n) for n in J]); low = min(low, min(head("leg." + s).z for s in SIDES))
        for s in SIDES:
            b = head("toe." + s); sh, _ = c.foot(s, f / 60)
            if sh.z == 0 and s in prev and prev[s][1] == 0: slide = max(slide, (b - prev[s][0]).to_2d().length)
            prev[s] = (b, sh.z)
            want = foot_at(s, c.heel(s, f / 60), sh, c.foot(s, f / 60)[1]).translation
            if .35 < f / 60 < LENGTH - .75 and (want - head("foot." + s)).length > .012: short += 1; print("SHORT %s %.2f %.3f" % (s, f / 60, (want - head("foot." + s)).length))
    v = [[(b - a).length for a, b in zip(x, y)] for x, y in zip(at, at[1:])]
    pops = ["%.2f %s %.3f" % (i / 60, n, b) for i in range(1, len(v) - 1) for n, a, b, d in zip(J, v[i - 1], v[i], v[i + 1]) if b > .02 and b > 1.9 * max(a, d)]
    print("CHECK", "slide/frame %.4f" % slide, "short", short, "knee low %.3f" % low, "fastest %.1f m/s" % (max(max(r) for r in v) * 60 * GAME), "pops", pops[:8])
def quake_export():
    c = Shaken(); poses = [c.at(f) for f in range(N + 1)]
    root = bpy.data.objects.new("LandRoot", None); sc.collection.objects.link(root)
    use_action(write_action("C_quake", [(p, Vector((0, 0, PIVOT)), Quaternion()) for p in poses], root=False)); sc.frame_start, sc.frame_end = 0, len(poses) - 1; sc.frame_set(0)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "C_quake.fbx"), use_selection=False, object_types={"ARMATURE", "EMPTY"}, add_leaf_bones=False,
        apply_scale_options="FBX_SCALE_ALL", bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=True, bake_anim_step=1.0, bake_anim_simplify_factor=0.05)
    print("EXPORTED", len(poses) - 1)
if "check" in OPT: quake_check()
if "look" in OPT: quake_look()
if "export" in OPT: quake_export()
