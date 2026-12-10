using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using Battlefield3D.Combat;
using Battlefield3D.Core;
using Battlefield3D.Match;

namespace Battlefield3D.UI
{
    /// <summary>
    /// 安卓 / 移动端双拇指触屏操控层（仅在 Application.isMobilePlatform 激活，PC 桌面端完全禁用不显示）：
    /// - 采用 ScaleWithScreenSize (1280×720) 适配高分屏手机，确保摇杆与按钮拇指尺寸舒适
    /// - 左半屏浮动大摇杆（按下即以落指点为中心，松手回弹，推到底 >85% 自动冲刺）
    /// - 右半屏空白区：多点触控划屏转视角（与左手摇杆、右下角技能轮互不干扰）
    /// - 辅助触屏键：开镜 (ADS)、跳跃。点右上角小地图展开全图
    /// </summary>
    public class MobileTouchOverlay : MonoBehaviour
    {
        // 左侧浮动摇杆（已按需求在原 192/68/74 基础上增大 0.5 倍 → 1.5x）
        const float JoyDiameter = 288f;
        const float JoyMaxRadius = 102f;
        const float KnobDiameter = 111f;
        const float RestLeft = 40f;
        const float RestBottom = 34f;
        const float LookTouchBaseSens = 0.55f;

        UiDocumentHandle ui;
        VisualElement rootContainer;
        VisualElement joyBaseEl;
        VisualElement joyKnobEl;
        VisualElement adsBtn;
        VisualElement jumpBtn;
        VisualElement enterBtn;
        VisualElement steerLeftBtn;
        VisualElement steerRightBtn;
        VisualElement gasBtn;
        VisualElement brakeBtn;
        VisualElement exitBtn;
        bool steerLeftHeld;
        bool steerRightHeld;
        bool gasHeld;
        bool brakeHeld;

        int joyFingerId = -1;
        int attackFingerId = -1;
        Vector2 joyCenterPanel; // 面板坐标系（左上原点，Y 向下）
        int lookFingerId = -1;
        Vector2 lastLookTouchPos;
        Vector2 lastAttackTouchPos;

        void Start()
        {
            InputRouter.EnsureInstance();
            // PC 桌面端不创建也不显示任何移动端触屏按键，仅在安卓/iOS 真机及 Device Simulator 启用
            if (!Application.isMobilePlatform)
            {
                enabled = false;
                return;
            }
            BuildUi();
        }

        void OnDestroy()
        {
            ui?.Dispose();
            ui = null;
        }

        void Update()
        {
            if (rootContainer == null) return;
            bool hide = SceneManager.GetActiveScene().name == "MainMenu"
                || (TacticalFullMap.Instance && TacticalFullMap.Instance.IsOpen)
                || (PauseMenuController.Instance && PauseMenuController.Instance.IsPaused)
                || DeathScreenController.IsOpen;
            rootContainer.style.display = hide ? DisplayStyle.None : DisplayStyle.Flex;
            if (hide)
            {
                ResetJoystick();
                ReleaseAttackFinger();
                lookFingerId = -1;
                ReleaseVehicleHolds();
                return;
            }

            ApplyVehicleMode();
            ProcessMultiTouch();
        }

        void ApplyVehicleMode()
        {
            bool driving = VehicleController.ActiveVehicle != null;
            bool near = !driving && VehicleController.NearestPromptVehicle != null;
            var onFoot = driving ? DisplayStyle.None : DisplayStyle.Flex;
            var inCar = driving ? DisplayStyle.Flex : DisplayStyle.None;
            if (joyBaseEl != null) joyBaseEl.style.display = onFoot;
            if (adsBtn != null) adsBtn.style.display = onFoot;
            if (jumpBtn != null) jumpBtn.style.display = onFoot;
            if (enterBtn != null) enterBtn.style.display = near ? DisplayStyle.Flex : DisplayStyle.None;
            if (steerLeftBtn != null) steerLeftBtn.style.display = inCar;
            if (steerRightBtn != null) steerRightBtn.style.display = inCar;
            if (gasBtn != null) gasBtn.style.display = inCar;
            if (brakeBtn != null) brakeBtn.style.display = inCar;
            if (exitBtn != null) exitBtn.style.display = inCar;
            if (driving)
            {
                ResetJoystick();
                ReleaseAttackFinger();
                PushVehicleDrive();
            }
            else
            {
                ReleaseVehicleHolds();
            }
        }

