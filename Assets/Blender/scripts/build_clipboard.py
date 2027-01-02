import bpy, bmesh, math, os, sys
from mathutils import Vector

# ---------------------------------------------------------------
# Keeper's clipboard (start + pause menu) for Lighthouse Keeper.
# Meters, origin at the middle of the paper, front faces -Y, flat Principled materials.
# The paper is 0.27 x 0.35 m; the menu canvas in Unity sits just in front of it.
#
# Rebuild (from the project folder):
#   blender -b --factory-startup --python Assets/Blender/scripts/build_clipboard.py -- \
#     Assets/Blender/clipboard.blend Assets/Models/Objects/clipboard_menu.fbx preview.png
# ---------------------------------------------------------------

BLEND_OUT, FBX_OUT, PREVIEW_OUT = [os.path.abspath(a) for a in sys.argv[sys.argv.index("--") + 1:]][:3]
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

def mat(name, color, rough, metal=0.0):
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*color, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    return m

WOOD = mat("Mat_Clipboard_Wood", (0.17, 0.075, 0.030), 0.65)
PAPER = mat("Mat_Clipboard_Paper", (0.80, 0.72, 0.55), 0.95)
BRASS = mat("Mat_Clipboard_Brass", (0.42, 0.29, 0.10), 0.40, 0.8)
PENCIL = mat("Mat_Clipboard_Pencil", (0.50, 0.07, 0.04), 0.55)
LEAD = mat("Mat_Clipboard_Lead", (0.05, 0.045, 0.04), 0.7)

def finish(ob, material, bevel):
    ob.data.materials.append(material)
    if bevel:
        m = ob.modifiers.new("Bevel", "BEVEL")
        m.width, m.segments, m.limit_method = bevel, 2, 'ANGLE'
    for p in ob.data.polygons:
        p.use_smooth = True
    w = ob.modifiers.new("Normals", "WEIGHTED_NORMAL")
    w.keep_sharp = True
    return ob

def plate(name, w, h, r, y0, y1, material, cx=0, cz=0, bevel=0.0, seg=6):
    """Rounded rectangle in the XZ plane, from y0 (front) to y1 (back)."""
    pts = []
    for sx, sz, a0 in ((1, 1, 0), (-1, 1, 90), (-1, -1, 180), (1, -1, 270)):
        for i in range(seg + 1):
            a = math.radians(a0 + 90 * i / seg)
            pts.append((cx + sx * (w / 2 - r) + r * math.cos(a), cz + sz * (h / 2 - r) + r * math.sin(a)))
    bm = bmesh.new()
    front = [bm.verts.new((x, y0, z)) for x, z in pts]
    back = [bm.verts.new((x, y1, z)) for x, z in pts]
    bm.faces.new(front)
    bm.faces.new(reversed(back))
    for i in range(len(pts)):
        j = (i + 1) % len(pts)
        bm.faces.new((front[i], back[i], back[j], front[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    scene.collection.objects.link(ob)
    return finish(ob, material, bevel)

def rod(name, a, b, r0, r1, material, seg=12):
    a, b = Vector(a), Vector(b)
    bpy.ops.mesh.primitive_cone_add(vertices=seg, radius1=r0, radius2=r1, depth=(b - a).length, location=(a + b) / 2)
    ob = bpy.context.object
    ob.name = ob.data.name = name
    ob.rotation_euler = (b - a).to_track_quat('Z', 'Y').to_euler()
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    return finish(ob, material, 0)

plate("Clipboard_Board", 0.305, 0.425, 0.018, 0.0010, 0.0080, WOOD, cz=0.016, bevel=0.0018)
plate("Clipboard_Paper", 0.270, 0.350, 0.003, 0.0000, 0.0010, PAPER)
# clip: flat spring plate, raised lip and the round wire handle
plate("Clipboard_Clip", 0.120, 0.034, 0.006, -0.0060, 0.0010, BRASS, cz=0.188, bevel=0.0018)
plate("Clipboard_Clip_Lip", 0.105, 0.010, 0.004, -0.0100, -0.0050, BRASS, cz=0.176, bevel=0.0015)
plate("Clipboard_Clip_Top", 0.050, 0.030, 0.012, -0.0050, 0.0010, BRASS, cz=0.212, bevel=0.0015)
# pencil tucked along the right edge, on two loops
x, y = 0.1465, -0.0035
rod("Clipboard_Pencil", (x, y, -0.085), (x, y, 0.065), 0.0038, 0.0038, PENCIL, 6)
rod("Clipboard_Pencil_Tip", (x, y, -0.085), (x, y, -0.099), 0.0038, 0.0006, PAPER, 6)
rod("Clipboard_Pencil_Lead", (x, y, -0.0955), (x, y, -0.1000), 0.0013, 0.0003, LEAD, 6)
rod("Clipboard_Pencil_Cap", (x, y, 0.065), (x, y, 0.074), 0.0041, 0.0041, BRASS, 12)
for i, z in enumerate((-0.045, 0.030)):
    plate(f"Clipboard_Loop_{i+1}", 0.0125, 0.009, 0.002, -0.0085, 0.0015, BRASS, cx=x, cz=z, bevel=0.001)

bpy.ops.object.select_all(action='SELECT')
bpy.context.view_layer.objects.active = bpy.data.objects["Clipboard_Board"]
bpy.ops.object.convert(target='MESH')
bpy.ops.object.join()
ob = bpy.context.object
ob.name = ob.data.name = "Clipboard"
print("TRIS", sum(len(p.vertices) - 2 for p in ob.data.polygons), "DIM", tuple(round(d, 3) for d in ob.dimensions))
bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
bpy.ops.export_scene.fbx(filepath=FBX_OUT, use_selection=True, apply_scale_options='FBX_SCALE_ALL',
                         bake_space_transform=True, object_types={'MESH'}, mesh_smooth_type='FACE')

cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
scene.collection.objects.link(cam)
cam.location = (0.22, -0.85, 0.12)
cam.rotation_euler = (Vector((0, 0, 0.015)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
scene.camera = cam
for loc, e in (((-0.6, -0.8, 0.9), 14), ((0.8, -0.6, 0.1), 5)):
    l = bpy.data.objects.new("L", bpy.data.lights.new("L", "AREA"))
    l.data.energy, l.data.size, l.location = e, 0.5, loc
    l.rotation_euler = (-Vector(loc)).to_track_quat('-Z', 'Y').to_euler()
    scene.collection.objects.link(l)
scene.world = bpy.data.worlds.new("W")
scene.render.engine = 'BLENDER_EEVEE'
scene.view_settings.view_transform = 'Standard'
scene.render.resolution_x = scene.render.resolution_y = 800
scene.render.filepath = PREVIEW_OUT
bpy.ops.render.render(write_still=True)
