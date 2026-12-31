import bpy, bmesh, math, sys
from mathutils import Vector

# ---------------------------------------------------------------
# Radio terminal (CRT monitor on a console base) for Lighthouse Keeper.
# Same conventions as radio.blend: meters, front faces -Y, flat
# Principled materials, named parts, bevel modifiers.
#
# Rebuild (from the project folder):
#   blender -b --factory-startup --python Assets/Blender/scripts/build_radio_terminal.py -- \
#     "Assets/Blender/radio terminal.blend" \
#     "Assets/Models/Interactables/radio terminal/radio terminal.fbx" preview.png
# ---------------------------------------------------------------

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
BLEND_OUT, FBX_OUT, PREVIEW_OUT = argv[0], argv[1], argv[2]

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.unit_settings.scale_length = 1.0

# ---------- materials ----------
def mat(name, color, rough, metal, emit=None, emit_strength=0.0):
    m = bpy.data.materials.new(name)
    pass
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if emit:
        b.inputs["Emission Color"].default_value = (*emit, 1)
        b.inputs["Emission Strength"].default_value = emit_strength
    return m

M = {
    "housing": mat("Mat_Radio_Housing", (0.08, 0.18, 0.16), 0.60, 0.30),
    "panel":   mat("Mat_Front_Panel",   (0.12, 0.13, 0.15), 0.50, 0.50),
    "iron":    mat("Mat_Dark_Iron",     (0.04, 0.04, 0.05), 0.60, 0.80),
    "steel":   mat("Mat_Dull_Steel",    (0.35, 0.38, 0.40), 0.30, 0.90),
    "brass":   mat("Mat_Aged_Brass",    (0.55, 0.40, 0.12), 0.40, 0.85),
    "label":   mat("Mat_Label_Text",    (0.70, 0.70, 0.65), 0.70, 0.00),
    "screen":  mat("Mat_CRT_Screen",    (0.010, 0.030, 0.020), 0.15, 0.00),
    "led":     mat("Mat_Power_LED_Green", (0.10, 0.85, 0.30), 0.20, 0.10, (0.10, 0.85, 0.30), 2.0),
    "rubber":  mat("Mat_Rubber_Foot",   (0.02, 0.02, 0.02), 0.90, 0.00),
}

def link(obj, parent=None):
    scene.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj

def mesh_obj(name, bm, material, parent=None):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new(name, me)
    o.data.materials.append(material)
    return link(o, parent)

