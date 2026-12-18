# 클립 확인용 그림 · 미리보기 · 수치 (build_ride.py가 읽음)
R = 4.5 / GAME; AXIS = 4.1 / GAME; PIVOT = 0.725   # 누운 지렁이: 몸 반지름, 등뼈 높이, 캐릭터 가운데 높이
GAP = -WALL

def scene():
    for o in meshes:
        for m in o.modifiers: m.show_viewport = True
    if sc.objects.get("worm"): return sc.objects["worm"], sc.objects["floor"], sc.camera
    tex = os.path.join(os.path.dirname(C_FBX), "Textures")
    for n, f in {"body": "C-body", "face": "C-head", "face.001": "C-head", "Material": "C-clothes", "Material.001": "C-body", "Material.004": "C-hair"}.items():
        m = next((m for o in meshes for m in o.data.materials if m and m.get("ride_src") == n), None)
        if not m: continue
        nt = m.node_tree; t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(os.path.join(tex, f + ".png"), check_existing=True); nt.nodes.active = t
    def flat(name, ob, fn, n=128):
        im = bpy.data.images.new(name, n, n); px = []
        for j in range(n):
            for i in range(n): px += list(fn(i / n, j / n)) + [1]
        im.pixels = px; m = bpy.data.materials.new(name); m.use_nodes = True
        t = m.node_tree.nodes.new("ShaderNodeTexImage"); t.image = im; m.node_tree.nodes.active = t; ob.data.materials.append(m)
    seg, rows, half = 96, 60, 12.0; vs, fs = [], []
    for j in range(rows + 1):
        for i in range(seg + 1):
            a = 2 * math.pi * i / seg; vs.append((-half + 2 * half * j / rows, R * math.cos(a), R * math.sin(a)))
    for j in range(rows):
        for i in range(seg): a = j * (seg + 1) + i; fs.append((a, a + 1, a + seg + 2, a + seg + 1))
    me = bpy.data.meshes.new("worm"); me.from_pydata(vs, [], fs); l = me.uv_layers.new()
    for lp in me.loops: j, i = divmod(lp.vertex_index, seg + 1); l.data[lp.index].uv = (i / 4.0, j / 1.5)
    for p in me.polygons: p.use_smooth = True
    me.update(); w = bpy.data.objects.new("worm", me); sc.collection.objects.link(w); w.location = (0, 0, AXIS)
    flat("skin", w, lambda u, v: (0.60, 0.23, 0.31) if (u < 0.03 or v < 0.03) else (0.72, 0.28, 0.37))   # 미끄러짐이 보이게 격자
    me = bpy.data.meshes.new("slice"); me.from_pydata([(0, R * math.cos(2 * math.pi * i / 96), R * math.sin(2 * math.pi * i / 96)) for i in range(96)], [], [tuple(range(96))])
    c = bpy.data.objects.new("slice", me); sc.collection.objects.link(c); c.location = (0, 0, AXIS); me.uv_layers.new()   # 옆모습에서 살갗 자리를 보이는 단면
    flat("flesh", c, lambda u, v: (0.72, 0.28, 0.37), 8)
    me = bpy.data.meshes.new("floor"); me.from_pydata([(-20, -20, 0), (20, -20, 0), (20, 20, 0), (-20, 20, 0)], [], [(0, 1, 2, 3)])
    l = me.uv_layers.new()
    for lp, c in zip(l.data, ((0, 0), (1, 0), (1, 1), (0, 1))): lp.uv = (c[0] * 30, c[1] * 30)
    g = bpy.data.objects.new("floor", me); sc.collection.objects.link(g)
    flat("floor", g, lambda u, v: (0.60, 0.55, 0.52) if (u < 0.02 or v < 0.02) else (0.68, 0.63, 0.59))
    sc.render.engine = 'BLENDER_WORKBENCH'; sh = sc.display.shading
    sh.light = 'STUDIO'; sh.color_type = 'TEXTURE'; sh.show_object_outline = True; sh.show_cavity = True
    sh.background_type = 'VIEWPORT'; sh.background_color = (0.62, 0.60, 0.66)
    sc.view_settings.view_transform = 'Standard'; sc.display.render_aa = '8'
    sc.render.resolution_x, sc.render.resolution_y = 480, 540
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.lens = 50
    return w, g, cam

