/* Battlefield3D simulation ABI. C++ owns the match; Unity only renders it.
   All coordinates are the original Three.js space: Y up, yaw 0 looks toward -Z. */
#pragma once

#ifdef _WIN32
#  ifdef BFSIM_BUILD
#    define BF_API __declspec(dllexport)
#  else
#    define BF_API __declspec(dllimport)
#  endif
#else
#  define BF_API
#endif

#ifdef __cplusplus
extern "C" {
#endif

enum {
    BF_MAP_MAZE = 0,
    BF_MAP_RUINS = 1,
    BF_MAP_ASSAULT = 2
};

enum {
    BF_KEY_W = 1,
    BF_KEY_A = 2,
    BF_KEY_S = 4,
    BF_KEY_D = 8,
    BF_KEY_SHIFT = 16,
    BF_KEY_SPACE = 32,
    BF_KEY_CROUCH = 64
};

enum {
    BF_ACT_RELOAD = 1,
    BF_ACT_SLOT0 = 2,
    BF_ACT_SLOT1 = 4,
    BF_ACT_PICKUP = 8,
    BF_ACT_MED = 16,
    BF_ACT_AMMO = 32,
    BF_ACT_SIGHT = 64,
    BF_ACT_GRENADE = 128,
    BF_ACT_FIRE = 256,
    BF_ACT_AIM = 512,
    BF_ACT_PAUSE = 1024
};

enum {
    BF_STATE_PLAY = 1,
    BF_STATE_DEAD = 2,
    BF_STATE_WIN = 3,
    BF_STATE_PAUSE = 4
};

enum {
    BF_NOTE_NONE = 0,
    BF_NOTE_INTRO = 1,
    BF_NOTE_PICK = 2,
    BF_NOTE_RESUPPLY = 3,
    BF_NOTE_SWITCH = 4,
    BF_NOTE_OPTIC_NEED = 5,
    BF_NOTE_OPTIC_BAD = 6,
    BF_NOTE_OPTIC_HAVE = 7,
    BF_NOTE_OPTIC_ON = 8,
    BF_NOTE_INV_FULL = 9,
    BF_NOTE_GOT_ITEM = 10,
    BF_NOTE_NO_ITEM = 11,
    BF_NOTE_HP_FULL = 12,
    BF_NOTE_HEAL = 13,
    BF_NOTE_NO_GUN = 14,
    BF_NOTE_AMMO_FULL = 15,
    BF_NOTE_AMMO = 16,
    BF_NOTE_SIGHT_BAD = 17,
    BF_NOTE_SIGHT_HAVE = 18,
    BF_NOTE_SIGHT_ON = 19,
    BF_NOTE_NADE = 20,
    BF_NOTE_ALLY = 21,
    BF_NOTE_WAVE = 22
};

enum {
    BF_PICK_NONE = 0,
    BF_PICK_GUN = 1,
    BF_PICK_OPTIC = 2,
    BF_PICK_ITEM = 3
};

enum {
    BF_ITEM_MED = 0,
    BF_ITEM_AMMO = 1,
    BF_ITEM_SIGHT = 2
};

enum {
    BF_SOLID_FENCE = 0,
    BF_SOLID_WALL = 1,
    BF_SOLID_COVER = 2,
    BF_SOLID_PROP = 3,
    BF_SOLID_BLDG = 4,
    BF_SOLID_SAND = 5,
    BF_SOLID_METAL = 6,
    BF_SOLID_RAMP = 7
};

enum {
    BF_ACTOR_ENEMY = 1,
    BF_ACTOR_ALLY = 2,
    BF_ACTOR_LOOT = 3,
    BF_ACTOR_NADE = 4
};

enum {
    BF_LOOT_MED = 1,
    BF_LOOT_AMMO = 2,
    BF_LOOT_SIGHT = 3,
    BF_LOOT_GUN0 = 10,
    BF_LOOT_OPTIC0 = 40
};

enum {
    BF_FLAG_DEAD = 1,
    BF_FLAG_PERM = 2,
    BF_FLAG_SEEN = 4
};

enum {
    BF_ADS_HIP = 0,
    BF_ADS_IRON = 1,
    BF_ADS_DOT = 2,
    BF_ADS_SCOPE = 3
};

enum {
    BF_EV_TRACER = 1,
    BF_EV_IMPACT = 2,
    BF_EV_BLOOD = 3,
    BF_EV_DMG = 4,
    BF_EV_EXPLODE = 5,
    BF_EV_GUN = 6,
    BF_EV_HURT = 7,
    BF_EV_KILL = 8
};

#pragma pack(push, 4)

typedef struct BfInput {
    float mouseDX, mouseDY;
    int keys;
    int fireHeld;
    int actions;
} BfInput;

typedef struct BfFrame {
    float px, py, pz;
    float yaw, pitch, fov, recoil;
    float hp, maxHp;
    float reloadLeft;
    float assaultTime;
    float hurt;
    float hitmarkT;
    float noticeT;
    int weapon;
    int slot0, slot1, activeSlot;
    int mag, reserve, magSize;
    int reloading;
    int kills, score, enemiesAlive;
    int state;
    int grenades;
    int invMed, invAmmo, invSight;
    int optic;
    int ads;
    int hideGun;
    int moving;
    int sprinting;
    int noticeCode, noticeA, noticeB;
    int hitmark;
    int pickupKind, pickupAux, pickupFlags;
    int mapId;
    int epoch;
} BfFrame;

/* Player capsule and feel. Defaults match the stair climb that is already tuned.
   Unity pushes this from the player prefab; zero fields keep the built-in default. */
typedef struct BfLocomotion {
    float walkSpeed;
    float sprintSpeed;
    float crouchSpeed;
    float jumpSpeed;
    float gravity;
    float radius;
    float stepOffset;
    float slopeDegrees;
    float standHeight;
    float crouchHeight;
    float eyeHeight;
    float crouchEye;
    float lookSensitivity;
    float pitchLimit;
    float dropDistance;
    float footSkin;
} BfLocomotion;

typedef struct BfSolid {
    float cx, cy, cz;
    float hx, hy, hz;
    float yaw;
    int kind;
} BfSolid;

typedef struct BfActor {
    int id;
    int kind;
    float x, y, z, yaw;
    float hp, maxHp, phase;
    int aux;
    int flags;
} BfActor;

typedef struct BfEvent {
    int type;
    float ax, ay, az;
    float bx, by, bz;
    int i0;
    float f0;
} BfEvent;

#pragma pack(pop)

BF_API int bf_frame_size(void);
BF_API int bf_actor_size(void);
BF_API int bf_solid_size(void);
BF_API int bf_event_size(void);
BF_API int bf_input_size(void);

/* Folder that holds alley.txt, block.txt and yard.txt. Call before bf_start. */
BF_API void bf_set_data_dir(const char* utf8Dir);
BF_API void bf_set_locomotion(const BfLocomotion* tune);
/* Replace the maze with these colliders. Call before bf_start. n is cleared only by a later call. */
BF_API void bf_set_town_solids(const BfSolid* src, int n);
BF_API float bf_player_eye(void);
/* gun0/gun1: weapon index, or -1 to start unarmed. assaultMinutes used on the assault map. */
BF_API void bf_start(int mapId, int assaultMinutes, unsigned seed, int gun0, int gun1);
BF_API void bf_tick(float dt, const BfInput* in);
BF_API void bf_get_frame(BfFrame* out);
BF_API int bf_solid_count(void);
BF_API int bf_copy_solids(BfSolid* dst, int cap);
BF_API int bf_actor_count(void);
BF_API int bf_copy_actors(BfActor* dst, int cap);
BF_API int bf_copy_events(BfEvent* dst, int cap);

#ifdef __cplusplus
}
#endif
