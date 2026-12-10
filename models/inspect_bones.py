import bpy
from mathutils import Vector

SRC = r"G:\2.battlefield3d\unity\Battlefield3D\Assets\Resources\Models\Double Dagger Stab.fbx"
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
arm = next(o for o in bpy.context.scene.objects if o.type == "ARMATURE")
bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode="POSE")
for b in arm.pose.bones:
    if any(k in b.name.lower() for k in ("arm", "forearm", "hand", "shoulder")):
        head = arm.matrix_world @ b.head
        tail = arm.matrix_world @ b.tail
        d = tail - head
        print(b.name, "dir", tuple(round(v, 2) for v in d))
