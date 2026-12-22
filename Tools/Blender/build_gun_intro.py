"""Rework of the new-game gun intro cut-scene (Assets/Resources/Cutscenes/GunIntro.fbx). docs/GAME.md

    blender -b --factory-startup --python Tools/Blender/build_gun_intro.py -- <source GunIntro.fbx> <out dir>
        [fbx=<out.fbx>] [render=orig,new,smear] [frames=2-78] [view=close]

<source> is the teammate's original clip (git show cc4cc9a:Assets/Resources/Cutscenes/GunIntro.fbx), never the
output of this script. The source is 24 fps, frames 2..56, baked one key per frame; the output adds a
breathing hold f57..78 (the code shortens its frozen hold by the same time). It was authored with the gun in the LEFT hand; the game
mirrors model and cameras so it reads as the right hand. Renders here are flipped horizontally afterwards.

What it does (all values are hand-set tables below, temporary; picked by the user 2026-12-22):
- one step: she steps forward while the gun turns, the foot lands exactly on the catch (f16). Pelvis, chest and
  head are keyed, the legs follow by two-bone IK, the skirt roots ride on the pelvis;
- the gun turns two full turns about the trigger finger in seven frames and stops hard, then rocks once in the
  grip. The late, bent muzzle is not baked: the game bends the mesh (GunIntroSmear);
- the caught gun keeps rising and its muzzle pushes the brim up (arm IK toward a point under the brim);
- the gun OBJECT is held still and only its bone moves: the source moves both in opposite directions on
  f20->21, so in between the gun flew out of the hand.
Smear drafts (render=smear) only preview what game code would draw; they are not baked into the clip.
"""
import bpy, os, sys, math
import numpy as np
from math import radians as D
from mathutils import Matrix, Quaternion, Vector

argv = sys.argv[sys.argv.index("--") + 1:]
FBX, OUT = argv[0], argv[1]
ARG = dict(a.split("=", 1) if "=" in a else (a, True) for a in argv[2:])
os.makedirs(OUT, exist_ok=True)
REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
F0, F1 = 2, 56            # source clip
T1 = 78                   # output clip ends here: f57..78 is a breathing hold on the last pose
FR = list(range(F0, T1 + 1))

# ------------------------------------------------------------------ tables (temporary)
# shoulder lift (degrees) of the gun side while the arm is out, by source frame
SHOULDER_GUN = {10: .5, 11: 1, 12: 1.6, 13: 2.2, 14: 2.7, 15: 3.1, 16: 3.4, 17: 3.6, 18: 3.7, 19: 3.7, 20: 3.6,
                21: 3.4, 22: 3.1, 23: 2.8, 24: 2.5, 25: 2.2, 26: 1.8, 27: 1.2, 28: 0.6, 29: 0.1, 30: -0.3,
                31: -0.4, 32: -0.3, 33: -0.2, 34: -0.1}
SPIN_TURNS = int(ARG.get("turns", 2))
SPIN_FROM, SPIN_TO = 8, 21
SMEAR_MIN = 55.0          # degrees per frame from which a smear is drawn

# ------------------------------------------------------------------ load
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=FBX)
scn = bpy.context.scene
scn.render.fps = 24
body = bpy.data.objects["Armature.001"]
gun = bpy.data.objects["Armature"]
rev = bpy.data.objects["revolver"]
cog = gun.pose.bones["COG"]

def order_bones(arm):
    out, todo = [], [b for b in arm.data.bones if b.parent is None]
    while todo:
        b = todo.pop(0)
        out.append(b.name)
        todo.extend(b.children)
    return out
ORDER = order_bones(body)
PARENT = {b.name: (b.parent.name if b.parent else None) for b in body.data.bones}
REL = {}
for b in body.data.bones:
    REL[b.name] = (b.parent.matrix_local.inverted() @ b.matrix_local) if b.parent else b.matrix_local.copy()
TOUCH = ["spine.001", "spine", "neck", "head", "shoulder.L", "shoulder.R", "upper_arm.L", "fore_arm.L",
         "hand.L", "upper_arm.R", "fore_arm.R", "hand.R"]

basis, W, GW, GOBJ, EMPTY, CIRCLEZ = {}, {}, {}, {}, {}, {}
for f in FR:
    scn.frame_set(min(f, F1))
    basis[f] = {n: body.pose.bones[n].matrix_basis.copy() for n in ORDER}
    W[f] = body.matrix_world.copy()
    GW[f] = gun.matrix_world @ cog.matrix
    GOBJ[f] = gun.matrix_world.copy()
    EMPTY[f] = bpy.data.objects["Empty"].matrix_world.translation.copy()
    CIRCLEZ[f] = bpy.data.objects["Circle"].matrix_world.to_3x3().col[2].normalized()

def fk(bs):
    pose = {}
    for n in ORDER:
        p = PARENT[n]
        pose[n] = (pose[p] @ REL[n] if p else REL[n]) @ bs[n]
    return pose
ORIG = {f: fk(basis[f]) for f in FR}

def rot(m):
    return m.to_3x3().normalized().to_quaternion()

# character axes in pose space (pose = armature space of body)
scn.frame_set(F0)
pb = body.pose.bones
eyes = (pb["eye.L"].head + pb["eye.R"].head) / 2
up = (W[F0].inverted().to_3x3() @ Vector((0, 0, 1))).normalized()
fwd = (eyes - pb["head"].head)
fwd = (fwd - up * fwd.dot(up)).normalized()
right = fwd.cross(up).normalized()

