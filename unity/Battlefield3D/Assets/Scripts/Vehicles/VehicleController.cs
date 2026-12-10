using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using Battlefield3D.Combat;
using Battlefield3D.Core;

namespace Battlefield3D.Match
{
    /// <summary>
    /// 可驾驶战术载具控制器（零 MeshCollider，仅使用简化 BoxCollider，支持地形贴地与建筑防穿墙）：
    /// - 靠近 4.2m 内显示悬浮提示 [F] 驾驶，按 F 上车/下车
    /// - WASD 加速/倒车/转向，Space 手刹，Shift 氮气加速，鼠标环视第三人称车尾视角
    /// - 所有操控封装为跨平台公共方法（EnterVehicle / ExitVehicle / SetDriveInput）
    /// </summary>
    public class VehicleController : MonoBehaviour, IDriveable, IInteractable
    {
        public static readonly List<VehicleController> AllVehicles = new List<VehicleController>();
        public static VehicleController ActiveVehicle { get; private set; }
        public static VehicleController NearestPromptVehicle { get; private set; }

        [Header("载具参数")]
        [SerializeField] string vehicleName = "战术越野车";
        [SerializeField] float maxSpeed = 24f;        // ~86 km/h
        [SerializeField] float boostMaxSpeed = 32f;   // ~115 km/h
        [SerializeField] float reverseSpeed = 10f;
        [SerializeField] float acceleration = 14f;
        [SerializeField] float brakeDecel = 26f;
        [SerializeField] float steerRate = 78f;
        [SerializeField] float interactRadius = 4.2f;

        float currentSpeed;
        float camYawOffset;
        float camPitch = 16f;
        bool isPlayerDriving;
        float extThrottle, extSteer;
        bool extBrake, extBoost, useExternalInput;

        Transform driverTransform;
        PerspectiveController driverPersp;
        WeaponController driverWeapons;
        CharacterController driverCharCtrl;
        GameObject driverTppVisual;
        Terrain terrain;

        // 共享载具悬浮提示与车速仪表（独立 UIDocument，零修改 CombatHud）
        static GameObject sharedUiGo;
        static PanelSettings sharedPanelSettings;
        static PanelTextSettings sharedTextSettings;
        static FontAsset sharedSdfFont;
        static VisualElement enterPromptEl;
        static Label enterPromptLbl;
        static VisualElement speedHudEl;
        static Label speedValLbl;
        static Label speedCarLbl;
        static int lastUiFrame = -1;
        static VehicleController cachedPromptVehicle;
        static VehicleController cachedHudVehicle;
        static int cachedSpeedKmh = -1;

        public string VehicleName => vehicleName;
        public bool IsOccupied => isPlayerDriving;
        public bool IsPlayerDriving => isPlayerDriving;
        public string Prompt => "驾驶 " + vehicleName;
        public float SignedSpeed => currentSpeed;
        public float SpeedKmh => Mathf.Abs(currentSpeed) * 3.6f;

        public void Configure(string displayName, float topSpeed)
        {
            vehicleName = displayName;
            maxSpeed = topSpeed;
            boostMaxSpeed = topSpeed * 1.32f;
        }

        // --- 跨平台解耦公共接口 ---

        public void Enter(PerspectiveController player) => EnterVehicle(player);
        public void Exit() => ExitVehicle();
        public void Drive(float throttle, float steer, bool handbrake, bool boost) => SetDriveInput(throttle, steer, handbrake, boost);

        public bool CanInteract(Transform actor)
        {
            if (!actor || isPlayerDriving || ActiveVehicle != null) return false;
            return (actor.position - transform.position).sqrMagnitude <= interactRadius * interactRadius;
        }

        public void Interact(Transform actor)
        {
            var persp = actor ? actor.GetComponent<PerspectiveController>() : null;
            if (persp && CanInteract(actor)) EnterVehicle(persp);
        }

        public void SetDriveInput(float throttle, float steer, bool brake, bool boost)
        {
            useExternalInput = true;
            extThrottle = Mathf.Clamp(throttle, -1f, 1f);
            extSteer = Mathf.Clamp(steer, -1f, 1f);
            extBrake = brake;
            extBoost = boost;
        }

