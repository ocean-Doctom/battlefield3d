using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using Battlefield3D.Match;

namespace Battlefield3D.Combat
{
    /// <summary>
    /// 高清 PC 端 UI Toolkit (UnityEngine.UIElements) 战术界面：
    /// - 零外部包依赖（使用 Unity 6 内置 com.unity.modules.uielements）
    /// - GPU 矢量级圆角/纯圆形裁剪 (overflow: Hidden + borderRadius) 与高清动态字体，彻底告别像素颗粒
    /// - 左上角：剩余 / 淘汰战况栏 + 视角模式 (FPP / TPP)
    /// - 顶部中央：高清平滑滚动指南针
    /// - 右上角：圆形局部小地图（默认显示周围 ±85m），含视野扇形与队友/敌人圆点
    /// - 按 M 键放大全图（650m x 650m + A~G/1~5 网格），再按 M / Esc 关闭
    /// - 底部中央：双武器亮金高亮卡片 + 双层能量/生命血条
    /// - 屏幕中央：锐利动态扩张准星 + 命中跳红 Hitmarker
    /// </summary>
    public class CombatHud : MonoBehaviour
    {
        [Header("核心引用")]
        [SerializeField] PerspectiveController perspective;
        [SerializeField] WeaponController weapons;

        [Header("地图设置")]
        [SerializeField] KeyCode fullMapKey = KeyCode.M;
        [SerializeField] float worldHalfSpan = 325f;
        [SerializeField] float minimapViewRadius = 85f;
        [SerializeField] float minimapDiameter = 176f;

        bool fullMapOpen;
        float hitmarkerTimer;

        GameObject uiGo;
        PanelSettings panelSettings;
        PanelTextSettings textSettings;
        VisualElement hudRoot;
        VisualElement fullMapRoot;
        VisualElement miniMapPanel;
        VisualElement crosshairRoot;

        Font uiFont;
        FontAsset uiSdfFont;
        Texture2D fullMapTex;
        Color32[] fullMapPixels;
        Texture2D coneTex;
        Texture2D arrowTex;
        const int FullMapRes = 1024;

        // 左上角：剩余/淘汰 + 4人小队生命值与健康值栏
        Label lblAlive;
        Label lblKills;
        int cachedAlive = -1;
        int cachedKills = -1;
        readonly SquadMemberUi[] squadUis = new SquadMemberUi[4];

        class SquadMemberUi
        {
            public VisualElement root;
            public Label nameLbl;
            public VisualElement badge;
            public VisualElement hpFill;
            public string cachedName;
            public int cachedHp = -1;
            public bool cachedAlive = true;
        }

        Texture2D fadeTex;
        readonly Dictionary<WeaponClass, Texture2D> weaponIcons = new Dictionary<WeaponClass, Texture2D>();

        static readonly Color[] SquadSlotColors =
        {
            new Color(0.98f, 0.80f, 0.22f), // 1号 自己（金黄）
            new Color(0.28f, 0.72f, 0.98f), // 2号 队友（天蓝）
            new Color(0.18f, 0.92f, 0.56f), // 3号 队友（翠绿）
            new Color(0.98f, 0.54f, 0.24f)  // 4号 队友（橙红）
        };

        // 顶部指南针
        Label lblCompassDeg;
        readonly List<CompassTick> compassTicks = new List<CompassTick>();
        const float CompassWidth = 520f;

        // 右上角圆形小地图
        VisualElement miniMapImage;
        VisualElement miniCone;
        VisualElement miniPlayerArrow;
        VisualElement miniZoneWhiteRing;
        VisualElement miniZoneBlueRing;
        VisualElement zoneBarFill;
        Label lblTimer;
        readonly List<VisualElement> miniDots = new List<VisualElement>();

        // 全图
        float fullMapSize = 620f;
        VisualElement fullPlayerArrow;
        VisualElement fullZoneWhiteRing;
        VisualElement fullZoneBlueRing;
        readonly List<VisualElement> fullDots = new List<VisualElement>();

        bool hasMatchStats;
        MatchStatsSnapshot matchStats;
        bool hasZoneStats;
        SafeZoneSnapshot zoneStats;

        // 底部双武器卡片 & 血条
        VisualElement hpFill;
        readonly WeaponSlotUi[] slotUis = new WeaponSlotUi[2];

        // 准星 & Hitmarker
        VisualElement chTop, chBottom, chLeft, chRight, chDot;
        readonly VisualElement[] hmBars = new VisualElement[4];

        readonly BfActor[] actorScratch = new BfActor[160];

        struct CompassTick
        {
            public VisualElement ve;
            public int deg;
        }

        class WeaponSlotUi
        {
            public VisualElement root;
            public VisualElement icon;
            public VisualElement badge;
            public Label numLbl;
            public Label ammo;
            public VisualElement underline;
            public VisualElement reloadBar;
            public WeaponData cachedWeapon;
            public int cachedMag = -1;
            public int cachedReserve = -1;
            public bool cachedReloading;
            public int cachedState = -1;
        }

        VisualElement boostTrack;
        VisualElement boostFill;
        float cachedBoost = -1f;
        float cachedHpFrac = -1f;
        int cachedCompassDeg = -1;
        int cachedTimerSec = -1;
        bool legacyPanelsHidden;
        bool boundMatchEvents;
        bool boundZoneEvents;
        HealthComponent cachedSelfHealth;
        static string[] degStrings;

        static string FormatDeg(int deg)
        {
            if (degStrings == null)
            {
                degStrings = new string[360];
                for (int i = 0; i < 360; i++) degStrings[i] = i.ToString();
            }
            return degStrings[((deg % 360) + 360) % 360];
        }

        public bool IsFullMapOpen => fullMapOpen || (TacticalFullMap.Instance && TacticalFullMap.Instance.IsOpen);

        // --- 跨平台解耦公共接口（PC 键鼠 / 安卓触屏 UI 均可直接调用） ---

        public void ToggleFullMap()
        {
            if (TacticalFullMap.Instance) { TacticalFullMap.Instance.ToggleMap(); return; }
            SetFullMap(!fullMapOpen);
        }

        public void SetFullMap(bool open)
        {
            if (TacticalFullMap.Instance)
            {
                fullMapOpen = false;
                if (fullMapRoot != null) fullMapRoot.style.display = DisplayStyle.None;
                if (miniMapPanel != null) miniMapPanel.style.display = DisplayStyle.Flex;
                if (crosshairRoot != null) crosshairRoot.style.display = DisplayStyle.Flex;
                TacticalFullMap.Instance.SetOpen(open);
                return;
            }
            fullMapOpen = open;
            if (fullMapRoot != null) fullMapRoot.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            if (miniMapPanel != null) miniMapPanel.style.display = open ? DisplayStyle.None : DisplayStyle.Flex;
            if (crosshairRoot != null) crosshairRoot.style.display = open ? DisplayStyle.None : DisplayStyle.Flex;
        }

        void Awake()
        {
            if (!perspective) perspective = GetComponent<PerspectiveController>();
            if (!weapons) weapons = GetComponent<WeaponController>();
            Battlefield3D.Core.MatchContext.RegisterHud(this);
        }

        void Start()
        {
            InitTexturesAndFont();
            BakeFullMapTexture();
            BuildUiDocument();
            SetFullMap(false);
        }

        void OnEnable()
        {
            if (weapons) weapons.OnHitMarker += HandleHitMarker;
            if (MatchManager.Instance) MatchManager.Instance.OnMatchStatsUpdated += HandleMatchStats;
            if (SafeZoneController.Instance) SafeZoneController.Instance.OnSafeZoneUpdated += HandleSafeZone;
            if (uiGo) uiGo.SetActive(true);
        }

        void OnDisable()
        {
            if (weapons) weapons.OnHitMarker -= HandleHitMarker;
            if (MatchManager.Instance) MatchManager.Instance.OnMatchStatsUpdated -= HandleMatchStats;
            if (SafeZoneController.Instance) SafeZoneController.Instance.OnSafeZoneUpdated -= HandleSafeZone;
            if (uiGo) uiGo.SetActive(false);
        }

        void HandleMatchStats(MatchStatsSnapshot s) { hasMatchStats = true; matchStats = s; }
        void HandleSafeZone(SafeZoneSnapshot s) { hasZoneStats = true; zoneStats = s; }