def offset_q(pitch, yaw, roll):
    return (Quaternion(up, D(yaw)) @ Quaternion(right, D(pitch)) @ Quaternion(fwd, D(roll)))

def chest_rel(f, n):
    """bone rotation relative to the chest at clip frame f (float)"""
    a, b = int(math.floor(f)), int(math.ceil(f))
    a, b = max(F0, min(T1, a)), max(F0, min(T1, b))
    qa = rot(ORIG[a]["spine"]).inverted() @ rot(ORIG[a][n])
    qb = rot(ORIG[b]["spine"]).inverted() @ rot(ORIG[b][n])
    return qa.slerp(qb, f - math.floor(f)) if b != a else qa

def set_rot(b, q):
    loc, _, sc = b.decompose()
    return Matrix.LocRotScale(loc, q, sc)

# ------------------------------------------------------------------ whole-body acting (all values temporary)
# offsets are absolute in the character's axes: side + = gun side (her left), fwd, up in metres;
# angles pitch + back, yaw + toward gun side, roll + top toward her right
SKIRT = ['skirt', 'skirt.L', 'skirt.L.001', 'skirt.L.002', 'skirt.001', 'skirt.R', 'skirt.R.001', 'skirt.R.002']
LEGS = SKIRT + ["hips", "tight.L", "leg.L", "foot.L", "tight.R", "leg.R", "foot.R", "hat-root"]
def cv(keys, f):
    """smooth curve through hand-set keys {frame: value or tuple}, flat at both ends, no overshoot (pchip)"""
    fs = sorted(keys)
    if f <= fs[0]: return np.atleast_1d(np.array(keys[fs[0]], float))
    if f >= fs[-1]: return np.atleast_1d(np.array(keys[fs[-1]], float))
    v = [np.atleast_1d(np.array(keys[k], float)) for k in fs]
    m = []
    d = [(v[i+1]-v[i])/(fs[i+1]-fs[i]) for i in range(len(fs)-1)]
    for i in range(len(fs)):
        if i in (0, len(fs)-1): m.append(np.zeros_like(v[0])); continue
        a, b = d[i-1], d[i]
        with np.errstate(divide="ignore", invalid="ignore"):
            h = np.where(a*b > 0, 2*a*b/(a+b), 0.0)
        m.append(np.nan_to_num(h))
    i = max(k for k in range(len(fs)-1) if fs[k] <= f)
    h = fs[i+1]-fs[i]; t = (f-fs[i])/h
    return ((2*t**3-3*t**2+1)*v[i] + (t**3-2*t**2+t)*h*m[i] + (-2*t**3+3*t**2)*v[i+1] + (t**3-t**2)*h*m[i+1])

# faster spin: two turns in seven frames (was thirteen), hard stop on f16, then a small rock in the grip
SPIN_SHARE = {9: .05, 10: .13, 11: .20, 12: .21, 13: .20, 14: .14, 15: .055, 16: .015}
CATCH_ROCK = {17: 9.0, 18: 4.0, 19: -3.0, 20: -1.0}

# source frame of the gun arm per output frame (retiming)
GUNARM = {2: 2, 5: 5, 8: 8, 12: 14, 16: 20, 20: 20.5, 78: 21}
# the other arm (and the torso / head source): it never goes up to the hat now
HATARM = {2: 2, 78: 26}
# pelvis (she starts a step back and lands on the clip's own spot, where the face camera expects her): side, forward, drop from the height where the straighter leg is almost straight
HIPS_T = {2: (-.01, -.215, -.004), 6: (-.03, -.235, -.020), 11: (-.012, -.155, -.008),
    16: (.020, -.03, -.034), 21: (.016, 0, -.010), 34: (-.05, -.005, -.009), 60: (-.047, -.004, -.007),
    78: (-.05, -.005, -.009)}
# pelvis turn
HIPS_R = {2: (0, -10, 0), 6: (2, -16, 2), 11: (0, -4, 0), 16: (-3, 12, -4), 22: (0, 9, -2), 36: (1, 4, 3),
    78: (1, 4, 2.8)}
# chest offset (the waist takes 45%)
TORSO_D = {2: (0, -4, 0), 6: (3, -12, -2), 11: (1, -2, 0), 16: (-6, 13, 3), 22: (1, 6, 1), 34: (2, 2, -4),
    42: (4, 0, -5), 60: (3.4, 0, -4.7), 78: (4, 0, -5)}
# head offset: chin down under the brim, then up as the muzzle pushes
HEAD_D = {2: (0, 4, 0), 7: (-3, 10, 0), 13: (-6, 10, 0), 20: (-12, 4, 1), 30: (-17, 2, 3), 37: (-17, 2, 3),
    43: (7, 5, -5), 48: (6, 5, -5.5), 55: (6, 4.6, -5.6), 64: (9.5, 1.5, -8.5), 78: (9, 1.6, -8.2)}
# side, forward, up, yaw, heel lift: the step lands on the catch (f16)
FOOT_L = {2: (.015, -.275, 0, 6, 10), 5: (.015, -.275, 0, 6, 22), 9: (.02, -.155, .055, 4, 26),
    13: (.022, .015, .045, 3, -10), 16: (.022, .075, 0, 4, 0), 78: (.022, .075, 0, 4, 0)}
