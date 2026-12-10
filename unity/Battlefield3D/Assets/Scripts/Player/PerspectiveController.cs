using UnityEngine;
using Battlefield3D.Core;
using Battlefield3D.Match;

namespace Battlefield3D.Combat
{
    public enum PerspectiveMode
    {
        FirstPerson,
        ThirdPerson
    }

    public class PerspectiveController : MonoBehaviour
    {
        [Header("视角模式")]
        [SerializeField] PerspectiveMode mode = PerspectiveMode.FirstPerson;
        [SerializeField] KeyCode toggleKey = KeyCode.V;
        [SerializeField] float transitionSpeed = 12f;

        [Header("眼高与下蹲平滑")]
        [SerializeField] float standEyeHeight = 1.7f;
        [SerializeField] float crouchEyeHeight = 1.1f;
        [SerializeField] float eyeSmoothSpeed = 12f;

        [Header("第三人称越肩与防穿墙")]
        [SerializeField] Vector3 tppOffset = new Vector3(0.45f, 0.35f, -2.5f);
        [SerializeField] Vector3 tppShoulderAimOffset = new Vector3(0.42f, 0.26f, -1.45f);
        [SerializeField] float collisionRadius = 0.22f;
        [SerializeField] float collisionPadding = 0.12f;
        [SerializeField] float minCameraDistance = 0.35f;
        [SerializeField] LayerMask obstacleMask = ~0;

        [Header("挂点与视觉引用")]
        [SerializeField] Transform cameraPivot;
        [SerializeField] Transform fppWeaponHolder;
        [SerializeField] GameObject tppVisualRoot;
        [SerializeField] Transform tppWeaponMount;

        Camera activeCamera;
        CharacterController characterController;
        SoldierAnim soldierAnim;
        WeaponController weaponCtrl;
        bool externalDriven;
        bool temporaryFirstPerson;
        bool shoulderAimActive;
        float currentEyeHeight;
        float blendTpp; // 0 = FPP, 1 = TPP
        float currentDistance;
        float lastYawDeg;
        float lastPitchDeg;
        float savedNearClip = 0.2f;
        bool savedNear;
        FppArms fppArms;
        Vector3 lastFeetPos;
        bool hasLastFeetPos;
        float walkPhase;
        float animSpeed;
        readonly RaycastHit[] sphereHitBuf = new RaycastHit[16];

        enum BodyState { Ground, Freefall, Parachute, Dead, Vault }
        HealthComponent health;
        bool deathViewApplied;
        bool visualBaseCaptured;
        Vector3 visualBaseLocalPos;
        Quaternion visualBaseLocalRot;
        float visualTilt;
        float airAnimTime;

        // 欠阻尼弹簧镜头后坐力（上跳同时回落产生颤抖感，不无限上飘）
        float recoilPitch;
        float recoilPitchVel;
        float recoilYaw;
        float recoilYawVel;
        float recoilRoll;
        float recoilRollVel;
        float recoilStiffness = 210f;
        float recoilDamping = 14.5f;

        public PerspectiveMode Mode => mode;
        public bool IsThirdPerson => mode == PerspectiveMode.ThirdPerson;
        public bool IsEffectivelyFirstPerson => !IsThirdPerson || temporaryFirstPerson;
        public Camera ActiveCamera => activeCamera;
        public Transform CameraPivot => cameraPivot;
        public Transform FppWeaponHolder => fppWeaponHolder;
        public Transform TppWeaponMount => tppWeaponMount;

        void Awake()
        {
            characterController = GetComponent<CharacterController>();
            weaponCtrl = GetComponent<WeaponController>();
            currentEyeHeight = standEyeHeight;
            blendTpp = IsThirdPerson ? 1f : 0f;
            currentDistance = tppOffset.magnitude;
            EnsureHierarchy();
            BindSoldierAnim();
            RefreshVisualVisibility();
            MatchContext.RegisterPlayer(this);
        }

        void Update()
        {
            if (InputRouter.Current.GetPerspectiveToggleDown())
                TogglePerspective();
        }

        void LateUpdate()
        {
            var state = CurrentBodyState();
            if (state == BodyState.Freefall || state == BodyState.Parachute)
            {
                // 空降期间相机由 AirdropPlaneController 接管，这里只负责身体姿势
                ApplyBodyState(state, Mathf.Min(Time.deltaTime, 0.05f));
                return;
            }
            if (externalDriven) return;
            if (!activeCamera) activeCamera = ResolveLocalCamera();
            if (!activeCamera) return;

            bool crouched = characterController && characterController.height < 1.5f;
            float yawDeg = transform.eulerAngles.y;
            float pitchDeg = NormalizeAngle(activeCamera.transform.localEulerAngles.x);
            ApplyCamera(activeCamera, transform.position, yawDeg, pitchDeg, crouched, activeCamera.fieldOfView);
        }

