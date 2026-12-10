using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Battlefield3D.AI;
using Battlefield3D.Combat;
using Battlefield3D.Core;

namespace Battlefield3D.Match
{
    public struct StageProgressSnapshot
    {
        public int stageNumber;      // 1 ~ 5
        public int totalStages;      // 5
        public string stageTitle;
        public int enemiesRemaining;
        public int enemiesTotal;
        public bool allCleared;
        public VaultState vaultState;
        public float bombTimeRemaining;
        public float bombProgress;
        public bool isEnemyDefusing;
        public float defuseProgress;
        public float distanceToVault;
        public bool canPlantBomb;
    }

    /// <summary>
    /// 5 关分区制「爆破铁门 → 守卫拆弹攻防 → 夺取黄金钥匙」闯关管理器：
    /// - 从大厅主地图选中任意已解锁关卡（1~5）直接空降对应战区起点；
    /// - 每关通过炸开铁门并夺取黄金钥匙即刻解锁下一关并持久化保存（GameSettingsManager.UnlockStage），
    ///   后续关卡即使阵亡重试也绝不需要重打前面已通过的关卡！
    /// </summary>
    public class StageCampaignManager : MonoBehaviour
    {
        public static StageCampaignManager Instance { get; private set; }

        public const int TotalStages = GameSettingsManager.TotalCampaignStages; // 5

        struct StageConfig
        {
            public int stage;
            public string title;
            public Vector3 playerSpawn;
            public float playerYaw;
            public string vaultBuildingId;
            public Vector3 vaultLocalOffset;
            public float vaultLocalYaw;
            public Vector3 vaultPos;
            public float vaultYaw;
            public Vector3[] guards;
            public Vector3[] orbs;
            public Vector3[] medStations;
        }

