#include "bfsim.h"

#include <math.h>
#include <stdio.h>
#include <string.h>

static const float PI = 3.14159265f;
static const float EYE = 1.7f;
static const float PR = 0.5f;
static const float STEP_OFFSET = 0.45f;
static const float STAND_H = 1.85f;
static const float FOOT_SKIN = 0.08f;

struct Loco {
    float walkSpeed, sprintSpeed, crouchSpeed;
    float jumpSpeed, gravity;
    float radius, stepOffset, slopeDegrees;
    float standHeight, crouchHeight, eyeHeight, crouchEye;
    float lookSensitivity, pitchLimit;
    float dropDistance, footSkin;
};

static Loco loco = {
    5.2f, 8.2f, 2.6f,
    6.5f, 16.f,
    0.5f, 0.45f, 45.f,
    1.85f, 1.2f, 1.7f, 1.1f,
    0.0022f, 1.45f,
    0.4f, 0.08f
};

static float keepPositive(float value, float fallback) {
    return value > 0.f ? value : fallback;
}
static const float RAMP_THICK = 0.22f;
static const int SOLID_RAMP = 7;
static const int NW = 9;

struct Weapon {
    int dmg, mag, reserve, automatic;
    float fireRate, spread, recoil, reload, zoomFov;
};

static const Weapon WEAPONS[NW] = {
    { 26, 30, 120, 1, 0.11f,  0.011f,  0.012f, 1.6f, 58.f },
    { 18, 32, 128, 1, 0.07f,  0.020f,  0.009f, 1.4f, 66.f },
    { 95,  5,  20, 0, 1.30f,  0.001f,  0.030f, 2.4f, 74.f },
    { 30, 30, 140, 1, 0.13f,  0.009f,  0.011f, 1.5f, 56.f },
    { 16, 25, 100, 1, 0.055f, 0.024f,  0.007f, 1.5f, 70.f },
    { 21, 30, 120, 1, 0.08f,  0.016f,  0.010f, 1.5f, 64.f },
    { 19, 50, 100, 1, 0.062f, 0.014f,  0.008f, 1.9f, 66.f },
    { 38, 30, 120, 1, 0.12f,  0.010f,  0.015f, 1.7f, 58.f },
    { 105, 5,  20, 0, 1.50f,  0.0009f, 0.035f, 2.2f, 72.f },
};

struct Optic {
    int scope;
    float fov;
    int comp[9];
    int ncomp;
};

static const Optic OPTICS[4] = {
    { 0, 74.f, { 0, 1, 3, 4, 5, 6, 7 }, 7 },
    { 1, 46.f, { 0, 3, 7 }, 3 },
    { 1, 38.f, { 0, 2, 3, 7, 8 }, 5 },
    { 1, 24.f, { 2, 8 }, 2 },
};

struct V3 { float x, y, z; };

static float clampf(float v, float a, float b) { return v < a ? a : (v > b ? b : v); }
static float lerpf(float a, float b, float t) { return a + (b - a) * t; }
static float len3(V3 v) { return sqrtf(v.x * v.x + v.y * v.y + v.z * v.z); }
static float horiz(float x, float z) { return sqrtf(x * x + z * z); }

static V3 vadd(V3 a, V3 b) { V3 r = { a.x + b.x, a.y + b.y, a.z + b.z }; return r; }
static V3 vsub(V3 a, V3 b) { V3 r = { a.x - b.x, a.y - b.y, a.z - b.z }; return r; }
static V3 vmul(V3 a, float s) { V3 r = { a.x * s, a.y * s, a.z * s }; return r; }
static V3 vnorm(V3 a) {
    float L = len3(a);
    if (L < 1e-6f) { V3 z = { 0, 0, 0 }; return z; }
    return vmul(a, 1.f / L);
}
static V3 cross3(V3 a, V3 b) {
    V3 r = { a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x };
    return r;
}

struct Rng {
    unsigned s;
    float next() {
        s = s * 1664525u + 1013904223u;
        return (s & 0xFFFFFFu) / float(0x1000000);
    }
    float range(float a, float b) { return a + (b - a) * next(); }
};

static Rng rng;

enum { MAX_SOLID = 8192, MAX_ENEMY = 40, MAX_LOOT = 64, MAX_NADE = 8, MAX_EV = 128 };

static BfSolid solids[MAX_SOLID];
static int solidN;
static BfSolid townSolids[MAX_SOLID];
static int townN;
static int townMode;
static char dataDir[512];

static void addBox(float cx, float cy, float cz, float hx, float hy, float hz, float yaw, int kind) {
    if (solidN >= MAX_SOLID) return;
    BfSolid s;
    s.cx = cx; s.cy = cy; s.cz = cz;
    s.hx = hx; s.hy = hy; s.hz = hz;
    s.yaw = yaw; s.kind = kind;
    solids[solidN++] = s;
}

static void wall(float x0, float z0, float x1, float z1, float h, int kind) {
    float cx = (x0 + x1) * 0.5f, cz = (z0 + z1) * 0.5f;
    float lx = fabsf(x1 - x0), lz = fabsf(z1 - z0);
    float w = lx > 0.001f ? lx : 1.f;
    float d = lz > 0.001f ? lz : 1.f;
    addBox(cx, h * 0.5f, cz, w * 0.5f, h * 0.5f, d * 0.5f, 0.f, kind);
}

static void solidAabb(const BfSolid& s, float& x0, float& z0, float& x1, float& z1) {
    float c = fabsf(cosf(s.yaw)), sn = fabsf(sinf(s.yaw));
    float ex = s.hx * c + s.hz * sn;
    float ez = s.hx * sn + s.hz * c;
    x0 = s.cx - ex; x1 = s.cx + ex;
    z0 = s.cz - ez; z1 = s.cz + ez;
}

/* Solids that sit entirely above the head, or entirely below the feet, do not block walking.
   Door lintels and roofs stay solid for bullets and still let a person pass underneath. */
static int overlapsCenter(const BfSolid& s, float x, float z) {
    float c = cosf(s.yaw), sn = sinf(s.yaw);
    float dx = x - s.cx, dz = z - s.cz;
    float lx = c * dx - sn * dz;
    float lz = sn * dx + c * dz;
    return fabsf(lx) <= s.hx && fabsf(lz) <= s.hz;
}

/* Ramp local frame: +Z is uphill. Surface runs from cy-hy at -hz to cy+hy at +hz. */
static void rampFrame(const BfSolid& s, float x, float z, float& lx, float& lz) {
    float c = cosf(s.yaw), sn = sinf(s.yaw);
    float dx = x - s.cx, dz = z - s.cz;
    lx = c * dx - sn * dz;
    lz = sn * dx + c * dz;
}

static int rampWalkable(const BfSolid& s) {
    if (s.hz <= 0.05f) return 0;
    if (loco.slopeDegrees >= 44.9f && loco.slopeDegrees <= 45.1f) return s.hy <= s.hz;
    float limit = tanf(loco.slopeDegrees * (PI / 180.f));
    return s.hy <= s.hz * limit;
}

static float rampSurface(const BfSolid& s, float lz) {
    float t = (lz + s.hz) / (2.f * s.hz);
    return (s.cy - s.hy) + t * (2.f * s.hy);
}

/* Highest surface the feet can stand on, including the street at 0.
   Sampled under the body center so a landing cannot pop the player up early. */
static float groundHeight(float x, float z, float feet) {
    float best = 0.f;
    for (int i = 0; i < solidN; i++) {
        const BfSolid& s = solids[i];
        if (s.kind == SOLID_RAMP) {
            if (!rampWalkable(s)) continue;
            float lx, lz;
            rampFrame(s, x, z, lx, lz);
            if (fabsf(lx) > s.hx || fabsf(lz) > s.hz) continue;
            float top = rampSurface(s, lz);
            if (top > feet + loco.stepOffset || top <= best) continue;
            best = top;
            continue;
        }
        float top = s.cy + s.hy;
        if (top > feet + loco.stepOffset || top <= best) continue;
        if (overlapsCenter(s, x, z)) best = top;
    }
    return best;
}

/* Lowest ceiling above the chest, so a jump cannot pass through the slab. */
static float ceilingHeight(float x, float z, float feet) {
    float best = 100.f;
    for (int i = 0; i < solidN; i++) {
        const BfSolid& s = solids[i];
        if (s.kind == SOLID_RAMP) {
            float lx, lz;
            rampFrame(s, x, z, lx, lz);
            if (fabsf(lx) > s.hx || fabsf(lz) > s.hz) continue;
            float bottom = rampSurface(s, lz) - RAMP_THICK;
            if (bottom < feet + 1.15f || bottom >= best) continue;
            best = bottom;
            continue;
        }
        float bottom = s.cy - s.hy;
        if (bottom < feet + 1.15f || bottom >= best) continue;
        if (overlapsCenter(s, x, z)) best = bottom;
    }
    return best;
}

static int blocksFeet(const BfSolid& s, float x, float z, float feet,
                      float reach = PR, float step = STEP_OFFSET, float headClear = STAND_H, float skin = FOOT_SKIN) {
    if (s.kind == SOLID_RAMP) {
        float lx, lz;
        rampFrame(s, x, z, lx, lz);
        float clx = lx < -s.hx ? -s.hx : (lx > s.hx ? s.hx : lx);
        float clz = lz < -s.hz ? -s.hz : (lz > s.hz ? s.hz : lz);
        float dx = lx - clx, dz = lz - clz;
        if (dx * dx + dz * dz > reach * reach) return 0;
        float surf = rampSurface(s, clz);
        float underside = surf - RAMP_THICK;
        float head = feet + headClear;
        if (surf <= feet + skin) return 0;
        if (underside >= head) return 0;
        if (rampWalkable(s) && surf <= feet + step) return 0;
        return 1;
    }
    float bottom = s.cy - s.hy;
    float top = s.cy + s.hy;
    float head = feet + headClear;
    if (top <= feet + skin) return 0;
    if (bottom >= head) return 0;
    if (top <= feet + step) return 0;
    return 1;
}

