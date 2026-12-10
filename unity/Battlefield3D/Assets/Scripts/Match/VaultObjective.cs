using System;
using UnityEngine;
using UnityEngine.AI;
using Battlefield3D.Combat;
using Battlefield3D.Core;

namespace Battlefield3D.Match
{
    public enum VaultState
    {
        Locked,       // 铁门关闭，等待玩家靠近安装炸弹
        BombArmed,    // 炸弹已安装，倒计时中，守卫会冲过来拆弹
        GateBreached, // 铁门已炸开，等待玩家进入拿到钥匙
        KeyCollected  // 钥匙已到手，本关通关
    }

    /// <summary>
    /// 闯关核心目标点：装甲铁门 + C4 定时炸弹 + 守卫拆弹判定 + 门内黄金钥匙。
    /// - 玩家靠近铁门（<= 3.8m）按 [F] 或点触屏“安装炸弹”按钮安放定时炸弹；
    /// - 炸弹倒计时期间（默认 25 秒）所有本关守卫会冲向炸弹尝试拆除（拆弹耗时 4.5 秒）；
    /// - 守卫成功拆弹则炸弹失效需重新安装；倒计时归零则引爆铁门，露出门内黄金钥匙；
    /// - 玩家走入铁门触碰黄金钥匙即刻拿到钥匙通关！
    /// </summary>
    public class VaultObjective : MonoBehaviour
    {
        public const float InteractRange = 3.8f;
        public const float DefuseRange = 2.9f;
        public const float KeyPickupRange = 2.2f;
        public const float BombDuration = 25f;
        public const float DefuseDuration = 4.5f;

        VaultState state = VaultState.Locked;
        float bombTimer;
        float defuseTimer;
        float nextBeepTime;
        float nextDefuseWarnTime;
        bool enemyDefusingNow;

        float vaultHalfW = 2.15f;
        float vaultHalfD = 2.0f;
        float vaultHeight = 3.4f;
        float wallThick = 0.35f;

        Transform gateRoot;
        Collider gateCollider;
        NavMeshObstacle sealedVaultObstacle;
        GameObject bombVisual;
        Renderer bombLedRenderer;
        Transform keyVisual;
        GameObject beaconBeam;
        Vector3 bombAnchorWorld;
        Vector3 gateFrontWorld;
        Vector3 keyWorldPos;

        public VaultState State => state;
        public float BombTimeRemaining => bombTimer;
        public float BombProgress => state == VaultState.BombArmed ? Mathf.Clamp01(1f - bombTimer / BombDuration) : 0f;
        public bool IsEnemyDefusing => enemyDefusingNow;
        public float DefuseProgress => Mathf.Clamp01(defuseTimer / DefuseDuration);
        public Vector3 GateFrontWorld => gateFrontWorld;
        public Vector3 KeyWorldPos => keyWorldPos;

        public event Action OnBombPlanted;
        public event Action OnBombDefused;
        public event Action OnGateBreached;
        public event Action OnKeyCollected;

        public bool CanPlayerPlant(Vector3 playerPos)
        {
            if (state != VaultState.Locked) return false;
            Vector3 d = playerPos - bombAnchorWorld;
            d.y = 0f;
            return d.sqrMagnitude <= InteractRange * InteractRange;
        }

        public static VaultObjective Spawn(Vector3 groundPos, float yawDeg, Transform parent, bool compactIndoor = false)
        {
            var go = new GameObject("VaultObjective_IronGate");
            if (parent) go.transform.SetParent(parent, false);
            go.transform.position = groundPos;
            go.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            var vo = go.AddComponent<VaultObjective>();
            if (compactIndoor)
            {
                vo.vaultHalfW = 1.48f;
                vo.vaultHalfD = 1.38f;
                vo.vaultHeight = 2.68f;
                vo.wallThick = 0.24f;
            }
            vo.BuildVisuals();
            return vo;
        }

