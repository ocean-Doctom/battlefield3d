using System.Collections.Generic;
using UnityEngine;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using Battlefield3D.Combat;
using Battlefield3D.Core;
using Battlefield3D.Match;

namespace Battlefield3D.UI
{
    /// <summary>
    /// 玩家阵亡界面（独立 UIDocument）：显示“您已阵亡”与本局数据，可选择观战存活队友或退出返回大厅。
    /// 观战时第三人称跟随队友，队友阵亡后自动切换下一位；全队覆没由 MatchManager 结算面板接管。
    /// </summary>
    [DefaultExecutionOrder(1000)]
    public class DeathScreenController : MonoBehaviour
    {
        public static DeathScreenController Instance { get; private set; }
        public static bool IsOpen => Instance && Instance.state != ViewState.Hidden;

        enum ViewState { Hidden, DeathPanel, Spectating }

        [SerializeField] float showDelay = 1.2f;
        [SerializeField] float followDistance = 4.6f;
        [SerializeField] float followHeight = 2.1f;

        static readonly Color Mint = new Color(0.098f, 0.961f, 0.573f);
        static readonly Color Danger = new Color(0.95f, 0.28f, 0.25f);
        static readonly Color CardBg = new Color(0.055f, 0.071f, 0.086f, 0.94f);
        static readonly Color CardLine = new Color(0.173f, 0.208f, 0.251f);
        static readonly Color TextDim = new Color(0.70f, 0.75f, 0.80f);

        ViewState state = ViewState.Hidden;
        HealthComponent playerHealth;
        float deadTimer;
        bool matchEnded;
        MatchStatsSnapshot lastStats;

        readonly List<TeamComponent> allies = new List<TeamComponent>(4);
        readonly RaycastHit[] spectateHitBuf = new RaycastHit[12];
        TeamComponent spectateTarget;
        HealthComponent spectateHealth;
        Vector3 camPos;
        bool camInit;
        float hpRefreshTimer;

        GameObject uiGo;
        PanelSettings panelSettings;
        PanelTextSettings textSettings;
        FontAsset sdfFont;
        VisualElement deathRoot;
        VisualElement spectateBar;
        Label statsLbl;
        Label squadLbl;
        Label spectateNameLbl;
        Label spectateHpLbl;
        Button spectateBtn;