static int circleFree(float x, float z, float r, float feet = 0.f,
                      float reach = PR, float step = STEP_OFFSET, float headClear = STAND_H, float skin = FOOT_SKIN) {
    for (int i = 0; i < solidN; i++) {
        if (solids[i].kind == SOLID_RAMP) {
            if (blocksFeet(solids[i], x, z, feet, reach, step, headClear, skin)) return 0;
            continue;
        }
        if (!blocksFeet(solids[i], x, z, feet, reach, step, headClear, skin)) continue;
        float x0, z0, x1, z1;
        solidAabb(solids[i], x0, z0, x1, z1);
        if (x > x0 - r && x < x1 + r && z > z0 - r && z < z1 + r) return 0;
    }
    return 1;
}

static void slide(float& x, float& z, float dx, float dz, float r, float feet = 0.f,
                  float reach = PR, float step = STEP_OFFSET, float headClear = STAND_H, float skin = FOOT_SKIN) {
    if (circleFree(x + dx, z, r, feet, reach, step, headClear, skin)) x += dx;
    if (circleFree(x, z + dz, r, feet, reach, step, headClear, skin)) z += dz;
}

static int rayAabb(V3 o, V3 d, float x0, float y0, float z0, float x1, float y1, float z1,
                   float maxT, float& tHit, V3& nrm) {
    float tmin = 0.f, tmax = maxT;
    float o3[3] = { o.x, o.y, o.z };
    float d3[3] = { d.x, d.y, d.z };
    float b0[3] = { x0, y0, z0 };
    float b1[3] = { x1, y1, z1 };
    V3 n = { 0, 1, 0 };
    int any = 0;
    for (int i = 0; i < 3; i++) {
        if (fabsf(d3[i]) < 1e-8f) {
            if (o3[i] < b0[i] || o3[i] > b1[i]) return 0;
        } else {
            float inv = 1.f / d3[i];
            float t1 = (b0[i] - o3[i]) * inv;
            float t2 = (b1[i] - o3[i]) * inv;
            if (t1 > t2) { float tmp = t1; t1 = t2; t2 = tmp; }
            if (t1 > tmin) {
                tmin = t1;
                n.x = n.y = n.z = 0;
                (&n.x)[i] = d3[i] > 0.f ? -1.f : 1.f;
                any = 1;
            }
            if (t2 < tmax) tmax = t2;
            if (tmin > tmax) return 0;
        }
    }
    if (tmin < 0.f || tmin > maxT) return 0;
    if (!any && tmin == 0.f) return 0;
    tHit = tmin;
    nrm = n;
    return 1;
}

static int rayRamp(const BfSolid& s, V3 o, V3 d, float maxT, float& tHit, V3& nrm) {
    if (s.hz < 0.05f) return 0;
    float c = cosf(s.yaw), sn = sinf(s.yaw);
    float dx = o.x - s.cx, dz = o.z - s.cz;
    V3 ol = { c * dx - sn * dz, o.y, sn * dx + c * dz };
    V3 dl = { c * d.x - sn * d.z, d.y, sn * d.x + c * d.z };
    float slope = s.hy / s.hz;
    int hit = 0;
    float best = maxT;
    V3 ln = { 0, 1, 0 };
    for (int side = 0; side < 2; side++) {
        float plane = side == 0 ? 0.f : -RAMP_THICK;
        float denom = dl.y - slope * dl.z;
        if (fabsf(denom) < 1e-6f) continue;
        float t = (plane + s.cy - ol.y + slope * ol.z) / denom;
        if (t < 0.f || t > best) continue;
        float px = ol.x + t * dl.x;
        float pz = ol.z + t * dl.z;
        if (fabsf(px) > s.hx || fabsf(pz) > s.hz) continue;
        best = t;
        float ny = side == 0 ? 1.f : -1.f;
        float nz = side == 0 ? -slope : slope;
        float len = sqrtf(ny * ny + nz * nz);
        ln.x = 0.f; ln.y = ny / len; ln.z = nz / len;
        hit = 1;
    }
    if (!hit) return 0;
    nrm.x = c * ln.x + sn * ln.z;
    nrm.y = ln.y;
    nrm.z = -sn * ln.x + c * ln.z;
    tHit = best;
    return 1;
}

static int raySolid(const BfSolid& s, V3 o, V3 d, float maxT, float& tHit, V3& nrm) {
    if (s.kind == SOLID_RAMP) return rayRamp(s, o, d, maxT, tHit, nrm);
    /* Inverse of Ry(yaw): world offset -> box local. */
    float c = cosf(s.yaw), sn = sinf(s.yaw);
    float lx = o.x - s.cx, lz = o.z - s.cz;
    V3 ol = { c * lx - sn * lz, o.y - s.cy, sn * lx + c * lz };
    V3 dl = { c * d.x - sn * d.z, d.y, sn * d.x + c * d.z };
    float t;
    V3 nl;
    if (!rayAabb(ol, dl, -s.hx, -s.hy, -s.hz, s.hx, s.hy, s.hz, maxT, t, nl)) return 0;
    nrm.x = c * nl.x + sn * nl.z;
    nrm.y = nl.y;
    nrm.z = -sn * nl.x + c * nl.z;
    tHit = t;
    return 1;
}

struct Enemy {
    int alive;
    float x, z, hp, maxHp, phase, speed, alert, fireCd, burstGap, wander, tx, tz, seen, seenT;
    int tier, gun, burst, dead;
};

struct Ally {
    int alive;
    float x, z, yaw, hp, phase, fireCd, burstGap;
    int burst, down;
};

struct Loot {
    int on;
    float x, z, bob;
    int aux, perm;
};

struct Nade {
    int on;
    float x, y, z, vx, vy, vz, t;
};

static Enemy enemies[MAX_ENEMY];
static Ally allies[2];
static Loot loots[MAX_LOOT];
static Nade nades[MAX_NADE];
static int enemyN;

static BfEvent evq[MAX_EV];
static int evN;

static int mapId, epoch, state;
static int assaultMinutes;
static float assaultTime, assaultWaveT;
static int assaultWave;
static float bound, spawnR, playerZ0;

static void clampPlay(float& x, float& z) {
    if (townMode) {
        /* Island 550x450. Beach drops from y=1.5 to the seabed; the waterline is about 8m outside the grass. Past that is deep water. */
        x = clampf(x, -282.f, 282.f);
        z = clampf(z, -232.f, 232.f);
    } else {
        float B = bound - 2.5f;
        x = clampf(x, -B, B);
        z = clampf(z, -B, B);
    }
}

static float px, py, pz, yaw, pitch, vy, fov, viewRecoil, fireCd, reloadT, lastHit, punchCd, hurt, hitmarkT, noticeT;
static float bodyHeight = STAND_H, eyeHeight = EYE;
static int onGround, sprinting, moving, crouched, aimOn, weapon, slot, reloading, kills, score;
static int slots[2];
static int ammo[NW], reserve[NW], opticsOn[NW];
static int invMed, invAmmo, invSight;
static int nadeCount;
static float nadeCd;
static int noticeCode, noticeA, noticeB, hitmark;
static unsigned startSeed;
static int startGun0, startGun1;

static void pushEv(int type, V3 a, V3 b, int i0, float f0) {
    if (evN >= MAX_EV) return;
    BfEvent e;
    e.type = type;
    e.ax = a.x; e.ay = a.y; e.az = a.z;
    e.bx = b.x; e.by = b.y; e.bz = b.z;
    e.i0 = i0; e.f0 = f0;
    evq[evN++] = e;
}

static void note(int code, int a, int b) {
    noticeCode = code; noticeA = a; noticeB = b; noticeT = 1.6f;
}

static V3 lookDir(float yw, float pt) {
    float cp = cosf(pt);
    V3 d = { -sinf(yw) * cp, sinf(pt), -cosf(yw) * cp };
    return d;
}

static int opticCan(int wi, int oid) {
    if (wi < 0 || wi >= NW || oid < 0 || oid > 3) return 0;
    for (int i = 0; i < OPTICS[oid].ncomp; i++) if (OPTICS[oid].comp[i] == wi) return 1;
    return 0;
}

static int opticsFor(int wi) {
    if (wi < 0 || wi >= NW) return -1;
    int o = opticsOn[wi];
    return (o >= 0 && o <= 3) ? o : -1;
}

static int armed() { return weapon >= 0 && weapon < NW; }

static void refill(int wi) {
    ammo[wi] = WEAPONS[wi].mag;
    reserve[wi] = WEAPONS[wi].reserve;
}

static void setWeapon(int wi) {
    weapon = wi;
    reloading = 0;
    reloadT = 0;
}

static int countAlive() {
    int n = 0;
    for (int i = 0; i < enemyN; i++) if (!enemies[i].dead) n++;
    return n;
}

static int rayWorld(V3 o, V3 d, float maxT, float& tHit, V3& nrm) {
    int hit = 0;
    float best = maxT;
    V3 bn = { 0, 1, 0 };
    for (int i = 0; i < solidN; i++) {
        float t; V3 n;
        if (raySolid(solids[i], o, d, best, t, n) && t < best) {
            best = t; bn = n; hit = 1;
        }
    }
    if (d.y < -1e-5f) {
        float t = -o.y / d.y;
        if (t > 0.02f && t < best) {
            best = t; bn.x = 0; bn.y = 1; bn.z = 0; hit = 1;
        }
    }
    if (hit) { tHit = best; nrm = bn; }
    return hit;
}

