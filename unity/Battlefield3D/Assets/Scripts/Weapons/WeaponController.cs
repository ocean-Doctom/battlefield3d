using System;
using UnityEngine;
using Battlefield3D.AI;
using Battlefield3D.Core;

namespace Battlefield3D.Combat
{
    public class WeaponAttachmentState
    {
        public string scopeId;
        public string muzzleId;
        public string gripId;
        public string magazineId;

        public string Get(AttachmentSlot slot)
        {
            switch (slot)
            {
                case AttachmentSlot.Scope: return scopeId;
                case AttachmentSlot.Muzzle: return muzzleId;
                case AttachmentSlot.Grip: return gripId;
                case AttachmentSlot.Magazine: return magazineId;
                default: return null;
            }
        }

        public void Set(AttachmentSlot slot, string id)
        {
            switch (slot)
            {
                case AttachmentSlot.Scope: scopeId = id; break;
                case AttachmentSlot.Muzzle: muzzleId = id; break;
                case AttachmentSlot.Grip: gripId = id; break;
                case AttachmentSlot.Magazine: magazineId = id; break;
            }
        }

        public void Clear()
        {
            scopeId = muzzleId = gripId = magazineId = null;
        }
    }

    public class WeaponController : MonoBehaviour
    {
        [Header("双武器槽位")]
        [SerializeField] WeaponData[] weaponSlots = new WeaponData[2];
        [SerializeField] int activeSlot;
        [Tooltip("PUBG 搜刮模式：开局空手落地，不携带任何枪支，需在地图上拾取")]
        [SerializeField] bool startUnarmed = true;

        [Header("视角与开镜选项")]
        [SerializeField] PerspectiveController perspective;
        [SerializeField] WeaponSway weaponSway;
        TeamComponent ownerTeam;
        [SerializeField] float defaultFov = 74f;
        [Tooltip("第三人称按住右键时始终平滑切入第一人称机瞄，松开恢复第三人称")]
        [SerializeField] bool tppAdsSwitchToFpp = true;
        [SerializeField] float fppAimDistance = 0.38f;
        [SerializeField] float globalRecoilScale = 0.5f;

        [Header("射线与特效")]
        [SerializeField] LayerMask hitMask = ~0;
        [SerializeField] float decalLifetime = 8f;

        int[] magAmmo;
        int[] reserveAmmo;
        WeaponAttachmentState[] slotAttachments;
        Func<AmmoType, int> ammoQueryProvider;
        Func<AmmoType, int, int> ammoConsumeProvider;
        GameObject fppWeaponGo;
        GameObject tppWeaponGo;
        Transform fppMuzzle;
        Transform tppMuzzle;
        Transform fppAimPoint;

        bool fireHeld;
        HealthComponent health;
        bool semiAutoShotConsumed;
        bool aimHeld;
        bool isHolstered;
        bool isReloading;
        float reloadTimer;
        float nextFireTime;
        float dynamicSpread;
        float adsWeight;
        float currentFov;
        int burstShotCount;
        readonly RaycastHit[] rayHitBuf = new RaycastHit[24];

        [Header("空手拳击")]
        [SerializeField] float punchDamage = 14f;
        [SerializeField] float punchRange = 1.7f;
        [SerializeField] float punchInterval = 0.42f;
        const float PunchDuration = 0.36f;
        const float PunchImpactTime = 0.11f;
        float punchTimer = -1f;
        float nextPunchTime;
        float lastPunchTime = -10f;
        bool punchRight;
        bool punchImpactDone = true;
        bool punchQueued;

        CharacterController charCtrl;

        public event Action<bool> OnHitMarker;
        public event Action OnWeaponsChanged;

