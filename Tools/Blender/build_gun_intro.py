"""Rework of the new-game gun intro cut-scene (Assets/Resources/Cutscenes/GunIntro.fbx). docs/GAME.md

    blender -b --factory-startup --python Tools/Blender/build_gun_intro.py -- <source GunIntro.fbx> <out dir>
        [fbx=<out.fbx>] [render=orig,new,smear] [frames=2-78] [view=close]

<source> is the teammate's original clip (git show cc4cc9a:Assets/Resources/Cutscenes/GunIntro.fbx), never the
output of this script. The source is 24 fps, frames 2..56, baked one key per frame; the output adds a
breathing hold f57..78 (the code shortens its frozen hold by the same time). It was authored with the gun in the LEFT hand; the game
mirrors model and cameras so it reads as the right hand. Renders here are flipped horizontally afterwards.

What this draft changes (all values are hand-written per-frame tables below, temporary):
- the gun no longer vanishes during the spin (f9-20): it stays in the hand and spins about the trigger finger
  on the plane the old disc showed, two full turns plus the catch, then rocks once in the grip;
- forearm and hand follow the upper arm a little late (overlap), relative to the chest;
- chest, waist, shoulders and head get small per-frame offsets: look at the gun, turn with the sweep,
  lift on the catch, side-bend while the other hand goes up to the hat, breathe in the holds;
- the hat hand takes a shorter, closer path instead of the wide outward arc.
Smear drafts (render=smear) only preview what game code would draw; they are not baked into the clip.
"""
import bpy, os, sys, math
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

# ------------------------------------------------------------------ tables (degrees, frames 2..56; temporary)
# torso offset (pitch +back, yaw +toward gun side = character's left, roll +top toward character's right).
# 40% goes to the waist (spine.001), 60% to the chest (spine).
TORSO = {
    2: (0.0, 0.0, 0.0), 3: (0.3, 0.0, 0.0), 4: (0.6, 0.0, 0.0), 5: (0.7, 0.3, 0.0), 6: (0.2, 0.8, 0.0),
    7: (-0.4, 1.2, 0.2), 8: (-0.6, 1.4, 0.3), 9: (-0.5, 1.8, 0.5), 10: (-0.3, 2.4, 0.7), 11: (-0.1, 3.0, 0.9),
    12: (0.1, 3.6, 1.1), 13: (0.3, 4.1, 1.3), 14: (0.4, 4.5, 1.4), 15: (0.5, 4.8, 1.5), 16: (0.6, 5.0, 1.5),
    17: (0.6, 5.1, 1.5), 18: (0.7, 5.1, 1.4), 19: (0.8, 5.0, 1.3), 20: (0.9, 4.8, 1.2), 21: (1.2, 4.5, 1.0),
    22: (1.5, 4.1, 0.8), 23: (1.6, 3.7, 0.6), 24: (1.5, 3.3, 0.5), 25: (1.3, 2.9, 0.4), 26: (1.0, 2.4, 0.3),
    27: (0.6, 1.8, 0.2), 28: (0.3, 1.2, 0.1), 29: (0.1, 0.7, 0.0), 30: (0.0, 0.3, -0.2), 31: (-0.1, 0.0, -0.5),
    32: (-0.3, -0.4, -0.9), 33: (-0.5, -0.8, -1.3), 34: (-0.7, -1.2, -1.7), 35: (-0.9, -1.5, -2.0),
    36: (-1.1, -1.7, -2.2), 37: (-1.2, -1.8, -2.3), 38: (-1.3, -1.8, -2.3), 39: (-1.4, -1.7, -2.2),
    40: (-1.5, -1.6, -2.1), 41: (-1.5, -1.5, -2.0), 42: (-1.4, -1.4, -1.9), 43: (-1.3, -1.3, -1.8),
    44: (-1.1, -1.3, -1.8), 45: (-0.9, -1.3, -1.8), 46: (-0.7, -1.3, -1.8), 47: (-0.5, -1.3, -1.8),
    48: (-0.4, -1.3, -1.8), 49: (-0.4, -1.3, -1.8), 50: (-0.5, -1.3, -1.8), 51: (-0.6, -1.3, -1.8),
    52: (-0.8, -1.3, -1.8), 53: (-0.9, -1.3, -1.8), 54: (-1.0, -1.3, -1.8), 55: (-1.0, -1.3, -1.8),
    56: (-1.0, -1.3, -1.8), 57: (-1.0, -1.3, -1.8), 58: (-0.9, -1.3, -1.8), 59: (-0.8, -1.3, -1.8),
    60: (-0.6, -1.3, -1.8), 61: (-0.4, -1.3, -1.8), 62: (-0.3, -1.3, -1.8), 63: (-0.2, -1.3, -1.8),
    64: (-0.2, -1.3, -1.8), 65: (-0.3, -1.3, -1.8), 66: (-0.4, -1.3, -1.8), 67: (-0.6, -1.3, -1.8),
    68: (-0.8, -1.3, -1.8), 69: (-0.9, -1.3, -1.8), 70: (-1.0, -1.3, -1.8), 71: (-1.0, -1.3, -1.8),
    72: (-0.9, -1.3, -1.8), 73: (-0.8, -1.3, -1.8), 74: (-0.6, -1.3, -1.8), 75: (-0.5, -1.3, -1.8),
    76: (-0.4, -1.3, -1.8), 77: (-0.4, -1.3, -1.8), 78: (-0.4, -1.3, -1.8)}
