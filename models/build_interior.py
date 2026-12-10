# Rooms, ceilings and stairs inside each alley building.
# Plan meters follow the two apartment drawings: bedrooms, baths,
# living room, dining room, and a stair hall in place of the kitchen foyer.
# Blender/file space is (sim X, sim Z, height). Unity mirrors Z.
import math
import os

OUT = r"G:\2.battlefield3d\unity\Battlefield3D\Assets\Resources\Models"
PW, PD = 12.4, 11.6
INSET = 0.4
WALL_H = 2.62
DOOR_H = 2.15
THICK = 0.14

# (x0, x1, z0, z1, flip_u, flip_v) shell of each building
BUILDINGS = [
    (-26.0, -5.0, -26.0, -5.0, False, False),
    (5.0, 26.0, -26.0, -5.0, True, False),
    (-26.0, -5.0, 5.0, 26.0, False, True),
    (5.0, 26.0, 5.0, 26.0, True, True),
]

# Vertical walls: u, v0, v1, door intervals in v
VWALLS = [
    (4.0, 0.0, 11.6, [(1.0, 2.8), (4.6, 6.4), (7.6, 9.4)]),
    (8.6, 0.0, 11.6, [(1.2, 3.0), (4.6, 6.5), (7.0, 8.8)]),
]
# Horizontal walls: v, u0, u1, door intervals in u
HWALLS = [
    (4.0, 0.15, 4.0, [(1.2, 2.9)]),
    (6.4, 0.15, 4.0, [(1.2, 2.9)]),
    (2.2, 4.0, 8.6, [(5.0, 7.2)]),
    (6.4, 4.0, 8.6, [(5.2, 7.2)]),
    (9.2, 4.0, 8.6, [(5.0, 7.4)]),
    (4.2, 8.6, 12.25, [(9.4, 11.1)]),
]

FURNITURE = [
    ("bed", 2.0, 2.0),
    ("bed", 2.0, 9.0),
    ("bed", 10.5, 2.1),
    ("sofa", 6.3, 4.3),
    ("table", 6.3, 7.8),
    ("chair", 5.4, 7.8),
    ("chair", 7.2, 7.8),
    ("cabinet", 6.3, 10.2),
]

tris = []  # (mat, (x,z,y) * 4)
solids = []
furniture = []


def add_quad(mat, a, b, c, d):
    tris.append((mat, a, b, c, d))


def add_box(x0, y0, z0, x1, y1, z1, mat, kind, collide=True, top=None, bottom=None):
    if x1 < x0:
        x0, x1 = x1, x0
    if y1 < y0:
        y0, y1 = y1, y0
    if z1 < z0:
        z0, z1 = z1, z0
    if x1 - x0 < 0.02 or y1 - y0 < 0.02 or z1 - z0 < 0.02:
        return
    # File vertex is (simX, simZ, height) = (x, z, y).
    p = [
        (x0, z0, y0), (x1, z0, y0), (x1, z1, y0), (x0, z1, y0),
        (x0, z0, y1), (x1, z0, y1), (x1, z1, y1), (x0, z1, y1),
    ]
    faces = (
        (0, 3, 2, 1),
        (4, 5, 6, 7),
        (0, 1, 5, 4),
        (1, 2, 6, 5),
        (2, 3, 7, 6),
        (3, 0, 4, 7),
    )
    face_mats = [bottom or mat, top or mat, mat, mat, mat, mat]
    for f, face_mat in zip(faces, face_mats):
        add_quad(face_mat, p[f[0]], p[f[1]], p[f[2]], p[f[3]])
    if collide:
        solids.append((
            (x0 + x1) * 0.5, (y0 + y1) * 0.5, (z0 + z1) * 0.5,
            (x1 - x0) * 0.5, (y1 - y0) * 0.5, (z1 - z0) * 0.5,
            0.0, kind,
        ))


def spans_except(a, b, gaps):
    cuts = sorted((max(a, g0), min(b, g1)) for g0, g1 in gaps if g1 > a and g0 < b)
    out = []
    cursor = a
    for g0, g1 in cuts:
        if g0 > cursor + 0.05:
            out.append((cursor, g0))
        cursor = max(cursor, g1)
    if b > cursor + 0.05:
        out.append((cursor, b))
    return out


class Bld:
    def __init__(self, x0, x1, z0, z1, flip_u, flip_v):
        self.flip_u = flip_u
        self.flip_v = flip_v
        self.x0 = x0 + INSET
        self.x1 = x1 - INSET
        self.z0 = z0 + INSET
        self.z1 = z1 - INSET
        self.w = self.x1 - self.x0
        self.d = self.z1 - self.z0

    def point(self, u, v):
        x = self.x1 - (u / PW) * self.w if self.flip_u else self.x0 + (u / PW) * self.w
        z = self.z1 - (v / PD) * self.d if self.flip_v else self.z0 + (v / PD) * self.d
        return x, z

    def rect(self, u0, v0, u1, v1):
        xs, zs = [], []
        for u, v in ((u0, v0), (u1, v1)):
            x, z = self.point(u, v)
            xs.append(x)
            zs.append(z)
        return min(xs), min(zs), max(xs), max(zs)


