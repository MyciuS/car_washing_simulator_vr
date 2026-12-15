# Builds the props that fill the player's garage (they are just for looks; tools are bought in the shop)
# and exports each one as an FBX file to Assets/Models/Garage/Props.
# Run it with Blender in the background (from the project folder):
#   blender --background --factory-startup --python Blender/make_garage_props.py
# It also saves Blender/Garage Props.blend so the models can be changed by hand later.
# Blender is Z-up; meshes are in meters; the front of every prop faces -Y.
# Floor props have their origin at the bottom middle; wall props at the middle of their back (against the wall).
import math
import os
import random
import bmesh
import bpy
from mathutils import Matrix

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.dirname(HERE)
OUT = os.path.join(PROJECT, "Assets", "Models", "Garage", "Props")
os.makedirs(OUT, exist_ok=True)
random.seed(7)

bpy.ops.wm.read_factory_settings(use_empty=True)

# ---------- materials (Unity uses its own with the same names, from Props/Materials) ----------
COLORS = {
    "PropToolRed": (0.72, 0.08, 0.07, 1), "PropGap": (0.07, 0.07, 0.08, 1), "PropChrome": (0.78, 0.80, 0.83, 1),
    "PropRubber": (0.06, 0.06, 0.07, 1), "PropRim": (0.55, 0.57, 0.60, 1),
    "PropDrumBlue": (0.10, 0.28, 0.62, 1), "PropDrumRed": (0.66, 0.13, 0.10, 1), "PropDarkMetal": (0.16, 0.16, 0.17, 1),
    "PropShelfMetal": (0.45, 0.48, 0.52, 1), "PropCardboard": (0.62, 0.45, 0.27, 1), "PropTape": (0.80, 0.68, 0.46, 1),
    "PropCanMetal": (0.72, 0.74, 0.77, 1), "PropPaintBlue": (0.15, 0.40, 0.80, 1), "PropPaintWhite": (0.93, 0.93, 0.90, 1),
    "PropPaintYellow": (0.95, 0.75, 0.10, 1), "PropPaintGreen": (0.20, 0.62, 0.30, 1),
    "PropReelRed": (0.75, 0.10, 0.08, 1), "PropHoseGreen": (0.15, 0.50, 0.20, 1),
    "PropExtRed": (0.82, 0.05, 0.05, 1), "PropBlack": (0.05, 0.05, 0.05, 1), "PropWhite": (0.95, 0.95, 0.95, 1),
    "PropVacYellow": (0.95, 0.72, 0.08, 1), "PropConeOrange": (0.98, 0.40, 0.05, 1),
    "PropJerryRed": (0.70, 0.10, 0.08, 1), "PropClockFace": (0.96, 0.96, 0.94, 1),
    "PropWood": (0.62, 0.42, 0.24, 1), "PropHandleBlue": (0.12, 0.35, 0.78, 1), "PropCordOrange": (0.95, 0.45, 0.08, 1),
}
MATS = {}
for name, color in COLORS.items():
    m = bpy.data.materials.new(name)
    m.diffuse_color = color
    if m.node_tree is None and hasattr(m, "use_nodes"):
        m.use_nodes = True
    bsdf = next((n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None) if m.node_tree else None
    if bsdf is not None:
        bsdf.inputs["Base Color"].default_value = color
    MATS[name] = m


def finish(obj, mat, smooth_angle=None):
    obj.data.materials.append(MATS[mat])
    if smooth_angle is not None:
        for p in obj.data.polygons:
            p.use_smooth = True
        try:
            bpy.context.view_layer.objects.active = obj
            obj.select_set(True)
            bpy.ops.object.shade_smooth_by_angle(angle=math.radians(smooth_angle))
            obj.select_set(False)
        except Exception:
            pass
    return obj


def box(name, x0, x1, y0, y1, z0, z1, mat):
    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    v = [bm.verts.new((x, y, z)) for x in (x0, x1) for y in (y0, y1) for z in (z0, z1)]
    for f in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)):
        bm.faces.new([v[i] for i in f])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.collection.objects.link(obj)
    return finish(obj, mat)


