# Dress the Mixamo body and keep its skeleton for walk poses.
# The dagger clip is only a rig source. The standing bind pose is what the game animates.
import math
import os

import bpy
from mathutils import Vector

SRC = r"G:\2.battlefield3d\unity\Battlefield3D\Assets\Resources\Models\Double Dagger Stab.fbx"
OUT = r"G:\2.battlefield3d\unity\Battlefield3D\Assets\Resources\Characters\swat.fbx"

SKIN = ("head", "neck", "hand", "thumb", "index", "middle", "ring", "pinky")
SHOES = ("foot", "toe")
PANTS = ("upleg", "leg")


def make_mat(name, color, rough):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    return mat


bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
arm = next(o for o in bpy.context.scene.objects if o.type == "ARMATURE")
body = next(o for o in bpy.context.scene.objects if o.name == "Beta_Surface")
for o in list(bpy.context.scene.objects):
    if o.type == "MESH" and o != body:
        bpy.data.objects.remove(o, do_unlink=True)

bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode="POSE")
bpy.ops.pose.select_all(action="SELECT")
bpy.ops.pose.transforms_clear()
bpy.ops.object.mode_set(mode="OBJECT")

# Confirm how the right limbs move, so the game swing uses the same local X.
bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode="POSE")
for name, angle in (("mixamorig:RightUpLeg", 35), ("mixamorig:RightArm", 80)):
    bpy.ops.pose.transforms_clear()
    bone = arm.pose.bones[name]
    bone.rotation_mode = "XYZ"
    bone.rotation_euler.x = math.radians(angle)
    bpy.context.view_layer.update()
    d = (arm.matrix_world @ bone.tail) - (arm.matrix_world @ bone.head)
    print("probe", name, tuple(round(v, 3) for v in d))
bpy.ops.pose.transforms_clear()
bpy.ops.object.mode_set(mode="OBJECT")

groups = {g.index: g.name.lower() for g in body.vertex_groups}
skin = make_mat("Skin", (0.74, 0.55, 0.44), 0.58)
shirt = make_mat("Shirt", (0.16, 0.24, 0.36), 0.72)
pants = make_mat("Pants", (0.18, 0.24, 0.38), 0.78)
shoes = make_mat("Shoes", (0.09, 0.08, 0.07), 0.5)
body.data.materials.clear()
for mat in (skin, shirt, pants, shoes):
    body.data.materials.append(mat)

for poly in body.data.polygons:
    best_i = -1
    best_w = 0.0
    seen = set()
    for vi in poly.vertices:
        for el in body.data.vertices[vi].groups:
            if el.weight > best_w:
                best_w = el.weight
                best_i = el.group
    name = groups.get(best_i, "")
    if any(k in name for k in SHOES):
        poly.material_index = 3
    elif any(k in name for k in PANTS):
        poly.material_index = 2
    elif any(k in name for k in SKIN):
        poly.material_index = 0
    else:
        poly.material_index = 1

counts = [0, 0, 0, 0]
for poly in body.data.polygons:
    counts[poly.material_index] += 1
print("faces skin shirt pants shoes", counts)

os.makedirs(os.path.dirname(OUT), exist_ok=True)
bpy.ops.object.select_all(action="DESELECT")
body.select_set(True)
arm.select_set(True)
bpy.context.view_layer.objects.active = arm
bpy.ops.export_scene.fbx(
    filepath=OUT,
    use_selection=True,
    apply_scale_options="FBX_SCALE_ALL",
    axis_forward="-Z",
    axis_up="Y",
    bake_space_transform=True,
    add_leaf_bones=False,
    path_mode="COPY",
    embed_textures=False,
    object_types={"ARMATURE", "MESH"},
    mesh_smooth_type="FACE",
)
print("exported", OUT, os.path.getsize(OUT))
