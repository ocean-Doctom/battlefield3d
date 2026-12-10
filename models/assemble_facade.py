# Assemble Poly Haven's CC0 modular apartment facade into the alley cross.
# Blender is Z-up: (simX, simZ, height). Unity loader turns that into (simX, height, -simZ).
import math
import os

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = r"G:\2.battlefield3d"
SRC = os.path.join(ROOT, r"models\source\facade\modular_urban_apartments_facade_1k.gltf")
OUT = os.path.join(ROOT, r"unity\Battlefield3D\Assets\Resources\Models")
PBR = os.path.join(ROOT, r"unity\Battlefield3D\Assets\Art\PBR")
BLEND = os.path.join(ROOT, "models", "alley.blend")

W = 3.0
N = 7
PI = math.pi
BLDG = 4
WALL = 1

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=SRC)
src = {o.name: o for o in bpy.context.scene.objects if o.type == "MESH"}

kit = bpy.data.collections.new("Kit")
bpy.context.scene.collection.children.link(kit)
for o in list(bpy.context.scene.collection.objects):
    bpy.context.scene.collection.objects.unlink(o)
    kit.objects.link(o)
    o.hide_set(True)
    o.hide_render = True

alley = bpy.data.collections.new("Alley")
bpy.context.scene.collection.children.link(alley)
placed = []
solids = []


def world_min(o):
    pts = [o.matrix_world @ Vector(c) for c in o.bound_box]
    return Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))


