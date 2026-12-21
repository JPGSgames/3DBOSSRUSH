"""Sniper rifle parts that unfold out of C's revolver (sniper skill, docs/intent/sniper-skill.md).

    blender -b --factory-startup --python Tools/Blender/build_sniper.py -- <out dir> draft=A|B|C
        [render=1] [frames=1] [fbx=<out.fbx>]

The revolver itself is never changed. Every new part (telescoping barrel, muzzle brake, scope, stock) is a separate
object painted with the revolver's own texture (Revolver.png): flat colour patches and the two playing cards on it,
so the rifle reads as the same gun. Parts hang off the revolver's COG bone, so in the game the code can lay this FBX's
COG onto the real revolver's COG and everything lines up.

The unfold is baked as object animation, MORPH frames at FPS (0.6 s, temporary): frame 0 = revolver (all parts hidden
inside the barrel or shrunk to nothing), last frame = rifle. The game samples that clip forward to transform and
backward to turn back, so timing lives here and only the speed lives in code.

    render=1  stills at stages 0 / 0.35 / 0.65 / 1 (three-quarter view) and a side view of the rifle -> <out>/<draft>_*.png
    frames=1  one three-quarter frame per morph frame (for the preview GIF) -> <out>/<draft>_f##.png
    fbx=path  export the armature, parts and the SniperMuzzle / ScopeEye empties (no revolver mesh)

All sizes and timings are temporary values.
"""
import bpy, bmesh, os, sys, math
from math import radians as D
from mathutils import Vector, Matrix, Euler

argv = sys.argv[sys.argv.index("--") + 1:]
OUT = argv[0]
ARG = dict(a.split("=", 1) if "=" in a else (a, "1") for a in argv[1:])
DRAFT = ARG.get("draft", "A").upper()
os.makedirs(OUT, exist_ok=True)
REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
REVOLVER = os.path.join(REPO, "Assets", "Weapons", "Revolver", "Revolver.fbx")
TEXTURE = os.path.join(REPO, "Assets", "Weapons", "Revolver", "Revolver.png")

FPS = 60
MORPH = 36                # frames: 0.6 s (temporary)

# Revolver.png: points inside flat colour patches (u, v) and the two card faces (u0, v0, u1, v1)
PATCH = {"crimson": (0.104, 0.12), "white": (0.439, 0.275), "black": (0.43, 0.663),
         "dark": (0.713, 0.561), "pink": (0.564, 0.585), "hot": (0.854, 0.922)}
CARD = {"spade": (0.0, 0.6196, 0.1768, 0.9648), "diamond": (0.8237, 0.0005, 0.9995, 0.33)}

# revolver geometry measured from Revolver.fbx (Blender space: barrel points -X, up +Z)
BZ = 0.902                # bore axis height
MUZZLE_X = -1.618
TOP_Z = 1.235             # top strap over the cylinder, x -1.30 .. -0.60


# ------------------------------------------------------------------ mesh pieces (built in revolver space)
def _uv(bm):
    return bm.loops.layers.uv.active or bm.loops.layers.uv.new("UVMap")


def _faces(verts):
    return list({f for v in verts for f in v.link_faces})


def paint(bm, faces, color):
    uv, p = _uv(bm), PATCH[color]
    for f in faces:
        for l in f.loops:
            l[uv].uv = p


