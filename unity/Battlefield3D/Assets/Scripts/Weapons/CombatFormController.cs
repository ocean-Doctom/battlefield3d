using System;
using UnityEngine;
using Battlefield3D.AI;
using Battlefield3D.Core;
using Battlefield3D.Match;

namespace Battlefield3D.Combat
{
    public enum CombatForm
    {
        Melee = 0,   // 近战（刀）：0 能量
        Assault = 1, // 突击（突击步枪）：1 能量/发
        Heavy = 2,   // 压制（炮筒）：25 能量/发（范围爆炸）
        Sniper = 3   // 远程（狙击）：10 能量/发（高倍高伤）
    }

    /// <summary>
    /// 四形态共享能量武器 + 蜂医式自我治疗血包主控（替代旧拾枪/拾弹药模式）：
    /// - 共享能量池：上限 1500，地图吸收能量球补充
    /// - 四形态：近战刀(0能) / 突击步枪(1能) / 压制炮筒(25能, 6.5m爆炸) / 远程狙击(10能, 高倍开镜)
    /// - 一技能（Q键或右下角一技能圆钮）循环切换形态；普攻（左键或右下角大圆）按当前形态攻击
    /// - 血包自疗（E键或右手拇指血包键）：1.8s 持续恢复 +55 HP，可在地图医疗补给装置补充
    /// - 全部物理检测使用预分配 NonAlloc 数组（零 GC）
    /// </summary>
    public class CombatFormController : MonoBehaviour
    {
        public static CombatFormController Instance { get; private set; }

        [Header("能量池配置")]
        [SerializeField] float maxEnergy = 1500f;
        [SerializeField] float currentEnergy = 1500f;

        [Header("各形态能量消耗")]
        [SerializeField] float meleeEnergyCost = 0f;
        [SerializeField] float assaultEnergyCost = 1f;
        [SerializeField] float heavyEnergyCost = 25f;
        [SerializeField] float sniperEnergyCost = 10f;

        [Header("蜂医式自我治疗血包")]
        [SerializeField] int startMedpacks = 3;
        [SerializeField] int maxMedpacks = 5;
        [SerializeField] float medpackHealAmount = 250f;
        [SerializeField] float medpackDuration = 1.8f;

        [Header("视角与射线")]
        [SerializeField] LayerMask hitMask = ~0;
        [SerializeField] float defaultFov = 74f;

        CombatForm currentForm = CombatForm.Assault;
        PerspectiveController perspective;
        WeaponSway weaponSway;
        HealthComponent health;
        TeamComponent ownerTeam;

        // 血包状态
        int medpackCount;
        bool isHealing;
        float healTimer;
        float healPerSecond;

        // 攻击与开镜状态
        bool attackHeld;
        bool semiConsumed;
        readonly WeaponBase[] arsenal =
        {
            new MeleeWeapon(),
            new FirearmWeapon(false),
            new ArtilleryWeapon(),
            new FirearmWeapon(true)
        };
        bool aimHeld;
        float nextAttackTime;
        float currentFov;
        float adsWeight;
        float meleeTime = -1f;
        bool meleeHitSent;
        bool meleeWhooshSent;
        float hitstopUntil = -1f;
        TrailRenderer meleeTrail;
        readonly Component[] meleeHitIds = new Component[8];
        Vector3 meleePosOffset;
        Quaternion meleeRot = Quaternion.identity;
        float heavyPitch = 55f;
        float artilleryYaw;
        bool heavyAimPrev;
        bool heavySuppressRelease;

        // 当前持有 3D 模型（FPP + TPP）
        GameObject fppModelGo;
        GameObject tppModelGo;
        Transform fppMuzzle;
        Transform tppMuzzle;
        Renderer[] fppRenderers;
        bool[] fppRendererEnabled;

        // 零 GC 预分配物理缓存
        readonly RaycastHit[] rayBuf = new RaycastHit[24];
        readonly Collider[] overlapBuf = new Collider[24];

        static Material rocketMat;
        static Material darkSteelMat;
        static Material bladeMat;
        static Material accentMat;

        public event Action<CombatForm> OnFormChanged;
        public event Action<float, float> OnEnergyChanged;
        public event Action<int, int> OnMedpackChanged;
        public event Action<bool> OnHitMarker;
        public event Action<string> OnStatusNotice;

        public CombatForm CurrentForm => currentForm;
        public float CurrentEnergy => currentEnergy;
        public float MaxEnergy => maxEnergy;
        public int MedpackCount => medpackCount;
        public int MaxMedpacks => maxMedpacks;
        public bool IsHealing => isHealing;
        public float HealProgress => isHealing && medpackDuration > 0.01f ? 1f - Mathf.Clamp01(healTimer / medpackDuration) : 0f;
        public bool IsAiming => aimHeld && currentForm != CombatForm.Melee;
        public float TargetFov => currentFov > 1f ? currentFov : defaultFov;

        public float GetFormEnergyCost(CombatForm f)
        {
            switch (f)
            {
                case CombatForm.Melee: return meleeEnergyCost;
                case CombatForm.Assault: return assaultEnergyCost;
                case CombatForm.Heavy: return heavyEnergyCost;
                case CombatForm.Sniper: return sniperEnergyCost;
                default: return 0f;
            }
        }

        public static string GetFormLabel(CombatForm f)
        {
            switch (f)
            {
                case CombatForm.Melee: return "近战";
                case CombatForm.Assault: return "突击";
                case CombatForm.Heavy: return "压制";
                case CombatForm.Sniper: return "远程";
                default: return "--";
            }
        }