        public bool StartUnarmed => startUnarmed;
        public WeaponData CurrentWeapon => (weaponSlots != null && activeSlot >= 0 && activeSlot < weaponSlots.Length) ? weaponSlots[activeSlot] : null;
        public int SlotCount => weaponSlots != null ? weaponSlots.Length : 0;
        public WeaponData GetSlotData(int i) => (weaponSlots != null && i >= 0 && i < weaponSlots.Length) ? weaponSlots[i] : null;
        public int GetSlotMag(int i) => (magAmmo != null && i >= 0 && i < magAmmo.Length) ? magAmmo[i] : 0;
        public int GetSlotReserve(int i)
        {
            var data = GetSlotData(i);
            if (!data) return 0;
            if (ammoQueryProvider != null && data.ammoType != AmmoType.None)
                return ammoQueryProvider(data.ammoType);
            return (reserveAmmo != null && i >= 0 && i < reserveAmmo.Length) ? reserveAmmo[i] : 0;
        }
        public int ActiveSlot => activeSlot;
        public int CurrentMag => GetSlotMag(activeSlot);
        public int CurrentReserve => GetSlotReserve(activeSlot);
        public bool IsReloading => isReloading;
        public bool IsHolstered => isHolstered;
        public bool IsBareHanded => isHolstered || CurrentWeapon == null;
        /// <summary>出拳进度 0..1（未出拳时为 -1）。</summary>
        public float PunchProgress => punchTimer < 0f ? -1f : Mathf.Clamp01(punchTimer / PunchDuration);
        public bool PunchRightHand => punchRight;
        /// <summary>出拳后保持格斗架势的权重（1 = 双拳护脸）。</summary>
        public float GuardWeight => Mathf.Clamp01(1f - (Time.time - lastPunchTime - 1.1f) / 0.35f);
        public float ReloadProgress
        {
            get
            {
                float rt = GetSlotEffectiveReloadTime(activeSlot);
                return (isReloading && rt > 0.01f) ? 1f - Mathf.Clamp01(reloadTimer / rt) : 0f;
            }
        }
        public bool IsAiming => aimHeld;
        public float CurrentSpreadAngle => CurrentWeapon
            ? Mathf.Lerp(CurrentWeapon.hipSpreadAngle, CurrentWeapon.adsSpreadAngle * GetSlotEffectiveSpreadMult(activeSlot), adsWeight) + dynamicSpread
            : 1.5f;
        public float TargetFov => currentFov > 1f ? currentFov : defaultFov;
        public bool TppAdsSwitchToFpp { get => tppAdsSwitchToFpp; set => tppAdsSwitchToFpp = value; }

        void Awake()
        {
            if (!perspective) perspective = GetComponent<PerspectiveController>();
            if (!weaponSway) weaponSway = GetComponent<WeaponSway>();
            ownerTeam = GetComponent<TeamComponent>();
            tppAdsSwitchToFpp = true;
            currentFov = defaultFov;
            if (weaponSlots == null || weaponSlots.Length < 2)
                weaponSlots = new WeaponData[2];
            if (startUnarmed)
            {
                for (int i = 0; i < weaponSlots.Length; i++)
                    weaponSlots[i] = null;
                activeSlot = 0;
                isHolstered = false;
            }
            InitAmmo();
        }

        void Start()
        {
            EquipSlot(activeSlot);
        }

        void InitAmmo()
        {
            int count = weaponSlots != null ? weaponSlots.Length : 0;
            magAmmo = new int[count];
            reserveAmmo = new int[count];
            slotAttachments = new WeaponAttachmentState[count];
            for (int i = 0; i < count; i++)
            {
                slotAttachments[i] = new WeaponAttachmentState();
                if (!weaponSlots[i]) continue;
                magAmmo[i] = weaponSlots[i].magazineSize;
                reserveAmmo[i] = weaponSlots[i].reserveAmmo;
            }
        }

        public void BindAmmoProvider(Func<AmmoType, int> queryFunc, Func<AmmoType, int, int> consumeFunc)
        {
            ammoQueryProvider = queryFunc;
            ammoConsumeProvider = consumeFunc;
        }

        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (!health) health = GetComponent<HealthComponent>();
            if (health && !health.IsAlive)
            {
                fireHeld = false;
                aimHeld = false;
                return;
            }
            ReadPcInput();
            TickPunch(dt);
            TickReload(dt);
            TickAimAndPose(dt);
            TickFire();
            dynamicSpread = Mathf.Lerp(dynamicSpread, 0f, 1f - Mathf.Exp(-8f * dt));
        }

        // --- 跨平台解耦公共接口（PC 键鼠 / 安卓触屏 UI 均可直接绑定） ---

        public void SetFireInput(bool held)
        {
            if (held && !fireHeld && IsBareHanded) punchQueued = true;
            if (!held)
            {
                semiAutoShotConsumed = false;
                burstShotCount = 0;
            }
            fireHeld = held;
        }

        public void TriggerFire()
        {
            if (health && !health.IsAlive) return;
            TryFireShot();
        }

        public void SetAimInput(bool aiming)
        {
            aimHeld = aiming;
        }

        public void ToggleAim()
        {
            aimHeld = !aimHeld;
        }

        public void ToggleHolster()
        {
            SetHolstered(!isHolstered);
        }

        public void SetHolstered(bool holstered)
        {
            isHolstered = holstered;
            if (isHolstered)
            {
                fireHeld = false;
                aimHeld = false;
                isReloading = false;
            }
            if (fppWeaponGo) fppWeaponGo.SetActive(!isHolstered);
            if (tppWeaponGo) tppWeaponGo.SetActive(!isHolstered);
        }

        public void TriggerReload()
        {
            var data = CurrentWeapon;
            if (!data || isReloading || isHolstered) return;
            int maxMag = GetSlotEffectiveMagSize(activeSlot);
            int availReserve = GetSlotReserve(activeSlot);
            if (magAmmo[activeSlot] >= maxMag || availReserve <= 0) return;
            aimHeld = false;
            isReloading = true;
            reloadTimer = GetSlotEffectiveReloadTime(activeSlot);
        }