        static readonly StageConfig[] Stages =
        {
            // 第 1 关 · 南侧院落（密室位于 B84 三层公寓一楼室内房间）
            new StageConfig
            {
                stage = 1, title = "第 1 关 · 南侧院落",
                playerSpawn = new Vector3(0f, 0f, -92f), playerYaw = 0f,
                vaultBuildingId = "B84", vaultLocalOffset = new Vector3(0f, 0f, -1.2f), vaultLocalYaw = 0f,
                vaultPos = new Vector3(-15f, 0f, -60.35f), vaultYaw = 180f,
                guards = new[] {
                    new Vector3(-16f, 0f, -60f), new Vector3(16f, 0f, -60f),
                    new Vector3(-34f, 0f, -72f), new Vector3(34f, 0f, -72f),
                    new Vector3(-24f, 0f, -46f), new Vector3(24f, 0f, -46f),
                    new Vector3(0f, 0f, -72f)
                },
                orbs = new[] {
                    new Vector3(0f, 0f, -84f), new Vector3(-26f, 0f, -80f), new Vector3(26f, 0f, -80f),
                    new Vector3(-42f, 0f, -56f), new Vector3(42f, 0f, -56f), new Vector3(0f, 0f, -64f)
                },
                medStations = new[] { new Vector3(-14f, 0f, -84f), new Vector3(22f, 0f, -62f) }
            },
            // 第 2 关 · 西侧民宅（密室位于 B59 二层民宅一楼室内房间）
            new StageConfig
            {
                stage = 2, title = "第 2 关 · 西侧民宅",
                playerSpawn = new Vector3(-84f, 0f, -46f), playerYaw = 0f,
                vaultBuildingId = "B59", vaultLocalOffset = new Vector3(0f, 0f, 0.4f), vaultLocalYaw = 180f,
                vaultPos = new Vector3(-82.85f, 0f, 4.17f), vaultYaw = 180f,
                guards = new[] {
                    new Vector3(-106f, 0f, 2f), new Vector3(-76f, 0f, 2f),
                    new Vector3(-114f, 0f, -18f), new Vector3(-68f, 0f, -20f),
                    new Vector3(-92f, 0f, -16f), new Vector3(-108f, 0f, 22f),
                    new Vector3(-74f, 0f, 22f), new Vector3(-56f, 0f, 4f)
                },
                orbs = new[] {
                    new Vector3(-84f, 0f, -34f), new Vector3(-104f, 0f, -26f), new Vector3(-66f, 0f, -26f),
                    new Vector3(-114f, 0f, 6f), new Vector3(-66f, 0f, 10f), new Vector3(-90f, 0f, -6f)
                },
                medStations = new[] { new Vector3(-76f, 0f, -36f), new Vector3(-108f, 0f, -10f) }
            },
            // 第 3 关 · 中心街区（密室位于 B25 射击馆一楼大厅内部）
            new StageConfig
            {
                stage = 3, title = "第 3 关 · 中心街区",
                playerSpawn = new Vector3(0f, 0f, -40f), playerYaw = 0f,
                vaultBuildingId = "B25", vaultLocalOffset = new Vector3(0f, 0f, -1.8f), vaultLocalYaw = 0f,
                vaultPos = new Vector3(15.32f, 0f, 15.9f), vaultYaw = 180f,
                guards = new[] {
                    new Vector3(-18f, 0f, 6f), new Vector3(18f, 0f, 6f),
                    new Vector3(-32f, 0f, -14f), new Vector3(32f, 0f, -14f),
                    new Vector3(0f, 0f, -12f), new Vector3(-22f, 0f, 26f),
                    new Vector3(22f, 0f, 26f), new Vector3(-40f, 0f, 12f),
                    new Vector3(40f, 0f, 12f)
                },
                orbs = new[] {
                    new Vector3(0f, 0f, -30f), new Vector3(-24f, 0f, -24f), new Vector3(24f, 0f, -24f),
                    new Vector3(-36f, 0f, 4f), new Vector3(36f, 0f, 4f), new Vector3(0f, 0f, -4f)
                },
                medStations = new[] { new Vector3(-16f, 0f, -30f), new Vector3(24f, 0f, -4f) }
            },
            // 第 4 关 · 东侧仓库（密室位于 B69 大仓库内部北端）
            new StageConfig
            {
                stage = 4, title = "第 4 关 · 东侧仓库",
                playerSpawn = new Vector3(84f, 0f, -42f), playerYaw = 0f,
                vaultBuildingId = "B69", vaultLocalOffset = new Vector3(0f, 0f, 4.5f), vaultLocalYaw = 180f,
                vaultPos = new Vector3(94f, 0f, 22.5f), vaultYaw = 180f,
                guards = new[] {
                    new Vector3(78f, 0f, 8f), new Vector3(114f, 0f, 8f),
                    new Vector3(68f, 0f, -14f), new Vector3(116f, 0f, -14f),
                    new Vector3(94f, 0f, -12f), new Vector3(82f, 0f, 28f),
                    new Vector3(112f, 0f, 28f), new Vector3(64f, 0f, 18f),
                    new Vector3(122f, 0f, 20f)
                },
                orbs = new[] {
                    new Vector3(84f, 0f, -30f), new Vector3(70f, 0f, -20f), new Vector3(108f, 0f, -20f),
                    new Vector3(74f, 0f, 12f), new Vector3(116f, 0f, 12f), new Vector3(96f, 0f, -4f)
                },
                medStations = new[] { new Vector3(74f, 0f, -32f), new Vector3(112f, 0f, -4f) }
            },
            // 第 5 关 · 北侧教堂高地（密室位于 B01 地标教堂内部圣坛）
            new StageConfig
            {
                stage = 5, title = "第 5 关 · 北侧教堂高地",
                playerSpawn = new Vector3(-14f, 0f, 42f), playerYaw = 0f,
                vaultBuildingId = "B01", vaultLocalOffset = new Vector3(0f, 0f, 2.5f), vaultLocalYaw = 180f,
                vaultPos = new Vector3(-16f, 0f, 102.35f), vaultYaw = 180f,
                guards = new[] {
                    new Vector3(-32f, 0f, 86f), new Vector3(4f, 0f, 86f),
                    new Vector3(-38f, 0f, 66f), new Vector3(12f, 0f, 66f),
                    new Vector3(-14f, 0f, 68f), new Vector3(-28f, 0f, 106f),
                    new Vector3(2f, 0f, 106f), new Vector3(-46f, 0f, 90f),
                    new Vector3(22f, 0f, 90f), new Vector3(-14f, 0f, 110f)
                },
                orbs = new[] {
                    new Vector3(-14f, 0f, 52f), new Vector3(-32f, 0f, 58f), new Vector3(6f, 0f, 58f),
                    new Vector3(-36f, 0f, 88f), new Vector3(10f, 0f, 88f), new Vector3(-14f, 0f, 78f)
                },
                medStations = new[] { new Vector3(-26f, 0f, 50f), new Vector3(8f, 0f, 76f) }
            }
        };