        // --- 跨平台解耦公共接口（PC 键鼠 / 安卓触屏 UI 均可直接绑定） ---

        public void TogglePerspective()
        {
            SetPerspective(!IsThirdPerson);
        }

        public void SetPerspective(bool isThirdPerson)
        {
            mode = isThirdPerson ? PerspectiveMode.ThirdPerson : PerspectiveMode.FirstPerson;
            if (!isThirdPerson) temporaryFirstPerson = false;
            RefreshVisualVisibility();
        }

        public void SetTemporaryFirstPerson(bool active)
        {
            if (temporaryFirstPerson == active) return;
            temporaryFirstPerson = active;
            RefreshVisualVisibility();
        }

        public void SetShoulderAim(bool active)
        {
            shoulderAimActive = active;
        }

        /// <summary>
        /// 注入欠阻尼弹簧镜头后坐力：枪口瞬间上跳的同时被弹簧拉回下沉，连发时形成真实上下颤抖感。
        /// </summary>
        public void AddCameraRecoil(float kickUpDeg, float kickYawDeg, float rollDeg = 0.6f, float stiffness = 210f, float damping = 14.5f)
        {
            recoilStiffness = Mathf.Max(60f, stiffness);
            recoilDamping = Mathf.Max(6f, damping);
            float aimScale = (CombatFormController.Instance && CombatFormController.Instance.IsAiming) ? 0.72f : 1f;
            float up = Mathf.Abs(kickUpDeg) * aimScale;
            float yaw = Mathf.Abs(kickYawDeg) * aimScale;
            float roll = Mathf.Abs(rollDeg) * aimScale;

            recoilPitch = Mathf.Clamp(recoilPitch - up * 0.42f, -7.5f, 3.0f);
            recoilPitchVel -= up * 15.5f;
            recoilYawVel += Random.Range(-yaw, yaw) * 14f;
            recoilRollVel += Random.Range(-roll, roll) * 12f;
        }

        /// <summary>
        /// 预留给后续多角色/技能系统：运行时切换玩家第三人称角色模型。
        /// </summary>
        public void SetCharacterModel(GameObject characterPrefab)
        {
            if (!characterPrefab) return;
            EnsureHierarchy();
            if (!tppVisualRoot) return;
            for (int i = tppVisualRoot.transform.childCount - 1; i >= 0; i--)
            {
                var child = tppVisualRoot.transform.GetChild(i);
                if (tppWeaponMount && child == tppWeaponMount) continue;
                Destroy(child.gameObject);
            }
            InstantiateCharacterVisual(characterPrefab, tppVisualRoot.transform);
            BindSoldierAnim();
            RefreshVisualVisibility();
        }

        public void SetExternalDriven(bool driven, Camera cam = null)
        {
            externalDriven = driven;
            if (cam) BindCamera(cam);
        }

        public void BindCamera(Camera cam)
        {
            if (!cam) return;
            activeCamera = cam;
            if (!savedNear)
            {
                savedNearClip = cam.nearClipPlane > 0.04f ? cam.nearClipPlane : 0.2f;
                savedNear = true;
            }
            EnsureHierarchy();
            if (fppWeaponHolder)
            {
                if (fppWeaponHolder.parent != cam.transform)
                    fppWeaponHolder.SetParent(cam.transform, false);
                fppWeaponHolder.localPosition = Vector3.zero;
                fppWeaponHolder.localRotation = Quaternion.identity;
                fppWeaponHolder.localScale = Vector3.one;
            }
            RefreshVisualVisibility();
        }