        public void SwitchWeapon(int slotIndex)
        {
            if (weaponSlots == null || slotIndex < 0 || slotIndex >= weaponSlots.Length) return;
            if (!weaponSlots[slotIndex]) return;
            aimHeld = false;
            if (isHolstered) SetHolstered(false);
            if (slotIndex == activeSlot && (fppWeaponGo || tppWeaponGo)) return;
            isReloading = false;
            semiAutoShotConsumed = false;
            activeSlot = slotIndex;
            EquipSlot(activeSlot);
            OnWeaponsChanged?.Invoke();
        }

        public void SwitchNextWeapon()
        {
            if (weaponSlots == null || weaponSlots.Length <= 1) return;
            SwitchWeapon((activeSlot + 1) % weaponSlots.Length);
        }

        public void ApplyPreselectedPrimaryWeapon(WeaponData data)
        {
            if (startUnarmed) return;
            if (!data || weaponSlots == null || weaponSlots.Length == 0) return;
            weaponSlots[0] = data;
            if (magAmmo != null && magAmmo.Length > 0) magAmmo[0] = data.magazineSize;
            if (reserveAmmo != null && reserveAmmo.Length > 0) reserveAmmo[0] = data.reserveAmmo;
            if (activeSlot == 0) EquipSlot(0);
            OnWeaponsChanged?.Invoke();
        }

        /// <summary>
        /// 在指定槽位装备新武器（PUBG 拾取/替换接口），返回被替换掉的旧武器信息（若该槽位原本有枪）。
        /// </summary>
        public bool EquipWeaponInSlot(int slotIndex, WeaponData data, int loadedMag, out WeaponData replacedWeapon, out int replacedMag, out string[] replacedAttachments)
        {
            replacedWeapon = null;
            replacedMag = 0;
            replacedAttachments = null;
            if (!data || weaponSlots == null || slotIndex < 0 || slotIndex >= weaponSlots.Length) return false;

            if (weaponSlots[slotIndex])
            {
                UnequipWeaponSlot(slotIndex, out replacedWeapon, out replacedMag, out replacedAttachments);
            }

            weaponSlots[slotIndex] = data;
            if (slotAttachments[slotIndex] == null) slotAttachments[slotIndex] = new WeaponAttachmentState();
            slotAttachments[slotIndex].Clear();
            magAmmo[slotIndex] = loadedMag >= 0 ? Mathf.Clamp(loadedMag, 0, data.magazineSize) : 0;

            // 如果当前空手或刚好替换当前激活槽位，立即切出该武器
            if (CurrentWeapon == null || activeSlot == slotIndex)
            {
                activeSlot = slotIndex;
                isHolstered = false;
                isReloading = false;
                aimHeld = false;
                EquipSlot(activeSlot);
            }
            OnWeaponsChanged?.Invoke();
            return true;
        }

        public bool UnequipWeaponSlot(int slotIndex, out WeaponData removedWeapon, out int remainingMag, out string[] removedAttachments)
        {
            removedWeapon = null;
            remainingMag = 0;
            removedAttachments = null;
            if (weaponSlots == null || slotIndex < 0 || slotIndex >= weaponSlots.Length) return false;
            if (!weaponSlots[slotIndex]) return false;

            removedWeapon = weaponSlots[slotIndex];
            remainingMag = magAmmo[slotIndex];
            var att = slotAttachments != null && slotIndex < slotAttachments.Length ? slotAttachments[slotIndex] : null;
            if (att != null)
            {
                removedAttachments = new[] { att.scopeId, att.muzzleId, att.gripId, att.magazineId };
                att.Clear();
            }

            weaponSlots[slotIndex] = null;
            magAmmo[slotIndex] = 0;

            if (activeSlot == slotIndex)
            {
                aimHeld = false;
                fireHeld = false;
                isReloading = false;
                int other = (slotIndex + 1) % weaponSlots.Length;
                if (weaponSlots[other] != null)
                {
                    activeSlot = other;
                    EquipSlot(activeSlot);
                }
                else
                {
                    EquipSlot(activeSlot); // 清空手上模型
                }
            }
            OnWeaponsChanged?.Invoke();
            return true;
        }

        public void SwapWeaponSlots()
        {
            if (weaponSlots == null || weaponSlots.Length < 2) return;
            (weaponSlots[0], weaponSlots[1]) = (weaponSlots[1], weaponSlots[0]);
            (magAmmo[0], magAmmo[1]) = (magAmmo[1], magAmmo[0]);
            (reserveAmmo[0], reserveAmmo[1]) = (reserveAmmo[1], reserveAmmo[0]);
            (slotAttachments[0], slotAttachments[1]) = (slotAttachments[1], slotAttachments[0]);
            aimHeld = false;
            isReloading = false;
            EquipSlot(activeSlot);
            OnWeaponsChanged?.Invoke();
        }