static int spawnEnemy(float x, float z, int tier) {
    if (enemyN >= MAX_ENEMY) return 0;
    Enemy& e = enemies[enemyN++];
    memset(&e, 0, sizeof(e));
    e.alive = 1;
    e.x = x; e.z = z;
    e.tier = tier;
    e.hp = e.maxHp = 60.f + tier * 30.f;
    e.gun = tier == 2 ? 2 : (rng.next() < 0.5f ? 0 : 1);
    e.speed = 2.2f + tier * 0.2f;
    e.fireCd = rng.range(0.4f, 1.2f);
    e.wander = rng.range(0.f, 6.f);
    e.phase = rng.range(0.f, 6.f);
    e.tx = x; e.tz = z;
    return 1;
}

static int spawnLoot(float x, float z, int aux, int perm) {
    for (int i = 0; i < MAX_LOOT; i++) if (!loots[i].on) {
        loots[i].on = 1;
        loots[i].x = x; loots[i].z = z;
        loots[i].aux = aux;
        loots[i].perm = perm;
        loots[i].bob = rng.range(0.f, 6.f);
        return i;
    }
    return -1;
}

static void findSpot(float cx, float cz, float rad, float clearance, float& ox, float& oz) {
    ox = cx; oz = cz;
    for (int k = 0; k < 80; k++) {
        float x = cx + rng.range(-rad, rad);
        float z = cz + rng.range(-rad, rad);
        clampPlay(x, z);
        if (circleFree(x, z, clearance)) { ox = x; oz = z; return; }
    }
}

static void spawnOptic(int oid) {
    float x, z;
    findSpot(px, pz, 9.f, 0.7f, x, z);
    float ang = rng.range(0.f, PI * 2.f);
    float dist = rng.range(3.f, 12.f);
    float tx = px + cosf(ang) * dist, tz = pz + sinf(ang) * dist;
    if (circleFree(tx, tz, 0.7f)) { x = tx; z = tz; }
    spawnLoot(x, z, BF_LOOT_OPTIC0 + oid, 0);
}

static void spawnAssault(int count) {
    int made = 0;
    float B = bound;
    for (int k = 0; k < count * 60 && made < count; k++) {
        int tier = rng.next() < 0.55f ? 0 : (rng.next() < 0.7f ? 1 : 2);
        float x = rng.range(-B + 3.f, B - 3.f);
        float z = rng.range(6.f, B - 3.f);
        if (circleFree(x, z, 1.5f) && horiz(x - px, z - pz) > 10.f) {
            spawnEnemy(x, z, tier);
            made++;
        }
    }
}

static void placeCrates() {
    float townA[][2] = {
        { 0, 70 }, { 0, 45 }, { -40, 45 }, { 40, 45 }, { 0, -25 },
        { 50, -25 }, { -75, 8 }, { 75, 45 }, { -130, 8 }, { 0, 0 }
    };
    float mazeA[][2] = {
        { 0, 14 }, { 0, -14 }, { 16, 0 }, { -16, 0 }, { 0, 22 },
        { 0, -22 }, { 22, 0 }, { -22, 0 }, { 8, 0 }, { -8, 0 }
    };
    float ruinsA[][2] = {
        { 0, 24 }, { 0, -28 }, { 0, 48 }, { 26, 0 }, { -30, 0 },
        { 0, -52 }, { 48, 0 }, { -46, 0 }, { 0, 36 }
    };
    int nA = townMode ? 10 : mapId == BF_MAP_MAZE ? 10 : 9;
    float (*A)[2] = townMode ? townA : mapId == BF_MAP_MAZE ? mazeA : ruinsA;
    float usedx[3], usedz[3];
    int used = 0;
    for (int w = 0; w < 3; w++) {
        int placed = 0;
        for (int i = 0; i < nA; i++) {
            float x = A[i][0], z = A[i][1];
            clampPlay(x, z);
            int close = 0;
            for (int u = 0; u < used; u++) if (horiz(usedx[u] - x, usedz[u] - z) < 6.f) close = 1;
            if (!close && circleFree(x, z, 1.6f)) {
                spawnLoot(x, z, BF_LOOT_GUN0 + w, 1);
                usedx[used] = x; usedz[used] = z; used++;
                placed = 1;
                break;
            }
        }
        if (!placed) {
            float x, z;
            findSpot(0, 0, 10.f, 1.5f, x, z);
            spawnLoot(x, z, BF_LOOT_GUN0 + w, 1);
        }
    }
}

static int loadMapFile(const char* file) {
    const char* dirs[4];
    int nd = 0;
    if (dataDir[0]) dirs[nd++] = dataDir;
    dirs[nd++] = "G:/2.battlefield3d/unity/Battlefield3D/Assets/Resources/Models";
    dirs[nd++] = "../unity/Battlefield3D/Assets/Resources/Models";
    dirs[nd++] = "unity/Battlefield3D/Assets/Resources/Models";
    for (int d = 0; d < nd; d++) {
        char path[700];
        snprintf(path, sizeof(path), "%s/%s", dirs[d], file);
        FILE* f = fopen(path, "r");
        if (!f) continue;
        char line[256];
        int before = solidN;
        while (fgets(line, sizeof(line), f)) {
            if (line[0] == '#' || line[0] == '\n' || line[0] == '\r') continue;
            float cx, cy, cz, hx, hy, hz, yaw;
            int kind;
            if (sscanf(line, "%f %f %f %f %f %f %f %d", &cx, &cy, &cz, &hx, &hy, &hz, &yaw, &kind) == 8)
                addBox(cx, cy, cz, hx, hy, hz, yaw, kind);
        }
        fclose(f);
        if (solidN > before) return 1;
    }
    printf("bfsim: missing map %s\n", file);
    return 0;
}

static void buildMaze() {
    if (loadMapFile("alley.txt")) return;
    float B = 30.f;
    wall(-B, -B, B, -B, 8.f, BF_SOLID_FENCE);
    wall(B, -B, B, B, 8.f, BF_SOLID_FENCE);
    wall(B, B, -B, B, 8.f, BF_SOLID_FENCE);
    wall(-B, B, -B, -B, 8.f, BF_SOLID_FENCE);
    wall(-18, -B, -18, -24, 3.5f, BF_SOLID_WALL);
    wall(-18, -18, -18, 18, 3.5f, BF_SOLID_WALL);
    wall(-18, 24, -18, B, 3.5f, BF_SOLID_WALL);
    wall(18, -B, 18, -24, 3.5f, BF_SOLID_WALL);
    wall(18, -18, 18, 18, 3.5f, BF_SOLID_WALL);
    wall(18, 24, 18, B, 3.5f, BF_SOLID_WALL);
    wall(-B, -10, -22, -10, 3.5f, BF_SOLID_WALL);
    wall(-18, -10, -4, -10, 3.5f, BF_SOLID_WALL);
    wall(4, -10, 18, -10, 3.5f, BF_SOLID_WALL);
    wall(22, -10, B, -10, 3.5f, BF_SOLID_WALL);
    wall(-B, 10, -22, 10, 3.5f, BF_SOLID_WALL);
    wall(-18, 10, -4, 10, 3.5f, BF_SOLID_WALL);
    wall(4, 10, 18, 10, 3.5f, BF_SOLID_WALL);
    wall(22, 10, B, 10, 3.5f, BF_SOLID_WALL);
    wall(-7, -16, -3, -16, 2.6f, BF_SOLID_COVER);
    wall(3, -16, 7, -16, 2.6f, BF_SOLID_COVER);
    wall(-7, 16, -3, 16, 2.6f, BF_SOLID_COVER);
    wall(3, 16, 7, 16, 2.6f, BF_SOLID_COVER);
    wall(-25, -16, -21, -16, 2.6f, BF_SOLID_COVER);
    wall(21, -16, 25, -16, 2.6f, BF_SOLID_COVER);
    wall(-25, 16, -21, 16, 2.6f, BF_SOLID_COVER);
    wall(21, 16, 25, 16, 2.6f, BF_SOLID_COVER);
    float bags[][2] = { { -24, -24 }, { 24, 24 }, { -24, 24 }, { 24, -24 }, { 0, -24 }, { 0, 24 } };
    for (int i = 0; i < 6; i++) addBox(bags[i][0], 0.6f, bags[i][1], 2.2f, 0.6f, 0.7f, 0.f, BF_SOLID_SAND);
    for (int i = 0; i < 10; i++) {
        float x = rng.range(-26.f, 26.f), z = rng.range(-26.f, 26.f);
        if (!circleFree(x, z, 1.6f)) continue;
        addBox(x, 0.7f, z, 0.7f, 0.7f, 0.7f, rng.range(0.f, 3.f), BF_SOLID_PROP);
    }
}

static void buildRuins() {
    if (loadMapFile("block.txt")) return;
    float B = 90.f;
    struct RuinBld { float x, z, w, d, h; };
    RuinBld blds[5] = {
        { -B * 0.62f, -B * 0.62f, 16, 16, 9 },
        { B * 0.62f, -B * 0.62f, 14, 12, 7 },
        { -B * 0.6f, B * 0.68f, 12, 14, 8 },
        { B * 0.66f, B * 0.62f, 18, 12, 6 },
        { 0, -B * 0.92f, 10, 10, 6 }
    };
    for (int i = 0; i < 5; i++)
        addBox(blds[i].x, blds[i].h * 0.5f, blds[i].z, blds[i].w * 0.5f, blds[i].h * 0.5f, blds[i].d * 0.5f, 0.f, BF_SOLID_BLDG);
    addBox(-20, 1.6f, -12, 9.f, 1.6f, 0.4f, 0.5f, BF_SOLID_WALL);
    addBox(24, 1.4f, 14, 7.f, 1.4f, 0.4f, -0.4f, BF_SOLID_WALL);
    addBox(5, 1.2f, 30, 5.f, 1.2f, 0.35f, 1.1f, BF_SOLID_WALL);
    addBox(-34, 1.4f, 26, 0.45f, 1.4f, 8.f, 0.2f, BF_SOLID_WALL);
    float bags[][2] = { { -30, -28 }, { 32, -24 }, { 18, 40 }, { -38, 34 } };
    float br[] = { 4.2f, 3.7f, 3.2f, 3.7f };
    for (int i = 0; i < 4; i++) addBox(bags[i][0], 0.6f, bags[i][1], br[i], 0.6f, 0.7f, 0.f, BF_SOLID_SAND);
    for (int i = 0; i < 14; i++) {
        float x = rng.range(-70.f, 70.f), z = rng.range(-70.f, 70.f);
        if (!circleFree(x, z, 2.f)) continue;
        addBox(x, 0.8f, z, 0.8f, 0.8f, 0.8f, rng.range(0.f, 3.f), BF_SOLID_PROP);
    }
    addBox(-50, 1.1f, -20, 3.2f, 1.1f, 3.2f, 0.5f, BF_SOLID_METAL);
    addBox(45, 1.1f, -45, 3.2f, 1.1f, 3.2f, -1.2f, BF_SOLID_METAL);
}