        public void EnterVehicle(PerspectiveController playerPersp)
        {
            if (!playerPersp || isPlayerDriving || ActiveVehicle != null) return;
            isPlayerDriving = true;
            ActiveVehicle = this;
            driverPersp = playerPersp;
            driverTransform = playerPersp.transform;
            driverWeapons = playerPersp.GetComponent<WeaponController>();
            driverCharCtrl = playerPersp.GetComponent<CharacterController>();
            var vis = driverTransform.Find("TPP_VisualRoot");
            driverTppVisual = vis ? vis.gameObject : null;
            camYawOffset = 0f;
            camPitch = 16f;

            if (driverWeapons) driverWeapons.SetHolstered(true);
            // 绝不禁用 Player 根节点（避免把挂载其下的相机一并关掉导致 No cameras rendering），只隐藏角色身体与关闭碰撞体
            if (driverCharCtrl) driverCharCtrl.enabled = false;
            if (driverTppVisual) driverTppVisual.SetActive(false);
            MountDriver(driverTransform);

            if (BattlefieldGame.Instance)
                BattlefieldGame.Instance.SetExternalControl(true);
            EventBus.Publish(new VehicleOccupancyChanged(true));
        }

        void MountDriver(Transform driver)
        {
            var seat = transform.Find("DriverSeat");
            if (!seat)
            {
                var go = new GameObject("DriverSeat");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = new Vector3(-0.42f, 0.95f, 0.05f);
                go.transform.localRotation = Quaternion.identity;
                seat = go.transform;
            }
            driver.SetParent(seat, false);
            driver.localPosition = Vector3.zero;
            driver.localRotation = Quaternion.identity;
        }

        public void ExitVehicle()
        {
            if (!isPlayerDriving) return;
            isPlayerDriving = false;
            if (ActiveVehicle == this) ActiveVehicle = null;
            useExternalInput = false;
            MobileVehicleInput.Instance.ClearDrive();

            // 优先在车身左侧下车，若被建筑阻挡则换右侧
            Vector3 exitPos = transform.position - transform.right * 2.4f;
            if (Physics.CheckSphere(exitPos + Vector3.up * 1.0f, 0.5f, ~0, QueryTriggerInteraction.Ignore))
                exitPos = transform.position + transform.right * 2.4f;
            exitPos.y = SampleGroundY(exitPos) + 0.08f;

            float exitYaw = transform.eulerAngles.y;
            if (driverTransform) driverTransform.SetParent(null, true);
            if (driverTppVisual) driverTppVisual.SetActive(true);
            if (driverWeapons) driverWeapons.SetHolstered(false);
            if (driverTransform)
                driverTransform.position = exitPos;
            if (driverCharCtrl) driverCharCtrl.enabled = true;
            if (BattlefieldGame.Instance)
            {
                BattlefieldGame.Instance.SetExternalControl(false);
                BattlefieldGame.Instance.TeleportPlayerToGround(exitPos, exitYaw, 0f, true);
            }
            EventBus.Publish(new VehicleOccupancyChanged(false));
            driverTransform = null;
            driverPersp = null;
            driverWeapons = null;
            driverCharCtrl = null;
            driverTppVisual = null;
        }

        void OnEnable()
        {
            if (!AllVehicles.Contains(this)) AllVehicles.Add(this);
        }

        void OnDisable()
        {
            if (isPlayerDriving) ExitVehicle();
            AllVehicles.Remove(this);
            if (ActiveVehicle == this) ActiveVehicle = null;
            if (NearestPromptVehicle == this) NearestPromptVehicle = null;
        }

        void Start()
        {
            terrain = FindAnyObjectByType<Terrain>();
            EnsureSharedUi();
        }

        void Update()
        {
            if (Time.timeScale <= 0.01f) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            // 每帧只执行一次全局载具交互检测与 UI 刷新
            if (lastUiFrame != Time.frameCount)
            {
                lastUiFrame = Time.frameCount;
                TickGlobalVehicleInteraction();
            }

            if (isPlayerDriving)
            {
                TickDriving(dt);
            }
            else if (Mathf.Abs(currentSpeed) > 0.05f)
            {
                // 无人驾驶时自然滑行刹停
                currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, brakeDecel * 0.6f * dt);
                MoveChassis(dt);
            }
        }

