using UnityEngine;
using Battlefield3D.Combat;

namespace Battlefield3D.Core
{
    /// <summary>
    /// 轻量级战局上下文缓存：集中持有玩家、相机、地形、背包、HUD 与大地图引用，
    /// 彻底消除所有 Update() 热循环中的 FindObjectOfType / FindAnyObjectByType / Camera.main 全局查找与 GC 分配。
    /// </summary>
    public static class MatchContext
    {
        public static PerspectiveController PlayerPerspective { get; private set; }
        public static WeaponController PlayerWeapons { get; private set; }
        public static HealthComponent PlayerHealth { get; private set; }
        public static CombatHud Hud { get; private set; }
        public static TacticalFullMap FullMap { get; private set; }
        public static Terrain ActiveTerrain { get; private set; }
        public static Camera ActiveCamera { get; private set; }

        public static Transform PlayerTransform => PlayerPerspective ? PlayerPerspective.transform : null;
        public static bool IsFullMapOpen => (FullMap && FullMap.IsOpen) || (Hud && Hud.IsFullMapOpen);

        public static void RegisterPlayer(PerspectiveController persp)
        {
            PlayerPerspective = persp;
            if (!persp) return;
            PlayerWeapons = persp.GetComponent<WeaponController>();
            PlayerHealth = persp.GetComponent<HealthComponent>();
            Hud = persp.GetComponent<CombatHud>();
        }

        public static HealthComponent GetPlayerHealth()
        {
            if (PlayerHealth) return PlayerHealth;
            if (PlayerPerspective) PlayerHealth = PlayerPerspective.GetComponent<HealthComponent>();
            return PlayerHealth;
        }

        public static void RegisterHud(CombatHud hud) => Hud = hud;
        public static void RegisterFullMap(TacticalFullMap map) => FullMap = map;
        public static void RegisterTerrain(Terrain t) => ActiveTerrain = t;
        public static void RegisterCamera(Camera c) => ActiveCamera = c;

        public static Camera GetCamera()
        {
            if (PlayerPerspective && PlayerPerspective.ActiveCamera) return PlayerPerspective.ActiveCamera;
            if (ActiveCamera) return ActiveCamera;
            ActiveCamera = Camera.main;
            return ActiveCamera;
        }

        public static Terrain GetTerrain()
        {
            if (ActiveTerrain) return ActiveTerrain;
            ActiveTerrain = Object.FindAnyObjectByType<Terrain>();
            return ActiveTerrain;
        }

        public static void Clear()
        {
            PlayerPerspective = null;
            PlayerWeapons = null;
            PlayerHealth = null;
            Hud = null;
            FullMap = null;
            ActiveTerrain = null;
            ActiveCamera = null;
        }
    }
}
