using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using Battlefield3D.Combat;
using Battlefield3D.Core;
using Battlefield3D.UI;

namespace Battlefield3D.Menu
{
    /// <summary>
    /// 战前主地图闯关大厅（UI Toolkit，ScaleWithScreenSize 1280×720 双端自适应）：
    /// - 全屏交互式战术主地图：以清晰分界线划分为 5 大关卡区域（第 1~5 关）
    /// - 点击任意已解锁区域立即高亮，点右下角「开始行动」进入干员选择场景，确认后直进该关
    /// - 已解锁的关卡进度持久化保存，后续关卡失败无需重打前面关卡
    /// - 移除旧地图小卡片与视角切换按钮，默认第一人称进入战斗（局内按 V 切换）
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        static readonly Color GlassDark = new Color(0.055f, 0.075f, 0.105f, 0.84f);
        static readonly Color GlassSolid = new Color(0.050f, 0.070f, 0.100f, 0.96f);
        static readonly Color GlassBorder = new Color(1f, 1f, 1f, 0.22f);
        static readonly Color MintAccent = new Color(0.098f, 0.961f, 0.573f, 1f);
        static readonly Color GoldAccent = new Color(0.980f, 0.800f, 0.220f, 1f);
        static readonly Color CyanAccent = new Color(0.220f, 0.860f, 1.000f, 1f);
        static readonly Color TextMuted = new Color(0.70f, 0.76f, 0.82f, 1f);

        static readonly Color OceanDeepBg = new Color(22f / 255f, 62f / 255f, 86f / 255f, 1f);

        struct StageSectorInfo
        {
            public int stage;
            public string title;
            public string subtitle;
            public Vector2 badgeAnchor; // 归一化坐标 (u, v) ∈ [0,1]×[0,1]（对应 2400×1500 全海岛主图）
        }

        // 全屏可滑动世界海图尺寸（2400×1500，外围预留海域供后续版本延展新岛屿/章节）
        const float WorldBaseW = 2400f;
        const float WorldBaseH = 1500f;
        const float MinZoom = 0.52f;
        const float MaxZoom = 1.85f;
        const float DefaultZoom = 0.72f;

        // 城镇核心在 2400×1500 海岛图中的精确映射区间：tx=560, ty=375.5, tw=1280, th=764
        static Vector2 TownToWorld(float tu, float tv)
        {
            return new Vector2(
                (560f + tu * 1280f) / WorldBaseW,
                (375.5f + tv * 764f) / WorldBaseH);
        }

        // 与 TownMainMap.png 一致的有机海岛轮廓（scale=1.14 构成包含领海在内的封闭海域图形）
        static Vector2 SampleMaritimeBoundary(float thetaRad, float scale = 1.14f)
        {
            float rx = 910f * scale;
            float ry = 565f * scale;
            float mod = 1f
                + 0.055f * Mathf.Cos(2f * thetaRad - 0.3f)
                + 0.048f * Mathf.Sin(3f * thetaRad + 0.7f)
                + 0.032f * Mathf.Cos(5f * thetaRad - 1.1f)
                + 0.020f * Mathf.Sin(7f * thetaRad + 0.4f)
                - 0.015f * Mathf.Cos(9f * thetaRad);
            float wx = 1200f + Mathf.Cos(thetaRad) * rx * mod;
            float wy = 757.5f + Mathf.Sin(thetaRad) * ry * mod;
            return new Vector2(wx / WorldBaseW, wy / WorldBaseH);
        }

        static Vector2[] SampleMaritimeArc(float degStart, float degEnd, int steps, float scale = 1.14f)
        {
            var pts = new Vector2[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float deg = Mathf.Lerp(degStart, degEnd, i / (float)steps);
                pts[i] = SampleMaritimeBoundary(deg * Mathf.Deg2Rad, scale);
            }
            return pts;
        }

        static readonly StageSectorInfo[] Sectors =
        {
            new StageSectorInfo { stage = 1, title = "第 1 关", subtitle = "南侧院落",     badgeAnchor = new Vector2(0.46f, 0.75f) },
            new StageSectorInfo { stage = 2, title = "第 2 关", subtitle = "西侧民宅",     badgeAnchor = new Vector2(0.28f, 0.50f) },
            new StageSectorInfo { stage = 3, title = "第 3 关", subtitle = "中心街区",     badgeAnchor = new Vector2(0.505f, 0.515f) },
            new StageSectorInfo { stage = 4, title = "第 4 关", subtitle = "东侧仓库",     badgeAnchor = new Vector2(0.72f, 0.485f) },
            new StageSectorInfo { stage = 5, title = "第 5 关", subtitle = "北侧教堂高地", badgeAnchor = new Vector2(0.495f, 0.285f) }
        };

        // 预计算：1 个包含海域的封闭外边界 + 4 条内部国界曲线 + 5 个无缝拼接的曲线战区多边形（零 GC）
        static readonly Vector2[][] StagePolygons;
        static readonly Vector2[][] InteriorFrontiers;
        static readonly Vector2[] OuterMaritimeBorder;