        static void TickGlobalVehicleInteraction()
        {
            bool inAir = false;
            bool uiBlocking = MatchContext.IsFullMapOpen
                || (PauseMenuController.Instance && PauseMenuController.Instance.IsPaused);

            NearestPromptVehicle = null;
            var drive = InputRouter.Vehicle;
            bool allowCtrl = !uiBlocking && (UnityEngine.Cursor.lockState == CursorLockMode.Locked || InputRouter.IsMobileActive);
            var playerPersp = MatchContext.PlayerPerspective;
            var playerHc = MatchContext.GetPlayerHealth();
            bool playerDead = playerHc && !playerHc.IsAlive;

            if (ActiveVehicle != null)
            {
                if (playerDead || (allowCtrl && drive.InteractDown))
                    ActiveVehicle.ExitVehicle();
            }
            else if (!inAir && !uiBlocking && !playerDead)
            {
                var persp = MatchContext.PlayerPerspective;
                if (persp)
                {
                    float bestSq = float.MaxValue;
                    Vector3 pp = persp.transform.position;
                    for (int i = 0; i < AllVehicles.Count; i++)
                    {
                        var v = AllVehicles[i];
                        if (!v) continue;
                        float sq = (pp - v.transform.position).sqrMagnitude;
                        if (sq <= v.interactRadius * v.interactRadius && sq < bestSq)
                        {
                            bestSq = sq;
                            NearestPromptVehicle = v;
                        }
                    }

                    if (NearestPromptVehicle && allowCtrl && drive.InteractDown)
                        NearestPromptVehicle.EnterVehicle(persp);
                }
            }

            // 更新悬浮 UI
            if (enterPromptEl != null)
            {
                bool showEnter = ActiveVehicle == null && NearestPromptVehicle != null && !uiBlocking
                    && (UnityEngine.Cursor.lockState == CursorLockMode.Locked || InputRouter.IsMobileActive);
                enterPromptEl.style.display = showEnter ? DisplayStyle.Flex : DisplayStyle.None;
                if (showEnter && enterPromptLbl != null && cachedPromptVehicle != NearestPromptVehicle)
                {
                    cachedPromptVehicle = NearestPromptVehicle;
                    string key = InputRouter.IsMobileActive ? "点击上车" : "[F] 驾驶";
                    enterPromptLbl.text = $"{key}  {NearestPromptVehicle.VehicleName}";
                }
            }

            if (speedHudEl != null)
            {
                bool showHud = ActiveVehicle != null && !uiBlocking;
                speedHudEl.style.display = showHud ? DisplayStyle.Flex : DisplayStyle.None;
                if (showHud)
                {
                    int kmh = Mathf.RoundToInt(ActiveVehicle.SpeedKmh);
                    if (speedValLbl != null && cachedSpeedKmh != kmh)
                    {
                        cachedSpeedKmh = kmh;
                        speedValLbl.text = $"{kmh} KM/H";
                    }
                    if (speedCarLbl != null && cachedHudVehicle != ActiveVehicle)
                    {
                        cachedHudVehicle = ActiveVehicle;
                        string exitHint = InputRouter.IsMobileActive ? "右侧下车" : "[F] 下车";
                        speedCarLbl.text = $"{ActiveVehicle.VehicleName}  ·  {exitHint}";
                    }
                }
            }
        }