static void buildAssault() {
    if (loadMapFile("yard.txt")) return;
    float B = 22.f;
    wall(-B, -B, B, -B, 8.f, BF_SOLID_FENCE);
    wall(B, -B, B, B, 8.f, BF_SOLID_FENCE);
    wall(B, B, -B, B, 8.f, BF_SOLID_FENCE);
    wall(-B, B, -B, -B, 8.f, BF_SOLID_FENCE);
    float HW = 2.8f, GAP = 3.2f;
    float spans[2][2] = { { -15.f, -GAP }, { GAP, 15.f } };
    for (int s = 0; s < 2; s++) {
        float cx = s == 0 ? -6.f : 6.f;
        for (int k = 0; k < 2; k++) {
            float z0 = spans[k][0], z1 = spans[k][1];
            float len = z1 - z0;
            addBox(cx, 4.f, (z0 + z1) * 0.5f, HW, 4.f, len * 0.5f, 0.f, BF_SOLID_BLDG);
        }
    }
    float bags[][2] = { { -16, -17 }, { 16, -17 }, { -16, 17 }, { 16, 17 } };
    for (int i = 0; i < 4; i++) addBox(bags[i][0], 0.6f, bags[i][1], 2.6f, 0.6f, 0.7f, 0.f, BF_SOLID_SAND);
    for (int i = 0; i < 8; i++) {
        float x = rng.range(-B + 3.f, B - 3.f), z = rng.range(-B + 3.f, B - 3.f);
        if (!circleFree(x, z, 1.5f)) continue;
        addBox(x, 0.6f, z, 0.6f, 0.6f, 0.6f, rng.range(0.f, 3.f), BF_SOLID_PROP);
    }
}

static void killEnemy(int i, int head) {
    Enemy& e = enemies[i];
    if (e.dead) return;
    e.dead = 1;
    e.phase = 0;
    kills++;
    score += head ? 150 : 100;
    V3 p = { e.x, 1.2f, e.z };
    V3 z = { 0, 0, 0 };
    pushEv(BF_EV_KILL, p, z, head, (float)kills);
    if (mapId == BF_MAP_MAZE || mapId == BF_MAP_RUINS) spawnLoot(e.x, e.z, BF_LOOT_GUN0 + e.gun, 0);
    else {
        int kind = rng.next() < 0.15f ? BF_LOOT_SIGHT : (rng.next() < 0.5f ? BF_LOOT_MED : BF_LOOT_AMMO);
        spawnLoot(e.x, e.z, kind, 0);
    }
}

static void hurtEnemy(int i, float dmg, int head, V3 point, V3 dir) {
    Enemy& e = enemies[i];
    if (e.dead) return;
    e.hp -= dmg;
    e.alert = 1.f;
    V3 n = { 0, 1, 0 };
    pushEv(BF_EV_BLOOD, point, dir, head, dmg);
    pushEv(BF_EV_DMG, point, n, (int)(dmg + 0.5f), head ? 1.f : 0.f);
    if (e.hp <= 0.f) killEnemy(i, head);
}

static void hurtAlly(int i, float dmg) {
    Ally& a = allies[i];
    if (!a.alive) return;
    a.hp -= dmg;
    if (a.hp <= 0.f) {
        a.alive = 0;
        a.down = 1;
        a.phase = 0;
        note(BF_NOTE_ALLY, i, 0);
    }
}

static float playerHp;

static void applyPlayerDmg(float dmg) {
    if (state != BF_STATE_PLAY || playerHp <= 0.f) return;
    playerHp -= dmg;
    lastHit = 0.f;
    hurt = 1.f;
    V3 o = { px, EYE + py, pz };
    V3 z = { 0, 0, 0 };
    pushEv(BF_EV_HURT, o, z, (int)(dmg + 0.5f), playerHp);
    if (playerHp <= 0.f) {
        playerHp = 0.f;
        state = BF_STATE_DEAD;
    }
}

static int enemyHit(V3 o, V3 d, float maxT, int& idx, float& tHit, V3& point) {
    int hit = 0;
    float best = maxT;
    for (int i = 0; i < enemyN; i++) {
        if (enemies[i].dead) continue;
        float t; V3 n;
        if (rayAabb(o, d, enemies[i].x - 0.35f, 0.f, enemies[i].z - 0.35f,
                    enemies[i].x + 0.35f, 1.85f, enemies[i].z + 0.35f, best, t, n)) {
            best = t; idx = i; hit = 1;
        }
    }
    if (hit) {
        tHit = best;
        point = vadd(o, vmul(d, best));
    }
    return hit;
}

static void firePlayer() {
    if (!armed() || fireCd > 0.f || reloading) return;
    const Weapon& w = WEAPONS[weapon];
    if (ammo[weapon] <= 0) {
        if (!reloading && ammo[weapon] < w.mag && reserve[weapon] > 0) {
            reloading = 1;
            reloadT = w.reload;
        }
        return;
    }
    fireCd = w.fireRate;
    ammo[weapon]--;
    V3 dir = lookDir(yaw, pitch);
    V3 up = { 0, 1, 0 };
    V3 right = vnorm(cross3(dir, up));
    V3 upv = vnorm(cross3(right, dir));
    float sp = w.spread * (sprinting ? 1.8f : 1.f);
    dir = vnorm(vadd(dir, vadd(vmul(right, (rng.next() - 0.5f) * sp), vmul(upv, (rng.next() - 0.5f) * sp))));
    V3 origin = { px, EYE + py, pz };
    float wallT; V3 wallN;
    int wall = rayWorld(origin, dir, 600.f, wallT, wallN);
    int ei; float et; V3 ep;
    int body = enemyHit(origin, dir, wall ? wallT : 600.f, ei, et, ep);
    float reach = 60.f;
    if (body) reach = et;
    else if (wall) reach = wallT < 60.f ? wallT : 60.f;
    V3 end = vadd(origin, vmul(dir, reach));
    V3 muzzle = vadd(origin, vmul(dir, 0.6f));
    pushEv(BF_EV_TRACER, muzzle, end, 0, 0);
    pushEv(BF_EV_GUN, muzzle, dir, weapon == 2 || weapon == 8 ? 1 : 0, 0);
    viewRecoil = fminf(0.09f, viewRecoil + w.recoil * (0.7f + rng.next() * 0.6f));
    if (body) {
        int head = ep.y > 1.62f;
        float dmg = head ? w.dmg * 2.4f : (float)w.dmg;
        hurtEnemy(ei, dmg, head, ep, dir);
        hitmark = head ? 2 : 1;
        hitmarkT = 0.12f;
    } else if (wall) {
        V3 p = vadd(origin, vmul(dir, wallT));
        pushEv(BF_EV_IMPACT, p, wallN, 0, 0);
    }
}

static void melee() {
    if (punchCd > 0.f) return;
    punchCd = 0.5f;
    viewRecoil = fminf(0.12f, viewRecoil + 0.08f);
    V3 fwd = lookDir(yaw, pitch);
    int best = -1;
    float bd = 2.6f;
    for (int i = 0; i < enemyN; i++) {
        if (enemies[i].dead) continue;
        float dx = enemies[i].x - px, dz = enemies[i].z - pz;
        float d = horiz(dx, dz);
        if (d >= bd) continue;
        if (dx * fwd.x + dz * fwd.z < d * 0.45f) continue;
        best = i; bd = d;
    }
    pushEv(BF_EV_GUN, V3{ px, EYE, pz }, fwd, 2, 0);
    if (best < 0) return;
    V3 o = { px, EYE + py, pz };
    V3 to = { enemies[best].x - px, 1.5f - (EYE + py), enemies[best].z - pz };
    float L = len3(to);
    V3 d = vnorm(to);
    float t; V3 n;
    if (L > 0.05f && rayWorld(o, d, L, t, n)) return;
    V3 point = { enemies[best].x, 1.5f, enemies[best].z };
    V3 dir = vnorm(V3{ enemies[best].x - px, 0, enemies[best].z - pz });
    hurtEnemy(best, 34.f, 0, point, dir);
    hitmark = 1;
    hitmarkT = 0.12f;
}

static int activeHas(int wi) {
    return slots[0] == wi || slots[1] == wi;
}

static void pickWeapon(int wi, int topOff) {
    if (wi < 0 || wi >= NW) return;
    if (slots[slot] == wi) {
        if (topOff) refill(wi);
        setWeapon(wi);
        return;
    }
    int other = 1 - slot;
    if (slots[other] == wi) {
        slot = other;
        setWeapon(wi);
        return;
    }
    int target = slot;
    if (slots[target] != -1) {
        if (slots[0] < 0) target = 0;
        else if (slots[1] < 0) target = 1;
    }
    slots[target] = wi;
    refill(wi);
    slot = target;
    setWeapon(wi);
}