        /// <summary>
        /// 统一更新相机与角色视觉位姿（支持外部主控或自身 LateUpdate 驱动）。
        /// </summary>
        public void ApplyCamera(Camera cam, Vector3 feetPos, float yawDeg, float pitchDeg, bool crouched, float targetFov)
        {
            if (!cam) return;
            if (activeCamera != cam) BindCamera(cam);

            lastYawDeg = yawDeg;
            lastPitchDeg = pitchDeg;

            if (externalDriven)
            {
                transform.position = feetPos;
                transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            UpdateWalkAnim(feetPos, dt);
            float desiredEye = crouched ? crouchEyeHeight : standEyeHeight;
            currentEyeHeight = Mathf.Lerp(currentEyeHeight, desiredEye, 1f - Mathf.Exp(-eyeSmoothSpeed * dt));

            float targetBlend = IsEffectivelyFirstPerson ? 0f : 1f;
            blendTpp = Mathf.Lerp(blendTpp, targetBlend, 1f - Mathf.Exp(-transitionSpeed * dt));
            if (Mathf.Abs(blendTpp - targetBlend) < 0.002f) blendTpp = targetBlend;

            // 推进欠阻尼弹簧镜头后坐力（上跳 + 回落颤抖）
            recoilPitchVel += (-recoilStiffness * recoilPitch - recoilDamping * recoilPitchVel) * dt;
            recoilPitch = Mathf.Clamp(recoilPitch + recoilPitchVel * dt, -8.0f, 3.5f);
            recoilYawVel += (-recoilStiffness * recoilYaw - recoilDamping * recoilYawVel) * dt;
            recoilYaw = Mathf.Clamp(recoilYaw + recoilYawVel * dt, -4.5f, 4.5f);
            recoilRollVel += (-recoilStiffness * recoilRoll - recoilDamping * recoilRollVel) * dt;
            recoilRoll = Mathf.Clamp(recoilRoll + recoilRollVel * dt, -3.5f, 3.5f);

            Vector3 eyePos = feetPos + Vector3.up * currentEyeHeight;
            Quaternion lookRot = Quaternion.Euler(pitchDeg + recoilPitch, yawDeg + recoilYaw, recoilRoll);

            if (cameraPivot)
            {
                cameraPivot.position = feetPos + Vector3.up * (currentEyeHeight - 0.12f);
                cameraPivot.rotation = lookRot;
            }

            Vector3 desiredTppOffset = shoulderAimActive ? tppShoulderAimOffset : tppOffset;
            Vector3 pivotPos = cameraPivot ? cameraPivot.position : eyePos;
            Vector3 idealTppPos = pivotPos + lookRot * desiredTppOffset;
            Vector3 safeTppPos = ResolveWallCollision(pivotPos, idealTppPos);

            cam.transform.position = Vector3.Lerp(eyePos, safeTppPos, blendTpp);
            cam.transform.rotation = lookRot;
            if (targetFov > 1f)
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, 1f - Mathf.Exp(-transitionSpeed * dt));

            RefreshVisualVisibility();
        }

        Vector3 ResolveWallCollision(Vector3 pivotPos, Vector3 idealPos)
        {
            Vector3 dir = idealPos - pivotPos;
            float maxDist = dir.magnitude;
            if (maxDist < 0.001f) return idealPos;
            dir /= maxDist;

            int hitCount = Physics.SphereCastNonAlloc(pivotPos, collisionRadius, dir, sphereHitBuf, maxDist, obstacleMask, QueryTriggerInteraction.Ignore);
            float closest = maxDist;
            for (int i = 0; i < hitCount; i++)
            {
                var col = sphereHitBuf[i].collider;
                if (!col) continue;
                if (col.transform == transform || col.transform.IsChildOf(transform)) continue;
                if (activeCamera && (col.transform == activeCamera.transform || col.transform.IsChildOf(activeCamera.transform))) continue;
                if (sphereHitBuf[i].distance < closest)
                    closest = sphereHitBuf[i].distance;
            }

            float targetDist = Mathf.Max(minCameraDistance, closest - collisionPadding);
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            // 遇到遮挡立即拉近防穿墙，障碍离开后平滑恢复距离
            if (targetDist < currentDistance)
                currentDistance = targetDist;
            else
                currentDistance = Mathf.Lerp(currentDistance, targetDist, 1f - Mathf.Exp(-transitionSpeed * dt));

            return pivotPos + dir * Mathf.Min(currentDistance, maxDist);
        }

        void RefreshVisualVisibility()
        {
            bool showTpp = !IsEffectivelyFirstPerson;
            if (tppVisualRoot && tppVisualRoot.activeSelf != showTpp)
                tppVisualRoot.SetActive(showTpp);
            if (tppWeaponMount && tppWeaponMount.gameObject.activeSelf != showTpp)
                tppWeaponMount.gameObject.SetActive(showTpp);
            if (fppWeaponHolder && fppWeaponHolder.gameObject.activeSelf != !showTpp)
                fppWeaponHolder.gameObject.SetActive(!showTpp);
            if (!fppArms && fppWeaponHolder)
            {
                var found = fppWeaponHolder.Find("FPP_Arms");
                if (found) fppArms = found.GetComponent<FppArms>();
            }
            if (fppArms)
                fppArms.SetShown(!showTpp);
            ApplyNearClip();
        }

