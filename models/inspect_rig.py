import math

import bpy
from mathutils import Vector

SRC = r"G:\2.battlefield3d\unity\Battlefield3D\Assets\Resources\Models\Double Dagger Stab.fbx"
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
arm = next(o for o in bpy.context.scene.objects if o.type == "ARMATURE")
bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode="POSE")
bpy.ops.pose.select_all(action="SELECT")
bpy.ops.pose.transforms_clear()


def tail_dir(name):
    b = arm.pose.bones[name]
    d = (arm.matrix_world @ b.tail) - (arm.matrix_world @ b.head)
    return Vector(d)


def report(label, name):
    d = tail_dir(name)
    print(label, name, tuple(round(v, 3) for v in d))


for n in ("mixamorig:LeftUpLeg", "mixamorig:LeftLeg", "mixamorig:LeftArm", "mixamorig:LeftForeArm", "mixamorig:Hips"):
    report("rest", n)

bone = arm.pose.bones["mixamorig:LeftUpLeg"]
for axis in ("X", "Y", "Z"):
    bpy.ops.pose.transforms_clear()
    bone.rotation_mode = "XYZ"
    setattr(bone.rotation_euler, axis.lower(), math.radians(35))
    bpy.context.view_layer.update()
    report("leg+" + axis, "mixamorig:LeftUpLeg")

bone = arm.pose.bones["mixamorig:LeftArm"]
for axis in ("X", "Y", "Z"):
    bpy.ops.pose.transforms_clear()
    bone.rotation_mode = "XYZ"
    setattr(bone.rotation_euler, axis.lower(), math.radians(70))
    bpy.context.view_layer.update()
    report("arm+" + axis, "mixamorig:LeftArm")
