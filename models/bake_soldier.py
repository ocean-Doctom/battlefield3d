# Bake the Mixamo soldier into the character slot Unity already loads.
import os
import shutil

import bpy
from mathutils import Vector

SRC = r"G:\2.battlefield3d\models\source\characters\casual_man.glb"
OUT = r"G:\2.battlefield3d\unity\Battlefield3D\Assets\Resources\Characters\swat.fbx"


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def meshes():
    return [o for o in bpy.context.scene.objects if o.type == "MESH"]


def join_all():
    objs = meshes()
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
    if len(objs) > 1:
        bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    return obj


def bounds(obj):
    xs, ys, zs = [], [], []
    for v in obj.data.vertices:
        xs.append(v.co.x)
        ys.append(v.co.y)
        zs.append(v.co.z)
    lo = Vector((min(xs), min(ys), min(zs)))
    hi = Vector((max(xs), max(ys), max(zs)))
    return lo, hi


clear()
bpy.ops.import_scene.gltf(filepath=SRC)
obj = join_all()
lo, hi = bounds(obj)
height = hi.z - lo.z
print("soldier raw", tuple(round(v, 3) for v in lo), tuple(round(v, 3) for v in hi), "h", round(height, 3))
tex_dir = os.path.join(os.path.dirname(OUT), "swat.fbm")
if os.path.isdir(tex_dir):
    shutil.rmtree(tex_dir)
os.makedirs(tex_dir, exist_ok=True)
print("materials", [s.name for s in obj.material_slots])
seen = set()
for mat in bpy.data.materials:
    if not mat or not mat.use_nodes:
        continue
    for n in mat.node_tree.nodes:
        if n.type != "TEX_IMAGE" or not n.image or n.image.name in seen:
            continue
        seen.add(n.image.name)
        img = n.image
        safe = "".join(c if c.isalnum() else "_" for c in img.name) + ".png"
        img.filepath_raw = os.path.join(tex_dir, safe)
        img.file_format = "PNG"
        img.save()
        print("tex", img.name, img.size[0], img.size[1], "->", img.filepath_raw)
scale = 1.78 / height if height > 0.01 else 1.0
mid_x = (lo.x + hi.x) * 0.5
mid_y = (lo.y + hi.y) * 0.5
for v in obj.data.vertices:
    v.co.x = (v.co.x - mid_x) * scale
    v.co.y = (v.co.y - mid_y) * scale
    v.co.z = (v.co.z - lo.z) * scale
obj.data.update()
lo, hi = bounds(obj)
print("soldier game", tuple(round(v, 3) for v in lo), tuple(round(v, 3) for v in hi))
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