        Camera ResolveLocalCamera()
        {
            var c = GetComponentInChildren<Camera>(true);
            if (c) return c;
            return MatchContext.GetCamera();
        }

        void EnsureHierarchy()
        {
            if (!cameraPivot)
            {
                var found = transform.Find("CameraPivot");
                if (found) cameraPivot = found;
                else
                {
                    var go = new GameObject("CameraPivot");
                    go.transform.SetParent(transform, false);
                    go.transform.localPosition = new Vector3(0f, standEyeHeight - 0.12f, 0f);
                    cameraPivot = go.transform;
                }
            }

            if (!tppVisualRoot)
            {
                var found = transform.Find("TPP_VisualRoot");
                if (found) tppVisualRoot = found.gameObject;
                else tppVisualRoot = BuildRuntimeTppVisual();
            }

            if (!tppWeaponMount && tppVisualRoot)
            {
                var found = tppVisualRoot.transform.Find("TPP_WeaponMount");
                if (found) tppWeaponMount = found;
                else
                {
                    var go = new GameObject("TPP_WeaponMount");
                    go.transform.SetParent(tppVisualRoot.transform, false);
                    go.transform.localPosition = new Vector3(0.22f, 1.15f, 0.36f);
                    tppWeaponMount = go.transform;
                }
            }

            // 预制体里嵌的是旧 soldier。玩家每次进局都换成干员01，NPC 仍用 soldier。
            if (tppVisualRoot && tppVisualRoot.transform.Find("Hero01") == null)
            {
                var heroPrefab = LoadPlayerCharacter();
                if (heroPrefab)
                {
                    for (int i = tppVisualRoot.transform.childCount - 1; i >= 0; i--)
                    {
                        var child = tppVisualRoot.transform.GetChild(i);
                        if (tppWeaponMount && child == tppWeaponMount) continue;
                        DestroyImmediate(child.gameObject);
                    }
                    InstantiateCharacterVisual(heroPrefab, tppVisualRoot.transform);
                }
            }

            if (!fppWeaponHolder)
            {
                var parent = activeCamera ? activeCamera.transform : transform;
                var found = parent.Find("FPP_WeaponHolder");
                if (found) fppWeaponHolder = found;
                else
                {
                    var go = new GameObject("FPP_WeaponHolder");
                    go.transform.SetParent(parent, false);
                    go.transform.localPosition = Vector3.zero;
                    fppWeaponHolder = go.transform;
                }
            }

            if (fppWeaponHolder && !fppArms)
            {
                var found = fppWeaponHolder.Find("FPP_Arms");
                if (found) fppArms = found.GetComponent<FppArms>();
                if (!fppArms)
                {
                    var go = new GameObject("FPP_Arms");
                    go.transform.SetParent(fppWeaponHolder, false);
                    fppArms = go.AddComponent<FppArms>();
                }
            }
        }

        void ApplyNearClip()
        {
            if (!activeCamera) return;
            activeCamera.nearClipPlane = IsEffectivelyFirstPerson ? 0.05f : Mathf.Max(0.15f, savedNearClip);
        }

        void BindSoldierAnim()
        {
            if (!tppVisualRoot) return;
            soldierAnim = tppVisualRoot.GetComponent<SoldierAnim>();
            if (!soldierAnim) soldierAnim = tppVisualRoot.AddComponent<SoldierAnim>();
            soldierAnim.Bind();
        }

        BodyState CurrentBodyState()
        {
            if (!health) health = GetComponent<HealthComponent>();
            if (health && !health.IsAlive) return BodyState.Dead;
            if (BattlefieldGame.Instance && BattlefieldGame.Instance.IsVaulting) return BodyState.Vault;
            return BodyState.Ground;
        }