        public string GetAttachment(int slotIndex, AttachmentSlot attachSlot)
        {
            if (slotAttachments == null || slotIndex < 0 || slotIndex >= slotAttachments.Length || slotAttachments[slotIndex] == null)
                return null;
            return slotAttachments[slotIndex].Get(attachSlot);
        }

        public bool CanAttach(int slotIndex, string itemId)
        {
            var w = GetSlotData(slotIndex);
            var def = LootCatalog.GetItem(itemId);
            if (!w || def == null || def.category != ItemCategory.Attachment) return false;
            switch (def.attachmentSlot)
            {
                case AttachmentSlot.Scope: return w.supportsScope;
                case AttachmentSlot.Muzzle: return w.supportsMuzzle;
                case AttachmentSlot.Grip: return w.supportsGrip;
                case AttachmentSlot.Magazine: return w.supportsMagazine;
                default: return false;
            }
        }

        public string SetAttachment(int slotIndex, AttachmentSlot attachSlot, string newItemId)
        {
            if (slotAttachments == null || slotIndex < 0 || slotIndex >= slotAttachments.Length) return null;
            if (slotAttachments[slotIndex] == null) slotAttachments[slotIndex] = new WeaponAttachmentState();
            string prev = slotAttachments[slotIndex].Get(attachSlot);
            slotAttachments[slotIndex].Set(attachSlot, newItemId);
            int maxMag = GetSlotEffectiveMagSize(slotIndex);
            if (magAmmo[slotIndex] > maxMag) magAmmo[slotIndex] = maxMag;
            OnWeaponsChanged?.Invoke();
            return prev;
        }

        public int GetSlotEffectiveMagSize(int slotIndex)
        {
            var w = GetSlotData(slotIndex);
            if (!w) return 0;
            int bonus = 0;
            var magDef = LootCatalog.GetItem(GetAttachment(slotIndex, AttachmentSlot.Magazine));
            if (magDef != null) bonus += magDef.magBonus;
            return Mathf.Max(1, w.magazineSize + bonus);
        }

        public float GetSlotEffectiveReloadTime(int slotIndex)
        {
            var w = GetSlotData(slotIndex);
            if (!w) return 1.5f;
            float mult = 1f;
            var magDef = LootCatalog.GetItem(GetAttachment(slotIndex, AttachmentSlot.Magazine));
            if (magDef != null && magDef.reloadTimeMult > 0.1f) mult *= magDef.reloadTimeMult;
            return Mathf.Max(0.4f, w.reloadTime * mult);
        }

        public float GetSlotEffectiveAdsFov(int slotIndex)
        {
            var w = GetSlotData(slotIndex);
            if (!w) return defaultFov;
            var scopeDef = LootCatalog.GetItem(GetAttachment(slotIndex, AttachmentSlot.Scope));
            if (scopeDef != null && scopeDef.adsFovOverride > 4f) return scopeDef.adsFovOverride;
            return w.adsFov;
        }

        public float GetSlotEffectiveRecoilMult(int slotIndex)
        {
            float mult = 1f;
            var muz = LootCatalog.GetItem(GetAttachment(slotIndex, AttachmentSlot.Muzzle));
            if (muz != null && muz.recoilMult > 0.1f) mult *= muz.recoilMult;
            var grip = LootCatalog.GetItem(GetAttachment(slotIndex, AttachmentSlot.Grip));
            if (grip != null && grip.recoilMult > 0.1f) mult *= grip.recoilMult;
            return mult;
        }

        public float GetSlotEffectiveSpreadMult(int slotIndex)
        {
            float mult = 1f;
            var scope = LootCatalog.GetItem(GetAttachment(slotIndex, AttachmentSlot.Scope));
            if (scope != null && scope.spreadMult > 0.1f) mult *= scope.spreadMult;
            var muz = LootCatalog.GetItem(GetAttachment(slotIndex, AttachmentSlot.Muzzle));
            if (muz != null && muz.spreadMult > 0.1f) mult *= muz.spreadMult;
            return mult;
        }

        public float GetSlotEffectiveAdsSpeed(int slotIndex)
        {
            var w = GetSlotData(slotIndex);
            float spd = w ? w.adsTransitionSpeed : 12f;
            var scope = LootCatalog.GetItem(GetAttachment(slotIndex, AttachmentSlot.Scope));
            if (scope != null && scope.adsSpeedMult > 0.1f) spd *= scope.adsSpeedMult;
            var grip = LootCatalog.GetItem(GetAttachment(slotIndex, AttachmentSlot.Grip));
            if (grip != null && grip.adsSpeedMult > 0.1f) spd *= grip.adsSpeedMult;
            return spd;
        }

