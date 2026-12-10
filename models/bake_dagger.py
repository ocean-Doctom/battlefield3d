# Bake the Mixamo character into the soldier slot, bind pose, feet on the ground.
import os

import bpy
from mathutils import Matrix, Vector

SRC = r"G:\2.battlefield3d\unity\Battlefield3D\Assets\Resources\Models\Double Dagger Stab.fbx"
OUT = r"G:\2.battlefield3d\unity\Battlefield3D\Assets\Resources\Characters\swat.fbx"


def bounds(obj):
    xs, ys, zs = [], [], []
    for v in obj.data.vertices:
        xs.append(v.co.x)
        ys.append(v.co.y)
        zs.append(v.co.z)
    lo = Vector((min(xs), min(ys), min(zs)))
    hi = Vector((max(xs), max(ys), max(zs)))
    return lo, hi


bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
bpy.context.scene.frame_set(1)
obj = next(o for o in bpy.context.scene.objects if o.name == "Beta_Surface")
bpy.ops.object.select_all(action="DESELECT")
obj.select_set(True)
bpy.context.view_layer.objects.active = obj
for mod in list(obj.modifiers):
    if mod.type == "ARMATURE":
        bpy.ops.object.modifier_apply(modifier=mod.name)
bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
for o in list(bpy.context.scene.objects):
    if o != obj:
        bpy.data.objects.remove(o, do_unlink=True)
lo, hi = bounds(obj)
height = hi.z - lo.z
print("raw", tuple(round(v, 3) for v in lo), tuple(round(v, 3) for v in hi), "h", round(height, 3))
scale = 1.78 / height if height > 0.01 else 1.0
mid_x = (lo.x + hi.x) * 0.5
mid_y = (lo.y + hi.y) * 0.5
for v in obj.data.vertices:
    v.co.x = (v.co.x - mid_x) * scale
    v.co.y = (v.co.y - mid_y) * scale
    v.co.z = (v.co.z - lo.z) * scale
obj.data.update()
head = [v.co for v in obj.data.vertices if v.co.z > 1.45]
ys = [v.y for v in head]
print("head y", round(min(ys), 3), round(max(ys), 3))
# Nose is the farther side of the head. Soldiers face Blender -Y, which becomes Unity forward.
if max(ys) > -min(ys):
    obj.data.transform(Matrix.Rotation(3.14159265, 4, "Z"))
    obj.data.update()
    print("turned to face -Y")
lo, hi = bounds(obj)
print("game", tuple(round(v, 3) for v in lo), tuple(round(v, 3) for v in hi))
for mat in obj.data.materials:
    if mat and mat.node_tree:
        for n in mat.node_tree.nodes:
            if n.type == "BSDF_PRINCIPLED":
                print("color", mat.name, tuple(round(c, 3) for c in n.inputs["Base Color"].default_value))
os.makedirs(os.path.dirname(OUT), exist_ok=True)
bpy.ops.export_scene.fbx(
    filepath=OUT,
    use_selection=False,
    apply_scale_options="FBX_SCALE_ALL",
    axis_forward="-Z",
    axis_up="Y",
    bake_space_transform=True,
    path_mode="COPY",
    embed_textures=False,
    object_types={"MESH"},
    mesh_smooth_type="FACE",
)
print("exported", OUT, os.path.getsize(OUT))
