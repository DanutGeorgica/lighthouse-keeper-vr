import bpy, bmesh, math, os, sys

# ---------------------------------------------------------------
# The icon on the plate of the lens brake lever: a lens between two brake shoes.
# Meters, fronts face -Y, flat on y = 0, origin at the middle of the plate.
#
# Rebuild (from the project folder):
#   blender -b --factory-startup --python Assets/Blender/scripts/build_lens_brake_icon.py -- \
#     Assets/Models/Objects/lens_brake_icon.fbx
# ---------------------------------------------------------------

FBX_OUT = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
bpy.ops.wm.read_factory_settings(use_empty=True)
lin = lambda v: ((v + .055) / 1.055) ** 2.4
m = bpy.data.materials.new("Mat_Lens_Brake_Icon"); m.use_nodes = True
b = m.node_tree.nodes["Principled BSDF"]; c = (lin(.55), lin(.80), lin(.95), 1)
b.inputs["Base Color"].default_value = b.inputs["Emission Color"].default_value = c
b.inputs["Roughness"].default_value = .8; b.inputs["Emission Strength"].default_value = .9

bm = bmesh.new()
K, CX, CZ = .0135, .0425, .034                       # size, and place: right of the lever, forwards
def flat(pts):
    f = bm.faces.new([bm.verts.new((CX + x * K, 0, CZ + z * K)) for x, z in pts]); f.normal_update()
    if f.normal.y > 0: f.normal_flip()
def arc(r0, r1, a0, a1, n):                           # a ring piece, angles in degrees from the top
    p = [math.radians(a0 + (a1 - a0) * i / n) for i in range(n + 1)]
    for a, b in zip(p, p[1:]):
        flat([(r * math.sin(t), r * math.cos(t)) for r, t in ((r0, a), (r1, a), (r1, b), (r0, b))])
arc(.62, .76, 0, 360, 32)                                                           # lens: frame
flat([(.20 * math.sin(i * math.pi / 8), .42 * math.cos(i * math.pi / 8)) for i in range(16)])   # lens: glass
arc(.94, 1.20, 50, 130, 10); arc(.94, 1.20, 230, 310, 10)                           # brake shoes
bmesh.ops.triangulate(bm, faces=bm.faces[:])
me = bpy.data.meshes.new("Lens_Brake_Icon"); bm.to_mesh(me); bm.free(); me.materials.append(m)
o = bpy.data.objects.new("Lens_Brake_Icon", me); bpy.context.scene.collection.objects.link(o); o.select_set(True)
bpy.ops.export_scene.fbx(filepath=FBX_OUT, use_selection=True, apply_scale_options='FBX_SCALE_ALL',
                         bake_space_transform=True, object_types={'MESH'}, mesh_smooth_type='FACE')
print("ICON", len(me.polygons), "tris")