static int nearestLoot() {
    int bi = -1;
    float bd = 1.6f;
    for (int i = 0; i < MAX_LOOT; i++) if (loots[i].on) {
        float d = horiz(loots[i].x - px, loots[i].z - pz);
        if (d < bd) { bd = d; bi = i; }
    }
    return bi;
}

static void tryPickup() {
    int i = nearestLoot();
    if (i < 0) return;
    Loot& L = loots[i];
    if (L.aux >= BF_LOOT_GUN0 && L.aux < BF_LOOT_GUN0 + NW) {
        int wi = L.aux - BF_LOOT_GUN0;
        int had = activeHas(wi);
        int wasSame = slots[slot] == wi;
        pickWeapon(wi, L.perm || wasSame || had);
        if (!L.perm) L.on = 0;
        if (had && wasSame) note(BF_NOTE_RESUPPLY, wi, 0);
        else if (had) note(BF_NOTE_SWITCH, wi, 0);
        else note(BF_NOTE_PICK, wi, 0);
        return;
    }
    if (L.aux >= BF_LOOT_OPTIC0 && L.aux < BF_LOOT_OPTIC0 + 4) {
        int oid = L.aux - BF_LOOT_OPTIC0;
        if (weapon < 0) { note(BF_NOTE_OPTIC_NEED, oid, 0); return; }
        if (!opticCan(weapon, oid)) { note(BF_NOTE_OPTIC_BAD, oid, weapon); return; }
        if (opticsFor(weapon) == oid) { note(BF_NOTE_OPTIC_HAVE, oid, 0); return; }
        opticsOn[weapon] = oid;
        L.on = 0;
        note(BF_NOTE_OPTIC_ON, oid, weapon);
        return;
    }
    int kind = L.aux == BF_LOOT_MED ? BF_ITEM_MED : L.aux == BF_LOOT_AMMO ? BF_ITEM_AMMO : BF_ITEM_SIGHT;
    int cap = kind == BF_ITEM_MED ? 6 : kind == BF_ITEM_AMMO ? 5 : 1;
    int have = kind == BF_ITEM_MED ? invMed : kind == BF_ITEM_AMMO ? invAmmo : invSight;
    if (have >= cap) { note(BF_NOTE_INV_FULL, kind, 0); return; }
    if (kind == BF_ITEM_MED) invMed++;
    else if (kind == BF_ITEM_AMMO) invAmmo++;
    else invSight++;
    L.on = 0;
    note(BF_NOTE_GOT_ITEM, kind, 0);
}

static void useItem(int kind) {
    if (kind == BF_ITEM_MED) {
        if (invMed <= 0) { note(BF_NOTE_NO_ITEM, kind, 0); return; }
        if (playerHp >= 100.f) { note(BF_NOTE_HP_FULL, 0, 0); return; }
        playerHp = clampf(playerHp + 30.f, 0.f, 100.f);
        invMed--;
        note(BF_NOTE_HEAL, 30, 0);
    } else if (kind == BF_ITEM_AMMO) {
        if (invAmmo <= 0) { note(BF_NOTE_NO_ITEM, kind, 0); return; }
        if (!armed()) { note(BF_NOTE_NO_GUN, 0, 0); return; }
        int maxR = WEAPONS[weapon].reserve;
        if (reserve[weapon] >= maxR) { note(BF_NOTE_AMMO_FULL, 0, 0); return; }
        int add = 30;
        if (add > maxR - reserve[weapon]) add = maxR - reserve[weapon];
        reserve[weapon] += add;
        invAmmo--;
        note(BF_NOTE_AMMO, add, 0);
    } else {
        if (invSight <= 0) { note(BF_NOTE_NO_ITEM, kind, 0); return; }
        if (weapon < 0 || !opticCan(weapon, 0)) { note(BF_NOTE_SIGHT_BAD, 0, 0); return; }
        if (opticsFor(weapon) == 0) { note(BF_NOTE_SIGHT_HAVE, 0, 0); return; }
        invSight--;
        opticsOn[weapon] = 0;
        note(BF_NOTE_SIGHT_ON, weapon, 0);
    }
}

static void throwNade() {
    if (nadeCount <= 0 || nadeCd > 0.f) return;
    for (int i = 0; i < MAX_NADE; i++) if (!nades[i].on) {
        nadeCount--;
        nadeCd = 2.f;
        V3 dir = lookDir(yaw, pitch);
        Nade& g = nades[i];
        g.on = 1;
        g.x = px + dir.x * 0.5f;
        g.y = EYE + py + dir.y * 0.5f;
        g.z = pz + dir.z * 0.5f;
        g.vx = dir.x * 16.f;
        g.vy = dir.y * 16.f + 4.f;
        g.vz = dir.z * 16.f;
        g.t = 0.f;
        note(BF_NOTE_NADE, nadeCount, 0);
        return;
    }
}

static void explode(Nade& g) {
    g.on = 0;
    V3 p = { g.x, g.y, g.z };
    V3 up = { 0, 1, 0 };
    pushEv(BF_EV_EXPLODE, p, up, 0, 0);
    for (int i = 0; i < enemyN; i++) {
        if (enemies[i].dead) continue;
        float d = horiz(enemies[i].x - g.x, enemies[i].z - g.z);
        if (d < 6.f) {
            V3 at = { enemies[i].x, 1.5f, enemies[i].z };
            hurtEnemy(i, 150.f * (1.f - d / 6.f), 0, at, up);
        }
    }
    float pd = horiz(px - g.x, pz - g.z);
    if (pd < 4.f) applyPlayerDmg(35.f * (1.f - pd / 4.f));
}

static int hasLOS(const Enemy& e) {
    V3 o = { e.x, 1.6f, e.z };
    V3 to = { px - e.x, EYE - 1.6f, pz - e.z };
    float L = len3(to);
    if (L < 0.05f) return 1;
    float t; V3 n;
    if (rayWorld(o, vmul(to, 1.f / L), L, t, n)) return 0;
    return 1;
}

static int losClear(float x, float z, float y, float tx, float ty, float tz) {
    V3 o = { x, y, z };
    V3 to = { tx - x, ty - y, tz - z };
    float L = len3(to);
    if (L < 0.05f) return 1;
    float t; V3 n;
    if (rayWorld(o, vmul(to, 1.f / L), L - 0.05f, t, n)) return 0;
    return 1;
}

static void enemyShoot(Enemy& e, float dist) {
    int victim = -1;
    float tx = px, tz = pz, tEye = EYE - 0.15f;
    int cand[2], nc = 0;
    for (int i = 0; i < 2; i++) {
        if (!allies[i].alive) continue;
        if (horiz(allies[i].x - e.x, allies[i].z - e.z) < 30.f) cand[nc++] = i;
    }
    if (nc && rng.next() < 0.35f) {
        victim = cand[(int)(rng.next() * nc)];
        if (victim >= nc) victim = nc - 1;
        tx = allies[victim].x; tz = allies[victim].z; tEye = 1.5f;
    }
    V3 origin = { e.x, 1.55f, e.z };
    V3 dir = vnorm(V3{ tx - e.x, tEye - 1.55f, tz - e.z });
    float err = 0.05f + dist * 0.004f;
    dir.x += rng.range(-err, err);
    dir.y += rng.range(-err, err);
    dir.z += rng.range(-err, err);
    dir = vnorm(dir);
    pushEv(BF_EV_TRACER, vadd(origin, vmul(dir, 0.5f)), vadd(origin, vmul(dir, 6.f)), 1, 0);
    pushEv(BF_EV_GUN, origin, dir, 3, 0);
    float t; V3 n;
    if (rayWorld(origin, dir, dist + 2.f, t, n) && t < dist - 0.4f) return;
    float chance = clampf(0.62f - dist * 0.014f, 0.10f, 0.5f);
    if (rng.next() > chance) return;
    float dmg = e.tier == 2 ? 10.f : e.tier == 1 ? 7.f : 5.f;
    if (victim >= 0) hurtAlly(victim, dmg);
    else applyPlayerDmg(dmg);
}

static void updateEnemies(float dt) {
    int assault = mapId == BF_MAP_ASSAULT;
    float combatR = assault ? 80.f : 45.f;
    for (int i = 0; i < enemyN; i++) {
        Enemy& e = enemies[i];
        if (e.dead) {
            e.phase += dt;
            e.seen = 1.f;
            continue;
        }
        float dx = px - e.x, dz = pz - e.z;
        float dist = horiz(dx, dz);
        int los = hasLOS(e);
        if (!(los && dist < combatR)) e.alert = clampf(e.alert - dt * 0.4f, 0.f, 1.f);
        if (los && dist < combatR) e.alert = 1.f;
        if (assault) e.alert = 1.f;
        if (e.alert > 0.5f && dist < combatR && dist > 0.05f) {
            float spd = e.speed * dt * (assault ? 1.15f : 1.f);
            if (dist > 16.f) slide(e.x, e.z, dx / dist * spd, dz / dist * spd, 0.4f);
            else if (dist < 8.f) slide(e.x, e.z, -dx / dist * spd * 0.6f, -dz / dist * spd * 0.6f, 0.4f);
            e.fireCd -= dt; e.burstGap -= dt;
            if (e.fireCd <= 0.f && los && dist < 42.f) {
                e.burst = 2 + (int)(rng.next() * 2.f);
                e.fireCd = rng.range(2.5f, 4.5f);
            }
            if (e.burst > 0 && e.burstGap <= 0.f && state == BF_STATE_PLAY) {
                e.burst--;
                e.burstGap = 0.12f;
                enemyShoot(e, dist);
            }
            e.phase += dt * 7.f;
        } else {
            e.wander -= dt;
            if (e.wander <= 0.f) {
                e.wander = rng.range(2.f, 5.f);
                e.tx = e.x + rng.range(-14.f, 14.f);
                e.tz = e.z + rng.range(-14.f, 14.f);
                clampPlay(e.tx, e.tz);
            }
            float ddx = e.tx - e.x, ddz = e.tz - e.z;
            float dd = horiz(ddx, ddz);
            if (dd > 1.2f) {
                float nx = e.x + ddx / dd * e.speed * 0.5f * dt;
                float nz = e.z + ddz / dd * e.speed * 0.5f * dt;
                if (circleFree(nx, nz, 0.4f)) { e.x = nx; e.z = nz; }
                e.phase += dt * 4.f;
            } else e.phase += dt * 2.f;
        }
    }
}