        // 盐线码头五关：同一套铁门 / 炸弹 / 钥匙，坐标落在集装箱港区的空车道上
        static readonly StageConfig[] PortStages =
        {
            new StageConfig
            {
                stage = 1, title = "第 1 关 · 南堆场",
                playerSpawn = new Vector3(0f, 0f, -16f), playerYaw = 0f,
                vaultPos = new Vector3(0f, 0f, 8f), vaultYaw = 180f,
                guards = new[] {
                    new Vector3(-6f, 0f, 2f), new Vector3(6f, 0f, 2f),
                    new Vector3(-8f, 0f, 14f), new Vector3(8f, 0f, 14f),
                    new Vector3(0f, 0f, 18f), new Vector3(-16f, 0f, -8f)
                },
                orbs = new[] {
                    new Vector3(-8f, 0f, -16f), new Vector3(8f, 0f, -14f), new Vector3(0f, 0f, -6f),
                    new Vector3(-18f, 0f, 4f), new Vector3(20f, 0f, 0f)
                },
                medStations = new[] { new Vector3(-4f, 0f, -16f), new Vector3(6f, 0f, 20f) }
            },
            new StageConfig
            {
                stage = 2, title = "第 2 关 · 西侧货棚",
                playerSpawn = new Vector3(-18f, 0f, 8f), playerYaw = -90f,
                vaultPos = new Vector3(-30f, 0f, 26f), vaultYaw = 90f,
                guards = new[] {
                    new Vector3(-24f, 0f, 20f), new Vector3(-24f, 0f, 32f),
                    new Vector3(-36f, 0f, 26f), new Vector3(-16f, 0f, 22f),
                    new Vector3(-16f, 0f, 32f), new Vector3(-28f, 0f, 14f)
                },
                orbs = new[] {
                    new Vector3(-20f, 0f, 14f), new Vector3(-24f, 0f, 4f), new Vector3(-36f, 0f, 2f),
                    new Vector3(-12f, 0f, 22f), new Vector3(-32f, 0f, 36f)
                },
                medStations = new[] { new Vector3(-18f, 0f, 16f), new Vector3(-34f, 0f, 32f) }
            },
            new StageConfig
            {
                stage = 3, title = "第 3 关 · 码头前沿",
                playerSpawn = new Vector3(0f, 0f, 28f), playerYaw = 0f,
                vaultPos = new Vector3(4f, 0f, 42f), vaultYaw = 180f,
                guards = new[] {
                    new Vector3(-6f, 0f, 36f), new Vector3(12f, 0f, 36f),
                    new Vector3(-8f, 0f, 44f), new Vector3(12f, 0f, 46f),
                    new Vector3(0f, 0f, 34f), new Vector3(8f, 0f, 30f)
                },
                orbs = new[] {
                    new Vector3(-4f, 0f, 30f), new Vector3(10f, 0f, 32f), new Vector3(-12f, 0f, 40f),
                    new Vector3(16f, 0f, 40f), new Vector3(0f, 0f, 46f)
                },
                medStations = new[] { new Vector3(-8f, 0f, 30f), new Vector3(14f, 0f, 44f) }
            },
            new StageConfig
            {
                stage = 4, title = "第 4 关 · 东侧吊机",
                playerSpawn = new Vector3(22f, 0f, 4f), playerYaw = 0f,
                vaultPos = new Vector3(26f, 0f, 28f), vaultYaw = 180f,
                guards = new[] {
                    new Vector3(20f, 0f, 16f), new Vector3(30f, 0f, 16f),
                    new Vector3(18f, 0f, 28f), new Vector3(32f, 0f, 34f),
                    new Vector3(24f, 0f, 36f), new Vector3(16f, 0f, 8f)
                },
                orbs = new[] {
                    new Vector3(22f, 0f, 10f), new Vector3(28f, 0f, 18f), new Vector3(16f, 0f, 24f),
                    new Vector3(30f, 0f, 36f), new Vector3(20f, 0f, -4f)
                },
                medStations = new[] { new Vector3(18f, 0f, 6f), new Vector3(28f, 0f, 36f) }
            },
            new StageConfig
            {
                stage = 5, title = "第 5 关 · 北岸船梯",
                playerSpawn = new Vector3(0f, 0f, 34f), playerYaw = 0f,
                vaultPos = new Vector3(-8f, 0f, 46f), vaultYaw = 0f,
                guards = new[] {
                    new Vector3(-14f, 0f, 40f), new Vector3(-2f, 0f, 40f),
                    new Vector3(-16f, 0f, 48f), new Vector3(2f, 0f, 46f),
                    new Vector3(-8f, 0f, 36f), new Vector3(8f, 0f, 44f),
                    new Vector3(-20f, 0f, 36f)
                },
                orbs = new[] {
                    new Vector3(-4f, 0f, 36f), new Vector3(-16f, 0f, 34f), new Vector3(6f, 0f, 40f),
                    new Vector3(-12f, 0f, 46f), new Vector3(4f, 0f, 48f)
                },
                medStations = new[] { new Vector3(2f, 0f, 34f), new Vector3(-16f, 0f, 44f) }
            }
        };