        void Awake()
        {
            if (Instance && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        void Start()
        {
            BuildUi();
            if (MatchManager.Instance) MatchManager.Instance.OnMatchStatsUpdated += HandleStats;
        }

        void OnDestroy()
        {
            if (MatchManager.Instance) MatchManager.Instance.OnMatchStatsUpdated -= HandleStats;
            if (Instance == this) Instance = null;
            if (uiGo) Destroy(uiGo);
            if (panelSettings) Destroy(panelSettings);
            if (textSettings) Destroy(textSettings);
            if (sdfFont) Destroy(sdfFont);
        }

        void HandleStats(MatchStatsSnapshot s)
        {
            lastStats = s;
            if (s.matchEnded && !matchEnded)
            {
                matchEnded = true;
                SetState(ViewState.Hidden);
            }
        }

        void Update()
        {
            if (matchEnded || deathRoot == null) return;
            if (!playerHealth)
            {
                playerHealth = MatchContext.GetPlayerHealth();
                if (!playerHealth) return;
            }
            if (playerHealth.IsAlive)
            {
                deadTimer = 0f;
                if (state != ViewState.Hidden) SetState(ViewState.Hidden);
                return;
            }

            if (state == ViewState.Hidden)
            {
                deadTimer += Time.unscaledDeltaTime;
                if (deadTimer >= showDelay) SetState(ViewState.DeathPanel);
                return;
            }

            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;

            if (state == ViewState.DeathPanel)
            {
                hpRefreshTimer -= Time.unscaledDeltaTime;
                if (hpRefreshTimer <= 0f) RefreshDeathPanel();
            }
            else if (state == ViewState.Spectating)
            {
                if (!spectateTarget || !spectateHealth || !spectateHealth.IsAlive)
                {
                    if (!CycleTarget(1)) { SetState(ViewState.DeathPanel); return; }
                }
                hpRefreshTimer -= Time.unscaledDeltaTime;
                if (hpRefreshTimer <= 0f)
                {
                    hpRefreshTimer = 0.25f;
                    spectateHpLbl.text = $"生命值 {Mathf.CeilToInt(spectateHealth.CurrentHealth)}";
                }
            }
        }

        void LateUpdate()
        {
            if (state != ViewState.Spectating || !spectateTarget) return;
            var cam = MatchContext.GetCamera();
            if (!cam) return;

            Transform t = spectateTarget.transform;
            Vector3 pivot = t.position + Vector3.up * 1.55f;
            Vector3 back = -t.forward;
            back.y = 0f;
            if (back.sqrMagnitude < 1e-4f) back = Vector3.back;
            back.Normalize();
            Vector3 desired = t.position + back * followDistance + Vector3.up * followHeight;

            Vector3 dir = desired - pivot;
            float dist = dir.magnitude;
            if (dist > 0.01f)
            {
                int hits = Physics.RaycastNonAlloc(pivot, dir / dist, spectateHitBuf, dist, ~0, QueryTriggerInteraction.Ignore);
                float bestDist = dist;
                bool blocked = false;
                for (int i = 0; i < hits; i++)
                {
                    var col = spectateHitBuf[i].collider;
                    if (!col || col.transform.IsChildOf(t)) continue;
                    if (spectateHitBuf[i].distance < bestDist)
                    {
                        bestDist = spectateHitBuf[i].distance;
                        blocked = true;
                    }
                }
                if (blocked)
                    desired = pivot + dir / dist * Mathf.Max(0.6f, bestDist - 0.25f);
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            camPos = camInit ? Vector3.Lerp(camPos, desired, 1f - Mathf.Exp(-8f * dt)) : desired;
            camInit = true;
            cam.transform.position = camPos;
            cam.transform.rotation = Quaternion.LookRotation(pivot - camPos, Vector3.up);
        }

        // --- 公共接口（按钮 / 触屏可直接调用） ---

        public void StartSpectating()
        {
            if (CycleTarget(0)) SetState(ViewState.Spectating);
        }

        public void NextTarget() => CycleTarget(1);
        public void PreviousTarget() => CycleTarget(-1);

        public void ShowDeathPanel() => SetState(ViewState.DeathPanel);

        public void ExitToLobby()
        {
            if (MatchManager.Instance) MatchManager.Instance.ReturnToLobby();
            else
            {
                Time.timeScale = 1f;
                UnityEngine.SceneManagement.SceneManager.LoadScene("MainMenu");
            }
        }

        // --- 内部 ---

        void CollectAllies()
        {
            allies.Clear();
            var list = TeamComponent.AllActive;
            for (int i = 0; i < list.Count; i++)
            {
                var tc = list[i];
                if (!tc || tc.IsPlayer || tc.TeamId != 1) continue;
                var hc = tc.Health;
                if (hc && !hc.IsAlive) continue;
                allies.Add(tc);
            }
            allies.Sort((a, b) => a.MemberIndex.CompareTo(b.MemberIndex));
        }

        bool CycleTarget(int step)
        {
            CollectAllies();
            if (allies.Count == 0)
            {
                spectateTarget = null;
                spectateHealth = null;
                return false;
            }
            int idx = spectateTarget ? allies.IndexOf(spectateTarget) : -1;
            idx = idx < 0 ? 0 : ((idx + step) % allies.Count + allies.Count) % allies.Count;
            if (spectateTarget != allies[idx]) camInit = false;
            spectateTarget = allies[idx];
            spectateHealth = spectateTarget.Health;
            if (spectateNameLbl != null)
                spectateNameLbl.text = $"正在观战  {spectateTarget.DisplayName}   ({idx + 1}/{allies.Count})";
            hpRefreshTimer = 0f;
            return true;
        }

        void SetState(ViewState next)
        {
            state = next;
            if (deathRoot != null) deathRoot.style.display = next == ViewState.DeathPanel ? DisplayStyle.Flex : DisplayStyle.None;
            if (spectateBar != null) spectateBar.style.display = next == ViewState.Spectating ? DisplayStyle.Flex : DisplayStyle.None;
            if (next == ViewState.Hidden)
            {
                spectateTarget = null;
                spectateHealth = null;
            }
            if (next == ViewState.DeathPanel) RefreshDeathPanel();
        }

        void RefreshDeathPanel()
        {
            hpRefreshTimer = 0.5f;
            CollectAllies();
            if (spectateBtn != null)
            {
                bool any = allies.Count > 0;
                spectateBtn.SetEnabled(any);
                spectateBtn.style.opacity = any ? 1f : 0.35f;
            }
            if (squadLbl != null)
                squadLbl.text = allies.Count > 0 ? $"小队仍有 {allies.Count} 名队友存活" : "小队已无存活队友";
            if (statsLbl != null)
            {
                int sec = Mathf.FloorToInt(lastStats.elapsedTime);
                statsLbl.text = $"淘汰 {lastStats.playerKills}   ·   存活时间 {sec / 60:00}:{sec % 60:00}   ·   剩余 {lastStats.alivePlayers} 人";
            }
        }

        void BuildUi()
        {
            uiGo = new GameObject("DeathScreen_UIDocument");
            uiGo.transform.SetParent(transform, false);
            panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            panelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
            panelSettings.scale = 1f;
            panelSettings.sortingOrder = 110;
            textSettings = ScriptableObject.CreateInstance<PanelTextSettings>();
            panelSettings.textSettings = textSettings;
            sdfFont = GameFontProvider.CreateSdfFont(48);

            var doc = uiGo.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;
            var root = doc.rootVisualElement;
            root.style.position = Position.Absolute;
            root.style.left = 0; root.style.right = 0; root.style.top = 0; root.style.bottom = 0;
            root.pickingMode = PickingMode.Ignore;

            // 阵亡面板
            deathRoot = new VisualElement();
            deathRoot.style.position = Position.Absolute;
            deathRoot.style.left = 0; deathRoot.style.right = 0; deathRoot.style.top = 0; deathRoot.style.bottom = 0;
            deathRoot.style.backgroundColor = new Color(0.10f, 0.02f, 0.02f, 0.62f);
            deathRoot.style.alignItems = Align.Center;
            deathRoot.style.justifyContent = Justify.Center;
            root.Add(deathRoot);

            var card = new VisualElement();
            card.style.width = 500;
            card.style.backgroundColor = CardBg;
            card.style.borderLeftWidth = card.style.borderRightWidth = card.style.borderBottomWidth = 1;
            card.style.borderTopWidth = 3;
            card.style.borderLeftColor = card.style.borderRightColor = card.style.borderBottomColor = CardLine;
            card.style.borderTopColor = Danger;
            card.style.paddingLeft = card.style.paddingRight = 32;
            card.style.paddingTop = card.style.paddingBottom = 28;
            card.style.alignItems = Align.Center;
            deathRoot.Add(card);

            var title = MakeLabel("您已阵亡", 40, Danger, true);
            title.style.marginBottom = 10;
            card.Add(title);
            statsLbl = MakeLabel("", 16, TextDim, false);
            statsLbl.style.marginBottom = 6;
            card.Add(statsLbl);
            squadLbl = MakeLabel("", 16, Color.white, true);
            squadLbl.style.marginBottom = 22;
            card.Add(squadLbl);

            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignSelf = Align.Stretch;
            card.Add(row);
            spectateBtn = MakeButton("观战队友", StartSpectating, Mint, new Color(0.04f, 0.06f, 0.07f), 46, 18);
            spectateBtn.style.flexGrow = 1;
            spectateBtn.style.marginRight = 10;
            row.Add(spectateBtn);
            var exitBtn = MakeButton("退出", ExitToLobby, new Color(0.16f, 0.19f, 0.23f), Color.white, 46, 18);
            exitBtn.style.flexGrow = 1;
            row.Add(exitBtn);

            // 观战底栏
            spectateBar = new VisualElement();
            spectateBar.style.position = Position.Absolute;
            spectateBar.style.left = 0; spectateBar.style.right = 0; spectateBar.style.bottom = 36;
            spectateBar.style.alignItems = Align.Center;
            spectateBar.pickingMode = PickingMode.Ignore;
            root.Add(spectateBar);

            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.style.backgroundColor = CardBg;
            bar.style.borderTopWidth = 2;
            bar.style.borderTopColor = Mint;
            bar.style.paddingLeft = bar.style.paddingRight = 16;
            bar.style.paddingTop = bar.style.paddingBottom = 10;
            spectateBar.Add(bar);

            bar.Add(MakeButton("◀ 上一位", PreviousTarget, new Color(0.16f, 0.19f, 0.23f), Color.white, 36, 15));
            var info = new VisualElement();
            info.style.marginLeft = info.style.marginRight = 18;
            info.style.alignItems = Align.Center;
            info.style.minWidth = 260;
            spectateNameLbl = MakeLabel("", 18, Color.white, true);
            spectateHpLbl = MakeLabel("", 14, Mint, false);
            info.Add(spectateNameLbl);
            info.Add(spectateHpLbl);
            bar.Add(info);
            bar.Add(MakeButton("下一位 ▶", NextTarget, new Color(0.16f, 0.19f, 0.23f), Color.white, 36, 15));
            var barExit = MakeButton("退出", ExitToLobby, Danger, Color.white, 36, 15);
            barExit.style.marginLeft = 18;
            bar.Add(barExit);

            deathRoot.style.display = DisplayStyle.None;
            spectateBar.style.display = DisplayStyle.None;
        }

        Label MakeLabel(string txt, int size, Color col, bool bold)
        {
            var l = new Label(txt);
            if (sdfFont) l.style.unityFontDefinition = FontDefinition.FromSDFFont(sdfFont);
            l.style.fontSize = size;
            l.style.color = col;
            l.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            return l;
        }

        Button MakeButton(string txt, System.Action onClick, Color bg, Color fg, int height, int fontSize)
        {
            var b = new Button(onClick) { text = txt };
            if (sdfFont) b.style.unityFontDefinition = FontDefinition.FromSDFFont(sdfFont);
            b.style.height = height;
            b.style.minWidth = 96;
            b.style.backgroundColor = bg;
            b.style.color = fg;
            b.style.fontSize = fontSize;
            b.style.unityFontStyleAndWeight = FontStyle.Bold;
            b.style.borderLeftWidth = b.style.borderRightWidth = b.style.borderTopWidth = b.style.borderBottomWidth = 0;
            b.style.borderTopLeftRadius = b.style.borderTopRightRadius = b.style.borderBottomLeftRadius = b.style.borderBottomRightRadius = 3;
            return b;
        }
    }
}