# the back foot rolls onto its toes
FOOT_R = {2: (-.012, -.175, 0, -12, 0), 9: (-.012, -.175, 0, -12, 0), 16: (-.012, -.175, 0, -8, 24),
    24: (-.012, -.175, 0, -8, 30), 78: (-.012, -.175, 0, -8, 30)}
# brim pitch: pushed up by the muzzle
HAT_D = {2: 0, 37: 0, 42: 15, 47: 12, 78: 13}
ARM_LAG = {"upper_arm": 0.0, "fore_arm": 0.6, "hand": 1.1}
def gun_src(f):
    return max(21.0, float(cv(GUNARM, f)[0])) if f > 8 else f

left = -right
def vec(t): return left * t[0] + fwd * t[1] + up * t[2]
BASE = ORIG[F0]
def swing(q, bone_from, bone_to):
    return bone_from.rotation_difference(bone_to) @ q

def ankle_of(side, foot):
    s, fw, u, yaw, heel = foot
    a0, t0 = BASE["foot." + side].translation, BASE["toe." + side].translation
    pos = a0 + vec((s, fw, u)); toe = pos + Quaternion(up, D(yaw)) @ (t0 - a0)
    return toe + Quaternion(right, D(-heel)) @ (pos - toe)
def stance_lift(q, ht, bs, f):
    """how far the pelvis can rise until the straighter leg is almost straight (table 'up' is then the drop from there)"""
    H = Matrix.LocRotScale(BASE["hips"].translation + vec((ht[0], ht[1], 0)), q, BASE["hips"].to_scale())
    best = 9
    for side, tb in (("L", FOOT_L), ("R", FOOT_R)):
        hip = (H @ REL["tight." + side] @ bs["tight." + side]).translation
        a = ankle_of(side, cv(tb, f)); l = ((BASE["leg." + side].translation - BASE["tight." + side].translation).length + (BASE["foot." + side].translation - BASE["leg." + side].translation).length) * .9985
        d = a - hip; flat = d - up * d.dot(up)
        best = min(best, math.sqrt(max(0, l*l - flat.length_squared)) + d.dot(up))
    return best
def leg(pose, bs, side, foot):
    th, lg, ft = "tight." + side, "leg." + side, "foot." + side
    s, fw, u, yaw, heel = foot
    F = BASE[ft]
    qf = Quaternion(up, D(yaw)) @ rot(F)
    ankle0, toe0 = F.translation, BASE["toe." + side].translation
    pos = ankle0 + vec((s if side == "L" else s, fw, u))
    toe = pos + Quaternion(up, D(yaw)) @ (toe0 - ankle0)
    qh = Quaternion(right, D(-heel))          # heel up about the ball of the foot
    ankle = toe + qh @ (pos - toe)
    hip = (pose["hips"] @ REL[th] @ bs[th]).translation
    l1 = (BASE[lg].translation - BASE[th].translation).length
    l2 = (BASE[ft].translation - BASE[lg].translation).length
    d = ankle - hip
    L = min(d.length, (l1 + l2) * 0.9995)
    dn = d.normalized()
    ca = max(-1, min(1, (l1*l1 + L*L - l2*l2) / (2*l1*L)))
    pole = Quaternion(up, D(yaw * .6)) @ fwd
    pole = (pole - dn * pole.dot(dn)).normalized()
    knee = hip + dn * (l1 * ca) + pole * (l1 * math.sqrt(max(0, 1 - ca*ca)))
    ank = hip + dn * L
    q1 = swing(rot(BASE[th]), BASE[lg].translation - BASE[th].translation, knee - hip)
    q2 = swing(rot(BASE[lg]), BASE[ft].translation - BASE[lg].translation, ank - knee)
    return {th: q1, lg: q2, ft: qh @ qf}

scn.frame_set(F0)
_me = bpy.data.meshes.new_from_object(rev.evaluated_get(bpy.context.evaluated_depsgraph_get()))
_c = [GW[F0].inverted() @ rev.matrix_world @ v.co for v in _me.vertices]
_piv = GW[F0].inverted() @ (gun.matrix_world @ gun.pose.bones["TRIGGER"].head)
_far = sorted(_c, key=lambda c: -(c - _piv).length)[:40]
MUZ = sum(_far, Vector()) / len(_far)
_ax = max(range(3), key=lambda i: abs((MUZ - _piv)[i])); BAR = Vector([0, 0, 0]); BAR[_ax] = 1 if (MUZ - _piv)[_ax] > 0 else -1
_u = (GW[F0].inverted().to_3x3() @ up).normalized(); _i = max((i for i in range(3) if i != _ax), key=lambda i: abs(_u[i])); SIG = Vector([0, 0, 0]); SIG[_i] = 1 if _u[_i] > 0 else -1
print("CHECK gun axes barrel", BAR[:], "sight", SIG[:], "muzzle", [round(x, 2) for x in MUZ])
def grip():
    return hand_world_src(21).inverted() @ GW[21]