        public float GetSlotEffectiveNoiseMult(int slotIndex)
        {
            var muz = LootCatalog.GetItem(GetAttachment(slotIndex, AttachmentSlot.Muzzle));
            return (muz != null && muz.noiseMult > 0.05f) ? muz.noiseMult : 1f;
        }

        public void AddReserveAmmo(int amount)
        {
            if (amount <= 0 || reserveAmmo == null || activeSlot < 0 || activeSlot >= reserveAmmo.Length) return;
            reserveAmmo[activeSlot] += amount;
        }

        void ReadPcInput()
        {
            if (Cursor.lockState != CursorLockMode.Locked && !InputRouter.IsMobileActive)
            {
                fireHeld = false;
                aimHeld = false;
                semiAutoShotConsumed = false;
                return;
            }

            var inp = InputRouter.Current;
            if (inp.GetHolsterToggleDown()) ToggleHolster();
            if (inp.GetWeaponSlot1Down()) SwitchWeapon(0);
            if (inp.GetWeaponSlot2Down()) SwitchWeapon(1);

            if (IsBareHanded)
            {
                if (inp.GetFireDown()) punchQueued = true;
                fireHeld = false;
                aimHeld = false;
                return;
            }

            if (inp.GetFireDown())
            {
                fireHeld = true;
                semiAutoShotConsumed = false;
            }
            else if (inp.GetFireUp())
            {
                fireHeld = false;
                semiAutoShotConsumed = false;
                burstShotCount = 0;
            }

            if (InputRouter.IsMobileActive)
            {
                if (inp.GetAimToggleDown()) ToggleAim();
            }
            else
                aimHeld = inp.IsAimHeld();

            if (inp.GetReloadDown()) TriggerReload();

            float scroll = inp.GetWeaponScrollDelta();
            if (Mathf.Abs(scroll) > 0.05f) SwitchNextWeapon();
        }

        public void Punch()
        {
            if (IsBareHanded) punchQueued = true;
        }

        void TickPunch(float dt)
        {
            if (punchTimer >= 0f)
            {
                punchTimer += dt;
                if (!punchImpactDone && punchTimer >= PunchImpactTime)
                {
                    punchImpactDone = true;
                    DoPunchImpact();
                }
                if (punchTimer >= PunchDuration) punchTimer = -1f;
            }

            if (!punchQueued) return;
            punchQueued = false;
            if (!IsBareHanded || Time.time < nextPunchTime) return;
            if (!charCtrl) charCtrl = GetComponent<CharacterController>();
            var cc = charCtrl;
            if (cc && !cc.enabled) return;

            nextPunchTime = Time.time + punchInterval;
            lastPunchTime = Time.time;
            punchRight = !punchRight;
            punchTimer = 0f;
            punchImpactDone = false;
        }

        void DoPunchImpact()
        {
            var cam = MatchContext.GetCamera();
            Vector3 fwd = cam ? cam.transform.forward : transform.forward;
            Vector3 flat = new Vector3(fwd.x, 0f, fwd.z);
            if (flat.sqrMagnitude < 0.01f) flat = transform.forward;
            Vector3 dir = (flat.normalized + Vector3.up * Mathf.Clamp(fwd.y, -0.6f, 0.6f)).normalized;
            Vector3 origin = transform.position + Vector3.up * 1.35f - dir * 0.15f;

            int count = Physics.SphereCastNonAlloc(origin, 0.28f, dir, rayHitBuf, punchRange, hitMask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            RaycastHit hit = default;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                var col = rayHitBuf[i].collider;
                if (!col || col.transform == transform || col.transform.IsChildOf(transform)) continue;
                if (ownerTeam)
                {
                    var hitTeam = col.GetComponentInParent<TeamComponent>();
                    if (hitTeam && ownerTeam.IsFriendlyTo(hitTeam)) continue;
                }
                if (rayHitBuf[i].distance < best)
                {
                    best = rayHitBuf[i].distance;
                    hit = rayHitBuf[i];
                    found = true;
                }
            }
            if (!found) return;

            Vector3 point = hit.distance > 0f ? hit.point : origin + dir * 0.6f;
            Vector3 normal = hit.distance > 0f ? hit.normal : -dir;
            var target = hit.collider.GetComponentInParent<IDamageable>();
            if (target != null && target.IsAlive)
            {
                target.TakeDamage(punchDamage, point, normal);
                if (!(target is BreakableGlass)) OnHitMarker?.Invoke(true);
            }
        }