        void PushVehicleDrive()
        {
            var pad = MobileVehicleInput.Instance;
            pad.SetSteer((steerRightHeld ? 1f : 0f) - (steerLeftHeld ? 1f : 0f));
            var car = VehicleController.ActiveVehicle;
            float speed = car ? car.SignedSpeed : 0f;
            if (gasHeld)
            {
                pad.SetThrottle(1f);
                pad.SetHandbrake(false);
            }
            else if (brakeHeld)
            {
                if (speed > 1.2f)
                {
                    pad.SetThrottle(0f);
                    pad.SetHandbrake(true);
                }
                else
                {
                    pad.SetThrottle(-1f);
                    pad.SetHandbrake(false);
                }
            }
            else
            {
                pad.SetThrottle(0f);
                pad.SetHandbrake(false);
            }
        }

        void ReleaseVehicleHolds()
        {
            steerLeftHeld = steerRightHeld = gasHeld = brakeHeld = false;
            MobileVehicleInput.Instance.ClearDrive();
        }

        Vector2 ScreenToPanelPos(Vector2 screenPos)
        {
            float panelW = rootContainer.resolvedStyle.width;
            float panelH = rootContainer.resolvedStyle.height;
            if (float.IsNaN(panelW) || panelW < 10f) panelW = 1280f;
            if (float.IsNaN(panelH) || panelH < 10f) panelH = 720f;
            float px = (screenPos.x / Mathf.Max(1f, Screen.width)) * panelW;
            float py = ((Screen.height - screenPos.y) / Mathf.Max(1f, Screen.height)) * panelH;
            return new Vector2(px, py);
        }

        void ProcessMultiTouch()
        {
            var mob = InputRouter.MobileSource;
            bool joyAlive = false;
            bool lookAlive = false;
            bool attackAlive = false;
            bool driving = VehicleController.ActiveVehicle != null;

            float panelW = rootContainer.resolvedStyle.width;
            float panelH = rootContainer.resolvedStyle.height;
            if (float.IsNaN(panelW) || panelW < 10f) panelW = 1280f;
            if (float.IsNaN(panelH) || panelH < 10f) panelH = 720f;
            float dpiScale = 720f / Mathf.Max(360f, Screen.height);

            int tc = UnityEngine.Input.touchCount;
            for (int i = 0; i < tc; i++)
            {
                Touch t = UnityEngine.Input.GetTouch(i);
                int id = t.fingerId;
                Vector2 panelPos = ScreenToPanelPos(t.position);

                if (t.phase == TouchPhase.Began)
                {
                    // 点右上角圆形小地图直接展开全图（不划屏转视角）
                    if (IsOverMinimap(panelPos, panelW, panelH))
                    {
                        if (MatchContext.Hud) MatchContext.Hud.ToggleFullMap();
                        continue;
                    }

                    // 右下角技能键由触屏层直接触发（上层面板会挡住下面的 UIDocument 点击）
                    if (OverVehicleControl(panelPos))
                        continue;

                    if (!driving && HitRightBottomCircle(panelPos, panelW, panelH, 24f, 22f, 208f))
                    {
                        attackFingerId = id;
                        lastAttackTouchPos = t.position;
                        if (CombatFormController.Instance) CombatFormController.Instance.SetAttackHeld(true);
                        attackAlive = true;
                        continue;
                    }
                    if (!driving && HitRightBottomCircle(panelPos, panelW, panelH, 252f, 22f, 140f))
                    {
                        if (CombatFormController.Instance) CombatFormController.Instance.CycleForm();
                        continue;
                    }
                    if (!driving && HitRightBottomCircle(panelPos, panelW, panelH, 406f, 22f, 124f))
                    {
                        if (CombatFormController.Instance) CombatFormController.Instance.TryUseMedpack();
                        continue;
                    }
                    if (IsOverInteractiveHudButton(panelPos, panelW, panelH))
                        continue;

                    // 左下角大范围摇杆区（左 45% 宽度，下 76% 高度）：浮动摇杆，指尖落哪就在哪起手
                    if (!driving && joyFingerId < 0 && panelPos.x < panelW * 0.45f && panelPos.y > panelH * 0.24f)
                    {
                        joyFingerId = id;
                        float r = JoyDiameter * 0.5f;
                        float minY = Mathf.Min(Mathf.Max(r + 14f, panelH * 0.30f), panelH - r - 14f);
                        joyCenterPanel = new Vector2(
                            Mathf.Clamp(panelPos.x, r + 14f, Mathf.Max(r + 14f, panelW * 0.43f)),
                            Mathf.Clamp(panelPos.y, minY, panelH - r - 14f));
                        PlaceJoyBase(joyCenterPanel);
                        UpdateJoystick(panelPos);
                        joyAlive = true;
                        continue;
                    }

                    // 右半屏空白区域：多点触控划屏转视角
                    if (lookFingerId < 0 && panelPos.x >= panelW * 0.42f)
                    {
                        lookFingerId = id;
                        lastLookTouchPos = t.position;
                        lookAlive = true;
                        continue;
                    }
                }
                else if (t.phase == TouchPhase.Moved || t.phase == TouchPhase.Stationary)
                {
                    if (id == attackFingerId)
                    {
                        attackAlive = true;
                        Vector2 raw = Vector2.ClampMagnitude(t.position - lastAttackTouchPos, 90f);
                        lastAttackTouchPos = t.position;
                        if (raw.sqrMagnitude > 0.01f && CombatFormController.Instance)
                            CombatFormController.Instance.AddArtilleryDrag(raw);
                    }
                    else if (id == joyFingerId)
                    {
                        UpdateJoystick(panelPos);
                        joyAlive = true;
                    }
                    else if (id == lookFingerId)
                    {
                        Vector2 rawDelta = Vector2.ClampMagnitude(t.position - lastLookTouchPos, 140f);
                        Vector2 delta = rawDelta * (LookTouchBaseSens * dpiScale);
                        lastLookTouchPos = t.position;
                        mob.AddLookDelta(delta);
                        lookAlive = true;
                    }
                }
            }

            if (joyFingerId >= 0 && !joyAlive)
                ResetJoystick();
            if (attackFingerId >= 0 && !attackAlive)
                ReleaseAttackFinger();
            if (lookFingerId >= 0 && !lookAlive)
                lookFingerId = -1;
        }