def box(name, size, loc, material, parent=None, rot=(0, 0, 0), bevel=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    o = mesh_obj(name, bm, material, parent)
    o.location = loc
    o.rotation_euler = rot
    if bevel > 0:
        add_bevel(o, bevel)
    return o

def cyl(name, radius, depth, loc, material, parent=None, rot=(0, 0, 0), segs=24, bevel=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segs,
                          radius1=radius, radius2=radius, depth=depth)
    o = mesh_obj(name, bm, material, parent)
    o.location = loc
    o.rotation_euler = rot
    if bevel > 0:
        add_bevel(o, bevel)
    return o

def add_bevel(o, width, segs=2):
    b = o.modifiers.new("Bevel", "BEVEL")
    b.width = width
    b.segments = segs
    b.limit_method = "ANGLE"
    b.angle_limit = math.radians(35)
    b.harden_normals = False

def empty(name, loc, parent, rot=(0, 0, 0)):
    e = bpy.data.objects.new(name, None)
    e.empty_display_type = "ARROWS"
    e.empty_display_size = 0.03
    link(e, parent)
    e.location = loc
    e.rotation_euler = rot
    return e

def shade_smooth_auto(o):
    for p in o.data.polygons:
        p.use_smooth = False

# ---------- base with sloped control deck ----------
FOOT = 0.006
W = 0.46            # base width (x)
Y_FRONT, Y_DECK, Y_BACK = -0.20, -0.05, 0.21
Z_LOW, Z_TOP = 0.045, 0.085

bm = bmesh.new()
profile = [(Y_FRONT, 0.0), (Y_BACK, 0.0), (Y_BACK, Z_TOP), (Y_DECK, Z_TOP), (Y_FRONT, Z_LOW)]
left = [bm.verts.new((-W / 2, y, z + FOOT)) for y, z in profile]
right = [bm.verts.new((W / 2, y, z + FOOT)) for y, z in profile]
bm.faces.new(list(reversed(left)))
bm.faces.new(right)
n = len(profile)
for i in range(n):
    j = (i + 1) % n
    bm.faces.new((left[i], left[j], right[j], right[i]))
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
base = mesh_obj("TerminalBase", bm, M["housing"])
add_bevel(base, 0.006)

# deck panel (dark plate on the slope)
slope = math.atan2(Z_TOP - Z_LOW, Y_DECK - Y_FRONT)
deck_len = math.hypot(Z_TOP - Z_LOW, Y_DECK - Y_FRONT)
deck_mid = Vector((0, (Y_FRONT + Y_DECK) / 2, (Z_LOW + Z_TOP) / 2 + FOOT))
normal = Vector((0, -math.sin(slope), math.cos(slope)))
deck = box("ControlDeck", (W - 0.04, deck_len - 0.025, 0.004), deck_mid + normal * 0.002,
           M["panel"], base, rot=(slope, 0, 0), bevel=0.0015)

# button mounts + number plates along the slope
def on_slope(t, lift):
    """t = 0 at the front edge, 1 at the back edge of the slope."""
    y = Y_FRONT + (Y_DECK - Y_FRONT) * t
    z = Z_LOW + (Z_TOP - Z_LOW) * t + FOOT
    return Vector((0, y, z)) + normal * lift

# Everything for the three response buttons sits under one group,
# so it can be hidden in Unity if the radio controls ever change.
btn_group = empty("ResponseButtons", (0, 0, 0), base)

for i, x in enumerate((-0.13, 0.0, 0.13)):
    p = on_slope(0.62, 0.004)
    empty(f"ButtonMount_{i + 1}", (x, p.y, p.z), btn_group, rot=(slope, 0, 0))
    ring = cyl(f"ButtonMount_{i + 1}_Ring", 0.052, 0.003, (x, p.y, p.z + 0.0005), M["iron"], btn_group,
               rot=(slope, 0, 0), segs=32, bevel=0.0008)
    q = on_slope(0.17, 0.004)
    plate = box(f"NumberPlate_{i + 1}", (0.030, 0.018, 0.002), (x, q.y, q.z), M["brass"], btn_group,
                rot=(slope, 0, 0), bevel=0.0006)
    # number as a mesh
    cu = bpy.data.curves.new(f"Num{i + 1}", "FONT")
    cu.body = str(i + 1)
    cu.size = 0.014
    cu.align_x = "CENTER"
    cu.align_y = "CENTER"
    cu.extrude = 0.0004
    t = bpy.data.objects.new(f"NumberLabel_{i + 1}", cu)
    scene.collection.objects.link(t)
    bpy.context.view_layer.objects.active = t
    for o in bpy.context.selected_objects:
        o.select_set(False)
    t.select_set(True)
    bpy.ops.object.convert(target="MESH")
    t.data.materials.clear()
    t.data.materials.append(M["iron"])
    t.parent = btn_group
    t.location = Vector((x, q.y, q.z)) + normal * 0.0012
    t.rotation_euler = (slope, 0, 0)

# rubber feet
for fx in (-W / 2 + 0.035, W / 2 - 0.035):
    for fy in (Y_FRONT + 0.035, Y_BACK - 0.035):
        cyl("Foot", 0.014, FOOT, (fx, fy, FOOT / 2), M["rubber"], base, segs=16)

# swivel under the monitor
SWIVEL_Y = 0.08
cyl("Swivel", 0.09, 0.032, (0, SWIVEL_Y, Z_TOP + FOOT + 0.016), M["iron"], base, segs=40, bevel=0.003)

# ---------- monitor ----------
TILT = math.radians(-10)  # screen faces up toward a standing player
mon = bpy.data.objects.new("Monitor", None)
link(mon, base)
mon.location = (0, SWIVEL_Y, Z_TOP + FOOT + 0.032)
mon.rotation_euler = (TILT, 0, 0)

MW, MH = 0.44, 0.36
MY0, MY1 = -0.11, 0.09   # front box depth
SCR_W, SCR_H, SCR_Z = 0.31, 0.235, 0.205
RECESS = 0.012

front = box("CRT_Housing", (MW, MY1 - MY0, MH), (0, (MY0 + MY1) / 2, MH / 2), M["housing"], mon)
cutter = box("ScreenCutter", (SCR_W, 0.06, SCR_H), (0, MY0, SCR_Z), M["panel"], mon)
bool_mod = front.modifiers.new("ScreenHole", "BOOLEAN")
bool_mod.operation = "DIFFERENCE"
bool_mod.object = cutter
bool_mod.material_mode = "TRANSFER"
bpy.context.view_layer.objects.active = front
bpy.ops.object.modifier_apply(modifier="ScreenHole")
bpy.data.objects.remove(cutter, do_unlink=True)
add_bevel(front, 0.008, segs=3)

# back of the screen tunnel (so you never see into the box)
box("ScreenBackPlate", (SCR_W + 0.01, 0.004, SCR_H + 0.01), (0, MY0 + RECESS + 0.012, SCR_Z), M["panel"], mon)

# rear hood (tapered)
bm = bmesh.new()
hz0, hz1 = MH / 2, MH / 2 + 0.015
fw, fh = 0.40, 0.32
bw, bh = 0.26, 0.20
hy0, hy1 = MY1 - 0.005, MY1 + 0.17
vs = [
    (-fw / 2, hy0, hz0 - fh / 2), (fw / 2, hy0, hz0 - fh / 2), (fw / 2, hy0, hz0 + fh / 2), (-fw / 2, hy0, hz0 + fh / 2),
    (-bw / 2, hy1, hz1 - bh / 2), (bw / 2, hy1, hz1 - bh / 2), (bw / 2, hy1, hz1 + bh / 2), (-bw / 2, hy1, hz1 + bh / 2),
]
v = [bm.verts.new(p) for p in vs]
for f in ((0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)):
    bm.faces.new([v[i] for i in f])
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
hood = mesh_obj("CRT_RearHood", bm, M["housing"], mon)
add_bevel(hood, 0.01, segs=3)

# cable boss at the back
cyl("CableBoss", 0.018, 0.02, (0.06, hy1 + 0.008, hz1 - 0.05), M["iron"], mon, rot=(math.radians(90), 0, 0), segs=20, bevel=0.002)

# curved screen glass
SEG_X, SEG_Z, BULGE = 26, 20, 0.006
bm = bmesh.new()
rows = []
for iz in range(SEG_Z + 1):
    row = []
    for ix in range(SEG_X + 1):
        u = ix / SEG_X * 2 - 1
        w = iz / SEG_Z * 2 - 1
        y = -BULGE * (1 - u * u) * (1 - w * w)
        row.append(bm.verts.new((u * SCR_W / 2, y, w * SCR_H / 2)))
    rows.append(row)
for iz in range(SEG_Z):
    for ix in range(SEG_X):
        bm.faces.new((rows[iz][ix], rows[iz][ix + 1], rows[iz + 1][ix + 1], rows[iz + 1][ix]))
for f in bm.faces:
    f.smooth = True
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
# make sure it faces -Y (toward the player)
if bm.faces[0].normal.y > 0:
    bmesh.ops.reverse_faces(bm, faces=bm.faces)
screen = mesh_obj("CRT_Screen", bm, M["screen"], mon)
screen.location = (0, MY0 + RECESS, SCR_Z)
# UV 0..1 across the glass (for a scanline / glow texture in Unity)
uv = screen.data.uv_layers.new(name="UVMap")
for poly in screen.data.polygons:
    for li in poly.loop_indices:
        co = screen.data.vertices[screen.data.loops[li].vertex_index].co
        uv.data[li].uv = (co.x / SCR_W + 0.5, co.z / SCR_H + 0.5)

# where the text canvas goes: just in front of the glass apex, inside the recess
empty("ScreenAnchor", (0, MY0 + RECESS - BULGE - 0.0015, SCR_Z), mon)

# thin iron trim around the opening
T = 0.012
for nm, sx, sz, px, pz in (
    ("Trim_Top", SCR_W + 2 * T, T, 0, SCR_Z + SCR_H / 2 + T / 2),
    ("Trim_Bottom", SCR_W + 2 * T, T, 0, SCR_Z - SCR_H / 2 - T / 2),
    ("Trim_Left", T, SCR_H, -SCR_W / 2 - T / 2, SCR_Z),
    ("Trim_Right", T, SCR_H, SCR_W / 2 + T / 2, SCR_Z),
):
    box(nm, (sx, 0.004, sz), (px, MY0 - 0.002, pz), M["iron"], mon, bevel=0.001)

# controls strip under the screen
CZ = 0.045
FY = MY0 - 0.001
led_h = cyl("PowerLED_Housing", 0.009, 0.006, (-0.165, FY - 0.003, CZ), M["steel"], mon, rot=(math.radians(90), 0, 0), segs=20, bevel=0.001)
cyl("PowerLED_Lens", 0.0065, 0.004, (-0.165, FY - 0.0065, CZ), M["led"], mon, rot=(math.radians(90), 0, 0), segs=20)
for nm, kx in (("Knob_Brightness", 0.125), ("Knob_Contrast", 0.170)):
    k = cyl(nm, 0.012, 0.014, (kx, FY - 0.007, CZ), M["steel"], mon, rot=(math.radians(90), 0, 0), segs=24, bevel=0.0015)
    box(nm + "_Marker", (0.002, 0.0015, 0.007), (kx, FY - 0.0145, CZ + 0.006), M["label"], mon)
nameplate = box("NamePlate", (0.11, 0.003, 0.026), (-0.02, FY - 0.0015, CZ), M["brass"], mon, bevel=0.0008)
cu = bpy.data.curves.new("NamePlateText", "FONT")
cu.body = "LK-7  RADIO TERMINAL"
cu.size = 0.0085
cu.align_x = "CENTER"
cu.align_y = "CENTER"
cu.extrude = 0.0003
t = bpy.data.objects.new("NamePlate_Text", cu)
scene.collection.objects.link(t)
for o in bpy.context.selected_objects:
    o.select_set(False)
bpy.context.view_layer.objects.active = t
t.select_set(True)
bpy.ops.object.convert(target="MESH")
t.data.materials.clear()
t.data.materials.append(M["iron"])
t.parent = mon
t.location = (-0.02, FY - 0.0035, CZ)
t.rotation_euler = (math.radians(90), 0, 0)

# side vents on the front box
for side in (-1, 1):
    for i in range(6):
        box("SideVent", (0.003, 0.11, 0.008), (side * (MW / 2 + 0.001), (MY0 + MY1) / 2 + 0.01, 0.12 + i * 0.022), M["iron"], mon)
# top vents on the hood
for i in range(5):
    box("TopVent", (0.16, 0.008, 0.003), (0, hy0 + 0.035 + i * 0.024, hz0 + fh / 2 + 0.0015 - (i * 0.024 + 0.035) / (hy1 - hy0) * ((fh - bh) / 2 - 0.015)), M["iron"], mon,
        rot=(math.atan2((fh - bh) / 2 - 0.015, hy1 - hy0), 0, 0))

# flat shading on hard-surface parts (screen stays smooth)
for o in scene.objects:
    if o.type == "MESH" and o.name != "CRT_Screen":
        shade_smooth_auto(o)

# ---------- save + export ----------
bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
for o in scene.objects:
    o.select_set(True)
bpy.ops.export_scene.fbx(filepath=FBX_OUT, use_selection=False, apply_unit_scale=True,
                         apply_scale_options="FBX_SCALE_UNITS", use_mesh_modifiers=True,
                         object_types={"MESH", "EMPTY"}, add_leaf_bones=False, mesh_smooth_type="FACE")

# ---------- preview render ----------
cam_data = bpy.data.cameras.new("PreviewCam")
cam_data.lens = 50
cam = bpy.data.objects.new("PreviewCam", cam_data)
scene.collection.objects.link(cam)
cam.location = (0.55, -0.95, 0.75)
target = Vector((0, 0.02, 0.25))
cam.rotation_euler = (target - cam.location).to_track_quat("-Z", "Y").to_euler()
scene.camera = cam
light = bpy.data.objects.new("Key", bpy.data.lights.new("Key", "SUN"))
light.data.energy = 3.0
light.rotation_euler = (math.radians(50), 0, math.radians(30))
scene.collection.objects.link(light)
world = bpy.data.worlds.new("W")
pass
world.node_tree.nodes["Background"].inputs["Color"].default_value = (0.35, 0.33, 0.30, 1)
world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.8
scene.world = world
scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x, scene.render.resolution_y = 1000, 800
scene.render.filepath = PREVIEW_OUT
bpy.ops.render.render(write_still=True)
print("DONE")