        StageConfig activeCfg;

        GameObject botPrefab;
        Terrain terrain;
        Transform stagePropsRoot;
        VaultObjective activeVault;

        int currentStage = 1;
        int stageTotalEnemies;
        int totalKills;
        bool campaignFinished;
        bool spawnedReinforcementsThisPlant;

        readonly List<HealthComponent> activeStageEnemies = new List<HealthComponent>();
        readonly List<BotAIController> activeStageBots = new List<BotAIController>();

        public event Action<StageProgressSnapshot> OnStageProgressChanged;
        public event Action<string> OnStageBanner;
        public event Action<bool> OnCampaignEnded;

        public int CurrentStage => currentStage;
        public int TotalKills => totalKills;
        public VaultObjective ActiveVault => activeVault;

        public void Initialize(GameObject enemyBotPrefab)
        {
            botPrefab = enemyBotPrefab;
            terrain = MatchContext.GetTerrain();
            BattleAudioManager.EnsureInstance();
            BuildingDoorInstaller.EnsureInstalled();
            var settings = GameSettingsManager.EnsureInstance();
            int startStage = Mathf.Clamp(settings.SelectedStage, 1, TotalStages);
            BeginStage(startStage, teleportPlayer: true);
        }

        public bool TryPlantBombOnActiveVault()
        {
            return activeVault && activeVault.TryPlantBomb();
        }