def card_faces(bm, faces, card, axis):
    """Faces whose normal points along +-axis get the card picture, mapped over their own bounds (long side = card
    height); the rest of the piece is white like the card's edge."""
    uv = _uv(bm)
    u0, v0, u1, v1 = CARD[card]
    ai = "xyz".index(axis)
    others = [i for i in range(3) if i != ai]
    flat = [f for f in faces if abs(f.normal[ai]) > 0.7]
    paint(bm, [f for f in faces if f not in flat], "white")
    for f in flat:
        pts = [v.co for v in f.verts]
        a, b = others
        ext = [max(p[i] for p in pts) - min(p[i] for p in pts) for i in (a, b)]
        lo = [min(p[i] for p in pts) for i in (a, b)]
        long_i = 0 if ext[0] >= ext[1] else 1
        for l in f.loops:
            s = [(l.vert.co[i] - lo[k]) / max(ext[k], 1e-6) for k, i in enumerate((a, b))]
            vv, uu = s[long_i], s[1 - long_i]
            if f.normal[ai] < 0:
                uu = 1 - uu
            l[uv].uv = (u0 + (u1 - u0) * uu, v0 + (v1 - v0) * vv)


def cyl(bm, x0, x1, r, color, y=0.0, z=BZ, r1=None, seg=24):
    """Cylinder (or cone when r1 is given: r at x0, r1 at x1) along X."""
    lo, hi = min(x0, x1), max(x0, x1)
    ra, rb = (r, r if r1 is None else r1) if x0 <= x1 else (r if r1 is None else r1, r)
    m = Matrix.Translation(((lo + hi) / 2, y, z)) @ Matrix.Rotation(D(90), 4, "Y")
    # cone local -Z end maps to +X after the rotation, so radius1 belongs to the high-x end
    g = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=seg, radius1=rb, radius2=ra,
                              depth=hi - lo, matrix=m)
    fs = _faces(g["verts"])
    paint(bm, fs, color)
    return fs


def cyl_z(bm, x, y, z0, z1, r, color, seg=16):
    m = Matrix.Translation((x, y, (z0 + z1) / 2))
    g = bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=seg, radius1=r, radius2=r,
                              depth=z1 - z0, matrix=m)
    fs = _faces(g["verts"])
    paint(bm, fs, color)
    return fs