def aabb_of(o):
    pts = [o.matrix_world @ Vector(c) for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return lo, hi


def xform_aabb(name, M):
    o = src[name]
    Mw = M @ o.matrix_world
    pts = [Mw @ Vector(c) for c in o.bound_box]
    lo = Vector((min(p.x for p in pts), min(p.y for p in pts), min(p.z for p in pts)))
    hi = Vector((max(p.x for p in pts), max(p.y for p in pts), max(p.z for p in pts)))
    return lo, hi


def add_solid(lo, hi, kind):
    size = hi - lo
    if size.x < 0.04 or size.y < 0.04 or size.z < 0.04:
        return
    c = (lo + hi) * 0.5
    h = size * 0.5
    solids.append((c.x, c.z, c.y, h.x, h.z, h.y, kind))


def emit_wall(lo, hi, opening=None):
    lo = lo.copy()
    hi = hi.copy()
    if (hi.x - lo.x) <= (hi.y - lo.y) and (hi.x - lo.x) < 0.4:
        mid = (lo.x + hi.x) * 0.5
        lo.x, hi.x = mid - 0.12, mid + 0.12
    elif (hi.y - lo.y) < 0.4:
        mid = (lo.y + hi.y) * 0.5
        lo.y, hi.y = mid - 0.12, mid + 0.12
    if opening is None:
        add_solid(lo, hi, BLDG)
        return
    ox0, oy0, oz0, ox1, oy1, oz1 = opening
    along_x = (hi.x - lo.x) >= (hi.y - lo.y)
    if along_x:
        add_solid(Vector((lo.x, lo.y, lo.z)), Vector((ox0, hi.y, hi.z)), BLDG)
        add_solid(Vector((ox1, lo.y, lo.z)), Vector((hi.x, hi.y, hi.z)), BLDG)
        add_solid(Vector((ox0, lo.y, oz1)), Vector((ox1, hi.y, hi.z)), BLDG)
        if oz0 > lo.z + 0.08:
            add_solid(Vector((ox0, lo.y, lo.z)), Vector((ox1, hi.y, oz0)), BLDG)
    else:
        add_solid(Vector((lo.x, lo.y, lo.z)), Vector((hi.x, oy0, hi.z)), BLDG)
        add_solid(Vector((lo.x, oy1, lo.z)), Vector((hi.x, hi.y, hi.z)), BLDG)
        add_solid(Vector((lo.x, oy0, oz1)), Vector((hi.x, oy1, hi.z)), BLDG)
        if oz0 > lo.z + 0.08:
            add_solid(Vector((lo.x, oy0, lo.z)), Vector((hi.x, oy1, oz0)), BLDG)


def link_piece(name, M):
    o = src[name]
    dup = o.copy()
    dup.data = o.data
    alley.objects.link(dup)
    dup.matrix_world = M @ o.matrix_world
    placed.append(dup)
    return dup


def slot(wall_name, pieces, pos, rot, opening_name=None, lift=0.0):
    M = Matrix.Translation(Vector(pos) + Vector((0, 0, lift)))
    M = M @ Matrix.Rotation(rot, 4, "Z") @ Matrix.Translation(-world_min(src[wall_name]))
    for name in pieces:
        link_piece(name, M)
    lo, hi = xform_aabb(wall_name, M)
    opening = None
    if opening_name:
        dlo, dhi = xform_aabb(opening_name, M)
        opening = (dlo.x, dlo.y, dlo.z, dhi.x, dhi.y, dhi.z)
    if wall_name.startswith("wall_") or wall_name.startswith("cornice"):
        emit_wall(lo, hi, opening)


def run_x(x0, y, rot, street):
    specs = []
    for i in range(N):
        x = x0 + ((i + 1) * W if abs(rot - PI) < 0.01 else i * W)
        specs.append((Vector((x, y, 0.0)), rot, street, i))
    return specs


def run_y(x, y0, rot, street):
    specs = []
    neg = abs(rot + PI / 2) < 0.01
    for i in range(N):
        y = y0 + ((i + 1) * W if neg else i * W)
        specs.append((Vector((x, y, 0.0)), rot, street, i))
    return specs


specs = []
specs += run_x(-26, -26, 0, False)
specs += run_x(-26, -5, PI, True)
specs += run_y(-26, -26, -PI / 2, False)
specs += run_y(-5, -26, PI / 2, True)
specs += run_x(5, -26, 0, False)
specs += run_x(5, -5, PI, True)
specs += run_y(5, -26, -PI / 2, True)
specs += run_y(26, -26, PI / 2, False)
specs += run_x(-26, 5, 0, True)
specs += run_x(-26, 26, PI, False)
specs += run_y(-26, 5, -PI / 2, False)
specs += run_y(-5, 5, PI / 2, True)
specs += run_x(5, 5, 0, True)
specs += run_x(5, 26, PI, False)
specs += run_y(5, 5, -PI / 2, True)
specs += run_y(26, 5, PI / 2, False)

GROUND_DOOR = ["wall_door_centered_large_01"]
GROUND_WALL = ["wall_standard_standard_01"]
FLOOR_A = ["wall_window_centered_large_01", "window_centered_large_01"]
FLOOR_B = ["wall_window_centered_large_02", "window_centered_large_02"]

for pos, rot, street, i in specs:
    door = street and i in (1, 3, 5)
    if door:
        slot("wall_door_centered_large_01", GROUND_DOOR, pos, rot, "door_centered_large_01")
    else:
        slot("wall_standard_standard_01", GROUND_WALL, pos, rot)
    slot("wall_window_centered_large_01", FLOOR_A, pos, rot, lift=3.0)
    slot("wall_window_centered_large_02", FLOOR_B, pos, rot, lift=6.0)
    slot("cornice_standard_standard_01", ["cornice_standard_standard_01"], pos, rot, lift=9.0)

# Roofs close the four blocks. Bottoms sit above head height, so walking is unchanged.
for x0, x1, y0, y1 in ((-26, -5, -26, -5), (5, 26, -26, -5), (-26, -5, 5, 26), (5, 26, 5, 26)):
    add_solid(Vector((x0, y0, 9.05)), Vector((x1, y1, 9.4)), BLDG)

# Keep the player inside the lot.
add_solid(Vector((-31, -30, 0)), Vector((-30, 30, 3.2)), WALL)
add_solid(Vector((30, -30, 0)), Vector((31, 30, 3.2)), WALL)
add_solid(Vector((-30, -31, 0)), Vector((30, -30, 3.2)), WALL)
add_solid(Vector((-30, 30, 0)), Vector((30, 31, 3.2)), WALL)


def imaged(mat):
    diff = nor = pack = None
    arm = False
    glass = "glass" in mat.name.lower()
    nt = mat.node_tree
    if nt:
        for n in nt.nodes:
            if n.type != "TEX_IMAGE" or not n.image:
                continue
            fp = bpy.path.abspath(n.image.filepath).replace("\\", "/")
            key = (n.image.name or "").lower()
            if "nor" in key:
                nor = fp
            elif "arm" in key:
                pack = fp
                arm = True
            elif "rough" in key:
                pack = fp
                arm = False
            elif "diff" in key or "albedo" in key or "base" in key:
                diff = fp
            elif diff is None:
                diff = fp
        bsdf = next((n for n in nt.nodes if n.type == "BSDF_PRINCIPLED"), None)
        if bsdf:
            for socket_name in ("Transmission Weight", "Transmission"):
                sock = bsdf.inputs.get(socket_name)
                if sock and getattr(sock, "default_value", 0) > 0.2:
                    glass = True
    return diff, nor, pack, arm, glass


def make_ground_mat(name, slug):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    for suffix, socket, noncolor in (
        ("_diff.jpg", "Base Color", False),
        ("_nor.jpg", "Normal", True),
        ("_rough.jpg", "Roughness", True),
    ):
        img = bpy.data.images.load(os.path.join(PBR, slug + suffix))
        try:
            img.colorspace_settings.name = "Non-Color" if noncolor else "sRGB"
        except Exception:
            pass
        node = nt.nodes.new("ShaderNodeTexImage")
        node.image = img
        if socket == "Normal":
            nmap = nt.nodes.new("ShaderNodeNormalMap")
            nt.links.new(node.outputs["Color"], nmap.inputs["Color"])
            nt.links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])
        else:
            nt.links.new(node.outputs["Color"], bsdf.inputs[socket])
    return mat