def place(obj, rot=None, loc=(0, 0, 0)):
    # Turns (rot = (axis, degrees) or a list of them) and moves the mesh itself, keeping the object at the origin.
    if rot is not None:
        for axis, deg in (rot if isinstance(rot, list) else [rot]):
            obj.data.transform(Matrix.Rotation(math.radians(deg), 4, axis))
    obj.data.transform(Matrix.Translation(loc))
    return obj


def cyl(name, r0, r1, length, mat, segs=20, rot=None, loc=(0, 0, 0), smooth=True):
    # A cylinder / cone, standing on z = 0 (before rot / loc).
    bpy.ops.mesh.primitive_cone_add(vertices=segs, radius1=r0, radius2=r1, depth=length, location=(0, 0, 0))
    obj = bpy.context.active_object
    obj.name = name
    obj.data.name = name
    obj.select_set(False)
    obj.data.transform(Matrix.Translation((0, 0, length / 2)))
    place(obj, rot, loc)
    return finish(obj, mat, 40 if smooth else None)


def ring(name, major, minor, mat, rot=None, loc=(0, 0, 0), segs=24, flat=1.0):
    bpy.ops.mesh.primitive_torus_add(major_radius=major, minor_radius=minor, major_segments=segs, minor_segments=10,
                                     location=(0, 0, 0))
    obj = bpy.context.active_object
    obj.name = name
    obj.select_set(False)
    obj.data.transform(Matrix.Scale(flat, 4, (0, 0, 1)))
    place(obj, rot, loc)
    return finish(obj, mat, 60)


def ball(name, sx, sy, sz, loc, mat):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=8, radius=1, location=(0, 0, 0))
    obj = bpy.context.active_object
    obj.name = name
    obj.select_set(False)
    obj.data.transform(Matrix.Diagonal((sx, sy, sz, 1)))
    place(obj, None, loc)
    return finish(obj, mat, 60)


def join(name, objs):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    obj = bpy.context.active_object
    obj.name = name
    obj.data.name = name
    bpy.ops.object.select_all(action="DESELECT")
    return obj


def collection(name):
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children[name]
    return col


def export(col, filename):
    bpy.ops.object.select_all(action="DESELECT")
    for o in col.objects:
        o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, filename), use_selection=True, apply_unit_scale=True,
                             apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
                             bake_space_transform=True, object_types={"MESH", "EMPTY"}, use_mesh_modifiers=True,
                             mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False)
    bpy.ops.object.select_all(action="DESELECT")
    print("exported", filename, len(col.objects), "objects")


X, Y, Z = "X", "Y", "Z"

# ---------- rolling tool cabinet (0.76 x 0.46 x 1.0 m) ----------
col = collection("Tool Cabinet")
parts = [box("Body", -0.38, 0.38, -0.23, 0.23, 0.09, 0.97, "PropToolRed"),
         box("Top Mat", -0.37, 0.37, -0.22, 0.22, 0.97, 0.99, "PropRubber")]
drawer_tops = [0.95, 0.83, 0.71, 0.59, 0.44, 0.27]
for i in range(len(drawer_tops) - 1):
    top, bottom = drawer_tops[i] - 0.01, drawer_tops[i + 1] + 0.01
    parts.append(box("Drawer %d" % i, -0.355, 0.355, -0.245, -0.23, bottom, top, "PropToolRed"))
    parts.append(box("Gap %d" % i, -0.36, 0.36, -0.236, -0.23, drawer_tops[i + 1] - 0.01, drawer_tops[i + 1] + 0.01, "PropGap"))
    parts.append(box("Handle %d" % i, -0.2, 0.2, -0.27, -0.25, top - 0.035, top - 0.02, "PropChrome"))