def root_cling(a, x):
    """몸 둘레 각도 a(0 = 옆면 가운데, +면 위), 몸을 따라 x"""
    rad = Vector((0, math.cos(a), math.sin(a)))
    return Vector((x, 0, AXIS)) + rad * (R + GAP), Quaternion((1, 0, 0), a)
def place(p, q):
    arm.rotation_mode = 'QUATERNION'; arm.rotation_quaternion = q; arm.location = p - q @ Vector((0, 0, PIVOT)); upd()
def shoot(cam, view, at, path):
    w, c = sc.objects["worm"], sc.objects["slice"]; hid = w.hide_render
    c.hide_render = hid or view == "game"; c.location.x = at.x - 1.2
    if view == "side": w.hide_render = True
    if view == "game": cam.location = at + Vector((1.35, 2.75, 0.30)); cam.data.type = 'PERSP'
    else: cam.location = at + Vector((9, 0.0, 0)); cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.0
    cam.rotation_euler = (at - cam.location).to_track_quat('-Z', 'Y').to_euler()
    sc.render.filepath = path; bpy.ops.render.render(write_still=True, scene=sc.name); w.hide_render = hid

def restore(s):
    for pb in P: pb.rotation_quaternion, pb.location = s[pb.name][0], s[pb.name][1]
    upd()
def mix(a, b, w):
    if w <= 0: return a
    if w >= 1: return b
    return {n: (a[n][0].slerp(b[n][0], w), a[n][1].lerp(b[n][1], w)) for n in a}
def sm(x): x = unit(x); return x * x * (3 - 2 * x)

def sheet(name):
    w, g, cam = scene(); c = CLIPS[name]; A = math.radians(-15); g.hide_render = True
    for f in range(0, c.frames + (0 if c.loop else 1), int(OPT.get("step", 2))):
        v = c.at(f); apply(v)
        for s in SIDES:
            eh = (head("hand." + s) - Vector(v["h" + s])).length; ef = (head("foot." + s) - Vector(v["f" + s])).length
            if eh > 0.012 or ef > 0.012: print("REACH %s f%d %s hand %.3f foot %.3f" % (name, f, s, eh, ef))
        p, q = root_cling(A, 0); place(p, q)
        w.hide_render = name == "RideGrab" and f < CATCH or name == "RideJump" and f > PUSH + 2 or name == "RideFall" and f > SLIP + 2
        for vw in ("game", "side"): shoot(cam, vw, p, os.path.join(OUT, "%s_%s_%03d.png" % (name, vw, f)))

def slip():
    """닿아 있는 손발이 몸의 이동을 뺀 뒤 얼마나 움직이는지 (m/s, 이동 속도 3.2 m/s일 때)"""
    for c, ax in ((UP, 2), (SIDE, 0), (SIDE_R, 0)):
        prev, worst, total, n, sub = None, 0.0, 0.0, 0, 60
        way = -1 if c is SIDE_R else 1
        for i in range(sub + 1):
            t = i / sub; v = c.at(t * c.frames); apply(v); now = {}
            for k, b in (("hL", "hand.L"), ("hR", "hand.R"), ("fL", "foot.L"), ("fR", "foot.R")):
                touch = abs(v[k][1] - (W if k[0] == "h" else FW)) < 1e-6
                q = head(b); q[ax] += way * c.stride * t; now[k] = (touch, q)
            if prev:
                for k in now:
                    if now[k][0] and prev[k][0]:
                        d = (now[k][1] - prev[k][1]).length * sub / c.stride * RIDE_SPEED; worst = max(worst, d); total += d; n += 1
            prev = now
        print("SLIP %s: mean %.3f max %.3f m/s, cycles/s %.2f" % (c.name, total / n, worst, RIDE_SPEED / GAME / c.stride))