def hand_world_src(k): return W[k] @ ORIG[k]["hand.L"]
# how far the gun arm has gone from the retimed clip to the brim pose
BRIM_K = {2: 0, 23: 0, 33: .62, 38: .97, 42: 1.0, 78: 1.0}
TIP = (.10, .285, .155)    # muzzle target from the head: gun side, forward, up (metres)
def brim_arm(f, pose):
    """gun arm hand target that puts the muzzle under the front of the brim"""
    k = float(cv(BRIM_K, f)[0])
    if k <= 0: return None
    H = pose["head"]; qh = rot(H) @ rot(BASE["head"]).inverted()
    push = float(cv({2: 0, 37: 0, 42: .030, 46: .022, 55: .022, 64: .034, 78: .031}, f)[0])
    tip = H.translation + qh @ (fwd * TIP[1] + left * TIP[0] + up * TIP[2]) + up * (push - .03)
    dirb = (up * .90 + fwd * .16 - left * .30).normalized()
    sight = (-fwd * 1.0 + left * -.25); sight = (sight - dirb * sight.dot(dirb)).normalized()
    L3 = Matrix((BAR, SIG, BAR.cross(SIG))).transposed(); T3 = Matrix((dirb, sight, dirb.cross(sight))).transposed()
    R3 = T3 @ L3.transposed()
    sc = GW[21].to_scale()
    G = Matrix.LocRotScale(tip - R3.to_quaternion() @ Vector([MUZ[i] * sc[i] for i in range(3)]), R3.to_quaternion(), sc)
    hand = G @ grip().inverted()
    return k, hand
def ik_arm(pose, bs, side, hand, k, pole, f=0):
    """blend one arm toward a hand matrix (k = 0..1), elbow toward pole, twist shared with the forearm"""
    a, b_, c = "upper_arm." + side, "fore_arm." + side, "hand." + side
    S = pose[a].translation.copy(); l1 = (BASE[b_].translation - BASE[a].translation).length; l2 = (BASE[c].translation - BASE[b_].translation).length
    P = pose[c].translation.lerp(hand.translation, k) + (left * .07 + fwd * .10) * (4 * k * (1 - k))
    d = P - S; L = min(d.length, (l1 + l2) * .995); dn = d.normalized()
    ca = max(-1, min(1, (l1*l1 + L*L - l2*l2) / (2*l1*L)))
    now = pose[b_].translation - S; now = now - dn * now.dot(dn)
    pole = (pole - dn * pole.dot(dn)).normalized()
    if now.length > 1e-4: pole = (now.normalized() * (1 - k) + pole * k).normalized()
    E1 = S + dn * (l1 * ca) + pole * (l1 * math.sqrt(1 - ca*ca)); P = S + dn * L
    qa = swing(rot(pose[a]), pose[b_].translation - S, E1 - S)
    qhand = rot(pose[c]).slerp(rot(hand), k)
    qb = swing(qa @ rot(REL[b_]), qa @ rot(REL[b_]) @ Vector((0, 1, 0)), P - E1)
    rel = qb.inverted() @ (qhand @ rot(REL[c]).inverted()); tw_ = 2 * math.atan2(rel.y, rel.w)
    tw_ = (tw_ + math.pi) % (2 * math.pi) - math.pi
    full = qb @ Quaternion((0, 1, 0), tw_ * .5)
    old = swing(rot(pose[b_]), pose[c].translation - pose[b_].translation, P - E1)
    qb = old.slerp(full, k)
    if f in (30, 42, 60, 70): print("CHECK brim f%d reach %.3f of %.3f twist %.0f" % (f, (hand.translation - S).length, l1 + l2, math.degrees(tw_)))
    for n, q in ((a, qa), (b_, qb), (c, qhand)):
        base = pose[PARENT[n]] @ REL[n]
        bs[n] = set_rot(bs[n], rot(base).inverted() @ q); pose[n] = base @ bs[n]
    under = {c}
    for n in ORDER:
        if PARENT[n] in under: under.add(n); pose[n] = pose[PARENT[n]] @ REL[n] @ bs[n]

