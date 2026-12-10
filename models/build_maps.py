# Build the three life-sized maps in Blender and write Unity OBJ + collision text.
# Coordinates: sim X, Y up, Z. Blender mesh is Z-up: (simX, simZ, simY).
import math
import os
import random

import bmesh
import bpy
from mathutils import Matrix, Vector

ROOT = r"G:\2.battlefield3d"
OUT = os.path.join(ROOT, r"unity\Battlefield3D\Assets\Resources\Models")
BLEND_DIR = os.path.join(ROOT, "models")

FENCE, WALL, COVER, PROP, BLDG, SAND, METAL = range(7)
PLASTER, BRICK, WOOD, GLASS, ASPHALT, METAL_M, LEAF, TILE, CONCRETE, DARK, TRUNK = range(11)
MAT_NAMES = [
    "Plaster", "Brick", "Wood", "Glass", "Asphalt", "Metal",
    "Leaf", "Tile", "Concrete", "Dark", "Trunk",
]
MAT_KD = [
    (0.72, 0.66, 0.56), (0.55, 0.32, 0.24), (0.45, 0.30, 0.16), (0.55, 0.70, 0.78),
    (0.22, 0.22, 0.23), (0.35, 0.36, 0.38), (0.22, 0.38, 0.16), (0.62, 0.28, 0.18),
    (0.55, 0.54, 0.50), (0.08, 0.08, 0.09), (0.28, 0.18, 0.10),
]