static void allyShoot(Ally& a, int target, float dist) {
    V3 origin = { a.x, 1.55f, a.z };
    V3 dir = vnorm(V3{ enemies[target].x - a.x, 0, enemies[target].z - a.z });
    float err = 0.02f + dist * 0.006f;
    dir.x += rng.range(-err, err);
    dir.z += rng.range(-err, err);
    dir = vnorm(dir);
    pushEv(BF_EV_TRACER, vadd(origin, vmul(dir, 0.5f)), vadd(origin, vmul(dir, 7.f)), 2, 0);
    pushEv(BF_EV_GUN, origin, dir, 4, 0);
    float t; V3 n;
    if (rayWorld(origin, dir, dist + 1.f, t, n) && t < dist - 0.3f) return;
    float chance = clampf(0.5f - dist * 0.01f, 0.1f, 0.5f);
    if (rng.next() < chance) {
        int head = rng.next() < 0.12f;
        V3 point = { enemies[target].x, 1.5f, enemies[target].z };
        hurtEnemy(target, 11.f, head, point, dir);
    }
}

static void updateAllies(float dt) {
    for (int i = 0; i < 2; i++) {
        Ally& a = allies[i];
        if (!a.alive) { a.phase += dt; continue; }
        a.fireCd -= dt; a.burstGap -= dt;
        a.yaw = atan2f(px - a.x, pz - a.z);
        int target = -1;
        float bestD = 45.f;
        for (int s = 0; s < enemyN; s++) {
            if (enemies[s].dead) continue;
            float d = horiz(enemies[s].x - a.x, enemies[s].z - a.z);
            if (d > bestD) continue;
            if (losClear(a.x, a.z, 1.6f, enemies[s].x, 1.55f, enemies[s].z)) { target = s; bestD = d; }
        }
        if (target >= 0) {
            a.yaw = atan2f(enemies[target].x - a.x, enemies[target].z - a.z);
            if (a.fireCd <= 0.f) { a.burst = 2 + (int)(rng.next() * 2.f); a.fireCd = rng.range(0.5f, 1.1f); }
            if (a.burst > 0 && a.burstGap <= 0.f) {
                a.burst--;
                a.burstGap = 0.13f;
                allyShoot(a, target, bestD);
            }
            a.phase += dt * 2.f;
        } else {
            float dx = px - a.x, dz = pz - a.z;
            float d = horiz(dx, dz);
            float tx = px, tz = pz;
            if (d > 4.5f) { tx = px - dx / d * 2.5f; tz = pz - dz / d * 2.5f; }
            float side = i == 0 ? -1.f : 1.f;
            float fx = tx + cosf(yaw + PI * 0.5f) * side * 1.6f;
            float fz = tz + sinf(yaw + PI * 0.5f) * side * 1.6f;
            float mx = fx - a.x, mz = fz - a.z;
            float md = horiz(mx, mz);
            if (md > 0.6f) {
                float sp = fminf(5.f * dt, md);
                float nx = a.x + mx / md * sp, nz = a.z + mz / md * sp;
                if (circleFree(nx, nz, 0.45f)) { a.x = nx; a.z = nz; }
            }
            if (md > 0.4f) a.phase += dt * 4.f;
            else a.phase += dt * 2.f;
        }
    }
}

static void updateVision(float dt) {
    struct M { float x, z, yaw; int player; };
    M mem[3];
    int nm = 0;
    mem[nm].x = px; mem[nm].z = pz; mem[nm].yaw = yaw; mem[nm].player = 1; nm++;
    for (int i = 0; i < 2; i++) if (allies[i].alive) {
        mem[nm].x = allies[i].x; mem[nm].z = allies[i].z; mem[nm].yaw = allies[i].yaw; mem[nm].player = 0; nm++;
    }
    for (int i = 0; i < enemyN; i++) {
        Enemy& e = enemies[i];
        if (e.dead) { e.seen = 1.f; continue; }
        e.seenT += dt;
        int spotted = 0;
        for (int m = 0; m < nm; m++) {
            float dx = e.x - mem[m].x, dz = e.z - mem[m].z;
            float d = horiz(dx, dz);
            float range = mem[m].player ? 60.f : 42.f;
            if (d > range) continue;
            float want = atan2f(dx, dz);
            float da = want - mem[m].yaw;
            while (da > PI) da -= PI * 2.f;
            while (da < -PI) da += PI * 2.f;
            if (fabsf(da) > PI * 0.5f + 0.15f) continue;
            if (losClear(mem[m].x, mem[m].z, mem[m].player ? EYE : 1.6f, e.x, 1.55f, e.z)) { spotted = 1; break; }
        }
        if (spotted) { e.seen = 1.f; e.seenT = 0.f; }
        else if (e.seen > 0.f) {
            e.seen = fmaxf(0.f, e.seen - dt / 1.4f);
            if (e.seenT > 4.f) e.seen = 0.f;
        }
    }
}

static void updateNades(float dt) {
    if (nadeCd > 0.f) nadeCd -= dt;
    for (int i = 0; i < MAX_NADE; i++) if (nades[i].on) {
        Nade& g = nades[i];
        g.t += dt;
        g.vy -= 9.f * dt;
        g.x += g.vx * dt; g.y += g.vy * dt; g.z += g.vz * dt;
        if (g.y < 0.08f) {
            g.y = 0.08f;
            g.vx *= 0.28f; g.vz *= 0.28f; g.vy *= 0.4f;
        }
        if (g.t >= 2.2f) explode(g);
    }
}

static void updatePose(const BfInput* in) {
    int wantCrouch = (in->keys & BF_KEY_CROUCH) != 0;
    if (wantCrouch) crouched = 1;
    else if (crouched) {
        float roof = ceilingHeight(px, pz, py);
        if (py + loco.standHeight <= roof) crouched = 0;
    }
    bodyHeight = crouched ? loco.crouchHeight : loco.standHeight;
    eyeHeight = crouched ? loco.crouchEye : loco.eyeHeight;
}

static void updatePlayer(float dt, const BfInput* in) {
    yaw -= in->mouseDX * loco.lookSensitivity;
    pitch -= in->mouseDY * loco.lookSensitivity;
    pitch = clampf(pitch, -loco.pitchLimit, loco.pitchLimit);
    pitch = clampf(pitch + viewRecoil, -loco.pitchLimit, loco.pitchLimit);
    viewRecoil *= powf(0.0005f, dt);
    if (fabsf(viewRecoil) < 1e-4f) viewRecoil = 0.f;

    lastHit += dt;
    if (lastHit > 4.f && playerHp < 100.f && playerHp > 0.f)
        playerHp = clampf(playerHp + 18.f * dt, 0.f, 100.f);

    V3 fwd = { -sinf(yaw), 0, -cosf(yaw) };
    V3 right = { cosf(yaw), 0, -sinf(yaw) };
    float mx = 0, mz = 0;
    if (in->keys & BF_KEY_W) { mx += fwd.x; mz += fwd.z; }
    if (in->keys & BF_KEY_S) { mx -= fwd.x; mz -= fwd.z; }
    if (in->keys & BF_KEY_D) { mx += right.x; mz += right.z; }
    if (in->keys & BF_KEY_A) { mx -= right.x; mz -= right.z; }
    moving = (mx != 0.f || mz != 0.f);
    if (moving) { float l = horiz(mx, mz); mx /= l; mz /= l; }
    updatePose(in);
    sprinting = (in->keys & BF_KEY_SHIFT) && moving && !crouched;
    float speed = crouched ? loco.crouchSpeed : (sprinting ? loco.sprintSpeed : loco.walkSpeed);
    slide(px, pz, mx * speed * dt, mz * speed * dt, loco.radius, py, loco.radius, loco.stepOffset, bodyHeight, loco.footSkin);
    float support = groundHeight(px, pz, py);
    if ((in->keys & BF_KEY_SPACE) && onGround) { vy = loco.jumpSpeed; onGround = 0; }
    if (onGround && support < py - loco.dropDistance) { onGround = 0; vy = 0.f; }
    if (!onGround) {
        py += vy * dt;
        vy -= loco.gravity * dt;
        if (py <= support) { py = support; vy = 0.f; onGround = 1; }
    } else {
        py = support;
        vy = 0.f;
    }
    float roof = ceilingHeight(px, pz, py);
    if (py > roof - bodyHeight) { py = roof - bodyHeight; if (vy > 0.f) vy = 0.f; }
    if (!armed()) aimOn = 0;
    int oid = opticsFor(weapon);
    int adsActive = aimOn && armed();
    float fovTarget = 74.f;
    if (adsActive && oid >= 1) fovTarget = OPTICS[oid].fov;
    else if (adsActive && oid == 0) fovTarget = 74.f;
    else if (adsActive) fovTarget = WEAPONS[weapon].zoomFov;
    float k = 1.f - powf(0.7f, dt * 60.f);
    fov = lerpf(fov, fovTarget, k);

    fireCd -= dt;
    if (fireCd < 0.f) fireCd = 0.f;
    punchCd -= dt;
    if (in->fireHeld && armed() && WEAPONS[weapon].automatic) firePlayer();
    if ((in->actions & BF_ACT_FIRE) && armed() && !WEAPONS[weapon].automatic) firePlayer();
    if ((in->actions & BF_ACT_FIRE) && !armed()) melee();

    if (reloading) {
        reloadT -= dt;
        if (reloadT <= 0.f) {
            int need = WEAPONS[weapon].mag - ammo[weapon];
            int take = need < reserve[weapon] ? need : reserve[weapon];
            ammo[weapon] += take;
            reserve[weapon] -= take;
            reloading = 0;
            reloadT = 0;
        }
    }
}