NEW, NEWBASIS = {}, {}
for f in FR:
    bs = {n: m.copy() for n, m in basis[min(f, F1)].items()}
    pose = {}
    legs = None
    for n in ORDER:
        p = PARENT[n]
        base = pose[p] @ REL[n] if p else REL[n].copy()
        b = bs[n]
        target = None
        if n == "hips":
            q = offset_q(*cv(HIPS_R, f)) @ rot(BASE["hips"])
            ht = cv(HIPS_T, f)
            lift = stance_lift(q, ht, bs, f)
            m = Matrix.LocRotScale(BASE["hips"].translation + vec((ht[0], ht[1], ht[2] + lift)), q, BASE["hips"].to_scale())
            b = base.inverted() @ m
            bs[n] = b; pose[n] = base @ b
            legs = {**leg(pose, bs, "L", cv(FOOT_L, f)), **leg(pose, bs, "R", cv(FOOT_R, f))}
            continue
        if n in SKIRT:
            b = base.inverted() @ (pose["hips"] @ BASE["hips"].inverted() @ BASE[n])
            bs[n] = b; pose[n] = base @ b
            continue
        if n in legs:
            target = legs[n]
        elif n in ("spine.001", "spine"):
            # the clip's own torso, uprighted against the pelvis, plus this turn (upper chest a little later)
            sf = float(cv(HATARM, f)[0])
            k = max(F0, min(F1, int(round(sf))))
            t = cv(TORSO_D, f - (0.0 if n == "spine.001" else 0.7)); w = 0.45 if n == "spine.001" else 1.0
            target = offset_q(*(t * w)) @ rot(ORIG[k][n])
        elif n == "head":
            k = max(F0, min(F1, int(round(float(cv(HATARM, f)[0])))))
            target = offset_q(*cv(HEAD_D, f - 0.8)) @ rot(ORIG[k]["head"])
        elif n == "neck":
            k = max(F0, min(F1, int(round(float(cv(HATARM, f)[0])))))
            target = offset_q(*(cv(HEAD_D, f) * .35)) @ rot(ORIG[k]["neck"])
        elif n in ("shoulder.L", "shoulder.R"):
            src_f = float(cv(GUNARM if n.endswith("L") else HATARM, f)[0])
            lift = SHOULDER_GUN.get(int(round(src_f)), 0.0) if n.endswith("L") else 0.0
            target = Quaternion(fwd, D(lift)) @ (rot(pose["spine"]) @ chest_rel(src_f, n))
        elif n.startswith(("upper_arm.", "fore_arm.", "hand.")):
            part, side = n.split(".")
            tb = GUNARM if side == "L" else HATARM
            src_f = float(cv(tb, f - ARM_LAG[part])[0])
            rel = chest_rel(src_f, n)
            target = rot(pose["spine"]) @ rel
        elif n == "hat-root":
            target = offset_q(float(cv(HAT_D, f)[0]), 0, 0) @ rot(base @ b)
        elif n.split(".")[0] in ("palm", "f_index", "f_middle", "f_ring", "f_pinky", "thumb"):
            k = max(F0, min(F1, int(round(float(cv(GUNARM if n.endswith("L") else HATARM, f)[0])))))
            b = basis[k][n].copy()
        if target is not None:
            b = set_rot(b, rot(base).inverted() @ target)
        bs[n] = b
        pose[n] = base @ b
    ba = brim_arm(f, pose)
    if ba: ik_arm(pose, bs, "L", ba[1], ba[0], -up * .85 + left * .55 - fwd * .1, f)
    NEW[f] = pose
    NEWBASIS[f] = bs
TOUCH = TOUCH + [n for n in ORDER if n.split(".")[0] in ("palm", "f_index", "f_middle", "f_ring", "f_pinky", "thumb") and not n.endswith("_end")]

# ------------------------------------------------------------------ gun
def hand_world(f, which):
    return (W[f] @ (NEW if which == "new" else ORIG)[f]["hand.L"])

H8, H21 = hand_world(SPIN_FROM, "orig"), hand_world(SPIN_TO, "orig")
REL8 = H8.inverted() @ GW[SPIN_FROM]
REL21 = H21.inverted() @ GW[SPIN_TO]
SPIN_LAST = max(SPIN_SHARE)
H9 = hand_world(9, "orig")
PIV = H9.inverted() @ EMPTY[9]
AX = (rot(H9).inverted() @ CIRCLEZ[9]).normalized()
for f in (12, 15, 18, 20):   # the disc should sit still in the hand frame
    Hf = hand_world(f, "orig")
    print("CHECK disc in hand f%d: pivot drift %.4f, axis %.2f deg" % (
        f, ((Hf.inverted() @ EMPTY[f]) - PIV).length,
        math.degrees((rot(Hf).inverted() @ CIRCLEZ[f]).normalized().angle(AX))))

# twirl in the gun's own plane: the gun's side normal (its local Z), on the side the disc normal points to
AX_GUN = (rot(REL8) @ Vector((0, 0, 1))).normalized()
if "discaxis" not in ARG:
    AX = AX_GUN if AX_GUN.dot(AX) > 0 else -AX_GUN

def about(theta):
    return Matrix.Translation(PIV) @ Quaternion(AX, theta).to_matrix().to_4x4() @ Matrix.Translation(-PIV)

def twist(q, axis):
    v = Vector((q.x, q.y, q.z))
    return 2 * math.atan2(v.dot(axis), q.w)

d = rot(REL21) @ rot(REL8).inverted()
tw = twist(d, AX)
G6, G8 = hand_world(6, "orig").inverted() @ GW[6], REL8
# flick direction: how the gun turned in the hand on f6..8 (it barely does; fall back to the world turn)
flick = twist(rot(GW[8]) @ rot(GW[6]).inverted(), (rot(H8) @ AX).normalized())
# the flick is too small to trust: the direction is set by hand (SPIN_DIR, temporary value).
# -1 read as the wrong way round in game (2026-12-21), so +1 is the default now; dir=-1 brings the old one back
SPIN_DIR = float(ARG.get("dir", 1))
sign = 1.0 if SPIN_DIR >= 0 else -1.0
base_turn = tw % (2 * math.pi) if sign > 0 else -((-tw) % (2 * math.pi))
TOTAL = base_turn + sign * SPIN_TURNS * 2 * math.pi
if abs(TOTAL) > (SPIN_TURNS + 0.5) * 2 * math.pi:   # keep about SPIN_TURNS turns whichever way the catch lies
    TOTAL -= sign * 2 * math.pi
RESID = REL21 @ (about(TOTAL) @ REL8).inverted()
rl, rq, _ = RESID.decompose()
print("CHECK spin: twist %.1f deg, flick %.1f, total %.1f deg, residual %.1f deg / %.4f" % (
    math.degrees(tw), math.degrees(flick), math.degrees(TOTAL), math.degrees(rq.angle), rl.length))

