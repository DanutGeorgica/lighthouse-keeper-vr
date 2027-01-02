import bpy, bmesh, os, sys

# ---------------------------------------------------------------
# Marks for the throttle lever's plate: one, two and three bars (low, normal,
# high) next to the three notches, and a bolt at the top.
# Meters, fronts face -Y, flat on y = 0, origin at the middle of the plate.
#
# Rebuild (from the project folder):
#   blender -b --factory-startup --python Assets/Blender/scripts/build_throttle_marks.py -- \
#     Assets/Models/Objects/throttle_marks.fbx
# ---------------------------------------------------------------

FBX_OUT = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
bpy.ops.wm.read_factory_settings(use_empty=True)
lin = lambda v: ((v + .055) / 1.055) ** 2.4
m = bpy.data.materials.new("Mat_Throttle_Mark"); m.use_nodes = True
b = m.node_tree.nodes["Principled BSDF"]; c = (lin(.865), lin(.80), lin(.64), 1)
b.inputs["Base Color"].default_value = b.inputs["Emission Color"].default_value = c
b.inputs["Roughness"].default_value = .8; b.inputs["Emission Strength"].default_value = .2

bm = bmesh.new()
def flat(pts):
    f = bm.faces.new([bm.verts.new((x, 0, z)) for x, z in pts]); f.normal_update()
    if f.normal.y > 0: f.normal_flip()
rect = lambda x0, x1, z0, z1: flat([(x0, z0), (x1, z0), (x1, z1), (x0, z1)])

for bars, z in ((1, -.036), (2, 0), (3, .036)):      # towards the player, upright, forwards
    for i in range(bars):
        x = .0335 + i * .0076
        rect(x, x + .0054, z - .0095, z - .0095 + .007 + i * .006)
k = .0105
flat([(a * k, .060 + d * k) for a, d in ((.25, 1), (-.62, -.12), (-.08, -.12), (-.3, -1), (.62, .22), (.08, .22))])
bmesh.ops.triangulate(bm, faces=bm.faces[:])
me = bpy.data.meshes.new("Throttle_Marks"); bm.to_mesh(me); bm.free(); me.materials.append(m)
o = bpy.data.objects.new("Throttle_Marks", me); bpy.context.scene.collection.objects.link(o); o.select_set(True)
bpy.ops.export_scene.fbx(filepath=FBX_OUT, use_selection=True, apply_scale_options='FBX_SCALE_ALL',
                         bake_space_transform=True, object_types={'MESH'}, mesh_smooth_type='FACE')
print("MARKS", len(me.polygons), "tris")