        void TickReload(float dt)
        {
            if (!isReloading) return;
            reloadTimer -= dt;
            if (reloadTimer > 0f) return;

            var data = CurrentWeapon;
            if (data)
            {
                int maxMag = GetSlotEffectiveMagSize(activeSlot);
                int need = Mathf.Max(0, maxMag - magAmmo[activeSlot]);
                int take;
                if (ammoConsumeProvider != null && data.ammoType != AmmoType.None)
                {
                    take = ammoConsumeProvider(data.ammoType, need);
                }
                else
                {
                    take = Mathf.Min(need, reserveAmmo[activeSlot]);
                    reserveAmmo[activeSlot] -= take;
                }
                magAmmo[activeSlot] += take;
            }
            isReloading = false;
            OnWeaponsChanged?.Invoke();
        }

        void TickAimAndPose(float dt)
        {
            var data = CurrentWeapon;
            bool aiming = aimHeld && !isReloading && !isHolstered && data != null;
            float speed = GetSlotEffectiveAdsSpeed(activeSlot);
            float k = 1f - Mathf.Exp(-speed * dt);
            adsWeight = Mathf.Lerp(adsWeight, aiming ? 1f : 0f, k);

            if (perspective)
            {
                if (perspective.IsThirdPerson && tppAdsSwitchToFpp)
                {
                    perspective.SetTemporaryFirstPerson(aiming);
                    perspective.SetShoulderAim(false);
                }
                else
                {
                    perspective.SetTemporaryFirstPerson(false);
                    perspective.SetShoulderAim(perspective.IsThirdPerson && aiming);
                }
            }

            float desiredFov = defaultFov;
            if (data && aiming)
            {
                bool inFpp = !perspective || perspective.IsEffectivelyFirstPerson;
                float effAdsFov = GetSlotEffectiveAdsFov(activeSlot);
                desiredFov = inFpp ? effAdsFov : Mathf.Lerp(defaultFov, effAdsFov, 0.55f);
            }
            currentFov = Mathf.Lerp(currentFov, desiredFov, k);

            if (weaponSway)
            {
                var inp = InputRouter.Current;
                Vector2 look = (Cursor.lockState == CursorLockMode.Locked || InputRouter.IsMobileActive) ? inp.GetLookDelta() : Vector2.zero;
                Vector2 mv = inp.GetMoveAxis();
                bool moving = mv.sqrMagnitude > 0.01f;
                weaponSway.Tick(dt, look.x, look.y, aiming, moving);
            }

            // 开火后约 70ms 内枪口高频随机抖动，腰射幅度大于开镜
            muzzleShake = Mathf.Max(0f, muzzleShake - dt * 14f);
            if (muzzleShake > 0f)
            {
                float amp = muzzleShake * (aiming ? 0.5f : 1f);
                shakeRot = Quaternion.Euler(
                    UnityEngine.Random.Range(-1.6f, 0.6f) * amp,
                    UnityEngine.Random.Range(-1.2f, 1.2f) * amp,
                    UnityEngine.Random.Range(-3f, 3f) * amp);
                shakePos = new Vector3(UnityEngine.Random.Range(-0.004f, 0.004f), UnityEngine.Random.Range(-0.003f, 0.004f), UnityEngine.Random.Range(-0.008f, 0f)) * amp;
            }
            else
            {
                shakeRot = Quaternion.identity;
                shakePos = Vector3.zero;
            }
            if (tppWeaponGo && data)
            {
                tppWeaponGo.transform.localPosition = data.tppLocalPosition + shakePos * 2f;
                tppWeaponGo.transform.localRotation = Quaternion.Euler(data.tppLocalEuler) * shakeRot;
            }

            if (fppWeaponGo && data)
            {
                // 确保第一人称武器始终挂载在当前激活相机的 FPP_WeaponHolder 下，绝不丢失或错位
                if (perspective && perspective.FppWeaponHolder)
                {
                    if (perspective.ActiveCamera && perspective.FppWeaponHolder.parent != perspective.ActiveCamera.transform)
                        perspective.BindCamera(perspective.ActiveCamera);
                    perspective.FppWeaponHolder.localPosition = Vector3.zero;
                    perspective.FppWeaponHolder.localRotation = Quaternion.identity;
                    perspective.FppWeaponHolder.localScale = Vector3.one;
                    if (fppWeaponGo.transform.parent != perspective.FppWeaponHolder)
                        fppWeaponGo.transform.SetParent(perspective.FppWeaponHolder, false);
                }
                if (fppWeaponGo.activeSelf == isHolstered)
                    fppWeaponGo.SetActive(!isHolstered);

                Vector3 hipPos = data.hipLocalPosition;
                Vector3 adsPos = ComputeFppAdsLocalPosition(data);
                Vector3 targetPos = Vector3.Lerp(hipPos, adsPos, adsWeight);
                if (isReloading) targetPos += new Vector3(0f, -0.14f, -0.04f);

                Vector3 swayOffset = weaponSway ? weaponSway.PositionOffset : Vector3.zero;
                Quaternion swayRot = weaponSway ? weaponSway.RotationOffset : Quaternion.identity;
                Quaternion reloadRot = isReloading ? Quaternion.Euler(20f, 8f, 26f) : Quaternion.identity;

                fppWeaponGo.transform.localPosition = targetPos + swayOffset + shakePos;
                fppWeaponGo.transform.localRotation = swayRot * reloadRot * shakeRot;
                fppWeaponGo.transform.localScale = Vector3.one;
            }
            else if (data && data.weaponPrefab && perspective && perspective.FppWeaponHolder)
            {
                EquipSlot(activeSlot);
            }
        }

