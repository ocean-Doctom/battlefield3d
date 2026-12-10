using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TextCore.Text;
using UnityEngine.UIElements;
using Battlefield3D.AI;
using Battlefield3D.Combat;
using Battlefield3D.Core;

namespace Battlefield3D.Match
{
    public struct MatchStatsSnapshot
    {
        public int alivePlayers;
        public int aliveTeams;
        public int playerKills;
        public float elapsedTime;
        public bool matchEnded;
        public bool playerVictory;
    }

    /// <summary>
    /// 战局生命周期管理器：
    /// - 加载预烘焙 NavMeshData，按 GameSettingsManager 生成 4 人玩家小队 + N 支敌方 4 人小队
    /// - 实时统计存活人数、队伍数并通过公开事件 OnMatchStatsUpdated 推送给现有 HUD
    /// - 胜负条件触发时弹出独立硬核战术结算面板（行动成功 / 行动失败）并提供返回大厅按钮
    /// </summary>
    public class MatchManager : MonoBehaviour
    {
        public static MatchManager Instance { get; private set; }

        [Header("资产引用")]
        [SerializeField] GameObject botPrefab;
        [SerializeField] NavMeshData prebakedNavMesh;
        [SerializeField] string mainMenuSceneName = "MainMenu";

        NavMeshDataInstance navInstance;
        readonly List<TeamComponent> spawnedParticipants = new List<TeamComponent>();
        readonly HashSet<int> aliveTeamScratch = new HashSet<int>();

        float elapsedTime;
        int playerKills;
        bool matchEnded;
        bool victory;

        // 独立全屏结算面板（不修改既有战斗 HUD）
        GameObject resultUiGo;
        PanelSettings resultPanelSettings;
        PanelTextSettings resultTextSettings;
        FontAsset resultSdfFont;

        public event Action<MatchStatsSnapshot> OnMatchStatsUpdated;

        void Awake()
        {
            Instance = this;
            MatchContext.Clear();
            InputRouter.EnsureInstance();
            if (prebakedNavMesh)
                navInstance = NavMesh.AddNavMeshData(prebakedNavMesh);
            if (!PauseMenuController.Instance && !GetComponent<PauseMenuController>())
                gameObject.AddComponent<PauseMenuController>();
            if (!GetComponent<TacticalFullMap>())
                gameObject.AddComponent<TacticalFullMap>();
            if (!GetComponent<VehicleSpawner>())
                gameObject.AddComponent<VehicleSpawner>();
            if (!GetComponent<StageCampaignManager>())
                gameObject.AddComponent<StageCampaignManager>();
            if (!GetComponent<Battlefield3D.UI.ActionSkillHud>())
                gameObject.AddComponent<Battlefield3D.UI.ActionSkillHud>();
            if (!GetComponent<Battlefield3D.UI.MobileTouchOverlay>())
                gameObject.AddComponent<Battlefield3D.UI.MobileTouchOverlay>();
            if (!GetComponent<Battlefield3D.UI.DeathScreenController>())
                gameObject.AddComponent<Battlefield3D.UI.DeathScreenController>();

            // 闯关模式：仅禁用 SafeZoneController 组件本身（严禁 SetActive(false) 整个 MatchSystems 节点！）
            foreach (var sz in FindObjectsByType<SafeZoneController>(FindObjectsSortMode.None))
            {
                if (sz) sz.enabled = false;
            }
        }

        void OnDestroy()
        {
            if (navInstance.valid) navInstance.Remove();
            if (resultUiGo) Destroy(resultUiGo);
            if (resultPanelSettings) Destroy(resultPanelSettings);
            if (resultTextSettings) Destroy(resultTextSettings);
            if (resultSdfFont) Destroy(resultSdfFont);
        }

        void Start()
        {
            var settings = GameSettingsManager.EnsureInstance();
            ApplyPlayerSettings(settings);

            // 启动两关制闯关流程（不再按吃鸡缩圈/空降刷全图敌队）
            var campaign = GetComponent<StageCampaignManager>();
            if (campaign)
            {
                campaign.OnCampaignEnded += victoryFlag => { if (!matchEnded) EndMatch(victoryFlag); };
                campaign.Initialize(botPrefab);
            }
            BroadcastStats();
        }

