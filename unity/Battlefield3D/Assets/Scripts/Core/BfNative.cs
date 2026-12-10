using System;
using System.Runtime.InteropServices;

/* C ABI of native/include/bfsim.h. Field order and pack must stay identical. */

public static class Bf
{
    public const int MapMaze = 0, MapRuins = 1, MapAssault = 2;

    public const int KeyW = 1, KeyA = 2, KeyS = 4, KeyD = 8, KeyShift = 16, KeySpace = 32, KeyCrouch = 64;

    public const int ActReload = 1, ActSlot0 = 2, ActSlot1 = 4, ActPickup = 8;
    public const int ActMed = 16, ActAmmo = 32, ActSight = 64, ActGrenade = 128;
    public const int ActFire = 256, ActAim = 512, ActPause = 1024;

    public const int StatePlay = 1, StateDead = 2, StateWin = 3, StatePause = 4;

    public const int NoteIntro = 1, NotePick = 2, NoteResupply = 3, NoteSwitch = 4;
    public const int NoteOpticNeed = 5, NoteOpticBad = 6, NoteOpticHave = 7, NoteOpticOn = 8;
    public const int NoteInvFull = 9, NoteGotItem = 10, NoteNoItem = 11, NoteHpFull = 12;
    public const int NoteHeal = 13, NoteNoGun = 14, NoteAmmoFull = 15, NoteAmmo = 16;
    public const int NoteSightBad = 17, NoteSightHave = 18, NoteSightOn = 19, NoteNade = 20;
    public const int NoteAlly = 21, NoteWave = 22;

    public const int PickNone = 0, PickGun = 1, PickOptic = 2, PickItem = 3;
    public const int ItemMed = 0, ItemAmmo = 1, ItemSight = 2;

    public const int SolidFence = 0, SolidWall = 1, SolidCover = 2, SolidProp = 3;
    public const int SolidBldg = 4, SolidSand = 5, SolidMetal = 6, SolidRamp = 7;

    public const int ActorEnemy = 1, ActorAlly = 2, ActorLoot = 3, ActorNade = 4;
    public const int LootMed = 1, LootAmmo = 2, LootSight = 3, LootGun0 = 10, LootOptic0 = 40;

    public const int FlagDead = 1, FlagPerm = 2, FlagSeen = 4;
    public const int AdsHip = 0, AdsIron = 1, AdsDot = 2, AdsScope = 3;

    public const int EvTracer = 1, EvImpact = 2, EvBlood = 3, EvDmg = 4;
    public const int EvExplode = 5, EvGun = 6, EvHurt = 7, EvKill = 8;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BfInput
{
    public float mouseDX, mouseDY;
    public int keys, fireHeld, actions;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BfFrame
{
    public float px, py, pz;
    public float yaw, pitch, fov, recoil;
    public float hp, maxHp;
    public float reloadLeft;
    public float assaultTime;
    public float hurt;
    public float hitmarkT;
    public float noticeT;
    public int weapon;
    public int slot0, slot1, activeSlot;
    public int mag, reserve, magSize;
    public int reloading;
    public int kills, score, enemiesAlive;
    public int state;
    public int grenades;
    public int invMed, invAmmo, invSight;
    public int optic;
    public int ads;
    public int hideGun;
    public int moving;
    public int sprinting;
    public int noticeCode, noticeA, noticeB;
    public int hitmark;
    public int pickupKind, pickupAux, pickupFlags;
    public int mapId;
    public int epoch;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BfLocomotion
{
    public float walkSpeed, sprintSpeed, crouchSpeed;
    public float jumpSpeed, gravity;
    public float radius, stepOffset, slopeDegrees;
    public float standHeight, crouchHeight, eyeHeight, crouchEye;
    public float lookSensitivity, pitchLimit;
    public float dropDistance, footSkin;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BfSolid
{
    public float cx, cy, cz, hx, hy, hz, yaw;
    public int kind;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BfActor
{
    public int id, kind;
    public float x, y, z, yaw, hp, maxHp, phase;
    public int aux, flags;
}

[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct BfEvent
{
    public int type;
    public float ax, ay, az, bx, by, bz;
    public int i0;
    public float f0;
}

public static class BfNative
{
    const string Dll = "bfsim_v2";

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int bf_frame_size();
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int bf_actor_size();
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int bf_solid_size();
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int bf_event_size();
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int bf_input_size();
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void bf_set_data_dir(string utf8Dir);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void bf_set_locomotion(ref BfLocomotion tune);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void bf_set_town_solids(BfSolid[] src, int n);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern float bf_player_eye();
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void bf_start(int mapId, int assaultMinutes, uint seed, int gun0, int gun1);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void bf_tick(float dt, ref BfInput input);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern void bf_get_frame(out BfFrame frame);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int bf_solid_count();
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int bf_copy_solids([Out] BfSolid[] dst, int cap);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int bf_actor_count();
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int bf_copy_actors([Out] BfActor[] dst, int cap);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] public static extern int bf_copy_events([Out] BfEvent[] dst, int cap);
}
