import bpy, bmesh, math, os, sys

# ---------------------------------------------------------------
# The buoy icon on the plate of the buoy lights' lever.
# Meters, fronts face -Y, flat on y = 0, origin at the middle of the plate.
#
# Rebuild (from the project folder):
#   blender -b --factory-startup --python Assets/Blender/scripts/build_buoy_icon.py -- \
#     Assets/Models/Objects/buoy_icon.fbx
# ---------------------------------------------------------------

FBX_OUT = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
bpy.ops.wm.read_factory_settings(use_empty=True)
lin = lambda v: ((v + .055) / 1.055) ** 2.4
m = bpy.data.materials.new("Mat_Buoy_Icon"); m.use_nodes = True
b = m.node_tree.nodes["Principled BSDF"]; c = (lin(.95), lin(.62), lin(.30), 1)
b.inputs["Base Color"].default_value = b.inputs["Emission Color"].default_value = c
b.inputs["Roughness"].default_value = .8; b.inputs["Emission Strength"].default_value = .9

bm = bmesh.new()
K, CX, CZ = .0135, .0425, .034                       # size, and place: right of the lever, forwards
def flat(pts):
    f = bm.faces.new([bm.verts.new((CX + x * K, 0, CZ + z * K)) for x, z in pts]); f.normal_update()
    if f.normal.y > 0: f.normal_flip()
flat([(-.75, -.55), (.75, -.55), (.55, -.15), (-.55, -.15)])                        # float
flat([(-.42, -.05), (.42, -.05), (.16, .75), (-.16, .75)])                          # tower
flat([(.22 * math.sin(i * math.pi / 6), 1.07 + .22 * math.cos(i * math.pi / 6)) for i in range(12)])   # lamp
for s in (-1, 1):                                                                   # rays
    for a in (60, 100):
        d = math.radians(a); x, z = math.sin(d) * s, math.cos(d); w = .055
        flat([(x * r - k * w * z, 1.07 + z * r + k * w * x) for r, k in ((.40, -1), (.40, 1), (.78, 1), (.78, -1))])
for z in (-.80, -1.08):                                                             # water
    p = [(-1 + 2 * i / 12, z + .07 * math.sin(i / 12 * 4 * math.pi)) for i in range(13)]
    for (x0, z0), (x1, z1) in zip(p, p[1:]): flat([(x0, z0 - .06), (x1, z1 - .06), (x1, z1 + .06), (x0, z0 + .06)])
bmesh.ops.triangulate(bm, faces=bm.faces[:])
me = bpy.data.meshes.new("Buoy_Icon"); bm.to_mesh(me); bm.free(); me.materials.append(m)
o = bpy.data.objects.new("Buoy_Icon", me); bpy.context.scene.collection.objects.link(o); o.select_set(True)
bpy.ops.export_scene.fbx(filepath=FBX_OUT, use_selection=True, apply_scale_options='FBX_SCALE_ALL',
                         bake_space_transform=True, object_types={'MESH'}, mesh_smooth_type='FACE')
print("ICON", len(me.polygons), "tris")