static void doActions(const BfInput* in) {
    if (in->actions & BF_ACT_AIM) aimOn = !aimOn;
    if (in->actions & BF_ACT_SLOT0) { slot = 0; setWeapon(slots[0]); }
    if (in->actions & BF_ACT_SLOT1) { slot = 1; setWeapon(slots[1]); }
    if (in->actions & BF_ACT_RELOAD) {
        if (armed() && !reloading && ammo[weapon] < WEAPONS[weapon].mag && reserve[weapon] > 0) {
            reloading = 1;
            reloadT = WEAPONS[weapon].reload;
        }
    }
    if (in->actions & BF_ACT_PICKUP) tryPickup();
    if (in->actions & BF_ACT_MED) useItem(BF_ITEM_MED);
    if (in->actions & BF_ACT_AMMO) useItem(BF_ITEM_AMMO);
    if (in->actions & BF_ACT_SIGHT) useItem(BF_ITEM_SIGHT);
    if (in->actions & BF_ACT_GRENADE) throwNade();
}

static void checkEnd(float dt) {
    if (mapId == BF_MAP_ASSAULT) {
        assaultTime -= dt;
        assaultWaveT -= dt;
        if (assaultTime <= 0.f) {
            assaultTime = 0.f;
            state = BF_STATE_WIN;
            return;
        }
        if (assaultWaveT <= 0.f) {
            assaultWave++;
            int alive = countAlive();
            int n = 2 + assaultWave / 2;
            if (n > 6) n = 6;
            n -= alive;
            if (n < 1) n = 1;
            spawnAssault(n);
            assaultWaveT = fmaxf(7.f, 15.f - assaultWave * 0.7f);
            note(BF_NOTE_WAVE, assaultWave, 0);
        }
    } else if (enemyN > 0 && countAlive() == 0) {
        state = BF_STATE_WIN;
    }
}