parts.append(box("Side Handle Bar", 0.40, 0.42, -0.16, 0.16, 0.86, 0.88, "PropChrome"))
parts.append(box("Side Handle A", 0.38, 0.42, -0.17, -0.15, 0.80, 0.88, "PropChrome"))
parts.append(box("Side Handle B", 0.38, 0.42, 0.15, 0.17, 0.80, 0.88, "PropChrome"))
for sx in (-0.3, 0.3):
    for sy in (-0.16, 0.16):
        parts.append(cyl("Wheel", 0.045, 0.045, 0.035, "PropRubber", 12, rot=(Y, 90), loc=(sx - 0.0175, sy, 0.045)))
        parts.append(box("Fork", sx - 0.025, sx + 0.025, sy - 0.02, sy + 0.02, 0.05, 0.09, "PropDarkMetal"))
join("Tool Cabinet", parts)
export(col, "Tool Cabinet.fbx")

# ---------- stack of 4 old tyres ----------
col = collection("Tire Stack")
parts = []
for i in range(4):
    z = 0.1 + i * 0.2
    dx, dy = random.uniform(-0.03, 0.03), random.uniform(-0.03, 0.03)
    parts.append(ring("Tire %d" % i, 0.21, 0.1, "PropRubber", loc=(dx, dy, z), flat=1.0))
    parts.append(cyl("Rim %d" % i, 0.14, 0.14, 0.12, "PropRim", 16, loc=(dx, dy, z - 0.06)))
join("Tire Stack", parts)
export(col, "Tire Stack.fbx")

# ---------- oil drums (blue and red) ----------
for name, mat in (("Oil Drum Blue", "PropDrumBlue"), ("Oil Drum Red", "PropDrumRed")):
    col = collection(name)
    parts = [cyl("Drum", 0.29, 0.29, 0.88, mat, 24),
             ring("Rib Low", 0.29, 0.012, mat, loc=(0, 0, 0.3)),
             ring("Rib High", 0.29, 0.012, mat, loc=(0, 0, 0.6)),
             ring("Top Rim", 0.285, 0.015, mat, loc=(0, 0, 0.88)),
             ring("Bottom Rim", 0.285, 0.015, mat, loc=(0, 0, 0.012)),
             cyl("Cap", 0.035, 0.035, 0.015, "PropDarkMetal", 12, loc=(0.15, 0.08, 0.88)),
             cyl("Vent", 0.02, 0.02, 0.012, "PropDarkMetal", 10, loc=(-0.17, -0.06, 0.88)),
             box("Label", -0.12, 0.12, -0.296, -0.28, 0.38, 0.54, "PropWhite")]
    join(name, parts)
    export(col, name + ".fbx")

# ---------- metal shelving unit with boxes and paint cans (1.2 x 0.45 x 1.8 m) ----------
col = collection("Metal Shelf")
parts = []
for px in (-0.585, 0.585):
    for py in (-0.21, 0.21):
        parts.append(box("Post", px - 0.018, px + 0.018, py - 0.018, py + 0.018, 0, 1.8, "PropShelfMetal"))
levels = [0.12, 0.62, 1.12, 1.62]
for z in levels:
    parts.append(box("Shelf", -0.6, 0.6, -0.225, 0.225, z - 0.025, z, "PropShelfMetal"))
    parts.append(box("Lip", -0.6, 0.6, -0.232, -0.222, z - 0.045, z, "PropShelfMetal"))


def cardboard(x, y, z, w, d, h, turn=0.0):
    b = box("Box", -w / 2, w / 2, -d / 2, d / 2, 0, h, "PropCardboard")
    t = box("Tape", -w / 2 - 0.002, w / 2 + 0.002, -0.025, 0.025, h - 0.001, h + 0.002, "PropTape")
    for o in (b, t):
        place(o, (Z, turn), (x, y, z))
    return [b, t]


def paint_can(x, y, z, lid):
    return [cyl("Can", 0.085, 0.085, 0.19, "PropCanMetal", 18, loc=(x, y, z)),
            cyl("Lid", 0.087, 0.087, 0.012, lid, 18, loc=(x, y, z + 0.19)),
            box("Can Label", x - 0.06, x + 0.06, y - 0.088, y - 0.083, z + 0.04, z + 0.15, lid)]