def sequence():
    """게임이 할 방식 그대로 이어 붙임: 이동 클립은 간 거리로 재생하고, 동작 사이는 짧게 섞음. 모든 프레임의 (자세, 위치, 회전, 이름)과 장면이 바뀌는 프레임"""
    G = 22.0 / GAME; frames = []          # (자세, 위치, 회전, 이름)
    a0 = math.radians(-19.5); p1, q1 = root_cling(a0, 0)
    p0 = Vector((0, p1.y + 0.25, PIVOT)); I = Quaternion()
    for f in range(24): frames.append((IDLE, p0, I, "서 있기"))
    for f in range(GRAB.frames):
        apply(GRAB.at(f)); s = mix(IDLE, snap(), sm(f / 4))
        k = unit((f - 6) / (CATCH - 6)); p = p0.lerp(p1, 1 - (1 - k) ** 1.7); p.y = p0.y + (p1.y - p0.y) * sm(k)
        frames.append((s, p, I.slerp(q1, sm((k - 0.3) / 0.7)), "E: 뛰어들어 붙잡기"))
    st = dict(a=a0, x=0.0, up=0.0, side=0.0, shk=0.0, hold=0.0, cu=0.0, cs=0.0, st=0.0, vu=0.0, vs=0.0)
    def toward(k, to, rate): st[k] += max(-rate, min(rate, to - st[k]))
    def ride(n, label, up=0, side=0, thr=0):
        global LEAN
        for _ in range(n):
            toward("vu", up, 0.18); toward("vs", side, 0.18)
            du, ds = st["vu"] * 2.6 / 3.2 * RIDE_SPEED / GAME / 60, st["vs"] * RIDE_SPEED / GAME / 60
            st["a"] += du / R; st["x"] += ds
            LEAN = max(0.0, math.degrees(st["a"]))
            st["cu"] += du / UP.stride * UP.frames; st["cs"] += abs(ds) / SIDE.stride * SIDE.frames
            toward("up", 1 if up else 0, 0.11); toward("side", 1 if side else 0, 0.11); toward("shk", thr, 0.08)
            st["hold"] += 1; st["st"] = st["st"] + 1.3 if st["shk"] > 0 else 0.0
            apply(HOLDING.at(st["hold"])); s = snap()
            if st["up"] > 0: apply(UP.at(st["cu"])); s = mix(s, snap(), sm(st["up"]))
            else: st["cu"] = 0.0
            if st["side"] > 0: apply((SIDE if st["vs"] >= 0 else SIDE_R).at(st["cs"])); s = mix(s, snap(), sm(st["side"]))
            else: st["cs"] = 0.0
            if st["shk"] > 0: apply(SHAKE.at(st["st"])); s = mix(s, snap(), sm(st["shk"]))
            p, q = root_cling(st["a"], st["x"]); frames.append((s, p, q, label))
    def leave(clip, at, out, up, n, label):
        base = frames[-1][0]; p, q = root_cling(st["a"], st["x"]); rad = Vector((0, math.cos(st["a"]), math.sin(st["a"])))
        vel = rad * (out / GAME) + Vector((0, 0, up / GAME)); pos = p.copy()
        global LEAN
        for f in range(n):
            LEAN *= 0.9; apply(clip.at(f)); s = mix(base, snap(), sm(f / 4)); s = mix(s, AIR, sm((f - clip.frames + 10) / 12))
            if f >= at: pos += vel / 60; vel.z -= G / 60
            if pos.z < PIVOT: break
            frames.append((s, pos.copy(), q.slerp(I, sm((f - at) / 14)), label))
    ride(95, "매달려 버티기"); ride(52, "기어오르기", up=1); ride(34, "매달려 버티기"); ride(62, "옆으로 이동", side=1); ride(34, "매달려 버티기")
    ride(80, "몸부림 버티기", thr=1); ride(26, "매달려 버티기"); leave(JUMP, PUSH, 5, 6, 60, "Space: 뛰어내리기")
    cut = len(frames)
    st.update(a=math.radians(8), x=0.0, hold=0.0); ride(26, "매달려 버티기"); leave(FALL, SLIP, 2, 0, 62, "힘이 빠져 떨어지기")
    CACHE["ride_seq"] = frames, cut
    return frames, cut

def pops():
    """관절이 앞뒤 프레임보다 훨씬 크게 움직이는 한 프레임(튐)을 찾음"""
    J = [a + "." + s for a in ("fore_arm", "hand", "leg", "foot") for s in SIDES] + ["head", "hips"]
    for c in CLIPS.values():
        at = []
        for f in range(c.frames + (3 if c.loop else 1)): apply(c.at(f)); at.append([head(n) for n in J])
        v = [[(b - a).length for a, b in zip(x, y)] for x, y in zip(at, at[1:])]
        for i in range(1, len(v) - 1):
            for n, a, b, d in zip(J, v[i - 1], v[i], v[i + 1]):
                if b > 0.035 and b > 1.9 * max(a, d): print("POP %s f%d %s %.3f %.3f %.3f" % (c.name, i, n, a, b, d))