        void OnDestroy()
        {
            if (uiGo) Destroy(uiGo);
            if (panelSettings) Destroy(panelSettings);
            if (textSettings) Destroy(textSettings);
            if (uiSdfFont) Destroy(uiSdfFont);
            if (fadeTex) Destroy(fadeTex);
            foreach (var t in weaponIcons.Values) if (t) Destroy(t);
        }

        void HandleHitMarker(bool hit)
        {
            if (hit) hitmarkerTimer = 0.16f;
        }

        void Update()
        {
            if (hitmarkerTimer > 0f)
                hitmarkerTimer = Mathf.Max(0f, hitmarkerTimer - Time.deltaTime);

            if (!TacticalFullMap.Instance)
            {
                if (Input.GetKeyDown(fullMapKey))
                    ToggleFullMap();
                else if (fullMapOpen && Input.GetKeyDown(KeyCode.Escape))
                    SetFullMap(false);
            }

            if (MatchManager.Instance && !boundMatchEvents)
            {
                boundMatchEvents = true;
                MatchManager.Instance.OnMatchStatsUpdated -= HandleMatchStats;
                MatchManager.Instance.OnMatchStatsUpdated += HandleMatchStats;
            }
            if (SafeZoneController.Instance && !boundZoneEvents)
            {
                boundZoneEvents = true;
                SafeZoneController.Instance.OnSafeZoneUpdated -= HandleSafeZone;
                SafeZoneController.Instance.OnSafeZoneUpdated += HandleSafeZone;
            }

            if (hudRoot == null) return;

            // 闯关模式下隐藏旧吃鸡左上角剩余/小队栏与底部双枪栏，交由独立 ActionSkillHud 显示（保留准星、指南针与圆形小地图）
            bool campaignMode = CombatFormController.Instance != null;
            if (campaignMode && !legacyPanelsHidden)
            {
                legacyPanelsHidden = true;
                var oldTopLeft = hudRoot.Q("TopLeft");
                if (oldTopLeft != null) oldTopLeft.style.display = DisplayStyle.None;
                var oldBottom = hudRoot.Q("BottomCenter");
                if (oldBottom != null) oldBottom.style.display = DisplayStyle.None;
            }

            var game = BattlefieldGame.Instance;
            bool matchActive = !game || game.IsMatchRunning;
            bool mobile = Application.isMobilePlatform || Battlefield3D.Core.InputRouter.IsMobileActive;
            bool blockedByOverlay = (PauseMenuController.Instance && PauseMenuController.Instance.IsPaused)
                || Battlefield3D.UI.DeathScreenController.IsOpen
                || (TacticalFullMap.Instance && TacticalFullMap.Instance.IsOpen);
            bool showUi = matchActive && !blockedByOverlay
                && (fullMapOpen || mobile || UnityEngine.Cursor.lockState == CursorLockMode.Locked);
            hudRoot.style.display = showUi ? DisplayStyle.Flex : DisplayStyle.None;
            if (!showUi) return;

            if (!campaignMode) UpdateTopLeft(game);
            UpdateCompass();
            if (!campaignMode) UpdateBottomBar(game);
            UpdateCrosshair();

            if (fullMapOpen)
                UpdateFullMap(game);
            else
                UpdateCircularMinimap(game);
        }

        // ==================== 构建高清 UI Toolkit 界面 ====================

        void InitTexturesAndFont()
        {
            // 全项目统一使用「Google Sans Flex + 微软雅黑中文 Fallback」GPU SDF 矢量字体
            uiFont = Battlefield3D.Core.GameFontProvider.GetBaseFont(48);
            uiSdfFont = Battlefield3D.Core.GameFontProvider.CreateSdfFont(48);
            coneTex = MakeConeTex(256, 32f);
            arrowTex = MakeArrowTex(128);
            fadeTex = MakeFadeTex();
        }

        void BuildUiDocument()
        {
            uiGo = new GameObject("TacticalHUD_UIDocument");
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            if (Application.isMobilePlatform)
            {
                panelSettings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
                panelSettings.referenceResolution = new Vector2Int(1280, 720);
                panelSettings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
                panelSettings.match = 0.5f;
            }
            else
            {
                // PC 端保持 1:1 真实屏幕物理像素渲染，避免小数倍拉伸发糊
                panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
                panelSettings.scale = 1f;
            }
            panelSettings.sortingOrder = 50;

            textSettings = ScriptableObject.CreateInstance<PanelTextSettings>();
            panelSettings.textSettings = textSettings;

            var doc = uiGo.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;

            var root = doc.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;
            root.style.position = Position.Absolute;
            root.style.left = 0; root.style.right = 0; root.style.top = 0; root.style.bottom = 0;

            hudRoot = MakeEl("HudRoot", root);
            hudRoot.style.position = Position.Absolute;
            hudRoot.style.left = 0; hudRoot.style.right = 0; hudRoot.style.top = 0; hudRoot.style.bottom = 0;

            BuildTopLeft();
            BuildCompass();
            BuildCircularMinimap();
            BuildFullMap();
            BuildBottomBar();
            BuildCrosshair();
        }

        void BuildTopLeft()
        {
            var container = MakeEl("TopLeft", hudRoot);
            container.style.position = Position.Absolute;
            container.style.left = 24;
            container.style.top = 20;

            var row = MakeEl("Row", container);
            row.style.flexDirection = FlexDirection.Row;

            // 剩余
            var aliveBox = MakeCard("AliveBox", row, 114, 38, new Color(0.05f, 0.07f, 0.10f, 0.78f), 6);
            aliveBox.style.flexDirection = FlexDirection.Row;
            aliveBox.style.alignItems = Align.Center;
            aliveBox.style.justifyContent = Justify.SpaceBetween;
            aliveBox.style.paddingLeft = 12; aliveBox.style.paddingRight = 12;
            aliveBox.style.marginRight = 8;
            MakeLabel("剩余", aliveBox, 16, new Color(0.78f, 0.82f, 0.86f), false);
            lblAlive = MakeLabel("1", aliveBox, 22, Color.white, true);

            // 淘汰
            var killBox = MakeCard("KillBox", row, 114, 38, new Color(0.05f, 0.07f, 0.10f, 0.78f), 6);
            killBox.style.flexDirection = FlexDirection.Row;
            killBox.style.alignItems = Align.Center;
            killBox.style.justifyContent = Justify.SpaceBetween;
            killBox.style.paddingLeft = 12; killBox.style.paddingRight = 12;
            MakeLabel("淘汰", killBox, 16, new Color(0.78f, 0.82f, 0.86f), false);
            lblKills = MakeLabel("0", killBox, 22, Color.white, true);

            // 和平精英式小队栏：彩色编号方块 + 昵称，左深右透渐变底，下方细血线
            var squadBox = MakeEl("SquadStatusList", container);
            squadBox.style.marginTop = 10;
            for (int i = 0; i < 4; i++)
            {
                var card = MakeEl("Squad_" + i, squadBox);
                card.style.width = 190;
                card.style.marginBottom = 4;

                var line = MakeEl("Row", card);
                line.style.flexDirection = FlexDirection.Row;
                line.style.alignItems = Align.Center;
                line.style.height = 20;
                line.style.backgroundImage = new StyleBackground(fadeTex);
                line.style.unityBackgroundImageTintColor = new Color(0f, 0f, 0f, 0.55f);

                var numBadge = MakeEl("Num", line);
                numBadge.style.width = 16;
                numBadge.style.height = 16;
                numBadge.style.marginLeft = 2;
                numBadge.style.marginRight = 6;
                numBadge.style.backgroundColor = SquadSlotColors[i];
                SetRadius(numBadge, 2);
                numBadge.style.alignItems = Align.Center;
                numBadge.style.justifyContent = Justify.Center;
                var numLbl = MakeLabel((i + 1).ToString(), numBadge, 11, new Color(0.08f, 0.08f, 0.08f), true);
                numLbl.style.textShadow = new TextShadow { color = new Color(0f, 0f, 0f, 0f) };

                string initName = i == 0
                    ? (Battlefield3D.Core.GameSettingsManager.Instance ? Battlefield3D.Core.GameSettingsManager.Instance.PlayerName : "玩家01")
                    : $"队友-0{i + 1}";
                var nameLbl = MakeLabel(initName, line, 12, Color.white, false);

                var hpTrack = MakeEl("HpTrack", card);
                hpTrack.style.height = 3;
                hpTrack.style.width = 150;
                hpTrack.style.marginLeft = 2;
                hpTrack.style.marginTop = 2;
                hpTrack.style.backgroundColor = new Color(0f, 0f, 0f, 0.45f);
                hpTrack.style.overflow = Overflow.Hidden;

                var hpFillBar = MakeEl("HpFill", hpTrack);
                hpFillBar.style.height = Length.Percent(100);
                hpFillBar.style.width = Length.Percent(100);
                hpFillBar.style.backgroundColor = new Color(0.96f, 0.97f, 0.98f, 0.95f);

                squadUis[i] = new SquadMemberUi
                {
                    root = card,
                    nameLbl = nameLbl,
                    badge = numBadge,
                    hpFill = hpFillBar
                };
            }
        }