        Vector3 ComputeFppAdsLocalPosition(WeaponData data)
        {
            float aimDist = Mathf.Max(fppAimDistance, 0.36f);
            if (fppAimPoint && fppWeaponGo)
            {
                // 将武器顶部 AimPoint 精确对齐到相机中心 (0, 0, aimDist)，确保枪托位于视野下方、视线沿枪顶直视枪口末端机瞄
                Vector3 aimOffset = fppWeaponGo.transform.InverseTransformPoint(fppAimPoint.position);
                return new Vector3(-aimOffset.x, -aimOffset.y, aimDist - aimOffset.z);
            }
            return new Vector3(0f, -0.105f, aimDist);
        }

        void TickFire()
        {
            var data = CurrentWeapon;
            if (!data || !fireHeld || isReloading) return;
            if (data.fireMode == FireMode.SemiAuto && semiAutoShotConsumed) return;
            if (Time.time < nextFireTime) return;

            if (TryFireShot() && data.fireMode == FireMode.SemiAuto)
                semiAutoShotConsumed = true;
        }

        bool TryFireShot()
        {
            var data = CurrentWeapon;
            if (!data || isReloading || Time.time < nextFireTime) return false;
            if (magAmmo[activeSlot] <= 0)
            {
                TriggerReload();
                return false;
            }

            nextFireTime = Time.time + data.FireInterval;
            magAmmo[activeSlot]--;
            burstShotCount++;
            dynamicSpread = Mathf.Min(dynamicSpread + 0.35f, 3.2f);

            if (weaponSway)
            {
                float attMult = GetSlotEffectiveRecoilMult(activeSlot);
                float mult = globalRecoilScale * attMult * (burstShotCount == 1 ? data.firstShotRecoilMultiplier : 1f) * (aimHeld ? data.adsRecoilMultiplier : 1f);
                weaponSway.AddRecoil(
                    data.recoilPitch * mult,
                    data.recoilYaw * mult,
                    data.recoilKickback * mult,
                    data.maxRecoilPitch * globalRecoilScale * attMult,
                    data.recoilReturnSpeed,
                    data.recoilSnappiness);
            }

            muzzleShake = 1f;
            FireBallisticRay(data);
            return true;
        }

        float muzzleShake;
        Quaternion shakeRot = Quaternion.identity;
        Vector3 shakePos;

        void FireBallisticRay(WeaponData data)
        {
            Camera cam = MatchContext.GetCamera();
            if (!cam) return;

            // 1. 屏幕中心主射线（忽略 Player 自身）确定目标点 targetPoint
            Ray centerRay = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Vector3 spreadDir = ApplySpread(centerRay.direction, CurrentSpreadAngle);
            Vector3 targetPoint = centerRay.origin + spreadDir * data.range;

            if (RaycastIgnoringSelf(centerRay.origin, spreadDir, data.range, out RaycastHit screenHit))
                targetPoint = screenHit.point;

            // 2. 第三人称视差修正 + 防卡墙：从当前激活武器的 MuzzlePoint 向 targetPoint 二次验证
            Transform muzzle = GetActiveMuzzle();
            Vector3 muzzlePos = muzzle ? muzzle.position : centerRay.origin + cam.transform.forward * 0.45f;
            Vector3 muzzleVec = targetPoint - muzzlePos;
            float muzzleDist = muzzleVec.magnitude;
            Vector3 muzzleDir = muzzleDist > 0.001f ? muzzleVec / muzzleDist : spreadDir;

            RaycastHit finalHit;
            bool hasHit = RaycastIgnoringSelf(muzzlePos, muzzleDir, Mathf.Min(data.range, muzzleDist + 0.35f), out finalHit);

            GunshotFx.Muzzle(muzzlePos, muzzleDir);
            if (!ownerTeam) ownerTeam = GetComponent<TeamComponent>();
            BotAIController.BroadcastGunshot(muzzlePos, ownerTeam ? ownerTeam.TeamId : 1, GetSlotEffectiveNoiseMult(activeSlot));

            if (!hasHit) return;

            var damageable = finalHit.collider.GetComponentInParent<IDamageable>();
            if (damageable is BreakableGlass glass)
            {
                glass.TakeDamage(data.damage, finalHit.point, finalHit.normal);
            }
            else if (damageable != null && damageable.IsAlive)
            {
                damageable.TakeDamage(data.damage, finalHit.point, finalHit.normal);
                OnHitMarker?.Invoke(true);
            }
            else
            {
                GunshotFx.WorldHit(finalHit.point, finalHit.normal, decalLifetime);
            }
        }