def preview():
    w, g, cam = scene(); skip = 60 // int(OPT.get("fps", 30)); w.hide_render = g.hide_render = False
    frames, cut = CACHE["ride_seq"] if "cached" in OPT else sequence()   # cached: 앞서 계산한 것을 다시 씀 (열린 Blender에서)
    meta, look, only = [], None, OPT.get("only")
    for i, (s, p, q, label) in enumerate(frames):
        look = p.copy() if look is None or i == cut else look.lerp(p, 0.16 if label[0] not in "S힘" else 0.4)
        if i % skip: continue
        n = i // skip; meta.append("%d\t%s" % (n, label))
        if only and not (int(only.split("-")[0]) <= n <= int(only.split("-")[1])): continue
        restore(s); place(p, q)
        for v in ("game", "side"): shoot(cam, v, look, os.path.join(OUT, "p_%s_%04d.png" % (v, n)))
    open(os.path.join(OUT, "labels.tsv"), "w", encoding="utf-8").write("\n".join(meta)); print("PREVIEW", len(meta))

def write_action(name, poses, root=True):
    """poses = [(자세, 위치, 회전)] -> 매 프레임 키를 넣은 액션. root = False면 뼈만 (게임에 넣는 제자리 클립)"""
    old = bpy.data.actions.get(name)
    if old: bpy.data.actions.remove(old)
    arm.rotation_mode = 'QUATERNION'; arm.animation_data_create(); act = bpy.data.actions.new(name); act.use_fake_user = True; arm.animation_data.action = act
    last = {}
    for f, (s, p, q) in enumerate(poses):
        for pb in P:
            r, l = s[pb.name]; r = r.copy()
            if pb.name in last and last[pb.name].dot(r) < 0: r.negate()
            last[pb.name] = r; pb.rotation_quaternion = r; pb.location = l
            pb.keyframe_insert("rotation_quaternion", frame=f)
            if pb.name == "hips": pb.keyframe_insert("location", frame=f)
        arm.location, arm.rotation_quaternion = p - q @ Vector((0, 0, PIVOT)), q
        if root: arm.keyframe_insert("location", frame=f); arm.keyframe_insert("rotation_quaternion", frame=f)
    return act

def use_action(act):
    arm.animation_data.action = act
    if act.slots: arm.animation_data.action_slot = act.slots[0]

def bake():
    """이어 붙인 미리보기를 액션으로 구워 열린 Blender에서 돌려 볼 수 있게 함"""
    frames, cut = CACHE["ride_seq"] if "cached" in OPT else sequence()
    act = write_action("RidePreview", [x[:3] for x in frames])
    sc.timeline_markers.clear(); seen = None
    for i, x in enumerate(frames):
        if x[3] != seen or i == cut: sc.timeline_markers.new(x[3], frame=i); seen = x[3]
    sc.frame_start, sc.frame_end = 0, len(frames) - 1; use_action(act)
    for o in meshes:
        for m in o.modifiers: m.show_viewport = True
    sc.frame_set(0)

def export():
    """클립마다 FBX 하나 (뼈만). Armature가 뿌리로 합쳐지지 않게 빈 오브젝트 RideRoot를 같이 넣음 -> 뼈 경로가 C.fbx와 같음"""
    if bpy.context.window: bpy.context.window.scene = sc
    root = bpy.data.objects.new("RideRoot", None); sc.collection.objects.link(root); keep = sc.frame_start, sc.frame_end
    for n, c in CLIPS.items():
        if OPT["export"] not in ("1", n): continue
        poses = []
        for f in range(c.frames + 1): apply(c.at(f)); poses.append((snap(), Vector((0, 0, PIVOT)), Quaternion()))
        use_action(write_action(n, poses, root=False)); sc.frame_start, sc.frame_end = 0, c.frames; sc.frame_set(0)
        bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, n + ".fbx"), use_selection=False, object_types={"ARMATURE", "EMPTY"}, add_leaf_bones=False,
            apply_scale_options="FBX_SCALE_ALL", bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
            bake_anim_force_startend_keying=True, bake_anim_step=3.0 if n == "RideHold" else 1.0, bake_anim_simplify_factor=0.05)
        print("EXPORTED", n, c.frames)
    bpy.data.objects.remove(root); sc.frame_start, sc.frame_end = keep
    if bpy.data.actions.get("RidePreview"): use_action(bpy.data.actions["RidePreview"])

if "bake" in OPT: scene(); bake()
if "export" in OPT: export()
if "slip" in OPT: slip()
if "pops" in OPT: pops()
if "sheet" in OPT: sheet(OPT["sheet"])
if "preview" in OPT: preview()