        void Update()
        {
            if (matchEnded) return;
            elapsedTime += Time.deltaTime;
            var stage = StageCampaignManager.Instance;
            if (stage)
            {
                playerKills = stage.TotalKills;
                var hc = MatchContext.GetPlayerHealth();
                if (hc && !hc.IsAlive)
                    EndMatch(false);
                return;
            }
            EvaluateMatchState();
        }

        void ApplyPlayerSettings(GameSettingsManager settings)
        {
            var persp = FindFirstObjectByType<PerspectiveController>();
            if (persp)
                persp.SetPerspective(settings.DefaultPerspective == PerspectiveMode.ThirdPerson);

            var wc = FindFirstObjectByType<WeaponController>();
            if (wc && !wc.StartUnarmed && settings.SelectedPrimaryWeapon)
                wc.ApplyPreselectedPrimaryWeapon(settings.SelectedPrimaryWeapon);

            if (persp)
            {
                var hc = persp.GetComponent<HealthComponent>() ?? persp.gameObject.AddComponent<HealthComponent>();
                hc.ConfigureAsPlayer();

                // 闯关模式：挂载四形态共享能量武器与蜂医自疗控制器
                if (!persp.GetComponent<CombatFormController>())
                    persp.gameObject.AddComponent<CombatFormController>();

                MatchContext.RegisterPlayer(persp);
                MatchContext.RegisterTerrain(FindAnyObjectByType<Terrain>());
                var team = persp.GetComponent<TeamComponent>() ?? persp.gameObject.AddComponent<TeamComponent>();
                team.Configure(1, 1, settings.PlayerName, true);
                if (!spawnedParticipants.Contains(team)) spawnedParticipants.Add(team);

                // 玩家默认第一人称出击（具体关卡出生点由 StageCampaignManager 按所选关卡传送）
                persp.SetPerspective(false);
            }
        }

        void SpawnSquads(GameSettingsManager settings)
        {
            if (!botPrefab)
            {
                Debug.LogWarning("[MatchManager] 未配置 Bot_Soldier.prefab，跳过人机小队生成。");
                return;
            }

            var terrain = FindFirstObjectByType<Terrain>();
            var playerPersp = FindFirstObjectByType<PerspectiveController>();
            Transform playerTr = playerPersp ? playerPersp.transform : null;
            Vector3 playerBase = playerTr ? playerTr.position : new Vector3(0f, 1.5f, -108f);

            // 1. 生成玩家小队 3 名 AI 队友（TeamID = 1, MemberIndex = 2~4）
            Vector3[] allyOffsets =
            {
                new Vector3(-4.5f, 0f, -3.5f),
                new Vector3( 4.5f, 0f, -3.5f),
                new Vector3( 0.0f, 0f, -7.0f)
            };
            for (int i = 0; i < 3; i++)
            {
                string nameLabel = i < settings.MatchedTeammates.Count ? settings.MatchedTeammates[i] : $"队友-0{i + 2}";
                Vector3 pos = SampleSpawnPosition(playerBase + allyOffsets[i], terrain);
                SpawnBot(1, i + 2, nameLabel, pos, playerTr, playerBase);
            }

            // 2. 生成 N 支敌方 4 人小队（分布在中心街区、东侧仓库、西侧民宅、北侧教堂高地等）
            Vector3[] enemyAnchors =
            {
                new Vector3( 120f, 1.5f,   8f),  // 东侧仓库区
                new Vector3(-115f, 1.5f,  15f),  // 西侧民宅区
                new Vector3( -14f, 9.0f,  96f),  // 北侧教堂高地
                new Vector3(   0f, 1.5f,   8f),  // 中心十字街区
                new Vector3(  48f, 1.5f, -72f)   // 南侧院落东区
            };

            int enemySquads = Mathf.Clamp(settings.EnemySquadCount, 1, enemyAnchors.Length);
            for (int s = 0; s < enemySquads; s++)
            {
                int teamId = 2 + s;
                Vector3 anchor = enemyAnchors[s];
                float squadJitter = UnityEngine.Random.Range(-20f, 10f);
                for (int m = 0; m < 4; m++)
                {
                    float ang = m * 90f * Mathf.Deg2Rad;
                    Vector3 offset = new Vector3(Mathf.Cos(ang) * 5.5f, 0f, Mathf.Sin(ang) * 5.5f);
                    Vector3 pos = SampleSpawnPosition(anchor + offset, terrain);
                    SpawnBot(teamId, m + 1, $"敌军-{teamId}小队#{m + 1}", pos, null, anchor);
                }
            }
        }

