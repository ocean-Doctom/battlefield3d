# Turn the Poly Haven scan into a game-sized tree and export an FBX for Unity.
import os

import bpy
from mathutils import Vector

SRC = r"G:\2.battlefield3d\unity\Battlefield3D\Assets\Art\TreeSource\island_tree_02_2k.gltf"
OUT = r"G:\2.battlefield3d\unity\Battlefield3D\Assets\Resources\Trees"
TARGET_HEIGHT = 6.4

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=SRC)

meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
print("objects", [(o.name, len(o.data.polygons)) for o in meshes])

for o in meshes:
    faces = len(o.data.polygons)
    if faces < 12000:
        continue
    name = o.name.lower()
    target = 90000 if "leaf" in name else 70000
    ratio = min(0.85, max(0.02, target / float(faces)))
    print("decimate", o.name, faces, "ratio", round(ratio, 3))
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    mod = o.modifiers.new("Decimate", "DECIMATE")
    mod.ratio = ratio
    bpy.ops.object.modifier_apply(modifier=mod.name)
    print("  now", len(o.data.polygons))

for mat in bpy.data.materials:
    print("mat", mat.name, "blend", getattr(mat, "blend_method", None))
    if "leaf" in mat.name.lower():
        try:
            mat.blend_method = "CLIP"
            mat.alpha_threshold = 0.35
        except Exception as e:
            print("blend skip", e)

bpy.ops.object.select_all(action="DESELECT")
for o in meshes:
    o.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
if len(meshes) > 1:
    bpy.ops.object.join()
obj = bpy.context.view_layer.objects.active

def world_bounds(o):
    pts = [o.matrix_world @ Vector(c) for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return lo, hi

lo, hi = world_bounds(obj)
print("raw bounds", lo, hi, "h", hi.z - lo.z)
height = hi.z - lo.z
scale = TARGET_HEIGHT / height if height > 0.01 else 1.0
obj.location.x -= (lo.x + hi.x) * 0.5
obj.location.y -= (lo.y + hi.y) * 0.5
obj.location.z -= lo.z
obj.scale = (scale, scale, scale)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
lo, hi = world_bounds(obj)
print("game bounds", lo, hi, "faces", len(obj.data.polygons))

os.makedirs(OUT, exist_ok=True)
bpy.ops.export_scene.fbx(
    filepath=os.path.join(OUT, "island_tree.fbx"),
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
print("exported")
