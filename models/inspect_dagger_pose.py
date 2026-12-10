import bpy

SRC = r"G:\2.battlefield3d\unity\Battlefield3D\Assets\Resources\Models\Double Dagger Stab.fbx"
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
obj = next(o for o in bpy.context.scene.objects if o.name == "Beta_Surface")
arm = next(o for o in bpy.context.scene.objects if o.type == "ARMATURE")
bpy.context.scene.frame_start = 1
bpy.context.scene.frame_end = 185
for frame in (1, 20, 50, 90, 130, 185):
    bpy.context.scene.frame_set(frame)
    deps = bpy.context.evaluated_depsgraph_get()
    ev = obj.evaluated_get(deps)
    xs, ys, zs = [], [], []
    for v in ev.data.vertices:
        w = ev.matrix_world @ v.co
        xs.append(w.x); ys.append(w.y); zs.append(w.z)
    print("frame", frame, "x", round(min(xs), 2), round(max(xs), 2), "y", round(min(ys), 2), round(max(ys), 2), "z", round(min(zs), 2), round(max(zs), 2))