        GameObject SpawnBot(int teamId, int memberIdx, string label, Vector3 pos, Transform followTr, Vector3 patrolAnchor)
        {
            var go = Instantiate(botPrefab, pos, Quaternion.identity);
            go.name = $"Bot_T{teamId}_M{memberIdx}";

            var ai = go.GetComponent<BotAIController>();
            if (ai) ai.Initialize(teamId, memberIdx, label, followTr, patrolAnchor);

            var tc = go.GetComponent<TeamComponent>();
            if (tc && !spawnedParticipants.Contains(tc)) spawnedParticipants.Add(tc);

            var hc = go.GetComponent<HealthComponent>();
            if (hc && teamId >= 2)
                hc.OnDied += () => { playerKills++; };
            return go;
        }

        Vector3 SampleSpawnPosition(Vector3 rawPos, Terrain terrain)
        {
            if (terrain)
                rawPos.y = terrain.transform.position.y + terrain.SampleHeight(rawPos);
            if (NavMesh.SamplePosition(rawPos, out NavMeshHit hit, 14f, NavMesh.AllAreas))
                return hit.position;
            return rawPos;
        }

        void EvaluateMatchState()
        {
            int aliveCount = 0;
            bool playerTeamAlive = false;
            bool anyEnemyAlive = false;
            aliveTeamScratch.Clear();

            for (int i = spawnedParticipants.Count - 1; i >= 0; i--)
            {
                var tc = spawnedParticipants[i];
                if (!tc) continue;
                var hc = tc.Health;
                bool alive = hc ? hc.IsAlive : tc.gameObject.activeInHierarchy;
                if (!alive) continue;

                aliveCount++;
                aliveTeamScratch.Add(tc.TeamId);
                if (tc.TeamId == 1) playerTeamAlive = true;
                else anyEnemyAlive = true;
            }

            BroadcastStats(aliveCount, aliveTeamScratch.Count);

            if (spawnedParticipants.Count <= 1) return;

            if (!anyEnemyAlive)
                EndMatch(true);
            else if (!playerTeamAlive)
                EndMatch(false);
        }

        void BroadcastStats(int alivePlayers = -1, int aliveTeams = -1)
        {
            if (alivePlayers < 0)
            {
                alivePlayers = spawnedParticipants.Count;
                aliveTeams = Mathf.Max(1, GameSettingsManager.EnsureInstance().EnemySquadCount + 1);
            }

            OnMatchStatsUpdated?.Invoke(new MatchStatsSnapshot
            {
                alivePlayers = alivePlayers,
                aliveTeams = aliveTeams,
                playerKills = playerKills,
                elapsedTime = elapsedTime,
                matchEnded = matchEnded,
                playerVictory = victory
            });
        }

        void EndMatch(bool isVictory)
        {
            matchEnded = true;
            victory = isVictory;
            BroadcastStats();
            Time.timeScale = 0f;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            ShowResultOverlay(isVictory);
        }