        void ApplyBodyState(BodyState state, float dt)
        {
            if (state == BodyState.Dead && !deathViewApplied)
            {
                deathViewApplied = true;
                SetPerspective(true);
            }
            if (!soldierAnim || !tppVisualRoot || !tppVisualRoot.activeSelf)
            {
                if (state == BodyState.Ground) SetVisualTilt(0f, 1.0f, 0f, dt);
                return;
            }
            airAnimTime += dt;
            switch (state)
            {
                case BodyState.Freefall:
                    SetVisualTilt(78f, 1.0f, 0f, dt);
                    soldierAnim.PoseAir(true, airAnimTime);
                    break;
                case BodyState.Parachute:
                    SetVisualTilt(0f, 1.0f, 0f, dt);
                    soldierAnim.PoseAir(false, airAnimTime);
                    break;
                case BodyState.Dead:
                    SetVisualTilt(-86f, 0f, 0.14f, dt);
                    soldierAnim.Pose(0f, false, true);
                    break;
                case BodyState.Vault:
                    SetVisualTilt(0f, 1.0f, 0f, dt);
                    soldierAnim.PoseVault(BattlefieldGame.Instance.VaultProgress);
                    break;
            }
            if (tppWeaponMount && soldierAnim.RightHand)
            {
                tppWeaponMount.position = soldierAnim.RightHand.position;
                tppWeaponMount.rotation = soldierAnim.RightHand.rotation;
            }
        }

        // 绕 pivotHeight 处旋转第三人称身体（不旋转玩家根节点，避免影响碰撞体与相机）
        void SetVisualTilt(float pitchDeg, float pivotHeight, float lift, float dt)
        {
            if (!tppVisualRoot) return;
            var t = tppVisualRoot.transform;
            if (!visualBaseCaptured)
            {
                visualBaseLocalPos = t.localPosition;
                visualBaseLocalRot = t.localRotation;
                visualBaseCaptured = true;
            }
            if (pitchDeg == 0f && Mathf.Abs(visualTilt) < 0.01f) return;
            visualTilt = Mathf.Lerp(visualTilt, pitchDeg, 1f - Mathf.Exp(-6f * dt));
            if (pitchDeg == 0f && Mathf.Abs(visualTilt) < 0.05f) visualTilt = 0f;
            Quaternion q = Quaternion.Euler(visualTilt, 0f, 0f);
            Vector3 pivot = new Vector3(0f, pivotHeight, 0f);
            float liftNow = Mathf.Abs(pitchDeg) > 0.01f ? lift * Mathf.Clamp01(Mathf.Abs(visualTilt / pitchDeg)) : 0f;
            t.localRotation = visualBaseLocalRot * q;
            t.localPosition = visualBaseLocalPos + pivot - q * pivot + Vector3.up * liftNow;
        }

        void UpdateWalkAnim(Vector3 feetPos, float dt)
        {
            var state = CurrentBodyState();
            if (state != BodyState.Ground)
            {
                hasLastFeetPos = false;
                ApplyBodyState(state, dt);
                return;
            }
            SetVisualTilt(0f, 1.0f, 0f, dt);
            if (!hasLastFeetPos)
            {
                lastFeetPos = feetPos;
                hasLastFeetPos = true;
                return;
            }
            Vector3 d = feetPos - lastFeetPos;
            lastFeetPos = feetPos;
            d.y = 0f;
            float speed = dt > 0.0001f ? d.magnitude / dt : 0f;
            if (speed > 0.25f)
                walkPhase += dt * Mathf.Clamp(speed * 1.9f, 4f, 14f);
            else
                walkPhase = Mathf.Lerp(walkPhase, Mathf.Round(walkPhase / Mathf.PI) * Mathf.PI, 1f - Mathf.Exp(-10f * dt));

            if (soldierAnim && tppVisualRoot && tppVisualRoot.activeSelf)
            {
                bool holstered = CombatFormController.Instance == null && weaponCtrl && (weaponCtrl.IsHolstered || weaponCtrl.CurrentWeapon == null);
                animSpeed = Mathf.Lerp(animSpeed, speed, 1f - Mathf.Exp(-8f * dt));
                soldierAnim.Pose(walkPhase, false, holstered, animSpeed);
                if (holstered && weaponCtrl)
                    soldierAnim.PoseBoxing(weaponCtrl.GuardWeight, weaponCtrl.PunchProgress, weaponCtrl.PunchRightHand);
                // 将第三人称武器挂点实时吸附到右手骨骼掌心，同时枪口稳稳朝向瞄准方向（绝不漂浮、绝不歪斜）
                if (!holstered && tppWeaponMount && soldierAnim.RightHand)
                {
                    Quaternion aimRot = Quaternion.Euler(Mathf.Clamp(lastPitchDeg * 0.45f, -35f, 35f), lastYawDeg, 0f);
                    tppWeaponMount.position = soldierAnim.RightHand.position + aimRot * new Vector3(-0.02f, 0.04f, 0.14f);
                    tppWeaponMount.rotation = aimRot;
                }
            }
        }

