import bpy, bmesh, math, os, sys
from mathutils import Vector

# ---------------------------------------------------------------
# Control panel dials (power load, fuel, barometer) for Lighthouse Keeper.
# Meters, fronts face -Y, back plates on y = 0. Each dial is a body plus a
# needle; the needle's origin is the dial's centre and it points straight up
# (the middle of the scale), so Unity only has to turn it +-115 degrees.
#
# Rebuild (from the project folder):
#   blender -b --factory-startup --python Assets/Blender/scripts/build_power_gauges.py -- \
#     "Assets/Blender/power gauges.blend" Assets/Models/Objects/power_gauges.fbx preview.png
# ---------------------------------------------------------------

BLEND_OUT, FBX_OUT, PREVIEW_OUT = [os.path.abspath(a) for a in sys.argv[sys.argv.index("--") + 1:]][:3]
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
lin = lambda c: tuple(((v + .055) / 1.055) ** 2.4 if v > .04045 else v / 12.92 for v in c)
def mat(name, srgb, rough, metal=0.0, emit=0.0):
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]; c = (*lin(srgb), 1)
    b.inputs["Base Color"].default_value = c
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    b.inputs["Emission Color"].default_value = c
    b.inputs["Emission Strength"].default_value = emit
    return m
GLOW = .28
BRASS = mat("Mat_Gauge_Brass", (.66, .55, .31), .42, .75)
CASE = mat("Mat_Gauge_Case", (.20, .22, .22), .55, .4)
FACE = mat("Mat_Gauge_Face", (.865, .80, .64), .8, 0, GLOW)
INK = mat("Mat_Gauge_Ink", (.09, .08, .07), .8)
GREEN = mat("Mat_Gauge_Green", (.30, .47, .28), .8, 0, GLOW)
AMBER = mat("Mat_Gauge_Amber", (.85, .58, .16), .8, 0, GLOW)
RED = mat("Mat_Gauge_Red", (.74, .17, .11), .8, 0, GLOW)
NEEDLE = mat("Mat_Gauge_Needle", (.70, .12, .08), .5)

def link(name, me, m, parent):
    o = bpy.data.objects.new(name, me); scene.collection.objects.link(o)
    o.data.materials.append(m); o.parent = parent; return o