parts += cardboard(-0.32, 0.0, 0.12, 0.42, 0.36, 0.3, 4)
parts += cardboard(0.15, 0.02, 0.12, 0.36, 0.34, 0.24, -6)
parts += cardboard(0.15, 0.0, 0.36, 0.3, 0.28, 0.18, 8)
parts += paint_can(0.46, -0.05, 0.12, "PropPaintWhite")
parts += paint_can(-0.42, -0.04, 0.62, "PropPaintBlue")
parts += paint_can(-0.22, -0.04, 0.62, "PropPaintBlue")
parts += paint_can(-0.02, -0.06, 0.62, "PropPaintYellow")
parts += cardboard(0.33, 0.0, 0.62, 0.44, 0.38, 0.28, -3)
parts += cardboard(-0.28, 0.0, 1.12, 0.5, 0.38, 0.34, 2)
parts += paint_can(0.12, -0.05, 1.12, "PropPaintGreen")
parts += paint_can(0.34, -0.05, 1.12, "PropPaintWhite")
parts += cardboard(0.05, 0.0, 1.62, 0.56, 0.36, 0.16, 5)
parts += cardboard(-0.42, 0.0, 1.62, 0.26, 0.26, 0.2, -10)
join("Metal Shelf", parts)
export(col, "Metal Shelf.fbx")

# ---------- hose reel for the wall (back against the wall at y = 0) ----------
col = collection("Hose Reel")
parts = [box("Wall Plate", -0.16, 0.16, -0.02, 0.0, -0.22, 0.22, "PropDarkMetal"),
         box("Arm Top", -0.03, 0.03, -0.2, -0.02, 0.17, 0.21, "PropDarkMetal"),
         box("Arm Bottom", -0.03, 0.03, -0.2, -0.02, -0.21, -0.17, "PropDarkMetal"),
         cyl("Back Disc", 0.21, 0.21, 0.015, "PropReelRed", 24, rot=(X, 90), loc=(0, -0.05, 0)),
         cyl("Front Disc", 0.21, 0.21, 0.015, "PropReelRed", 24, rot=(X, 90), loc=(0, -0.2, 0)),
         cyl("Hub", 0.06, 0.06, 0.17, "PropReelRed", 16, rot=(X, 90), loc=(0, -0.035, 0)),
         cyl("Crank", 0.012, 0.012, 0.06, "PropChrome", 8, rot=(X, 90), loc=(0.14, -0.215, 0.0)),
         ball("Crank Knob", 0.02, 0.02, 0.02, (0.14, -0.28, 0.0), "PropBlack")]
for i in range(5):
    parts.append(ring("Coil %d" % i, 0.13, 0.022, "PropHoseGreen", rot=(X, 90), loc=(0, -0.075 - i * 0.027, 0), segs=20))
parts.append(cyl("Hose End", 0.02, 0.02, 0.5, "PropHoseGreen", 10, loc=(0.15, -0.13, -0.62)))
parts.append(cyl("Nozzle", 0.025, 0.018, 0.1, "PropBlack", 10, loc=(0.15, -0.13, -0.72)))
join("Hose Reel", parts)
export(col, "Hose Reel.fbx")

# ---------- fire extinguisher ----------
col = collection("Fire Extinguisher")
parts = [cyl("Body", 0.075, 0.075, 0.42, "PropExtRed", 18),
         ball("Dome", 0.075, 0.075, 0.05, (0, 0, 0.42), "PropExtRed"),
         cyl("Neck", 0.025, 0.025, 0.06, "PropBlack", 10, loc=(0, 0, 0.45)),
         box("Handle", -0.012, 0.012, -0.08, 0.03, 0.5, 0.52, "PropBlack"),
         box("Lever", -0.012, 0.012, -0.08, 0.02, 0.54, 0.555, "PropBlack"),
         cyl("Hose", 0.012, 0.012, 0.3, "PropBlack", 8, loc=(0.0, 0.085, 0.18)),
         cyl("Horn", 0.012, 0.025, 0.07, "PropBlack", 10, loc=(0.0, 0.085, 0.11)),
         cyl("Band", 0.077, 0.077, 0.12, "PropWhite", 18, loc=(0, 0, 0.16))]