        void BuildCompass()
        {
            var bar = MakeEl("CompassBar", hudRoot);
            bar.style.position = Position.Absolute;
            bar.style.top = 0;
            bar.style.left = Length.Percent(50);
            bar.style.marginLeft = -CompassWidth * 0.5f;
            bar.style.width = CompassWidth;
            bar.style.height = 46;
            bar.style.backgroundColor = Color.clear;
            bar.style.overflow = Overflow.Hidden;

            for (int deg = 0; deg < 360; deg += 15)
            {
                bool major = deg % 45 == 0;
                var tick = MakeEl("Tick_" + deg, bar);
                tick.style.position = Position.Absolute;
                tick.style.top = 2;
                tick.style.width = 56;
                tick.style.alignItems = Align.Center;

                var line = MakeEl("Line", tick);
                line.style.width = major ? 2 : 1.5f;
                line.style.height = major ? 10 : 6;
                line.style.backgroundColor = new Color(1f, 1f, 1f, major ? 0.92f : 0.55f);

                var lbl = MakeLabel(CompassLabel(deg), tick, major ? 16 : 13, major ? Color.white : new Color(0.84f, 0.87f, 0.90f, 0.88f), major);
                lbl.style.marginTop = 2;

                compassTicks.Add(new CompassTick { ve = tick, deg = deg });
            }

            // 中央当前角度（透明，不再用黑色圆角底）
            var centerBox = MakeEl("CompassCenter", hudRoot);
            centerBox.style.position = Position.Absolute;
            centerBox.style.top = 0;
            centerBox.style.width = 72;
            centerBox.style.height = 46;
            centerBox.style.backgroundColor = Color.clear;
            centerBox.style.left = Length.Percent(50);
            centerBox.style.marginLeft = -36;
            centerBox.style.alignItems = Align.Center;
            centerBox.style.justifyContent = Justify.Center;

            var ptr = MakeEl("Ptr", centerBox);
            ptr.style.position = Position.Absolute;
            ptr.style.top = 2;
            ptr.style.width = 12;
            ptr.style.height = 8;
            ptr.style.backgroundImage = new StyleBackground(arrowTex);
            ptr.style.unityBackgroundImageTintColor = new Color(0.98f, 0.80f, 0.22f);
            ptr.style.rotate = new StyleRotate(new Rotate(Angle.Degrees(180f)));

            lblCompassDeg = MakeLabel("0", centerBox, 21, Color.white, true);
            lblCompassDeg.style.marginTop = 6;
        }

        void BuildCircularMinimap()
        {
            float d = minimapDiameter;
            miniMapPanel = MakeEl("MiniMapPanel", hudRoot);
            miniMapPanel.style.position = Position.Absolute;
            miniMapPanel.style.right = 24;
            miniMapPanel.style.top = 20;
            miniMapPanel.style.width = d;
            miniMapPanel.style.alignItems = Align.Center;

            // GPU 矢量纯圆形容器 + 细腻白金边框
            var circle = MakeEl("CircleMask", miniMapPanel);
            circle.style.width = d;
            circle.style.height = d;
            SetRadius(circle, d * 0.5f);
            SetBorder(circle, 2.5f, new Color(0.92f, 0.95f, 0.98f, 0.88f));
            circle.style.backgroundColor = new Color(0.08f, 0.12f, 0.16f, 0.9f);
            circle.style.overflow = Overflow.Hidden;
            circle.pickingMode = PickingMode.Position;
            circle.RegisterCallback<PointerDownEvent>(evt =>
            {
                // 手机上由触屏层处理，避免同一次点击开关两次
                if (Application.isMobilePlatform) return;
                ToggleFullMap();
                evt.StopPropagation();
            });

            // 内层整岛高清底图（按视野比例放大并平移，零 CPU 拷贝）
            float worldFull = worldHalfSpan * 2f;
            float imgSize = d * (worldFull / (minimapViewRadius * 2f));
            miniMapImage = MakeEl("MapBg", circle);
            miniMapImage.style.position = Position.Absolute;
            miniMapImage.style.width = imgSize;
            miniMapImage.style.height = imgSize;
            miniMapImage.style.backgroundImage = new StyleBackground(fullMapTex);

            // 柔和视野扇形锥
            float coneSize = d * 0.86f;
            miniCone = MakeEl("ViewCone", circle);
            miniCone.style.position = Position.Absolute;
            miniCone.style.width = coneSize;
            miniCone.style.height = coneSize;
            miniCone.style.left = (d - coneSize) * 0.5f;
            miniCone.style.top = (d - coneSize) * 0.5f;
            miniCone.style.backgroundImage = new StyleBackground(coneTex);
            miniCone.style.unityBackgroundImageTintColor = new Color(1f, 1f, 1f, 0.34f);

            // 动态队友/敌人标点池
            for (int i = 0; i < 32; i++)
            {
                var dot = MakeEl("Dot_" + i, circle);
                dot.style.position = Position.Absolute;
                dot.style.width = 10;
                dot.style.height = 10;
                SetRadius(dot, 5f);
                SetBorder(dot, 1f, new Color(0f, 0f, 0f, 0.65f));
                dot.style.display = DisplayStyle.None;
                miniDots.Add(dot);
            }

            // 安全区当前白圈与下阶段蓝圈（叠在圆图内）
            miniZoneWhiteRing = MakeEl("MiniZoneWhite", circle);
            miniZoneWhiteRing.style.position = Position.Absolute;
            SetBorder(miniZoneWhiteRing, 1.5f, new Color(1f, 1f, 1f, 0.85f));
            miniZoneWhiteRing.style.display = DisplayStyle.None;

            miniZoneBlueRing = MakeEl("MiniZoneBlue", circle);
            miniZoneBlueRing.style.position = Position.Absolute;
            SetBorder(miniZoneBlueRing, 1.5f, new Color(0.24f, 0.72f, 1f, 0.90f));
            miniZoneBlueRing.style.display = DisplayStyle.None;

            // 玩家中心亮黄方向箭头
            miniPlayerArrow = MakeEl("PlayerArrow", circle);
            miniPlayerArrow.style.position = Position.Absolute;
            miniPlayerArrow.style.width = 18;
            miniPlayerArrow.style.height = 18;
            miniPlayerArrow.style.left = (d - 18f) * 0.5f;
            miniPlayerArrow.style.top = (d - 18f) * 0.5f;
            miniPlayerArrow.style.backgroundImage = new StyleBackground(arrowTex);
            miniPlayerArrow.style.unityBackgroundImageTintColor = new Color(0.98f, 0.84f, 0.22f);

            // 正北标 N
            var nLbl = MakeLabel("N", circle, 13, Color.white, true);
            nLbl.style.position = Position.Absolute;
            nLbl.style.top = 3;
            nLbl.style.left = Length.Percent(50);
            nLbl.style.marginLeft = -7;

            // 底部安全区进度条
            var barBg = MakeCard("ZoneBarBg", miniMapPanel, d - 16f, 7f, new Color(0.05f, 0.07f, 0.10f, 0.80f), 3);
            barBg.style.marginTop = 8;
            barBg.style.overflow = Overflow.Hidden;
            zoneBarFill = MakeEl("ZoneBarFill", barBg);
            zoneBarFill.style.width = Length.Percent(68);
            zoneBarFill.style.height = Length.Percent(100);
            zoneBarFill.style.backgroundColor = new Color(0.24f, 0.70f, 0.98f);

            // 倒计时 + [M] 全图提示
            var infoRow = MakeEl("InfoRow", miniMapPanel);
            infoRow.style.width = d - 16f;
            infoRow.style.marginTop = 6;
            infoRow.style.flexDirection = FlexDirection.Row;
            infoRow.style.alignItems = Align.Center;
            infoRow.style.justifyContent = Justify.SpaceBetween;

            var leftGroup = MakeEl("Left", infoRow);
            leftGroup.style.flexDirection = FlexDirection.Row;
            leftGroup.style.alignItems = Align.Center;

            var warn = MakeCard("Warn", leftGroup, 20, 20, new Color(0.88f, 0.24f, 0.18f, 0.95f), 4);
            warn.style.alignItems = Align.Center;
            warn.style.justifyContent = Justify.Center;
            warn.style.marginRight = 6;
            MakeLabel("!", warn, 14, Color.white, true);

            lblTimer = MakeLabel("00:00", leftGroup, 15, Color.white, true);
        }