        void PlaceJoyBase(Vector2 centerPanel)
        {
            if (joyBaseEl == null) return;
            joyBaseEl.style.bottom = StyleKeyword.Auto;
            joyBaseEl.style.left = centerPanel.x - JoyDiameter * 0.5f;
            joyBaseEl.style.top = centerPanel.y - JoyDiameter * 0.5f;
        }

        void UpdateJoystick(Vector2 touchPanelPos)
        {
            Vector2 deltaPanel = touchPanelPos - joyCenterPanel;
            Vector2 clampedPanel = Vector2.ClampMagnitude(deltaPanel, JoyMaxRadius);

            // 面板坐标系 Y 向下，转为游戏移动轴（上推 = +Y 前进）
            Vector2 norm = new Vector2(clampedPanel.x / JoyMaxRadius, -clampedPanel.y / JoyMaxRadius);

            InputRouter.MobileSource.SetMoveAxis(norm);
            InputRouter.MobileSource.SetSprintHeld(norm.magnitude > 0.82f && norm.y > 0.30f);

            if (joyKnobEl != null)
            {
                float half = (JoyDiameter - KnobDiameter) * 0.5f;
                joyKnobEl.style.left = half + clampedPanel.x;
                joyKnobEl.style.top = half + clampedPanel.y;
            }
        }

        void ReleaseAttackFinger()
        {
            attackFingerId = -1;
            if (CombatFormController.Instance) CombatFormController.Instance.SetAttackHeld(false);
        }

        void ResetJoystick()
        {
            joyFingerId = -1;
            InputRouter.MobileSource.SetMoveAxis(Vector2.zero);
            InputRouter.MobileSource.SetSprintHeld(false);
            if (joyBaseEl != null)
            {
                joyBaseEl.style.top = StyleKeyword.Auto;
                joyBaseEl.style.left = RestLeft;
                joyBaseEl.style.bottom = RestBottom;
            }
            if (joyKnobEl != null)
            {
                float half = (JoyDiameter - KnobDiameter) * 0.5f;
                joyKnobEl.style.left = half;
                joyKnobEl.style.top = half;
            }
        }

