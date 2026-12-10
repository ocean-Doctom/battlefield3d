using System.Collections.Generic;
using UnityEngine;
using Battlefield3D.Core;

namespace Battlefield3D.Combat
{
    public enum ItemCategory
    {
        Weapon,
        Ammo,
        Helmet,
        Vest,
        Backpack,
        Attachment,
        Medical,
        Boost,
        Throwable
    }

    public enum AttachmentSlot
    {
        None,
        Scope,
        Muzzle,
        Grip,
        Magazine
    }

    public class LootItemDef
    {
        public string id;
        public string displayName;
        public string shortTag;
        public string description;
        public ItemCategory category;
        public int tier; // 1 = 普通, 2 = 精良, 3 = 稀有/空投级
        public float unitWeight;
        public int maxStack = 1;
        public Color badgeColor = new Color(0.75f, 0.80f, 0.86f, 1f);

        // 武器 / 弹药
        public AmmoType ammoType = AmmoType.None;
        public string weaponId;

        // 配件
        public AttachmentSlot attachmentSlot = AttachmentSlot.None;
        public float adsFovOverride;      // > 0 时覆盖开镜 FOV（红点/2x/4x/8x）
        public float recoilMult = 1f;     // 后坐力倍率 (<1 降低后坐力)
        public float spreadMult = 1f;     // 散射倍率 (<1 提高精度)
        public float adsSpeedMult = 1f;   // 开镜速度倍率 (>1 更快)
        public int magBonus;              // 扩容弹容加成
        public float reloadTimeMult = 1f; // 换弹时间倍率 (<1 更快)
        public float noiseMult = 1f;      // 枪声传播倍率 (<1 消音)

        // 防具 / 背包
        public float armorReduction;      // 减伤比例 (0.15 ~ 0.40)
        public float maxDurability;       // 最大耐久
        public float bonusCapacity;       // 背包/防弹衣提供的额外容量

        // 医疗 / 能量
        public float healAmount;
        public float healCap = 100f;      // 绷带/急救包最高回复到 75，医疗箱 100
        public float boostAmount;
        public float useTime = 2.5f;
    }

    /// <summary>
    /// PUBG 风格全物品与武器图鉴：
    /// - 统一定义武器、弹药、1~3级防具/背包、4类武器配件、医疗/能量补给
    /// - 运行时自动基于 Assets/Resources/Guns/*.obj + uv_palette.png 构造标准化武器预制体（零 MeshCollider、哑光质感）
    /// </summary>
    public static class LootCatalog
    {
        static bool initialized;
        static readonly Dictionary<string, LootItemDef> Items = new Dictionary<string, LootItemDef>();
        static readonly Dictionary<string, WeaponData> Weapons = new Dictionary<string, WeaponData>();
        static readonly Dictionary<string, GameObject> RuntimeWeaponPrefabs = new Dictionary<string, GameObject>();
        static Material sharedGunPaletteMat;
        static Transform prefabCacheRoot;

        static readonly Color ColCommon = new Color(0.68f, 0.74f, 0.80f, 1f);
        static readonly Color ColUncommon = new Color(0.18f, 0.86f, 0.56f, 1f);
        static readonly Color ColRare = new Color(0.28f, 0.68f, 1.00f, 1f);
        static readonly Color ColEpic = new Color(0.98f, 0.78f, 0.22f, 1f);
        static readonly Color ColAmmo556 = new Color(0.36f, 0.86f, 0.44f, 1f);
        static readonly Color ColAmmo762 = new Color(0.94f, 0.62f, 0.24f, 1f);
        static readonly Color ColAmmo9mm = new Color(0.92f, 0.84f, 0.34f, 1f);
        static readonly Color ColMed = new Color(0.94f, 0.36f, 0.36f, 1f);
        static readonly Color ColBoost = new Color(0.28f, 0.82f, 0.96f, 1f);

        public static void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;
            Items.Clear();
            Weapons.Clear();
            RegisterAllWeapons();
            RegisterAllAmmo();
            RegisterAllGear();
            RegisterAllAttachments();
            RegisterAllConsumables();
        }

