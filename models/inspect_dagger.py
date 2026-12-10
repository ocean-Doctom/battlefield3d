import bpy
from mathutils import Vector

SRC = r"G:\2.battlefield3d\unity\Battlefield3D\Assets\Resources\Models\Double Dagger Stab.fbx"
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
print("--- objects ---")
for o in bpy.context.scene.objects:
    print(o.type, o.name, "parent", o.parent.name if o.parent else None)
print("--- actions ---")
for a in bpy.data.actions:
    print(a.name, a.frame_range[0], a.frame_range[1])
meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
print("mesh count", len(meshes))
for o in meshes:
    print("mesh", o.name, "verts", len(o.data.vertices), "mats", [s.name for s in o.material_slots])
    xs, ys, zs = [], [], []
    for v in o.data.vertices:
        w = o.matrix_world @ v.co
        xs.append(w.x); ys.append(w.y); zs.append(w.z)
    if xs:
        print("  world", round(min(xs), 3), round(max(xs), 3), round(min(ys), 3), round(max(ys), 3), round(min(zs), 3), round(max(zs), 3))
for img in bpy.data.images:
    print("image", img.name, img.size[0], img.size[1], img.filepath)