        public static string GetFormWeaponTitle(CombatForm f)
        {
            switch (f)
            {
                case CombatForm.Melee: return "战术匕首";
                case CombatForm.Assault: return "突击步枪";
                case CombatForm.Heavy: return "火箭筒";
                case CombatForm.Sniper: return "反器材步枪";
                default: return "--";
            }
        }

        // --- 跨平台解耦公共接口（PC 键鼠 & 触屏技能圆钮均可直接绑定） ---

        public void CycleForm()
        {
            int next = ((int)currentForm + 1) % 4;
            SetForm((CombatForm)next);
        }

        public void SetForm(CombatForm form)
        {
            currentForm = form;
            aimHeld = false;
            semiConsumed = false;
            heavyAimPrev = false;
            artilleryYaw = 0f;
            meleeTime = -1f;
            if (meleeTrail) meleeTrail.emitting = false;
            if (ArtilleryTrajectoryPredictor.Instance) ArtilleryTrajectoryPredictor.Instance.Hide();
            RebuildHeldVisual();
            BattleAudioManager.PlayFormSwitch();
            OnFormChanged?.Invoke(currentForm);
            OnStatusNotice?.Invoke($"已切换形态：{GetFormLabel(currentForm)}（{GetFormWeaponTitle(currentForm)} · 耗能 {GetFormEnergyCost(currentForm):0}）");
        }

        public void SetAttackHeld(bool held)
        {
            if (!held) semiConsumed = false;
            attackHeld = held;
        }

        public void TriggerSingleAttack()
        {
            TryExecuteAttack();
        }

        public void AddArtilleryDrag(Vector2 screenDelta)
        {
            if (currentForm != CombatForm.Heavy) return;
            artilleryYaw += screenDelta.x * 0.08f;
            heavyPitch = Mathf.Clamp(heavyPitch + screenDelta.y * 0.055f, ArtilleryBallistics.MinPitch, ArtilleryBallistics.MaxPitch);
        }

        public void ToggleAim()
        {
            if (currentForm == CombatForm.Melee) return;
            aimHeld = !aimHeld;
        }

        public void AddEnergy(float amount)
        {
            if (amount <= 0f) return;
            currentEnergy = Mathf.Min(maxEnergy, currentEnergy + amount);
            OnEnergyChanged?.Invoke(currentEnergy, maxEnergy);
            EventBus.Publish(new EnergyChanged(currentEnergy, maxEnergy));
        }

        public bool TryUseMedpack()
        {
            if (isHealing) return false;
            if (medpackCount <= 0)
            {
                OnStatusNotice?.Invoke("血包已耗尽，请前往地图医疗补给装置补充");
                return false;
            }
            if (health && health.CurrentHealth >= health.MaxHealth - 0.5f)
            {
                OnStatusNotice?.Invoke("生命值已满，无需使用血包");
                return false;
            }
            medpackCount--;
            isHealing = true;
            healTimer = medpackDuration;
            healPerSecond = medpackHealAmount / Mathf.Max(0.2f, medpackDuration);
            OnMedpackChanged?.Invoke(medpackCount, maxMedpacks);
            BattleAudioManager.PlayHeal();
            OnStatusNotice?.Invoke("正在自我治疗...");
            return true;
        }

        public int RefillMedpacks(int amount)
        {
            if (amount <= 0 || medpackCount >= maxMedpacks) return 0;
            int before = medpackCount;
            medpackCount = Mathf.Min(maxMedpacks, medpackCount + amount);
            int gained = medpackCount - before;
            if (gained > 0) OnMedpackChanged?.Invoke(medpackCount, maxMedpacks);
            return gained;
        }

        void Awake()
        {
            Instance = this;
            perspective = GetComponent<PerspectiveController>();
            weaponSway = GetComponent<WeaponSway>();
            health = GetComponent<HealthComponent>();
            ownerTeam = GetComponent<TeamComponent>();
            currentEnergy = maxEnergy;
            medpackCount = Mathf.Clamp(startMedpacks, 0, maxMedpacks);
            currentFov = defaultFov;

            // 禁用旧双槽拾枪 WeaponController 避免按键冲突
            var oldWc = GetComponent<WeaponController>();
            if (oldWc) oldWc.enabled = false;
        }

        void Start()
        {
            if (!health) health = GetComponent<HealthComponent>();
            if (!ownerTeam) ownerTeam = GetComponent<TeamComponent>();
            RebuildHeldVisual();
            BattleAudioManager.PlayFormSwitch();
            OnFormChanged?.Invoke(currentForm);
            OnEnergyChanged?.Invoke(currentEnergy, maxEnergy);
            EventBus.Publish(new EnergyChanged(currentEnergy, maxEnergy));
            OnMedpackChanged?.Invoke(medpackCount, maxMedpacks);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (fppModelGo) Destroy(fppModelGo);
            if (tppModelGo) Destroy(tppModelGo);
        }

        void Update()
        {
            TickHitstop();
            if (Time.timeScale <= 0.01f) return;
            if (health && !health.IsAlive) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            ReadDesktopShortcuts();
            TickHeal(dt);
            TickAimAndVisuals(dt);
            TickAttack();
        }

