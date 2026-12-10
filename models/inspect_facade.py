import bpy
from mathutils import Vector

SRC = r"G:\2.battlefield3d\models\source\facade\modular_urban_apartments_facade_1k.gltf"
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=SRC)

def bounds(o):
    pts = [o.matrix_world @ Vector(c) for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return lo, hi

meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
print("COUNT", len(meshes))
for o in sorted(meshes, key=lambda x: x.name):
    lo, hi = bounds(o)
    size = hi - lo
    print("PART %s faces=%d loc=%s size=%.2f,%.2f,%.2f lo=%s" % (
        o.name, len(o.data.polygons),
        tuple(round(v, 2) for v in o.location),
        size.x, size.y, size.z,
        tuple(round(v, 2) for v in lo)))
