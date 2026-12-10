# Open the alley blend and place the scanned tree plus photo materials,
# so the combined scene is visible in Blender. Does not rewrite the game OBJ.
import os

import bpy
from mathutils import Vector

ROOT = r"G:\2.battlefield3d"
BLEND = os.path.join(ROOT, "models", "alley.blend")
TREE = os.path.join(ROOT, r"unity\Battlefield3D\Assets\Art\TreeSource\island_tree_02_2k.gltf")
PBR = os.path.join(ROOT, r"unity\Battlefield3D\Assets\Art\PBR")
SLOTS = os.path.join(ROOT, r"unity\Battlefield3D\Assets\Resources\Models\alley_trees.txt")
TARGET_HEIGHT = 6.4

# Same extra tiling the game applies on top of the mesh UVs.
TILE = {
    "Brick": (1.4, 1.4),
    "Plaster": (0.85, 0.85),
    "Asphalt": (0.28, 0.28),
    "Tile": (1.5, 1.5),
    "Wood": (1.8, 1.8),
    "Concrete": (0.7, 0.7),
    "Metal": (2.2, 2.2),
}
PBR_KEY = {
    "Brick": "brick",
    "Plaster": "plaster",
    "Asphalt": "asphalt",
    "Tile": "tile",
    "Wood": "wood",
    "Concrete": "concrete",
    "Metal": "metal",
}


def load_image(path, color):
    img = bpy.data.images.load(path, check_existing=True)
    try:
        img.colorspace_settings.name = "sRGB" if color else "Non-Color"
    except Exception as e:
        print("colorspace", path, e)
    return img


def hook(mat, key):
    tile = TILE[key]
    slug = PBR_KEY[key]
    diff = load_image(os.path.join(PBR, slug + "_diff.jpg"), True)
    nor = load_image(os.path.join(PBR, slug + "_nor.jpg"), False)
    rough = load_image(os.path.join(PBR, slug + "_rough.jpg"), False)
    nt = mat.node_tree
    if nt is None:
        mat.use_nodes = True
        nt = mat.node_tree
    bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
    if bsdf is None:
        print("no bsdf", mat.name)
        return
    uv = nt.nodes.new("ShaderNodeUVMap")
    mapping = nt.nodes.new("ShaderNodeMapping")
    mapping.inputs["Scale"].default_value = (tile[0], tile[1], 1.0)
    nt.links.new(uv.outputs["UV"], mapping.inputs["Vector"])

    def tex_node(img, name):
        node = nt.nodes.new("ShaderNodeTexImage")
        node.name = name
        node.image = img
        nt.links.new(mapping.outputs["Vector"], node.inputs["Vector"])
        return node

    albedo = tex_node(diff, "Albedo")
    nt.links.new(albedo.outputs["Color"], bsdf.inputs["Base Color"])
    nimg = tex_node(nor, "Normal")
    nmap = nt.nodes.new("ShaderNodeNormalMap")
    nt.links.new(nimg.outputs["Color"], nmap.inputs["Color"])
    nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
    rimg = tex_node(rough, "Rough")
    nt.links.new(rimg.outputs["Color"], bsdf.inputs["Roughness"])
    bsdf.inputs["Metallic"].default_value = 0.7 if key == "Metal" else 0.0
    mat.diffuse_color = (1, 1, 1, 1)


def world_bounds(o):
    pts = [o.matrix_world @ Vector(c) for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return lo, hi


bpy.ops.wm.open_mainfile(filepath=BLEND)

for mat in bpy.data.materials:
    if mat.name in PBR_KEY:
        hook(mat, mat.name)
        print("textured", mat.name)

before = {o.name for o in bpy.data.objects}
bpy.ops.import_scene.gltf(filepath=TREE)
imported = [o for o in bpy.data.objects if o.name not in before and o.type == "MESH"]
print("imported", [(o.name, len(o.data.polygons)) for o in imported])

for o in imported:
    faces = len(o.data.polygons)
    if faces < 12000:
        continue
    ratio = min(0.85, max(0.02, 70000 / float(faces)))
    bpy.context.view_layer.objects.active = o
    o.select_set(True)
    mod = o.modifiers.new("Decimate", "DECIMATE")
    mod.ratio = ratio
    bpy.ops.object.modifier_apply(modifier=mod.name)
    print("decimated", o.name, len(o.data.polygons))

bpy.ops.object.select_all(action="DESELECT")
for o in imported:
    o.select_set(True)
bpy.context.view_layer.objects.active = imported[0]
if len(imported) > 1:
    bpy.ops.object.join()
tree = bpy.context.view_layer.objects.active
tree.name = "ScannedTree"

lo, hi = world_bounds(tree)
height = hi.z - lo.z
scale = TARGET_HEIGHT / height if height > 0.01 else 1.0
tree.location.x -= (lo.x + hi.x) * 0.5
tree.location.y -= (lo.y + hi.y) * 0.5
tree.location.z -= lo.z
tree.scale = (scale, scale, scale)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
print("tree bounds", world_bounds(tree), "faces", len(tree.data.polygons))

slots = []
with open(SLOTS, encoding="utf-8") as f:
    for raw in f:
        raw = raw.strip()
        if not raw or raw.startswith("#"):
            continue
        p = raw.split()
        slots.append((float(p[0]), float(p[1]), float(p[2]), int(float(p[3])) if len(p) > 3 else 0))

for i, (x, z, sc, seed) in enumerate(slots):
    ob = tree if i == 0 else tree.copy()
    if i > 0:
        ob.data = tree.data
        bpy.context.collection.objects.link(ob)
    ob.name = "Tree_%02d" % i
    # Blend file is Z-up: (simX, simZ, height).
    ob.location = (x, z, 0.0)
    ob.rotation_euler = (0.0, 0.0, (x * 47.0 + z * 19.0) * 0.0174533)
    ob.scale = (sc, sc, sc)

bpy.ops.wm.save_mainfile()
print("saved", BLEND, "trees", len(slots))