        void Awake()
        {
            if (Instance && Instance != this) { Destroy(this); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            ClearStageEntities();
        }

        void Update()
        {
            if (campaignFinished) return;

            var playerTr = MatchContext.PlayerTransform;

            // 支持 PC [F] 键快速安装炸弹（移动端由底部“安装炸弹”大按钮直接触发）
            if (activeVault && activeVault.State == VaultState.Locked
                && playerTr && activeVault.CanPlayerPlant(playerTr.position)
                && InputRouter.Current.GetInteractDown())
            {
                activeVault.TryPlantBomb();
            }

            int alive = 0;
            for (int i = activeStageEnemies.Count - 1; i >= 0; i--)
            {
                var hc = activeStageEnemies[i];
                if (hc && hc.IsAlive) alive++;
            }

            BroadcastProgress(alive, playerTr);
        }

        void BeginStage(int stageNumber, bool teleportPlayer)
        {
            ClearStageEntities();

            currentStage = Mathf.Clamp(stageNumber, 1, TotalStages);
            bool port = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "SaltlineTerminal";
            var cfg = port ? PortStages[currentStage - 1] : Stages[currentStage - 1];
            activeCfg = cfg;
            spawnedReinforcementsThisPlant = false;
            stagePropsRoot = new GameObject($"CampaignStage_{currentStage}_Props").transform;

            if (teleportPlayer && BattlefieldGame.Instance)
            {
                Vector3 sp = SampleGround(cfg.playerSpawn);
                sp.y += 0.08f;
                BattlefieldGame.Instance.TeleportPlayerToGround(sp, cfg.playerYaw);
            }

            // 在目标建筑一楼室内房间生成本关 3D 装甲铁门与门内黄金钥匙
            SpawnStageVault(cfg);

            // 生成本关能量球与医疗补给装置
            for (int i = 0; i < cfg.orbs.Length; i++)
            {
                bool med = (i & 1) == 1;
                EnergyOrb.Spawn(SampleGround(cfg.orbs[i]),
                    med ? EnergyOrb.SupplyKind.Medkit : EnergyOrb.SupplyKind.Ammo,
                    med ? 1f : 180f, stagePropsRoot);
            }
            for (int i = 0; i < cfg.medStations.Length; i++)
                MedSupplyStation.Spawn(SampleGround(cfg.medStations[i]), stagePropsRoot);

            // 生成本关看守士兵
            SpawnEnemyWave(cfg.guards, currentStage + 1, false);
            OnStageBanner?.Invoke(port
                ? $"{cfg.title} — 去金色光柱安装炸弹，守住铁门，拿走钥匙"
                : $"{cfg.title} — 前往金色光柱所在建筑，进入室内房间炸开铁门夺取钥匙！");
        }

        void ClearStageEntities()
        {
            if (stagePropsRoot) Destroy(stagePropsRoot.gameObject);
            stagePropsRoot = null;
            activeVault = null;
            for (int i = 0; i < activeStageBots.Count; i++)
                if (activeStageBots[i]) Destroy(activeStageBots[i].gameObject);
            activeStageBots.Clear();
            activeStageEnemies.Clear();
        }

        void SpawnStageVault(StageConfig cfg)
        {
            Vector3 gPos;
            float yawDeg = cfg.vaultYaw;

            Transform targetBld = FindBuildingTransform(cfg.vaultBuildingId);
            if (targetBld)
            {
                Vector3 roomPos = targetBld.TransformPoint(cfg.vaultLocalOffset);
                gPos = SampleInteriorFloor(roomPos, targetBld.position.y);
                yawDeg = targetBld.eulerAngles.y + cfg.vaultLocalYaw;
            }
            else
            {
                gPos = SampleGround(cfg.vaultPos);
            }

            activeVault = VaultObjective.Spawn(gPos, yawDeg, stagePropsRoot, compactIndoor: true);
            BuildingDoorInstaller.RemoveDoorsNear(activeVault.transform.position, 2.2f);
            BuildingDoorInstaller.RemoveDoorsNear(activeVault.GateFrontWorld, 1.8f);

            activeVault.OnBombPlanted += HandleBombPlanted;
            activeVault.OnBombDefused += HandleBombDefused;
            activeVault.OnGateBreached += HandleGateBreached;
            activeVault.OnKeyCollected += HandleKeyCollected;
        }

        static Transform FindBuildingTransform(string buildingId)
        {
            if (string.IsNullOrEmpty(buildingId)) return null;
            var town = GameObject.Find("TownMap");
            if (!town) return null;
            return town.transform.Find(buildingId);
        }

        Vector3 SampleInteriorFloor(Vector3 p, float buildingBaseY)
        {
            // 从一楼室内净空高度（约 +2.3m）向下射线，精准落在一楼室内地板上，避免误落到二楼或屋顶
            float startY = buildingBaseY + 2.35f;
            if (Physics.Raycast(new Vector3(p.x, startY, p.z), Vector3.down, out RaycastHit hit, 5.5f, ~0, QueryTriggerInteraction.Ignore))
                return new Vector3(p.x, hit.point.y + 0.02f, p.z);
            float terrainY = terrain ? terrain.transform.position.y + terrain.SampleHeight(p) : buildingBaseY;
            return new Vector3(p.x, Mathf.Max(buildingBaseY, terrainY) + 0.02f, p.z);
        }

        void HandleBombPlanted()
        {
            if (!activeVault) return;
            Vector3 bombPos = activeVault.GateFrontWorld;

            int aliveCount = 0;
            for (int i = 0; i < activeStageBots.Count; i++)
            {
                var bot = activeStageBots[i];
                if (bot && bot.Health && bot.Health.IsAlive)
                {
                    aliveCount++;
                    bot.SetPriorityObjective(bombPos, true);
                }
            }

            // 若安包前守卫所剩无几，增援 3 名拆弹守卫保证攻防刺激感
            if (!spawnedReinforcementsThisPlant && aliveCount < 4)
            {
                spawnedReinforcementsThisPlant = true;
                Vector3[] reinforceOffsets =
                {
                    new Vector3(-24f, 0f, -14f),
                    new Vector3( 24f, 0f, -14f),
                    new Vector3(  0f, 0f, -30f)
                };
                Vector3[] spawnPts = new Vector3[reinforceOffsets.Length];
                for (int i = 0; i < reinforceOffsets.Length; i++)
                    spawnPts[i] = bombPos + reinforceOffsets[i];
                SpawnEnemyWave(spawnPts, currentStage + 1, true);
            }

            OnStageBanner?.Invoke("炸弹已安装！守卫正全速赶来拆弹，死守铁门 25 秒！");
        }

        void HandleBombDefused()
        {
            for (int i = 0; i < activeStageBots.Count; i++)
                if (activeStageBots[i]) activeStageBots[i].SetPriorityObjective(Vector3.zero, false);
            OnStageBanner?.Invoke("警告：炸弹已被守卫拆除！清掉守卫后重新安装炸弹！");
        }

        void HandleGateBreached()
        {
            for (int i = 0; i < activeStageBots.Count; i++)
                if (activeStageBots[i]) activeStageBots[i].SetPriorityObjective(Vector3.zero, false);
            OnStageBanner?.Invoke("铁门已炸开！快走入铁门拿走黄金钥匙！");
        }

        void HandleKeyCollected()
        {
            var settings = GameSettingsManager.EnsureInstance();

            if (currentStage < TotalStages)
            {
                int nextStage = currentStage + 1;
                // 永久解锁下一关，即使在下一关失败也不必重打前面关卡
                settings.UnlockStage(nextStage);
                settings.SelectStage(nextStage);
                OnStageBanner?.Invoke($"第 {currentStage} 关钥匙到手！已永久解锁第 {nextStage} 关！");
                BeginStage(nextStage, teleportPlayer: true);
            }
            else
            {
                CompleteCampaign();
            }
        }

        void CompleteCampaign()
        {
            campaignFinished = true;
            BroadcastProgress(0, MatchContext.PlayerTransform);
            OnStageBanner?.Invoke("全部 5 关钥匙集齐 · 行动大获全胜！");
            OnCampaignEnded?.Invoke(true);
        }

        void SpawnEnemyWave(Vector3[] points, int teamId, bool rushBombImmediately)
        {
            if (!rushBombImmediately) stageTotalEnemies = 0;
            if (!botPrefab) return;
            Vector3 bombPos = activeVault ? activeVault.GateFrontWorld : Vector3.zero;

            for (int i = 0; i < points.Length; i++)
            {
                Vector3 pos = SampleNavPos(points[i]);
                var go = Instantiate(botPrefab, pos, Quaternion.identity);
                go.name = $"Stage{currentStage}_Guard_{activeStageBots.Count + 1}";

                var ai = go.GetComponent<BotAIController>();
                if (ai)
                {
                    ai.Initialize(teamId, activeStageBots.Count + 1, $"第{currentStage}关守卫#{activeStageBots.Count + 1}", null, pos);
                    if (rushBombImmediately && activeVault)
                        ai.SetPriorityObjective(bombPos, true);
                    activeStageBots.Add(ai);
                }

                var hc = go.GetComponent<HealthComponent>();
                if (hc)
                {
                    hc.OnDied += () => { totalKills++; };
                    activeStageEnemies.Add(hc);
                    stageTotalEnemies++;
                }
            }
        }

        void BroadcastProgress(int alive, Transform playerTr)
        {
            VaultState vs = activeVault ? activeVault.State : VaultState.Locked;
            float dist = 0f;
            if (activeVault && playerTr)
            {
                Vector3 target = vs == VaultState.GateBreached ? activeVault.KeyWorldPos : activeVault.GateFrontWorld;
                Vector3 d = target - playerTr.position;
                d.y = 0f;
                dist = d.magnitude;
            }

            string title = string.IsNullOrEmpty(activeCfg.title)
                ? Stages[Mathf.Clamp(currentStage - 1, 0, Stages.Length - 1)].title
                : activeCfg.title;
            OnStageProgressChanged?.Invoke(new StageProgressSnapshot
            {
                stageNumber = currentStage,
                totalStages = TotalStages,
                stageTitle = title,
                enemiesRemaining = alive,
                enemiesTotal = stageTotalEnemies,
                allCleared = campaignFinished,
                vaultState = vs,
                bombTimeRemaining = activeVault ? activeVault.BombTimeRemaining : 0f,
                bombProgress = activeVault ? activeVault.BombProgress : 0f,
                isEnemyDefusing = activeVault && activeVault.IsEnemyDefusing,
                defuseProgress = activeVault ? activeVault.DefuseProgress : 0f,
                distanceToVault = dist,
                canPlantBomb = activeVault && playerTr && activeVault.CanPlayerPlant(playerTr.position)
            });
        }

        Vector3 SampleGround(Vector3 p)
        {
            float y = terrain ? terrain.transform.position.y + terrain.SampleHeight(p) : 1.5f;
            if (Physics.Raycast(new Vector3(p.x, y + 6f, p.z), Vector3.down, out RaycastHit hit, 14f, ~0, QueryTriggerInteraction.Ignore))
                y = hit.point.y;
            return new Vector3(p.x, y + 0.02f, p.z);
        }

        Vector3 SampleNavPos(Vector3 raw)
        {
            Vector3 g = SampleGround(raw);
            if (activeVault) activeVault.PushOutOfVault(ref g, 1.2f);
            if (NavMesh.SamplePosition(g, out NavMeshHit hit, 14f, NavMesh.AllAreas))
            {
                Vector3 p = hit.position;
                if (activeVault && activeVault.PushOutOfVault(ref p, 1.2f))
                {
                    if (NavMesh.SamplePosition(p, out NavMeshHit hit2, 8f, NavMesh.AllAreas))
                        return hit2.position;
                }
                return p;
            }
            return g;
        }
    }
}