def box(bm, x0, x1, y0, y1, z0, z1, color=None, card=None, axis="y"):
    m = Matrix.Translation(((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2)) @ Matrix.Diagonal(
        (abs(x1 - x0), abs(y1 - y0), abs(z1 - z0), 1))
    g = bmesh.ops.create_cube(bm, size=1.0, matrix=m)
    fs = _faces(g["verts"])
    bm.normal_update()
    if card:
        card_faces(bm, fs, card, axis)
    else:
        paint(bm, fs, color)
    return fs


def slab(bm, pts_xz, y0, y1, color=None, card=None):
    """Polygon in the XZ plane (counter-clockwise seen from +Y), extruded from y0 to y1."""
    a = [bm.verts.new((x, y0, z)) for x, z in pts_xz]
    b = [bm.verts.new((x, y1, z)) for x, z in pts_xz]
    fs = [bm.faces.new(list(reversed(b))), bm.faces.new(a)]
    n = len(pts_xz)
    for i in range(n):
        j = (i + 1) % n
        fs.append(bm.faces.new((a[i], a[j], b[j], b[i])))
    bmesh.ops.recalc_face_normals(bm, faces=fs)
    bm.normal_update()
    if card:
        card_faces(bm, fs, card, "y")
    else:
        paint(bm, fs, color)
    return fs


def prism_x(bm, pts_yz, x0, x1, color):
    """Polygon in the YZ plane extruded along X (diamond muzzle brake)."""
    a = [bm.verts.new((x0, y, z)) for y, z in pts_yz]
    b = [bm.verts.new((x1, y, z)) for y, z in pts_yz]
    fs = [bm.faces.new(a), bm.faces.new(list(reversed(b)))]
    n = len(pts_yz)
    for i in range(n):
        j = (i + 1) % n
        fs.append(bm.faces.new((a[i], b[i], b[j], a[j])))
    bmesh.ops.recalc_face_normals(bm, faces=fs)
    paint(bm, fs, color)
    return fs


# ------------------------------------------------------------------ scene
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.fps = FPS
scene.frame_start, scene.frame_end = 0, MORPH
bpy.ops.import_scene.fbx(filepath=REVOLVER)
ARM = next(o for o in bpy.data.objects if o.type == "ARMATURE")
GUN = next(o for o in bpy.data.objects if o.type == "MESH")

MAT = bpy.data.materials.new("Revolver")
MAT.use_nodes = True
nt = MAT.node_tree
tex = nt.nodes.new("ShaderNodeTexImage")
tex.image = bpy.data.images.load(TEXTURE)
bsdf = nt.nodes.get("Principled BSDF")
nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
nt.nodes.active = tex
GUN.data.materials.clear()
GUN.data.materials.append(MAT)

COG = ARM.data.bones["COG"]
COG_MAT = ARM.matrix_world @ COG.matrix_local @ Matrix.Translation((0, COG.length, 0))

REST = {}     # name -> (location, rotation, scale) at the rifle pose
PIVOT = {}    # name -> pivot in revolver space
MOTION = {}   # name -> {"loc": (offset, t0, t1, ease), "rot": (deg xyz, ...), "scl": (scale, ...)}


def part(name, pivot, pieces, parent=None, motion=None):
    bm = bmesh.new()
    _uv(bm)
    for p in pieces:
        p(bm)
    bmesh.ops.translate(bm, verts=bm.verts, vec=-Vector(pivot))
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(MAT)
    ob = bpy.data.objects.new(name, me)
    scene.collection.objects.link(ob)
    _hang(ob, pivot, parent)
    MOTION[name] = motion or {}
    return ob


def empty(name, at, parent):
    ob = bpy.data.objects.new(name, None)
    ob.empty_display_size = 0.08
    scene.collection.objects.link(ob)
    _hang(ob, at, parent)
    MOTION[name] = {}
    return ob


def _hang(ob, pivot, parent):
    if parent is None:   # top-level parts hang off the COG bone; basis stays in revolver space
        ob.parent = ARM
        ob.parent_type = "BONE"
        ob.parent_bone = "COG"
        ob.matrix_parent_inverse = COG_MAT.inverted()
        ob.location = pivot
    else:                # parts never rotate at rest, so a child's location is just the pivot difference
        ob.parent = parent
        ob.location = Vector(pivot) - PIVOT[parent.name]
    PIVOT[ob.name] = Vector(pivot)
    REST[ob.name] = (ob.location.copy(), Vector((0, 0, 0)), Vector((1, 1, 1)))


def P(fn, *a, **k):
    return lambda bm: fn(bm, *a, **k)


SCOPE_X0, SCOPE_X1 = -1.58, -0.40     # objective end / eyepiece end of the main tube


def scope_pieces(z, r, body, bell, ring, eye):
    x0, x1, R = SCOPE_X0, SCOPE_X1, r * 1.55
    return [P(cyl, x0, x1, r, body, z=z),
            P(cyl, x0 - 0.16, x0, R, bell, z=z, r1=r),
            P(cyl, x0 - 0.30, x0 - 0.16, R, bell, z=z),
            P(cyl, x0 - 0.305, x0 - 0.30, R * 0.86, "pink", z=z),
            P(cyl, -1.10, -1.06, r + 0.006, ring, z=z),
            P(cyl, -0.90, -0.86, r + 0.006, ring, z=z),
            P(cyl_z, -0.98, 0, z + r * 0.6, z + r + 0.09, 0.04, "crimson"),
            P(cyl, x1, x1 + 0.12, r, eye, z=z, r1=r * 1.25),
            P(cyl, x1 + 0.12, x1 + 0.20, r * 1.25, "black", z=z)]


# ------------------------------------------------------------------ drafts
# motion windows are fractions of the morph (0 = revolver, 1 = rifle). ease "back" overshoots a little and settles,
# which is what makes the parts read as clicking into place.
TINY = (0.001, 0.001, 0.001)


def draft_a():
    """A: slim telescoping barrel, white tube scope on flip-up legs, black skeleton stock with a card cheek plate."""
    ba = part("BarrelA", (MUZZLE_X, 0, BZ), [
        P(cyl, MUZZLE_X + 0.03, -2.33, 0.044, "black"),
        P(cyl, -2.27, -2.33, 0.050, "crimson")],
        motion={"loc": ((0.72, 0, 0), 0.00, 0.32, "back")})
    bb = part("BarrelB", (-2.33, 0, BZ), [
        P(cyl, -2.31, -3.00, 0.037, "black"),
        P(cyl, -2.94, -3.00, 0.042, "white")], parent=ba,
        motion={"loc": ((0.68, 0, 0), 0.14, 0.44, "back")})
    br = part("Brake", (-3.00, 0, BZ), [
        P(cyl, -3.00, -3.24, 0.066, "crimson"),
        P(box, -3.20, -3.16, -0.07, 0.07, BZ - 0.035, BZ + 0.035, "black"),
        P(box, -3.13, -3.09, -0.07, 0.07, BZ - 0.035, BZ + 0.035, "black"),
        P(box, -3.06, -3.02, -0.07, 0.07, BZ - 0.035, BZ + 0.035, "black"),
        P(cyl, -3.24, -3.245, 0.030, "black")], parent=bb,
        motion={"scl": (TINY, 0.40, 0.54, "back")})
    empty("SniperMuzzle", (-3.25, 0, BZ), br)

    for nm, x in (("MountF", -1.18), ("MountR", -0.72)):
        part(nm, (x, 0, TOP_Z - 0.02), [P(box, x - 0.04, x + 0.04, -0.03, 0.03, TOP_Z - 0.02, 1.36, "black")],
             motion={"rot": ((0, 90, 0), 0.30, 0.48, "back"), "scl": (TINY, 0.28, 0.31, "out")})
    sc = part("Scope", (-0.95, 0, 1.42), scope_pieces(1.42, 0.08, "white", "crimson", "black", "crimson"),
              motion={"loc": ((0, 0, -0.20), 0.40, 0.64, "back"), "scl": (TINY, 0.40, 0.50, "out")})
    empty("ScopeEye", (-0.15, 0, 1.42), sc)

    part("Stock", (-0.02, 0.10, 0.55), [
        P(box, -0.14, 0.06, -0.075, 0.075, 0.26, 0.72, "crimson"),
        P(slab, [(-0.10, 0.62), (1.25, 0.60), (1.25, 0.67), (-0.12, 0.71)], -0.035, 0.035, "black"),
        P(slab, [(0.00, 0.26), (1.25, 0.08), (1.25, 0.16), (0.00, 0.35)], -0.035, 0.035, "black"),
        P(slab, [(0.35, 0.33), (1.20, 0.19), (1.20, 0.60), (0.35, 0.61)], -0.02, 0.02, card="spade"),
        P(slab, [(1.22, 0.04), (1.38, 0.02), (1.36, 0.74), (1.22, 0.74)], -0.09, 0.09, "crimson"),
        P(slab, [(1.38, 0.02), (1.43, 0.03), (1.41, 0.73), (1.36, 0.74)], -0.085, 0.085, "black")],
        motion={"rot": ((0, 0, 178), 0.06, 0.42, "back"), "scl": (TINY, 0.00, 0.08, "out")})


def draft_b():
    """B: playing cards. White barrel with black bands, diamond muzzle brake, a card flap that flips off the scope
    lens, and a stock that fans out as five cards."""
    ba = part("BarrelA", (MUZZLE_X, 0, BZ), [
        P(cyl, MUZZLE_X + 0.03, -2.33, 0.044, "white"),
        P(cyl, -2.27, -2.33, 0.050, "black"),
        P(cyl, -1.95, -1.99, 0.047, "black")],
        motion={"loc": ((0.72, 0, 0), 0.00, 0.30, "back")})
    bb = part("BarrelB", (-2.33, 0, BZ), [
        P(cyl, -2.31, -3.00, 0.037, "white"),
        P(cyl, -2.64, -2.68, 0.040, "black"),
        P(cyl, -2.94, -3.00, 0.042, "crimson")], parent=ba,
        motion={"loc": ((0.68, 0, 0), 0.12, 0.42, "back")})
    d = [(0, 0.13), (-0.10, 0), (0, -0.13), (0.10, 0)]
    br = part("Brake", (-3.00, 0, BZ), [
        P(prism_x, [(y, BZ + z) for y, z in d], -3.00, -3.26, "crimson"),
        P(prism_x, [(y * 0.55, BZ + z * 0.55) for y, z in d], -3.26, -3.27, "pink"),
        P(cyl, -3.27, -3.275, 0.028, "black")], parent=bb,
        motion={"scl": (TINY, 0.38, 0.54, "back"), "rot": ((90, 0, 0), 0.38, 0.56, "back")})
    empty("SniperMuzzle", (-3.28, 0, BZ), br)

    for nm, x in (("MountF", -1.18), ("MountR", -0.72)):
        part(nm, (x, 0, TOP_Z - 0.02), [P(box, x - 0.04, x + 0.04, -0.035, 0.035, TOP_Z - 0.02, 1.36, "crimson")],
             motion={"rot": ((0, 90, 0), 0.28, 0.46, "back"), "scl": (TINY, 0.26, 0.29, "out")})
    sc = part("Scope", (-0.95, 0, 1.42), scope_pieces(1.42, 0.08, "black", "white", "white", "white"),
              motion={"loc": ((0, 0, -0.20), 0.38, 0.62, "back"), "scl": (TINY, 0.38, 0.48, "out")})
    empty("ScopeEye", (-0.15, 0, 1.42), sc)
    part("LensFlap", (-1.89, 0, 1.544), [
        P(box, -1.897, -1.883, -0.11, 0.11, 1.544, 1.87, card="diamond", axis="x")], parent=sc,
        motion={"rot": ((0, -180, 0), 0.62, 0.92, "back"), "scl": (TINY, 0.58, 0.62, "out")})

    # card fan stock: every card turns about the side axis (Y) through the hinge behind the grip
    pivot = (0.0, 0.0, 0.40)
    fan = (-16, -8, 0, 8, 16)
    cards = ("spade", "diamond", "spade", "diamond", "spade")
    for i, (ang, c) in enumerate(zip(fan, cards)):
        y = (i - 2) * 0.022
        part("Card%d" % i, pivot, [
            P(box, 0.06, 1.32, y - 0.008, y + 0.008, 0.40 - 0.30, 0.40 + 0.30, card=c)],
            motion={"rot": ((0, 90 - ang, 0), 0.06 + 0.05 * i, 0.34 + 0.05 * i, "back"),
                    "scl": (TINY, 0.04 + 0.05 * i, 0.10 + 0.05 * i, "out")})
        ob = bpy.data.objects["Card%d" % i]
        ob.rotation_euler = (0, D(ang), 0)
        REST[ob.name] = (ob.location.copy(), Vector((0, D(ang), 0)), Vector((1, 1, 1)))
    part("Hinge", pivot, [P(cyl, -0.07, 0.07, 0.07, "black", y=0, z=0.40)],
         motion={"scl": (TINY, 0.00, 0.06, "out")})
    bpy.data.objects["Hinge"].rotation_euler = (0, 0, D(90))
    REST["Hinge"] = (bpy.data.objects["Hinge"].location.copy(), Vector((0, 0, D(90))), Vector((1, 1, 1)))


def draft_c():
    """C: heavy. Fat fluted shroud in two stages, a boxy brake, a thick scope whose sunshade slides out, and a solid
    stock that slides back on two rails."""
    sa = part("ShroudA", (MUZZLE_X, 0, BZ), [
        P(cyl, MUZZLE_X + 0.05, -2.15, 0.085, "crimson"),
        P(cyl, -1.75, -1.80, 0.09, "black"), P(cyl, -1.92, -1.97, 0.09, "black"),
        P(cyl, -2.09, -2.15, 0.09, "black")],
        motion={"loc": ((0.50, 0, 0), 0.04, 0.32, "back"), "scl": ((0.001, 0.62, 0.62), 0.00, 0.06, "out")})
    sb = part("ShroudB", (-2.15, 0, BZ), [
        P(cyl, -2.13, -2.70, 0.070, "black"),
        P(cyl, -2.64, -2.70, 0.075, "white")], parent=sa,
        motion={"loc": ((0.55, 0, 0), 0.16, 0.44, "back")})
    br = part("Brake", (-2.70, 0, BZ), [
        P(box, -2.70, -3.10, -0.105, 0.105, BZ - 0.10, BZ + 0.12, "crimson"),
        P(box, -2.78, -2.84, -0.11, 0.11, BZ - 0.07, BZ + 0.08, "black"),
        P(box, -2.90, -2.96, -0.11, 0.11, BZ - 0.07, BZ + 0.08, "black"),
        P(box, -3.02, -3.07, -0.11, 0.11, BZ - 0.07, BZ + 0.08, "black"),
        P(cyl, -3.10, -3.105, 0.035, "black")], parent=sb,
        motion={"scl": (TINY, 0.40, 0.56, "back")})
    empty("SniperMuzzle", (-3.11, 0, BZ), br)

    for nm, x in (("MountF", -1.18), ("MountR", -0.72)):
        part(nm, (x, 0, TOP_Z - 0.02), [P(box, x - 0.06, x + 0.06, -0.06, 0.06, TOP_Z - 0.02, 1.38, "black")],
             motion={"scl": ((1, 1, 0.001), 0.30, 0.46, "back")})
    sc = part("Scope", (-0.95, 0, 1.46), scope_pieces(1.46, 0.10, "black", "crimson", "crimson", "white") + [
        P(box, -1.03, -0.93, 0.09, 0.19, 1.41, 1.51, "crimson")],
              motion={"loc": ((0, 0, -0.24), 0.42, 0.66, "back"), "scl": (TINY, 0.42, 0.52, "out")})
    empty("ScopeEye", (-0.15, 0, 1.46), sc)
    part("Shade", (-1.88, 0, 1.46), [P(cyl, -1.86, -2.12, 0.165, "white", z=1.46)], parent=sc,
         motion={"loc": ((0.24, 0, 0), 0.62, 0.86, "back")})

    rails = part("Rails", (0.0, 0, 0.45), [
        P(cyl, -0.10, 1.00, 0.025, "black", z=0.62),
        P(cyl, -0.05, 1.00, 0.025, "black", z=0.30)],
        motion={"loc": ((-0.95, 0, 0), 0.04, 0.30, "back"), "scl": (TINY, 0.00, 0.05, "out")})
    part("Butt", (1.00, 0, 0.45), [
        P(slab, [(0.55, 0.20), (1.00, 0.08), (1.30, -0.02), (1.42, 0.00), (1.42, 0.68), (1.30, 0.72),
                 (0.55, 0.70)], -0.07, 0.07, "crimson"),
        P(slab, [(0.70, 0.30), (1.22, 0.20), (1.22, 0.60), (0.70, 0.62)], -0.075, 0.075, card="diamond"),
        P(slab, [(1.42, 0.00), (1.47, 0.01), (1.47, 0.67), (1.42, 0.68)], -0.068, 0.068, "black")],
        parent=rails,
        motion={"loc": ((-0.45, 0, 0), 0.18, 0.46, "back"), "scl": (TINY, 0.14, 0.24, "out")})


{"A": draft_a, "B": draft_b, "C": draft_c}[DRAFT]()


# ------------------------------------------------------------------ morph
def ease(kind, k):
    k = min(max(k, 0.0), 1.0)
    if kind == "back":           # easeOutBack, softened
        c1 = 1.2
        c3 = c1 + 1
        return 1 + c3 * (k - 1) ** 3 + c1 * (k - 1) ** 2
    return 1 - (1 - k) ** 3      # "out"


def pose(s):
    for name, mo in MOTION.items():
        ob = bpy.data.objects[name]
        loc, rot, scl = REST[name]
        ob.location = loc
        ob.rotation_euler = Euler(rot)
        ob.scale = scl
        if "loc" in mo:
            off, t0, t1, e = mo["loc"]
            ob.location = loc + Vector(off) * (1 - ease(e, (s - t0) / (t1 - t0)))
        if "rot" in mo:
            r, t0, t1, e = mo["rot"]
            k = 1 - ease(e, (s - t0) / (t1 - t0))
            ob.rotation_euler = Euler([rot[i] + D(r[i]) * k for i in range(3)])
        if "scl" in mo:
            sc, t0, t1, e = mo["scl"]
            k = ease(e, (s - t0) / (t1 - t0))
            ob.scale = Vector([max(0.001, sc[i] + (1 - sc[i]) * k) for i in range(3)])


def bake():
    for f in range(MORPH + 1):
        pose(f / MORPH)
        for name in MOTION:
            ob = bpy.data.objects[name]
            for path in ("location", "rotation_euler", "scale"):
                ob.keyframe_insert(path, frame=f)


# ------------------------------------------------------------------ render
def setup_render(w, h):
    scene.render.engine = "BLENDER_WORKBENCH"
    sh = scene.display.shading
    sh.light = "STUDIO"
    sh.color_type = "TEXTURE"
    sh.show_object_outline = True
    sh.object_outline_color = (0.05, 0.02, 0.03)
    sh.show_cavity = False
    scene.render.resolution_x, scene.render.resolution_y = w, h
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = False
    if scene.world is None:
        scene.world = bpy.data.worlds.new("W")
    scene.world.color = (0.93, 0.90, 0.85)
    scene.view_settings.view_transform = "Standard"


def camera(kind):
    cam = bpy.data.objects.get("Cam")
    if cam is None:
        cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
        scene.collection.objects.link(cam)
        scene.camera = cam
    target = Vector((-0.95, 0, 0.85))
    if kind == "side":
        cam.data.type = "ORTHO"
        cam.data.ortho_scale = 5.6
        cam.location = target + Vector((0, 8, 0))
    else:
        cam.data.type = "PERSP"
        cam.data.lens = 50
        cam.location = target + Vector((-2.4, 7.2, 2.2))
    d = target - cam.location
    cam.rotation_euler = d.to_track_quat("-Z", "Y").to_euler()


def snap(path):
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


if "render" in ARG:
    setup_render(960, 540)
    camera("three")
    for s in (0.0, 0.35, 0.65, 1.0):
        pose(s)
        snap(os.path.join(OUT, "%s_s%03d.png" % (DRAFT, int(s * 100))))
    camera("side")
    pose(1.0)
    snap(os.path.join(OUT, "%s_side.png" % DRAFT))

if "frames" in ARG:
    setup_render(480, 270)
    camera("three")
    for f in range(MORPH + 1):
        pose(f / MORPH)
        snap(os.path.join(OUT, "%s_f%02d.png" % (DRAFT, f)))

if "fbx" in ARG:
    bake()
    scene.frame_set(0)
    GUN.select_set(False)
    bpy.data.objects.remove(GUN)
    path = ARG["fbx"]
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=False, object_types={"ARMATURE", "MESH", "EMPTY"},
        use_mesh_modifiers=False, mesh_smooth_type="OFF", add_leaf_bones=False,
        bake_anim=True, bake_anim_use_all_bones=False, bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=False, bake_anim_force_startend_keying=True, bake_anim_step=1.0,
        bake_anim_simplify_factor=0.0, path_mode="STRIP", embed_textures=False)
    print("FBX " + path)
