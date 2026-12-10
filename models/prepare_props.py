# Normalize the downloaded character, guns, and furniture, then export FBX for Unity.
# Also write furniture positions and append their collision to alley.txt.
import math
import os

import bpy
from mathutils import Vector

ROOT = r"G:\2.battlefield3d"
SRC = os.path.join(ROOT, "models", "source")
CHAR_OUT = os.path.join(ROOT, r"unity\Battlefield3D\Assets\Resources\Characters")
GUN_OUT = os.path.join(ROOT, r"unity\Battlefield3D\Assets\Resources\Guns")
FURN_OUT = os.path.join(ROOT, r"unity\Battlefield3D\Assets\Resources\Furniture")
MODELS = os.path.join(ROOT, r"unity\Battlefield3D\Assets\Resources\Models")

ITEMS = [
    ("bed", os.path.join(SRC, r"props\GothicBed_01\GothicBed_01_1k.gltf")),
    ("cabinet", os.path.join(SRC, r"props\painted_wooden_cabinet\painted_wooden_cabinet_1k.gltf")),
    ("sofa", os.path.join(SRC, r"props\Sofa_01\Sofa_01_1k.gltf")),
    ("table", os.path.join(SRC, r"props\WoodenTable_02\WoodenTable_02_1k.gltf")),
    ("chair", os.path.join(SRC, r"props\SchoolChair_01\SchoolChair_01_1k.gltf")),
]


def clear():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def meshes():
    return [o for o in bpy.context.scene.objects if o.type == "MESH"]


def join_all():
    objs = meshes()
    if not objs:
        raise RuntimeError("no mesh")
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


def vertex_bounds(obj):
    xs, ys, zs = [], [], []
    for v in obj.data.vertices:
        xs.append(v.co.x)
        ys.append(v.co.y)
        zs.append(v.co.z)
    lo = Vector((min(xs), min(ys), min(zs)))
    hi = Vector((max(xs), max(ys), max(zs)))
    return lo, hi


def world_bounds(o):
    pts = [o.matrix_world @ Vector(c) for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return lo, hi


def export(path):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=path,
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
    print("exported", path)


def prepare_character():
    clear()
    bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, r"characters\Swat.glb"))
    obj = join_all()
    lo, hi = vertex_bounds(obj)
    height = hi.z - lo.z
    print("swat raw", lo, hi, "h", height)
    scale = 1.78 / height if height > 0.01 else 1.0
    mid_x = (lo.x + hi.x) * 0.5
    mid_y = (lo.y + hi.y) * 0.5
    for v in obj.data.vertices:
        v.co.x = (v.co.x - mid_x) * scale
        v.co.y = (v.co.y - mid_y) * scale
        v.co.z = (v.co.z - lo.z) * scale
    obj.data.update()
    lo, hi = vertex_bounds(obj)
    print("swat game", lo, hi)
    export(os.path.join(CHAR_OUT, "swat.fbx"))


def align_barrel(obj):
    from mathutils import Matrix
    lo, hi = vertex_bounds(obj)
    size = hi - lo
    axis = max(range(3), key=lambda i: size[i])
    if axis == 0:
        obj.data.transform(Matrix.Rotation(math.pi / 2.0, 4, "Z"))
    elif axis == 2:
        obj.data.transform(Matrix.Rotation(-math.pi / 2.0, 4, "X"))
    obj.data.update()
    # Denser half is the stock. Point the sparse end (muzzle) down -Y, which becomes Unity +Z.
    ys = [v.co.y for v in obj.data.vertices]
    mid = (min(ys) + max(ys)) * 0.5
    low = sum(1 for y in ys if y < mid)
    high = len(ys) - low
    if low < high:
        obj.data.transform(Matrix.Rotation(math.pi, 4, "Z"))
        obj.data.update()
    lo, hi = vertex_bounds(obj)
    center = (lo + hi) * 0.5
    for v in obj.data.vertices:
        v.co -= center
    obj.data.update()
    return vertex_bounds(obj)


def prepare_gun(slug, out_name):
    clear()
    bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, "props", slug, slug + "_1k.gltf"))
    obj = join_all()
    lo, hi = align_barrel(obj)
    print(out_name, "len", (hi - lo).y, "bounds", lo, hi)
    export(os.path.join(GUN_OUT, out_name + ".fbx"))


def prepare_furniture():
    sizes = {}
    for name, path in ITEMS:
        clear()
        bpy.ops.import_scene.gltf(filepath=path)
        from mathutils import Matrix
        obj = join_all()
        lo, hi = vertex_bounds(obj)
        size = hi - lo
        if size.y > size.x:
            obj.data.transform(Matrix.Rotation(math.pi / 2.0, 4, "Z"))
            obj.data.update()
            lo, hi = vertex_bounds(obj)
        mid_x = (lo.x + hi.x) * 0.5
        mid_y = (lo.y + hi.y) * 0.5
        for v in obj.data.vertices:
            v.co.x -= mid_x
            v.co.y -= mid_y
            v.co.z -= lo.z
        obj.data.update()
        lo, hi = vertex_bounds(obj)
        sizes[name] = (hi.x - lo.x, hi.z - lo.z, hi.y - lo.y)
        print("furn", name, "size xyzh", sizes[name])
        export(os.path.join(FURN_OUT, name + ".fbx"))
    return sizes


def write_layout(sizes):
    centers = [(-15.5, -15.5), (15.5, -15.5), (-15.5, 15.5), (15.5, 15.5)]
    offsets = [
        ("bed", -5.5, -5.5),
        ("cabinet", -5.5, 4.5),
        ("sofa", 4.0, -4.5),
        ("table", 0.0, 0.5),
        ("chair", 1.3, 1.6),
        ("chair", -1.3, 1.6),
    ]
    layout = os.path.join(MODELS, "furniture.txt")
    rows = []
    for cx, cz in centers:
        for name, dx, dz in offsets:
            rows.append((name, cx + dx, cz + dz))
    with open(layout, "w", encoding="utf-8") as f:
        f.write("# name x z\n")
        for name, x, z in rows:
            f.write("%s %.3f %.3f\n" % (name, x, z))
    txt = os.path.join(MODELS, "alley.txt")
    kept = []
    if os.path.exists(txt):
        for line in open(txt, encoding="utf-8"):
            if line.startswith("# furniture"):
                break
            kept.append(line if line.endswith("\n") else line + "\n")
    with open(txt, "w", encoding="utf-8") as f:
        f.writelines(kept)
        if kept and not kept[-1].endswith("\n"):
            f.write("\n")
        f.write("# furniture\n")
        for name, x, z in rows:
            w, h, d = sizes[name]
            # Slightly inside the mesh so the player stops at the visual edge, not past it.
            f.write("%.3f %.3f %.3f %.3f %.3f %.3f 0 3\n" % (x, h * 0.5, z, w * 0.46, h * 0.5, d * 0.46))
    print("furniture", len(rows), "solids appended")


prepare_character()
prepare_gun("bolt_action_rifle_7_62", "rifle")
prepare_gun("service_pistol", "pistol")
write_layout(prepare_furniture())
print("props ready")