extern "C" {

int bf_frame_size(void) { return (int)sizeof(BfFrame); }
int bf_actor_size(void) { return (int)sizeof(BfActor); }
int bf_solid_size(void) { return (int)sizeof(BfSolid); }
int bf_event_size(void) { return (int)sizeof(BfEvent); }
int bf_input_size(void) { return (int)sizeof(BfInput); }

void bf_set_town_solids(const BfSolid* src, int n) {
    townMode = src && n > 0;
    townN = 0;
    if (!townMode) return;
    if (n > MAX_SOLID) n = MAX_SOLID;
    memcpy(townSolids, src, sizeof(BfSolid) * (size_t)n);
    townN = n;
}

void bf_set_locomotion(const BfLocomotion* tune) {
    if (!tune) return;
    loco.walkSpeed = keepPositive(tune->walkSpeed, 5.2f);
    loco.sprintSpeed = keepPositive(tune->sprintSpeed, 8.2f);
    loco.crouchSpeed = keepPositive(tune->crouchSpeed, 2.6f);
    loco.jumpSpeed = keepPositive(tune->jumpSpeed, 6.5f);
    loco.gravity = keepPositive(tune->gravity, 16.f);
    loco.radius = keepPositive(tune->radius, 0.5f);
    loco.stepOffset = keepPositive(tune->stepOffset, 0.45f);
    loco.slopeDegrees = keepPositive(tune->slopeDegrees, 45.f);
    loco.standHeight = keepPositive(tune->standHeight, 1.85f);
    loco.crouchHeight = keepPositive(tune->crouchHeight, 1.2f);
    loco.eyeHeight = keepPositive(tune->eyeHeight, 1.7f);
    loco.crouchEye = keepPositive(tune->crouchEye, 1.1f);
    loco.lookSensitivity = keepPositive(tune->lookSensitivity, 0.0022f);
    loco.pitchLimit = keepPositive(tune->pitchLimit, 1.45f);
    loco.dropDistance = keepPositive(tune->dropDistance, 0.4f);
    loco.footSkin = keepPositive(tune->footSkin, 0.08f);
    if (!crouched) {
        bodyHeight = loco.standHeight;
        eyeHeight = loco.eyeHeight;
    }
}

float bf_player_eye(void) {
    return eyeHeight > 0.f ? eyeHeight : loco.eyeHeight;
}

void bf_set_data_dir(const char* utf8Dir) {
    dataDir[0] = 0;
    if (!utf8Dir) return;
    strncpy(dataDir, utf8Dir, sizeof(dataDir) - 1);
    dataDir[sizeof(dataDir) - 1] = 0;
    for (char* p = dataDir; *p; ++p) if (*p == '\\') *p = '/';
}

void bf_start(int map, int minutes, unsigned seed, int gun0, int gun1) {
    memset(solids, 0, sizeof(solids));
    memset(enemies, 0, sizeof(enemies));
    memset(allies, 0, sizeof(allies));
    memset(loots, 0, sizeof(loots));
    memset(nades, 0, sizeof(nades));
    memset(ammo, 0, sizeof(ammo));
    memset(reserve, 0, sizeof(reserve));
    solidN = 0;
    enemyN = 0;
    evN = 0;
    if (map < 0 || map > 2) map = 0;
    mapId = map;
    epoch++;
    startSeed = seed ? seed : 1u;
    rng.s = startSeed;
    startGun0 = gun0;
    startGun1 = gun1;
    assaultMinutes = minutes < 1 ? 3 : minutes;
    if (mapId == BF_MAP_MAZE) { bound = 30.f; spawnR = 24.f; playerZ0 = 0.f; }
    else if (mapId == BF_MAP_RUINS) { bound = 90.f; spawnR = 70.f; playerZ0 = 0.f; }
    else { bound = 22.f; spawnR = 18.f; playerZ0 = -7.f; }

    px = 0; py = 0; pz = playerZ0;
    yaw = mapId == BF_MAP_ASSAULT ? PI : 0.f;
    pitch = 0; vy = 0; onGround = 1;
    crouched = 0;
    bodyHeight = loco.standHeight;
    eyeHeight = loco.eyeHeight;
    playerHp = 100.f;
    fov = 74.f; viewRecoil = 0; fireCd = 0; reloadT = 0; lastHit = 999.f; punchCd = 0;
    hurt = 0; hitmarkT = 0; hitmark = 0; noticeT = 0; noticeCode = 0;
    sprinting = 0; moving = 0; aimOn = 0; reloading = 0;
    kills = 0; score = 0;
    slots[0] = slots[1] = -1;
    slot = 0;
    weapon = -1;
    for (int i = 0; i < NW; i++) opticsOn[i] = -1;
    invMed = invAmmo = invSight = 0;
    nadeCount = 2; nadeCd = 0;
    assaultTime = 0; assaultWave = 0; assaultWaveT = 0;
    state = BF_STATE_PLAY;

    int useTown = mapId == BF_MAP_MAZE && townMode && townN > 0;
    if (useTown) {
        bound = 400.f;
        spawnR = 160.f;
        px = 0.f;
        py = 1.5f;
        pz = 108.f;
        memcpy(solids, townSolids, sizeof(BfSolid) * (size_t)townN);
        solidN = townN;
    } else if (mapId == BF_MAP_MAZE) buildMaze();
    else if (mapId == BF_MAP_RUINS) buildRuins();
    else buildAssault();

    float offs[2][2] = { { -2.2f, 2.2f }, { 2.2f, -2.2f } };
    for (int i = 0; i < 2; i++) {
        allies[i].alive = 1;
        allies[i].x = px + offs[i][0];
        allies[i].z = pz + offs[i][1];
        allies[i].hp = 100.f;
        allies[i].phase = rng.range(0.f, 6.f);
        allies[i].fireCd = rng.range(0.3f, 0.8f);
    }

    if (gun0 >= 0) pickWeapon(gun0, 1);
    if (gun1 >= 0 && gun1 != gun0) pickWeapon(gun1, 1);
    if (slots[0] >= 0) { slot = 0; setWeapon(slots[0]); }
    int carried = armed();

    if (mapId == BF_MAP_ASSAULT) {
        spawnAssault(2);
        assaultTime = assaultMinutes * 60.f;
        assaultWaveT = 6.f;
    } else {
        placeCrates();
        int tiers[3] = { 4, 2, 1 };
        for (int t = 0; t < 3; t++) for (int k = 0; k < tiers[t]; k++) {
            for (int n = 0; n < 200; n++) {
                float x = townMode ? rng.range(-155.f, 155.f) : rng.range(-spawnR, spawnR);
                float z = townMode ? rng.range(-90.f, 70.f) : rng.range(-spawnR, spawnR);
                if (circleFree(x, z, 1.5f) && horiz(x - px, z - pz) > 18.f) {
                    spawnEnemy(x, z, t);
                    break;
                }
            }
        }
    }
    for (int o = 0; o < 4; o++) spawnOptic(o);
    note(BF_NOTE_INTRO, mapId, carried);
}

void bf_tick(float dt, const BfInput* in) {
    if (!in) return;
    if (dt > 0.05f) dt = 0.05f;
    if (dt < 0.f) dt = 0.f;
    if (noticeT > 0.f) noticeT -= dt;
    if (noticeT < 0.f) noticeT = 0.f;
    for (int i = 0; i < MAX_LOOT; i++) if (loots[i].on) loots[i].bob += dt * 3.f;
    if (hitmarkT > 0.f) hitmarkT -= dt;
    if (hitmarkT <= 0.f) { hitmarkT = 0.f; hitmark = 0; }
    if (hurt > 0.f) hurt -= dt / 0.09f;
    if (hurt < 0.f) hurt = 0.f;

    if (state == BF_STATE_PAUSE) {
        if (in->actions & BF_ACT_PAUSE) state = BF_STATE_PLAY;
        return;
    }
    if (state != BF_STATE_PLAY) return;
    if (in->actions & BF_ACT_PAUSE) { state = BF_STATE_PAUSE; return; }

    doActions(in);
    updatePlayer(dt, in);
    if (state != BF_STATE_PLAY) return;
    updateVision(dt);
    updateAllies(dt);
    updateEnemies(dt);
    if (state != BF_STATE_PLAY) return;
    updateNades(dt);
    if (state != BF_STATE_PLAY) return;
    checkEnd(dt);
}

void bf_get_frame(BfFrame* o) {
    if (!o) return;
    memset(o, 0, sizeof(*o));
    o->px = px; o->py = py; o->pz = pz;
    o->yaw = yaw; o->pitch = pitch; o->fov = fov; o->recoil = viewRecoil;
    o->hp = playerHp; o->maxHp = 100.f;
    o->reloadLeft = reloading ? reloadT : 0.f;
    o->assaultTime = assaultTime;
    o->hurt = hurt;
    o->hitmarkT = hitmarkT;
    o->noticeT = noticeT;
    o->weapon = weapon;
    o->slot0 = slots[0]; o->slot1 = slots[1]; o->activeSlot = slot;
    if (armed()) {
        o->mag = ammo[weapon];
        o->reserve = reserve[weapon];
        o->magSize = WEAPONS[weapon].mag;
        o->optic = opticsFor(weapon);
    } else {
        o->mag = 0; o->reserve = 0; o->magSize = 0; o->optic = -1;
    }
    o->reloading = reloading;
    o->kills = kills; o->score = score; o->enemiesAlive = countAlive();
    o->state = state;
    o->grenades = nadeCount;
    o->invMed = invMed; o->invAmmo = invAmmo; o->invSight = invSight;
    int oid = opticsFor(weapon);
    int adsActive = aimOn && armed() && state == BF_STATE_PLAY;
    if (!adsActive) o->ads = BF_ADS_HIP;
    else if (oid >= 1) o->ads = BF_ADS_SCOPE;
    else if (oid == 0) o->ads = BF_ADS_DOT;
    else o->ads = BF_ADS_IRON;
    o->hideGun = (o->ads == BF_ADS_SCOPE || o->ads == BF_ADS_DOT);
    o->moving = moving;
    o->sprinting = sprinting;
    o->noticeCode = noticeT > 0.f ? noticeCode : BF_NOTE_NONE;
    o->noticeA = noticeA; o->noticeB = noticeB;
    o->hitmark = hitmarkT > 0.f ? hitmark : 0;
    o->mapId = mapId;
    o->epoch = epoch;
    o->pickupKind = BF_PICK_NONE;
    if (state == BF_STATE_PLAY) {
        int li = nearestLoot();
        if (li >= 0) {
            int aux = loots[li].aux;
            if (aux >= BF_LOOT_GUN0 && aux < BF_LOOT_GUN0 + NW) {
                int wi = aux - BF_LOOT_GUN0;
                o->pickupKind = BF_PICK_GUN;
                o->pickupAux = wi;
                o->pickupFlags = (loots[li].perm ? 1 : 0) | (activeHas(wi) ? 2 : 0);
            } else if (aux >= BF_LOOT_OPTIC0 && aux < BF_LOOT_OPTIC0 + 4) {
                int id = aux - BF_LOOT_OPTIC0;
                o->pickupKind = BF_PICK_OPTIC;
                o->pickupAux = id;
                int can = weapon >= 0 && opticCan(weapon, id);
                int already = can && opticsFor(weapon) == id;
                o->pickupFlags = (can ? 1 : 0) | (already ? 2 : 0);
            } else {
                o->pickupKind = BF_PICK_ITEM;
                o->pickupAux = aux == BF_LOOT_MED ? BF_ITEM_MED : aux == BF_LOOT_AMMO ? BF_ITEM_AMMO : BF_ITEM_SIGHT;
                int cap = o->pickupAux == BF_ITEM_MED ? 6 : o->pickupAux == BF_ITEM_AMMO ? 5 : 1;
                int have = o->pickupAux == BF_ITEM_MED ? invMed : o->pickupAux == BF_ITEM_AMMO ? invAmmo : invSight;
                o->pickupFlags = have >= cap ? 1 : 0;
            }
        }
    }
}

int bf_solid_count(void) { return solidN; }

int bf_copy_solids(BfSolid* dst, int cap) {
    if (!dst || cap <= 0) return 0;
    int n = solidN < cap ? solidN : cap;
    memcpy(dst, solids, sizeof(BfSolid) * n);
    return n;
}

int bf_actor_count(void) {
    int n = enemyN + 2;
    for (int i = 0; i < MAX_LOOT; i++) if (loots[i].on) n++;
    for (int i = 0; i < MAX_NADE; i++) if (nades[i].on) n++;
    return n;
}

int bf_copy_actors(BfActor* dst, int cap) {
    if (!dst || cap <= 0) return 0;
    int n = 0;
    for (int i = 0; i < enemyN && n < cap; i++) {
        BfActor a;
        memset(&a, 0, sizeof(a));
        a.id = i;
        a.kind = BF_ACTOR_ENEMY;
        a.x = enemies[i].x; a.y = 0; a.z = enemies[i].z;
        a.hp = enemies[i].hp; a.maxHp = enemies[i].maxHp; a.phase = enemies[i].phase;
        a.aux = enemies[i].tier;
        a.flags = (enemies[i].dead ? BF_FLAG_DEAD : 0) | (enemies[i].seen > 0.15f ? BF_FLAG_SEEN : 0);
        float faceX = px, faceZ = pz;
        if (enemies[i].alert <= 0.5f) { faceX = enemies[i].tx; faceZ = enemies[i].tz; }
        a.yaw = atan2f(faceX - enemies[i].x, faceZ - enemies[i].z);
        dst[n++] = a;
    }
    for (int i = 0; i < 2 && n < cap; i++) {
        BfActor a;
        memset(&a, 0, sizeof(a));
        a.id = 100 + i;
        a.kind = BF_ACTOR_ALLY;
        a.x = allies[i].x; a.y = 0; a.z = allies[i].z; a.yaw = allies[i].yaw;
        a.hp = allies[i].hp; a.maxHp = 100.f; a.phase = allies[i].phase;
        a.aux = i;
        a.flags = allies[i].alive ? 0 : BF_FLAG_DEAD;
        dst[n++] = a;
    }
    for (int i = 0; i < MAX_LOOT && n < cap; i++) if (loots[i].on) {
        BfActor a;
        memset(&a, 0, sizeof(a));
        a.id = 1000 + i;
        a.kind = BF_ACTOR_LOOT;
        a.x = loots[i].x;
        a.y = sinf(loots[i].bob) * 0.03f;
        a.z = loots[i].z;
        a.aux = loots[i].aux;
        a.flags = loots[i].perm ? BF_FLAG_PERM : 0;
        dst[n++] = a;
    }
    for (int i = 0; i < MAX_NADE && n < cap; i++) if (nades[i].on) {
        BfActor a;
        memset(&a, 0, sizeof(a));
        a.id = 2000 + i;
        a.kind = BF_ACTOR_NADE;
        a.x = nades[i].x; a.y = nades[i].y; a.z = nades[i].z;
        dst[n++] = a;
    }
    return n;
}

int bf_copy_events(BfEvent* dst, int cap) {
    if (!dst || cap <= 0) return 0;
    int n = evN < cap ? evN : cap;
    if (n > 0) memcpy(dst, evq, sizeof(BfEvent) * n);
    if (n < evN) memmove(evq, evq + n, sizeof(BfEvent) * (evN - n));
    evN -= n;
    return n;
}

} /* extern C */

#ifdef BF_STANDALONE
int main() {
    int failed = 0;
    if (bf_frame_size() != (int)sizeof(BfFrame)) { printf("frame size mismatch\n"); failed++; }
    bf_start(BF_MAP_MAZE, 3, 1u, -1, -1);
    BfFrame f;
    bf_get_frame(&f);
    if (bf_solid_count() < 20) { printf("maze solids %d\n", bf_solid_count()); failed++; }
    if (f.enemiesAlive < 5) { printf("enemies %d\n", f.enemiesAlive); failed++; }
    if (f.weapon != -1) { printf("expected unarmed\n"); failed++; }
    BfInput in;
    memset(&in, 0, sizeof(in));
    in.keys = BF_KEY_W;
    for (int i = 0; i < 60; i++) bf_tick(1.f / 60.f, &in);
    bf_get_frame(&f);
    if (f.pz > -2.f) { printf("did not move forward pz=%f\n", f.pz); failed++; }
    bf_start(BF_MAP_ASSAULT, 3, 2u, 0, 1);
    bf_get_frame(&f);
    if (f.weapon != 0 || f.mag != 30) { printf("loadout weapon %d mag %d\n", f.weapon, f.mag); failed++; }
    if (f.slot1 != 1) { printf("slot1 %d\n", f.slot1); failed++; }
    in.actions = BF_ACT_FIRE;
    in.fireHeld = 1;
    bf_tick(1.f / 60.f, &in);
    bf_get_frame(&f);
    if (f.mag != 29) { printf("did not fire mag %d\n", f.mag); failed++; }
    BfEvent ev[64];
    int ne = bf_copy_events(ev, 64);
    if (ne < 1) { printf("no events\n"); failed++; }
    printf("bfsim %s  solids=%d actors=%d events=%d pz=%.2f\n",
           failed ? "FAILED" : "ok", bf_solid_count(), bf_actor_count(), ne, f.pz);
    return failed ? 1 : 0;
}
#endif