        static MainMenuController()
        {
            const float DegSE = 22f;
            const float DegSW = 156f;
            const float DegNW = 232f;
            const float DegNE = 316f;

            Vector2 pSE = SampleMaritimeBoundary(DegSE * Mathf.Deg2Rad);
            Vector2 pSW = SampleMaritimeBoundary(DegSW * Mathf.Deg2Rad);
            Vector2 pNW = SampleMaritimeBoundary(DegNW * Mathf.Deg2Rad);
            Vector2 pNE = SampleMaritimeBoundary(DegNE * Mathf.Deg2Rad);

            var hwWest = SampleCatmullRom(new[]
            {
                pSW,
                TownToWorld(-0.08f, 0.855f),
                TownToWorld(0.05f, 0.800f),
                TownToWorld(0.18f, 0.742f),
                TownToWorld(0.312f, 0.698f)
            }, 8);
            var hwMid = SampleCatmullRom(new[]
            {
                TownToWorld(0.312f, 0.698f),
                TownToWorld(0.420f, 0.695f),
                TownToWorld(0.515f, 0.696f),
                TownToWorld(0.620f, 0.695f),
                TownToWorld(0.722f, 0.696f)
            }, 6);
            var hwEast = SampleCatmullRom(new[]
            {
                TownToWorld(0.722f, 0.696f),
                TownToWorld(0.840f, 0.696f),
                TownToWorld(0.980f, 0.702f),
                TownToWorld(1.120f, 0.715f),
                pSE
            }, 8);

            var nwRoad = SampleCatmullRom(new[]
            {
                pNW,
                TownToWorld(0.120f, -0.10f),
                TownToWorld(0.185f, 0.085f),
                TownToWorld(0.242f, 0.225f),
                TownToWorld(0.312f, 0.358f)
            }, 8);
            var nRing = SampleCatmullRom(new[]
            {
                TownToWorld(0.312f, 0.358f),
                TownToWorld(0.375f, 0.372f),
                TownToWorld(0.455f, 0.372f),
                TownToWorld(0.530f, 0.364f),
                TownToWorld(0.595f, 0.322f),
                TownToWorld(0.665f, 0.242f)
            }, 8);
            var neRoad = SampleCatmullRom(new[]
            {
                TownToWorld(0.665f, 0.242f),
                TownToWorld(0.735f, 0.172f),
                TownToWorld(0.830f, 0.112f),
                TownToWorld(0.955f, 0.010f),
                pNE
            }, 8);

            var wcBorder = SampleCatmullRom(new[]
            {
                TownToWorld(0.312f, 0.358f),
                TownToWorld(0.316f, 0.440f),
                TownToWorld(0.313f, 0.525f),
                TownToWorld(0.316f, 0.615f),
                TownToWorld(0.312f, 0.698f)
            }, 6);
            var ceBorder = SampleCatmullRom(new[]
            {
                TownToWorld(0.665f, 0.242f),
                TownToWorld(0.700f, 0.305f),
                TownToWorld(0.720f, 0.390f),
                TownToWorld(0.722f, 0.490f),
                TownToWorld(0.722f, 0.595f),
                TownToWorld(0.722f, 0.696f)
            }, 6);

            var arcSouth = SampleMaritimeArc(DegSE, DegSW, 32);
            var arcWest = SampleMaritimeArc(DegSW, DegNW, 24);
            var arcNorth = SampleMaritimeArc(DegNW, DegNE, 28);
            var arcEast = SampleMaritimeArc(DegNE, 360f + DegSE, 24);

            OuterMaritimeBorder = ConcatChains(false, arcSouth, arcWest, arcNorth, arcEast);
            StagePolygons = new[]
            {
                ConcatChains(false, hwWest, hwMid, hwEast, arcSouth),
                ConcatChains(false, arcWest, nwRoad, wcBorder, ReverseChain(hwWest)),
                ConcatChains(false, nRing, ceBorder, ReverseChain(hwMid), ReverseChain(wcBorder)),
                ConcatChains(false, neRoad, arcEast, ReverseChain(hwEast), ReverseChain(ceBorder)),
                ConcatChains(false, arcNorth, ReverseChain(neRoad), ReverseChain(nRing), ReverseChain(nwRoad))
            };
            InteriorFrontiers = new[]
            {
                ConcatChains(false, hwWest, hwMid, hwEast),
                ConcatChains(false, nwRoad, nRing, neRoad),
                wcBorder,
                ceBorder
            };
        }