def ceiling(base):
    if base < 1.0:
        return 2.84
    if base < 4.0:
        return 5.84
    return 8.88


def build(b):
    # 38 degrees, clear width 1.8 m. The floor opening is the slope itself.
    rise = 3.0
    run = rise / math.tan(math.radians(38.0))
    half_w = 0.90
    hx0, hz0, hx1, hz1 = b.rect(8.6, 6.2, 12.4, 11.6)
    cx = (hx0 + hx1) * 0.5
    if b.flip_v:
        z_low = hz0 + 0.45
        z_high = z_low + run
        yaw = 0.0
    else:
        z_low = hz1 - 0.45
        z_high = z_low - run
        yaw = math.pi
    hole = (cx - half_w, min(z_low, z_high), cx + half_w, max(z_low, z_high))
    inner = (b.x0, b.z0, b.x1, b.z1)

    def around(hole):
        ox0, oz0, ox1, oz1 = inner
        hx0, hz0, hx1, hz1 = hole
        parts = []
        if hz0 - oz0 > 0.05:
            parts.append((ox0, oz0, ox1, hz0))
        if oz1 - hz1 > 0.05:
            parts.append((ox0, hz1, ox1, oz1))
        if hx0 - ox0 > 0.05:
            parts.append((ox0, max(oz0, hz0), hx0, min(oz1, hz1)))
        if ox1 - hx1 > 0.05:
            parts.append((hx1, max(oz0, hz0), ox1, min(oz1, hz1)))
        return parts

    add_box(b.x0, 0.0, b.z0, b.x1, 0.05, b.z1, "Ceiling", 4, top="Floortile")
    for floor in (3.0, 6.0):
        for rect in around(hole):
            add_box(rect[0], floor - 0.16, rect[1], rect[2], floor, rect[3], "Ceiling", 4, top="Floortile")
    add_box(b.x0, 8.88, b.z0, b.x1, 9.04, b.z1, "Ceiling", 4, top="Concrete")

    def wall_u(u, v0, v1, doors):
        gaps = spans_except(v0, v1, doors)
        for a, b0 in gaps:
            x, z_a = b.point(u, a)
            _, z_b = b.point(u, b0)
            for base in (0.0, 3.0, 6.0):
                add_box(x - THICK, base, z_a, x + THICK, ceiling(base), z_b, "Wallpaper", 4)
        for a, b0 in doors:
            if b0 <= v0 or a >= v1:
                continue
            x, z_a = b.point(u, max(a, v0))
            _, z_b = b.point(u, min(b0, v1))
            for base in (0.0, 3.0, 6.0):
                add_box(x - THICK, base + DOOR_H, z_a, x + THICK, ceiling(base), z_b, "Wallpaper", 4)

    def wall_v(v, u0, u1, doors):
        gaps = spans_except(u0, u1, doors)
        for a, b0 in gaps:
            x_a, z = b.point(a, v)
            x_b, _ = b.point(b0, v)
            for base in (0.0, 3.0, 6.0):
                add_box(x_a, base, z - THICK, x_b, ceiling(base), z + THICK, "Wallpaper", 4)
        for a, b0 in doors:
            if b0 <= u0 or a >= u1:
                continue
            x_a, z = b.point(max(a, u0), v)
            x_b, _ = b.point(min(b0, u1), v)
            for base in (0.0, 3.0, 6.0):
                add_box(x_a, base + DOOR_H, z - THICK, x_b, ceiling(base), z + THICK, "Wallpaper", 4)

    for u, v0, v1, doors in VWALLS:
        wall_u(u, v0, v1, doors)
    for v, u0, u1, doors in HWALLS:
        wall_v(v, u0, u1, doors)

    # Steps are visual only. Walking uses one ramp solid per flight.
    zc = (z_low + z_high) * 0.5
    half_run = abs(z_high - z_low) * 0.5
    steps = 16
    for base in (0.0, 3.0):
        solids.append((cx, base + rise * 0.5, zc, half_w, rise * 0.5, half_run, yaw, 7))
        for i in range(steps):
            t0 = i / steps
            t1 = (i + 1) / steps
            za = z_low + (z_high - z_low) * t0
            zb = z_low + (z_high - z_low) * t1
            add_box(cx - half_w, base + rise * t0, za, cx + half_w, base + rise * t1, zb,
                    "Ceiling", 4, collide=False, top="Floortile")

    for name, u, v in FURNITURE:
        if u >= 8.6 and v >= 6.2:
            continue
        x, z = b.point(u, v)
        furniture.append((name, x, z))


for spec in BUILDINGS:
    build(Bld(*spec))

