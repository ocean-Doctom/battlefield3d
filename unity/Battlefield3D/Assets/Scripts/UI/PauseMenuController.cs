using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using Battlefield3D.Combat;
using Battlefield3D.Core;

namespace Battlefield3D.Match
{
    /// <summary>
    /// 局内 Esc / P 暂停、设置与退出游戏菜单（独立 UI Toolkit 弹窗，不修改既有战斗 HUD 布局）。
    /// 全自绘 VisualElement 控件（不依赖 ThemeStyleSheet），设置实时同步持久化到 GameSettingsManager。
    /// </summary>
    public class PauseMenuController : MonoBehaviour
    {
        public static PauseMenuController Instance { get; private set; }

        static readonly Color BgDark = new Color(0.055f, 0.071f, 0.086f, 0.95f);
        static readonly Color BgRow = new Color(0.09f, 0.115f, 0.145f, 0.95f);
        static readonly Color BorderCold = new Color(0.173f, 0.208f, 0.251f, 1f);
        static readonly Color MintAccent = new Color(0.098f, 0.961f, 0.573f, 1f);
        static readonly Color TextMuted = new Color(0.68f, 0.74f, 0.80f, 1f);

        [SerializeField] string mainMenuSceneName = "MainMenu";

        GameObject uiGo;
        PanelSettings panelSettings;
        PanelTextSettings textSettings;
        FontAsset sdfFont;
        VisualElement overlay;
        VisualElement settingsBlock;

        Label lblSensVal;
        Label lblVolVal;
        Label lblMobileState;
        VisualElement mobileToggleBtn;
        VisualElement[] qualityBtns;

        bool isPaused;
        bool showSettings;
        bool wasCursorLocked;
        int resumeGraceFrames;

        public bool IsPaused => isPaused;

        // --- 跨平台公共接口 ---

        public void TogglePause() => SetPaused(!isPaused);

        public void SetPaused(bool paused)
        {
            if (isPaused == paused) return;
            isPaused = paused;
            showSettings = false;
            if (settingsBlock != null) settingsBlock.style.display = DisplayStyle.None;
            if (overlay != null) overlay.style.display = isPaused ? DisplayStyle.Flex : DisplayStyle.None;

            Time.timeScale = isPaused ? 0f : 1f;
            UnityEngine.Cursor.lockState = isPaused ? CursorLockMode.None : CursorLockMode.Locked;
            UnityEngine.Cursor.visible = isPaused;
            if (!isPaused) resumeGraceFrames = 4;
            RefreshSettingsLabels();
        }

