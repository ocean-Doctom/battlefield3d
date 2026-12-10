using UnityEngine;

namespace Battlefield3D.Combat
{
    public enum FireMode
    {
        FullAuto,
        SemiAuto
    }

    public enum AmmoType
    {
        None,
        Ammo556,
        Ammo762,
        Ammo9mm
    }

    public enum WeaponClass
    {
        AssaultRifle,
        SMG,
        SniperRifle
    }

    [CreateAssetMenu(fileName = "WeaponData_New", menuName = "Battlefield3D/Weapon Data")]
    public class WeaponData : ScriptableObject
    {
        [Header("基础信息")]
        public string weaponId = "m416";
        public string weaponName = "AR";
        public WeaponClass weaponClass = WeaponClass.AssaultRifle;
        public AmmoType ammoType = AmmoType.Ammo556;
        public FireMode fireMode = FireMode.FullAuto;
        public GameObject weaponPrefab;

        [Header("配件槽支持")]
        public bool supportsScope = true;
        public bool supportsMuzzle = true;
        public bool supportsGrip = true;
        public bool supportsMagazine = true;

        [Header("火力参数")]
        [Tooltip("每分钟射速 (RPM)")]
        public float fireRateRpm = 600f;
        public float damage = 28f;
        public float range = 160f;
        public int magazineSize = 30;
        public int reserveAmmo = 120;
        public float reloadTime = 2.0f;

        [Header("后坐力与散射（弹簧阻尼参数）")]
        [Tooltip("单发垂直仰角（度），M416≈0.42，UZI≈0.26")]
        public float recoilPitch = 0.42f;
        [Tooltip("单发水平随机抖动幅度（度）")]
        public float recoilYaw = 0.14f;
        [Tooltip("单发枪身后退位移（米）")]
        public float recoilKickback = 0.016f;
        [Tooltip("首枪后坐力倍率")]
        public float firstShotRecoilMultiplier = 1.15f;
        [Tooltip("开镜(ADS)后坐力衰减倍率")]
        public float adsRecoilMultiplier = 0.72f;
        [Tooltip("最大累计垂直仰角钳制（度）")]
        public float maxRecoilPitch = 4.2f;
        [Tooltip("后坐力回正速度")]
        public float recoilReturnSpeed = 16f;
        [Tooltip("后坐力响应弹性速度")]
        public float recoilSnappiness = 22f;
        [Tooltip("腰射散射角（度）")]
        public float hipSpreadAngle = 2.0f;
        [Tooltip("开镜散射角（度）")]
        public float adsSpreadAngle = 0.30f;

        [Header("开镜与持枪偏移")]
        public float adsFov = 54f;
        public float adsTransitionSpeed = 12f;
        public Vector3 hipLocalPosition = new Vector3(0.24f, -0.22f, 0.48f);
        public Vector3 tppLocalPosition = new Vector3(0f, 0f, 0f);
        public Vector3 tppLocalEuler = Vector3.zero;

        public float FireInterval => fireRateRpm > 1f ? 60f / fireRateRpm : 0.1f;
    }
}