        static Vector2[] SampleCatmullRom(Vector2[] pts, int segs)
        {
            if (pts == null || pts.Length < 2) return pts;
            var res = new List<Vector2>((pts.Length - 1) * segs + 1);
            int n = pts.Length;
            for (int i = 0; i < n - 1; i++)
            {
                Vector2 p0 = pts[Mathf.Max(0, i - 1)];
                Vector2 p1 = pts[i];
                Vector2 p2 = pts[i + 1];
                Vector2 p3 = pts[Mathf.Min(n - 1, i + 2)];
                for (int s = 0; s < segs; s++)
                {
                    float t = s / (float)segs;
                    float t2 = t * t;
                    float t3 = t2 * t;
                    Vector2 p = 0.5f * (
                        (2f * p1) +
                        (-p0 + p2) * t +
                        (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
                        (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
                    res.Add(p);
                }
            }
            res.Add(pts[n - 1]);
            return res.ToArray();
        }

        static Vector2[] ReverseChain(Vector2[] chain)
        {
            var r = new Vector2[chain.Length];
            for (int i = 0; i < chain.Length; i++)
                r[i] = chain[chain.Length - 1 - i];
            return r;
        }

        static Vector2[] ConcatChains(bool keepDuplicates, params Vector2[][] chains)
        {
            var list = new List<Vector2>(96);
            foreach (var c in chains)
            {
                for (int i = 0; i < c.Length; i++)
                {
                    if (!keepDuplicates && list.Count > 0 && (list[list.Count - 1] - c[i]).sqrMagnitude < 1e-6f)
                        continue;
                    list.Add(c[i]);
                }
            }
            return list.ToArray();
        }

        // 保留既有场景序列化字段（零丢失引用）
        [Header("3D 展示台引用（保留序列化兼容）")]
        [SerializeField] Transform stagePivot;
        [SerializeField] GameObject[] squadShowcaseModels = new GameObject[4];
        [SerializeField] Transform leaderWeaponMount;
        [SerializeField] float dragRotateSpeed = 0.35f;

        [Header("战前配置（保留序列化兼容）")]
        [SerializeField] WeaponData[] availableWeapons;
        [SerializeField] string battleSceneName = "TownMap_Whitebox";

        GameSettingsManager settings;
        UiDocumentHandle ui;
        Texture2D mapBgTex;

        // 全屏可滑动世界海图 + 5 关曲线战区与浮动标牌 UI 引用
        VisualElement mapWrap;
        VisualElement mapCanvas;
        readonly VisualElement[] sectorCards = new VisualElement[5];
        readonly Label[] sectorStateLbls = new Label[5];
        int selectedStage = 1;
        int hoveredStage = -1;

        // 滑动与缩放状态（支持 PC 拖拽/滚轮 & 手机单指滑动/双指缩放）
        float mapZoom = DefaultZoom;
        Vector2 mapPanOffset;
        bool mapInitializedView;
        bool pointerDownOnMap;
        bool pointerDraggingMap;
        int activePointerId = -1;
        Vector2 pointerDownPos;
        Vector2 pointerLastPos;
        float lastPinchDist;

        TextField playerNameField;
        Label lblDeployBtn;
        Label lblMapToast;
        float toastTimer;

        // 设置弹窗
        VisualElement settingsOverlay;
        Label lblSensVal;
        Label lblVolVal;
        VisualElement[] qualityBtns;

        void Awake()
        {
            Time.timeScale = 1f;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;

            settings = GameSettingsManager.EnsureInstance();
            if (availableWeapons != null && availableWeapons.Length > 0)
                settings.SetAvailableWeapons(availableWeapons);
            selectedStage = Mathf.Clamp(settings.SelectedStage, 1, settings.MaxUnlockedStage);
        }

        void Start()
        {
            // 主地图作为大厅主体，隐藏旧 3D 展示台角色避免穿插
            if (stagePivot) stagePivot.gameObject.SetActive(false);
            mapBgTex = Resources.Load<Texture2D>("Textures/TownMainMap");
            BuildLobbyUi();
            RefreshSectorStates();
        }

        void OnDestroy()
        {
            ui?.Dispose();
            ui = null;
        }

        void Update()
        {
            if (toastTimer > 0f)
            {
                toastTimer -= Time.deltaTime;
                if (toastTimer <= 0f && lblMapToast != null)
                    lblMapToast.style.display = DisplayStyle.None;
            }

            // 手机端双指捏合缩放支持（无弹窗遮挡时）
            bool overlayOpen = settingsOverlay != null && settingsOverlay.style.display == DisplayStyle.Flex;
            if (!overlayOpen && Input.touchCount == 2)
            {
                Touch t0 = Input.GetTouch(0);
                Touch t1 = Input.GetTouch(1);
                float dist = Vector2.Distance(t0.position, t1.position);
                if (lastPinchDist > 1f && Mathf.Abs(dist - lastPinchDist) > 1.5f)
                {
                    float factor = dist / lastPinchDist;
                    ApplyZoom(mapZoom * factor);
                }
                lastPinchDist = dist;
            }
            else
            {
                lastPinchDist = 0f;
            }
        }

        void BuildLobbyUi()
        {
            ui = new UiDocumentHandle("LobbyHUD_UIDocument", 50, 48, alwaysScaleWithScreen: true);
            var root = ui.Root;
            root.pickingMode = PickingMode.Position;
            root.style.backgroundColor = new Color(0.04f, 0.08f, 0.12f, 1f);

            BuildMainMapStageBoard(root);
            BuildTopBar(root);
            BuildBottomControls(root);
            BuildSettingsOverlay(root);
        }

        void BuildTopBar(VisualElement root)
        {
            var nav = new VisualElement();
            nav.style.position = Position.Absolute;
            nav.style.left = 0; nav.style.right = 0; nav.style.top = 0;
            nav.style.height = 56;
            nav.style.backgroundColor = GlassDark;
            nav.style.borderBottomWidth = 1;
            nav.style.borderBottomColor = GlassBorder;
            nav.style.flexDirection = FlexDirection.Row;
            nav.style.alignItems = Align.Center;
            nav.style.justifyContent = Justify.SpaceBetween;
            nav.style.paddingLeft = 24; nav.style.paddingRight = 24;
            root.Add(nav);

            var left = new VisualElement();
            left.style.flexDirection = FlexDirection.Row;
            left.style.alignItems = Align.Center;
            nav.Add(left);

            var bar = new VisualElement();
            bar.style.width = 4; bar.style.height = 22;
            bar.style.backgroundColor = MintAccent;
            bar.style.marginRight = 10;
            left.Add(bar);
            left.Add(UiKit.Label("BATTLEFIELD · 战术行动主地图", 18, Color.white, ui.SdfFont, true));

            var hint = UiKit.Label("拖动滑动海图 · 滚轮缩放 · 点击海岛战区选择关卡", 13, TextMuted, ui.SdfFont, false);
            hint.style.marginLeft = 18;
            left.Add(hint);

            var right = new VisualElement();
            right.style.flexDirection = FlexDirection.Row;
            right.style.alignItems = Align.Center;
            nav.Add(right);

            var btnSettings = MakeBtn("设置", () => OpenSettings(true), 78, 34, GlassDark, Color.white, 14, false, out _);
            UiKit.SetBorder(btnSettings, 1, GlassBorder);
            btnSettings.style.marginRight = 10;
            right.Add(btnSettings);

            var btnQuit = MakeBtn("退出", QuitGame, 78, 34, GlassDark, new Color(0.95f, 0.44f, 0.40f), 14, false, out _);
            UiKit.SetBorder(btnQuit, 1, GlassBorder);
            right.Add(btnQuit);
        }

        void BuildMainMapStageBoard(VisualElement root)
        {
            // 全屏可滑动世界海图视口（铺满整屏，深海色与海图四周无缝衔接，供后续版本向外延展新岛屿）
            mapWrap = new VisualElement();
            UiKit.FillParent(mapWrap);
            mapWrap.style.backgroundColor = OceanDeepBg;
            mapWrap.style.overflow = Overflow.Hidden;
            root.Add(mapWrap);

            // 可自由平移/缩放的超大世界海图画布（2400×1500 底图 + Painter2D 含海封闭五区国界 + 浮动战区标牌）
            mapCanvas = new VisualElement();
            mapCanvas.style.position = Position.Absolute;
            mapCanvas.style.left = 0;
            mapCanvas.style.top = 0;
            mapCanvas.style.width = WorldBaseW * mapZoom;
            mapCanvas.style.height = WorldBaseH * mapZoom;
            mapCanvas.style.backgroundImage = new StyleBackground(mapBgTex);
            mapCanvas.style.overflow = Overflow.Visible;
            mapCanvas.generateVisualContent += OnGenerateMapVisualContent;
            mapWrap.Add(mapCanvas);

            // 视口尺寸就绪时自动将海岛居中，尺寸变化时保持合理平移边界
            mapWrap.RegisterCallback<GeometryChangedEvent>(_ =>
            {
                if (!mapInitializedView)
                    CenterMapOnIsland(DefaultZoom);
                else
                    ApplyMapTransform();
            });

            // 全屏拖拽滑动（PC 鼠标拖拽 + 手机触屏滑动，自动区分拖拽与点击）
            mapWrap.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0) return;
                pointerDownOnMap = true;
                pointerDraggingMap = false;
                activePointerId = evt.pointerId;
                pointerDownPos = evt.position;
                pointerLastPos = evt.position;
                mapWrap.CapturePointer(evt.pointerId);
            });

            mapWrap.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (pointerDownOnMap && evt.pointerId == activePointerId)
                {
                    Vector2 cur = evt.position;
                    Vector2 step = cur - pointerLastPos;
                    pointerLastPos = cur;
                    if (!pointerDraggingMap && Vector2.Distance(cur, pointerDownPos) > 8f)
                        pointerDraggingMap = true;
                    if (pointerDraggingMap)
                    {
                        mapPanOffset += step;
                        ApplyMapTransform();
                    }
                    return;
                }

                // 未拖拽时更新鼠标悬停高亮战区
                Vector2 localOnCanvas = mapCanvas.WorldToLocal(evt.position);
                int hit = HitTestStage(localOnCanvas);
                if (hit != hoveredStage)
                {
                    hoveredStage = hit;
                    mapCanvas.MarkDirtyRepaint();
                }
            });

            mapWrap.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (!pointerDownOnMap || evt.pointerId != activePointerId) return;
                bool wasDrag = pointerDraggingMap;
                pointerDownOnMap = false;
                pointerDraggingMap = false;
                activePointerId = -1;
                if (mapWrap.HasPointerCapture(evt.pointerId))
                    mapWrap.ReleasePointer(evt.pointerId);

                if (!wasDrag)
                {
                    Vector2 localOnCanvas = mapCanvas.WorldToLocal(evt.position);
                    int hit = HitTestStage(localOnCanvas);
                    if (hit > 0) OnSectorClicked(hit);
                }
            });

            mapWrap.RegisterCallback<PointerCaptureOutEvent>(_ =>
            {
                pointerDownOnMap = false;
                pointerDraggingMap = false;
                activePointerId = -1;
            });

            mapWrap.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (!pointerDownOnMap && hoveredStage != -1)
                {
                    hoveredStage = -1;
                    mapCanvas.MarkDirtyRepaint();
                }
            });

            // PC 滚轮以鼠标为中心缩放海图
            mapWrap.RegisterCallback<WheelEvent>(evt =>
            {
                float factor = evt.delta.y < 0f ? 1.12f : 0.89f;
                ApplyZoomAroundScreenPos(mapZoom * factor, evt.mousePosition);
                evt.StopPropagation();
            });

            // 5 个精致紧凑的战区浮动标牌（位于海岛 5 大区块重心，随地图一起滑动缩放）
            for (int i = 0; i < Sectors.Length; i++)
            {
                var info = Sectors[i];
                int stageNum = info.stage;

                var anchor = new VisualElement { pickingMode = PickingMode.Ignore };
                anchor.style.position = Position.Absolute;
                anchor.style.left = Length.Percent(info.badgeAnchor.x * 100f);
                anchor.style.top = Length.Percent(info.badgeAnchor.y * 100f);
                anchor.style.width = 210;
                anchor.style.marginLeft = -105;
                anchor.style.height = 58;
                anchor.style.marginTop = -29;
                anchor.style.alignItems = Align.Center;
                anchor.style.justifyContent = Justify.Center;
                anchor.style.overflow = Overflow.Visible;

                var card = new VisualElement { pickingMode = PickingMode.Ignore };
                card.style.paddingLeft = 12; card.style.paddingRight = 12;
                card.style.paddingTop = 5; card.style.paddingBottom = 5;
                card.style.backgroundColor = new Color(0.04f, 0.06f, 0.09f, 0.84f);
                UiKit.SetBorder(card, 1.5f, new Color(1f, 1f, 1f, 0.28f));
                UiKit.SetRadius(card, 8);
                card.style.alignItems = Align.Center;
                anchor.Add(card);

                card.Add(UiKit.Label($"{info.title} · {info.subtitle}", 14, Color.white, ui.SdfFont, true));

                var stateLbl = UiKit.Label("", 11, MintAccent, ui.SdfFont, true);
                stateLbl.style.marginTop = 2;
                card.Add(stateLbl);

                sectorCards[i] = card;
                sectorStateLbls[i] = stateLbl;
                mapCanvas.Add(anchor);
            }

            // 右侧轻巧缩放与回中工具栏（PC 与手机均可一键缩放/居中海岛）
            var zoomTools = new VisualElement();
            zoomTools.style.position = Position.Absolute;
            zoomTools.style.right = 20;
            zoomTools.style.top = Length.Percent(50);
            zoomTools.style.marginTop = -64;
            zoomTools.style.flexDirection = FlexDirection.Column;
            root.Add(zoomTools);

            var btnZoomIn = MakeBtn("+", () => ApplyZoom(mapZoom * 1.2f), 38, 38, GlassDark, Color.white, 20, true, out _);
            UiKit.SetBorder(btnZoomIn, 1, GlassBorder);
            btnZoomIn.style.marginBottom = 8;
            zoomTools.Add(btnZoomIn);

            var btnZoomOut = MakeBtn("-", () => ApplyZoom(mapZoom * 0.82f), 38, 38, GlassDark, Color.white, 20, true, out _);
            UiKit.SetBorder(btnZoomOut, 1, GlassBorder);
            btnZoomOut.style.marginBottom = 8;
            zoomTools.Add(btnZoomOut);

            var btnCenter = MakeBtn("回中", () => CenterMapOnIsland(DefaultZoom), 38, 34, GlassDark, MintAccent, 11, true, out _);
            UiKit.SetBorder(btnCenter, 1, GlassBorder);
            zoomTools.Add(btnCenter);

            // 地图上方轻提示条（点未解锁关卡时提示）
            lblMapToast = UiKit.Label("", 14, GoldAccent, ui.SdfFont, true);
            lblMapToast.style.position = Position.Absolute;
            lblMapToast.style.left = Length.Percent(50);
            lblMapToast.style.marginLeft = -180;
            lblMapToast.style.top = 72;
            lblMapToast.style.width = 360;
            lblMapToast.style.paddingTop = 7; lblMapToast.style.paddingBottom = 7;
            lblMapToast.style.backgroundColor = new Color(0.05f, 0.07f, 0.10f, 0.90f);
            UiKit.SetBorder(lblMapToast, 1.5f, GoldAccent);
            UiKit.SetRadius(lblMapToast, 6);
            lblMapToast.style.unityTextAlign = TextAnchor.MiddleCenter;
            lblMapToast.style.display = DisplayStyle.None;
            root.Add(lblMapToast);
        }

        void CenterMapOnIsland(float zoom)
        {
            if (mapWrap == null || mapCanvas == null) return;
            Rect vr = mapWrap.contentRect;
            if (vr.width <= 1f || vr.height <= 1f) return;

            mapInitializedView = true;
            mapZoom = Mathf.Clamp(zoom, MinZoom, MaxZoom);
            float cw = WorldBaseW * mapZoom;
            float ch = WorldBaseH * mapZoom;
            mapPanOffset = new Vector2((vr.width - cw) * 0.5f, (vr.height - ch) * 0.5f);
            ApplyMapTransform();
        }

        void ApplyZoom(float newZoom)
        {
            if (mapWrap == null) return;
            Rect vr = mapWrap.contentRect;
            Vector2 center = new Vector2(vr.width * 0.5f, vr.height * 0.5f);
            ApplyZoomAroundScreenPos(newZoom, center);
        }

        void ApplyZoomAroundScreenPos(float newZoom, Vector2 screenPos)
        {
            if (mapWrap == null || mapCanvas == null) return;
            float clamped = Mathf.Clamp(newZoom, MinZoom, MaxZoom);
            if (Mathf.Abs(clamped - mapZoom) < 0.001f) return;

            float ratio = clamped / mapZoom;
            mapPanOffset = screenPos - (screenPos - mapPanOffset) * ratio;
            mapZoom = clamped;
            ApplyMapTransform();
        }

        void ApplyMapTransform()
        {
            if (mapWrap == null || mapCanvas == null) return;
            Rect vr = mapWrap.contentRect;
            if (vr.width <= 1f || vr.height <= 1f) return;

            float cw = WorldBaseW * mapZoom;
            float ch = WorldBaseH * mapZoom;

            // 允许向四周延展一定海域余量，同时防止把海岛完全拖出屏幕丢失
            float marginX = Mathf.Max(220f, vr.width * 0.35f);
            float marginY = Mathf.Max(160f, vr.height * 0.35f);
            float minX = vr.width - cw - marginX;
            float maxX = marginX;
            float minY = vr.height - ch - marginY;
            float maxY = marginY;

            mapPanOffset.x = Mathf.Clamp(mapPanOffset.x, minX, maxX);
            mapPanOffset.y = Mathf.Clamp(mapPanOffset.y, minY, maxY);

            mapCanvas.style.width = cw;
            mapCanvas.style.height = ch;
            mapCanvas.style.left = mapPanOffset.x;
            mapCanvas.style.top = mapPanOffset.y;
            mapCanvas.MarkDirtyRepaint();
        }

        int HitTestStage(Vector2 localPos)
        {
            if (mapCanvas == null) return -1;
            Rect r = mapCanvas.contentRect;
            if (r.width <= 1f || r.height <= 1f) return -1;

            Vector2 uv = new Vector2(localPos.x / r.width, localPos.y / r.height);
            if (uv.x < 0f || uv.x > 1f || uv.y < 0f || uv.y > 1f) return -1;

            for (int i = 0; i < StagePolygons.Length; i++)
            {
                if (PointInPolygon(uv, StagePolygons[i]))
                    return Sectors[i].stage;
            }
            return -1;
        }

        static bool PointInPolygon(Vector2 p, Vector2[] poly)
        {
            bool inside = false;
            int n = poly.Length;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                Vector2 pi = poly[i];
                Vector2 pj = poly[j];
                bool intersect = ((pi.y > p.y) != (pj.y > p.y)) &&
                                 (p.x < (pj.x - pi.x) * (p.y - pi.y) / ((pj.y - pi.y) + 1e-7f) + pi.x);
                if (intersect) inside = !inside;
            }
            return inside;
        }

        /// <summary>
        /// 使用 Unity 6 Painter2D 绘制战区曲面染色 + 国界线风格点划线边界（零 GC 矢量抗锯齿）。
        /// </summary>
        void OnGenerateMapVisualContent(MeshGenerationContext mgc)
        {
            if (mapCanvas == null) return;
            Rect r = mapCanvas.contentRect;
            if (r.width <= 1f || r.height <= 1f) return;

            var painter = mgc.painter2D;
            float w = r.width;
            float h = r.height;
            int maxUnlocked = settings != null ? settings.MaxUnlockedStage : 1;

            // 1. 按战区状态填充曲面区域底色
            for (int i = 0; i < StagePolygons.Length; i++)
            {
                int st = Sectors[i].stage;
                bool unlocked = st <= maxUnlocked;
                bool cleared = st < maxUnlocked;
                bool isSelected = st == selectedStage;
                bool isHovered = st == hoveredStage;

                Color fill;
                if (isSelected)
                    fill = new Color(0.098f, 0.961f, 0.573f, isHovered ? 0.28f : 0.22f);
                else if (unlocked)
                    fill = cleared
                        ? new Color(0.980f, 0.800f, 0.220f, isHovered ? 0.22f : 0.13f)
                        : new Color(0.220f, 0.860f, 1.000f, isHovered ? 0.22f : 0.12f);
                else
                    fill = new Color(0.035f, 0.055f, 0.090f, isHovered ? 0.48f : 0.56f);

                var poly = StagePolygons[i];
                painter.fillColor = fill;
                painter.BeginPath();
                painter.MoveTo(new Vector2(poly[0].x * w, poly[0].y * h));
                for (int k = 1; k < poly.Length; k++)
                    painter.LineTo(new Vector2(poly[k].x * w, poly[k].y * h));
                painter.ClosePath();
                painter.Fill();
            }

            // 2. 绘制包含海域在内的整岛封闭外疆界 + 4 条内部国界线（经典「长划 · 点 · 长划」国界样式）
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;

            // 2a. 外圈封闭海域国界线（把海岛、野区与领海包成完整封闭图形）
            StrokeClosedPolygon(painter, OuterMaritimeBorder, w, h, new Color(0.04f, 0.09f, 0.14f, 0.55f), 7f);
            StrokeClosedPolygon(painter, OuterMaritimeBorder, w, h, new Color(0.68f, 0.92f, 0.96f, 0.25f), 11f);
            StrokeClosedDashDot(painter, OuterMaritimeBorder, w, h, new Color(0.86f, 0.96f, 0.98f, 0.88f), 2.3f, 16f, 7f, 2.8f, 7f);

            // 2b. 内部 5 战区分界国界线
            for (int f = 0; f < InteriorFrontiers.Length; f++)
            {
                var chain = InteriorFrontiers[f];
                StrokePolyline(painter, chain, w, h, new Color(0.06f, 0.08f, 0.11f, 0.55f), 6.2f);
                StrokePolyline(painter, chain, w, h, new Color(0.98f, 0.93f, 0.74f, 0.28f), 10.5f);
                StrokeNationalBorderDashDot(painter, chain, w, h, new Color(0.99f, 0.95f, 0.80f, 0.94f), 2.3f, 15f, 6f, 2.6f, 6f);
            }

            // 3. 当前选中战区：绘制醒目的翡翠绿国界高亮轮廓（外光晕 + 实线/高亮国界）
            int selIdx = Mathf.Clamp(selectedStage - 1, 0, StagePolygons.Length - 1);
            var selPoly = StagePolygons[selIdx];
            StrokeClosedPolygon(painter, selPoly, w, h, new Color(0.098f, 0.961f, 0.573f, 0.34f), 11f);
            StrokeClosedPolygon(painter, selPoly, w, h, MintAccent, 3.2f);
            StrokeClosedDashDot(painter, selPoly, w, h, new Color(0.86f, 1f, 0.94f, 0.95f), 1.6f, 12f, 7f, 2.2f, 7f);

            // 4. 悬停且已解锁（非当前选中）的战区：柔和青/金色轮廓反馈
            if (hoveredStage > 0 && hoveredStage != selectedStage && hoveredStage <= maxUnlocked)
            {
                var hovPoly = StagePolygons[hoveredStage - 1];
                Color hovCol = hoveredStage < maxUnlocked ? GoldAccent : CyanAccent;
                StrokeClosedPolygon(painter, hovPoly, w, h, new Color(hovCol.r, hovCol.g, hovCol.b, 0.30f), 8f);
                StrokeClosedPolygon(painter, hovPoly, w, h, hovCol, 2.4f);
            }
        }

        static void StrokePolyline(Painter2D painter, Vector2[] chain, float w, float h, Color color, float width)
        {
            if (chain.Length < 2) return;
            painter.strokeColor = color;
            painter.lineWidth = width;
            painter.BeginPath();
            painter.MoveTo(new Vector2(chain[0].x * w, chain[0].y * h));
            for (int i = 1; i < chain.Length; i++)
                painter.LineTo(new Vector2(chain[i].x * w, chain[i].y * h));
            painter.Stroke();
        }

        static void StrokeClosedPolygon(Painter2D painter, Vector2[] poly, float w, float h, Color color, float width)
        {
            if (poly.Length < 3) return;
            painter.strokeColor = color;
            painter.lineWidth = width;
            painter.BeginPath();
            painter.MoveTo(new Vector2(poly[0].x * w, poly[0].y * h));
            for (int i = 1; i < poly.Length; i++)
                painter.LineTo(new Vector2(poly[i].x * w, poly[i].y * h));
            painter.ClosePath();
            painter.Stroke();
        }

        static void StrokeNationalBorderDashDot(
            Painter2D painter, Vector2[] chain, float w, float h,
            Color color, float lineWidth, float dashLen, float gap1, float dotLen, float gap2)
        {
            if (chain == null || chain.Length < 2) return;
            StrokeDashDotCore(painter, chain, false, w, h, color, lineWidth, dashLen, gap1, dotLen, gap2);
        }

        static void StrokeClosedDashDot(
            Painter2D painter, Vector2[] poly, float w, float h,
            Color color, float lineWidth, float dashLen, float gap1, float dotLen, float gap2)
        {
            if (poly == null || poly.Length < 3) return;
            StrokeDashDotCore(painter, poly, true, w, h, color, lineWidth, dashLen, gap1, dotLen, gap2);
        }

        static void StrokeDashDotCore(
            Painter2D painter, Vector2[] pts, bool closed, float w, float h,
            Color color, float lineWidth, float dashLen, float gap1, float dotLen, float gap2)
        {
            float p0 = Mathf.Max(1f, dashLen);
            float p1 = Mathf.Max(1f, gap1);
            float p2 = Mathf.Max(1f, dotLen);
            float p3 = Mathf.Max(1f, gap2);

            painter.strokeColor = color;
            painter.lineWidth = lineWidth;
            painter.BeginPath();

            int patIdx = 0;
            float patRem = p0;
            int segCount = closed ? pts.Length : pts.Length - 1;
            int n = pts.Length;

            for (int i = 0; i < segCount; i++)
            {
                Vector2 u0 = pts[i];
                Vector2 u1 = pts[(i + 1) % n];
                Vector2 a = new Vector2(u0.x * w, u0.y * h);
                Vector2 b = new Vector2(u1.x * w, u1.y * h);
                float segLen = Vector2.Distance(a, b);
                if (segLen < 0.05f || float.IsNaN(segLen)) continue;

                float pos = 0f;
                int guard = 0;
                while (pos < segLen - 0.01f && ++guard < 256)
                {
                    float step = Mathf.Min(patRem, segLen - pos);
                    if (step > 0.05f && (patIdx & 1) == 0)
                    {
                        painter.MoveTo(Vector2.Lerp(a, b, pos / segLen));
                        painter.LineTo(Vector2.Lerp(a, b, (pos + step) / segLen));
                    }
                    pos += Mathf.Max(step, 0.05f);
                    patRem -= step;
                    if (patRem <= 0.02f)
                    {
                        patIdx = (patIdx + 1) & 3;
                        patRem = patIdx == 0 ? p0 : (patIdx == 1 ? p1 : (patIdx == 2 ? p2 : p3));
                    }
                }
            }
            painter.Stroke();
        }

        void BuildBottomControls(VisualElement root)
        {
            // 左下角：简洁玩家昵称条
            var namePanel = MakePanel(320, 48);
            namePanel.style.position = Position.Absolute;
            namePanel.style.left = 28;
            namePanel.style.bottom = 22;
            namePanel.style.paddingLeft = 14; namePanel.style.paddingRight = 10;
            namePanel.style.flexDirection = FlexDirection.Row;
            namePanel.style.alignItems = Align.Center;
            namePanel.style.justifyContent = Justify.SpaceBetween;
            root.Add(namePanel);

            namePanel.Add(UiKit.Label("昵称", 14, TextMuted, ui.SdfFont, true));

            playerNameField = new TextField { value = settings.PlayerName, maxLength = 14 };
            playerNameField.style.flexGrow = 1;
            playerNameField.style.height = 30;
            playerNameField.style.marginLeft = 10; playerNameField.style.marginRight = 10;
            playerNameField.style.backgroundColor = new Color(0.10f, 0.14f, 0.19f, 0.92f);
            UiKit.SetBorder(playerNameField, 1, GlassBorder);
            if (ui.SdfFont) playerNameField.style.unityFontDefinition = FontDefinition.FromSDFFont(ui.SdfFont);
            playerNameField.style.fontSize = 14;
            playerNameField.style.color = Color.white;
            var textInputEl = playerNameField.Q("unity-text-input");
            if (textInputEl != null)
            {
                textInputEl.style.backgroundColor = Color.clear;
                textInputEl.style.color = Color.white;
                textInputEl.style.paddingLeft = 6; textInputEl.style.paddingRight = 6;
                textInputEl.style.unityTextAlign = TextAnchor.MiddleLeft;
                if (ui.SdfFont) textInputEl.style.unityFontDefinition = FontDefinition.FromSDFFont(ui.SdfFont);
            }
            playerNameField.RegisterCallback<FocusOutEvent>(_ => CommitPlayerName());
            playerNameField.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                {
                    CommitPlayerName();
                    playerNameField.Blur();
                }
            });
            namePanel.Add(playerNameField);

            var btnSaveName = MakeBtn("确定", CommitPlayerName, 54, 28, MintAccent, new Color(0.04f, 0.06f, 0.07f), 13, true, out _);
            namePanel.Add(btnSaveName);

            // 右下角：仅保留醒目的「开始行动」按钮（已彻底删除旧地图卡片与视角切换按钮）
            var btnDeploy = MakeBtn("开始行动", OpenCharacterSelect, 260, 54, MintAccent, new Color(0.04f, 0.06f, 0.07f), 20, true, out lblDeployBtn);
            btnDeploy.style.position = Position.Absolute;
            btnDeploy.style.right = 28;
            btnDeploy.style.bottom = 20;
            UiKit.SetRadius(btnDeploy, 8);
            root.Add(btnDeploy);
        }

        void BuildSettingsOverlay(VisualElement root)
        {
            settingsOverlay = new VisualElement();
            UiKit.FillParent(settingsOverlay);
            settingsOverlay.style.backgroundColor = new Color(0.02f, 0.03f, 0.05f, 0.78f);
            settingsOverlay.style.alignItems = Align.Center;
            settingsOverlay.style.justifyContent = Justify.Center;
            settingsOverlay.style.display = DisplayStyle.None;
            root.Add(settingsOverlay);

            var modal = MakePanel(480, 0);
            modal.style.backgroundColor = GlassSolid;
            modal.style.paddingLeft = 24; modal.style.paddingRight = 24;
            modal.style.paddingTop = 20; modal.style.paddingBottom = 20;
            UiKit.SetRadius(modal, 8);
            settingsOverlay.Add(modal);

            var top = new VisualElement();
            top.style.flexDirection = FlexDirection.Row;
            top.style.justifyContent = Justify.SpaceBetween;
            top.style.alignItems = Align.Center;
            top.style.marginBottom = 16;
            top.Add(UiKit.Label("系统设置", 19, Color.white, ui.SdfFont, true));
            var close = MakeBtn("关闭", () => OpenSettings(false), 68, 30, GlassDark, Color.white, 13, false, out _);
            UiKit.SetBorder(close, 1, GlassBorder);
            top.Add(close);
            modal.Add(top);

            modal.Add(MakeStepperRow("镜头灵敏度",
                () => { settings.SetLookSensitivity(settings.LookSensitivity - 0.1f); RefreshSettingsUi(); },
                () => { settings.SetLookSensitivity(settings.LookSensitivity + 0.1f); RefreshSettingsUi(); },
                out lblSensVal));

            modal.Add(MakeStepperRow("主音量",
                () => { settings.SetMasterVolume(settings.MasterVolume - 0.1f); RefreshSettingsUi(); },
                () => { settings.SetMasterVolume(settings.MasterVolume + 0.1f); RefreshSettingsUi(); },
                out lblVolVal));

            var qRow = new VisualElement();
            qRow.style.flexDirection = FlexDirection.Row;
            qRow.style.justifyContent = Justify.SpaceBetween;
            qRow.style.alignItems = Align.Center;
            qRow.style.marginTop = 12;
            qRow.Add(UiKit.Label("画质等级", 14, Color.white, ui.SdfFont, false));
            var qBtnsWrap = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            string[] qNames = { "低", "中", "高" };
            qualityBtns = new VisualElement[3];
            for (int i = 0; i < 3; i++)
            {
                int lvl = i;
                var qb = MakeBtn(qNames[i], () => { settings.SetQualityLevel(lvl); RefreshSettingsUi(); },
                    54, 30, GlassDark, Color.white, 13, true, out _);
                UiKit.SetBorder(qb, 1, GlassBorder);
                qb.style.marginLeft = 6;
                qualityBtns[i] = qb;
                qBtnsWrap.Add(qb);
            }
            qRow.Add(qBtnsWrap);
            modal.Add(qRow);
        }

        // ==================== 交互逻辑 ====================

        void OnSectorClicked(int stageNum)
        {
            if (stageNum > settings.MaxUnlockedStage)
            {
                ShowMapToast($"第 {stageNum} 关尚未解锁：请先通关第 {stageNum - 1} 关！");
                return;
            }
            selectedStage = stageNum;
            settings.SelectStage(stageNum);
            RefreshSectorStates();
        }

        void RefreshSectorStates()
        {
            int maxUnlocked = settings.MaxUnlockedStage;
            selectedStage = Mathf.Clamp(selectedStage, 1, maxUnlocked);

            for (int i = 0; i < Sectors.Length; i++)
            {
                int st = Sectors[i].stage;
                bool unlocked = st <= maxUnlocked;
                bool cleared = st < maxUnlocked;
                bool isSelected = st == selectedStage;

                var card = sectorCards[i];
                var lbl = sectorStateLbls[i];
                if (card == null || lbl == null) continue;

                if (isSelected)
                {
                    card.style.backgroundColor = new Color(0.03f, 0.12f, 0.09f, 0.92f);
                    UiKit.SetBorder(card, 2f, MintAccent);
                    lbl.text = cleared ? "★ 已选中（已通关）" : "▶ 当前选中 · 点右下角开始";
                    lbl.style.color = MintAccent;
                }
                else if (unlocked)
                {
                    card.style.backgroundColor = new Color(0.04f, 0.07f, 0.11f, 0.86f);
                    UiKit.SetBorder(card, 1.5f, cleared ? new Color(0.98f, 0.80f, 0.22f, 0.80f) : new Color(0.22f, 0.86f, 1f, 0.72f));
                    lbl.text = cleared ? "已通关 · 点击可重玩" : "已解锁 · 点击选中";
                    lbl.style.color = cleared ? GoldAccent : CyanAccent;
                }
                else
                {
                    card.style.backgroundColor = new Color(0.04f, 0.06f, 0.09f, 0.76f);
                    UiKit.SetBorder(card, 1.2f, new Color(1f, 1f, 1f, 0.20f));
                    lbl.text = "未解锁";
                    lbl.style.color = new Color(0.62f, 0.68f, 0.74f);
                }
            }

            mapCanvas?.MarkDirtyRepaint();

            if (lblDeployBtn != null)
                lblDeployBtn.text = $"开始行动 · 第 {selectedStage} 关";
        }

        void OpenCharacterSelect()
        {
            CommitPlayerName();
            settings.SelectStage(selectedStage);
            UnityEngine.SceneManagement.SceneManager.LoadScene("CharacterSelect");
        }

        void ShowMapToast(string msg)
        {
            if (lblMapToast == null) return;
            lblMapToast.text = msg;
            lblMapToast.style.display = DisplayStyle.Flex;
            toastTimer = 2.4f;
        }

        void CommitPlayerName()
        {
            if (playerNameField == null) return;
            settings.SetPlayerName(playerNameField.value);
            playerNameField.SetValueWithoutNotify(settings.PlayerName);
        }

        void OpenSettings(bool open)
        {
            if (settingsOverlay != null)
            {
                settingsOverlay.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
                if (open) RefreshSettingsUi();
            }
        }

        void RefreshSettingsUi()
        {
            if (lblSensVal != null) lblSensVal.text = settings.LookSensitivity.ToString("0.0");
            if (lblVolVal != null) lblVolVal.text = $"{Mathf.RoundToInt(settings.MasterVolume * 100)}%";
            if (qualityBtns != null)
            {
                for (int i = 0; i < qualityBtns.Length; i++)
                {
                    bool act = i == settings.QualityLevel;
                    qualityBtns[i].style.backgroundColor = act ? MintAccent : GlassDark;
                    var l = qualityBtns[i].Q<Label>();
                    if (l != null) l.style.color = act ? new Color(0.04f, 0.06f, 0.07f) : Color.white;
                }
            }
        }

        void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ==================== UI 与战术海岛主地图纹理生成 ====================

        VisualElement MakePanel(float w, float h)
        {
            var p = new VisualElement();
            if (w > 0) p.style.width = w;
            if (h > 0) p.style.height = h;
            p.style.backgroundColor = GlassDark;
            UiKit.SetBorder(p, 1, GlassBorder);
            UiKit.SetRadius(p, 6);
            return p;
        }

        VisualElement MakeBtn(string text, System.Action onClick, float w, float h, Color bg, Color fg, int size, bool bold, out Label lbl)
        {
            var btn = new VisualElement();
            btn.style.width = w; btn.style.height = h;
            btn.style.backgroundColor = bg;
            btn.style.alignItems = Align.Center;
            btn.style.justifyContent = Justify.Center;
            UiKit.SetRadius(btn, 5);
            lbl = UiKit.Label(text, size, fg, ui.SdfFont, bold);
            btn.Add(lbl);
            btn.RegisterCallback<ClickEvent>(evt => { onClick?.Invoke(); evt.StopPropagation(); });
            btn.RegisterCallback<PointerEnterEvent>(_ => btn.style.opacity = 0.88f);
            btn.RegisterCallback<PointerLeaveEvent>(_ => btn.style.opacity = 1f);
            return btn;
        }

        VisualElement MakeStepperRow(string title, System.Action onMinus, System.Action onPlus, out Label valLbl)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.alignItems = Align.Center;
            row.style.marginTop = 10;
            row.Add(UiKit.Label(title, 14, Color.white, ui.SdfFont, false));

            var ctrl = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center } };
            var bm = MakeBtn("-", onMinus, 34, 28, GlassDark, Color.white, 16, true, out _);
            UiKit.SetBorder(bm, 1, GlassBorder);
            ctrl.Add(bm);

            valLbl = UiKit.Label("", 14, MintAccent, ui.SdfFont, true);
            valLbl.style.width = 72;
            valLbl.style.unityTextAlign = TextAnchor.MiddleCenter;
            ctrl.Add(valLbl);

            var bp = MakeBtn("+", onPlus, 34, 28, GlassDark, Color.white, 16, true, out _);
            UiKit.SetBorder(bp, 1, GlassBorder);
            ctrl.Add(bp);
            row.Add(ctrl);
            return row;
        }
    }
}