asphalt = make_ground_mat("Asphalt", "asphalt")
concrete = make_ground_mat("Concrete", "concrete")


def add_plane(x0, y0, x1, y1, z, mat, uv_scale):
    mesh = bpy.data.meshes.new("ground")
    bm = bmesh.new()
    verts = [
        bm.verts.new((x0, y0, z)),
        bm.verts.new((x1, y0, z)),
        bm.verts.new((x1, y1, z)),
        bm.verts.new((x0, y1, z)),
    ]
    bm.verts.ensure_lookup_table()
    face = bm.faces.new(verts)
    uv = bm.loops.layers.uv.new("UVMap")
    for loop in face.loops:
        loop[uv].uv = (loop.vert.co.x * uv_scale, loop.vert.co.y * uv_scale)
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(mat)
    ob = bpy.data.objects.new(mat.name + "_ground", mesh)
    alley.objects.link(ob)
    placed.append(ob)


add_plane(-34, -34, 34, 34, 0.0, concrete, 0.35)
add_plane(-3.6, -34, 3.6, 34, 0.03, asphalt, 0.15)
add_plane(-34, -3.6, 34, 3.6, 0.03, asphalt, 0.15)

# Sample one street wall so a bad rotation shows up in the log.
sample = [o for o in placed if o.name.startswith("wall_door")]
if sample:
    lo, hi = aabb_of(sample[0])
    print("sample door wall", tuple(round(v, 2) for v in lo), tuple(round(v, 2) for v in hi))

obj_path = os.path.join(OUT, "alley.obj")
mtl_path = os.path.join(OUT, "alley.mtl")
used = {}
lines_v = []
lines_vt = []
lines_f = []
vi = 0
ti = 0
for ob in placed:
    me = ob.data
    mw = ob.matrix_world
    uv_layer = me.uv_layers.active
    mat_of = []
    for poly in me.polygons:
        name = "Concrete"
        if me.materials and poly.material_index < len(me.materials) and me.materials[poly.material_index]:
            name = me.materials[poly.material_index].name
        if name not in used and me.materials and poly.material_index < len(me.materials):
            used[name] = me.materials[poly.material_index]
        ids = []
        tids = []
        for li in poly.loop_indices:
            co = mw @ me.vertices[me.loops[li].vertex_index].co
            lines_v.append("v %.5f %.5f %.5f" % (co.x, co.y, co.z))
            vi += 1
            ids.append(vi)
            if uv_layer:
                uv = uv_layer.data[li].uv
                lines_vt.append("vt %.5f %.5f" % (uv.x, uv.y))
            else:
                lines_vt.append("vt %.5f %.5f" % (co.x * 0.5, co.y * 0.5))
            ti += 1
            tids.append(ti)
        if len(ids) >= 3:
            lines_f.append((name, ids, tids))

with open(mtl_path, "w", encoding="utf-8") as f:
    f.write("# CC0 facade textures from Poly Haven\n")
    for name, mat in used.items():
        if mat is None:
            continue
        diff, nor, pack, arm, glass = imaged(mat)
        f.write("newmtl %s\n" % name.replace(" ", "_"))
        if diff:
            f.write("map_Kd %s\n" % diff)
        if nor:
            f.write("map_Bump %s\n" % nor)
        if pack:
            f.write("map_Pr %s\n" % pack)
        f.write("armpack %d\n" % (1 if arm else 0))
        f.write("gameglass %d\n" % (1 if glass else 0))
        print("mtl", name, "glass" if glass else "opaque", os.path.basename(diff or ""))

with open(obj_path, "w", encoding="utf-8") as f:
    f.write("mtllib alley.mtl\n")
    f.write("\n".join(lines_v))
    f.write("\n")
    f.write("\n".join(lines_vt))
    f.write("\n")
    current = None
    for name, ids, tids in lines_f:
        safe = name.replace(" ", "_")
        if safe != current:
            f.write("usemtl %s\n" % safe)
            current = safe
        # Unity's loader flips winding because its axis conversion mirrors the mesh.
        f.write("f " + " ".join("%d/%d" % (ids[k], tids[k]) for k in range(len(ids))) + "\n")

txt_path = os.path.join(OUT, "alley.txt")
with open(txt_path, "w", encoding="utf-8") as f:
    f.write("# cx cy cz hx hy hz yaw kind\n")
    for s in solids:
        f.write("%.4f %.4f %.4f %.4f %.4f %.4f 0 %d\n" % s)

bpy.ops.wm.save_as_mainfile(filepath=BLEND)
print("placed", len(placed), "solids", len(solids), "tris", len(lines_f), "obj_mb", round(os.path.getsize(obj_path) / 1048576, 1))