        GameObject BuildRuntimeTppVisual()
        {
            var root = new GameObject("TPP_VisualRoot");
            root.transform.SetParent(transform, false);
            var soldierPrefab = LoadPlayerCharacter();
            if (soldierPrefab)
            {
                InstantiateCharacterVisual(soldierPrefab, root.transform);
                return root;
            }
            var bodyMat = MakeMatte(new Color(0.26f, 0.32f, 0.38f));
            var headMat = MakeMatte(new Color(0.76f, 0.66f, 0.56f));
            var visorMat = MakeMatte(new Color(0.14f, 0.16f, 0.20f));

            AddVisualPart(root.transform, "Torso", PrimitiveType.Cube, new Vector3(0f, 1.12f, 0f), new Vector3(0.42f, 0.58f, 0.24f), bodyMat);
            AddVisualPart(root.transform, "LegL", PrimitiveType.Cube, new Vector3(-0.11f, 0.42f, 0f), new Vector3(0.15f, 0.84f, 0.16f), bodyMat);
            AddVisualPart(root.transform, "LegR", PrimitiveType.Cube, new Vector3(0.11f, 0.42f, 0f), new Vector3(0.15f, 0.84f, 0.16f), bodyMat);
            AddVisualPart(root.transform, "ArmL", PrimitiveType.Cube, new Vector3(-0.28f, 1.12f, 0.08f), new Vector3(0.12f, 0.46f, 0.14f), bodyMat);
            AddVisualPart(root.transform, "ArmR", PrimitiveType.Cube, new Vector3(0.26f, 1.16f, 0.16f), new Vector3(0.12f, 0.44f, 0.24f), bodyMat);
            AddVisualPart(root.transform, "Head", PrimitiveType.Sphere, new Vector3(0f, 1.62f, 0f), Vector3.one * 0.26f, headMat);
            AddVisualPart(root.transform, "HeadVisor", PrimitiveType.Cube, new Vector3(0f, 1.64f, 0.11f), new Vector3(0.20f, 0.07f, 0.08f), visorMat);
            return root;
        }

        static GameObject LoadPlayerCharacter()
        {
            string id = GameSettingsManager.Instance ? GameSettingsManager.Instance.SelectedCharacterId : "hero01";
            if (string.IsNullOrEmpty(id)) id = "hero01";
            var chosen = Resources.Load<GameObject>("Characters/" + id);
            if (chosen) return chosen;
            return Resources.Load<GameObject>("Characters/hero01")
                ?? Resources.Load<GameObject>("Characters/soldier")
                ?? Resources.Load<GameObject>("Characters/swat");
        }

        static void InstantiateCharacterVisual(GameObject prefab, Transform parent)
        {
            var go = Instantiate(prefab, parent);
            go.name = "Hero01";
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            foreach (var animator in go.GetComponentsInChildren<Animator>(true))
                animator.enabled = false;
            if (FpsSampleLook.IsSampleCharacter(prefab.name))
                FpsSampleLook.ApplyCharacter(go);

            bool hasBounds = false;
            Bounds totalBounds = default;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                foreach (var col in r.GetComponents<Collider>()) Destroy(col);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                r.receiveShadows = true;
                if (!hasBounds) { totalBounds = r.bounds; hasBounds = true; }
                else totalBounds.Encapsulate(r.bounds);
            }
            if (hasBounds && totalBounds.size.y > 0.05f)
            {
                float scale = 1.78f / totalBounds.size.y;
                go.transform.localScale *= scale;
                float footOffset = (parent.position.y - totalBounds.min.y) * scale;
                go.transform.localPosition = new Vector3(0f, footOffset, 0f);
            }
        }

        static void AddVisualPart(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var col = go.GetComponent<Collider>();
            if (col) Destroy(col);
            var r = go.GetComponent<Renderer>();
            if (r) r.sharedMaterial = mat;
        }

        static Material MakeMatte(Color color)
        {
            var sh = Shader.Find("Standard") ?? Shader.Find("Diffuse");
            var m = new Material(sh);
            m.color = color;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.05f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.05f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            return m;
        }

        static float NormalizeAngle(float deg)
        {
            while (deg > 180f) deg -= 360f;
            while (deg < -180f) deg += 360f;
            return deg;
        }
    }
}