        void ReadDesktopShortcuts()
        {
            bool uiBlocking = MatchContext.IsFullMapOpen
                || (PauseMenuController.Instance && PauseMenuController.Instance.IsPaused);
            if (uiBlocking || VehicleController.ActiveVehicle != null)
            {
                attackHeld = false;
                aimHeld = false;
                heavyAimPrev = false;
                if (ArtilleryTrajectoryPredictor.Instance) ArtilleryTrajectoryPredictor.Instance.Hide();
                return;
            }

            // 一技能切换形态（Q）与 1~4 快捷形态键
            if (Input.GetKeyDown(KeyCode.Q)) CycleForm();
            if (Input.GetKeyDown(KeyCode.Alpha1)) SetForm(CombatForm.Melee);
            if (Input.GetKeyDown(KeyCode.Alpha2)) SetForm(CombatForm.Assault);
            if (Input.GetKeyDown(KeyCode.Alpha3)) SetForm(CombatForm.Heavy);
            if (Input.GetKeyDown(KeyCode.Alpha4)) SetForm(CombatForm.Sniper);

            // 蜂医式自我治疗血包快捷键（E 或 H）
            if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.H))
                TryUseMedpack();

            if (UnityEngine.Cursor.lockState != CursorLockMode.Locked)
            {
                if (!InputRouter.IsMobileActive) aimHeld = false;
                return;
            }

            var inp = InputRouter.Current;
            if (inp.GetFireDown())
            {
                attackHeld = true;
                semiConsumed = false;
            }
            else if (inp.GetFireUp())
            {
                attackHeld = false;
                semiConsumed = false;
            }

