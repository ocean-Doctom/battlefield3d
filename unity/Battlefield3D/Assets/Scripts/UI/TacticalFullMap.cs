using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using Battlefield3D.Core;
using Battlefield3D.Match;

namespace Battlefield3D.Combat
{
    /// <summary>
    /// 高精度可缩放战术大地图（按 M 打开/关闭，独立 UIDocument，严禁改动既有 CombatHud 布局）：
    /// - 还原「战术城镇关卡平面图」风格：读取 town_layout.json 109 栋建筑按 3F/2F/1F/仓库/教堂分色描边绘制，含主干道虚线、等高线、农田与 A~G/1~5 网格
    /// - 标有 6 大区域中文地名（北侧高地教堂 / 西侧密集民宅区 / 中心十字街区 / 东侧车库仓库 / 主干道 / 南侧院落房区）
    /// - 支持滚轮或 +/- 按钮 1.0x~3.5x 平滑缩放，以及鼠标左键拖拽平移
    /// - 实时绘制空降航线与运输机、载具图标、安全区白/蓝圈、队友绿点与玩家方向箭头
    /// </summary>
    public class TacticalFullMap : MonoBehaviour
    {
        public static TacticalFullMap Instance { get; private set; }

        [Serializable]
        class LayoutJson
        {
            public RoadEntry[] roads;
            public BuildingEntry[] buildings;
        }

        [Serializable]
        class RoadEntry
        {
            public string type;
            public float width;
            public float[] start;
            public float[] end;
        }

        [Serializable]
        class BuildingEntry
        {
            public string prefab;
            public float[] pos;
            public float rotY;
            public float[] size;
        }

        const int TexRes = 1024;
        const float MapWorldMinX = -325f;
        const float MapWorldMaxX = 325f;
        const float MapWorldMinZ = -325f;
        const float MapWorldMaxZ = 325f;
        const float BaseViewportW = 660f;
        const float BaseViewportH = 660f;

        static readonly Color Col3F = new Color(0.78f, 0.29f, 0.22f);
        static readonly Color Col2F = new Color(0.89f, 0.48f, 0.28f);
        static readonly Color Col1F = new Color(0.91f, 0.74f, 0.40f);
        static readonly Color ColWarehouse = new Color(0.42f, 0.56f, 0.66f);
        static readonly Color ColChurch = new Color(0.20f, 0.31f, 0.42f);

        GameObject uiGo;
        PanelSettings panelSettings;
        PanelTextSettings textSettings;
        FontAsset sdfFont;
        Texture2D mapTex;

        VisualElement overlay;
        VisualElement viewportEl;
        VisualElement mapCanvasEl;
        Label lblZoom;

        // 动态图层节点
        VisualElement flightLineEl;
        VisualElement planeIconEl;
        VisualElement safeWhiteRingEl;
        VisualElement safeBlueRingEl;
        VisualElement playerMarkerEl;
        readonly List<VisualElement> allyMarkers = new List<VisualElement>();
        readonly List<VisualElement> vehicleMarkers = new List<VisualElement>();

        bool isOpen;
        float zoom = 1.0f;
        Vector2 panOffset = Vector2.zero;
        bool dragging;
        Vector2 dragStartMouse;
        Vector2 dragStartPan;

        bool hasZone;
        bool boundZone;
        SafeZoneSnapshot zoneStats;

        public bool IsOpen => isOpen;

        // --- 跨平台公共接口 ---

        public void ToggleMap() => SetOpen(!isOpen);

        public void SetOpen(bool open)
        {
            if (isOpen == open) return;
            isOpen = open;
            dragging = false;
            if (overlay != null)
                overlay.style.display = isOpen ? DisplayStyle.Flex : DisplayStyle.None;

            if (isOpen)
            {
                UnityEngine.Cursor.lockState = CursorLockMode.None;
                UnityEngine.Cursor.visible = true;
                UpdateDynamicMarkers();
            }
            else
            {
                bool paused = PauseMenuController.Instance && PauseMenuController.Instance.IsPaused;
                if (!paused)
                {
                    UnityEngine.Cursor.lockState = CursorLockMode.Locked;
                    UnityEngine.Cursor.visible = false;
                }
            }
        }

        public void ZoomBy(float delta)
        {
            SetZoom(zoom + delta);
        }

        public void ResetView()
        {
            zoom = 1f;
            panOffset = Vector2.zero;
            ApplyCanvasTransform();
        }

        void SetZoom(float target)
        {
            zoom = Mathf.Clamp(target, 1.0f, 3.5f);
            ClampPan();
            ApplyCanvasTransform();
        }