def flat(name, pts, y, m, parent):
    bm = bmesh.new(); f = bm.faces.new([bm.verts.new((x, y, z)) for x, z in pts]); bm.normal_update()
    if f.normal.y > 0: f.normal_flip()
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free(); return link(name, me, m, parent)
def prism(name, pts, y0, y1, m, parent, bevel=0):
    bm = bmesh.new(); a = [bm.verts.new((x, y0, z)) for x, z in pts]; b = [bm.verts.new((x, y1, z)) for x, z in pts]
    bm.faces.new(a); bm.faces.new(b[::-1])
    for i in range(len(a)): j = (i + 1) % len(a); bm.faces.new((a[i], b[i], b[j], a[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces); me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = link(name, me, m, parent)
    if bevel: mod = o.modifiers.new("b", "BEVEL"); mod.width = bevel; mod.segments = 2
    return o
def lathe(name, prof, m, parent, n=40):
    bm = bmesh.new(); rings = [[bm.verts.new((r * math.sin(2 * math.pi * i / n), y, r * math.cos(2 * math.pi * i / n))) for i in range(n)] for r, y in prof]
    for a, b in zip(rings, rings[1:]):
        for i in range(n): j = (i + 1) % n; bm.faces.new((a[i], a[j], b[j], b[i]))
    me = bpy.data.meshes.new(name); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(me); bm.free()
    o = link(name, me, m, parent)
    for p in me.polygons: p.use_smooth = True
    o.modifiers.new("s", "EDGE_SPLIT").split_angle = math.radians(35); return o
pol = lambda r, d: (r * math.sin(math.radians(d)), r * math.cos(math.radians(d)))
circle = lambda r, n=40, cx=0, cz=0: [(cx + r * math.sin(2 * math.pi * i / n), cz + r * math.cos(2 * math.pi * i / n)) for i in range(n)]
SWEEP = 115
ang = lambda v: -SWEEP + 2 * SWEEP * v
def sector(name, r0, r1, v0, v1, y, m, parent):
    n = max(2, int(abs(v1 - v0) * 40)); a = [ang(v0 + (v1 - v0) * i / n) for i in range(n + 1)]
    bm = bmesh.new(); p = [bm.verts.new((pol(r0, d)[0], y, pol(r0, d)[1])) for d in a]; q = [bm.verts.new((pol(r1, d)[0], y, pol(r1, d)[1])) for d in a]
    for i in range(n):
        f = bm.faces.new((p[i], p[i + 1], q[i + 1], q[i])); f.normal_update()
        if f.normal.y > 0: f.normal_flip()
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free(); return link(name, me, m, parent)
def tick(v, r0, r1, w, y, parent):
    d = math.radians(ang(v)); s, c = math.sin(d), math.cos(d)
    flat("Tick", [(r * s + k * w * c, r * c - k * w * s) for r, k in ((r0, -1), (r0, 1), (r1, 1), (r1, -1))], y, INK, parent)
def letter(t, v, parent):
    cu = bpy.data.curves.new(t, "FONT"); cu.body = t; cu.size = .017; cu.align_x = "CENTER"; cu.align_y = "CENTER"; cu.offset = .0004
    o = bpy.data.objects.new(t, cu); scene.collection.objects.link(o); o.data.materials.append(INK); o.parent = parent
    x, z = pol(.0325, ang(v)); o.location = (x, -.0135, z); o.rotation_euler = (math.pi / 2, 0, 0)
def gauge(name, x, bands, value, icon):
    g = bpy.data.objects.new(name, None); scene.collection.objects.link(g); g.location = (x, 0, 0)
    lathe("Case", [(.072, 0), (.072, -.008), (.066, -.012), (.061, -.012)], CASE, g)
    lathe("Rim", [(.0665, -.011), (.0665, -.019), (.0635, -.0225), (.0595, -.0215), (.0575, -.0125)], BRASS, g)
    flat("Face", circle(.0605), -.0125, FACE, g)
    for a, b, m in bands: sector("Band", .0445, .0525, a, b, -.0132, m, g)
    for i in range(11): tick(i / 10, .0425 if i % 5 else .039, .0545, .0006 if i % 5 else .0011, -.0138, g)
    icon(g)
    n = bpy.data.objects.new(name + "_Needle", None); scene.collection.objects.link(n); n.parent = g; n.rotation_euler = (0, math.radians(ang(value)), 0)
    prism("Needle", [(-.0023, -.012), (.0023, -.012), (.0013, .040), (0, .0505), (-.0013, .040)], -.0172, -.0160, NEEDLE, n)
    prism("Hub", circle(.0075, 20), -.0205, -.0135, BRASS, g, .001)
    for d in (45, 135, 225, 315): sx, sz = pol(.0688, d); prism("Screw", circle(.0024, 8, sx, sz), -.0118, -.009, BRASS, g)
def bolt(g):
    k = .0125; p = [(.25, 1), (-.62, -.12), (-.08, -.12), (-.3, -1), (.62, .22), (.08, .22)]
    flat("Bolt", [(a * k, b * k - .030) for a, b in p], -.0135, INK, g)
def pump(g):
    o = (-.002, -.031); r = lambda x0, x1, z0, z1, m=INK, y=-.0135: flat("Pump", [(o[0] + x0, o[1] + z0), (o[0] + x1, o[1] + z0), (o[0] + x1, o[1] + z1), (o[0] + x0, o[1] + z1)], y, m, g)
    r(-.008, .005, -.011, .011); r(-.0098, .0068, -.0125, -.0100); r(-.0055, .0025, .0025, .0080, FACE, -.0139)
    r(.005, .0088, -.0035, -.0017); r(.0072, .0090, -.0035, .0075); r(.0052, .0090, .0062, .0080)
    letter("E", .03, g); letter("F", .97, g)
LOAD = [(0, .6, GREEN), (.6, .8, AMBER), (.8, 1, RED)]; FUEL = [(0, .12, RED), (.12, .25, AMBER)]
def strip(g, pts, w, y=-.0135):
    for (a, b), (c, d) in zip(pts, pts[1:]): flat("Strip", [(a, b - w), (c, d - w), (c, d + w), (a, b + w)], y, INK, g)
def waves(g, cx, cz, half, rows, gap):
    for r in range(rows):
        z = cz + (r - (rows - 1) / 2) * gap
        strip(g, [(cx - half + 2 * half * i / 12, z + .0009 * math.sin(i / 12 * 4 * math.pi)) for i in range(13)], .00055)
def weather(g):
    for x, z, r in ((-.0065, -.0285, .0048), (.0005, -.0255, .0068), (.0075, -.0290, .0043)): flat("Cloud", circle(r, 20, x, z), -.0135, INK, g)
    flat("Cloud", [(-.0065, -.0333), (.0075, -.0333), (.0075, -.0285), (-.0065, -.0285)], -.01352, INK, g)
    waves(g, .0005, -.0385, .0105, 2, .0032)
    x, z = pol(.0325, ang(.04)); waves(g, x, z, .0062, 3, .0034)          # low: fog
    x, z = pol(.0325, ang(.96)); flat("Sun", circle(.0032, 16, x, z), -.0135, INK, g)   # high: fine
    for i in range(8):
        d = i * math.pi / 4; s, c = math.sin(d), math.cos(d)
        flat("Ray", [(x + r * s + k * .0005 * c, z + r * c - k * .0005 * s) for r, k in ((.0043, -1), (.0043, 1), (.0068, 1), (.0068, -1))], -.0135, INK, g)
AIR = [(0, .25, RED), (.25, .5, AMBER)]
gauge("LoadGauge", -.105, LOAD, .5, bolt)
gauge("FuelGauge", .105, FUEL, .5, pump)
gauge("Barometer", -.34, AIR, .5, weather)   # middle section, next to the fog lamp
GAUGES = ("LoadGauge", "FuelGauge", "Barometer")

# one mesh per dial body, one per needle, all unparented
bpy.ops.object.select_all(action='SELECT')
bpy.context.view_layer.objects.active = next(o for o in scene.objects if o.type == 'MESH')
bpy.ops.object.convert(target='MESH')
parts = []
for n in GAUGES:
    root, pivot = bpy.data.objects[n], bpy.data.objects[n + "_Needle"]
    for owner, name in ((root, n + "_Body"), (pivot, n + "_Pointer")):
        kids = [o for o in scene.objects if o.parent == owner and o.type == 'MESH']
        bpy.ops.object.select_all(action='DESELECT')
        for o in kids:
            o.select_set(True)
        bpy.context.view_layer.objects.active = kids[0]
        bpy.ops.object.parent_clear(type='CLEAR_KEEP_TRANSFORM')
        bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
        if len(kids) > 1:
            bpy.ops.object.join()
        ob = bpy.context.object
        ob.name = ob.data.name = name
        ob.data.transform(__import__("mathutils").Matrix.Translation((-root.location.x, 0, 0)))
        ob.location = (root.location.x, 0, 0)
        parts.append(ob)
for n in GAUGES:
    bpy.data.objects.remove(bpy.data.objects[n + "_Needle"]); bpy.data.objects.remove(bpy.data.objects[n])
bpy.ops.object.select_all(action='DESELECT')
for o in parts:
    o.select_set(True)
    print("PART", o.name, "tris", sum(len(p.vertices) - 2 for p in o.data.polygons), [m.name for m in o.data.materials])
bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
bpy.ops.export_scene.fbx(filepath=FBX_OUT, use_selection=True, apply_scale_options='FBX_SCALE_ALL',
                         bake_space_transform=True, object_types={'MESH'}, mesh_smooth_type='FACE')

# preview only: the panel section
G2 = mat("Panel", (.276, .369, .335), .7); DK = mat("Desk", (.20, .17, .13), .7)
box = lambda n, x0, x1, z0, z1, y0, y1, m: prism(n, [(x0, z0), (x1, z0), (x1, z1), (x0, z1)], y0, y1, m, None, .002)
box("Panel", -.75, .30, -.115, .115, 0, .04, G2)
for a in ((-.75, .245, .084, .094), (-.75, .245, -.094, -.084), (-.24, -.23, -.09, .09), (.235, .245, -.09, .09)): box("Trim", *a, -.006, 0, BRASS)
box("Top", -.75, .32, .112, .135, -.03, .05, G2); box("Desk", -.75, .32, -.20, -.115, -.9, .05, DK)
scene.world = bpy.data.worlds.new("W"); scene.world.use_nodes = True
scene.world.node_tree.nodes["Background"].inputs[0].default_value = (.05, .045, .05, 1); scene.world.node_tree.nodes["Background"].inputs[1].default_value = 1
for loc, e, s in (((.5, -.9, 1.1), 11, .25), ((-.9, -.7, .8), 3, .4)):
    l = bpy.data.objects.new("L", bpy.data.lights.new("L", "AREA")); l.data.energy, l.data.size, l.location, l.data.color = e, s, loc, (1, .78, .55)
    l.rotation_euler = (-Vector(loc)).to_track_quat('-Z', 'Y').to_euler(); scene.collection.objects.link(l)
cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scene.collection.objects.link(cam); scene.camera = cam
scene.render.engine = 'BLENDER_EEVEE'; scene.view_settings.view_transform = 'Standard'
scene.render.resolution_x, scene.render.resolution_y = 1000, 560
cam.location = (-.12, -.75, .06); cam.data.lens = 46
cam.rotation_euler = (Vector((-.12, 0, 0)) - cam.location).to_track_quat('-Z', 'Y').to_euler()
scene.render.filepath = PREVIEW_OUT
bpy.ops.render.render(write_still=True)
