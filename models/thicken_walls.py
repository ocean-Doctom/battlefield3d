# Give the paper-thin street facade a solid thickness, inward, and re-export it.
import bpy
from mathutils import Vector

BLEND = r"G:\2.battlefield3d\models\alley.blend"
OUT = r"G:\2.battlefield3d\unity\Battlefield3D\Assets\Resources\Models\alley_facade.fbx"
THICK = 0.30

bpy.ops.wm.open_mainfile(filepath=BLEND)


def find_layer(layer, name):
    if layer.name == name:
        return layer
    for child in layer.children:
        found = find_layer(child, name)
        if found:
            return found
    return None


def is_shell(ob):
    n = ob.name.lower()
    return n.startswith("wall_") or n.startswith("cornice")


layer = find_layer(bpy.context.view_layer.layer_collection, "Alley")
bpy.context.view_layer.active_layer_collection = layer

# Street face of the south-west block looks +Y. Use it to see which way the normals point.
sample = None
for ob in layer.collection.objects:
    if ob.type != "MESH" or not ob.name.lower().startswith("wall_"):
        continue
    pts = [ob.matrix_world @ Vector(c) for c in ob.bound_box]
    y = sum(p.y for p in pts) / len(pts)
    x = sum(p.x for p in pts) / len(pts)
    if -16 < x < -8 and -6.2 < y < -4.2:
        sample = ob
        break
if sample:
    nrm = Vector((0, 0, 0))
    me = sample.data
    mw = sample.matrix_world
    for poly in me.polygons:
        nrm += (mw.to_3x3() @ poly.normal).normalized()
    print("sample", sample.name, "normal", tuple(round(v, 3) for v in nrm.normalized()))

# Positive offset extrudes along the normal. Street normals point outward, so negative goes indoors.
groups = {}
for ob in layer.collection.objects:
    if ob.type != "MESH" or not is_shell(ob):
        continue
    groups.setdefault(ob.data, []).append(ob)
done = 0
for data, obs in groups.items():
    xs = [v.co.x for v in data.vertices]
    ys = [v.co.y for v in data.vertices]
    zs = [v.co.z for v in data.vertices]
    dims = (max(xs) - min(xs), max(ys) - min(ys), max(zs) - min(zs))
    if min(dims) > 0.18:
        print("skip", obs[0].name, tuple(round(v, 3) for v in dims))
        continue
    main = obs[0]
    main.data = data.copy()
    bpy.ops.object.select_all(action="DESELECT")
    main.select_set(True)
    bpy.context.view_layer.objects.active = main
    mod = main.modifiers.new("Thick", "SOLIDIFY")
    mod.thickness = THICK
    mod.offset = -1.0
    mod.use_even_offset = True
    mod.use_quality_normals = True
    bpy.ops.object.modifier_apply(modifier=mod.name)
    for ob in obs[1:]:
        ob.data = main.data
    done += 1
    print("thick", main.name, "users", len(obs), tuple(round(v, 3) for v in dims))

print("thickened", done, "meshes")
bpy.ops.wm.save_mainfile(filepath=BLEND)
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
