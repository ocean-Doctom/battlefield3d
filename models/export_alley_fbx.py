import bpy

BLEND = r"G:\2.battlefield3d\models\alley.blend"
OUT = r"G:\2.battlefield3d\unity\Battlefield3D\Assets\Resources\Models\alley_facade.fbx"

bpy.ops.wm.open_mainfile(filepath=BLEND)

def find_layer(layer, name):
    if layer.name == name:
        return layer
    for child in layer.children:
        found = find_layer(child, name)
        if found:
            return found
    return None

layer = find_layer(bpy.context.view_layer.layer_collection, "Alley")
bpy.context.view_layer.active_layer_collection = layer
bpy.ops.export_scene.fbx(
    filepath=OUT,
    use_active_collection=True,
    apply_scale_options="FBX_SCALE_ALL",
    axis_forward="-Z",
    axis_up="Y",
    bake_space_transform=True,
    path_mode="COPY",
    embed_textures=False,
    object_types={"MESH"},
    mesh_smooth_type="FACE",
)
print("exported", OUT)