# head offset on top of the clip (pitch +up, yaw +toward gun side, roll): watch the gun, chin up on the catch,
# settle after the hand reaches the brim
HEAD = {
    2: (0, 0, 0), 3: (0, 0, 0), 4: (0, 0, 0), 5: (0, 0, 0), 6: (0, 0.5, 0), 7: (-0.5, 1.5, 0), 8: (-1.0, 2.5, 0.3),
    9: (-1.5, 3.5, 0.6), 10: (-2.0, 4.5, 0.8), 11: (-2.3, 5.3, 1.0), 12: (-2.5, 5.8, 1.1), 13: (-2.6, 6.0, 1.2),
    14: (-2.6, 6.0, 1.2), 15: (-2.5, 5.8, 1.2), 16: (-2.3, 5.4, 1.1), 17: (-2.0, 4.9, 1.0), 18: (-1.7, 4.3, 0.9),
    19: (-1.4, 3.7, 0.8), 20: (-1.1, 3.1, 0.7), 21: (-0.6, 2.5, 0.6), 22: (0.0, 1.8, 0.5), 23: (0.6, 1.1, 0.4),
    24: (1.0, 0.5, 0.3), 25: (1.1, 0.0, 0.2), 26: (1.0, -0.4, 0.1), 27: (0.8, -0.6, 0.0), 28: (0.6, -0.7, 0.0),
    29: (0.4, -0.7, 0.0), 30: (0.2, -0.6, 0.0), 31: (0.0, -0.5, 0.0), 32: (-0.2, -0.4, 0), 33: (-0.4, -0.3, 0),
    34: (-0.5, -0.2, 0), 35: (-0.6, -0.1, 0), 36: (-0.6, 0, 0), 37: (-0.5, 0, 0), 38: (-0.3, 0, 0),
    39: (-0.2, 0, 0), 40: (-0.5, 0, 0), 41: (-0.8, 0, 0), 42: (-1.0, 0, 0), 43: (-0.8, 0, 0), 44: (-0.4, 0, 0),
    45: (0.0, 0, 0), 46: (0.2, 0, 0), 47: (0.3, 0, 0), 48: (0.3, 0, 0), 49: (0.2, 0, 0), 50: (0.1, 0, 0),
    51: (0.0, 0, 0), 52: (-0.1, 0, 0), 53: (-0.2, 0, 0), 54: (-0.2, 0, 0), 55: (-0.2, 0, 0), 56: (-0.2, 0, 0),
    57: (-0.2, 0, 0), 58: (-0.1, 0, 0), 59: (0.0, 0, 0), 60: (0.1, 0, 0), 61: (0.2, 0, 0), 62: (0.2, 0, 0),
    63: (0.2, 0, 0), 64: (0.1, 0, 0), 65: (0.0, 0, 0), 66: (-0.1, 0, 0), 67: (-0.2, 0, 0), 68: (-0.3, 0, 0),
    69: (-0.3, 0, 0), 70: (-0.3, 0, 0), 71: (-0.2, 0, 0), 72: (-0.1, 0, 0), 73: (0.0, 0, 0), 74: (0.1, 0, 0),
    75: (0.1, 0, 0), 76: (0.1, 0, 0), 77: (0.1, 0, 0), 78: (0.1, 0, 0)}