            // 电脑端按住右键开红点镜，松开即退出。手机仍由触屏开镜键切换。
            if (!InputRouter.IsMobileActive)
                aimHeld = inp.IsAimHeld() && currentForm != CombatForm.Melee;
        }

        void TickHeal(float dt)
        {
            if (!isHealing) return;
            healTimer -= dt;
            if (health && health.IsAlive)
                health.Heal(healPerSecond * dt);
            if (healTimer <= 0f)
            {
                isHealing = false;
                OnStatusNotice?.Invoke("自我治疗完成");
            }
        }

        void TickAimAndVisuals(float dt)
        {
            bool aiming = aimHeld && currentForm != CombatForm.Melee;
            float adsSpeed = currentForm == CombatForm.Sniper ? 10f : 18f;
            float k = 1f - Mathf.Exp(-adsSpeed * dt);
            adsWeight = Mathf.Lerp(adsWeight, aiming ? 1f : 0f, k);

            if (perspective)
            {
                if (perspective.IsThirdPerson)
                    perspective.SetTemporaryFirstPerson(aiming);
                else
                    perspective.SetTemporaryFirstPerson(false);
            }

            float meleeFov = 0f;
            meleePosOffset = Vector3.zero;
            meleeRot = Quaternion.identity;
            if (meleeTime >= 0f)
            {
                meleeTime += dt;
                TickMeleeSwing(ref meleeFov);
            }

            float targetAdsFov = currentForm == CombatForm.Sniper ? 10f
                : (currentForm == CombatForm.Heavy ? 48f : 39f);
            float desiredFov = (aiming ? targetAdsFov : defaultFov) - meleeFov;
            currentFov = Mathf.Lerp(currentFov, desiredFov, k);

            if (weaponSway)
            {
                Vector2 look = UnityEngine.Cursor.lockState == CursorLockMode.Locked
                    ? InputRouter.Current.GetLookDelta() : Vector2.zero;
                bool moving = InputRouter.Current.GetMoveAxis().sqrMagnitude > 0.01f;
                weaponSway.Tick(dt, look.x, look.y, aiming, moving);
            }

            if (fppModelGo && perspective && perspective.FppWeaponHolder)
            {
                if (perspective.ActiveCamera && perspective.FppWeaponHolder.parent != perspective.ActiveCamera.transform)
                    perspective.BindCamera(perspective.ActiveCamera);
                if (fppModelGo.transform.parent != perspective.FppWeaponHolder)
                    fppModelGo.transform.SetParent(perspective.FppWeaponHolder, false);

                fppModelGo.transform.localScale = currentForm == CombatForm.Assault
                    ? new Vector3(1.15f, 1.15f, 1.15f)
                    : Vector3.one;

                Vector3 hipPos = currentForm == CombatForm.Melee
                    ? new Vector3(0.26f, -0.22f, 0.48f)
                    : (currentForm == CombatForm.Heavy ? new Vector3(0.22f, -0.2f, 0.62f)
                    : (currentForm == CombatForm.Assault ? new Vector3(0.20f, -0.20f, 0.42f)
                    : new Vector3(0.2f, -0.2f, 0.58f)));
                Vector3 adsPos = new Vector3(0.02f, -0.16f, 0.42f);
                var sight = fppModelGo.transform.Find("AimPoint");
                if (sight)
                {
                    Vector3 local = Vector3.Scale(sight.localPosition, fppModelGo.transform.localScale);
                    float sightDistance = currentForm == CombatForm.Assault ? 0.20f
                        : currentForm == CombatForm.Sniper ? 0.27f
                        : 0.38f;
                    adsPos = new Vector3(-local.x, -local.y, sightDistance - local.z);
                }
                Vector3 targetPos = Vector3.Lerp(hipPos, adsPos, adsWeight) + meleePosOffset;
                Quaternion swingRot = meleeRot;

                float swayScale = 1f - adsWeight;
                Vector3 swayPos = weaponSway ? weaponSway.PositionOffset * swayScale : Vector3.zero;
                Quaternion swayRot = weaponSway ? Quaternion.Slerp(Quaternion.identity, weaponSway.RotationOffset, swayScale) : Quaternion.identity;
                fppModelGo.transform.localPosition = targetPos + swayPos;
                fppModelGo.transform.localRotation = swayRot * swingRot;
                ApplyScopeView(aiming);
            }
        }

        void RememberFppRenderers()
        {
            fppRenderers = null;
            fppRendererEnabled = null;
            if (!fppModelGo) return;
            fppRenderers = fppModelGo.GetComponentsInChildren<Renderer>(true);
            fppRendererEnabled = new bool[fppRenderers.Length];
            for (int i = 0; i < fppRenderers.Length; i++)
                fppRendererEnabled[i] = fppRenderers[i] && fppRenderers[i].enabled;
        }

        // 放大靠 FOV。枪和镜留在画面里，不再为了开镜把模型关掉。
        void ApplyScopeView(bool aiming)
        {
            if (!aiming || fppRenderers == null) return;
            for (int i = 0; i < fppRenderers.Length; i++)
            {
                var r = fppRenderers[i];
                if (!r) continue;
                r.enabled = fppRendererEnabled[i];
            }
        }

        void TickAttack()
        {
            arsenal[(int)currentForm].TickTrigger(this);
        }

        internal void RunHeldTrigger(bool automatic)
        {
            if (!attackHeld || Time.time < nextAttackTime) return;
            if (!automatic && semiConsumed) return;
            if (TryExecuteAttack() && !automatic)
                semiConsumed = true;
        }

        internal void RunArtillery() => TickHeavyArtillery();

        internal void FireMelee()
        {
            nextAttackTime = Time.time + 0.46f;
            meleeTime = 0f;
            meleeHitSent = false;
            meleeWhooshSent = false;
            EnsureKnifeTrail();
            if (meleeTrail) meleeTrail.emitting = false;
        }

        internal void FireFirearm(bool sniper)
        {
            if (sniper)
            {
                nextAttackTime = Time.time + 1.00f;
                AddRecoil(2.75f, 0.52f, 0.038f, 1.10f);
                BattleAudioManager.PlaySniperShot();
                ExecuteHitscan(125f, 320f, aimHeld ? 0.04f : 2.2f);
            }
            else
            {
                nextAttackTime = Time.time + 0.086f;
                AddRecoil(aimHeld ? 0.42f : 0.72f, 0.38f, 0.016f, aimHeld ? 0.28f : 0.5f);
                BattleAudioManager.PlayAssaultShot();
                ExecuteHitscan(41f, 170f, aimHeld ? 0.08f : 1.05f);
            }
        }

        internal void FireArtillery() => LaunchArtillery();

        bool TryExecuteAttack()
        {
            if (Time.time < nextAttackTime) return false;
            float cost = GetFormEnergyCost(currentForm);
            if (cost > 0f && currentEnergy < cost)
            {
                OnStatusNotice?.Invoke($"能量不足（需要 {cost:0}），请吸收能量球或切近战形态");
                nextAttackTime = Time.time + 0.35f;
                return false;
            }

            if (cost > 0f)
            {
                currentEnergy = Mathf.Max(0f, currentEnergy - cost);
                OnEnergyChanged?.Invoke(currentEnergy, maxEnergy);
            EventBus.Publish(new EnergyChanged(currentEnergy, maxEnergy));
            }

            arsenal[(int)currentForm].Fire(this);
            return true;
        }

        const float MeleeWindup = 0.08f;
        const float MeleeSlash = 0.12f;
        const float MeleeRecover = 0.25f;

        void TickMeleeSwing(ref float fovKick)
        {
            float dur = MeleeWindup + MeleeSlash + MeleeRecover;
            if (meleeTime >= dur)
            {
                meleeTime = -1f;
                if (meleeTrail) meleeTrail.emitting = false;
                return;
            }

            Vector3 pulled = new Vector3(-0.08f, 0.03f, -0.1f);
            Quaternion windRot = Quaternion.Euler(-16f, 28f, -18f);
            Vector3 slashed = new Vector3(0.16f, -0.08f, 0.2f);
            Quaternion slashRot = Quaternion.Euler(32f, -78f, 50f);

            if (meleeTime < MeleeWindup)
            {
                float t = meleeTime / MeleeWindup;
                float ease = t * t;
                meleePosOffset = pulled * ease;
                meleeRot = Quaternion.Slerp(Quaternion.identity, windRot, ease);
            }
            else if (meleeTime < MeleeWindup + MeleeSlash)
            {
                float t = (meleeTime - MeleeWindup) / MeleeSlash;
                float burst = 1f - Mathf.Pow(1f - t, 3f);
                meleePosOffset = Vector3.Lerp(pulled, slashed, burst);
                meleeRot = Quaternion.Slerp(windRot, slashRot, burst);
                fovKick = Mathf.Sin(t * Mathf.PI) * 5f;
                if (!meleeWhooshSent)
                {
                    meleeWhooshSent = true;
                    BattleAudioManager.PlayMeleeSlash();
                    if (meleeTrail)
                    {
                        meleeTrail.Clear();
                        meleeTrail.emitting = true;
                    }
                    if (perspective) perspective.AddCameraRecoil(1.4f, 0.35f, 0.55f, 180f, 12f);
                }
                if (!meleeHitSent && t >= 0.28f)
                {
                    meleeHitSent = true;
                    ResolveMeleeHit();
                }
            }
            else
            {
                float t = (meleeTime - MeleeWindup - MeleeSlash) / MeleeRecover;
                float ease = 1f - (1f - t) * (1f - t);
                meleePosOffset = Vector3.Lerp(slashed, Vector3.zero, ease);
                meleeRot = Quaternion.Slerp(slashRot, Quaternion.identity, ease);
                if (meleeTrail && t > 0.35f) meleeTrail.emitting = false;
            }
        }

        void ResolveMeleeHit()
        {
            Camera cam = MatchContext.GetCamera();
            if (!cam) return;
            Vector3 origin = cam.transform.position + cam.transform.forward * 0.35f;
            Vector3 center = cam.transform.position + cam.transform.forward * 1.15f + cam.transform.right * 0.12f;
            Quaternion boxRot = Quaternion.LookRotation(cam.transform.forward, cam.transform.up);
            int count = Physics.OverlapBoxNonAlloc(center, new Vector3(0.62f, 0.42f, 0.95f), overlapBuf, boxRot, hitMask, QueryTriggerInteraction.Ignore);
            int marked = 0;
            bool hitBody = false;
            bool hitWorld = false;
            Vector3 worldPoint = center;
            Vector3 worldNormal = -cam.transform.forward;
            for (int i = 0; i < count; i++)
            {
                var col = overlapBuf[i];
                if (!AcceptMeleeCollider(col)) continue;
                var dmg = col.GetComponentInParent<IDamageable>();
                Component id = dmg is Component dmgComp ? dmgComp : col;
                bool seen = false;
                for (int k = 0; k < marked; k++)
                    if (meleeHitIds[k] == id) seen = true;
                if (seen) continue;
                if (marked < meleeHitIds.Length) meleeHitIds[marked++] = id;
                if (dmg != null && dmg.IsAlive)
                {
                    Vector3 point = col.ClosestPoint(center);
                    dmg.TakeDamage(72f, point, -cam.transform.forward);
                    hitBody = true;
                }
                else
                {
                    hitWorld = true;
                    worldPoint = col.ClosestPoint(center);
                    worldNormal = (worldPoint - origin).sqrMagnitude > 1e-4f ? (worldPoint - origin).normalized : -cam.transform.forward;
                }
            }
            if (!hitBody && !hitWorld)
            {
                int casts = Physics.SphereCastNonAlloc(origin, 0.34f, cam.transform.forward, rayBuf, 1.85f, hitMask, QueryTriggerInteraction.Ignore);
                float best = float.MaxValue;
                for (int i = 0; i < casts; i++)
                {
                    var col = rayBuf[i].collider;
                    if (!AcceptMeleeCollider(col) || rayBuf[i].distance >= best) continue;
                    best = rayBuf[i].distance;
                    var dmg = col.GetComponentInParent<IDamageable>();
                    if (dmg != null && dmg.IsAlive)
                    {
                        dmg.TakeDamage(72f, rayBuf[i].point, rayBuf[i].normal);
                        hitBody = true;
                    }
                    else
                    {
                        hitWorld = true;
                        worldPoint = rayBuf[i].point;
                        worldNormal = rayBuf[i].normal;
                    }
                }
            }
            if (hitWorld)
                RifleShotFx.SpawnImpact(worldPoint, worldNormal);
            if (hitBody)
            {
                BeginHitstop(0.05f);
                BattleAudioManager.PlayHitMarker();
                OnHitMarker?.Invoke(true);
                if (perspective) perspective.AddCameraRecoil(0.9f, 0.45f, 0.7f, 220f, 16f);
            }
            else if (hitWorld)
            {
                BeginHitstop(0.04f);
                if (perspective) perspective.AddCameraRecoil(0.55f, 0.2f, 0.35f, 200f, 14f);
            }
        }

        bool AcceptMeleeCollider(Collider col)
        {
            if (!col || col.transform == transform || col.transform.IsChildOf(transform)) return false;
            if (IsFriendly(col)) return false;
            return true;
        }

        void EnsureKnifeTrail()
        {
            if (!fppModelGo) return;
            if (meleeTrail && meleeTrail.transform.IsChildOf(fppModelGo.transform)) return;
            var tip = new GameObject("KnifeTrail").transform;
            tip.SetParent(fppModelGo.transform, false);
            tip.localPosition = new Vector3(0f, 0.22f, 0.02f);
            meleeTrail = tip.gameObject.AddComponent<TrailRenderer>();
            meleeTrail.time = 0.12f;
            meleeTrail.minVertexDistance = 0.02f;
            meleeTrail.emitting = false;
            meleeTrail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meleeTrail.receiveShadows = false;
            meleeTrail.numCapVertices = 2;
            meleeTrail.widthMultiplier = 1f;
            meleeTrail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.055f), new Keyframe(1f, 0.004f));
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(new Color(0.85f, 0.95f, 1f), 0f), new GradientColorKey(new Color(0.55f, 0.75f, 1f), 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
            meleeTrail.colorGradient = grad;
            var sh = Shader.Find("Battlefield3D/FxAdditive") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            if (sh) meleeTrail.material = new Material(sh) { color = new Color(0.75f, 0.9f, 1f, 0.8f) };
        }

        void BeginHitstop(float seconds)
        {
            if (Time.timeScale < 0.2f) return;
            hitstopUntil = Time.unscaledTime + seconds;
            Time.timeScale = 0.05f;
        }

        void TickHitstop()
        {
            if (hitstopUntil < 0f) return;
            if (Time.unscaledTime < hitstopUntil) return;
            hitstopUntil = -1f;
            if (PauseMenuController.Instance && PauseMenuController.Instance.IsPaused) return;
            Time.timeScale = 1f;
        }

        void OnDisable()
        {
            if (hitstopUntil >= 0f)
            {
                hitstopUntil = -1f;
                if (!PauseMenuController.Instance || !PauseMenuController.Instance.IsPaused)
                    Time.timeScale = 1f;
            }
        }

        void ExecuteHitscan(float damage, float range, float spreadDeg)
        {
            Camera cam = MatchContext.GetCamera();
            if (!cam) return;

            Ray centerRay = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 dir = ApplySpread(centerRay.direction, spreadDeg);
            Vector3 targetPt = centerRay.origin + dir * range;
            if (RaycastNoSelf(centerRay.origin, dir, range, out RaycastHit screenHit))
                targetPt = screenHit.point;

            Transform muzzle = GetActiveMuzzle();
            Vector3 muzzlePos = muzzle ? muzzle.position : centerRay.origin + cam.transform.forward * 0.45f;
            Vector3 toTarget = targetPt - muzzlePos;
            float dist = toTarget.magnitude;
            Vector3 shotDir = dist > 0.01f ? toTarget / dist : dir;

            bool hit = RaycastNoSelf(muzzlePos, shotDir, Mathf.Min(range, dist + 0.4f), out RaycastHit finalHit);
            bool rifle = currentForm == CombatForm.Assault;
            if (rifle && muzzle)
                RifleShotFx.PlayMuzzleFlash(muzzle);
            else
                GunshotFx.Muzzle(muzzlePos, shotDir);
            BotAIController.BroadcastGunshot(muzzlePos, ownerTeam ? ownerTeam.TeamId : 1);

            if (!hit) return;
            var dmg = finalHit.collider.GetComponentInParent<IDamageable>();
            if (dmg != null && dmg.IsAlive)
            {
                dmg.TakeDamage(damage, finalHit.point, finalHit.normal);
                BattleAudioManager.PlayHitMarker();
                OnHitMarker?.Invoke(true);
                if (rifle)
                    RifleShotFx.SpawnImpact(finalHit.point, finalHit.normal, finalHit.collider);
            }
            else if (rifle)
            {
                RifleShotFx.SpawnImpact(finalHit.point, finalHit.normal, finalHit.collider);
            }
            else
            {
                GunshotFx.WorldHit(finalHit.point, finalHit.normal);
            }
        }

        void TickHeavyArtillery()
        {
            var predictor = ArtilleryTrajectoryPredictor.Ensure();
            bool mobile = InputRouter.IsMobileActive;
            bool want = mobile ? attackHeld : aimHeld;
            bool ready = Time.time >= nextAttackTime;
            var inp = InputRouter.Current;
            bool lookOk = mobile || UnityEngine.Cursor.lockState == CursorLockMode.Locked;

            if (ready && lookOk && !mobile)
            {
                heavyPitch += inp.GetWeaponScrollDelta() * 90f;
                if (want) heavyPitch += inp.GetLookDelta().y * 8f;
            }
            else if (ready && lookOk && want)
                heavyPitch += inp.GetLookDelta().y * 0.05f;
            heavyPitch = Mathf.Clamp(heavyPitch, ArtilleryBallistics.MinPitch, ArtilleryBallistics.MaxPitch);

            bool show = ready && lookOk && (mobile ? want : true);
            if (show)
            {
                if (want && !heavyAimPrev) artilleryYaw = 0f;
                HeavyAimPose(out Vector3 origin, out Vector3 velocity);
                int team = ownerTeam ? ownerTeam.TeamId : -1;
                predictor.Show(origin, velocity, hitMask, transform, team);
            }
            else
                predictor.Hide();

            // 电脑左键直接发射。右键只负责看弹道，松开时如果这次瞄准还没打过，也发射。
            bool clickFire = !mobile && lookOk && ready && inp.GetFireDown();
            bool releaseFire = heavyAimPrev && !want && ready && !heavySuppressRelease;
            if (clickFire || releaseFire)
            {
                LaunchArtillery();
                heavyAimPrev = false;
                heavySuppressRelease = clickFire && want;
                return;
            }
            if (!want) heavySuppressRelease = false;
            heavyAimPrev = want && ready;
        }

        void HeavyAimPose(out Vector3 origin, out Vector3 velocity)
        {
            Camera cam = MatchContext.GetCamera();
            Vector3 flat = cam ? cam.transform.forward : transform.forward;
            flat.y = 0f;
            if (flat.sqrMagnitude < 1e-6f) flat = transform.forward;
            flat = Quaternion.Euler(0f, artilleryYaw, 0f) * flat;
            velocity = ArtilleryBallistics.Velocity(flat, heavyPitch);
            Transform muzzle = GetActiveMuzzle();
            origin = muzzle ? muzzle.position : (cam ? cam.transform.position + cam.transform.forward * 0.55f : transform.position + Vector3.up * 1.4f);
        }

        void LaunchArtillery()
        {
            float cost = GetFormEnergyCost(CombatForm.Heavy);
            if (cost > 0f && currentEnergy < cost)
            {
                OnStatusNotice?.Invoke($"能量不足（需要 {cost:0}），请吸收能量球或切近战形态");
                nextAttackTime = Time.time + 0.35f;
                return;
            }
            if (cost > 0f)
            {
                currentEnergy = Mathf.Max(0f, currentEnergy - cost);
                OnEnergyChanged?.Invoke(currentEnergy, maxEnergy);
            EventBus.Publish(new EnergyChanged(currentEnergy, maxEnergy));
            }
            nextAttackTime = Time.time + 1.20f;
            AddRecoil(3.10f, 0.95f, 0.045f, 1.35f);
            BattleAudioManager.PlayHeavyShot();
            HeavyAimPose(out Vector3 origin, out Vector3 velocity);
            Transform muzzle = GetActiveMuzzle();
            Vector3 muzzlePos = muzzle ? muzzle.position : origin;
            GunshotFx.Muzzle(muzzlePos, velocity);
            BotAIController.BroadcastGunshot(muzzlePos, ownerTeam ? ownerTeam.TeamId : 1, 1.1f);
            int team = ownerTeam ? ownerTeam.TeamId : -1;
            ArtilleryShell.Launch(origin, velocity, hitMask, transform, team);
            if (ArtilleryTrajectoryPredictor.Instance) ArtilleryTrajectoryPredictor.Instance.Hide();
        }

        public void ResolveArtilleryImpact(Vector3 blastPt, Vector3 blastNormal)
        {
            if (blastNormal.sqrMagnitude < 1e-6f) blastNormal = Vector3.up;
            ExplosionVfx.Spawn(blastPt, blastNormal);
            BattleAudioManager.PlayExplosion(blastPt);
            BotAIController.BroadcastGunshot(blastPt, ownerTeam ? ownerTeam.TeamId : 1, 1.4f);

            float blastRadius = ArtilleryBallistics.BlastRadius;
            int count = Physics.OverlapSphereNonAlloc(blastPt, blastRadius, overlapBuf, hitMask, QueryTriggerInteraction.Ignore);
            bool hitAny = false;
            for (int i = 0; i < count; i++)
            {
                var col = overlapBuf[i];
                if (!col || col.transform == transform || col.transform.IsChildOf(transform)) continue;
                if (IsFriendly(col)) continue;
                var dmg = col.GetComponentInParent<IDamageable>();
                if (dmg != null && dmg.IsAlive)
                {
                    float d = Vector3.Distance(blastPt, col.ClosestPoint(blastPt));
                    float falloff = Mathf.Lerp(1f, 0.45f, Mathf.Clamp01(d / blastRadius));
                    dmg.TakeDamage(120f * falloff, blastPt, Vector3.up);
                    hitAny = true;
                }
            }
            if (hitAny)
            {
                BattleAudioManager.PlayHitMarker();
                OnHitMarker?.Invoke(true);
            }
        }

        bool RaycastNoSelf(Vector3 origin, Vector3 dir, float maxDist, out RaycastHit bestHit)
        {
            bestHit = default;
            int count = Physics.RaycastNonAlloc(origin, dir, rayBuf, maxDist, hitMask, QueryTriggerInteraction.Ignore);
            float minDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                var col = rayBuf[i].collider;
                if (!col || col.transform == transform || col.transform.IsChildOf(transform)) continue;
                if (IsFriendly(col)) continue;
                if (rayBuf[i].distance < minDist)
                {
                    minDist = rayBuf[i].distance;
                    bestHit = rayBuf[i];
                    found = true;
                }
            }
            return found;
        }

        bool IsFriendly(Collider col)
        {
            if (!ownerTeam) return false;
            var hitTeam = col.GetComponentInParent<TeamComponent>();
            return hitTeam && ownerTeam.IsFriendlyTo(hitTeam);
        }

        void AddRecoil(float pitch, float yaw, float kick, float roll = 0.65f)
        {
            if (weaponSway)
                weaponSway.AddRecoil(pitch * 1.4f, yaw * 1.2f, kick, 7.5f, 15.5f, 22f);
            if (perspective)
                perspective.AddCameraRecoil(pitch, yaw, roll, 210f, 14.5f);
        }

        Transform GetActiveMuzzle()
        {
            bool inFpp = !perspective || perspective.IsEffectivelyFirstPerson;
            if (inFpp && fppMuzzle) return fppMuzzle;
            if (!inFpp && tppMuzzle) return tppMuzzle;
            return fppMuzzle ? fppMuzzle : tppMuzzle;
        }

        // --- 4 形态 3D 手持模型构建（近战刀 / 红点步枪 / 压制炮筒 / 狙击，零 MeshCollider） ---

        void RebuildHeldVisual()
        {
            if (fppModelGo) Destroy(fppModelGo);
            if (tppModelGo) Destroy(tppModelGo);
            fppModelGo = tppModelGo = null;
            fppMuzzle = tppMuzzle = null;
            fppRenderers = null;
            fppRendererEnabled = null;

            if (perspective && perspective.FppWeaponHolder)
            {
                fppModelGo = BuildFormModel(currentForm, perspective.FppWeaponHolder, true, out fppMuzzle);
                fppModelGo.name = $"Form_{currentForm}_FPP";
                RememberFppRenderers();
            }
            if (perspective && perspective.TppWeaponMount)
            {
                tppModelGo = BuildFormModel(currentForm, perspective.TppWeaponMount, false, out tppMuzzle);
                tppModelGo.name = $"Form_{currentForm}_TPP";
            }
        }

        GameObject BuildFormModel(CombatForm form, Transform parent, bool isFpp, out Transform muzzle)
        {
            muzzle = null;
            string fpsId = form == CombatForm.Melee ? "fps_knife"
                : form == CombatForm.Assault ? "fps_rifle"
                : form == CombatForm.Sniper ? "fps_sniper"
                : "fps_cannon";
            var prefab = LootCatalog.GetOrBuildWeaponPrefab(fpsId);
            if (!prefab && form == CombatForm.Assault)
                prefab = LootCatalog.GetOrBuildWeaponPrefab("m416");
            else if (!prefab && form == CombatForm.Sniper)
                prefab = LootCatalog.GetOrBuildWeaponPrefab("awm");
            if (prefab)
            {
                var go = Instantiate(prefab, parent);
                go.SetActive(true);
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                StripVisual(go, isFpp);
                muzzle = go.transform.Find("MuzzlePoint");
                return go;
            }

            EnsureSharedMats();
            var root = new GameObject("FormModel");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;

            if (form == CombatForm.Melee)
            {
                // 战术近战刀
                AddPart(root.transform, "Handle", PrimitiveType.Cube, new Vector3(0f, 0f, 0f), new Vector3(0.028f, 0.11f, 0.032f), darkSteelMat, isFpp);
                AddPart(root.transform, "Guard", PrimitiveType.Cube, new Vector3(0f, 0.06f, 0.005f), new Vector3(0.052f, 0.014f, 0.044f), accentMat, isFpp);
                AddPart(root.transform, "Blade", PrimitiveType.Cube, new Vector3(0f, 0.18f, 0.012f), new Vector3(0.012f, 0.24f, 0.036f), bladeMat, isFpp);
                var m = new GameObject("MuzzlePoint").transform;
                m.SetParent(root.transform, false);
                m.localPosition = new Vector3(0f, 0.28f, 0.02f);
                muzzle = m;
            }
            else
            {
                // 压制炮筒（RPG / 能量重炮，补全前后封口、顶轨与握把连接块，无任何中空缺口）
                AddPart(root.transform, "Tube", PrimitiveType.Cylinder, new Vector3(0f, 0.06f, 0.04f), new Vector3(0.11f, 0.38f, 0.11f), darkSteelMat, isFpp, Quaternion.Euler(90f, 0f, 0f));
                AddPart(root.transform, "FrontRing", PrimitiveType.Cylinder, new Vector3(0f, 0.06f, 0.42f), new Vector3(0.135f, 0.04f, 0.135f), accentMat, isFpp, Quaternion.Euler(90f, 0f, 0f));
                AddPart(root.transform, "FrontCoreCap", PrimitiveType.Cylinder, new Vector3(0f, 0.06f, 0.41f), new Vector3(0.088f, 0.03f, 0.088f), darkSteelMat, isFpp, Quaternion.Euler(90f, 0f, 0f));
                AddPart(root.transform, "RearBell", PrimitiveType.Cylinder, new Vector3(0f, 0.06f, -0.34f), new Vector3(0.135f, 0.05f, 0.135f), accentMat, isFpp, Quaternion.Euler(90f, 0f, 0f));
                AddPart(root.transform, "RearEndCap", PrimitiveType.Cylinder, new Vector3(0f, 0.06f, -0.35f), new Vector3(0.11f, 0.03f, 0.11f), darkSteelMat, isFpp, Quaternion.Euler(90f, 0f, 0f));
                AddPart(root.transform, "TopRail", PrimitiveType.Cube, new Vector3(0f, 0.125f, 0.04f), new Vector3(0.036f, 0.022f, 0.42f), darkSteelMat, isFpp);
                AddPart(root.transform, "GripMount", PrimitiveType.Cube, new Vector3(0f, 0.015f, 0.06f), new Vector3(0.048f, 0.045f, 0.09f), darkSteelMat, isFpp);
                AddPart(root.transform, "Grip", PrimitiveType.Cube, new Vector3(0f, -0.045f, 0.06f), new Vector3(0.036f, 0.11f, 0.045f), darkSteelMat, isFpp);
                var m = new GameObject("MuzzlePoint").transform;
                m.SetParent(root.transform, false);
                m.localPosition = new Vector3(0f, 0.06f, 0.48f);
                muzzle = m;
            }
            return root;
        }

        static void AddPart(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat, bool noShadow, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            Destroy(go.GetComponent<Collider>());
            var r = go.GetComponent<Renderer>();
            if (r)
            {
                r.sharedMaterial = mat;
                if (noShadow) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; }
            }
        }

        static void StripVisual(GameObject go, bool noShadow)
        {
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) Destroy(c);
            if (!noShadow) return;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        static void EnsureSharedMats()
        {
            var sh = Shader.Find("Standard") ?? Shader.Find("Diffuse");
            if (!darkSteelMat)
            {
                darkSteelMat = new Material(sh) { color = new Color(0.16f, 0.19f, 0.22f) };
                if (darkSteelMat.HasProperty("_Glossiness")) darkSteelMat.SetFloat("_Glossiness", 0.07f);
            }
            if (!bladeMat)
            {
                bladeMat = new Material(sh) { color = new Color(0.76f, 0.82f, 0.88f) };
                if (bladeMat.HasProperty("_Glossiness")) bladeMat.SetFloat("_Glossiness", 0.08f);
            }
            if (!accentMat)
            {
                accentMat = new Material(sh) { color = new Color(0.95f, 0.62f, 0.16f) };
                if (accentMat.HasProperty("_Glossiness")) accentMat.SetFloat("_Glossiness", 0.06f);
            }
        }

        static Vector3 ApplySpread(Vector3 dir, float spreadDeg)
        {
            if (spreadDeg <= 0.001f) return dir.normalized;
            return (Quaternion.Euler(UnityEngine.Random.Range(-spreadDeg, spreadDeg), UnityEngine.Random.Range(-spreadDeg, spreadDeg), 0f) * dir).normalized;
        }

    }
}