        void BuildVisuals()
        {
            var sh = Shader.Find("Standard") ?? Shader.Find("Unlit/Color");

            Material concreteMat = MakeMat(sh, new Color(0.28f, 0.30f, 0.33f), 0.05f, 0.05f);
            Material ironMat = MakeMat(sh, new Color(0.18f, 0.21f, 0.25f), 0.08f, 0.35f);
            Material hazardMat = MakeMat(sh, new Color(0.95f, 0.72f, 0.12f), 0.08f, 0.1f);
            Material goldMat = MakeMat(sh, new Color(1.0f, 0.84f, 0.18f), 0.08f, 0.65f);
            if (goldMat.HasProperty("_EmissionColor"))
            {
                goldMat.EnableKeyword("_EMISSION");
                goldMat.SetColor("_EmissionColor", new Color(0.95f, 0.72f, 0.10f) * 1.1f);
            }

            float wFull = vaultHalfW * 2f + wallThick;
            float dFull = vaultHalfD * 2f + wallThick;
            float hMid = vaultHeight * 0.5f;
            float doorW = vaultHalfW * 2f - wallThick * 0.6f;
            float doorH = vaultHeight - 0.28f;

            // 1. 保险库掩体外壳（左/右/后/顶 4 面实体墙，使用 BoxCollider + NavMeshObstacle 实时雕刻阻挡 AI 穿墙）
            CreateBox("Vault_BackWall", new Vector3(0f, hMid, -vaultHalfD), new Vector3(wFull, vaultHeight, wallThick), concreteMat, true, carveNav: true);
            CreateBox("Vault_LeftWall", new Vector3(-vaultHalfW, hMid, 0f), new Vector3(wallThick, vaultHeight, dFull), concreteMat, true, carveNav: true);
            CreateBox("Vault_RightWall", new Vector3(vaultHalfW, hMid, 0f), new Vector3(wallThick, vaultHeight, dFull), concreteMat, true, carveNav: true);
            CreateBox("Vault_Roof", new Vector3(0f, vaultHeight + 0.14f, 0f), new Vector3(wFull + 0.15f, 0.28f, dFull + 0.2f), concreteMat, true, carveNav: false);
            // 门框警示条
            CreateBox("Vault_TopHazard", new Vector3(0f, vaultHeight - 0.12f, vaultHalfD + 0.02f), new Vector3(wFull - 0.2f, 0.20f, 0.10f), hazardMat, false);

            // 1b. 铁门未爆破前的整室 NavMesh 封锁体（确保任意士兵无法穿过铁门或进入密室内部）
            var sealedNavGo = new GameObject("SealedVaultNavBlocker");
            sealedNavGo.transform.SetParent(transform, false);
            sealedNavGo.transform.localPosition = new Vector3(0f, hMid, 0f);
            sealedVaultObstacle = sealedNavGo.AddComponent<NavMeshObstacle>();
            sealedVaultObstacle.shape = NavMeshObstacleShape.Box;
            sealedVaultObstacle.center = Vector3.zero;
            sealedVaultObstacle.size = new Vector3(wFull + 0.12f, vaultHeight + 0.1f, dFull + 0.18f);
            sealedVaultObstacle.carving = true;
            sealedVaultObstacle.carveOnlyStationary = false;
            sealedVaultObstacle.carvingTimeToStationary = 0f;
            sealedVaultObstacle.carvingMoveThreshold = 0.05f;

            // 2. 重型铁门（可被炸药爆破摧毁）
            var gateGo = new GameObject("IronGate_Door");
            gateGo.transform.SetParent(transform, false);
            gateGo.transform.localPosition = new Vector3(0f, doorH * 0.5f, vaultHalfD - 0.04f);
            gateRoot = gateGo.transform;

            var doorCol = gateGo.AddComponent<BoxCollider>();
            doorCol.size = new Vector3(doorW, doorH, 0.28f);
            gateCollider = doorCol;

            // 铁门主门板 + 竖向钢筋栅栏 + 中央锁具
            CreateChildBox(gateRoot, "DoorPanel", new Vector3(0f, 0f, 0f), new Vector3(doorW - 0.05f, doorH - 0.04f, 0.14f), ironMat);
            int barHalf = vaultHalfW < 1.8f ? 2 : 3;
            float barStep = (doorW - 0.5f) / Mathf.Max(1, barHalf * 2);
            for (int i = -barHalf; i <= barHalf; i++)
                CreateChildBox(gateRoot, $"Bar_{i}", new Vector3(i * barStep, 0f, 0.09f), new Vector3(0.08f, doorH - 0.08f, 0.07f), hazardMat);
            CreateChildBox(gateRoot, "CrossBeamTop", new Vector3(0f, doorH * 0.30f, 0.10f), new Vector3(doorW - 0.1f, 0.14f, 0.09f), ironMat);
            CreateChildBox(gateRoot, "CrossBeamBot", new Vector3(0f, -doorH * 0.30f, 0.10f), new Vector3(doorW - 0.1f, 0.14f, 0.09f), ironMat);
            CreateChildBox(gateRoot, "LockCore", new Vector3(0f, 0f, 0.13f), new Vector3(0.46f, 0.46f, 0.11f), hazardMat);

            // 3. C4 定时炸弹模型（安装前隐藏）
            bombVisual = new GameObject("C4_Bomb");
            bombVisual.transform.SetParent(gateRoot, false);
            bombVisual.transform.localPosition = new Vector3(0f, -0.15f, 0.24f);
            Material c4Mat = MakeMat(sh, new Color(0.15f, 0.18f, 0.14f), 0.08f, 0.1f);
            CreateChildBox(bombVisual.transform, "C4_Pack", Vector3.zero, new Vector3(0.38f, 0.26f, 0.12f), c4Mat);
            var led = CreateChildBox(bombVisual.transform, "C4_Led", new Vector3(0f, 0.04f, 0.07f), new Vector3(0.12f, 0.08f, 0.04f), MakeMat(sh, Color.red, 0.05f, 0f));
            bombLedRenderer = led.GetComponent<Renderer>();
            if (bombLedRenderer && bombLedRenderer.sharedMaterial.HasProperty("_EmissionColor"))
            {
                bombLedRenderer.sharedMaterial.EnableKeyword("_EMISSION");
                bombLedRenderer.sharedMaterial.SetColor("_EmissionColor", Color.red * 2.2f);
            }
            bombVisual.SetActive(false);

            // 4. 铁门内的底座 + 悬浮旋转黄金钥匙
            CreateBox("KeyPedestal", new Vector3(0f, 0.45f, -0.35f), new Vector3(0.75f, 0.9f, 0.75f), ironMat, false);
            var keyGo = new GameObject("GoldenKey");
            keyGo.transform.SetParent(transform, false);
            keyGo.transform.localPosition = new Vector3(0f, 1.35f, -0.35f);
            keyVisual = keyGo.transform;
            // 钥匙造型：头部圆环（方块组合）+ 钥匙柄 + 两道钥匙齿
            CreateChildBox(keyVisual, "KeyBowTop", new Vector3(-0.32f, 0.18f, 0f), new Vector3(0.36f, 0.08f, 0.08f), goldMat);
            CreateChildBox(keyVisual, "KeyBowBot", new Vector3(-0.32f, -0.18f, 0f), new Vector3(0.36f, 0.08f, 0.08f), goldMat);
            CreateChildBox(keyVisual, "KeyBowL", new Vector3(-0.48f, 0f, 0f), new Vector3(0.08f, 0.36f, 0.08f), goldMat);
            CreateChildBox(keyVisual, "KeyBowR", new Vector3(-0.16f, 0f, 0f), new Vector3(0.08f, 0.36f, 0.08f), goldMat);
            CreateChildBox(keyVisual, "KeyShaft", new Vector3(0.22f, 0f, 0f), new Vector3(0.72f, 0.10f, 0.08f), goldMat);
            CreateChildBox(keyVisual, "KeyTooth1", new Vector3(0.42f, -0.14f, 0f), new Vector3(0.09f, 0.20f, 0.08f), goldMat);
            CreateChildBox(keyVisual, "KeyTooth2", new Vector3(0.55f, -0.12f, 0f), new Vector3(0.09f, 0.16f, 0.08f), goldMat);

            // 5. 冲天金色战术信标光柱（全图清晰可见铁门位置，杜绝迷路）
            beaconBeam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beaconBeam.name = "VaultBeaconBeam";
            Destroy(beaconBeam.GetComponent<Collider>());
            beaconBeam.transform.SetParent(transform, false);
            beaconBeam.transform.localPosition = new Vector3(0f, 22f, 0f);
            beaconBeam.transform.localScale = new Vector3(0.55f, 22f, 0.55f);
            var br = beaconBeam.GetComponent<Renderer>();
            if (br)
            {
                var bm = new Material(sh);
                bm.color = new Color(1f, 0.82f, 0.18f, 0.24f);
                bm.SetFloat("_Mode", 3f);
                bm.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                bm.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                bm.SetInt("_ZWrite", 0);
                bm.EnableKeyword("_ALPHABLEND_ON");
                bm.renderQueue = 3000;
                br.sharedMaterial = bm;
                br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            bombAnchorWorld = transform.TransformPoint(new Vector3(0f, 0.5f, vaultHalfD + 0.32f));
            // 守卫拆弹集结点设在铁门外侧干净可行走区域（在雕刻边界外，且在 2.9m 拆弹判定范围内）
            gateFrontWorld = transform.TransformPoint(new Vector3(0f, 0.5f, vaultHalfD + 0.85f));
            keyWorldPos = keyVisual.position;
        }

        public bool TryPlantBomb()
        {
            if (state != VaultState.Locked) return false;
            var playerTr = MatchContext.PlayerTransform;
            if (!playerTr || !CanPlayerPlant(playerTr.position)) return false;

            state = VaultState.BombArmed;
            bombTimer = BombDuration;
            defuseTimer = 0f;
            nextBeepTime = Time.time + 0.6f;
            nextDefuseWarnTime = 0f;
            enemyDefusingNow = false;
            if (bombVisual) bombVisual.SetActive(true);
            BattleAudioManager.PlayBombPlant();
            OnBombPlanted?.Invoke();
            return true;
        }

        void Update()
        {
            // 钥匙悬浮旋转动画
            if (keyVisual && state != VaultState.KeyCollected)
            {
                keyVisual.Rotate(0f, 95f * Time.deltaTime, 0f, Space.World);
                Vector3 lp = keyVisual.localPosition;
                lp.y = 1.35f + Mathf.Sin(Time.time * 3.2f) * 0.12f;
                keyVisual.localPosition = lp;
            }

            if (state == VaultState.BombArmed)
                TickBombArmed(Time.deltaTime);
            else if (state == VaultState.GateBreached)
                TickKeyPickup();
        }

        void LateUpdate()
        {
            // 硬性防穿模兜底：即使在 NavMesh 雕刻首帧或多人推挤时，也杜绝士兵穿过铁门或密室墙体
            var allTeams = TeamComponent.AllActive;
            for (int i = 0; i < allTeams.Count; i++)
            {
                var tc = allTeams[i];
                if (!tc || tc.IsPlayer) continue;
                var hc = tc.Health;
                if (hc && !hc.IsAlive) continue;

                Vector3 pos = tc.transform.position;
                if (PushOutOfVault(ref pos, 0.52f))
                {
                    var nav = tc.NavAgent;
                    if (nav && nav.enabled && nav.isOnNavMesh)
                        nav.Warp(pos);
                    else
                        tc.transform.position = pos;
                }
            }
        }

        /// <summary>
        /// 将落入铁门（关闭时整室封锁）或密室三面墙体内的坐标沿最短穿透轴推出（零 GC）。
        /// </summary>
        public bool PushOutOfVault(ref Vector3 worldPos, float margin = 0.55f)
        {
            Vector3 local = transform.InverseTransformPoint(worldPos);
            if (local.y < -1.5f || local.y > 4.5f) return false;

            bool pushed = false;
            float hw = vaultHalfW + wallThick * 0.5f;
            float hd = vaultHalfD + wallThick * 0.5f;
            if (state == VaultState.Locked || state == VaultState.BombArmed)
            {
                // 铁门关闭期间：整个密室及铁门区域严禁进入
                pushed = PushOutOfBoxXZ(ref local, -hw - margin, hw + margin, -hd - margin, hd + margin);
            }
            else
            {
                // 铁门已炸开：正面可进入，左/右/后三面实墙继续严格阻挡
                pushed |= PushOutOfBoxXZ(ref local, -hw - margin, hw + margin, -hd - margin, -vaultHalfD + wallThick * 0.5f + margin); // BackWall
                pushed |= PushOutOfBoxXZ(ref local, -hw - margin, -vaultHalfW + wallThick * 0.5f + margin, -hd - margin, hd + margin); // LeftWall
                pushed |= PushOutOfBoxXZ(ref local, vaultHalfW - wallThick * 0.5f - margin, hw + margin, -hd - margin, hd + margin);  // RightWall
            }

            if (!pushed) return false;

            float origY = worldPos.y;
            Vector3 resolved = transform.TransformPoint(local);
            resolved.y = origY;
            worldPos = resolved;
            return true;
        }

        static bool PushOutOfBoxXZ(ref Vector3 local, float minX, float maxX, float minZ, float maxZ)
        {
            if (local.x <= minX || local.x >= maxX || local.z <= minZ || local.z >= maxZ)
                return false;

            float dLeft = local.x - minX;
            float dRight = maxX - local.x;
            float dBack = local.z - minZ;
            float dFront = maxZ - local.z;

            float minD = dLeft;
            int axis = 0;
            if (dRight < minD) { minD = dRight; axis = 1; }
            if (dBack < minD) { minD = dBack; axis = 2; }
            if (dFront < minD) { axis = 3; }

            switch (axis)
            {
                case 0: local.x = minX - 0.02f; break;
                case 1: local.x = maxX + 0.02f; break;
                case 2: local.z = minZ - 0.02f; break;
                default: local.z = maxZ + 0.02f; break;
            }
            return true;
        }

        void TickBombArmed(float dt)
        {
            // 检查是否有敌方守卫在炸弹旁拆弹（零 GC 遍历 TeamComponent.AllActive）
            bool anyDefusing = false;
            var allTeams = TeamComponent.AllActive;
            float defSq = DefuseRange * DefuseRange;
            for (int i = 0; i < allTeams.Count; i++)
            {
                var tc = allTeams[i];
                if (!tc || tc.IsPlayer || tc.TeamId == 1) continue;
                var hc = tc.Health;
                if (!hc || !hc.IsAlive) continue;
                Vector3 d = tc.transform.position - bombAnchorWorld;
                d.y = 0f;
                if (d.sqrMagnitude <= defSq)
                {
                    anyDefusing = true;
                    break;
                }
            }

            enemyDefusingNow = anyDefusing;
            if (anyDefusing)
            {
                if (Time.time >= nextDefuseWarnTime)
                {
                    BattleAudioManager.PlayDefuseWarn(bombAnchorWorld);
                    nextDefuseWarnTime = Time.time + 0.75f;
                }
                defuseTimer += dt;
                if (defuseTimer >= DefuseDuration)
                {
                    // 炸弹被守卫拆除！退回 Locked 状态，玩家需清掉守卫重新安装
                    state = VaultState.Locked;
                    defuseTimer = 0f;
                    enemyDefusingNow = false;
                    if (bombVisual) bombVisual.SetActive(false);
                    OnBombDefused?.Invoke();
                    return;
                }
            }
            else
            {
                defuseTimer = Mathf.Max(0f, defuseTimer - dt * 1.5f);
            }

            // 指示灯与滴答倒计时音效随剩余时间加速
            float fracLeft = Mathf.Clamp01(bombTimer / BombDuration);
            if (Time.time >= nextBeepTime)
            {
                float interval = Mathf.Lerp(0.22f, 1.05f, fracLeft);
                float pitch = Mathf.Lerp(1.38f, 0.95f, fracLeft);
                BattleAudioManager.PlayBombBeep(bombAnchorWorld, pitch);
                nextBeepTime = Time.time + interval;
            }
            if (bombLedRenderer && bombLedRenderer.sharedMaterial.HasProperty("_EmissionColor"))
            {
                float freq = Mathf.Lerp(14f, 3f, fracLeft);
                bool on = Mathf.Sin(Time.time * freq) > 0f;
                bombLedRenderer.sharedMaterial.SetColor("_EmissionColor", on ? Color.red * 3.2f : Color.black);
            }

            bombTimer -= dt;
            if (bombTimer <= 0f)
                DetonateAndBreach();
        }

        void DetonateAndBreach()
        {
            state = VaultState.GateBreached;
            bombTimer = 0f;
            defuseTimer = 0f;
            enemyDefusingNow = false;

            // 炸开铁门并解除正面 NavMesh 封锁（左/右/后三面密室墙体保持阻挡）
            if (sealedVaultObstacle) sealedVaultObstacle.enabled = false;
            if (gateCollider) gateCollider.enabled = false;
            if (gateRoot) gateRoot.gameObject.SetActive(false);

            // 对铁门近距 7m 内敌人造成爆炸冲击伤害
            var allTeams = TeamComponent.AllActive;
            for (int i = 0; i < allTeams.Count; i++)
            {
                var tc = allTeams[i];
                if (!tc || tc.IsPlayer || tc.TeamId == 1) continue;
                var hc = tc.Health;
                if (!hc || !hc.IsAlive) continue;
                if (Vector3.Distance(tc.transform.position, bombAnchorWorld) <= 7.5f)
                    hc.TakeDamage(150f, bombAnchorWorld, Vector3.up);
            }

            // 爆炸火球闪光特效 + 爆破音效
            BattleAudioManager.PlayExplosion(bombAnchorWorld);
            SpawnBlastFx(bombAnchorWorld + Vector3.up * 1.2f);
            OnGateBreached?.Invoke();
        }

        void TickKeyPickup()
        {
            var playerTr = MatchContext.PlayerTransform;
            if (!playerTr) return;
            Vector3 d = playerTr.position - keyWorldPos;
            d.y = 0f;
            if (d.sqrMagnitude <= KeyPickupRange * KeyPickupRange)
            {
                state = VaultState.KeyCollected;
                BattleAudioManager.PlayKeyPickup();
                if (keyVisual) keyVisual.gameObject.SetActive(false);
                if (beaconBeam) beaconBeam.SetActive(false);
                OnKeyCollected?.Invoke();
            }
        }

        void SpawnBlastFx(Vector3 pos)
        {
            Battlefield3D.Core.FxPool.Spawn(PrimitiveType.Sphere,
                Battlefield3D.Core.FxPool.UnlitColor(new Color(1f, 0.55f, 0.12f, 0.85f)),
                pos, Quaternion.identity, Vector3.one * 5.2f, 0.45f);
        }

        void CreateBox(string name, Vector3 localPos, Vector3 size, Material mat, bool withCollider, bool carveNav = false)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = name;
            if (!withCollider) Destroy(b.GetComponent<Collider>());
            b.transform.SetParent(transform, false);
            b.transform.localPosition = localPos;
            b.transform.localScale = size;
            var r = b.GetComponent<Renderer>();
            if (r) r.sharedMaterial = mat;

            if (carveNav)
            {
                var obs = b.AddComponent<NavMeshObstacle>();
                obs.shape = NavMeshObstacleShape.Box;
                obs.center = Vector3.zero;
                // 保证薄墙在 NavMesh 雕刻时具备足够厚度（至少 0.6m），防止 AI 侧身钻缝
                obs.size = new Vector3(
                    Mathf.Max(size.x, 0.6f) / Mathf.Max(size.x, 0.01f),
                    1f,
                    Mathf.Max(size.z, 0.6f) / Mathf.Max(size.z, 0.01f));
                obs.carving = true;
                obs.carveOnlyStationary = false;
                obs.carvingTimeToStationary = 0f;
                obs.carvingMoveThreshold = 0.05f;
            }
        }

        static GameObject CreateChildBox(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat)
        {
            var b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = name;
            Destroy(b.GetComponent<Collider>());
            b.transform.SetParent(parent, false);
            b.transform.localPosition = localPos;
            b.transform.localScale = size;
            var r = b.GetComponent<Renderer>();
            if (r) r.sharedMaterial = mat;
            return b;
        }

        static Material MakeMat(Shader sh, Color col, float gloss, float metallic)
        {
            var m = new Material(sh);
            m.color = col;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            return m;
        }
    }
}