# shoulder lift (degrees): gun side while the arm is out, hat side while the hand is up
SHOULDER_GUN = {10: .5, 11: 1, 12: 1.6, 13: 2.2, 14: 2.7, 15: 3.1, 16: 3.4, 17: 3.6, 18: 3.7, 19: 3.7, 20: 3.6,
                21: 3.4, 22: 3.1, 23: 2.8, 24: 2.5, 25: 2.2, 26: 1.8, 27: 1.2, 28: 0.6, 29: 0.1, 30: -0.3,
                31: -0.4, 32: -0.3, 33: -0.2, 34: -0.1}
SHOULDER_HAT = {32: 0.5, 33: 1.3, 34: 2.3, 35: 3.4, 36: 4.4, 37: 5.2, 38: 5.7, 39: 5.9, 40: 5.8, 41: 5.5,
                42: 5.0, 43: 4.6, 44: 4.3, 45: 4.1, 46: 4.0, 47: 4.0, 48: 4.1, 49: 4.2, 50: 4.2, 51: 4.1,
                52: 4.0, 53: 3.9, 54: 3.9, 55: 3.9, 56: 4.0, 57: 4.0, 58: 4.1, 59: 4.2, 60: 4.2,
                61: 4.3, 62: 4.3, 63: 4.2, 64: 4.1, 65: 4.0, 66: 3.9, 67: 3.9, 68: 3.8, 69: 3.8, 70: 3.9,
                71: 4.0, 72: 4.0, 73: 4.1, 74: 4.2, 75: 4.2, 76: 4.2, 77: 4.2, 78: 4.2}
# overlap: how many frames each bone trails behind the clip (relative to the chest). Unlisted frames: 0.
def lag_table(pairs):
    out = {}
    for (a, b), v in pairs:
        for f in range(a, b + 1):
            out[f] = v
    return out
LAG = {
    "fore_arm.L": lag_table([((12, 31), 1.0), ((32, 32), 0.5)]),
    "hand.L": lag_table([((11, 11), 0.5), ((12, 30), 1.5), ((31, 31), 1.0), ((32, 32), 0.5)]),
    "fore_arm.R": lag_table([((31, 42), 1.0)]),
    "hand.R": lag_table([((31, 42), 2.0), ((43, 43), 1.0)]),
}
# hat hand: blend the upper and fore arm toward a direct turn from the f30 pose to the f39 pose
HAT_FROM, HAT_TO = 30, 39
HAT_PROGRESS = {30: 0, 31: .04, 32: .12, 33: .25, 34: .40, 35: .55, 36: .70, 37: .82, 38: .91, 39: .97, 40: 1}
HAT_WEIGHT = {31: .2, 32: .4, 33: .55, 34: .6, 35: .6, 36: .55, 37: .45, 38: .3, 39: .15}
# hat hand: keep the upper arm closer to the body and a little forward on the way up (adduct, flex forward)
HAT_TUCK = {31: (4, 3), 32: (10, 6), 33: (16, 9), 34: (20, 10), 35: (20, 9), 36: (16, 7), 37: (10, 4),
            38: (5, 2), 39: (2, 1)}
HAT_WEIGHT = {k: v * float(ARG.get("hatw", 1.0)) for k, v in HAT_WEIGHT.items()}
# gun spin: share of the total turn done by each frame (f9..f21), then rocking in the grip after the catch
SPIN_SHARE = {9: .04, 10: .07, 11: .10, 12: .12, 13: .13, 14: .13, 15: .12, 16: .10, 17: .08, 18: .06,
              19: .03, 20: .015, 21: .005}