        bool RaycastIgnoringSelf(Vector3 origin, Vector3 dir, float maxDist, out RaycastHit bestHit)
        {
            bestHit = default;
            int count = Physics.RaycastNonAlloc(origin, dir, rayHitBuf, maxDist, hitMask, QueryTriggerInteraction.Ignore);
            float minDist = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                var col = rayHitBuf[i].collider;
                if (!col) continue;
                if (col.transform == transform || col.transform.IsChildOf(transform)) continue;
                // 友军免伤：自动忽略同 TeamID 队友碰撞体
                if (ownerTeam)
                {
                    var hitTeam = col.GetComponentInParent<TeamComponent>();
                    if (hitTeam && ownerTeam.IsFriendlyTo(hitTeam)) continue;
                }
                if (rayHitBuf[i].distance < minDist)
                {
                    minDist = rayHitBuf[i].distance;
                    bestHit = rayHitBuf[i];
                    found = true;
                }
            }
            return found;
        }

        Transform GetActiveMuzzle()
        {
            bool inFpp = !perspective || perspective.IsEffectivelyFirstPerson;
            if (inFpp && fppMuzzle) return fppMuzzle;
            if (!inFpp && tppMuzzle) return tppMuzzle;
            return fppMuzzle ? fppMuzzle : tppMuzzle;
        }

        void EquipSlot(int slot)
        {
            if (fppWeaponGo) Destroy(fppWeaponGo);
            if (tppWeaponGo) Destroy(tppWeaponGo);
            fppWeaponGo = null;
            tppWeaponGo = null;
            fppMuzzle = null;
            tppMuzzle = null;
            fppAimPoint = null;

            var data = CurrentWeapon;
            if (!data || !data.weaponPrefab) return;

            if (perspective && perspective.FppWeaponHolder)
            {
                fppWeaponGo = Instantiate(data.weaponPrefab, perspective.FppWeaponHolder);
                fppWeaponGo.name = data.weaponName + "_FPP";
                fppWeaponGo.transform.localPosition = data.hipLocalPosition;
                fppWeaponGo.transform.localRotation = Quaternion.identity;
                StripCollidersAndShadows(fppWeaponGo, true);
                fppMuzzle = FindChildRecursive(fppWeaponGo.transform, "MuzzlePoint");
                fppAimPoint = FindChildRecursive(fppWeaponGo.transform, "AimPoint");
            }

            if (perspective && perspective.TppWeaponMount)
            {
                tppWeaponGo = Instantiate(data.weaponPrefab, perspective.TppWeaponMount);
                tppWeaponGo.name = data.weaponName + "_TPP";
                tppWeaponGo.transform.localPosition = data.tppLocalPosition;
                tppWeaponGo.transform.localRotation = Quaternion.Euler(data.tppLocalEuler);
                StripCollidersAndShadows(tppWeaponGo, false);
                tppMuzzle = FindChildRecursive(tppWeaponGo.transform, "MuzzlePoint");
            }

            LootCatalog.ApplyGunFinish(fppWeaponGo, data.weaponId);
            LootCatalog.ApplyGunFinish(tppWeaponGo, data.weaponId);
            if (fppWeaponGo) fppWeaponGo.SetActive(!isHolstered);
            if (tppWeaponGo) tppWeaponGo.SetActive(!isHolstered);
            if (weaponSway) weaponSway.ResetOffsets();
        }

        static void StripCollidersAndShadows(GameObject go, bool disableShadows)
        {
            foreach (var col in go.GetComponentsInChildren<Collider>(true))
                Destroy(col);
            if (!disableShadows) return;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = true;
                r.gameObject.layer = 0;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
        }

        static Transform FindChildRecursive(Transform root, string targetName)
        {
            if (!root) return null;
            if (root.name == targetName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindChildRecursive(root.GetChild(i), targetName);
                if (found) return found;
            }
            return null;
        }

        static Vector3 ApplySpread(Vector3 dir, float spreadDeg)
        {
            if (spreadDeg <= 0.001f) return dir.normalized;
            float rx = UnityEngine.Random.Range(-spreadDeg, spreadDeg);
            float ry = UnityEngine.Random.Range(-spreadDeg, spreadDeg);
            return (Quaternion.Euler(rx, ry, 0f) * dir).normalized;
        }

    }
}