FURN_SIZE = {
    "bed": (2.04, 1.53, 1.49),
    "cabinet": (1.19, 1.18, 0.62),
    "sofa": (1.57, 0.80, 0.66),
    "table": (0.30, 0.42, 0.30),
    "chair": (0.68, 1.01, 0.57),
}
for name, x, z in furniture:
    w, h, d = FURN_SIZE[name]
    solids.append((x, h * 0.5, z, w * 0.46, h * 0.5, d * 0.46, 0.0, 3))

obj_path = os.path.join(OUT, "interior.obj")
mtl_path = os.path.join(OUT, "interior.mtl")
with open(mtl_path, "w", encoding="utf-8") as f:
    f.write("newmtl Plaster\nKd 0.75 0.70 0.62\nnewmtl Concrete\nKd 0.55 0.54 0.50\n")

def face_uv(a, b, d):
    def sub(p, q):
        return (p[0] - q[0], p[1] - q[1], p[2] - q[2])
    def dot(u, v):
        return u[0] * v[0] + u[1] * v[1] + u[2] * v[2]
    e1 = sub(b, a)
    e2 = sub(d, a)
    l1 = math.sqrt(dot(e1, e1)) or 1.0
    l2 = math.sqrt(dot(e2, e2)) or 1.0
    return l1, l2, e1, e2


verts = []
uvs = []
faces = []
vi = 0
ti = 0
for mat, a, b, c, d in tris:
    ids = []
    tids = []
    l1, l2, e1, e2 = face_uv(a, b, d)
    def dot(u, v):
        return u[0] * v[0] + u[1] * v[1] + u[2] * v[2]
    for p in (a, b, c, d):
        verts.append("v %.4f %.4f %.4f" % p)
        vi += 1
        ids.append(vi)
        rel = (p[0] - a[0], p[1] - a[1], p[2] - a[2])
        uvs.append("vt %.4f %.4f" % (dot(rel, e1) / l1, dot(rel, e2) / l2))
        ti += 1
        tids.append(ti)
    faces.append((mat, ids, tids))

with open(obj_path, "w", encoding="utf-8") as f:
    f.write("mtllib interior.mtl\n")
    f.write("\n".join(verts))
    f.write("\n")
    f.write("\n".join(uvs))
    f.write("\n")
    current = None
    for mat, ids, tids in faces:
        if mat != current:
            f.write("usemtl %s\n" % mat)
            current = mat
        f.write("f " + " ".join("%d/%d" % (ids[k], tids[k]) for k in range(4)) + "\n")

alley = os.path.join(OUT, "alley.txt")
kept = []
with open(alley, encoding="utf-8") as f:
    for line in f:
        if line.startswith("# furniture") or line.startswith("# interior"):
            break
        kept.append(line if line.endswith("\n") else line + "\n")
with open(alley, "w", encoding="utf-8") as f:
    f.writelines(kept)
    f.write("# interior\n")
    for s in solids:
        f.write("%.3f %.3f %.3f %.3f %.3f %.3f %.3f %d\n" % s)

furn = os.path.join(OUT, "furniture.txt")
with open(furn, "w", encoding="utf-8") as f:
    f.write("# name x z\n")
    for name, x, z in furniture:
        f.write("%s %.3f %.3f\n" % (name, x, z))

def ramp_frame(s, x, z):
    c, sn = math.cos(s[6]), math.sin(s[6])
    dx, dz = x - s[0], z - s[2]
    return c * dx - sn * dz, sn * dx + c * dz


def ramp_surface(s, lz):
    t = (lz + s[5]) / (2.0 * s[5])
    return (s[1] - s[4]) + t * (2.0 * s[4])


def box_hit(o, x, z):
    c, sn = math.cos(o[6]), math.sin(o[6])
    dx, dz = x - o[0], z - o[2]
    lx = c * dx - sn * dz
    lz = sn * dx + c * dz
    return abs(lx) <= o[3] and abs(lz) <= o[5]


worst = 99.0
blocked = 0
ramps = [s for s in solids if s[7] == 7]
for s in ramps:
    for i in range(21):
        lz = -s[5] + (2.0 * s[5]) * (i / 20.0)
        sn, c = math.sin(s[6]), math.cos(s[6])
        x = s[0] + sn * lz
        z = s[2] + c * lz
        surf = ramp_surface(s, lz)
        for o in solids:
            if o is s:
                continue
            if o[7] == 7:
                olx, olz = ramp_frame(o, x, z)
                if abs(olx) > o[3] or abs(olz) > o[5]:
                    continue
                bottom = ramp_surface(o, olz) - 0.22
                top = bottom + 0.22
            else:
                if not box_hit(o, x, z):
                    continue
                bottom, top = o[1] - o[4], o[1] + o[4]
            if bottom > surf + 0.05:
                worst = min(worst, bottom - surf)
            if bottom < surf + 2.2 and top > surf + 0.05:
                blocked += 1
slope = math.degrees(math.atan(ramps[0][4] / ramps[0][5]))
print("quads", len(tris), "solids", len(solids), "furniture", len(furniture))
print("ramp slope", round(slope, 2), "width", ramps[0][3] * 2, "clearance", round(worst, 2), "head_hits", blocked)