SPIN_TURNS = int(ARG.get("turns", 2))
SPIN_FROM, SPIN_TO = 8, 21
CATCH_ROCK = {22: 8.0, 23: 3.0, 24: -1.0}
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

NEW = {}
NEWBASIS = {}
for f in FR:
    bs = {n: m.copy() for n, m in basis[f].items()}
    pose = {}
    for n in ORDER:
        p = PARENT[n]
        base = pose[p] @ REL[n] if p else REL[n].copy()
        b = bs[n]
        cur = rot(base @ b)
        target = None
        if n in ("spine.001", "spine"):
            t = TORSO[f]
            share = 0.4 if n == "spine.001" else 0.6
            target = offset_q(t[0] * share, t[1] * share, t[2] * share) @ cur
        elif n == "head":
            h = HEAD[f]
            target = offset_q(*h) @ cur
        elif n in ("shoulder.L", "shoulder.R"):
            lift = (SHOULDER_GUN if n.endswith("L") else SHOULDER_HAT).get(f, 0.0)
            target = Quaternion(fwd, D(lift if n.endswith("L") else -lift)) @ cur
        elif n.startswith(("upper_arm.", "fore_arm.", "hand.")) and n in TOUCH:
            lag = LAG.get(n, {}).get(f, 0.0)
            rel = chest_rel(f - lag, n)
            if n in ("upper_arm.R", "fore_arm.R") and f in HAT_WEIGHT:
                direct = chest_rel(HAT_FROM, n).slerp(chest_rel(HAT_TO, n), HAT_PROGRESS[f])
                rel = rel.slerp(direct, HAT_WEIGHT[f])
            target = rot(pose["spine"]) @ rel
            if n == "upper_arm.R" and f in HAT_TUCK and "notuck" not in ARG:
                add, flex = HAT_TUCK[f]
                target = Quaternion(right, D(flex)) @ Quaternion(fwd, D(add)) @ target
        if target is not None:
            b = set_rot(b, rot(base).inverted() @ target)
            bs[n] = b
        pose[n] = base @ b
    NEW[f] = pose
    NEWBASIS[f] = bs

# ------------------------------------------------------------------ gun
def hand_world(f, which):
    return (W[f] @ (NEW if which == "new" else ORIG)[f]["hand.L"])

H8, H21 = hand_world(SPIN_FROM, "orig"), hand_world(SPIN_TO, "orig")
REL8 = H8.inverted() @ GW[SPIN_FROM]
REL21 = H21.inverted() @ GW[SPIN_TO]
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
for f in range(SPIN_FROM + 1, SPIN_TO + 1):
    acc += SPIN_SHARE[f]
    CUM[f] = acc

def spin_rel(s):
    """gun in the hand frame at spin progress s (0..1)"""
    loc = rl * s
    corr = Matrix.LocRotScale(loc, Quaternion().slerp(rq, s), Vector((1, 1, 1)))
    return corr @ about(TOTAL * s) @ REL8

def gun_rel(f):
    if SPIN_FROM < f < SPIN_TO + 1 and f in CUM:
        return spin_rel(CUM[f])
    Hf = hand_world(f, "orig")
    rel = Hf.inverted() @ GW[f]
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
        for n in TOUCH:
            pb = body.pose.bones[n]
            pb.matrix_basis = NEWBASIS[f][n]
            if pb.rotation_mode == "QUATERNION":
                q = pb.rotation_quaternion.copy()
                if n in prevq:
                    q.make_compatible(prevq[n])
                pb.rotation_quaternion = q
                prevq[n] = q
                pb.keyframe_insert("rotation_quaternion", frame=f)
            else:
                pb.keyframe_insert("rotation_euler", frame=f)
        cb = gun.pose.bones["COG"]
        cb.matrix_basis = cog.bone.matrix_local.inverted() @ GOBJ[f].inverted() @ GUN_NEW[f]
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