join("Fire Extinguisher", parts)
export(col, "Fire Extinguisher.fbx")

# ---------- shop vacuum ----------
col = collection("Shop Vac")
parts = [cyl("Drum", 0.2, 0.22, 0.42, "PropVacYellow", 22, loc=(0, 0, 0.06)),
         cyl("Lid", 0.225, 0.2, 0.1, "PropBlack", 22, loc=(0, 0, 0.48)),
         box("Handle", -0.12, 0.12, -0.02, 0.02, 0.6, 0.63, "PropBlack"),
         box("Handle L", -0.12, -0.09, -0.02, 0.02, 0.56, 0.63, "PropBlack"),
         box("Handle R", 0.09, 0.12, -0.02, 0.02, 0.56, 0.63, "PropBlack"),
         ring("Hose Coil", 0.17, 0.025, "PropBlack", loc=(0, 0, 0.61)),
         cyl("Inlet", 0.035, 0.035, 0.06, "PropBlack", 12, rot=(X, 90), loc=(0, -0.2, 0.38))]
for a in range(4):
    ang = math.radians(45 + a * 90)
    parts.append(ball("Caster", 0.03, 0.03, 0.03, (math.cos(ang) * 0.17, math.sin(ang) * 0.17, 0.03), "PropBlack"))
join("Shop Vac", parts)
export(col, "Shop Vac.fbx")

# ---------- traffic cone ----------
col = collection("Traffic Cone")
join("Traffic Cone", [box("Base", -0.18, 0.18, -0.18, 0.18, 0, 0.03, "PropBlack"),
                      cyl("Cone", 0.15, 0.025, 0.5, "PropConeOrange", 18, loc=(0, 0, 0.03)),
                      cyl("Band", 0.105, 0.075, 0.1, "PropWhite", 18, loc=(0, 0, 0.2))])
export(col, "Traffic Cone.fbx")

# ---------- jerry can ----------
col = collection("Jerry Can")
parts = [box("Body", -0.085, 0.085, -0.17, 0.17, 0, 0.42, "PropJerryRed"),
         box("Rib", -0.088, 0.088, -0.12, 0.12, 0.12, 0.3, "PropJerryRed"),
         box("Handle 1", -0.012, 0.012, -0.15, -0.12, 0.42, 0.48, "PropJerryRed"),
         box("Handle 2", -0.012, 0.012, -0.015, 0.015, 0.42, 0.48, "PropJerryRed"),
         box("Handle 3", -0.012, 0.012, 0.12, 0.15, 0.42, 0.48, "PropJerryRed"),
         box("Handle Bar", -0.012, 0.012, -0.15, 0.15, 0.47, 0.5, "PropJerryRed"),
         cyl("Spout", 0.025, 0.025, 0.05, "PropDarkMetal", 12, rot=(X, -35), loc=(0, -0.13, 0.41))]
join("Jerry Can", parts)
export(col, "Jerry Can.fbx")

# ---------- floor drain (flat grate) ----------
col = collection("Floor Drain")
parts = [box("Hole", -0.25, 0.25, -0.25, 0.25, 0, 0.004, "PropBlack"),
         box("Frame A", -0.27, 0.27, -0.27, -0.25, 0, 0.008, "PropShelfMetal"),
         box("Frame B", -0.27, 0.27, 0.25, 0.27, 0, 0.008, "PropShelfMetal"),
         box("Frame C", -0.27, -0.25, -0.25, 0.25, 0, 0.008, "PropShelfMetal"),
         box("Frame D", 0.25, 0.27, -0.25, 0.25, 0, 0.008, "PropShelfMetal")]
for i in range(9):
    x = -0.2 + i * 0.05
    parts.append(box("Bar", x - 0.01, x + 0.01, -0.25, 0.25, 0, 0.007, "PropShelfMetal"))
join("Floor Drain", parts)
export(col, "Floor Drain.fbx")