        void Awake()
        {
            if (Instance && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
        }

        void Start()
        {
            BuildUi();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Time.timeScale = 1f;
            if (uiGo) Destroy(uiGo);
            if (panelSettings) Destroy(panelSettings);
            if (textSettings) Destroy(textSettings);
            if (sdfFont) Destroy(sdfFont);
        }

        void Update()
        {
            if (SceneManager.GetActiveScene().name == mainMenuSceneName) return;

            if (resumeGraceFrames > 0)
            {
                resumeGraceFrames--;
                wasCursorLocked = UnityEngine.Cursor.lockState == CursorLockMode.Locked;
                return;
            }

            bool otherOverlayOpen = MatchContext.IsFullMapOpen;

            bool keyPressed = InputRouter.Current.GetPauseToggleDown();

            // Unity Editor 中首次按 Esc 会被编辑器拦截用于解锁鼠标，此处自动捕获该解锁事件并呼出暂停菜单
            bool editorEscUnlock = !isPaused && !otherOverlayOpen && wasCursorLocked
                && UnityEngine.Cursor.lockState != CursorLockMode.Locked;

            wasCursorLocked = UnityEngine.Cursor.lockState == CursorLockMode.Locked;

            if (otherOverlayOpen) return;

            if (keyPressed || editorEscUnlock)
                TogglePause();
        }

        void BuildUi()
        {
            var settings = GameSettingsManager.EnsureInstance();

            uiGo = new GameObject("PauseMenu_UIDocument");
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
            panelSettings.sortingOrder = 120;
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
            overlay.style.backgroundColor = new Color(0.02f, 0.03f, 0.05f, 0.74f);
            overlay.style.alignItems = Align.Center;
            overlay.style.justifyContent = Justify.Center;
            overlay.style.display = DisplayStyle.None;
            root.Add(overlay);

            var card = new VisualElement();
            card.style.width = 430;
            card.style.backgroundColor = BgDark;
            SetBorder(card, 1, BorderCold);
            card.style.borderTopWidth = 3;
            card.style.borderTopColor = MintAccent;
            card.style.paddingLeft = card.style.paddingRight = 26;
            card.style.paddingTop = card.style.paddingBottom = 22;
            overlay.Add(card);

            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.justifyContent = Justify.SpaceBetween;
            header.style.alignItems = Align.Center;
            header.style.marginBottom = 16;
            header.Add(MakeLabel("战术行动暂停", 22, Color.white, true));
            header.Add(MakeLabel("[Esc / P]", 13, TextMuted, false));
            card.Add(header);

            card.Add(MakeActionBtn("继续游戏", () => SetPaused(false), MintAccent, new Color(0.04f, 0.06f, 0.07f)));
            card.Add(MakeActionBtn("系统设置", ToggleSettingsBlock, new Color(0.11f, 0.14f, 0.18f), Color.white));

            // 折叠式设置区域（全自绘按钮，同步保存到 GameSettingsManager）
            settingsBlock = new VisualElement();
            settingsBlock.style.marginTop = 4;
            settingsBlock.style.marginBottom = 10;
            settingsBlock.style.paddingLeft = settingsBlock.style.paddingRight = 12;
            settingsBlock.style.paddingTop = settingsBlock.style.paddingBottom = 10;
            settingsBlock.style.backgroundColor = BgRow;
            SetBorder(settingsBlock, 1, BorderCold);
            settingsBlock.style.display = DisplayStyle.None;
            card.Add(settingsBlock);

            settingsBlock.Add(MakeStepperRow("镜头灵敏度", out lblSensVal,
                () => { settings.SetLookSensitivity(settings.LookSensitivity - 0.1f); RefreshSettingsLabels(); },
                () => { settings.SetLookSensitivity(settings.LookSensitivity + 0.1f); RefreshSettingsLabels(); }));

            settingsBlock.Add(MakeStepperRow("主音量", out lblVolVal,
                () => { settings.SetMasterVolume(settings.MasterVolume - 0.1f); RefreshSettingsLabels(); },
                () => { settings.SetMasterVolume(settings.MasterVolume + 0.1f); RefreshSettingsLabels(); }));

            // 触屏模式开关行
            var touchRow = new VisualElement();
            touchRow.style.flexDirection = FlexDirection.Row;
            touchRow.style.justifyContent = Justify.SpaceBetween;
            touchRow.style.alignItems = Align.Center;
            touchRow.style.marginTop = 8;
            touchRow.Add(MakeLabel("安卓触屏模式", 13, Color.white, false));
            mobileToggleBtn = MakeSmallBtn("关闭", () =>
            {
                settings.SetMobileTouchEnabled(!settings.IsMobileTouchEnabled);
                RefreshSettingsLabels();
            }, 84, 26, out lblMobileState);
            touchRow.Add(mobileToggleBtn);
            settingsBlock.Add(touchRow);

            // 画质等级行
            var qRow = new VisualElement();
            qRow.style.flexDirection = FlexDirection.Row;
            qRow.style.justifyContent = Justify.SpaceBetween;
            qRow.style.marginTop = 10;
            settingsBlock.Add(qRow);
            string[] qLabels = { "低画质", "中画质", "高画质" };
            qualityBtns = new VisualElement[3];
            for (int i = 0; i < 3; i++)
            {
                int q = i;
                qualityBtns[i] = MakeSmallBtn(qLabels[i], () =>
                {
                    settings.SetQualityLevel(q);
                    RefreshSettingsLabels();
                }, 108, 28, out _);
                qRow.Add(qualityBtns[i]);
            }

            card.Add(MakeActionBtn("返回大厅", ReturnToLobby, new Color(0.11f, 0.14f, 0.18f), Color.white));
            card.Add(MakeActionBtn("退出游戏", QuitGame, new Color(0.36f, 0.12f, 0.12f), new Color(1f, 0.78f, 0.76f)));

            RefreshSettingsLabels();
        }

        void RefreshSettingsLabels()
        {
            var settings = GameSettingsManager.EnsureInstance();
            if (lblSensVal != null) lblSensVal.text = settings.LookSensitivity.ToString("0.0");
            if (lblVolVal != null) lblVolVal.text = Mathf.RoundToInt(settings.MasterVolume * 100f) + "%";
            if (lblMobileState != null) lblMobileState.text = settings.IsMobileTouchEnabled ? "已开启" : "已关闭";
            if (mobileToggleBtn != null)
                mobileToggleBtn.style.backgroundColor = settings.IsMobileTouchEnabled
                    ? new Color(0.09f, 0.45f, 0.28f)
                    : new Color(0.14f, 0.17f, 0.22f);

            if (qualityBtns != null)
            {
                for (int i = 0; i < qualityBtns.Length; i++)
                {
                    if (qualityBtns[i] == null) continue;
                    bool sel = settings.QualityLevel == i;
                    qualityBtns[i].style.backgroundColor = sel
                        ? new Color(0.09f, 0.45f, 0.28f)
                        : new Color(0.14f, 0.17f, 0.22f);
                    SetBorder(qualityBtns[i], 1, sel ? MintAccent : BorderCold);
                }
            }
        }

        void ToggleSettingsBlock()
        {
            showSettings = !showSettings;
            if (settingsBlock != null)
                settingsBlock.style.display = showSettings ? DisplayStyle.Flex : DisplayStyle.None;
            if (showSettings) RefreshSettingsLabels();
        }

        void ReturnToLobby()
        {
            isPaused = false;
            Time.timeScale = 1f;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            SceneManager.LoadScene(mainMenuSceneName);
        }

        void QuitGame()
        {
            isPaused = false;
            Time.timeScale = 1f;
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        VisualElement MakeStepperRow(string title, out Label valueLbl, System.Action onMinus, System.Action onPlus)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 8;

            row.Add(MakeLabel(title, 13, Color.white, false));

            var ctrl = new VisualElement();
            ctrl.style.flexDirection = FlexDirection.Row;
            ctrl.style.alignItems = Align.Center;
            row.Add(ctrl);

            ctrl.Add(MakeSmallBtn("-", onMinus, 30, 26, out _));
            valueLbl = MakeLabel("1.0", 13, MintAccent, true);
            valueLbl.style.width = 48;
            valueLbl.style.unityTextAlign = TextAnchor.MiddleCenter;
            ctrl.Add(valueLbl);
            ctrl.Add(MakeSmallBtn("+", onPlus, 30, 26, out _));

            return row;
        }

        VisualElement MakeActionBtn(string text, System.Action onClick, Color bg, Color fg)
        {
            var btn = new VisualElement();
            btn.style.height = 42;
            btn.style.marginBottom = 8;
            btn.style.backgroundColor = bg;
            btn.style.alignItems = Align.Center;
            btn.style.justifyContent = Justify.Center;
            SetBorder(btn, 1, bg == MintAccent ? MintAccent : BorderCold);
            btn.Add(MakeLabel(text, 15, fg, true));
            btn.RegisterCallback<ClickEvent>(_ => onClick?.Invoke());
            btn.RegisterCallback<PointerEnterEvent>(_ => btn.style.opacity = 0.88f);
            btn.RegisterCallback<PointerLeaveEvent>(_ => btn.style.opacity = 1f);
            return btn;
        }

        VisualElement MakeSmallBtn(string text, System.Action onClick, float w, float h, out Label lbl)
        {
            var btn = new VisualElement();
            btn.style.width = w;
            btn.style.height = h;
            btn.style.backgroundColor = new Color(0.14f, 0.17f, 0.22f);
            btn.style.alignItems = Align.Center;
            btn.style.justifyContent = Justify.Center;
            SetBorder(btn, 1, BorderCold);
            lbl = MakeLabel(text, 13, Color.white, true);
            btn.Add(lbl);
            btn.RegisterCallback<ClickEvent>(_ => onClick?.Invoke());
            btn.RegisterCallback<PointerEnterEvent>(_ => btn.style.opacity = 0.85f);
            btn.RegisterCallback<PointerLeaveEvent>(_ => btn.style.opacity = 1f);
            return btn;
        }

        Label MakeLabel(string txt, int size, Color col, bool bold)
        {
            var l = new Label(txt);
            if (sdfFont) l.style.unityFontDefinition = FontDefinition.FromSDFFont(sdfFont);
            l.style.fontSize = size;
            l.style.color = col;
            l.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            l.pickingMode = PickingMode.Ignore;
            return l;
        }

        static void SetBorder(VisualElement ve, float w, Color c)
        {
            ve.style.borderLeftWidth = ve.style.borderRightWidth = ve.style.borderTopWidth = ve.style.borderBottomWidth = w;
            ve.style.borderLeftColor = ve.style.borderRightColor = ve.style.borderTopColor = ve.style.borderBottomColor = c;
        }
    }
}