        public static LootItemDef GetItem(string id)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(id)) return null;
            return Items.TryGetValue(id, out var def) ? def : null;
        }

        public static WeaponData GetWeapon(string weaponId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(weaponId)) return null;
            if (Weapons.TryGetValue(weaponId, out var data))
            {
                EnsureWeaponPrefab(data);
                return data;
            }
            return null;
        }

        public static IEnumerable<LootItemDef> AllItems
        {
            get
            {
                EnsureInitialized();
                return Items.Values;
            }
        }

        public static string GetAmmoItemId(AmmoType ammo)
        {
            switch (ammo)
            {
                case AmmoType.Ammo556: return "ammo_556";
                case AmmoType.Ammo762: return "ammo_762";
                case AmmoType.Ammo9mm: return "ammo_9mm";
                default: return null;
            }
        }

        public static string GetAmmoLabel(AmmoType ammo)
        {
            switch (ammo)
            {
                case AmmoType.Ammo556: return "5.56mm";
                case AmmoType.Ammo762: return "7.62mm";
                case AmmoType.Ammo9mm: return "9mm";
                default: return "--";
            }
        }

        public static string GetAttachmentSlotLabel(AttachmentSlot slot)
        {
            switch (slot)
            {
                case AttachmentSlot.Scope: return "瞄具";
                case AttachmentSlot.Muzzle: return "枪口";
                case AttachmentSlot.Grip: return "握把";
                case AttachmentSlot.Magazine: return "弹匣";
                default: return "配件";
            }
        }

        public static Color GetTierColor(int tier)
        {
            if (tier >= 3) return ColEpic;
            if (tier == 2) return ColRare;
            return ColCommon;
        }

        static void Register(LootItemDef def)
        {
            Items[def.id] = def;
        }

        static void RegisterAllWeapons()
        {
            AddWeapon("m416", "M416 突击步枪", "AR", WeaponClass.AssaultRifle, AmmoType.Ammo556, FireMode.FullAuto,
                rpm: 650f, dmg: 29f, range: 175f, mag: 30, reload: 2.1f,
                rPitch: 0.42f, rYaw: 0.14f, kick: 0.016f, hipSpread: 2.0f, adsSpread: 0.28f, adsFov: 56f,
                hipPos: new Vector3(0.24f, -0.22f, 0.46f), tier: 2, grip: true);

            AddWeapon("scarl", "SCAR-L 突击步枪", "AR", WeaponClass.AssaultRifle, AmmoType.Ammo556, FireMode.FullAuto,
                rpm: 600f, dmg: 30f, range: 170f, mag: 30, reload: 2.2f,
                rPitch: 0.38f, rYaw: 0.13f, kick: 0.015f, hipSpread: 1.9f, adsSpread: 0.26f, adsFov: 56f,
                hipPos: new Vector3(0.24f, -0.22f, 0.46f), tier: 2, grip: true);

            AddWeapon("groza", "Groza 突击步枪", "AR", WeaponClass.AssaultRifle, AmmoType.Ammo762, FireMode.FullAuto,
                rpm: 720f, dmg: 35f, range: 165f, mag: 30, reload: 2.3f,
                rPitch: 0.50f, rYaw: 0.18f, kick: 0.018f, hipSpread: 2.2f, adsSpread: 0.32f, adsFov: 56f,
                hipPos: new Vector3(0.23f, -0.21f, 0.44f), tier: 3, grip: false);

            AddWeapon("ump45", "UMP45 冲锋枪", "SMG", WeaponClass.SMG, AmmoType.Ammo9mm, FireMode.FullAuto,
                rpm: 660f, dmg: 25f, range: 120f, mag: 25, reload: 1.8f,
                rPitch: 0.30f, rYaw: 0.12f, kick: 0.012f, hipSpread: 1.5f, adsSpread: 0.30f, adsFov: 58f,
                hipPos: new Vector3(0.22f, -0.21f, 0.44f), tier: 1, grip: true);

            AddWeapon("uzi", "Micro UZI 冲锋枪", "SMG", WeaponClass.SMG, AmmoType.Ammo9mm, FireMode.FullAuto,
                rpm: 900f, dmg: 20f, range: 95f, mag: 25, reload: 1.5f,
                rPitch: 0.24f, rYaw: 0.16f, kick: 0.010f, hipSpread: 1.35f, adsSpread: 0.34f, adsFov: 60f,
                hipPos: new Vector3(0.22f, -0.20f, 0.42f), tier: 1, grip: false);

            AddWeapon("p90", "P90 战术冲锋枪", "SMG", WeaponClass.SMG, AmmoType.Ammo9mm, FireMode.FullAuto,
                rpm: 850f, dmg: 23f, range: 130f, mag: 40, reload: 2.0f,
                rPitch: 0.28f, rYaw: 0.13f, kick: 0.011f, hipSpread: 1.45f, adsSpread: 0.28f, adsFov: 56f,
                hipPos: new Vector3(0.22f, -0.20f, 0.43f), tier: 2, grip: false);

            AddWeapon("kar98k", "Kar98k 栓动狙击枪", "SR", WeaponClass.SniperRifle, AmmoType.Ammo762, FireMode.SemiAuto,
                rpm: 52f, dmg: 78f, range: 280f, mag: 5, reload: 2.8f,
                rPitch: 1.25f, rYaw: 0.12f, kick: 0.032f, hipSpread: 3.4f, adsSpread: 0.08f, adsFov: 44f,
                hipPos: new Vector3(0.24f, -0.22f, 0.48f), tier: 2, grip: false);

            AddWeapon("awm", "AWM 狙击步枪", "SR", WeaponClass.SniperRifle, AmmoType.Ammo762, FireMode.SemiAuto,
                rpm: 44f, dmg: 105f, range: 340f, mag: 5, reload: 3.0f,
                rPitch: 1.55f, rYaw: 0.14f, kick: 0.038f, hipSpread: 3.8f, adsSpread: 0.05f, adsFov: 40f,
                hipPos: new Vector3(0.24f, -0.22f, 0.50f), tier: 3, grip: false);
        }

        static void AddWeapon(
            string id, string name, string tag, WeaponClass cls, AmmoType ammo, FireMode mode,
            float rpm, float dmg, float range, int mag, float reload,
            float rPitch, float rYaw, float kick, float hipSpread, float adsSpread, float adsFov,
            Vector3 hipPos, int tier, bool grip)
        {
            var data = ScriptableObject.CreateInstance<WeaponData>();
            data.name = "WeaponData_" + id;
            data.weaponId = id;
            data.weaponName = name;
            data.weaponClass = cls;
            data.ammoType = ammo;
            data.fireMode = mode;
            data.fireRateRpm = rpm;
            data.damage = dmg;
            data.range = range;
            data.magazineSize = mag;
            data.reserveAmmo = 0; // PUBG 模式：备弹全部来自背包弹药池
            data.reloadTime = reload;
            data.recoilPitch = rPitch;
            data.recoilYaw = rYaw;
            data.recoilKickback = kick;
            data.firstShotRecoilMultiplier = 1.15f;
            data.adsRecoilMultiplier = 0.72f;
            data.maxRecoilPitch = cls == WeaponClass.SniperRifle ? 6.0f : 4.2f;
            data.recoilReturnSpeed = 16f;
            data.recoilSnappiness = 22f;
            data.hipSpreadAngle = hipSpread;
            data.adsSpreadAngle = adsSpread;
            data.adsFov = adsFov;
            data.adsTransitionSpeed = 12f;
            data.hipLocalPosition = hipPos;
            data.supportsScope = true;
            data.supportsMuzzle = true;
            data.supportsGrip = grip;
            data.supportsMagazine = cls != WeaponClass.SniperRifle;
            Weapons[id] = data;

            Register(new LootItemDef
            {
                id = "wpn_" + id,
                displayName = name,
                shortTag = tag,
                description = $"{GetAmmoLabel(ammo)} · 伤害 {dmg:0} · 弹容 {mag}",
                category = ItemCategory.Weapon,
                tier = tier,
                unitWeight = 0f, // 武器装备在槽位不占背包容量
                maxStack = 1,
                ammoType = ammo,
                weaponId = id,
                badgeColor = GetTierColor(tier)
            });
        }

        static void RegisterAllAmmo()
        {
            Register(new LootItemDef
            {
                id = "ammo_556",
                displayName = "5.56mm 子弹",
                shortTag = "5.56",
                description = "适用于 M416 / SCAR-L",
                category = ItemCategory.Ammo,
                tier = 1,
                unitWeight = 0.5f,
                maxStack = 300,
                ammoType = AmmoType.Ammo556,
                badgeColor = ColAmmo556
            });
            Register(new LootItemDef
            {
                id = "ammo_762",
                displayName = "7.62mm 子弹",
                shortTag = "7.62",
                description = "适用于 Groza / Kar98k / AWM",
                category = ItemCategory.Ammo,
                tier = 1,
                unitWeight = 0.7f,
                maxStack = 240,
                ammoType = AmmoType.Ammo762,
                badgeColor = ColAmmo762
            });
            Register(new LootItemDef
            {
                id = "ammo_9mm",
                displayName = "9mm 子弹",
                shortTag = "9MM",
                description = "适用于 UMP45 / UZI / P90",
                category = ItemCategory.Ammo,
                tier = 1,
                unitWeight = 0.35f,
                maxStack = 360,
                ammoType = AmmoType.Ammo9mm,
                badgeColor = ColAmmo9mm
            });
        }

        static void RegisterAllGear()
        {
            Register(new LootItemDef
            {
                id = "helmet_1", displayName = "摩托车头盔 (1级)", shortTag = "Lv.1头",
                description = "减伤 12% · 耐久 80", category = ItemCategory.Helmet, tier = 1,
                unitWeight = 0f, armorReduction = 0.12f, maxDurability = 80f, badgeColor = ColCommon
            });
            Register(new LootItemDef
            {
                id = "helmet_2", displayName = "军用头盔 (2级)", shortTag = "Lv.2头",
                description = "减伤 20% · 耐久 150", category = ItemCategory.Helmet, tier = 2,
                unitWeight = 0f, armorReduction = 0.20f, maxDurability = 150f, badgeColor = ColRare
            });
            Register(new LootItemDef
            {
                id = "helmet_3", displayName = "特种部队头盔 (3级)", shortTag = "Lv.3头",
                description = "减伤 30% · 耐久 230", category = ItemCategory.Helmet, tier = 3,
                unitWeight = 0f, armorReduction = 0.30f, maxDurability = 230f, badgeColor = ColEpic
            });

            Register(new LootItemDef
            {
                id = "vest_1", displayName = "警用防弹衣 (1级)", shortTag = "Lv.1甲",
                description = "减伤 18% · 耐久 200 · 容量+50", category = ItemCategory.Vest, tier = 1,
                unitWeight = 0f, armorReduction = 0.18f, maxDurability = 200f, bonusCapacity = 50f, badgeColor = ColCommon
            });
            Register(new LootItemDef
            {
                id = "vest_2", displayName = "警用防弹衣 (2级)", shortTag = "Lv.2甲",
                description = "减伤 28% · 耐久 220 · 容量+50", category = ItemCategory.Vest, tier = 2,
                unitWeight = 0f, armorReduction = 0.28f, maxDurability = 220f, bonusCapacity = 50f, badgeColor = ColRare
            });
            Register(new LootItemDef
            {
                id = "vest_3", displayName = "军用防弹衣 (3级)", shortTag = "Lv.3甲",
                description = "减伤 38% · 耐久 250 · 容量+50", category = ItemCategory.Vest, tier = 3,
                unitWeight = 0f, armorReduction = 0.38f, maxDurability = 250f, bonusCapacity = 50f, badgeColor = ColEpic
            });

            Register(new LootItemDef
            {
                id = "bag_1", displayName = "战术背包 (1级)", shortTag = "Lv.1包",
                description = "增加 150 背包容量", category = ItemCategory.Backpack, tier = 1,
                unitWeight = 0f, bonusCapacity = 150f, badgeColor = ColCommon
            });
            Register(new LootItemDef
            {
                id = "bag_2", displayName = "突击背包 (2级)", shortTag = "Lv.2包",
                description = "增加 200 背包容量", category = ItemCategory.Backpack, tier = 2,
                unitWeight = 0f, bonusCapacity = 200f, badgeColor = ColRare
            });
            Register(new LootItemDef
            {
                id = "bag_3", displayName = "军用大容量背包 (3级)", shortTag = "Lv.3包",
                description = "增加 250 背包容量", category = ItemCategory.Backpack, tier = 3,
                unitWeight = 0f, bonusCapacity = 250f, badgeColor = ColEpic
            });
        }

        static void RegisterAllAttachments()
        {
            Register(new LootItemDef
            {
                id = "scope_reddot", displayName = "红点瞄准镜", shortTag = "红点",
                description = "开镜更快 · 精准机瞄视野", category = ItemCategory.Attachment,
                attachmentSlot = AttachmentSlot.Scope, tier = 1, unitWeight = 10f, maxStack = 4,
                adsFovOverride = 54f, spreadMult = 0.85f, adsSpeedMult = 1.15f, badgeColor = ColUncommon
            });
            Register(new LootItemDef
            {
                id = "scope_2x", displayName = "2倍瞄准镜", shortTag = "2x镜",
                description = "中近距离 2 倍光学放大", category = ItemCategory.Attachment,
                attachmentSlot = AttachmentSlot.Scope, tier = 1, unitWeight = 12f, maxStack = 4,
                adsFovOverride = 42f, spreadMult = 0.78f, badgeColor = ColUncommon
            });
            Register(new LootItemDef
            {
                id = "scope_4x", displayName = "4倍瞄准镜 (ACOG)", shortTag = "4x镜",
                description = "中远距离 4 倍高精放大", category = ItemCategory.Attachment,
                attachmentSlot = AttachmentSlot.Scope, tier = 2, unitWeight = 15f, maxStack = 4,
                adsFovOverride = 26f, spreadMult = 0.65f, badgeColor = ColRare
            });
            Register(new LootItemDef
            {
                id = "scope_8x", displayName = "8倍高倍狙击镜", shortTag = "8x镜",
                description = "超远距离 8 倍精准狙击", category = ItemCategory.Attachment,
                attachmentSlot = AttachmentSlot.Scope, tier = 3, unitWeight = 20f, maxStack = 2,
                adsFovOverride = 14f, spreadMult = 0.50f, badgeColor = ColEpic
            });

            Register(new LootItemDef
            {
                id = "muzzle_comp", displayName = "枪口补偿器", shortTag = "补偿器",
                description = "大幅降低后坐力 (-25%)", category = ItemCategory.Attachment,
                attachmentSlot = AttachmentSlot.Muzzle, tier = 2, unitWeight = 10f, maxStack = 4,
                recoilMult = 0.75f, spreadMult = 0.88f, badgeColor = ColRare
            });
            Register(new LootItemDef
            {
                id = "muzzle_supp", displayName = "战术消音器", shortTag = "消音器",
                description = "降低枪声传播 (-60%) · 后坐力 -12%", category = ItemCategory.Attachment,
                attachmentSlot = AttachmentSlot.Muzzle, tier = 3, unitWeight = 12f, maxStack = 4,
                recoilMult = 0.88f, noiseMult = 0.40f, badgeColor = ColEpic
            });

            Register(new LootItemDef
            {
                id = "grip_vert", displayName = "垂直握把", shortTag = "垂直握把",
                description = "垂直后坐力 -20%", category = ItemCategory.Attachment,
                attachmentSlot = AttachmentSlot.Grip, tier = 2, unitWeight = 10f, maxStack = 4,
                recoilMult = 0.80f, badgeColor = ColRare
            });
            Register(new LootItemDef
            {
                id = "grip_angle", displayName = "直角前握把", shortTag = "直角握把",
                description = "开镜速度 +20% · 后坐力 -12%", category = ItemCategory.Attachment,
                attachmentSlot = AttachmentSlot.Grip, tier = 2, unitWeight = 10f, maxStack = 4,
                recoilMult = 0.88f, adsSpeedMult = 1.20f, badgeColor = ColRare
            });

            Register(new LootItemDef
            {
                id = "mag_ext", displayName = "扩容弹匣", shortTag = "扩容",
                description = "弹匣容量 +10 发", category = ItemCategory.Attachment,
                attachmentSlot = AttachmentSlot.Magazine, tier = 2, unitWeight = 10f, maxStack = 4,
                magBonus = 10, badgeColor = ColRare
            });
            Register(new LootItemDef
            {
                id = "mag_ext_quick", displayName = "快速扩容弹匣", shortTag = "快扩",
                description = "弹匣容量 +10 发 · 换弹速度 +25%", category = ItemCategory.Attachment,
                attachmentSlot = AttachmentSlot.Magazine, tier = 3, unitWeight = 12f, maxStack = 4,
                magBonus = 10, reloadTimeMult = 0.75f, badgeColor = ColEpic
            });
        }

        static void RegisterAllConsumables()
        {
            Register(new LootItemDef
            {
                id = "med_bandage", displayName = "绷带", shortTag = "绷带",
                description = "回复 15 HP (最高至 75 HP) · 2.0s", category = ItemCategory.Medical,
                tier = 1, unitWeight = 2f, maxStack = 20, healAmount = 15f, healCap = 75f, useTime = 2.0f,
                badgeColor = ColMed
            });
            Register(new LootItemDef
            {
                id = "med_firstaid", displayName = "急救包", shortTag = "急救包",
                description = "回复生命值至 75 HP · 3.5s", category = ItemCategory.Medical,
                tier = 2, unitWeight = 10f, maxStack = 10, healAmount = 75f, healCap = 75f, useTime = 3.5f,
                badgeColor = ColMed
            });
            Register(new LootItemDef
            {
                id = "med_kit", displayName = "医疗箱", shortTag = "医疗箱",
                description = "立即回满至 100 HP · 5.0s", category = ItemCategory.Medical,
                tier = 3, unitWeight = 20f, maxStack = 5, healAmount = 100f, healCap = 100f, useTime = 5.0f,
                badgeColor = ColEpic
            });
            Register(new LootItemDef
            {
                id = "boost_drink", displayName = "能量饮料", shortTag = "饮料",
                description = "+40 能量值 (持续回血) · 2.0s", category = ItemCategory.Boost,
                tier = 1, unitWeight = 4f, maxStack = 15, boostAmount = 40f, useTime = 2.0f,
                badgeColor = ColBoost
            });
            Register(new LootItemDef
            {
                id = "boost_painkiller", displayName = "止痛药", shortTag = "止痛药",
                description = "+60 能量值 (持续回血) · 3.0s", category = ItemCategory.Boost,
                tier = 2, unitWeight = 10f, maxStack = 10, boostAmount = 60f, useTime = 3.0f,
                badgeColor = ColBoost
            });
            Register(new LootItemDef
            {
                id = "throw_frag", displayName = "破片手雷", shortTag = "手雷",
                description = "高爆破片手雷", category = ItemCategory.Throwable,
                tier = 2, unitWeight = 18f, maxStack = 6, badgeColor = ColAmmo762
            });
        }

        // --- 运行时标准化武器预制体构造（直接复用 Resources/Guns/*.obj + uv_palette.png） ---

        // 与 SaltlineRifle.shader 里的 kOptic / 枪口坐标保持一致。瞄准点在目镜中心。
        static readonly Vector3 ShaderOptic = new Vector3(0f, 0.062f, -0.010f);
        static readonly Vector3 ShaderMuzzle = new Vector3(0f, 0.001f, 0.430f);
        static Mesh shaderRifleMesh;
        static Material shaderRifleMat;

        static GameObject BuildShaderRifle()
        {
            if (!prefabCacheRoot)
            {
                var cacheGo = new GameObject("__WeaponPrefabCache");
                cacheGo.SetActive(false);
                Object.DontDestroyOnLoad(cacheGo);
                prefabCacheRoot = cacheGo.transform;
            }

            var root = new GameObject("Weapon_fps_rifle");
            root.transform.SetParent(prefabCacheRoot, false);

            var volume = new GameObject("RifleVolume");
            volume.transform.SetParent(root.transform, false);
            var filter = volume.AddComponent<MeshFilter>();
            filter.sharedMesh = RifleVolumeMesh();
            var renderer = volume.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = RifleMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

            var muzzle = new GameObject("MuzzlePoint");
            muzzle.transform.SetParent(root.transform, false);
            muzzle.transform.localPosition = ShaderMuzzle;

            var aim = new GameObject("AimPoint");
            aim.transform.SetParent(root.transform, false);
            aim.transform.localPosition = ShaderOptic;

            RuntimeWeaponPrefabs["fps_rifle"] = root;
            return root;
        }

        static Mesh RifleVolumeMesh()
        {
            if (shaderRifleMesh) return shaderRifleMesh;
            Vector3 min = new Vector3(-0.11f, -0.18f, -0.42f);
            Vector3 max = new Vector3(0.11f, 0.15f, 0.50f);
            var v = new Vector3[8];
            v[0] = new Vector3(min.x, min.y, min.z);
            v[1] = new Vector3(max.x, min.y, min.z);
            v[2] = new Vector3(max.x, max.y, min.z);
            v[3] = new Vector3(min.x, max.y, min.z);
            v[4] = new Vector3(min.x, min.y, max.z);
            v[5] = new Vector3(max.x, min.y, max.z);
            v[6] = new Vector3(max.x, max.y, max.z);
            v[7] = new Vector3(min.x, max.y, max.z);
            int[] t =
            {
                0, 2, 1, 0, 3, 2,
                4, 5, 6, 4, 6, 7,
                0, 1, 5, 0, 5, 4,
                3, 6, 2, 3, 7, 6,
                0, 7, 3, 0, 4, 7,
                1, 2, 6, 1, 6, 5
            };
            var mesh = new Mesh { name = "RifleVolume" };
            mesh.vertices = v;
            mesh.triangles = t;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            shaderRifleMesh = mesh;
            return mesh;
        }

        public static void ApplyAugSurface(Material mat)
        {
            if (!mat) return;
            if (mat.HasProperty("_PolymerColor")) mat.SetColor("_PolymerColor", new Color(0.09f, 0.10f, 0.085f, 1f));
            if (mat.HasProperty("_MetalColor")) mat.SetColor("_MetalColor", new Color(0.55f, 0.58f, 0.62f, 1f));
            if (mat.HasProperty("_CoatColor")) mat.SetColor("_CoatColor", new Color(0.35f, 0.55f, 0.95f, 1f));
            if (mat.HasProperty("_EdgeWearStrength")) mat.SetFloat("_EdgeWearStrength", 0.72f);
            if (mat.HasProperty("_EdgeWidth")) mat.SetFloat("_EdgeWidth", 3.4f);
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", new Color(0.25f, 1f, 0.45f, 1f));
        }

        static Material RifleMaterial()
        {
            if (shaderRifleMat) return shaderRifleMat;
            shaderRifleMat = Resources.Load<Material>("Weapons/SaltlineRifle");
            if (!shaderRifleMat)
            {
                var sh = Shader.Find("Saltline/Rifle");
                if (sh) shaderRifleMat = new Material(sh) { name = "SaltlineRifle" };
            }
            if (shaderRifleMat)
                ApplyAugSurface(shaderRifleMat);
            return shaderRifleMat;
        }

        static Mesh shaderKnifeMesh, shaderCannonMesh, shaderSniperMesh;
        static Material shaderKnifeMat, shaderCannonMat, shaderSniperMat;

        static readonly Vector3 KnifeMuzzle = new Vector3(0f, 0.26f, 0f);
        static readonly Vector3 CannonOptic = new Vector3(-0.078f, 0.102f, -0.012f);
        static readonly Vector3 CannonMuzzle = new Vector3(0f, 0f, 0.45f);
        static readonly Vector3 SniperOptic = new Vector3(0f, 0.092f, -0.070f);
        static readonly Vector3 SniperMuzzle = new Vector3(0f, 0f, 0.74f);

        static GameObject BuildShaderOrdnance(int kind)
        {
            if (!prefabCacheRoot)
            {
                var cacheGo = new GameObject("__WeaponPrefabCache");
                cacheGo.SetActive(false);
                Object.DontDestroyOnLoad(cacheGo);
                prefabCacheRoot = cacheGo.transform;
            }

            string id = kind == 0 ? "fps_knife" : kind == 1 ? "fps_cannon" : "fps_sniper";
            var root = new GameObject("Weapon_" + id);
            root.transform.SetParent(prefabCacheRoot, false);

            Vector3 min, max;
            if (kind == 0)
            {
                min = new Vector3(-0.05f, -0.10f, -0.05f);
                max = new Vector3(0.05f, 0.28f, 0.05f);
            }
            else if (kind == 1)
            {
                min = new Vector3(-0.13f, -0.18f, -0.48f);
                max = new Vector3(0.11f, 0.16f, 0.52f);
            }
            else
            {
                min = new Vector3(-0.07f, -0.18f, -0.56f);
                max = new Vector3(0.07f, 0.16f, 0.78f);
            }

            var volume = new GameObject("OrdnanceVolume");
            volume.transform.SetParent(root.transform, false);
            var filter = volume.AddComponent<MeshFilter>();
            filter.sharedMesh = OrdnanceVolumeMesh(kind, min, max);
            var renderer = volume.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = OrdnanceMaterial(kind);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

            var muzzle = new GameObject("MuzzlePoint");
            muzzle.transform.SetParent(root.transform, false);
            muzzle.transform.localPosition = kind == 0 ? KnifeMuzzle : kind == 1 ? CannonMuzzle : SniperMuzzle;

            var aim = new GameObject("AimPoint");
            aim.transform.SetParent(root.transform, false);
            aim.transform.localPosition = kind == 1 ? CannonOptic : kind == 2 ? SniperOptic : Vector3.zero;

            RuntimeWeaponPrefabs[id] = root;
            return root;
        }

        static Mesh OrdnanceVolumeMesh(int kind, Vector3 min, Vector3 max)
        {
            if (kind == 0 && shaderKnifeMesh) return shaderKnifeMesh;
            if (kind == 1 && shaderCannonMesh) return shaderCannonMesh;
            if (kind == 2 && shaderSniperMesh) return shaderSniperMesh;

            var v = new Vector3[8];
            v[0] = new Vector3(min.x, min.y, min.z);
            v[1] = new Vector3(max.x, min.y, min.z);
            v[2] = new Vector3(max.x, max.y, min.z);
            v[3] = new Vector3(min.x, max.y, min.z);
            v[4] = new Vector3(min.x, min.y, max.z);
            v[5] = new Vector3(max.x, min.y, max.z);
            v[6] = new Vector3(max.x, max.y, max.z);
            v[7] = new Vector3(min.x, max.y, max.z);
            int[] t =
            {
                0, 2, 1, 0, 3, 2,
                4, 5, 6, 4, 6, 7,
                0, 1, 5, 0, 5, 4,
                3, 6, 2, 3, 7, 6,
                0, 7, 3, 0, 4, 7,
                1, 2, 6, 1, 6, 5
            };
            var mesh = new Mesh { name = kind == 0 ? "KnifeVolume" : kind == 1 ? "CannonVolume" : "SniperVolume" };
            mesh.vertices = v;
            mesh.triangles = t;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            if (kind == 0) shaderKnifeMesh = mesh;
            else if (kind == 1) shaderCannonMesh = mesh;
            else shaderSniperMesh = mesh;
            return mesh;
        }

        static Material OrdnanceMaterial(int kind)
        {
            if (kind == 0 && shaderKnifeMat) return shaderKnifeMat;
            if (kind == 1 && shaderCannonMat) return shaderCannonMat;
            if (kind == 2 && shaderSniperMat) return shaderSniperMat;

            var src = Resources.Load<Material>("Weapons/SaltlineOrdnance");
            Material mat = src ? new Material(src) : null;
            if (!mat)
            {
                var sh = Shader.Find("Saltline/Ordnance");
                if (sh) mat = new Material(sh);
            }
            if (!mat) return null;
            mat.name = kind == 0 ? "SaltlineKnife" : kind == 1 ? "SaltlineCannon" : "SaltlineSniper";
            mat.SetFloat("_Kind", kind);
            mat.SetFloat("_EdgeWearStrength", 0.72f);
            mat.SetFloat("_EdgeWidth", 3.4f);
            mat.SetColor("_CoatColor", new Color(0.35f, 0.55f, 0.95f, 1f));
            if (kind == 0)
            {
                mat.SetColor("_PolymerColor", new Color(0.025f, 0.025f, 0.028f, 1f));
                mat.SetColor("_MetalColor", new Color(0.72f, 0.74f, 0.76f, 1f));
            }
            else if (kind == 1)
            {
                mat.SetColor("_PolymerColor", new Color(0.18f, 0.20f, 0.14f, 1f));
                mat.SetColor("_MetalColor", new Color(0.20f, 0.22f, 0.20f, 1f));
            }
            else
            {
                mat.SetColor("_PolymerColor", new Color(0.07f, 0.075f, 0.08f, 1f));
                mat.SetColor("_MetalColor", new Color(0.32f, 0.34f, 0.36f, 1f));
            }
            if (kind == 0) shaderKnifeMat = mat;
            else if (kind == 1) shaderCannonMat = mat;
            else shaderSniperMat = mat;
            return mat;
        }

        public static GameObject GetOrBuildWeaponPrefab(string weaponId)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(weaponId)) return null;
            if (RuntimeWeaponPrefabs.TryGetValue(weaponId, out var existing) && existing)
                return existing;

            if (weaponId == "fps_rifle")
                return BuildShaderRifle();
            if (weaponId == "fps_knife")
                return BuildShaderOrdnance(0);
            if (weaponId == "fps_cannon")
                return BuildShaderOrdnance(1);
            if (weaponId == "fps_sniper")
                return BuildShaderOrdnance(2);

            bool fps = IsFpsSampleWeapon(weaponId);
            bool pack = IsPackWeapon(weaponId);
            string resName = weaponId == "ump45" ? "ump" : weaponId;
            var rawModel = Resources.Load<GameObject>(pack ? PackResource(weaponId) : fps ? FpsSampleResource(weaponId) : "Guns/" + resName);
            if (!rawModel && pack)
            {
                rawModel = Resources.Load<GameObject>(FpsSampleResource(weaponId));
                pack = false;
            }
            if (!rawModel && fps) return null;
            if (!rawModel) rawModel = Resources.Load<GameObject>("Guns/m416");
            if (!rawModel) return null;

            if (!prefabCacheRoot)
            {
                var cacheGo = new GameObject("__WeaponPrefabCache");
                cacheGo.SetActive(false);
                Object.DontDestroyOnLoad(cacheGo);
                prefabCacheRoot = cacheGo.transform;
            }

            var root = new GameObject("Weapon_" + weaponId);
            root.transform.SetParent(prefabCacheRoot, false);

            var model = Object.Instantiate(rawModel, root.transform);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = fps ? Quaternion.identity : Quaternion.Euler(0f, 180f, 0f);
            model.transform.localScale = Vector3.one;

            foreach (var col in model.GetComponentsInChildren<Collider>(true))
                Object.Destroy(col);

            if (pack)
            {
                ApplyPackLook(model);
                OrientFpsBarrel(model, root.transform);
            }
            else if (fps)
            {
                FpsSampleLook.ApplyWeapon(model, weaponId);
                OrientFpsBarrel(model, root.transform);
            }
            else
            {
                Material gunMat = GetGunMaterial(HasWoodStock(weaponId));
                foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                    if (gunMat) r.sharedMaterial = gunMat;
            }

            // 使用 MeshFilter.sharedMesh.bounds 在 root 局部空间精确计算 AABB（不受父节点未激活影响）
            bool hasBounds = false;
            Bounds localBounds = default;
            Matrix4x4 rootInv = root.transform.worldToLocalMatrix;
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf || !mf.sharedMesh) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 m2r = rootInv * mf.transform.localToWorldMatrix;
                Vector3 c = mb.center;
                Vector3 e = mb.extents;
                for (int ix = -1; ix <= 1; ix += 2)
                for (int iy = -1; iy <= 1; iy += 2)
                for (int iz = -1; iz <= 1; iz += 2)
                {
                    Vector3 pt = m2r.MultiplyPoint3x4(new Vector3(c.x + ix * e.x, c.y + iy * e.y, c.z + iz * e.z));
                    if (!hasBounds) { localBounds = new Bounds(pt, Vector3.zero); hasBounds = true; }
                    else localBounds.Encapsulate(pt);
                }
            }

            float targetLen = 0.62f;
            if (weaponId == "uzi") targetLen = 0.38f;
            else if (weaponId == "ump45" || weaponId == "p90") targetLen = 0.50f;
            else if (weaponId == "kar98k" || weaponId == "awm") targetLen = 0.84f;
            else if (weaponId == "fps_rifle") targetLen = 0.68f;
            else if (weaponId == "fps_sniper") targetLen = 0.92f;
            else if (weaponId == "fps_cannon") targetLen = 0.78f;
            else if (weaponId == "fps_knife") targetLen = 0.32f;

            const float topSurfaceY = 0.080f;
            float frontZ = targetLen * 0.54f;

            if (hasBounds)
            {
                float maxAxis = Mathf.Max(localBounds.size.x, Mathf.Max(localBounds.size.y, localBounds.size.z));
                if (maxAxis > 0.001f)
                {
                    float s = targetLen / maxAxis;
                    model.transform.localScale = Vector3.one * s;
                    // 精确对齐：X 居中，枪身最高点刚好贴齐 topSurfaceY，枪口最前端贴齐 frontZ
                    float ox = -localBounds.center.x * s;
                    float oy = topSurfaceY - localBounds.max.y * s;
                    float oz = frontZ - localBounds.max.z * s;
                    model.transform.localPosition = new Vector3(ox, oy, oz);

                    // 补齐低模枪支内部与机匣后部可能存在的镂空/缺面（实体内芯 + 后端封口）
                    if (!fps)
                    {
                        Vector3 bMin = localBounds.min * s + new Vector3(ox, oy, oz);
                        Vector3 bMax = localBounds.max * s + new Vector3(ox, oy, oz);
                        SealGunInterior(root.transform, bMin, bMax, topSurfaceY);
                    }
                }
            }

            if (!fps)
                BuildIronSights(root.transform, topSurfaceY, frontZ, targetLen);

            var muzzle = new GameObject("MuzzlePoint");
            muzzle.transform.SetParent(root.transform, false);
            muzzle.transform.localPosition = new Vector3(0f, topSurfaceY - 0.015f, frontZ + 0.02f);

            var aim = new GameObject("AimPoint");
            aim.transform.SetParent(root.transform, false);
            float aimY = weaponId == "fps_sniper" ? topSurfaceY - 0.012f : topSurfaceY + 0.022f;
            float aimBack = weaponId == "fps_sniper" ? 0.38f : 0.52f;
            aim.transform.localPosition = new Vector3(0f, aimY, frontZ - targetLen * aimBack);

            if (fps)
                EnsureScopePoint(root.transform, model);

            RuntimeWeaponPrefabs[weaponId] = root;
            return root;
        }

        // 目镜中心取最后端那片镜片的包围盒中心。不用整段镜筒，也不自己造镜管。
        static void EnsureScopePoint(Transform weaponRoot, GameObject model)
        {
            if (!TryScopeLens(weaponRoot, model, out Vector3 rear)) return;
            var point = new GameObject("ScopePoint");
            point.transform.SetParent(weaponRoot, false);
            point.transform.localPosition = rear;
            point.transform.localRotation = Quaternion.identity;
        }

        static bool TryScopeLens(Transform weaponRoot, GameObject model, out Vector3 rear)
        {
            rear = Vector3.zero;
            bool any = false;
            float minZ = 0f;
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf || !mf.sharedMesh) continue;
                var renderer = mf.GetComponent<Renderer>();
                var mats = renderer ? renderer.sharedMaterials : null;
                string objName = mf.gameObject.name ?? "";
                if (!IsScopeGlass(objName, ""))
                {
                    bool matLens = false;
                    if (mats != null)
                    {
                        for (int s = 0; s < mats.Length; s++)
                        {
                            string matName = mats[s] ? mats[s].name : "";
                            if (IsScopeGlass("", matName)) { matLens = true; break; }
                        }
                    }
                    if (!matLens || !mf.sharedMesh.isReadable) continue;
                    if (!TryReadableLensCenter(weaponRoot, mf, mats, out Vector3 center)) continue;
                    if (!any || center.z < minZ)
                    {
                        minZ = center.z;
                        rear = center;
                        any = true;
                    }
                    continue;
                }

                Vector3 local = weaponRoot.InverseTransformPoint(mf.transform.TransformPoint(mf.sharedMesh.bounds.center));
                if (!any || local.z < minZ)
                {
                    minZ = local.z;
                    rear = local;
                    any = true;
                }
            }
            return any;
        }

        static bool TryReadableLensCenter(Transform weaponRoot, MeshFilter mf, Material[] mats, out Vector3 center)
        {
            center = Vector3.zero;
            var mesh = mf.sharedMesh;
            var vertices = mesh.vertices;
            if (vertices == null || vertices.Length == 0) return false;
            bool any = false;
            Vector3 sum = Vector3.zero;
            int count = 0;
            int subCount = mesh.subMeshCount;
            for (int s = 0; s < subCount; s++)
            {
                string matName = mats != null && s < mats.Length && mats[s] ? mats[s].name : "";
                if (!IsScopeGlass(mf.gameObject.name, matName)) continue;
                int[] tris = mesh.GetTriangles(s);
                for (int i = 0; i < tris.Length; i++)
                {
                    int index = tris[i];
                    if (index < 0 || index >= vertices.Length) continue;
                    sum += weaponRoot.InverseTransformPoint(mf.transform.TransformPoint(vertices[index]));
                    count++;
                    any = true;
                }
            }
            if (!any || count == 0) return false;
            center = sum / count;
            return true;
        }

        static bool IsScopeGlass(string objectName, string materialName)
        {
            string n = ((objectName ?? "") + " " + (materialName ?? "")).ToLowerInvariant();
            if (n.Contains("reticle") || n.Contains("aimpoint")) return false;
            if (n.Contains("container") || n.Contains("liquid")) return false;
            return n.Contains("glass") || n.Contains("lens");
        }

        static Vector3 ScopeRearLocal(Transform weaponRoot, Renderer renderer)
        {
            Mesh mesh = null;
            if (renderer is SkinnedMeshRenderer skin) mesh = skin.sharedMesh;
            else
            {
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter) mesh = filter.sharedMesh;
            }
            if (!mesh) return weaponRoot.InverseTransformPoint(renderer.transform.position);

            Bounds b = mesh.bounds;
            Vector3 c = b.center;
            Vector3 e = b.extents;
            bool has = false;
            Vector3 sum = Vector3.zero;
            float minZ = 0f;
            int count = 0;
            for (int ix = -1; ix <= 1; ix += 2)
            for (int iy = -1; iy <= 1; iy += 2)
            for (int iz = -1; iz <= 1; iz += 2)
            {
                Vector3 world = renderer.transform.TransformPoint(new Vector3(c.x + ix * e.x, c.y + iy * e.y, c.z + iz * e.z));
                Vector3 local = weaponRoot.InverseTransformPoint(world);
                sum += local;
                count++;
                if (!has || local.z < minZ) { minZ = local.z; has = true; }
            }
            Vector3 avg = count > 0 ? sum / count : Vector3.zero;
            return new Vector3(avg.x, avg.y, minZ);
        }

        static Vector3 BuildFallbackScope(Transform weaponRoot)
        {
            bool has = false;
            Vector3 min = Vector3.zero, max = Vector3.zero;
            foreach (var mf in weaponRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf || !mf.sharedMesh) continue;
                Bounds b = mf.sharedMesh.bounds;
                Vector3 c = b.center;
                Vector3 e = b.extents;
                for (int ix = -1; ix <= 1; ix += 2)
                for (int iy = -1; iy <= 1; iy += 2)
                for (int iz = -1; iz <= 1; iz += 2)
                {
                    Vector3 local = weaponRoot.InverseTransformPoint(mf.transform.TransformPoint(new Vector3(c.x + ix * e.x, c.y + iy * e.y, c.z + iz * e.z)));
                    if (!has) { min = max = local; has = true; }
                    else
                    {
                        min = Vector3.Min(min, local);
                        max = Vector3.Max(max, local);
                    }
                }
            }
            if (!has) { min = new Vector3(-0.04f, 0.02f, -0.2f); max = new Vector3(0.04f, 0.08f, 0.35f); }

            float y = max.y + 0.02f;
            float zRear = Mathf.Lerp(min.z, max.z, 0.46f);
            float length = 0.15f;
            var dark = new Material(Shader.Find("Unlit/Color") ?? Shader.Find("Diffuse"))
            {
                color = new Color(0.08f, 0.09f, 0.1f)
            };
            var lensMat = new Material(Shader.Find("Unlit/Color") ?? Shader.Find("Diffuse"))
            {
                color = new Color(0.45f, 0.82f, 1f)
            };

            var tube = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            tube.name = "ScopeTube";
            tube.transform.SetParent(weaponRoot, false);
            tube.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            tube.transform.localPosition = new Vector3(0f, y, zRear + length * 0.5f);
            tube.transform.localScale = new Vector3(0.03f, length * 0.5f, 0.03f);
            Object.Destroy(tube.GetComponent<Collider>());
            var tubeR = tube.GetComponent<Renderer>();
            if (tubeR) tubeR.sharedMaterial = dark;

            var lens = GameObject.CreatePrimitive(PrimitiveType.Quad);
            lens.name = "ScopeLens";
            lens.transform.SetParent(weaponRoot, false);
            lens.transform.localPosition = new Vector3(0f, y, zRear);
            lens.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            lens.transform.localScale = new Vector3(0.026f, 0.026f, 0.026f);
            Object.Destroy(lens.GetComponent<Collider>());
            var lensR = lens.GetComponent<Renderer>();
            if (lensR) lensR.sharedMaterial = lensMat;

            return new Vector3(0f, y, zRear);
        }

        static bool IsFpsSampleWeapon(string weaponId)
        {
            return weaponId == "fps_rifle" || weaponId == "fps_sniper" || weaponId == "fps_cannon" || weaponId == "fps_knife";
        }

        static bool IsPackWeapon(string weaponId)
        {
            return weaponId == "fps_sniper" || weaponId == "fps_cannon";
        }

        static string PackResource(string weaponId)
        {
            if (weaponId == "fps_sniper") return "Guns/Pack/g28";
            return "Guns/Pack/barrett_m107a1";
        }

        // 贴图还没到齐时用哑光金属。镜片保持可看穿，分划板等贴图再打开。
        static void ApplyPackLook(GameObject model)
        {
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (!r) continue;
                string objName = r.gameObject.name ?? "";
                if (objName.IndexOf("reticle", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    r.enabled = false;
                    continue;
                }
                var src = r.sharedMaterials;
                int count = src != null && src.Length > 0 ? src.Length : 1;
                var dst = new Material[count];
                for (int m = 0; m < count; m++)
                {
                    string matName = src != null && m < src.Length && src[m] ? src[m].name : objName;
                    dst[m] = PackMat(matName, objName);
                }
                r.sharedMaterials = dst;
            }
        }

        static Material PackMat(string materialName, string objectName)
        {
            string blob = ((materialName ?? "") + " " + (objectName ?? "")).ToLowerInvariant();
            bool lens = blob.Contains("lens") || blob.Contains("glass");
            string texName = (materialName ?? "").Replace(" (Instance)", "");
            string key = (lens ? "lens:" : "metal:") + texName;
            if (PackMats.TryGetValue(key, out var cached) && cached) return cached;

            Shader shader = Shader.Find("Standard") ?? Shader.Find("Diffuse");
            var mat = new Material(shader);
            mat.name = key;
            if (lens)
            {
                Color glass = new Color(0.72f, 0.86f, 0.95f, 0.12f);
                mat.SetFloat("_Mode", 3f);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.SetInt("_Cull", 0);
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.EnableKeyword("_ALPHABLEND_ON");
                mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.renderQueue = 3000;
                mat.color = glass;
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", glass);
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
                if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.08f);
            }
            else
            {
                var albedo = Resources.Load<Texture2D>("Guns/Pack/Tex/" + texName + "_AlbedoTransparency");
                if (albedo)
                {
                    mat.mainTexture = albedo;
                    mat.color = Color.white;
                }
                else
                {
                    mat.color = new Color(0.18f, 0.19f, 0.20f);
                }
                if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", albedo ? 0.55f : 0.45f);
                if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.08f);
            }
            PackMats[key] = mat;
            return mat;
        }

        static readonly Dictionary<string, Material> PackMats = new Dictionary<string, Material>();

        static string FpsSampleResource(string weaponId)
        {
            if (weaponId == "fps_sniper") return "Guns/FpsSample/Terraformer_Sniper_A";
            if (weaponId == "fps_cannon") return "Guns/FpsSample/Robot_Weapon_A";
            return "Guns/FpsSample/Terraformer_Weapon_A_3P--Sniper";
        }

        // 保留模型自带的分件颜色。Glass 做成可看穿的镜片，不另造网格。
        static void PaintAuthorMaterials(GameObject model)
        {
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (!r) continue;
                string n = r.gameObject.name ?? "";
                bool glass = n.IndexOf("Glass", System.StringComparison.OrdinalIgnoreCase) >= 0;
                Color color = new Color(0.22f, 0.23f, 0.25f);
                if (n.IndexOf("DarkWood", System.StringComparison.OrdinalIgnoreCase) >= 0) color = new Color(0.36f, 0.24f, 0.14f);
                else if (n.IndexOf("DarkMetal", System.StringComparison.OrdinalIgnoreCase) >= 0) color = new Color(0.16f, 0.17f, 0.18f);
                else if (n.IndexOf("Black", System.StringComparison.OrdinalIgnoreCase) >= 0) color = new Color(0.07f, 0.07f, 0.08f);
                else if (n.IndexOf("Green", System.StringComparison.OrdinalIgnoreCase) >= 0) color = new Color(0.16f, 0.34f, 0.18f);
                else if (n.IndexOf("Grey", System.StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Gray", System.StringComparison.OrdinalIgnoreCase) >= 0) color = new Color(0.46f, 0.47f, 0.48f);
                else if (n.IndexOf("Metal", System.StringComparison.OrdinalIgnoreCase) >= 0) color = new Color(0.55f, 0.56f, 0.58f);
                else if (n.IndexOf("knife", System.StringComparison.OrdinalIgnoreCase) >= 0) color = new Color(0.72f, 0.74f, 0.76f);
                else if (glass) color = new Color(0.75f, 0.9f, 1f, 0.28f);

                Shader sh = glass
                    ? (Shader.Find("Unlit/Transparent") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard"))
                    : (Shader.Find("Unlit/Color") ?? Shader.Find("Diffuse"));
                var mat = new Material(sh) { color = color };
                if (glass)
                {
                    mat.SetInt("_ZWrite", 0);
                    mat.renderQueue = 3000;
                }
                r.sharedMaterial = mat;
            }
        }

        // 突击和炮筒没有自带镜，把库里的独立瞄准镜装到枪顶。狙击模型自带镜片。
        static void AttachCc0Scope(Transform weaponRoot, GameObject gunModel, string weaponId)
        {
            if (weaponId != "fps_rifle" && weaponId != "fps_cannon") return;
            var prefab = Resources.Load<GameObject>("Guns/Cc0/q-guns50-scope-1");
            if (!prefab || !TryModelBounds(gunModel, weaponRoot, out var gun)) return;

            var scope = Object.Instantiate(prefab, weaponRoot);
            scope.name = "ScopeAttachment";
            scope.transform.localPosition = Vector3.zero;
            scope.transform.localRotation = Quaternion.identity;
            scope.transform.localScale = Vector3.one;
            foreach (var col in scope.GetComponentsInChildren<Collider>(true))
                Object.Destroy(col);
            PaintAuthorMaterials(scope);
            OrientFpsBarrel(scope, weaponRoot);
            if (!TryModelBounds(scope, weaponRoot, out var sb)) return;

            float len = Mathf.Max(sb.size.x, Mathf.Max(sb.size.y, sb.size.z));
            float want = weaponId == "fps_cannon" ? 0.26f : 0.2f;
            if (len > 0.001f)
                scope.transform.localScale = Vector3.one * (want / len);
            if (!TryModelBounds(scope, weaponRoot, out sb)) return;

            float z = Mathf.Lerp(gun.min.z, gun.max.z, weaponId == "fps_cannon" ? 0.48f : 0.4f);
            scope.transform.localPosition = new Vector3(-sb.center.x, gun.max.y - sb.min.y, z - sb.center.z);
        }

        // 样本枪的长轴在 X 或 Y 上。把离枢轴更远的一端转到 +Z，后面的缩放才认得出枪口。
        static void OrientFpsBarrel(GameObject model, Transform root)
        {
            if (!TryModelBounds(model, root, out var bounds)) return;
            float sx = bounds.size.x, sy = bounds.size.y, sz = bounds.size.z;
            int axis = 2;
            float best = sz;
            if (sx > best * 1.05f) { best = sx; axis = 0; }
            if (sy > best * 1.25f) axis = 1;
            Vector3 dir = axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward;
            float positive = axis == 0 ? bounds.max.x : axis == 1 ? bounds.max.y : bounds.max.z;
            float negative = axis == 0 ? -bounds.min.x : axis == 1 ? -bounds.min.y : -bounds.min.z;
            if (negative > positive) dir = -dir;
            if (dir != Vector3.forward)
                model.transform.localRotation = Quaternion.FromToRotation(dir, Vector3.forward);
        }

        static bool TryModelBounds(GameObject model, Transform root, out Bounds bounds)
        {
            bounds = default;
            bool has = false;
            Matrix4x4 rootInv = root.worldToLocalMatrix;
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mf || !mf.sharedMesh) continue;
                Bounds mb = mf.sharedMesh.bounds;
                Matrix4x4 m2r = rootInv * mf.transform.localToWorldMatrix;
                Vector3 c = mb.center;
                Vector3 e = mb.extents;
                for (int ix = -1; ix <= 1; ix += 2)
                for (int iy = -1; iy <= 1; iy += 2)
                for (int iz = -1; iz <= 1; iz += 2)
                {
                    Vector3 pt = m2r.MultiplyPoint3x4(new Vector3(c.x + ix * e.x, c.y + iy * e.y, c.z + iz * e.z));
                    if (!has) { bounds = new Bounds(pt, Vector3.zero); has = true; }
                    else bounds.Encapsulate(pt);
                }
            }
            return has;
        }

        static void SealGunInterior(Transform weaponRoot, Vector3 bMin, Vector3 bMax, float topY)
        {
            if (!ironSightDarkMat)
            {
                var sh = Shader.Find("Bf/GunSolid") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");
                ironSightDarkMat = new Material(sh) { color = new Color(0.11f, 0.12f, 0.14f) };
                if (ironSightDarkMat.HasProperty("_Glossiness")) ironSightDarkMat.SetFloat("_Glossiness", 0.08f);
                if (ironSightDarkMat.HasProperty("_Smoothness")) ironSightDarkMat.SetFloat("_Smoothness", 0.08f);
            }

            float lenZ = Mathf.Max(0.15f, bMax.z - bMin.z);
            float coreW = Mathf.Clamp((bMax.x - bMin.x) * 0.58f, 0.022f, 0.044f);
            float coreH = Mathf.Clamp((bMax.y - bMin.y) * 0.34f, 0.032f, 0.062f);
            float coreY = topY - coreH * 0.58f;

            // 1. 贯穿机匣与护木的实心暗钢内芯（彻底消除视角缝隙看到的镂空）
            MakeSightPart(
                weaponRoot, "SolidReceiverCore",
                new Vector3(0f, coreY, bMin.z + lenZ * 0.44f),
                new Vector3(coreW, coreH, lenZ * 0.66f),
                ironSightDarkMat);

            // 2. 枪托/机匣后部实心封板（防止第一人称从后向前看时看到中空枪身）
            MakeSightPart(
                weaponRoot, "SolidRearCap",
                new Vector3(0f, coreY - 0.006f, bMin.z + 0.018f),
                new Vector3(coreW * 0.92f, coreH * 0.95f, 0.026f),
                ironSightDarkMat);
        }

        static Material ironSightDarkMat;
        static Material ironSightDotMat;

        static void BuildIronSights(Transform weaponRoot, float topY, float frontZ, float targetLen)
        {
            if (!ironSightDarkMat)
            {
                var sh = Shader.Find("Standard") ?? Shader.Find("Diffuse");
                ironSightDarkMat = new Material(sh) { color = new Color(0.11f, 0.12f, 0.14f) };
                if (ironSightDarkMat.HasProperty("_Glossiness")) ironSightDarkMat.SetFloat("_Glossiness", 0.06f);
                if (ironSightDarkMat.HasProperty("_Smoothness")) ironSightDarkMat.SetFloat("_Smoothness", 0.06f);
            }
            if (!ironSightDotMat)
            {
                var sh = Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
                ironSightDotMat = new Material(sh) { color = new Color(0.18f, 1.0f, 0.45f) };
            }

            var sightRoot = new GameObject("IronSights");
            sightRoot.transform.SetParent(weaponRoot, false);

            float frontSightZ = frontZ - 0.022f;
            float rearSightZ = frontZ - Mathf.Min(targetLen * 0.40f, 0.24f);

            // 1. 枪口末端准星底座 + 中央细准星柱 + 左右护耳
            MakeSightPart(sightRoot.transform, "FrontBase", new Vector3(0f, topY + 0.004f, frontSightZ), new Vector3(0.016f, 0.008f, 0.016f), ironSightDarkMat);
            MakeSightPart(sightRoot.transform, "FrontPost", new Vector3(0f, topY + 0.013f, frontSightZ), new Vector3(0.0026f, 0.016f, 0.004f), ironSightDarkMat);
            MakeSightPart(sightRoot.transform, "FrontWingL", new Vector3(-0.009f, topY + 0.013f, frontSightZ), new Vector3(0.0024f, 0.017f, 0.008f), ironSightDarkMat);
            MakeSightPart(sightRoot.transform, "FrontWingR", new Vector3( 0.009f, topY + 0.013f, frontSightZ), new Vector3(0.0024f, 0.017f, 0.008f), ironSightDarkMat);
            // 准星尖端高亮光纤点（与 AimPoint.y = topY + 0.022f 完全齐平）
            MakeSightPart(sightRoot.transform, "FrontDot", new Vector3(0f, topY + 0.022f, frontSightZ), new Vector3(0.0032f, 0.0032f, 0.0032f), ironSightDotMat);

            // 2. 开放式双耳照门（中间宽阔镂空，绝不遮挡中心目标）
            MakeSightPart(sightRoot.transform, "RearEarL", new Vector3(-0.012f, topY + 0.012f, rearSightZ), new Vector3(0.004f, 0.016f, 0.010f), ironSightDarkMat);
            MakeSightPart(sightRoot.transform, "RearEarR", new Vector3( 0.012f, topY + 0.012f, rearSightZ), new Vector3(0.004f, 0.016f, 0.010f), ironSightDarkMat);
        }

        static void MakeSightPart(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            Object.Destroy(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            if (r)
            {
                r.sharedMaterial = mat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        static void EnsureWeaponPrefab(WeaponData data)
        {
            if (!data) return;
            if (!data.weaponPrefab)
                data.weaponPrefab = GetOrBuildWeaponPrefab(data.weaponId);
        }

        static Material sharedGunWoodMat;

        public static bool HasWoodStock(string weaponId) => weaponId == "kar98k";

        public static Material GetSharedGunMaterial() => GetGunMaterial(false);

        // 和平精英风格：亮面黑色枪身，木托枪（Kar98k）的枪托为木褐色
        public static Material GetGunMaterial(bool woodStock)
        {
            ref Material mat = ref (woodStock ? ref sharedGunWoodMat : ref sharedGunPaletteMat);
            if (mat) return mat;
            var tex = Resources.Load<Texture2D>(woodStock ? "Guns/uv_palette_wood" : "Guns/uv_palette_black");
            if (!tex) tex = Resources.Load<Texture2D>("Guns/uv_palette");
            var sh = Shader.Find("Bf/GunSolid") ?? Shader.Find("Standard") ?? Shader.Find("Diffuse");
            mat = new Material(sh) { name = woodStock ? "GunGlossWood" : "GunGlossBlack" };
            if (tex) mat.mainTexture = tex;
            mat.color = Color.white;
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.68f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.68f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.42f);
            return mat;
        }

        public static void ApplyGunFinish(GameObject weaponGo, string weaponId)
        {
            if (!weaponGo) return;
            var mat = GetGunMaterial(HasWoodStock(weaponId));
            foreach (var r in weaponGo.GetComponentsInChildren<Renderer>(true))
            {
                var cur = r.sharedMaterial;
                if (!cur || cur == mat) continue;
                var tex = cur.mainTexture;
                if ((tex && tex.name.StartsWith("uv_palette")) || cur.name.StartsWith("WeaponPalette") || cur.name.StartsWith("GunGloss"))
                    r.sharedMaterial = mat;
            }
        }
    }
}