        void BuildUi()
        {
            ui = new UiDocumentHandle("MobileTouch_UIDocument", 70, 42, alwaysScaleWithScreen: true);

            rootContainer = new VisualElement();
            UiKit.FillParent(rootContainer);
            rootContainer.pickingMode = PickingMode.Ignore;
            ui.Root.Add(rootContainer);

            // 1. 左下角大号浮动虚拟摇杆（纯自绘半透明玻璃双圆）
            joyBaseEl = new VisualElement { pickingMode = PickingMode.Ignore };
            joyBaseEl.style.position = Position.Absolute;
            joyBaseEl.style.left = RestLeft;
            joyBaseEl.style.bottom = RestBottom;
            joyBaseEl.style.width = JoyDiameter;
            joyBaseEl.style.height = JoyDiameter;
            UiKit.SetRadius(joyBaseEl, JoyDiameter * 0.5f);
            joyBaseEl.style.backgroundColor = new Color(0.06f, 0.09f, 0.12f, 0.42f);
            UiKit.SetBorder(joyBaseEl, 2.5f, new Color(1f, 1f, 1f, 0.34f));
            rootContainer.Add(joyBaseEl);

            joyKnobEl = new VisualElement { pickingMode = PickingMode.Ignore };
            joyKnobEl.style.position = Position.Absolute;
            joyKnobEl.style.width = KnobDiameter;
            joyKnobEl.style.height = KnobDiameter;
            UiKit.SetRadius(joyKnobEl, KnobDiameter * 0.5f);
            joyKnobEl.style.backgroundColor = new Color(0.92f, 0.96f, 1f, 0.74f);
            UiKit.SetBorder(joyKnobEl, 2.5f, Color.white);
            float half = (JoyDiameter - KnobDiameter) * 0.5f;
            joyKnobEl.style.left = half;
            joyKnobEl.style.top = half;
            joyBaseEl.Add(joyKnobEl);

            // 2. 右下角辅助按键（开镜 + 跳跃，半径扩大一倍，与 ActionSkillHud 2x 技能轮弧线错位零重叠）
            var mob = InputRouter.MobileSource;
            adsBtn = AddCircleBtn(rootContainer, "开镜", 362, 162, 124, new Color(0.08f, 0.12f, 0.16f, 0.80f),
                () => { if (CombatFormController.Instance) CombatFormController.Instance.ToggleAim(); });
            jumpBtn = AddCircleBtn(rootContainer, "跳跃", 12, 360, 120, new Color(0.08f, 0.12f, 0.16f, 0.80f),
                () => mob.TriggerJump());

            enterBtn = AddBottomCenterButton("上车", () => MobileVehicleInput.Instance.TriggerInteract());
            steerLeftBtn = AddHoldButton(rootContainer, "左转", 28f, 168f, 132f, true, held => { steerLeftHeld = held; PushVehicleDrive(); });
            steerRightBtn = AddHoldButton(rootContainer, "右转", 176f, 168f, 132f, true, held => { steerRightHeld = held; PushVehicleDrive(); });
            gasBtn = AddHoldButton(rootContainer, "油门", 28f, 36f, 156f, false, held => { gasHeld = held; PushVehicleDrive(); });
            brakeBtn = AddHoldButton(rootContainer, "刹/倒", 206f, 48f, 136f, false, held => { brakeHeld = held; PushVehicleDrive(); });
            exitBtn = AddHoldButton(rootContainer, "下车", 36f, 214f, 108f, false, held =>
            {
                if (!held) return;
                if (VehicleController.ActiveVehicle) VehicleController.ActiveVehicle.ExitVehicle();
            });
            enterBtn.style.display = DisplayStyle.None;
            steerLeftBtn.style.display = DisplayStyle.None;
            steerRightBtn.style.display = DisplayStyle.None;
            gasBtn.style.display = DisplayStyle.None;
            brakeBtn.style.display = DisplayStyle.None;
            exitBtn.style.display = DisplayStyle.None;
        }

        bool OverVehicleControl(Vector2 panelPos)
        {
            return Contains(enterBtn, panelPos) || Contains(steerLeftBtn, panelPos)
                || Contains(steerRightBtn, panelPos) || Contains(gasBtn, panelPos)
                || Contains(brakeBtn, panelPos) || Contains(exitBtn, panelPos);
        }

        static bool Contains(VisualElement el, Vector2 panelPos)
        {
            if (el == null || el.resolvedStyle.display == DisplayStyle.None) return false;
            return el.worldBound.Contains(panelPos);
        }