        void Awake()
        {
            if (Instance && Instance != this) { Destroy(this); return; }
            Instance = this;
            MatchContext.RegisterFullMap(this);
        }

        void Start()
        {
            BakeBlueprintTexture();
            BuildUi();
        }

        void OnDestroy()
        {
            if (SafeZoneController.Instance) SafeZoneController.Instance.OnSafeZoneUpdated -= HandleSafeZone;
            if (uiGo) Destroy(uiGo);
            if (panelSettings) Destroy(panelSettings);
            if (textSettings) Destroy(textSettings);
            if (sdfFont) Destroy(sdfFont);
            if (mapTex) Destroy(mapTex);
        }

        void HandleSafeZone(SafeZoneSnapshot s) { hasZone = true; zoneStats = s; }

        void Update()
        {
            if (SceneManager.GetActiveScene().name == "MainMenu") return;
            if (Time.timeScale <= 0.01f) return;
            if (PauseMenuController.Instance && PauseMenuController.Instance.IsPaused) return;

            if (SafeZoneController.Instance && !boundZone)
            {
                boundZone = true;
                SafeZoneController.Instance.OnSafeZoneUpdated -= HandleSafeZone;
                SafeZoneController.Instance.OnSafeZoneUpdated += HandleSafeZone;
            }

            var inp = InputRouter.Current;
            if (inp.GetMapToggleDown())
            {
                ToggleMap();
            }
            else if (isOpen && inp.GetCancelOverlayDown())
            {
                SetOpen(false);
            }

            if (isOpen)
                UpdateDynamicMarkers();
        }

        // ==================== 烘焙真实场景 650m×650m 海岛实景图（还原原图 + 精细道路/建筑/网格） ====================

        void BakeBlueprintTexture()
        {
            mapTex = new Texture2D(TexRes, TexRes, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var px = new Color32[TexRes * TexRes];

            // 1. 直接采样真实 Terrain 海拔（还原原图的海水、沙滩、草地、教堂高地与环山地形 + 微弱等高线）
            var terrain = FindAnyObjectByType<Terrain>();
            float tBaseY = terrain ? terrain.transform.position.y : -5f;

            for (int y = 0; y < TexRes; y++)
            {
                float wz = Mathf.Lerp(MapWorldMinZ, MapWorldMaxZ, (y + 0.5f) / TexRes);
                for (int x = 0; x < TexRes; x++)
                {
                    float wx = Mathf.Lerp(MapWorldMinX, MapWorldMaxX, (x + 0.5f) / TexRes);
                    float h = terrain ? tBaseY + terrain.SampleHeight(new Vector3(wx, 0f, wz)) : 1.5f;
                    Color c;
                    if (h < 0.0f) c = new Color(0.11f, 0.30f, 0.42f);
                    else if (h < 0.85f) c = new Color(0.70f, 0.63f, 0.48f);
                    else if (h < 5.5f) c = new Color(0.36f, 0.41f, 0.28f);
                    else if (h < 8.6f) c = new Color(0.42f, 0.42f, 0.33f);
                    else c = new Color(0.48f, 0.46f, 0.40f);

                    // 山地与高地叠加细微等高线增强地形层次
                    if (h > 3.5f && (h % 4.0f) < 0.28f)
                        c = Color.Lerp(c, new Color(0.22f, 0.24f, 0.18f), 0.28f);

                    px[y * TexRes + x] = c;
                }
            }

            // 2. 忠实映射场景 TownMap 中的真实道路、围墙、树木与 109 栋建筑（与原图 100% 对齐）
            var townRoot = GameObject.Find("TownMap");
            if (townRoot)
            {
                // 先铺路与树冠，再铺建筑与围墙，层级清晰不互相遮挡
                var renderers = townRoot.GetComponentsInChildren<Renderer>(true);
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 0; i < renderers.Length; i++)
                    {
                        var r = renderers[i];
                        if (!r) continue;
                        string n = r.gameObject.name;
                        if (n == "Ocean" || n == "IslandTerrain" || n.StartsWith("Foundation")) continue;

                        bool isRoadOrTree = n.StartsWith("R_") || n == "Road" || n == "Crown" || n == "Clump";
                        if (pass == 0 && !isRoadOrTree) continue;
                        if (pass == 1 && isRoadOrTree) continue;

                        Color col;
                        bool outline = false;
                        if (n.StartsWith("R_") || n == "Road") col = new Color(0.24f, 0.26f, 0.29f);
                        else if (n == "Crown" || n == "Clump") col = new Color(0.25f, 0.36f, 0.20f);
                        else if (n == "Slab" || n == "Wall" || n == "Tower")
                        {
                            var mat = r.sharedMaterial;
                            col = mat && mat.HasProperty("_Color") ? Color.Lerp(mat.color, Color.white, 0.16f) : new Color(0.76f, 0.46f, 0.30f);
                            outline = true;
                        }
                        else if (n == "YardWall") col = new Color(0.30f, 0.30f, 0.28f);
                        else continue;

                        Bounds b = r.bounds;
                        StampRealBounds(px, b.min.x, b.max.x, b.min.z, b.max.z, col, outline);
                    }
                }
            }