if "axischeck" in ARG:
    me = bpy.data.meshes.new_from_object(rev.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    scn.frame_set(F0)
    me = bpy.data.meshes.new_from_object(rev.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    me.transform(GW[F0].inverted() @ rev.matrix_world)
    import numpy as np
    co = np.array([v.co[:] for v in me.vertices])
    print("CHECK gun local bbox", co.min(0).round(3), co.max(0).round(3))
    ax_g = rot(REL8).inverted() @ AX
    print("CHECK spin axis in gun frame", [round(x, 3) for x in ax_g])
    piv_g = REL8.inverted() @ PIV
    print("CHECK pivot in gun frame", [round(x, 3) for x in piv_g])
CUM = {SPIN_FROM: 0.0}
acc = 0.0
for f in range(SPIN_FROM + 1, SPIN_LAST + 1):
    acc += SPIN_SHARE[f]
    CUM[f] = acc

def spin_rel(s):
    """gun in the hand frame at spin progress s (0..1)"""
    loc = rl * s
    corr = Matrix.LocRotScale(loc, Quaternion().slerp(rq, s), Vector((1, 1, 1)))
    return corr @ about(TOTAL * s) @ REL8

def gun_rel(f):
    if SPIN_FROM < f <= SPIN_LAST:
        return spin_rel(CUM[f])
    sf = gun_src(f)
    k = int(round(sf))
    rel = hand_world(k, "orig").inverted() @ GW[k]
    if f in CATCH_ROCK:
        rel = about(sign * D(CATCH_ROCK[f])) @ rel
    return rel

GUN_NEW = {f: hand_world(f, "new") @ gun_rel(f) for f in FR}
SPEED = {}
for f in FR[1:]:
    a = math.degrees((rot(GUN_NEW[f]) @ rot(GUN_NEW[f - 1]).inverted()).angle)
    SPEED[f] = min(a, 360 - a)
print("CHECK gun deg/frame:", " ".join("%d:%.0f" % (f, SPEED[f]) for f in range(6, 26)))

# ------------------------------------------------------------------ write keys
def write_keys():
    # keyframe_insert replaces the baked key at the same frame
    prevq = {}
    for f in FR:
        for n in TOUCH + LEGS:
            pb = body.pose.bones[n]
            pb.matrix_basis = NEWBASIS[f][n]
            if n == "hips" or n in SKIRT:
                pb.keyframe_insert("location", frame=f)
            if pb.rotation_mode == "QUATERNION":
                q = pb.rotation_quaternion.copy()
                if n in prevq:
                    q.make_compatible(prevq[n])
                pb.rotation_quaternion = q
                prevq[n] = q
                pb.keyframe_insert("rotation_quaternion", frame=f)
            else:
                pb.keyframe_insert("rotation_euler", frame=f)
        # the source moves the gun OBJECT in one frame (20->21) while the bone jumps back: in between the gun flew off. hold it still
        gun.matrix_world = GOBJ[F0]
        for ch in ("location", "rotation_quaternion" if gun.rotation_mode == "QUATERNION" else "rotation_euler", "scale"): gun.keyframe_insert(ch, frame=f)
        cb = gun.pose.bones["COG"]
        cb.matrix_basis = cog.bone.matrix_local.inverted() @ GOBJ[F0].inverted() @ GUN_NEW[f]
        if cb.rotation_mode == "QUATERNION":
            q = cb.rotation_quaternion.copy()
            if "COG" in prevq:
                q.make_compatible(prevq["COG"])
            cb.rotation_quaternion = q
            prevq["COG"] = q
            cb.keyframe_insert("rotation_quaternion", frame=f)
        else:
            cb.keyframe_insert("rotation_euler", frame=f)
        cb.keyframe_insert("location", frame=f)
        cb.keyframe_insert("scale", frame=f)
        e = bpy.data.objects["Empty"]
        e.scale = (0.0001, 0.0001, 0.0001)
        e.keyframe_insert("scale", frame=f)

# ------------------------------------------------------------------ render setup
TEX = {"face": "Assets/Characters/C/Textures/C-head.png", "body": "Assets/Characters/C/Textures/C-body.png",
       "Material.008": "Assets/Characters/C/Textures/C-clothes.png",
       "Material.009": "Assets/Characters/C/Textures/C-hair.png",
       "Material": "Assets/Weapons/Revolver/Revolver.png"}

def tex_for(name):
    if name.startswith("face.00") and name != "face.002":
        return TEX["face"]
    if name.startswith("body"):
        return TEX["body"]
    return TEX.get(name)

def setup_look():
    scn.render.engine = "BLENDER_EEVEE"
    scn.eevee.taa_render_samples = 8
    scn.render.resolution_x, scn.render.resolution_y = 560, 700
    w = bpy.data.worlds.new("w")
    scn.world = w
    w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (0.62, 0.64, 0.7, 1)
    w.node_tree.nodes["Background"].inputs[1].default_value = 0.9
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy = 3.0
    sun.rotation_euler = (D(50), D(10), D(-35))
    scn.collection.objects.link(sun)
    outline = bpy.data.materials.new("outline")
    outline.use_backface_culling = True
    outline.use_nodes = True
    bsdf = outline.node_tree.nodes["Principled BSDF"]
    bsdf.inputs["Base Color"].default_value = (0.02, 0.015, 0.02, 1)
    bsdf.inputs["Roughness"].default_value = 1
    for m in bpy.data.materials:
        if m is outline or not m.use_nodes:
            continue
        path = tex_for(m.name)
        nt = m.node_tree
        bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf is None:
            continue
        bsdf.inputs["Roughness"].default_value = 0.9
        if "Specular IOR Level" in bsdf.inputs:
            bsdf.inputs["Specular IOR Level"].default_value = 0.1
        if path and os.path.exists(os.path.join(REPO, path)):
            img = bpy.data.images.load(os.path.join(REPO, path), check_existing=True)
            t = nt.nodes.new("ShaderNodeTexImage")
            t.image = img
            nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
        elif m.name == "Material.007":
            bsdf.inputs["Base Color"].default_value = (0.08, 0.06, 0.1, 1)
    for o in bpy.data.objects:
        if o.type != "MESH" or o.name.startswith("Circle") or not o.data.vertices:
            continue
        o.data.materials.append(outline)
        s = o.modifiers.new("outline", "SOLIDIFY")
        s.thickness = -0.006 if o.name != "revolver" else -0.03
        s.use_flip_normals = True
        s.use_rim = False
        s.material_offset = len(o.data.materials) - 1
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scn.collection.objects.link(cam)
    scn.camera = cam
    W0 = W[F0]
    head = W0 @ ORIG[F0]["head"].translation
    wf = (W0.to_3x3() @ fwd).normalized()
    wr = (W0.to_3x3() @ right).normalized()
    if ARG.get("view") == "close":
        target = head + Vector((0, 0, -0.12)) + wr * 0.05
        pos = target + wf * 1.25 - wr * 0.35 + Vector((0, 0, 0.05))
    else:
        target = head + Vector((0, 0, -0.33)) + wr * -0.05
        pos = target + wf * 2.05 - wr * 0.75 + Vector((0, 0, 0.12))
    cam.location = pos
    cam.rotation_euler = (target - pos).to_track_quat("-Z", "Y").to_euler()
    cam.data.lens = 50

def frames_arg():
    a, b = ARG.get("frames", "%d-%d" % (F0, T1)).split("-")
    return list(range(int(a), int(b) + 1))

def render(tag, frames):
    for f in frames:
        scn.frame_set(f)
        scn.render.filepath = os.path.join(OUT, "%s%s_%02d.png" % (tag, ARG.get("view", ""), f))
        bpy.ops.render.render(write_still=True)

# ------------------------------------------------------------------ smear previews
def gun_mesh_local():
    dg = bpy.context.evaluated_depsgraph_get()
    scn.frame_set(F0)
    dg = bpy.context.evaluated_depsgraph_get()
    mod = rev.modifiers.get("outline")
    if mod:
        mod.show_render = mod.show_viewport = False
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(rev.evaluated_get(dg))
    if mod:
        mod.show_render = mod.show_viewport = True
    me.transform(GW[F0].inverted() @ rev.matrix_world)
    return me

def ghost_material(name, color, alpha):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.surface_render_method = "BLENDED"
    m.use_backface_culling = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = color
    b.inputs["Alpha"].default_value = alpha
    b.inputs["Emission Color"].default_value = color
    b.inputs["Emission Strength"].default_value = 0.6
    return m

def flat_material(name, color, alpha):
    """flat silhouette (no shading), like a toon multiple"""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    m.surface_render_method = "DITHERED"
    nt = m.node_tree
    for n in list(nt.nodes):
        if n.type != "OUTPUT_MATERIAL":
            nt.nodes.remove(n)
    e = nt.nodes.new("ShaderNodeEmission")
    e.inputs["Color"].default_value = color
    t = nt.nodes.new("ShaderNodeBsdfTransparent")
    mix = nt.nodes.new("ShaderNodeMixShader")
    mix.inputs[0].default_value = alpha
    nt.links.new(t.outputs[0], mix.inputs[1])
    nt.links.new(e.outputs[0], mix.inputs[2])
    nt.links.new(mix.outputs[0], nt.nodes["Material Output"].inputs["Surface"])
    return m

def smear(style, frames):
    me = gun_mesh_local()
    # pivot (trigger finger) and barrel tip in the gun's frame
    piv_g = (spin_rel(0).inverted() @ PIV)
    tip = max((v.co for v in me.vertices), key=lambda c: (c - piv_g).length)
    made = []
    def ghost(mat_world, mat):
        o = bpy.data.objects.new("ghost", me)
        o.data = me.copy()
        o.data.materials.clear()
        o.data.materials.append(mat)
        o.matrix_world = mat_world
        scn.collection.objects.link(o)
        made.append(o)
    def at(f, s_back):
        # gun world at progress s_back before frame f's spin progress, hand held at frame f
        s = CUM[f] - s_back
        return hand_world(f, "new") @ spin_rel(s)
    for f in frames:
        for o in made:
            bpy.data.objects.remove(o)
        made.clear()
        if f in CUM and f - 1 in CUM and SPEED.get(f, 0) >= SMEAR_MIN:
            step = CUM[f] - CUM[f - 1]
            if style == "A":       # multiples: two fading copies a third and two thirds of a frame back
                ghost(at(f, step / 2), flat_material("gA1", (0.92, 0.88, 0.94, 1), 0.6))
                ghost(at(f, step), flat_material("gA2", (0.92, 0.88, 0.94, 1), 0.32))
            elif style == "B":     # fan: many faint copies filling the whole frame of turn
                for k in range(1, 7):
                    ghost(at(f, step * k / 7), ghost_material("gB%d" % k, (0.16, 0.12, 0.15, 1), 0.2 * (1 - k / 8)))
            elif style == "C":     # arc: tapered crescent traced by the barrel between last frame and now
                n = 14
                verts, faces = [], []
                for k in range(n + 1):
                    s = step * 1.2 * (1 - k / n)
                    m = at(f, s) if CUM[f] - s >= 0 else at(f, CUM[f])
                    w = k / n
                    outer = m @ tip
                    inner = m @ (piv_g + (tip - piv_g) * (1 - 0.22 * w))
                    verts += [inner, outer]
                    if k:
                        i = 2 * k
                        faces.append((i - 2, i - 1, i + 1, i))
                rib = bpy.data.meshes.new("arc")
                rib.from_pydata(verts, [], faces)
                o = bpy.data.objects.new("arc", rib)
                mat = ghost_material("arc", (1.0, 0.95, 0.97, 1), 0.75)
                mat.use_backface_culling = False
                o.data.materials.append(mat)
                scn.collection.objects.link(o)
                made.append(o)
                edge = bpy.data.meshes.new("arc2")
                ev = []
                for k in range(n + 1):
                    s = step * 1.2 * (1 - k / n)
                    m = at(f, s) if CUM[f] - s >= 0 else at(f, CUM[f])
                    w = k / n
                    a = m @ (piv_g + (tip - piv_g) * 1.0)
                    b = m @ (piv_g + (tip - piv_g) * (1.0 + 0.06 * w))
                    ev += [a, b]
                edge.from_pydata(ev, [], faces)
                o2 = bpy.data.objects.new("arc2", edge)
                mat2 = ghost_material("arc2", (0.81, 0.24, 0.41, 1), 0.95)
                mat2.use_backface_culling = False
                o2.data.materials.append(mat2)
                scn.collection.objects.link(o2)
                made.append(o2)
        scn.frame_set(f)
        scn.render.filepath = os.path.join(OUT, "smear%s_%02d.png" % (style, f))
        bpy.ops.render.render(write_still=True)
    print("SMEAR", style, "frames", [f for f in frames if SPEED.get(f, 0) >= SMEAR_MIN and f in CUM])

# ------------------------------------------------------------------ run
modes = ARG.get("render", "").split(",") if "render" in ARG else []
if modes:
    setup_look()
if "orig" in modes:
    render("orig", frames_arg())
write_keys()
for c in ("Circle", "Circle.001", "Circle.002"):
    bpy.data.objects[c].hide_render = True
if "new" in modes:
    render("new", frames_arg())
if "smear" in modes:
    fr = [f for f in frames_arg() if 7 <= f <= 23]
    for style in ARG.get("styles", "A,B,C").split(","):
        smear(style, fr)
def all_fcurves(act):
    try:
        return list(act.fcurves)
    except AttributeError:
        out = []
        for layer in act.layers:
            for strip in layer.strips:
                for cb in strip.channelbags:
                    out.extend(cb.fcurves)
        return out

CHECK_FRAMES = [2, 6, 10, 13, 16, 21, 26, 30, 35, 40, 56, 66, 78]

def snapshot():
    out = {}
    for f in CHECK_FRAMES:
        scn.frame_set(f)
        a = bpy.data.objects["Armature.001"]
        g = bpy.data.objects["Armature"]
        d = {n: (a.matrix_world @ a.pose.bones[n].head).copy() for n in
             ("hips", "head", "hand.L", "hand.R", "foot.L", "f_index.03.L", "hat.001")}
        cm = g.matrix_world @ g.pose.bones["COG"].matrix
        d["gun"] = cm.translation.copy()
        d["gun_tip"] = cm @ Vector((0, 1.4, 0))
        out[f] = d
    return out

if "fbx" in ARG:
    if modes:
        raise SystemExit("fbx= is exported from a clean run: leave out render=")
    path = os.path.abspath(ARG["fbx"])
    for n in ("Circle", "Circle.001", "Circle.002", "Empty"):   # the old spin disc is drawn by code now
        bpy.data.objects.remove(bpy.data.objects[n])
    want = snapshot()
    # Blender writes frame f at FBX time f and reads FBX time t back as frame t + 1; the source clip starts at
    # FBX time 1 (frame 2 here), so every key moves one frame earlier before export
    for act in bpy.data.actions:
        for fc in all_fcurves(act):
            for k in fc.keyframe_points:
                k.co.x -= 1
                k.handle_left.x -= 1
                k.handle_right.x -= 1
    scn.frame_start, scn.frame_end = F0 - 1, T1 - 1
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=False, object_types={"ARMATURE", "MESH"},
        use_mesh_modifiers=False, mesh_smooth_type="OFF", add_leaf_bones=False,
        bake_anim=True, bake_anim_use_all_bones=True, bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True, bake_anim_step=1.0,
        bake_anim_simplify_factor=0.0, path_mode="AUTO", embed_textures=False)
    print("FBX " + path)
    # read it back and compare with what was keyed
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath=path)
    scn = bpy.context.scene
    got = snapshot()
    worst = max((want[f][k] - got[f][k]).length for f in CHECK_FRAMES for k in want[f])
    print("CHECK reimport worst position difference %.5f (model units)" % worst)
    print("CHECK reimport actions", sorted((a.name, tuple(a.frame_range)) for a in bpy.data.actions))
    print("CHECK reimport objects", sorted(o.name for o in bpy.data.objects))
print("DONE")