class MapBuild:
    def __init__(self, name):
        self.name = name
        self.solids = []
        self.trees = []
        self.bm = bmesh.new()
        self.uv = self.bm.loops.layers.uv.new("UVMap")

    def solid(self, cx, cy, cz, hx, hy, hz, kind, yaw=0.0):
        if hx < 0.02 or hy < 0.02 or hz < 0.02:
            return
        self.solids.append((cx, cy, cz, hx, hy, hz, yaw, kind))

    def box(self, x0, y0, z0, x1, y1, z1, mi):
        if x1 < x0:
            x0, x1 = x1, x0
        if y1 < y0:
            y0, y1 = y1, y0
        if z1 < z0:
            z0, z1 = z1, z0
        if x1 - x0 < 0.02 or y1 - y0 < 0.02 or z1 - z0 < 0.02:
            return
        def V(x, y, z):
            return self.bm.verts.new((x, z, y))
        v = [
            V(x0, y0, z0), V(x1, y0, z0), V(x1, y0, z1), V(x0, y0, z1),
            V(x0, y1, z0), V(x1, y1, z0), V(x1, y1, z1), V(x0, y1, z1),
        ]
        quads = [
            (0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4),
            (2, 3, 7, 6), (0, 4, 7, 3), (1, 2, 6, 5),
        ]
        self.bm.verts.index_update()
        for q in quads:
            try:
                f = self.bm.faces.new([v[i] for i in q])
            except ValueError:
                continue
            f.material_index = mi
            f.smooth = False
            n = f.normal
            for loop in f.loops:
                sx, sz, sy = loop.vert.co
                if abs(n.z) > 0.6:
                    loop[self.uv].uv = (sx * 0.5, sz * 0.5)
                elif abs(n.x) > 0.6:
                    loop[self.uv].uv = (sz * 0.5, sy * 0.5)
                else:
                    loop[self.uv].uv = (sx * 0.5, sy * 0.5)

    def append_bmesh(self, tmp, mi, matrix):
        bmesh.ops.transform(tmp, matrix=matrix, verts=tmp.verts)
        vmap = {}
        for v in tmp.verts:
            vmap[v] = self.bm.verts.new(v.co)
        for f in tmp.faces:
            try:
                nf = self.bm.faces.new([vmap[v] for v in f.verts])
            except ValueError:
                continue
            nf.material_index = mi
            nf.smooth = True
            for loop in nf.loops:
                sx, sz, sy = loop.vert.co
                loop[self.uv].uv = (sx * 0.15, sy * 0.15)
        tmp.free()

    def sphere(self, x, y, z, r, mi, u=12, v=8):
        tmp = bmesh.new()
        bmesh.ops.create_uvsphere(tmp, u_segments=u, v_segments=v, radius=r)
        self.append_bmesh(tmp, mi, Matrix.Translation(Vector((x, z, y))))

    def cone(self, x, y, z, r1, r2, depth, mi, seg=12):
        tmp = bmesh.new()
        bmesh.ops.create_cone(tmp, cap_ends=True, segments=seg, radius1=r1, radius2=r2, depth=depth)
        self.append_bmesh(tmp, mi, Matrix.Translation(Vector((x, z, y))))

    def facade_x(self, z, x0, x1, height, thick, outward, door_idx, floors, wall_mi):
        if x1 < x0:
            x0, x1 = x1, x0
        length = x1 - x0
        n = max(1, int(round(length / 3.35)))
        step = length / n
        doors = set(door_idx)
        for i in range(n):
            a = x0 + i * step
            b = a + step
            self.bay(z, a, b, height, thick, outward, i in doors, floors, wall_mi, axis="x")

    def facade_z(self, x, z0, z1, height, thick, outward, door_idx, floors, wall_mi):
        if z1 < z0:
            z0, z1 = z1, z0
        length = z1 - z0
        n = max(1, int(round(length / 3.35)))
        step = length / n
        doors = set(door_idx)
        for i in range(n):
            a = z0 + i * step
            b = a + step
            self.bay(x, a, b, height, thick, outward, i in doors, floors, wall_mi, axis="z")

    def bay(self, fixed, a, b, height, thick, outward, is_door, floors, wall_mi, axis):
        span = b - a
        opening = 1.55 if is_door else min(1.25, span - 0.55)
        opening = min(opening, span - 0.45)
        if opening < 0.4:
            self.slab(axis, fixed, a, 0.0, b, height, thick, wall_mi, WALL)
            return
        mid = (a + b) * 0.5
        g0, g1 = mid - opening * 0.5, mid + opening * 0.5
        self.slab(axis, fixed, a, 0.0, g0, height, thick, wall_mi, WALL)
        self.slab(axis, fixed, g1, 0.0, b, height, thick, wall_mi, WALL)
        if is_door:
            self.slab(axis, fixed, g0, 2.45, g1, height, thick, wall_mi, WALL)
            self.frame(axis, fixed, g0, 0.0, g1, 2.45, thick, outward, WOOD)
            self.awning(axis, fixed, g0, g1, thick, outward)
            self.open_door(axis, fixed, g0, thick, outward)
        else:
            fh = height / float(floors)
            for fl in range(floors):
                base = fl * fh
                sill = base + (0.95 if fl == 0 else 0.55)
                head = base + min(fh - 0.28, sill + 1.35)
                if head - sill < 0.45:
                    self.slab(axis, fixed, g0, base, g1, base + fh, thick, wall_mi, WALL)
                    continue
                self.slab(axis, fixed, g0, base, g1, sill, thick, wall_mi, WALL)
                self.slab(axis, fixed, g0, head, g1, base + fh, thick, wall_mi, WALL)
                self.frame(axis, fixed, g0, sill, g1, head, thick, outward, WOOD)
                self.glass(axis, fixed, g0, sill, g1, head, thick, outward)

    def slab(self, axis, fixed, a, y0, b, y1, thick, mi, kind):
        h2 = thick * 0.5
        if axis == "x":
            self.box(a, y0, fixed - h2, b, y1, fixed + h2, mi)
            self.solid((a + b) * 0.5, (y0 + y1) * 0.5, fixed, (b - a) * 0.5, (y1 - y0) * 0.5, h2, kind)
        else:
            self.box(fixed - h2, y0, a, fixed + h2, y1, b, mi)
            self.solid(fixed, (y0 + y1) * 0.5, (a + b) * 0.5, h2, (y1 - y0) * 0.5, (b - a) * 0.5, kind)

    def frame(self, axis, fixed, a, y0, b, y1, thick, outward, mi):
        t = 0.07
        face = fixed + outward * (thick * 0.5 + 0.01)
        if axis == "x":
            self.box(a, y0, face - 0.02, a + t, y1, face + 0.04, mi)
            self.box(b - t, y0, face - 0.02, b, y1, face + 0.04, mi)
            self.box(a, y1 - t, face - 0.02, b, y1, face + 0.04, mi)
            if y0 > 0.2:
                self.box(a, y0, face - 0.02, b, y0 + t, face + 0.04, mi)
                self.box(a - 0.04, y0 - 0.05, face - 0.02, b + 0.04, y0 + 0.02, face + 0.12, CONCRETE)
        else:
            self.box(face - 0.02, y0, a, face + 0.04, y1, a + t, mi)
            self.box(face - 0.02, y0, b - t, face + 0.04, y1, b, mi)
            self.box(face - 0.02, y1 - t, a, face + 0.04, y1, b, mi)
            if y0 > 0.2:
                self.box(face - 0.02, y0, a, face + 0.04, y0 + t, b, mi)
                self.box(face - 0.02, y0 - 0.05, a - 0.04, face + 0.12, y0 + 0.02, b + 0.04, CONCRETE)

    def glass(self, axis, fixed, a, y0, b, y1, thick, outward):
        face = fixed + outward * (thick * 0.5 - 0.03)
        back = fixed - outward * (thick * 0.5 - 0.05)
        if axis == "x":
            self.box(a + 0.08, y0 + 0.06, face - 0.01, b - 0.08, y1 - 0.06, face + 0.012, GLASS)
            self.box(a + 0.05, y0 + 0.02, back - 0.02, b - 0.05, y1 - 0.02, back + 0.02, DARK)
            mid = (a + b) * 0.5
            band = (y0 + y1) * 0.5
            self.box(mid - 0.03, y0 + 0.08, face - 0.015, mid + 0.03, y1 - 0.06, face + 0.03, WOOD)
            self.box(a + 0.1, band - 0.03, face - 0.015, b - 0.1, band + 0.03, face + 0.03, WOOD)
        else:
            self.box(face - 0.01, y0 + 0.06, a + 0.08, face + 0.012, y1 - 0.06, b - 0.08, GLASS)
            self.box(back - 0.02, y0 + 0.02, a + 0.05, back + 0.02, y1 - 0.02, b - 0.05, DARK)
            mid = (a + b) * 0.5
            band = (y0 + y1) * 0.5
            self.box(face - 0.015, y0 + 0.08, mid - 0.03, face + 0.03, y1 - 0.06, mid + 0.03, WOOD)
            self.box(face - 0.015, band - 0.03, a + 0.1, face + 0.03, band + 0.03, b - 0.1, WOOD)

    def awning(self, axis, fixed, a, b, thick, outward):
        y0, y1 = 2.35, 2.48
        reach = 0.85
        if axis == "x":
            z0 = fixed + outward * thick * 0.5
            z1 = z0 + outward * reach
            self.box(a, y0, min(z0, z1), b, y1, max(z0, z1), TILE)
        else:
            x0 = fixed + outward * thick * 0.5
            x1 = x0 + outward * reach
            self.box(min(x0, x1), y0, a, max(x0, x1), y1, b, TILE)

    def open_door(self, axis, fixed, hinge, thick, outward):
        face = fixed + outward * (thick * 0.5)
        if axis == "x":
            z1 = face + outward * 0.78
            self.box(hinge - 0.03, 0.02, min(face, z1), hinge + 0.05, 2.25, max(face, z1), WOOD)
            self.box(hinge - 0.01, 1.0, face + outward * 0.55, hinge + 0.035, 1.12, face + outward * 0.72, METAL_M)
        else:
            x1 = face + outward * 0.78
            self.box(min(face, x1), 0.02, hinge - 0.03, max(face, x1), 2.25, hinge + 0.05, WOOD)
            self.box(face + outward * 0.55, 1.0, hinge - 0.01, face + outward * 0.72, 1.12, hinge + 0.035, METAL_M)

    def balcony_x(self, z, x0, x1, y, outward):
        outer = z + outward * 0.9
        self.box(x0, y, min(z, outer), x1, y + 0.08, max(z, outer), CONCRETE)
        self.box(x0, y + 0.42, outer - 0.04, x1, y + 0.5, outer + 0.04, DARK)
        self.box(x0, y + 0.08, outer - 0.04, x0 + 0.05, y + 0.5, outer + 0.04, DARK)
        self.box(x1 - 0.05, y + 0.08, outer - 0.04, x1, y + 0.5, outer + 0.04, DARK)

    def balcony_z(self, x, z0, z1, y, outward):
        outer = x + outward * 0.9
        self.box(min(x, outer), y, z0, max(x, outer), y + 0.08, z1, CONCRETE)
        self.box(outer - 0.04, y + 0.42, z0, outer + 0.04, y + 0.5, z1, DARK)
        self.box(outer - 0.04, y + 0.08, z0, outer + 0.04, y + 0.5, z0 + 0.05, DARK)
        self.box(outer - 0.04, y + 0.08, z1 - 0.05, outer + 0.04, y + 0.5, z1, DARK)

    def building(self, x0, z0, x1, z1, height, floors, faces):
        """faces: dict n/s/e/w -> (material, door_indices or None). None means windows only, auto one door if 'door'."""
        thick = 0.4
        spec = {
            "n": (z1, "x", +1),
            "s": (z0, "x", -1),
            "e": (x1, "z", +1),
            "w": (x0, "z", -1),
        }
        for key, (fixed, axis, outward) in spec.items():
            mat, doors = faces[key]
            if axis == "x":
                length = abs(x1 - x0)
                n = max(1, int(round(length / 3.35)))
                if doors == "auto":
                    doors = auto_doors(n)
                elif doors is None:
                    doors = []
                self.facade_x(fixed, x0, x1, height, thick, outward, doors, floors, mat)
            else:
                length = abs(z1 - z0)
                n = max(1, int(round(length / 3.35)))
                if doors == "auto":
                    doors = auto_doors(n)
                elif doors is None:
                    doors = []
                self.facade_z(fixed, z0, z1, height, thick, outward, doors, floors, mat)
        self.box(x0 + 0.45, 0.02, z0 + 0.45, x1 - 0.45, 0.07, z1 - 0.45, WOOD)
        self.box(x0 - 0.45, height, z0 - 0.45, x1 + 0.45, height + 0.28, z1 + 0.45, TILE)
        self.solid((x0 + x1) * 0.5, height + 0.14, (z0 + z1) * 0.5,
                   abs(x1 - x0) * 0.5 + 0.45, 0.14, abs(z1 - z0) * 0.5 + 0.45, BLDG)
        # parapet
        self.box(x0 - 0.45, height + 0.28, z0 - 0.45, x1 + 0.45, height + 0.7, z0 - 0.22, CONCRETE)
        self.box(x0 - 0.45, height + 0.28, z1 + 0.22, x1 + 0.45, height + 0.7, z1 + 0.45, CONCRETE)

    def branch(self, x, y, z, dx, dy, dz, r0, r1, mi, seg=10):
        length = math.sqrt(dx * dx + dy * dy + dz * dz)
        if length < 0.05 or r0 < 0.01:
            return x + dx, y + dy, z + dz
        tmp = bmesh.new()
        bmesh.ops.create_cone(tmp, cap_ends=True, segments=seg, radius1=r1, radius2=r0, depth=length)
        for v in tmp.verts:
            radial = math.sqrt(v.co.x * v.co.x + v.co.y * v.co.y)
            if radial > 0.004:
                wobble = 1.0 + 0.08 * math.sin(v.co.z * 18.0 + v.co.x * 30.0)
                v.co.x *= wobble
                v.co.y *= wobble
        direction = Vector((dx, dz, dy))
        direction.normalize()
        quat = Vector((0.0, 0.0, 1.0)).rotation_difference(direction)
        mat = quat.to_matrix().to_4x4()
        mat.translation = Vector((x + dx * 0.5, z + dz * 0.5, y + dy * 0.5))
        self.append_bmesh(tmp, mi, mat)
        return x + dx, y + dy, z + dz

    def leaf_clump(self, x, y, z, scale, rng):
        self.sphere(x, y, z, 0.42 * scale, LEAF, 8, 6)
        self.sphere(x + rng.uniform(-0.22, 0.22) * scale, y + 0.16 * scale,
                    z + rng.uniform(-0.18, 0.18) * scale, 0.28 * scale, LEAF, 6, 5)
        self.sphere(x + rng.uniform(-0.16, 0.16) * scale, y - 0.08 * scale,
                    z + rng.uniform(-0.16, 0.16) * scale, 0.22 * scale, DARK, 6, 4)

    def tree(self, x, z, scale=1.0, seed=0):
        self.trees.append((x, z, scale, seed))
        self.solid(x, 1.5 * scale, z, 0.28 * scale, 1.5 * scale, 0.28 * scale, PROP)

    def lamp(self, x, z):
        self.cone(x, 2.3, z, 0.07, 0.09, 4.6, DARK, 8)
        self.solid(x, 2.3, z, 0.12, 2.3, 0.12, PROP)
        self.box(x - 0.35, 4.45, z - 0.12, x + 0.05, 4.62, z + 0.12, DARK)
        self.box(x - 0.28, 4.28, z - 0.08, x - 0.02, 4.46, z + 0.08, GLASS)

    def car(self, x, z, yaw_deg=0.0):
        # Collision is an axis-aligned box. Keep yaw 0 and stretch along Z, or along X if yaw 90.
        along_x = abs(abs(yaw_deg) - 90.0) < 1.0
        if along_x:
            self.box(x - 2.15, 0.35, z - 0.85, x + 2.15, 0.85, z + 0.85, METAL_M)
            self.box(x - 1.1, 0.85, z - 0.75, x + 0.7, 1.45, z + 0.75, DARK)
            self.solid(x, 0.72, z, 2.15, 0.72, 0.9, METAL)
            for wx, wz in ((-1.4, -0.9), (-1.4, 0.9), (1.4, -0.9), (1.4, 0.9)):
                self.sphere(x + wx, 0.32, z + wz, 0.32, DARK, 8, 6)
        else:
            self.box(x - 0.85, 0.35, z - 2.15, x + 0.85, 0.85, z + 2.15, METAL_M)
            self.box(x - 0.75, 0.85, z - 0.7, x + 0.75, 1.45, z + 1.1, DARK)
            self.solid(x, 0.72, z, 0.9, 0.72, 2.15, METAL)
            for wx, wz in ((-0.9, -1.4), (0.9, -1.4), (-0.9, 1.4), (0.9, 1.4)):
                self.sphere(x + wx, 0.32, z + wz, 0.32, DARK, 8, 6)

    def jar(self, x, z):
        self.cone(x, 0.28, z, 0.22, 0.34, 0.56, TILE, 10)
        self.solid(x, 0.3, z, 0.36, 0.3, 0.36, SAND)

    def ground(self, reach, road):
        self.box(-reach, -0.25, -reach, reach, 0.0, reach, CONCRETE)
        w = road
        self.box(-w, 0.0, -reach, w, 0.035, reach, ASPHALT)
        self.box(-reach, 0.0, -w, reach, 0.035, w, ASPHALT)
        sw = w + 1.6
        self.box(-sw, 0.01, -reach, -w, 0.04, reach, CONCRETE)
        self.box(w, 0.01, -reach, sw, 0.04, reach, CONCRETE)
        self.box(-reach, 0.01, -sw, reach, 0.04, -w, CONCRETE)
        self.box(-reach, 0.01, w, reach, 0.04, sw, CONCRETE)

    def save(self):
        os.makedirs(OUT, exist_ok=True)
        os.makedirs(BLEND_DIR, exist_ok=True)
        me = bpy.data.meshes.new(self.name)
        self.bm.normal_update()
        self.bm.to_mesh(me)
        self.bm.free()
        ob = bpy.data.objects.new(self.name, me)
        bpy.context.collection.objects.link(ob)
        for i, name in enumerate(MAT_NAMES):
            mat = bpy.data.materials.new(name)
            mat.diffuse_color = (*MAT_KD[i], 1.0)
            ob.data.materials.append(mat)
        blend = os.path.join(BLEND_DIR, self.name + ".blend")
        bpy.ops.wm.save_as_mainfile(filepath=blend)
        obj = os.path.join(OUT, self.name + ".obj")
        write_obj(me, obj, self.name)
        txt = os.path.join(OUT, self.name + ".txt")
        with open(txt, "w", encoding="utf-8") as f:
            f.write("# cx cy cz hx hy hz yaw kind\n")
            for s in self.solids:
                f.write("%.4f %.4f %.4f %.4f %.4f %.4f %.4f %d\n" % s)
        tree_path = os.path.join(OUT, self.name + "_trees.txt")
        with open(tree_path, "w", encoding="utf-8") as f:
            f.write("# x z scale seed\n")
            for t in self.trees:
                f.write("%.4f %.4f %.4f %d\n" % t)
        print("wrote", obj, "solids", len(self.solids), "verts", len(me.vertices), "trees", len(self.trees))