        void BuildFullMap()
        {
            fullMapSize = Mathf.Clamp(Mathf.Min(Screen.width, Screen.height) * 0.74f, 360f, 760f);
            fullMapRoot = MakeEl("FullMapOverlay", hudRoot);
            fullMapRoot.style.position = Position.Absolute;
            fullMapRoot.style.left = 0; fullMapRoot.style.right = 0; fullMapRoot.style.top = 0; fullMapRoot.style.bottom = 0;
            fullMapRoot.style.backgroundColor = new Color(0.02f, 0.03f, 0.05f, 0.72f);
            fullMapRoot.style.alignItems = Align.Center;
            fullMapRoot.style.justifyContent = Justify.Center;

            var frame = MakeCard("FullMapFrame", fullMapRoot, fullMapSize + 24, fullMapSize + 60, new Color(0.07f, 0.09f, 0.12f, 0.95f), 10);
            SetBorder(frame, 1.5f, new Color(1f, 1f, 1f, 0.16f));
            frame.style.paddingLeft = 12; frame.style.paddingRight = 12;
            frame.style.paddingTop = 10; frame.style.paddingBottom = 12;

            var header = MakeEl("Header", frame);
            header.style.flexDirection = FlexDirection.Row;
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.alignItems = Align.Center;
            header.style.marginBottom = 8;
            MakeLabel("海岛战术全图  (650m × 650m)", header, 16, Color.white, true);
            MakeLabel("按 [M] 或 [Esc] 关闭", header, 14, new Color(0.80f, 0.85f, 0.90f), false);

            var mapBox = MakeEl("MapBox", frame);
            mapBox.style.width = fullMapSize;
            mapBox.style.height = fullMapSize;
            mapBox.style.backgroundImage = new StyleBackground(fullMapTex);
            mapBox.style.overflow = Overflow.Hidden;
            SetRadius(mapBox, 4);

            // A~G / 1~5 网格线
            string[] cols = { "A", "B", "C", "D", "E", "F", "G" };
            for (int i = 1; i < 7; i++)
            {
                var vl = MakeEl("GV_" + i, mapBox);
                vl.style.position = Position.Absolute;
                vl.style.left = fullMapSize * i / 7f;
                vl.style.top = 0; vl.style.bottom = 0; vl.style.width = 1;
                vl.style.backgroundColor = new Color(1f, 1f, 1f, 0.16f);
            }
            for (int i = 0; i < 7; i++)
            {
                var cl = MakeLabel(cols[i], mapBox, 14, new Color(1f, 1f, 1f, 0.85f), true);
                cl.style.position = Position.Absolute;
                cl.style.left = fullMapSize * (i + 0.5f) / 7f - 6;
                cl.style.top = 4;
            }
            for (int j = 1; j < 5; j++)
            {
                var hl = MakeEl("GH_" + j, mapBox);
                hl.style.position = Position.Absolute;
                hl.style.top = fullMapSize * j / 5f;
                hl.style.left = 0; hl.style.right = 0; hl.style.height = 1;
                hl.style.backgroundColor = new Color(1f, 1f, 1f, 0.16f);
            }
            for (int j = 0; j < 5; j++)
            {
                var rl = MakeLabel((j + 1).ToString(), mapBox, 14, new Color(1f, 1f, 1f, 0.85f), true);
                rl.style.position = Position.Absolute;
                rl.style.top = fullMapSize * (j + 0.5f) / 5f - 10;
                rl.style.left = 6;
            }

            for (int i = 0; i < 40; i++)
            {
                var dot = MakeEl("FullDot_" + i, mapBox);
                dot.style.position = Position.Absolute;
                dot.style.width = 12;
                dot.style.height = 12;
                SetRadius(dot, 6f);
                SetBorder(dot, 1.5f, new Color(0f, 0f, 0f, 0.7f));
                dot.style.display = DisplayStyle.None;
                fullDots.Add(dot);
            }

            fullZoneWhiteRing = MakeEl("FullZoneWhite", mapBox);
            fullZoneWhiteRing.style.position = Position.Absolute;
            SetBorder(fullZoneWhiteRing, 2f, new Color(1f, 1f, 1f, 0.90f));
            fullZoneWhiteRing.style.display = DisplayStyle.None;

            fullZoneBlueRing = MakeEl("FullZoneBlue", mapBox);
            fullZoneBlueRing.style.position = Position.Absolute;
            SetBorder(fullZoneBlueRing, 2f, new Color(0.24f, 0.72f, 1f, 0.92f));
            fullZoneBlueRing.style.display = DisplayStyle.None;

            fullPlayerArrow = MakeEl("FullPlayerArrow", mapBox);
            fullPlayerArrow.style.position = Position.Absolute;
            fullPlayerArrow.style.width = 22;
            fullPlayerArrow.style.height = 22;
            fullPlayerArrow.style.backgroundImage = new StyleBackground(arrowTex);
            fullPlayerArrow.style.unityBackgroundImageTintColor = new Color(0.98f, 0.84f, 0.22f);
        }

        void BuildBottomBar()
        {
            var root = MakeEl("BottomCenter", hudRoot);
            root.style.position = Position.Absolute;
            root.style.bottom = 22;
            root.style.left = Length.Percent(50);
            root.style.width = 340;
            root.style.marginLeft = -170;
            root.style.alignItems = Align.Center;

            // 和平精英式双武器槽：线稿枪械图标 + 角标编号，当前武器深底金色描边
            var cardsRow = MakeEl("WeaponCards", root);
            cardsRow.style.flexDirection = FlexDirection.Row;
            cardsRow.style.marginBottom = 6;

            for (int i = 0; i < 2; i++)
            {
                var card = MakeCard("Slot_" + i, cardsRow, 160, 50, new Color(0f, 0f, 0f, 0.22f), 2);
                if (i == 0) card.style.marginRight = 8;
                SetBorder(card, 1f, new Color(1f, 1f, 1f, 0.16f));
                card.style.overflow = Overflow.Hidden;

                var icon = MakeEl("Icon", card);
                icon.style.position = Position.Absolute;
                icon.style.left = 10; icon.style.top = 4;
                icon.style.width = 120; icon.style.height = 35;

                var ammo = MakeLabel("", card, 11, new Color(0.94f, 0.95f, 0.96f), true);
                ammo.style.position = Position.Absolute;
                ammo.style.left = 6; ammo.style.bottom = 3;

                var badge = MakeEl("Num", card);
                badge.style.position = Position.Absolute;
                badge.style.right = 0; badge.style.top = 0;
                badge.style.width = 15; badge.style.height = 15;
                badge.style.alignItems = Align.Center;
                badge.style.justifyContent = Justify.Center;
                badge.style.backgroundColor = new Color(1f, 1f, 1f, 0.22f);
                var numLbl = MakeLabel((i + 1).ToString(), badge, 10, Color.white, true);

                var underline = MakeEl("Underline", card);
                underline.style.position = Position.Absolute;
                underline.style.left = 0; underline.style.right = 0; underline.style.bottom = 0;
                underline.style.height = 2;
                underline.style.backgroundColor = new Color(0.98f, 0.80f, 0.22f, 0.95f);

                var reloadBar = MakeEl("ReloadBar", card);
                reloadBar.style.position = Position.Absolute;
                reloadBar.style.left = 0; reloadBar.style.bottom = 0;
                reloadBar.style.height = 2;
                reloadBar.style.width = Length.Percent(0);
                reloadBar.style.backgroundColor = Color.white;

                slotUis[i] = new WeaponSlotUi
                {
                    root = card,
                    icon = icon,
                    badge = badge,
                    numLbl = numLbl,
                    ammo = ammo,
                    underline = underline,
                    reloadBar = reloadBar
                };
            }

            // 能量细条：有能量时才显示
            boostTrack = MakeEl("BoostBg", root);
            boostTrack.style.width = 300;
            boostTrack.style.height = 2;
            boostTrack.style.marginBottom = 2;
            boostTrack.style.backgroundColor = new Color(0f, 0f, 0f, 0.35f);
            boostTrack.style.overflow = Overflow.Hidden;
            boostFill = MakeEl("BoostFill", boostTrack);
            boostFill.style.height = Length.Percent(100);
            boostFill.style.width = Length.Percent(0);
            boostFill.style.backgroundColor = new Color(0.98f, 0.70f, 0.22f, 0.95f);

            // 生命细长条
            var hpBg = MakeEl("HpBg", root);
            hpBg.style.width = 300;
            hpBg.style.height = 6;
            hpBg.style.backgroundColor = new Color(0f, 0f, 0f, 0.45f);
            SetBorder(hpBg, 1f, new Color(1f, 1f, 1f, 0.22f));
            hpBg.style.overflow = Overflow.Hidden;

            hpFill = MakeEl("HpFill", hpBg);
            hpFill.style.width = Length.Percent(100);
            hpFill.style.height = Length.Percent(100);
            hpFill.style.backgroundColor = new Color(0.96f, 0.97f, 0.98f, 0.96f);
        }