# ---------- wall clock (the hands are separate objects, turned by the WallClock script) ----------
col = collection("Wall Clock")
parts = [cyl("Rim", 0.18, 0.18, 0.045, "PropBlack", 32, rot=(X, 90), loc=(0, 0, 0)),
         cyl("Face", 0.16, 0.16, 0.05, "PropClockFace", 32, rot=(X, 90), loc=(0, 0.002, 0))]
for h in range(12):
    ang = math.radians(h * 30)
    long_tick = h % 3 == 0
    t = box("Tick", -0.006, 0.006, -0.053, -0.05, 0.12 if not long_tick else 0.105, 0.145, "PropBlack")
    place(t, (Y, -h * 30))
    parts.append(t)
join("Wall Clock", parts)
hour = box("Hour Hand", -0.008, 0.008, -0.062, -0.056, -0.015, 0.085, "PropBlack")
minute = box("Minute Hand", -0.005, 0.005, -0.068, -0.062, -0.02, 0.13, "PropBlack")
cap = cyl("Center Cap", 0.014, 0.014, 0.02, "PropBlack", 12, rot=(X, 90), loc=(0, -0.05, 0))
join("Center", [cap])
export(col, "Wall Clock.fbx")

# ---------- tools hanging on the pegboard (back against the board at y = 0, in a row along x) ----------
col = collection("Pegboard Tools")


def hook(x, z):
    return cyl("Hook", 0.006, 0.006, 0.06, "PropChrome", 8, rot=(X, 90), loc=(x, 0, z))


parts = []
# wrenches of three sizes
for i, (size, x) in enumerate(((0.16, 0.0), (0.2, 0.09), (0.24, 0.18))):
    parts += [box("Wrench Handle", x - 0.012, x + 0.012, -0.03, -0.022, -size, 0.0, "PropChrome"),
              box("Jaw L", x - 0.024, x - 0.01, -0.03, -0.022, 0.0, 0.035, "PropChrome"),
              box("Jaw R", x + 0.01, x + 0.024, -0.03, -0.022, 0.0, 0.035, "PropChrome"),
              box("Jaw Base", x - 0.024, x + 0.024, -0.03, -0.022, -0.01, 0.005, "PropChrome"),
              hook(x, 0.045)]
# hammer
parts += [box("Hammer Handle", 0.32, 0.345, -0.035, -0.012, -0.28, 0.0, "PropWood"),
          box("Hammer Head", 0.28, 0.385, -0.042, -0.006, 0.0, 0.04, "PropDarkMetal"),
          hook(0.3, 0.05), hook(0.365, 0.05)]
# screwdrivers
for i, x in enumerate((0.47, 0.52, 0.57)):
    parts += [cyl("Driver Handle", 0.014, 0.012, 0.1, "PropHandleBlue" if i != 1 else "PropToolRed", 10, loc=(x, -0.03, -0.1)),
              cyl("Driver Shaft", 0.004, 0.004, 0.14, "PropChrome", 6, loc=(x, -0.03, -0.24)),
              box("Holder", x - 0.02, x + 0.02, -0.05, 0.0, 0.0, 0.012, "PropDarkMetal")]
# pliers
parts += [box("Plier L", 0.65, 0.67, -0.03, -0.02, -0.2, 0.0, "PropToolRed"),
          box("Plier R", 0.69, 0.71, -0.03, -0.02, -0.2, 0.0, "PropToolRed"),
          box("Plier Head", 0.655, 0.705, -0.032, -0.018, 0.0, 0.07, "PropChrome"),
          hook(0.68, 0.085)]
# coiled extension cord and a saw
parts += [ring("Cord", 0.11, 0.015, "PropCordOrange", rot=(X, 90), loc=(0.9, -0.05, -0.08)),
          hook(0.9, 0.05),
          box("Saw Blade", 1.08, 1.4, -0.024, -0.02, -0.12, 0.0, "PropChrome"),
          box("Saw Handle", 1.4, 1.5, -0.035, -0.012, -0.1, 0.02, "PropWood"),
          hook(1.45, 0.04)]
join("Pegboard Tools", parts)
export(col, "Pegboard Tools.fbx")

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "Garage Props.blend"))
print("done")