def auto_doors(n):
    if n <= 1:
        return [0]
    if n < 5:
        return [n // 2]
    return [n // 3, (2 * n) // 3]


def write_obj(me, path, name):
    mtl = path[:-4] + ".mtl"
    with open(mtl, "w", encoding="utf-8") as f:
        for i, mat_name in enumerate(MAT_NAMES):
            kd = MAT_KD[i]
            f.write("newmtl %s\nKd %.3f %.3f %.3f\n" % (mat_name, kd[0], kd[1], kd[2]))
            if mat_name == "Glass":
                f.write("d 0.35\n")
            f.write("\n")
    with open(path, "w", encoding="utf-8") as f:
        f.write("mtllib %s.mtl\n" % name)
        for v in me.vertices:
            x, y, z = v.co  # blender (simX, simZ, simY)
            f.write("v %.5f %.5f %.5f\n" % (x, y, z))
        uv_data = me.uv_layers.active.data if me.uv_layers.active else None
        current = -1
        vt = 1
        for poly in me.polygons:
            if poly.material_index != current:
                current = poly.material_index
                f.write("usemtl %s\n" % MAT_NAMES[current])
            parts = []
            for li, vi in zip(poly.loop_indices, poly.vertices):
                if uv_data:
                    uv = uv_data[li].uv
                    f.write("vt %.5f %.5f\n" % (uv.x, uv.y))
                    parts.append("%d/%d" % (vi + 1, vt))
                    vt += 1
                else:
                    parts.append(str(vi + 1))
            f.write("f " + " ".join(parts) + "\n")


def fresh():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def faces_street(front):
    """front is a string of n,s,e,w that get shop doors."""
    out = {}
    for k, mat in (("n", PLASTER), ("s", BRICK), ("e", PLASTER), ("w", BRICK)):
        out[k] = (mat, "auto" if k in front else None)
    return out


def build_alley():
    fresh()
    m = MapBuild("alley")
    m.ground(42, 3.15)
    # four blocks around the crossing. Street is the open band |x|<4.3 or |z|<4.3
    m.building(-27, -27, -4.4, -4.4, 6.5, 2, faces_street("ne"))
    m.building(4.4, -27, 27, -4.4, 7.8, 2, faces_street("nw"))
    m.building(-27, 4.4, -4.4, 27, 5.4, 2, faces_street("se"))
    m.building(4.4, 4.4, 27, 27, 6.9, 2, faces_street("sw"))
    # perimeter of the block
    m.slab_perimeter(30.0, 3.1)
    for x, z in ((3.35, 11), (-3.35, 11), (3.35, -11), (-3.35, -11), (11, 3.35), (-11, 3.35), (11, -3.35), (-11, -3.35)):
        m.lamp(x, z)
    m.car(2.35, 16.5, 0)
    m.car(-2.35, -16.5, 0)
    # street trees sit on the sidewalk, clear of the crossing and the parked cars
    n = 1
    for z in (-26, -20, -8, 8, 20, 26):
        m.tree(-3.7, z, 0.95 + (n % 3) * 0.06, n)
        m.tree(3.7, z, 0.9 + (n % 2) * 0.08, n + 3)
        n += 1
    for x in (-24, -16, 16, 24):
        m.tree(x, -3.7, 0.92, n)
        m.tree(x, 3.7, 1.0, n + 5)
        n += 1
    # second-floor balconies on the street faces
    for x0 in (-22, -14, -8):
        m.balcony_x(-4.15, x0, x0 + 2.1, 3.25, +1)
        m.balcony_x(4.15, x0, x0 + 2.1, 3.35, -1)
    for x0 in (6, 14, 20):
        m.balcony_x(-4.15, x0, x0 + 2.1, 3.55, +1)
        m.balcony_x(4.15, x0, x0 + 2.1, 3.15, -1)
    for z0 in (-22, -14, -8):
        m.balcony_z(-4.15, z0, z0 + 2.1, 3.25, +1)
        m.balcony_z(4.15, z0, z0 + 2.1, 3.4, -1)
    for z0 in (6, 14, 20):
        m.balcony_z(-4.15, z0, z0 + 2.1, 3.2, +1)
        m.balcony_z(4.15, z0, z0 + 2.1, 3.45, -1)
    # downpipes at the four inner corners
    for px, pz in ((-4.7, -4.7), (4.7, -4.7), (-4.7, 4.7), (4.7, 4.7)):
        m.box(px - 0.06, 0.2, pz - 0.06, px + 0.06, 6.2, pz + 0.06, DARK)
    # lane dashes
    for t in range(-24, 28, 4):
        m.box(-0.08, 0.04, t, 0.08, 0.055, t + 1.4, CONCRETE)
        m.box(t, 0.04, -0.08, t + 1.4, 0.055, 0.08, CONCRETE)
    m.save()


def build_block():
    fresh()
    m = MapBuild("block")
    m.ground(110, 7.2)
    m.building(-46, -42, -14, -14, 9.4, 3, faces_street("ne"))
    m.building(14, -40, 44, -14, 7.6, 2, faces_street("nw"))
    m.building(-44, 14, -14, 42, 8.2, 3, faces_street("se"))
    m.building(14, 14, 48, 36, 9.6, 3, faces_street("sw"))
    m.building(-40, 52, -16, 70, 6.4, 2, faces_street("s"))
    m.building(18, 50, 40, 68, 7.2, 2, faces_street("s"))
    for z in (-54, -32, 28, 46, 64):
        m.tree(11.2, z, 1.15)
        m.tree(-11.2, z, 1.05)
        m.lamp(9.2, z + 6)
        m.lamp(-9.2, z - 6)
    for x in (-50, -28, 24, 42):
        m.tree(x, 11.2, 1.1)
        m.tree(x, -11.2, 1.0)
    m.car(5.6, -24, 0)
    m.car(5.6, -32, 0)
    m.car(-5.6, 22, 0)
    m.car(-24, 5.8, 90)
    m.car(30, -5.8, 90)
    m.save()


def build_yard():
    fresh()
    m = MapBuild("yard")
    m.box(-28, -0.22, -28, 28, 0.0, 28, CONCRETE)
    m.box(-16, 0.0, -9, 16, 0.03, 15, ASPHALT)
    # main house and two wings, doors face the yard (north / inward)
    m.building(-7.2, -20.6, 7.2, -11.0, 5.2, 1, {
        "n": (PLASTER, "auto"), "s": (BRICK, None), "e": (PLASTER, None), "w": (PLASTER, None),
    })
    m.building(-18.5, -20.6, -8.4, -12.4, 4.3, 1, {
        "n": (PLASTER, "auto"), "s": (BRICK, None), "e": (PLASTER, None), "w": (BRICK, None),
    })
    m.building(8.4, -20.6, 18.5, -12.4, 4.3, 1, {
        "n": (PLASTER, "auto"), "s": (BRICK, None), "e": (BRICK, None), "w": (PLASTER, None),
    })
    # courtyard walls and a north gate. Gate gap is the missing middle of the north wall.
    m.wall_x(17.2, -18.2, -2.0, 2.35, FENCE)
    m.wall_x(17.2, 2.0, 18.2, 2.35, FENCE)
    m.wall_z(-18.2, -10.6, 17.2, 2.35, FENCE)
    m.wall_z(18.2, -10.6, 17.2, 2.35, FENCE)
    # outer rim so the match stays on the lot
    m.wall_x(-22.0, -22.0, 22.0, 2.5, FENCE)
    m.wall_x(22.0, -22.0, 22.0, 2.5, FENCE)
    m.wall_z(-22.0, -22.0, 22.0, 2.5, FENCE)
    m.wall_z(22.0, -22.0, 16.5, 2.5, FENCE)
    m.wall_z(22.0, 16.5, 22.0, 2.5, FENCE)  # wait this is wrong axis. outer north is wall_x
    # fix: north outer wall with the same gate, already have inner gate. Outer north:
    # I accidentally added a z-wall. Rebuild outer north properly below if needed.
    m.tree(-8.5, 2.5, 0.95)
    m.tree(8.2, 4.0, 0.8)
    m.jar(-12.5, -8.5)
    m.jar(12.4, -8.2)
    m.jar(-6.5, 12.5)
    m.jar(6.8, 12.2)
    # low brick seats
    m.box(-14.5, 0.0, 8.5, -11.2, 0.55, 10.2, BRICK)
    m.solid(-12.85, 0.28, 9.35, 1.65, 0.28, 0.85, COVER)
    m.box(11.0, 0.0, 8.2, 14.4, 0.55, 9.8, BRICK)
    m.solid(12.7, 0.28, 9.0, 1.7, 0.28, 0.8, COVER)
    m.lamp(-2.4, 15.4)
    m.lamp(2.4, 15.4)
    m.save()


def patch_yard_outer():
    """Outer north wall is added in build_yard via wall_x after this helper exists."""
    pass


# wall helpers attached after class so build_yard can call them
def wall_x(self, z, x0, x1, h, kind):
    self.box(x0, 0, z - 0.18, x1, h, z + 0.18, BRICK if kind == FENCE else PLASTER)
    self.solid((x0 + x1) * 0.5, h * 0.5, z, abs(x1 - x0) * 0.5, h * 0.5, 0.18, kind)


def wall_z(self, x, z0, z1, h, kind):
    self.box(x - 0.18, 0, z0, x + 0.18, h, z1, BRICK if kind == FENCE else PLASTER)
    self.solid(x, h * 0.5, (z0 + z1) * 0.5, 0.18, h * 0.5, abs(z1 - z0) * 0.5, kind)


def slab_perimeter(self, B, h):
    t = 0.35
    self.box(-B - t, 0, -B - t, B + t, h, -B + t, BRICK)
    self.box(-B - t, 0, B - t, B + t, h, B + t, BRICK)
    self.box(-B - t, 0, -B, -B + t, h, B, BRICK)
    self.box(B - t, 0, -B, B + t, h, B, BRICK)
    self.solid(0, h * 0.5, -B, B, h * 0.5, t, FENCE)
    self.solid(0, h * 0.5, B, B, h * 0.5, t, FENCE)
    self.solid(-B, h * 0.5, 0, t, h * 0.5, B, FENCE)
    self.solid(B, h * 0.5, 0, t, h * 0.5, B, FENCE)


MapBuild.wall_x = wall_x
MapBuild.wall_z = wall_z
MapBuild.slab_perimeter = slab_perimeter


def build_yard_fixed():
    fresh()
    m = MapBuild("yard")
    m.box(-28, -0.22, -28, 28, 0.0, 28, CONCRETE)
    m.box(-15.5, 0.005, -9.5, 15.5, 0.03, 15.5, ASPHALT)
    m.building(-7.2, -20.6, 7.2, -11.0, 5.2, 1, {
        "n": (PLASTER, "auto"), "s": (BRICK, None), "e": (PLASTER, None), "w": (PLASTER, None),
    })
    m.building(-18.5, -20.6, -8.4, -12.4, 4.3, 1, {
        "n": (PLASTER, "auto"), "s": (BRICK, None), "e": (PLASTER, None), "w": (BRICK, None),
    })
    m.building(8.4, -20.6, 18.5, -12.4, 4.3, 1, {
        "n": (PLASTER, "auto"), "s": (BRICK, None), "e": (BRICK, None), "w": (PLASTER, None),
    })
    m.wall_x(17.2, -18.2, -2.0, 2.35, FENCE)
    m.wall_x(17.2, 2.0, 18.2, 2.35, FENCE)
    m.wall_z(-18.2, -10.6, 17.2, 2.35, FENCE)
    m.wall_z(18.2, -10.6, 17.2, 2.35, FENCE)
    m.wall_x(-22.0, -22.0, 22.0, 2.5, FENCE)
    m.wall_x(22.0, -22.0, -2.2, 2.5, FENCE)
    m.wall_x(22.0, 2.2, 22.0, 2.5, FENCE)
    m.wall_z(-22.0, -22.0, 22.0, 2.5, FENCE)
    m.wall_z(22.0, -22.0, 22.0, 2.5, FENCE)
    m.tree(-8.5, 2.5, 0.95)
    m.tree(8.2, 4.0, 0.8)
    m.jar(-12.5, -8.5)
    m.jar(12.4, -8.2)
    m.jar(-6.5, 12.5)
    m.jar(6.8, 12.2)
    m.box(-14.5, 0.0, 8.5, -11.2, 0.55, 10.2, BRICK)
    m.solid(-12.85, 0.28, 9.35, 1.65, 0.28, 0.85, COVER)
    m.box(11.0, 0.0, 8.2, 14.4, 0.55, 9.8, BRICK)
    m.solid(12.7, 0.28, 9.0, 1.7, 0.28, 0.8, COVER)
    m.lamp(-2.4, 15.4)
    m.lamp(2.4, 15.4)
    m.save()


if __name__ == "__main__":
    build_alley()
    print("alley done")