        VisualElement AddBottomCenterButton(string txt, System.Action onTap)
        {
            var b = new VisualElement();
            b.style.position = Position.Absolute;
            b.style.left = Length.Percent(50);
            b.style.marginLeft = -110;
            b.style.bottom = 86;
            b.style.width = 220;
            b.style.height = 68;
            b.style.backgroundColor = new Color(0.08f, 0.42f, 0.48f, 0.92f);
            UiKit.SetRadius(b, 34f);
            UiKit.SetBorder(b, 2.5f, new Color(0.55f, 0.95f, 1f, 0.9f));
            b.style.alignItems = Align.Center;
            b.style.justifyContent = Justify.Center;
            b.Add(UiKit.Label(txt, 26, Color.white, ui.SdfFont, true));
            b.RegisterCallback<PointerDownEvent>(evt =>
            {
                onTap();
                evt.StopPropagation();
            });
            rootContainer.Add(b);
            return b;
        }

        VisualElement AddHoldButton(VisualElement parent, string txt, float edge, float bottom, float dia, bool fromLeft, System.Action<bool> setHeld)
        {
            var b = new VisualElement();
            b.style.position = Position.Absolute;
            if (fromLeft) b.style.left = edge;
            else b.style.right = edge;
            b.style.bottom = bottom;
            b.style.width = dia;
            b.style.height = dia;
            UiKit.SetRadius(b, dia * 0.5f);
            b.style.backgroundColor = new Color(0.07f, 0.11f, 0.15f, 0.88f);
            UiKit.SetBorder(b, 2.5f, new Color(1f, 1f, 1f, 0.4f));
            b.style.alignItems = Align.Center;
            b.style.justifyContent = Justify.Center;
            b.Add(UiKit.Label(txt, 22, Color.white, ui.SdfFont, true));
            b.RegisterCallback<PointerDownEvent>(evt =>
            {
                setHeld(true);
                b.CapturePointer(evt.pointerId);
                evt.StopPropagation();
            });
            b.RegisterCallback<PointerUpEvent>(evt =>
            {
                setHeld(false);
                if (b.HasPointerCapture(evt.pointerId)) b.ReleasePointer(evt.pointerId);
            });
            b.RegisterCallback<PointerCancelEvent>(_ => setHeld(false));
            parent.Add(b);
            return b;
        }

        static bool HitRightBottomCircle(Vector2 panelPos, float panelW, float panelH, float right, float bottom, float diameter)
        {
            float r = diameter * 0.5f;
            float cx = panelW - right - r;
            float cy = panelH - bottom - r;
            float dx = panelPos.x - cx;
            float dy = panelPos.y - cy;
            float pad = r + 6f;
            return dx * dx + dy * dy <= pad * pad;
        }

        static bool IsOverMinimap(Vector2 panelPos, float panelW, float panelH)
        {
            float mr = 92f;
            float mcx = panelW - 24f - 88f;
            float mcy = 20f + 88f;
            float dx = panelPos.x - mcx, dy = panelPos.y - mcy;
            return dx * dx + dy * dy <= mr * mr;
        }

        static bool IsOverInteractiveHudButton(Vector2 panelPos, float panelW, float panelH)
        {
            if (IsOverMinimap(panelPos, panelW, panelH)) return true;

            // 右下角 2x 技能轮与辅助圆钮精确命中排除
            if (HitRightBottomCircle(panelPos, panelW, panelH, 24f, 22f, 208f)) return true;   // 普攻
            if (HitRightBottomCircle(panelPos, panelW, panelH, 252f, 22f, 140f)) return true;  // 一技能
            if (HitRightBottomCircle(panelPos, panelW, panelH, 216f, 170f, 132f)) return true; // 二技能
            if (HitRightBottomCircle(panelPos, panelW, panelH, 88f, 244f, 132f)) return true;  // 三技能
            if (HitRightBottomCircle(panelPos, panelW, panelH, 406f, 22f, 124f)) return true;  // 血包
            if (HitRightBottomCircle(panelPos, panelW, panelH, 362f, 162f, 124f)) return true; // 开镜
            if (HitRightBottomCircle(panelPos, panelW, panelH, 12f, 360f, 120f)) return true;  // 跳跃
            return false;
        }

        VisualElement AddCircleBtn(VisualElement parent, string txt, float right, float bottom, float dia, Color bg, System.Action onTap)
        {
            var b = UiKit.CircleButton(dia, right, bottom, bg, new Color(1f, 1f, 1f, 0.34f), 2.5f, onTap);
            b.Add(UiKit.Label(txt, 22, Color.white, ui.SdfFont, true));
            parent.Add(b);
            return b;
        }
    }
}