        void ShowResultOverlay(bool isVictory)
        {
            resultUiGo = new GameObject("MatchResult_UIDocument");
            resultPanelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            resultPanelSettings.scaleMode = PanelScaleMode.ConstantPixelSize;
            resultPanelSettings.scale = 1f;
            resultPanelSettings.sortingOrder = 120;
            resultTextSettings = ScriptableObject.CreateInstance<PanelTextSettings>();
            resultPanelSettings.textSettings = resultTextSettings;

            resultSdfFont = GameFontProvider.CreateSdfFont(48);

            var doc = resultUiGo.AddComponent<UIDocument>();
            doc.panelSettings = resultPanelSettings;

            var root = doc.rootVisualElement;
            root.style.position = Position.Absolute;
            root.style.left = 0; root.style.right = 0; root.style.top = 0; root.style.bottom = 0;
            root.style.backgroundColor = new Color(0.03f, 0.04f, 0.06f, 0.78f);
            root.style.alignItems = Align.Center;
            root.style.justifyContent = Justify.Center;

            Color mint = new Color(0.098f, 0.961f, 0.573f); // #19F592
            Color accent = isVictory ? mint : new Color(0.95f, 0.28f, 0.25f);

            var card = new VisualElement();
            card.style.width = 480;
            card.style.backgroundColor = new Color(0.055f, 0.071f, 0.086f, 0.94f); // #0E1216
            card.style.borderLeftWidth = card.style.borderRightWidth = card.style.borderBottomWidth = 1;
            card.style.borderTopWidth = 3;
            card.style.borderLeftColor = card.style.borderRightColor = card.style.borderBottomColor = new Color(0.173f, 0.208f, 0.251f); // #2C3540
            card.style.borderTopColor = accent;
            card.style.paddingLeft = card.style.paddingRight = 32;
            card.style.paddingTop = card.style.paddingBottom = 28;
            root.Add(card);

            var title = MakeLabel(isVictory ? "行动成功 · 战术胜利" : "行动失败 · 小队淘汰", 28, accent, true);
            title.style.marginBottom = 18;
            card.Add(title);

            int sec = Mathf.FloorToInt(elapsedTime);
            card.Add(MakeStatRow("本局淘汰", playerKills.ToString()));
            card.Add(MakeStatRow("存活时间", $"{sec / 60:00}:{sec % 60:00}"));
            card.Add(MakeStatRow("小队状态", isVictory ? "全歼敌方特战小队" : "小队全员阵亡"));

            var btn = new Button(ReturnToLobby) { text = "返回大厅" };
            if (resultSdfFont) btn.style.unityFontDefinition = FontDefinition.FromSDFFont(resultSdfFont);
            btn.style.height = 46;
            btn.style.marginTop = 22;
            btn.style.backgroundColor = mint;
            btn.style.color = new Color(0.05f, 0.07f, 0.08f);
            btn.style.fontSize = 18;
            btn.style.unityFontStyleAndWeight = FontStyle.Bold;
            btn.style.borderLeftWidth = btn.style.borderRightWidth = btn.style.borderTopWidth = btn.style.borderBottomWidth = 0;
            card.Add(btn);
        }

        VisualElement MakeStatRow(string k, string v)
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.justifyContent = Justify.SpaceBetween;
            row.style.paddingTop = row.style.paddingBottom = 8;
            row.style.borderBottomWidth = 1;
            row.style.borderBottomColor = new Color(0.173f, 0.208f, 0.251f, 0.6f);
            row.Add(MakeLabel(k, 16, new Color(0.70f, 0.75f, 0.80f), false));
            row.Add(MakeLabel(v, 18, Color.white, true));
            return row;
        }

        Label MakeLabel(string txt, int size, Color col, bool bold)
        {
            var l = new Label(txt);
            if (resultSdfFont) l.style.unityFontDefinition = FontDefinition.FromSDFFont(resultSdfFont);
            l.style.fontSize = size;
            l.style.color = col;
            l.style.unityFontStyleAndWeight = bold ? FontStyle.Bold : FontStyle.Normal;
            return l;
        }

        public void ReturnToLobby()
        {
            Time.timeScale = 1f;
            UnityEngine.Cursor.lockState = CursorLockMode.None;
            UnityEngine.Cursor.visible = true;
            SceneManager.LoadScene(mainMenuSceneName);
        }
    }
}