        Texture2D GetWeaponIcon(WeaponClass cls)
        {
            if (weaponIcons.TryGetValue(cls, out var tex) && tex) return tex;
            tex = BuildWeaponLineIcon(cls);
            weaponIcons[cls] = tex;
            return tex;
        }

        // 先画实心剪影再取边缘，得到和平精英式白色线稿枪械图标（枪口朝左）
        static Texture2D BuildWeaponLineIcon(WeaponClass cls)
        {
            const int w = 192, h = 56;
            var mask = new bool[w * h];
            void Rect(int x0, int y0, int x1, int y1)
            {
                for (int y = Mathf.Max(0, y0); y < Mathf.Min(h, y1); y++)
                    for (int x = Mathf.Max(0, x0); x < Mathf.Min(w, x1); x++)
                        mask[y * w + x] = true;
            }
            void Poly(params Vector2[] p)
            {
                float minX = w, maxX = 0, minY = h, maxY = 0;
                foreach (var v in p) { minX = Mathf.Min(minX, v.x); maxX = Mathf.Max(maxX, v.x); minY = Mathf.Min(minY, v.y); maxY = Mathf.Max(maxY, v.y); }
                for (int y = Mathf.Max(0, (int)minY); y <= Mathf.Min(h - 1, (int)maxY); y++)
                    for (int x = Mathf.Max(0, (int)minX); x <= Mathf.Min(w - 1, (int)maxX); x++)
                    {
                        float px = x + 0.5f, py = y + 0.5f;
                        bool inside = false;
                        for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
                        {
                            if ((p[i].y > py) != (p[j].y > py)
                                && px < (p[j].x - p[i].x) * (py - p[i].y) / (p[j].y - p[i].y) + p[i].x)
                                inside = !inside;
                        }
                        if (inside) mask[y * w + x] = true;
                    }
            }
            Vector2 V(float x, float y) => new Vector2(x, y);

            if (cls == WeaponClass.SMG)
            {
                Rect(18, 31, 44, 35);
                Rect(12, 29, 22, 37);
                Rect(40, 24, 128, 41);
                Rect(56, 41, 118, 44);
                Poly(V(70, 24), V(82, 24), V(80, 4), V(68, 4));
                Poly(V(104, 24), V(114, 24), V(119, 9), V(110, 9));
                Rect(128, 32, 172, 37);
                Rect(166, 20, 178, 37);
            }
            else if (cls == WeaponClass.SniperRifle)
            {
                Rect(2, 32, 70, 35);
                Rect(66, 27, 126, 38);
                Rect(72, 42, 124, 48);
                Rect(68, 43, 74, 47);
                Rect(84, 38, 90, 42);
                Rect(108, 38, 114, 42);
                Rect(102, 21, 110, 27);
                Poly(V(124, 38), V(188, 36), V(188, 20), V(172, 17), V(150, 25), V(124, 27));
            }
            else
            {
                Rect(4, 29, 16, 37);
                Rect(8, 31, 52, 35);
                Rect(46, 27, 92, 39);
                Rect(88, 25, 140, 41);
                Rect(60, 41, 132, 44);
                Poly(V(96, 25), V(108, 25), V(104, 5), V(92, 7));
                Poly(V(122, 25), V(132, 25), V(136, 10), V(128, 10));
                Poly(V(138, 38), V(186, 40), V(188, 22), V(176, 20), V(150, 28), V(138, 28));
            }

            var px32 = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (!mask[y * w + x]) continue;
                    bool edge = false;
                    for (int dy = -2; dy <= 2 && !edge; dy++)
                        for (int dx = -2; dx <= 2 && !edge; dx++)
                        {
                            if (dx * dx + dy * dy > 5) continue;
                            int nx = x + dx, ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= w || ny >= h || !mask[ny * w + nx]) edge = true;
                        }
                    px32[y * w + x] = new Color32(255, 255, 255, (byte)(edge ? 255 : 46));
                }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px32);
            tex.Apply();
            return tex;
        }

        static Texture2D MakeFadeTex()
        {
            const int w = 64;
            var tex = new Texture2D(w, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w];
            for (int x = 0; x < w; x++)
                px[x] = new Color32(255, 255, 255, (byte)(255 * (1f - Mathf.SmoothStep(0.35f, 1f, x / (float)(w - 1)))));
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        void BuildCrosshair()
        {
            crosshairRoot = MakeEl("Crosshair", hudRoot);
            crosshairRoot.style.position = Position.Absolute;
            crosshairRoot.style.left = Length.Percent(50);
            crosshairRoot.style.top = Length.Percent(50);

            chTop = MakeCrossBar("Top", crosshairRoot, 2, 11);
            chBottom = MakeCrossBar("Bottom", crosshairRoot, 2, 11);
            chLeft = MakeCrossBar("Left", crosshairRoot, 11, 2);
            chRight = MakeCrossBar("Right", crosshairRoot, 11, 2);

            chDot = MakeEl("Dot", crosshairRoot);
            chDot.style.position = Position.Absolute;
            chDot.style.width = 4; chDot.style.height = 4;
            chDot.style.left = -2; chDot.style.top = -2;
            SetRadius(chDot, 2);
            chDot.style.backgroundColor = Color.white;

            Vector2[] hmPos = { new Vector2(-12, -12), new Vector2(12, -12), new Vector2(-12, 12), new Vector2(12, 12) };
            float[] hmRot = { 45f, -45f, -45f, 45f };
            for (int i = 0; i < 4; i++)
            {
                var bar = MakeCrossBar("HM_" + i, crosshairRoot, 10, 2.5f);
                bar.style.left = hmPos[i].x - 5f;
                bar.style.top = hmPos[i].y - 1.25f;
                bar.style.rotate = new StyleRotate(new Rotate(Angle.Degrees(hmRot[i])));
                bar.style.backgroundColor = new Color(1f, 0.24f, 0.20f, 0f);
                hmBars[i] = bar;
            }
        }

        // ==================== 每帧刷新逻辑 ====================

        void UpdateTopLeft(BattlefieldGame game)
        {
            int alive = hasMatchStats ? matchStats.alivePlayers : (game ? Mathf.Max(1, game.CurrentFrame.enemiesAlive + 1) : 1);
            int kills = hasMatchStats ? matchStats.playerKills : (game ? game.CurrentFrame.kills : 0);
            if (cachedAlive != alive && lblAlive != null) { cachedAlive = alive; lblAlive.text = alive.ToString(); }
            if (cachedKills != kills && lblKills != null) { cachedKills = kills; lblKills.text = kills.ToString(); }

            // 零 GC 刷新 1~4 号小队成员（自己 + 3名队友）生命值与健康值
            var allTeams = TeamComponent.AllActive;
            for (int slot = 0; slot < 4; slot++)
            {
                var ui = squadUis[slot];
                if (ui == null) continue;

                TeamComponent member = null;
                int wantIdx = slot + 1;
                for (int j = 0; j < allTeams.Count; j++)
                {
                    var tc = allTeams[j];
                    if (tc && tc.TeamId == 1 && tc.MemberIndex == wantIdx)
                    {
                        member = tc;
                        break;
                    }
                }

                if (!member)
                {
                    ui.root.style.display = slot == 0 ? DisplayStyle.Flex : DisplayStyle.None;
                    continue;
                }

                ui.root.style.display = DisplayStyle.Flex;
                string dispName = member.IsPlayer
                    ? (Battlefield3D.Core.GameSettingsManager.Instance ? Battlefield3D.Core.GameSettingsManager.Instance.PlayerName : member.DisplayName)
                    : member.DisplayName;
                if (ui.cachedName != dispName)
                {
                    ui.cachedName = dispName;
                    ui.nameLbl.text = dispName;
                }

                var hc = member.Health;
                float curHp = hc ? hc.CurrentHealth : 100f;
                float maxHp = hc && hc.MaxHealth > 0.1f ? hc.MaxHealth : 100f;
                bool isAlive = !hc || hc.IsAlive;
                float hpFrac = isAlive ? Mathf.Clamp01(curHp / maxHp) : 0f;
                int hpInt = isAlive ? Mathf.CeilToInt(curHp) : 0;

                if (ui.cachedHp == hpInt && ui.cachedAlive == isAlive) continue;
                ui.cachedHp = hpInt;
                ui.cachedAlive = isAlive;
                ui.hpFill.style.width = Length.Percent(hpFrac * 100f);
                ui.hpFill.style.backgroundColor = hpFrac > 0.35f
                    ? new Color(0.96f, 0.97f, 0.98f, 0.95f)
                    : new Color(0.96f, 0.26f, 0.22f, 0.98f);
                ui.badge.style.backgroundColor = isAlive ? SquadSlotColors[slot] : new Color(0.45f, 0.46f, 0.48f);
                ui.nameLbl.style.color = isAlive ? Color.white : new Color(0.62f, 0.64f, 0.66f);
                ui.root.style.opacity = isAlive ? 1f : 0.6f;
            }
        }

        void UpdateCompass()
        {
            float yaw = GetPlayerYawDeg();
            float pxPerDeg = CompassWidth / 130f;
            float centerX = CompassWidth * 0.5f;
            for (int i = 0; i < compassTicks.Count; i++)
            {
                var t = compassTicks[i];
                float diff = Mathf.DeltaAngle(yaw, t.deg);
                bool vis = Mathf.Abs(diff) <= 68f && Mathf.Abs(diff) > 10f;
                t.ve.style.display = vis ? DisplayStyle.Flex : DisplayStyle.None;
                if (vis)
                    t.ve.style.left = centerX + diff * pxPerDeg - 28f;
            }
            int curDeg = Mathf.RoundToInt(((yaw % 360f) + 360f) % 360f) % 360;
            if (lblCompassDeg != null && cachedCompassDeg != curDeg)
            {
                cachedCompassDeg = curDeg;
                lblCompassDeg.text = FormatDeg(curDeg);
            }
        }

        void UpdateCircularMinimap(BattlefieldGame game)
        {
            Vector3 pPos = GetPlayerWorldPos();
            float yaw = GetPlayerYawDeg();
            float d = minimapDiameter;
            float worldFull = worldHalfSpan * 2f;
            float imgSize = d * (worldFull / (minimapViewRadius * 2f));

            // 玩家在整图上的归一化坐标 (u: 左0右1, v: 上0下1 对应 Unity +Z 北在上)
            float u = (pPos.x + worldHalfSpan) / worldFull;
            float vTop = 1f - (pPos.z + worldHalfSpan) / worldFull;

            if (miniMapImage != null)
            {
                miniMapImage.style.left = d * 0.5f - u * imgSize;
                miniMapImage.style.top = d * 0.5f - vTop * imgSize;
            }
            if (miniCone != null) miniCone.style.rotate = new StyleRotate(new Rotate(Angle.Degrees(yaw)));
            if (miniPlayerArrow != null) miniPlayerArrow.style.rotate = new StyleRotate(new Rotate(Angle.Degrees(yaw)));

            int used = 0;
            float radiusPx = d * 0.5f - 10f;

            // 闯关模式铁门/钥匙目标金色信标点（超出小地图半径时自动吸附边缘指引方向）
            var stageMgr = StageCampaignManager.Instance;
            if (stageMgr && stageMgr.ActiveVault && stageMgr.ActiveVault.State != VaultState.KeyCollected && used < miniDots.Count)
            {
                Vector3 vPos = stageMgr.ActiveVault.State == VaultState.GateBreached
                    ? stageMgr.ActiveVault.KeyWorldPos
                    : stageMgr.ActiveVault.GateFrontWorld;
                float vdx = vPos.x - pPos.x;
                float vdz = vPos.z - pPos.z;
                Vector2 vOff = new Vector2(vdx / minimapViewRadius * (d * 0.5f), -vdz / minimapViewRadius * (d * 0.5f));
                if (vOff.magnitude > radiusPx) vOff = vOff.normalized * radiusPx;
                var vDot = miniDots[used++];
                vDot.style.display = DisplayStyle.Flex;
                vDot.style.width = 11f;
                vDot.style.height = 11f;
                vDot.style.backgroundColor = stageMgr.ActiveVault.State == VaultState.BombArmed
                    ? new Color(1f, 0.35f, 0.12f)
                    : new Color(1f, 0.84f, 0.15f);
                vDot.style.left = d * 0.5f + vOff.x - 5.5f;
                vDot.style.top = d * 0.5f + vOff.y - 5.5f;
            }

            if (game)
            {
                int n = game.CopyActorsSnapshot(actorScratch);
                for (int i = 0; i < n && used < miniDots.Count; i++)
                {
                    var a = actorScratch[i];
                    if ((a.flags & Bf.FlagDead) != 0) continue;
                    Color col;
                    if (a.kind == Bf.ActorAlly) col = new Color(0.26f, 0.94f, 0.46f);
                    else if (a.kind == Bf.ActorEnemy && (a.flags & Bf.FlagSeen) != 0) col = new Color(1f, 0.28f, 0.24f);
                    else continue;

                    float dx = a.x - pPos.x;
                    float dz = (-a.z) - pPos.z;
                    Vector2 off = new Vector2(dx / minimapViewRadius * radiusPx, -dz / minimapViewRadius * radiusPx);
                    if (off.magnitude > radiusPx) continue;

                    var dot = miniDots[used++];
                    dot.style.display = DisplayStyle.Flex;
                    dot.style.backgroundColor = col;
                    dot.style.left = d * 0.5f + off.x - 5f;
                    dot.style.top = d * 0.5f + off.y - 5f;
                }
            }
            for (int i = used; i < miniDots.Count; i++)
                miniDots[i].style.display = DisplayStyle.None;

            if (hasZoneStats)
            {
                float pxPerMeter = (d * 0.5f) / minimapViewRadius;
                PositionMapRing(miniZoneWhiteRing, d * 0.5f + (zoneStats.nextCenter.x - pPos.x) * pxPerMeter, d * 0.5f - (zoneStats.nextCenter.y - pPos.z) * pxPerMeter, zoneStats.nextRadius * pxPerMeter);
                PositionMapRing(miniZoneBlueRing, d * 0.5f + (zoneStats.currentCenter.x - pPos.x) * pxPerMeter, d * 0.5f - (zoneStats.currentCenter.y - pPos.z) * pxPerMeter, zoneStats.currentRadius * pxPerMeter);
                if (zoneBarFill != null) zoneBarFill.style.width = Length.Percent(Mathf.Clamp01(1f - zoneStats.phaseProgress) * 100f);
            }

            if (lblTimer != null)
            {
                int sec = 0;
                if (hasZoneStats) sec = Mathf.Max(0, Mathf.CeilToInt(zoneStats.timeRemaining));
                else if (game && game.CurrentFrame.assaultTime > 0.1f) sec = Mathf.Max(0, Mathf.CeilToInt(game.CurrentFrame.assaultTime));
                if (cachedTimerSec != sec)
                {
                    cachedTimerSec = sec;
                    lblTimer.text = sec == 0 ? "00:00" : $"{sec / 60:00}:{sec % 60:00}";
                }
            }
        }

        void UpdateFullMap(BattlefieldGame game)
        {
            Vector3 pPos = GetPlayerWorldPos();
            float yaw = GetPlayerYawDeg();
            float worldFull = worldHalfSpan * 2f;

            float pu = Mathf.Clamp01((pPos.x + worldHalfSpan) / worldFull);
            float pvTop = Mathf.Clamp01(1f - (pPos.z + worldHalfSpan) / worldFull);
            if (fullPlayerArrow != null)
            {
                fullPlayerArrow.style.left = pu * fullMapSize - 11f;
                fullPlayerArrow.style.top = pvTop * fullMapSize - 11f;
                fullPlayerArrow.style.rotate = new StyleRotate(new Rotate(Angle.Degrees(yaw)));
            }

            int used = 0;
            if (game)
            {
                int n = game.CopyActorsSnapshot(actorScratch);
                for (int i = 0; i < n && used < fullDots.Count; i++)
                {
                    var a = actorScratch[i];
                    if ((a.flags & Bf.FlagDead) != 0) continue;
                    Color col;
                    if (a.kind == Bf.ActorAlly) col = new Color(0.26f, 0.94f, 0.46f);
                    else if (a.kind == Bf.ActorEnemy && (a.flags & Bf.FlagSeen) != 0) col = new Color(1f, 0.28f, 0.24f);
                    else continue;

                    float au = Mathf.Clamp01((a.x + worldHalfSpan) / worldFull);
                    float avTop = Mathf.Clamp01(1f - ((-a.z) + worldHalfSpan) / worldFull);
                    var dot = fullDots[used++];
                    dot.style.display = DisplayStyle.Flex;
                    dot.style.backgroundColor = col;
                    dot.style.left = au * fullMapSize - 6f;
                    dot.style.top = avTop * fullMapSize - 6f;
                }
            }
            for (int i = used; i < fullDots.Count; i++)
                fullDots[i].style.display = DisplayStyle.None;

            if (hasZoneStats)
            {
                float pxPerMeter = fullMapSize / worldFull;
                float wx = (zoneStats.nextCenter.x + worldHalfSpan) / worldFull * fullMapSize;
                float wy = (1f - (zoneStats.nextCenter.y + worldHalfSpan) / worldFull) * fullMapSize;
                PositionMapRing(fullZoneWhiteRing, wx, wy, zoneStats.nextRadius * pxPerMeter);

                float bx = (zoneStats.currentCenter.x + worldHalfSpan) / worldFull * fullMapSize;
                float by = (1f - (zoneStats.currentCenter.y + worldHalfSpan) / worldFull) * fullMapSize;
                PositionMapRing(fullZoneBlueRing, bx, by, zoneStats.currentRadius * pxPerMeter);
            }
        }

        static void PositionMapRing(VisualElement ring, float cx, float cy, float radiusPx)
        {
            if (ring == null) return;
            if (radiusPx < 2f) { ring.style.display = DisplayStyle.None; return; }
            ring.style.display = DisplayStyle.Flex;
            float dia = radiusPx * 2f;
            ring.style.width = dia;
            ring.style.height = dia;
            ring.style.left = cx - radiusPx;
            ring.style.top = cy - radiusPx;
            SetRadius(ring, radiusPx);
        }

        void UpdateBottomBar(BattlefieldGame game)
        {
            float hpFrac = 1f;
            if (!cachedSelfHealth) cachedSelfHealth = GetComponent<HealthComponent>();
            var playerHc = cachedSelfHealth;
            if (playerHc && playerHc.MaxHealth > 0.1f)
                hpFrac = Mathf.Clamp01(playerHc.CurrentHealth / playerHc.MaxHealth);
            else if (game && game.CurrentFrame.maxHp > 0.1f)
                hpFrac = Mathf.Clamp01(game.CurrentFrame.hp / game.CurrentFrame.maxHp);
            if (hpFill != null && !Mathf.Approximately(cachedHpFrac, hpFrac))
            {
                cachedHpFrac = hpFrac;
                hpFill.style.width = Length.Percent(hpFrac * 100f);
                hpFill.style.backgroundColor = hpFrac > 0.35f ? new Color(0.96f, 0.97f, 0.98f, 0.96f) : new Color(0.96f, 0.26f, 0.22f, 0.98f);
            }

            float boost = 0f;
            if (boostTrack != null && !Mathf.Approximately(cachedBoost, boost))
            {
                cachedBoost = boost;
                boostTrack.style.visibility = boost > 0.5f ? Visibility.Visible : Visibility.Hidden;
                boostFill.style.width = Length.Percent(Mathf.Clamp(boost, 0f, 100f));
            }

            if (!weapons) return;
            for (int i = 0; i < slotUis.Length; i++)
            {
                var ui = slotUis[i];
                var data = weapons.GetSlotData(i);
                bool has = data != null;
                bool active = has && i == weapons.ActiveSlot;
                int state = !has ? 0 : active ? 2 : 1;
                if (ui.cachedState != state)
                {
                    ui.cachedState = state;
                    Color gold = new Color(0.98f, 0.80f, 0.22f, 0.95f);
                    ui.root.style.backgroundColor = active ? new Color(0f, 0f, 0f, 0.50f) : new Color(0f, 0f, 0f, has ? 0.26f : 0.14f);
                    SetBorder(ui.root, 1f, active ? gold : new Color(1f, 1f, 1f, has ? 0.18f : 0.10f));
                    ui.badge.style.backgroundColor = active ? gold : new Color(1f, 1f, 1f, 0.22f);
                    ui.numLbl.style.color = active ? new Color(0.10f, 0.10f, 0.10f) : Color.white;
                    ui.underline.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
                    ui.icon.style.display = has ? DisplayStyle.Flex : DisplayStyle.None;
                    ui.ammo.style.display = has ? DisplayStyle.Flex : DisplayStyle.None;
                    ui.icon.style.unityBackgroundImageTintColor = new Color(1f, 1f, 1f, active ? 1f : 0.62f);
                }
                if (!has) { ui.cachedWeapon = null; continue; }

                if (ui.cachedWeapon != data)
                {
                    ui.cachedWeapon = data;
                    ui.icon.style.backgroundImage = new StyleBackground(GetWeaponIcon(data.weaponClass));
                }

                bool reloading = active && weapons.IsReloading;
                int mag = weapons.GetSlotMag(i);
                int res = weapons.GetSlotReserve(i);
                if (ui.cachedMag != mag || ui.cachedReserve != res || ui.cachedReloading != reloading)
                {
                    ui.cachedMag = mag;
                    ui.cachedReserve = res;
                    ui.cachedReloading = reloading;
                    ui.ammo.text = reloading ? "换弹中" : $"{mag}/{res}";
                }
                ui.reloadBar.style.width = Length.Percent(reloading ? weapons.ReloadProgress * 100f : 0f);
            }
        }

        void UpdateCrosshair()
        {
            var fc = CombatFormController.Instance;
            bool inFppAds = fc
                ? (fc.IsAiming && (!perspective || perspective.IsEffectivelyFirstPerson))
                : (weapons && weapons.IsAiming && (!perspective || perspective.IsEffectivelyFirstPerson));
            float spread = fc ? (fc.IsAiming ? 0.3f : 1.4f) : (weapons ? weapons.CurrentSpreadAngle : 1.5f);
            float gap = Mathf.Clamp(8f + spread * 6f, 8f, 42f);

            var disp = inFppAds ? DisplayStyle.None : DisplayStyle.Flex;
            chTop.style.display = disp;
            chBottom.style.display = disp;
            chLeft.style.display = disp;
            chRight.style.display = disp;

            Color c = hitmarkerTimer > 0f ? new Color(1f, 0.26f, 0.22f, 0.96f) : new Color(1f, 1f, 1f, 0.92f);
            if (!inFppAds)
            {
                chTop.style.left = -1f; chTop.style.top = -gap - 11f;
                chBottom.style.left = -1f; chBottom.style.top = gap;
                chLeft.style.left = -gap - 11f; chLeft.style.top = -1f;
                chRight.style.left = gap; chRight.style.top = -1f;
                chTop.style.backgroundColor = chBottom.style.backgroundColor = chLeft.style.backgroundColor = chRight.style.backgroundColor = c;
                chDot.style.backgroundColor = c;
            }
            else
            {
                chDot.style.backgroundColor = hitmarkerTimer > 0f ? new Color(1f, 0.2f, 0.2f) : new Color(0.96f, 0.26f, 0.22f, 0.9f);
            }

            float hmAlpha = Mathf.Clamp01(hitmarkerTimer / 0.16f);
            for (int i = 0; i < 4; i++)
                hmBars[i].style.backgroundColor = new Color(1f, 0.24f, 0.20f, hmAlpha);
        }

        // ==================== 地图底图烘焙 ====================

        void BakeFullMapTexture()
        {
            fullMapTex = new Texture2D(FullMapRes, FullMapRes, TextureFormat.RGBA32, false);
            fullMapTex.wrapMode = TextureWrapMode.Clamp;
            fullMapTex.filterMode = FilterMode.Bilinear;
            fullMapPixels = new Color32[FullMapRes * FullMapRes];

            var terrain = Object.FindFirstObjectByType<Terrain>();
            float tBaseY = terrain ? terrain.transform.position.y : -5f;

            for (int py = 0; py < FullMapRes; py++)
            {
                float wz = Mathf.Lerp(-worldHalfSpan, worldHalfSpan, (py + 0.5f) / FullMapRes);
                for (int px = 0; px < FullMapRes; px++)
                {
                    float wx = Mathf.Lerp(-worldHalfSpan, worldHalfSpan, (px + 0.5f) / FullMapRes);
                    float y = terrain ? tBaseY + terrain.SampleHeight(new Vector3(wx, 0f, wz)) : 1.5f;
                    Color c;
                    if (y < 0.0f) c = new Color(0.11f, 0.30f, 0.42f);
                    else if (y < 0.85f) c = new Color(0.70f, 0.63f, 0.48f);
                    else if (y < 5.5f) c = new Color(0.36f, 0.41f, 0.28f);
                    else if (y < 8.6f) c = new Color(0.42f, 0.42f, 0.33f);
                    else c = new Color(0.48f, 0.46f, 0.40f);
                    fullMapPixels[py * FullMapRes + px] = c;
                }
            }

            var townRoot = GameObject.Find("TownMap");
            if (townRoot)
            {
                foreach (var r in townRoot.GetComponentsInChildren<Renderer>(true))
                {
                    string n = r.gameObject.name;
                    if (n == "Ocean" || n == "IslandTerrain" || n.StartsWith("Foundation") || n == "Crown" || n == "Clump") continue;
                    Color col;
                    if (n.StartsWith("R_") || n == "Road") col = new Color(0.24f, 0.26f, 0.28f);
                    else if (n == "Slab" || n == "Wall" || n == "Tower")
                    {
                        var mat = r.sharedMaterial;
                        col = mat && mat.HasProperty("_Color") ? Color.Lerp(mat.color, Color.white, 0.15f) : new Color(0.75f, 0.45f, 0.30f);
                    }
                    else if (n == "YardWall") col = new Color(0.30f, 0.30f, 0.28f);
                    else continue;

                    Bounds b = r.bounds;
                    StampBounds(b.min.x, b.max.x, b.min.z, b.max.z, col);
                }
            }

            fullMapTex.SetPixels32(fullMapPixels);
            fullMapTex.Apply(false);
        }

        void StampBounds(float minX, float maxX, float minZ, float maxZ, Color32 col)
        {
            int x0 = Mathf.Clamp(Mathf.FloorToInt((minX + worldHalfSpan) / (worldHalfSpan * 2f) * FullMapRes), 0, FullMapRes - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt((maxX + worldHalfSpan) / (worldHalfSpan * 2f) * FullMapRes), 0, FullMapRes - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt((minZ + worldHalfSpan) / (worldHalfSpan * 2f) * FullMapRes), 0, FullMapRes - 1);
            int y1 = Mathf.Clamp(Mathf.CeilToInt((maxZ + worldHalfSpan) / (worldHalfSpan * 2f) * FullMapRes), 0, FullMapRes - 1);
            for (int y = y0; y <= y1; y++)
            {
                int row = y * FullMapRes;
                for (int x = x0; x <= x1; x++)
                    fullMapPixels[row + x] = col;
            }
        }

        // ==================== UI Toolkit 辅助 & 高清图标纹理 ====================

        VisualElement MakeEl(string name, VisualElement parent)
        {
            var ve = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            parent.Add(ve);
            return ve;
        }

        VisualElement MakeCard(string name, VisualElement parent, float w, float h, Color bg, float radius)
        {
            var ve = MakeEl(name, parent);
            ve.style.width = w;
            ve.style.height = h;
            ve.style.backgroundColor = bg;
            SetRadius(ve, radius);
            return ve;
        }

        VisualElement MakeCrossBar(string name, VisualElement parent, float w, float h)
        {
            var ve = MakeEl(name, parent);
            ve.style.position = Position.Absolute;
            ve.style.width = w;
            ve.style.height = h;
            ve.style.backgroundColor = Color.white;
            return ve;
        }

        Label MakeLabel(string text, VisualElement parent, int fontSize, Color color, bool bold)
        {
            var lbl = new Label(text) { pickingMode = PickingMode.Ignore };
            if (uiSdfFont) lbl.style.unityFontDefinition = FontDefinition.FromSDFFont(uiSdfFont);
            else if (uiFont) lbl.style.unityFont = uiFont;
            lbl.style.fontSize = fontSize;
            lbl.style.color = color;
            lbl.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            lbl.style.paddingLeft = 0; lbl.style.paddingRight = 0;
            lbl.style.paddingTop = 0; lbl.style.paddingBottom = 0;
            lbl.style.marginLeft = 0; lbl.style.marginRight = 0;
            lbl.style.marginTop = 0; lbl.style.marginBottom = 0;
            lbl.style.textShadow = new TextShadow { offset = new Vector2(1f, 1f), blurRadius = 0f, color = new Color(0f, 0f, 0f, 0.85f) };
            parent.Add(lbl);
            return lbl;
        }

        static void SetRadius(VisualElement ve, float r)
        {
            ve.style.borderTopLeftRadius = r;
            ve.style.borderTopRightRadius = r;
            ve.style.borderBottomLeftRadius = r;
            ve.style.borderBottomRightRadius = r;
        }

        static void SetBorder(VisualElement ve, float w, Color c)
        {
            ve.style.borderLeftWidth = w;
            ve.style.borderRightWidth = w;
            ve.style.borderTopWidth = w;
            ve.style.borderBottomWidth = w;
            ve.style.borderLeftColor = c;
            ve.style.borderRightColor = c;
            ve.style.borderTopColor = c;
            ve.style.borderBottomColor = c;
        }

        static Texture2D MakeConeTex(int res, float halfAngleDeg)
        {
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            float c = (res - 1) * 0.5f;
            float maxR = c - 2f;
            float cosLim = Mathf.Cos(halfAngleDeg * Mathf.Deg2Rad);
            var px = new Color32[res * res];
            for (int y = 0; y < res; y++)
            for (int x = 0; x < res; x++)
            {
                float dx = x - c, dy = y - c;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d < 4f || d > maxR) { px[y * res + x] = new Color32(0, 0, 0, 0); continue; }
                float dot = dy / d;
                float angFade = Mathf.Clamp01((dot - cosLim) / 0.06f);
                float radFade = Mathf.Clamp01(1f - d / maxR);
                px[y * res + x] = new Color32(255, 255, 255, (byte)(angFade * radFade * 255f));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        static Texture2D MakeArrowTex(int res)
        {
            var tex = new Texture2D(res, res, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            var px = new Color32[res * res];
            for (int y = 0; y < res; y++)
            {
                float ny = (float)y / (res - 1);
                for (int x = 0; x < res; x++)
                {
                    float nx = Mathf.Abs((float)x / (res - 1) - 0.5f) * 2f;
                    float edge = (1f - ny) * 0.85f;
                    float notch = ny < 0.24f ? (0.24f - ny) * 2.2f : 0f;
                    bool inside = ny > 0.08f && ny < 0.94f && nx <= edge && nx >= notch;
                    px[y * res + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        Vector3 GetPlayerWorldPos()
        {
            if (perspective) return perspective.transform.position;
            return transform.position;
        }

        float GetPlayerYawDeg()
        {
            if (perspective && perspective.ActiveCamera)
                return perspective.ActiveCamera.transform.eulerAngles.y;
            return transform.eulerAngles.y;
        }

        static string CompassLabel(int deg)
        {
            switch (deg)
            {
                case 0: return "北";
                case 45: return "东北";
                case 90: return "东";
                case 135: return "东南";
                case 180: return "南";
                case 225: return "西南";
                case 270: return "西";
                case 315: return "西北";
                default: return deg.ToString();
            }
        }
    }
}