            // 3. 叠加细锐 A~G (7列) × 1~5 (5行) 战术网格线
            Color32 gridCol = new Color(1f, 1f, 1f, 0.24f);
            for (int c = 1; c < 7; c++)
            {
                int gx = Mathf.RoundToInt(TexRes * (c / 7f));
                for (int y = 0; y < TexRes; y++) BlendPx(px, gx, y, gridCol);
            }
            for (int r = 1; r < 5; r++)
            {
                int gy = Mathf.RoundToInt(TexRes * (r / 5f));
                for (int x = 0; x < TexRes; x++) BlendPx(px, x, gy, gridCol);
            }

            mapTex.SetPixels32(px);
            mapTex.Apply(false);
        }

        static void StampRealBounds(Color32[] px, float minX, float maxX, float minZ, float maxZ, Color fill, bool withOutline)
        {
            float span = MapWorldMaxX - MapWorldMinX;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((minX - MapWorldMinX) / span * TexRes), 0, TexRes - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt((maxX - MapWorldMinX) / span * TexRes), 0, TexRes - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt((minZ - MapWorldMinZ) / span * TexRes), 0, TexRes - 1);
            int y1 = Mathf.Clamp(Mathf.CeilToInt((maxZ - MapWorldMinZ) / span * TexRes), 0, TexRes - 1);
            Color32 f32 = fill;
            Color32 o32 = new Color(0.10f, 0.12f, 0.14f, 1f);
            for (int y = y0; y <= y1; y++)
            {
                int row = y * TexRes;
                for (int x = x0; x <= x1; x++)
                {
                    bool edge = withOutline && (x == x0 || x == x1 || y == y0 || y == y1);
                    px[row + x] = edge ? o32 : f32;
                }
            }
        }

        static Color PickBuildingColor(string prefab)
        {
            if (string.IsNullOrEmpty(prefab)) return Col1F;
            if (prefab.Contains("Church")) return ColChurch;
            if (prefab.Contains("Warehouse") || prefab.Contains("Garage")) return ColWarehouse;
            if (prefab.Contains("3F")) return Col3F;
            if (prefab.Contains("2F")) return Col2F;
            return Col1F;
        }

        static Vector2 WorldToTexPx(float wx, float wz)
        {
            float u = Mathf.InverseLerp(MapWorldMinX, MapWorldMaxX, wx);
            float v = Mathf.InverseLerp(MapWorldMinZ, MapWorldMaxZ, wz);
            return new Vector2(u * (TexRes - 1), v * (TexRes - 1));
        }

        static Vector2 WorldToCanvasPx(float wx, float wz)
        {
            float u = Mathf.InverseLerp(MapWorldMinX, MapWorldMaxX, wx);
            float vTop = 1f - Mathf.InverseLerp(MapWorldMinZ, MapWorldMaxZ, wz);
            return new Vector2(u * BaseViewportW, vTop * BaseViewportH);
        }

        static void DrawRoadSegment(Color32[] px, Vector2 wA, Vector2 wB, float widthMeters, Color fill, Color border, bool dashedCenter)
        {
            Vector2 a = WorldToTexPx(wA.x, wA.y);
            Vector2 b = WorldToTexPx(wB.x, wB.y);
            float pxPerM = TexRes / (MapWorldMaxX - MapWorldMinX);
            float halfW = widthMeters * pxPerM * 0.55f;
            float borderW = halfW + 1.8f;

            Vector2 ab = b - a;
            float len = ab.magnitude;
            if (len < 0.5f) return;
            Vector2 dir = ab / len;

            int minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - borderW - 2));
            int maxX = Mathf.Min(TexRes - 1, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + borderW + 2));
            int minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - borderW - 2));
            int maxY = Mathf.Min(TexRes - 1, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + borderW + 2));

            Color32 fill32 = fill;
            Color32 border32 = border;
            Color32 dash32 = new Color(0.86f, 0.88f, 0.90f, 1f);

            for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                Vector2 ap = new Vector2(x, y) - a;
                float proj = Mathf.Clamp(Vector2.Dot(ap, dir), 0f, len);
                Vector2 closest = a + dir * proj;
                float dist = Vector2.Distance(new Vector2(x, y), closest);
                if (dist <= halfW)
                {
                    bool isDash = dashedCenter && dist < 1.15f && ((int)(proj / 7f) % 2 == 0);
                    px[y * TexRes + x] = isDash ? dash32 : fill32;
                }
                else if (dist <= borderW)
                {
                    px[y * TexRes + x] = border32;
                }
            }
        }

        static void DrawRotatedBox(Color32[] px, Vector2 wCenter, Vector2 wSize, float rotYDeg, Color fill, Color outline)
        {
            Vector2 c = WorldToTexPx(wCenter.x, wCenter.y);
            float pxPerMX = TexRes / (MapWorldMaxX - MapWorldMinX);
            float pxPerMZ = TexRes / (MapWorldMaxZ - MapWorldMinZ);
            float hx = wSize.x * pxPerMX * 0.5f;
            float hz = wSize.y * pxPerMZ * 0.5f;
            float rad = -rotYDeg * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad), sin = Mathf.Sin(rad);
            float bound = Mathf.Sqrt(hx * hx + hz * hz) + 2f;

            int minX = Mathf.Max(0, Mathf.FloorToInt(c.x - bound));
            int maxX = Mathf.Min(TexRes - 1, Mathf.CeilToInt(c.x + bound));
            int minY = Mathf.Max(0, Mathf.FloorToInt(c.y - bound));
            int maxY = Mathf.Min(TexRes - 1, Mathf.CeilToInt(c.y + bound));

            Color32 fill32 = fill;
            Color32 hi32 = Color.Lerp(fill, Color.white, 0.16f);
            Color32 out32 = outline;

            for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                float dx = x - c.x;
                float dy = y - c.y;
                float lx = dx * cos - dy * sin;
                float ly = dx * sin + dy * cos;
                if (Mathf.Abs(lx) <= hx && Mathf.Abs(ly) <= hz)
                {
                    bool edge = Mathf.Abs(lx) >= hx - 1.6f || Mathf.Abs(ly) >= hz - 1.6f;
                    px[y * TexRes + x] = edge ? out32 : (ly > 0f ? hi32 : fill32);
                }
            }
        }

        static void DrawDisk(Color32[] px, int cx, int cy, int r, Color fill, Color edge)
        {
            Color32 f32 = fill, e32 = edge;
            int r2 = r * r;
            int inner2 = (r - 1) * (r - 1);
            for (int y = Mathf.Max(0, cy - r); y <= Mathf.Min(TexRes - 1, cy + r); y++)
            for (int x = Mathf.Max(0, cx - r); x <= Mathf.Min(TexRes - 1, cx + r); x++)
            {
                int d2 = (x - cx) * (x - cx) + (y - cy) * (y - cy);
                if (d2 <= r2) px[y * TexRes + x] = d2 >= inner2 ? e32 : f32;
            }
        }

        static void BlendPx(Color32[] px, int x, int y, Color32 c)
        {
            if (x < 0 || x >= TexRes || y < 0 || y >= TexRes) return;
            Color32 dst = px[y * TexRes + x];
            float a = c.a / 255f;
            px[y * TexRes + x] = new Color32(
                (byte)Mathf.Lerp(dst.r, c.r, a),
                (byte)Mathf.Lerp(dst.g, c.g, a),
                (byte)Mathf.Lerp(dst.b, c.b, a), 255);
        }

        // ==================== 构建可缩放战术地图 UI ====================

        void BuildUi()
        {
            uiGo = new GameObject("TacticalFullMap_UIDocument");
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
                panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
                panelSettings.scale = 1f;
            }
            panelSettings.sortingOrder = 105;
            textSettings = ScriptableObject.CreateInstance<PanelTextSettings>();
            panelSettings.textSettings = textSettings;
            sdfFont = GameFontProvider.CreateSdfFont(48);

            var doc = uiGo.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;

            var root = doc.rootVisualElement;
            root.style.position = Position.Absolute;
            root.style.left = 0; root.style.right = 0; root.style.top = 0; root.style.bottom = 0;
            root.pickingMode = PickingMode.Ignore;

            overlay = new VisualElement();
            overlay.style.position = Position.Absolute;
            overlay.style.left = 0; overlay.style.right = 0; overlay.style.top = 0; overlay.style.bottom = 0;
            overlay.style.backgroundColor = new Color(0.03f, 0.04f, 0.06f, 0.78f);
            overlay.style.alignItems = Align.Center;
            overlay.style.justifyContent = Justify.Center;
            overlay.style.display = DisplayStyle.None;
            root.Add(overlay);

            // 主地图框
            var frame = new VisualElement();
            frame.style.width = BaseViewportW + 44;
            frame.style.backgroundColor = new Color(0.07f, 0.09f, 0.12f, 0.94f);
            SetBorder(frame, 1.5f, new Color(1f, 1f, 1f, 0.24f));
            frame.style.paddingLeft = frame.style.paddingRight = 20;
            frame.style.paddingTop = 14; frame.style.paddingBottom = 14;
            overlay.Add(frame);

            // 顶栏：标题 + 缩放按钮
            var topBar = new VisualElement();
            topBar.style.flexDirection = FlexDirection.Row;
            topBar.style.justifyContent = Justify.SpaceBetween;
            topBar.style.alignItems = Align.Center;
            topBar.style.marginBottom = 10;
            frame.Add(topBar);

            var titleWrap = new VisualElement();
            titleWrap.Add(MakeLabel("战术城镇关卡平面图", 20, Color.white, true));
            titleWrap.Add(MakeLabel("滚轮缩放 · 左键拖拽平移 · [M] / [Esc] 关闭", 12, new Color(0.68f, 0.74f, 0.80f), false));
            topBar.Add(titleWrap);

            var ctrlRow = new VisualElement();
            ctrlRow.style.flexDirection = FlexDirection.Row;
            ctrlRow.style.alignItems = Align.Center;
            ctrlRow.Add(MakeMapBtn("－", () => ZoomBy(-0.35f), 32, 28));
            lblZoom = MakeLabel("1.0x", 13, new Color(0.98f, 0.80f, 0.22f), true);
            lblZoom.style.width = 48;
            lblZoom.style.unityTextAlign = TextAnchor.MiddleCenter;
            ctrlRow.Add(lblZoom);
            ctrlRow.Add(MakeMapBtn("＋", () => ZoomBy(0.35f), 32, 28));
            var resetBtn = MakeMapBtn("重置", ResetView, 48, 28);
            resetBtn.style.marginLeft = 8;
            ctrlRow.Add(resetBtn);
            var closeBtn = MakeMapBtn("✕", () => SetOpen(false), 32, 28);
            closeBtn.style.marginLeft = 8;
            ctrlRow.Add(closeBtn);
            topBar.Add(ctrlRow);

            // 网格坐标顶栏 A~G
            var colHeaders = new VisualElement();
            colHeaders.style.flexDirection = FlexDirection.Row;
            colHeaders.style.width = BaseViewportW;
            colHeaders.style.marginLeft = 20;
            colHeaders.style.marginBottom = 3;
            string[] cols = { "A", "B", "C", "D", "E", "F", "G" };
            for (int i = 0; i < cols.Length; i++)
            {
                var l = MakeLabel(cols[i], 12, new Color(0.75f, 0.80f, 0.85f), true);
                l.style.flexGrow = 1;
                l.style.unityTextAlign = TextAnchor.MiddleCenter;
                colHeaders.Add(l);
            }
            frame.Add(colHeaders);

            // 左侧 1~5 行标 + 地图视口
            var midRow = new VisualElement();
            midRow.style.flexDirection = FlexDirection.Row;
            frame.Add(midRow);

            var rowHeaders = new VisualElement();
            rowHeaders.style.width = 20;
            rowHeaders.style.height = BaseViewportH;
            for (int i = 1; i <= 5; i++)
            {
                var l = MakeLabel(i.ToString(), 12, new Color(0.75f, 0.80f, 0.85f), true);
                l.style.flexGrow = 1;
                l.style.unityTextAlign = TextAnchor.MiddleCenter;
                rowHeaders.Add(l);
            }
            midRow.Add(rowHeaders);

            viewportEl = new VisualElement();
            viewportEl.style.width = BaseViewportW;
            viewportEl.style.height = BaseViewportH;
            viewportEl.style.overflow = Overflow.Hidden;
            SetBorder(viewportEl, 1.5f, new Color(0.22f, 0.27f, 0.33f));
            viewportEl.RegisterCallback<WheelEvent>(evt =>
            {
                ZoomBy(evt.delta.y < 0f ? 0.28f : -0.28f);
                evt.StopPropagation();
            });
            viewportEl.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0) return;
                dragging = true;
                dragStartMouse = evt.position;
                dragStartPan = panOffset;
            });
            viewportEl.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (!dragging) return;
                Vector2 delta = (Vector2)evt.position - dragStartMouse;
                panOffset = dragStartPan + delta;
                ClampPan();
                ApplyCanvasTransform();
            });
            viewportEl.RegisterCallback<PointerUpEvent>(_ => dragging = false);
            viewportEl.RegisterCallback<PointerLeaveEvent>(_ => dragging = false);
            midRow.Add(viewportEl);

            // 可缩放平移的地图画布
            mapCanvasEl = new VisualElement();
            mapCanvasEl.style.position = Position.Absolute;
            mapCanvasEl.style.left = 0; mapCanvasEl.style.top = 0;
            mapCanvasEl.style.width = BaseViewportW;
            mapCanvasEl.style.height = BaseViewportH;
            mapCanvasEl.style.backgroundImage = new StyleBackground(mapTex);
            mapCanvasEl.pickingMode = PickingMode.Ignore;
            viewportEl.Add(mapCanvasEl);

            // 地名标签（叠加在真实 650m×650m 实景海岛对应地标上，随缩放平移同步）
            AddPlaceLabel("北侧高地教堂", -16f, 108f);
            AddPlaceLabel("西侧密集民宅区", -122f, 14f);
            AddPlaceLabel("中心十字街区", 0f, -4f);
            AddPlaceLabel("东侧车库仓库", 122f, -4f);
            AddPlaceLabel("南侧主干道", 18f, -45f);
            AddPlaceLabel("南侧院落房区", -8f, -92f);
            AddPlaceLabel("北山脊", 0f, 205f);
            AddPlaceLabel("南海岸", 0f, -210f);

            // 安全区圆环
            safeWhiteRingEl = MakeRingEl(new Color(1f, 1f, 1f, 0.92f));
            safeBlueRingEl = MakeRingEl(new Color(0.22f, 0.62f, 1f, 0.92f));
            mapCanvasEl.Add(safeWhiteRingEl);
            mapCanvasEl.Add(safeBlueRingEl);

            // 空降航线与飞机图标
            flightLineEl = new VisualElement();
            flightLineEl.style.position = Position.Absolute;
            flightLineEl.style.height = 3;
            flightLineEl.style.backgroundColor = new Color(1f, 0.92f, 0.45f, 0.85f);
            flightLineEl.style.display = DisplayStyle.None;
            flightLineEl.pickingMode = PickingMode.Ignore;
            mapCanvasEl.Add(flightLineEl);

            planeIconEl = new VisualElement();
            planeIconEl.style.position = Position.Absolute;
            planeIconEl.style.width = 24; planeIconEl.style.height = 24;
            planeIconEl.style.alignItems = Align.Center;
            planeIconEl.style.justifyContent = Justify.Center;
            planeIconEl.style.display = DisplayStyle.None;
            planeIconEl.pickingMode = PickingMode.Ignore;
            planeIconEl.Add(MakeLabel("✈", 20, new Color(1f, 0.92f, 0.32f), true));
            mapCanvasEl.Add(planeIconEl);

            // 载具标记池
            for (int i = 0; i < 12; i++)
            {
                var v = new VisualElement();
                v.style.position = Position.Absolute;
                v.style.width = 16; v.style.height = 16;
                v.style.backgroundColor = new Color(0.10f, 0.14f, 0.18f, 0.90f);
                SetBorder(v, 1.5f, new Color(0.28f, 0.88f, 1f));
                v.style.alignItems = Align.Center;
                v.style.justifyContent = Justify.Center;
                v.style.display = DisplayStyle.None;
                v.pickingMode = PickingMode.Ignore;
                v.Add(MakeLabel("车", 10, new Color(0.28f, 0.88f, 1f), true));
                mapCanvasEl.Add(v);
                vehicleMarkers.Add(v);
            }

            // 队友绿点池
            for (int i = 0; i < 8; i++)
            {
                var d = new VisualElement();
                d.style.position = Position.Absolute;
                d.style.width = 10; d.style.height = 10;
                d.style.borderTopLeftRadius = d.style.borderTopRightRadius = d.style.borderBottomLeftRadius = d.style.borderBottomRightRadius = 5;
                d.style.backgroundColor = new Color(0.18f, 0.95f, 0.48f);
                SetBorder(d, 1.5f, Color.white);
                d.style.display = DisplayStyle.None;
                d.pickingMode = PickingMode.Ignore;
                mapCanvasEl.Add(d);
                allyMarkers.Add(d);
            }

            // 玩家金黄方向箭头
            playerMarkerEl = new VisualElement();
            playerMarkerEl.style.position = Position.Absolute;
            playerMarkerEl.style.width = 20; playerMarkerEl.style.height = 20;
            playerMarkerEl.style.alignItems = Align.Center;
            playerMarkerEl.style.justifyContent = Justify.Center;
            playerMarkerEl.pickingMode = PickingMode.Ignore;
            playerMarkerEl.Add(MakeLabel("▲", 16, new Color(1f, 0.84f, 0.16f), true));
            mapCanvasEl.Add(playerMarkerEl);

            // 底部图例 + 比例尺（还原参考图右下角图例）
            var legendBar = new VisualElement();
            legendBar.style.flexDirection = FlexDirection.Row;
            legendBar.style.justifyContent = Justify.SpaceBetween;
            legendBar.style.alignItems = Align.Center;
            legendBar.style.marginTop = 10;
            frame.Add(legendBar);

            var legItems = new VisualElement();
            legItems.style.flexDirection = FlexDirection.Row;
            legItems.style.alignItems = Align.Center;
            AddLegendSwatch(legItems, Col3F, "3F 建筑");
            AddLegendSwatch(legItems, Col2F, "2F 建筑");
            AddLegendSwatch(legItems, Col1F, "1F 建筑");
            AddLegendSwatch(legItems, ColWarehouse, "仓库与车库");
            AddLegendSwatch(legItems, ColChurch, "地标教堂");
            legendBar.Add(legItems);

            legendBar.Add(MakeLabel("比例尺 0m ━━━ 100m ━━━ 200m  |  N ↑", 12, new Color(0.75f, 0.80f, 0.85f), true));
        }

        void AddPlaceLabel(string text, float wx, float wz)
        {
            Vector2 p = WorldToCanvasPx(wx, wz);
            var tag = new VisualElement();
            tag.style.position = Position.Absolute;
            tag.style.left = p.x - 54f;
            tag.style.top = p.y - 11f;
            tag.style.paddingLeft = 7; tag.style.paddingRight = 7;
            tag.style.paddingTop = 2; tag.style.paddingBottom = 2;
            tag.style.backgroundColor = new Color(0.05f, 0.07f, 0.10f, 0.78f);
            SetBorder(tag, 1, new Color(1f, 1f, 1f, 0.30f));
            tag.pickingMode = PickingMode.Ignore;
            tag.Add(MakeLabel(text, 11, Color.white, true));
            mapCanvasEl.Add(tag);
        }

        void AddLegendSwatch(VisualElement parent, Color col, string name)
        {
            var wrap = new VisualElement();
            wrap.style.flexDirection = FlexDirection.Row;
            wrap.style.alignItems = Align.Center;
            wrap.style.marginRight = 14;
            var box = new VisualElement();
            box.style.width = 12; box.style.height = 12;
            box.style.backgroundColor = col;
            SetBorder(box, 1, new Color(1f, 1f, 1f, 0.4f));
            box.style.marginRight = 5;
            wrap.Add(box);
            wrap.Add(MakeLabel(name, 12, new Color(0.86f, 0.90f, 0.94f), false));
            parent.Add(wrap);
        }

        void ClampPan()
        {
            float maxX = Mathf.Max(0f, BaseViewportW * (zoom - 1f) * 0.5f);
            float maxY = Mathf.Max(0f, BaseViewportH * (zoom - 1f) * 0.5f);
            panOffset.x = Mathf.Clamp(panOffset.x, -maxX, maxX);
            panOffset.y = Mathf.Clamp(panOffset.y, -maxY, maxY);
        }

        void ApplyCanvasTransform()
        {
            if (mapCanvasEl == null) return;
            float w = BaseViewportW * zoom;
            float h = BaseViewportH * zoom;
            mapCanvasEl.style.scale = new StyleScale(new Scale(new Vector3(zoom, zoom, 1f)));
            mapCanvasEl.style.left = (BaseViewportW - w) * 0.5f + panOffset.x + (w - BaseViewportW) * 0.5f;
            mapCanvasEl.style.top = (BaseViewportH - h) * 0.5f + panOffset.y + (h - BaseViewportH) * 0.5f;
            if (lblZoom != null) lblZoom.text = $"{zoom:0.0}x";
        }

        void UpdateDynamicMarkers()
        {
            // 1. 玩家位置与朝向
            var persp = MatchContext.PlayerPerspective;
            if (persp && playerMarkerEl != null)
            {
                Vector3 pos = persp.transform.position;
                Vector2 cp = WorldToCanvasPx(pos.x, pos.z);
                playerMarkerEl.style.left = cp.x - 10f;
                playerMarkerEl.style.top = cp.y - 10f;
                var activeCam = MatchContext.GetCamera();
                float yaw = activeCam ? activeCam.transform.eulerAngles.y : persp.transform.eulerAngles.y;
                playerMarkerEl.style.rotate = new StyleRotate(new Rotate(Angle.Degrees(yaw)));
            }

            // 2. 队友绿点（零 GC 读取 TeamComponent.AllActive）
            int usedAlly = 0;
            var teams = TeamComponent.AllActive;
            for (int i = 0; i < teams.Count && usedAlly < allyMarkers.Count; i++)
            {
                var tc = teams[i];
                if (!tc || tc.IsPlayer || tc.TeamId != 1) continue;
                var hc = tc.Health;
                if (hc && !hc.IsAlive) continue;
                Vector2 cp = WorldToCanvasPx(tc.transform.position.x, tc.transform.position.z);
                var dot = allyMarkers[usedAlly++];
                dot.style.display = DisplayStyle.Flex;
                dot.style.left = cp.x - 5f;
                dot.style.top = cp.y - 5f;
            }
            for (int i = usedAlly; i < allyMarkers.Count; i++)
                allyMarkers[i].style.display = DisplayStyle.None;

            // 3. 已移除载具“车”字标记，保持地图画面干净
            for (int i = 0; i < vehicleMarkers.Count; i++)
                vehicleMarkers[i].style.display = DisplayStyle.None;

            // 4. 航线图标（已移除空降阶段）
            if (flightLineEl != null) flightLineEl.style.display = DisplayStyle.None;
            if (planeIconEl != null) planeIconEl.style.display = DisplayStyle.None;

            // 5. 安全区白/蓝圈
            if (hasZone)
            {
                float pxPerM = BaseViewportW / (MapWorldMaxX - MapWorldMinX);
                PositionRing(safeWhiteRingEl, zoneStats.nextCenter, zoneStats.nextRadius * pxPerM);
                PositionRing(safeBlueRingEl, zoneStats.currentCenter, zoneStats.currentRadius * pxPerM);
            }
        }

        static void PositionRing(VisualElement ring, Vector2 worldXZ, float radiusPx)
        {
            if (ring == null) return;
            if (radiusPx < 2f) { ring.style.display = DisplayStyle.None; return; }
            Vector2 c = WorldToCanvasPx(worldXZ.x, worldXZ.y);
            ring.style.display = DisplayStyle.Flex;
            ring.style.width = radiusPx * 2f;
            ring.style.height = radiusPx * 2f;
            ring.style.left = c.x - radiusPx;
            ring.style.top = c.y - radiusPx;
            ring.style.borderTopLeftRadius = ring.style.borderTopRightRadius =
                ring.style.borderBottomLeftRadius = ring.style.borderBottomRightRadius = radiusPx;
        }

        static VisualElement MakeRingEl(Color col)
        {
            var r = new VisualElement();
            r.style.position = Position.Absolute;
            r.style.display = DisplayStyle.None;
            r.pickingMode = PickingMode.Ignore;
            SetBorder(r, 2f, col);
            return r;
        }

        VisualElement MakeMapBtn(string text, Action onClick, float w, float h)
        {
            var b = new VisualElement();
            b.style.width = w; b.style.height = h;
            b.style.backgroundColor = new Color(0.14f, 0.18f, 0.23f, 0.92f);
            SetBorder(b, 1, new Color(1f, 1f, 1f, 0.22f));
            b.style.alignItems = Align.Center;
            b.style.justifyContent = Justify.Center;
            b.Add(MakeLabel(text, 13, Color.white, true));
            b.RegisterCallback<ClickEvent>(_ => onClick?.Invoke());
            b.RegisterCallback<PointerEnterEvent>(_ => b.style.opacity = 0.85f);
            b.RegisterCallback<PointerLeaveEvent>(_ => b.style.opacity = 1f);
            return b;
        }

        Label MakeLabel(string txt, int size, Color col, bool bold)
        {
            var l = new Label(txt) { pickingMode = PickingMode.Ignore };
            if (sdfFont) l.style.unityFontDefinition = FontDefinition.FromSDFFont(sdfFont);
            l.style.fontSize = size;
            l.style.color = col;
            l.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            return l;
        }

        static void SetBorder(VisualElement ve, float w, Color c)
        {
            ve.style.borderLeftWidth = ve.style.borderRightWidth = ve.style.borderTopWidth = ve.style.borderBottomWidth = w;
            ve.style.borderLeftColor = ve.style.borderRightColor = ve.style.borderTopColor = ve.style.borderBottomColor = c;
        }
    }
}