        void TickDriving(float dt)
        {
            bool uiBlocking = MatchContext.IsFullMapOpen
                || (PauseMenuController.Instance && PauseMenuController.Instance.IsPaused);

            float throttle = 0f, steer = 0f;
            bool brake = false, boost = false;
            Vector2 look = Vector2.zero;

            if (!uiBlocking && (UnityEngine.Cursor.lockState == CursorLockMode.Locked || InputRouter.IsMobileActive))
            {
                var drive = InputRouter.Vehicle;
                throttle = useExternalInput ? extThrottle : drive.Throttle;
                steer = useExternalInput ? extSteer : drive.Steer;
                brake = useExternalInput ? extBrake : drive.Handbrake;
                boost = useExternalInput ? extBoost : drive.Boost;

                float sens = GameSettingsManager.Instance ? GameSettingsManager.Instance.LookSensitivity : 1f;
                look = drive.Look;
                float lookScale = InputRouter.IsMobileActive ? 0.16f : 2.0f;
                camYawOffset += look.x * lookScale * sens;
                camPitch = Mathf.Clamp(camPitch - look.y * lookScale * 0.8f * sens, 4f, 45f);
            }

            float topSpd = boost ? boostMaxSpeed : maxSpeed;
            if (brake)
            {
                currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, brakeDecel * dt);
            }
            else if (throttle > 0.05f)
            {
                float accel = boost ? acceleration * 1.45f : acceleration;
                currentSpeed = Mathf.MoveTowards(currentSpeed, topSpd, accel * dt);
            }
            else if (throttle < -0.05f)
            {
                if (currentSpeed > 1.2f)
                    currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, brakeDecel * dt);
                else
                    currentSpeed = Mathf.MoveTowards(currentSpeed, -reverseSpeed, acceleration * 1.2f * dt);
            }
            else
            {
                currentSpeed = Mathf.MoveTowards(currentSpeed, 0f, 6.5f * dt);
            }

            if (Mathf.Abs(currentSpeed) > 0.4f && Mathf.Abs(steer) > 0.05f)
            {
                float dirSign = currentSpeed >= 0f ? 1f : -1f;
                float speedFactor = Mathf.Clamp01(Mathf.Abs(currentSpeed) / 7f);
                transform.Rotate(0f, steer * steerRate * speedFactor * dirSign * dt, 0f, Space.World);
            }

            MoveChassis(dt);

            // 第三人称车辆跟随相机（行驶时视角缓慢回正车尾，也支持鼠标自由环视）
            if (Mathf.Abs(look.x) < 0.02f && Mathf.Abs(currentSpeed) > 2f)
                camYawOffset = Mathf.LerpAngle(camYawOffset, 0f, 1f - Mathf.Exp(-2.2f * dt));

            Camera cam = MatchContext.GetCamera();
            if (cam)
            {
                float worldYaw = transform.eulerAngles.y + camYawOffset;
                Quaternion rot = Quaternion.Euler(camPitch, worldYaw, 0f);
                Vector3 pivot = transform.position + Vector3.up * 1.85f;
                Vector3 idealPos = pivot + rot * new Vector3(0f, 0.35f, -6.4f);

                // 防穿墙回拉
                Vector3 rayDir = idealPos - pivot;
                float dist = rayDir.magnitude;
                if (Physics.SphereCast(pivot, 0.25f, rayDir.normalized, out RaycastHit hit, dist, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (!hit.collider.transform.IsChildOf(transform))
                        idealPos = pivot + rayDir.normalized * Mathf.Max(1.4f, hit.distance - 0.2f);
                }

                cam.transform.position = Vector3.Lerp(cam.transform.position, idealPos, 1f - Mathf.Exp(-14f * dt));
                cam.transform.rotation = rot;
                float targetFov = boost && currentSpeed > 15f ? 84f : 76f;
                cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, 1f - Mathf.Exp(-6f * dt));
            }
        }

        void MoveChassis(float dt)
        {
            Vector3 fwd = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
            Vector3 step = fwd * (currentSpeed * dt);

            // 前/后碰撞检测，防止穿入建筑墙体
            if (step.sqrMagnitude > 1e-6f)
            {
                Vector3 checkDir = currentSpeed >= 0f ? fwd : -fwd;
                Vector3 origin = transform.position + Vector3.up * 0.85f;
                if (Physics.SphereCast(origin, 0.72f, checkDir, out RaycastHit hit, Mathf.Abs(currentSpeed * dt) + 1.65f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.collider && !hit.collider.transform.IsChildOf(transform) && hit.normal.y < 0.55f)
                    {
                        currentSpeed *= -0.18f;
                        step = Vector3.zero;
                    }
                }
            }

            Vector3 nextPos = transform.position + step;
            nextPos.x = Mathf.Clamp(nextPos.x, -210f, 210f);
            nextPos.z = Mathf.Clamp(nextPos.z, -140f, 145f);
            nextPos.y = SampleGroundY(nextPos);
            transform.position = nextPos;

            // 根据地形法线平滑贴合坡度
            Vector3 n = SampleGroundNormal(nextPos);
            Quaternion targetTilt = Quaternion.FromToRotation(transform.up, n) * transform.rotation;
            transform.rotation = Quaternion.Slerp(transform.rotation, targetTilt, 1f - Mathf.Exp(-8f * dt));
        }

        float SampleGroundY(Vector3 p)
        {
            float y = terrain ? terrain.transform.position.y + terrain.SampleHeight(p) : 1.5f;
            if (Physics.Raycast(new Vector3(p.x, y + 3.5f, p.z), Vector3.down, out RaycastHit hit, 8f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!hit.collider.transform.IsChildOf(transform))
                    return hit.point.y;
            }
            return y;
        }

        Vector3 SampleGroundNormal(Vector3 p)
        {
            if (Physics.Raycast(new Vector3(p.x, p.y + 2.5f, p.z), Vector3.down, out RaycastHit hit, 6f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!hit.collider.transform.IsChildOf(transform) && hit.normal.y > 0.55f)
                    return hit.normal;
            }
            return Vector3.up;
        }

        static void EnsureSharedUi()
        {
            if (sharedUiGo) return;
            sharedUiGo = new GameObject("Vehicle_UIDocument");
            sharedPanelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            sharedPanelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
            sharedPanelSettings.scale = 1f;
            sharedPanelSettings.sortingOrder = 84;
            sharedTextSettings = ScriptableObject.CreateInstance<PanelTextSettings>();
            sharedPanelSettings.textSettings = sharedTextSettings;
            sharedSdfFont = GameFontProvider.CreateSdfFont(48);

            var doc = sharedUiGo.AddComponent<UIDocument>();
            doc.panelSettings = sharedPanelSettings;
            var root = doc.rootVisualElement;
            root.style.position = Position.Absolute;
            root.style.left = 0; root.style.right = 0; root.style.top = 0; root.style.bottom = 0;
            root.pickingMode = PickingMode.Ignore;

            // 上车悬浮提示
            enterPromptEl = new VisualElement();
            enterPromptEl.style.position = Position.Absolute;
            enterPromptEl.style.left = Length.Percent(54);
            enterPromptEl.style.top = Length.Percent(49);
            enterPromptEl.style.paddingLeft = 14; enterPromptEl.style.paddingRight = 14;
            enterPromptEl.style.paddingTop = 8; enterPromptEl.style.paddingBottom = 8;
            enterPromptEl.style.backgroundColor = new Color(0.06f, 0.09f, 0.12f, 0.84f);
            enterPromptEl.style.borderLeftWidth = 3;
            enterPromptEl.style.borderLeftColor = new Color(0.28f, 0.88f, 1f);
            enterPromptEl.style.display = DisplayStyle.None;
            root.Add(enterPromptEl);

            enterPromptLbl = MakeLbl("[F] 驾驶载具", 15, Color.white, true);
            enterPromptEl.Add(enterPromptLbl);

            // 车速仪表
            speedHudEl = new VisualElement();
            speedHudEl.style.position = Position.Absolute;
            speedHudEl.style.left = Length.Percent(50);
            speedHudEl.style.marginLeft = -150;
            speedHudEl.style.bottom = 112;
            speedHudEl.style.width = 300;
            speedHudEl.style.paddingLeft = 16; speedHudEl.style.paddingRight = 16;
            speedHudEl.style.paddingTop = 8; speedHudEl.style.paddingBottom = 8;
            speedHudEl.style.backgroundColor = new Color(0.06f, 0.08f, 0.11f, 0.82f);
            speedHudEl.style.borderTopWidth = 2;
            speedHudEl.style.borderTopColor = new Color(0.28f, 0.88f, 1f);
            speedHudEl.style.alignItems = Align.Center;
            speedHudEl.style.display = DisplayStyle.None;
            root.Add(speedHudEl);

            speedValLbl = MakeLbl("0 KM/H", 22, new Color(0.28f, 0.88f, 1f), true);
            speedHudEl.Add(speedValLbl);
            speedCarLbl = MakeLbl("", 12, new Color(0.84f, 0.88f, 0.92f), false);
            speedHudEl.Add(speedCarLbl);
        }

        static Label MakeLbl(string txt, int size, Color col, bool bold)
        {
            var l = new Label(txt) { pickingMode = PickingMode.Ignore };
            if (sharedSdfFont) l.style.unityFontDefinition = FontDefinition.FromSDFFont(sharedSdfFont);
            l.style.fontSize = size;
            l.style.color = col;
            l.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            return l;
        }
    }
}
