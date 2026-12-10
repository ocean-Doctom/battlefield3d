using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Battlefield3D.Combat;
using Battlefield3D.Match;

namespace Battlefield3D.AI
{
    /// <summary>
    /// 双态战术人机 AI：
    /// - 队友 (TeamID == 1)：脱战保持 4m~12m 战术散开跟随玩家，遇敌主动寻掩体协同点射。
    /// - 敌人 (TeamID >= 2)：按 4 人小队城镇巡逻，随安全区转移，110°/65m 视野 + 枪声听觉索敌，交火时左右横移点射（带合理散布），阵亡掉落补给箱。
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(TeamComponent))]
    [RequireComponent(typeof(HealthComponent))]
    public class BotAIController : MonoBehaviour
    {
        [Header("感知参数")]
        [SerializeField] float sightRange = 65f;
        [SerializeField] float sightHalfAngle = 55f; // 总视野 110°
        [SerializeField] float hearingRange = 55f;

        [Header("战斗参数")]
        [SerializeField] float damagePerShot = 8f;
        [SerializeField] float fireSpreadDeg = 4.2f; // 合理散布避免锁头秒杀
        [SerializeField] float burstInterval = 0.16f;
        [SerializeField] int burstMin = 3;
        [SerializeField] int burstMax = 4;
        [SerializeField] float burstCooldownMin = 0.95f;
        [SerializeField] float burstCooldownMax = 1.75f;
        [SerializeField] LayerMask visionMask = ~0;

        [Header("移动参数")]
        [SerializeField] float followMinDist = 4.5f;
        [SerializeField] float followMaxDist = 11.5f;

        NavMeshAgent agent;
        TeamComponent team;
        HealthComponent health;
        SoldierAnim soldierAnim;
        Transform weaponMount;
        Transform followTarget;

        Vector3 squadPatrolAnchor;
        Vector3 currentPatrolPoint;
        Vector3 heardThreatPos;
        float heardThreatTimer;
        bool priorityObjectiveActive;
        Vector3 priorityObjectivePos;

        TeamComponent currentTarget;
        float scanTimer;
        float repathTimer;
        float strafeTimer;
        float strafeSign = 1f;
        int burstLeft;
        float nextShotTime;
        float walkPhase;
        int animLodOffset;
        bool deadHandled;
        int shotsInMag;
        bool wasEngaged;
        bool grenadeWarned;
        bool searchFromSound;
        EnemyVoiceController voice;
        const int MagSize = 10;
        readonly RaycastHit[] botRayBuf = new RaycastHit[16];

        static int nextBotCounter;
        static readonly List<BotAIController> ActiveBots = new List<BotAIController>();
        public TeamComponent Team => team;
        public HealthComponent Health => health;
        public SoldierAnim Anim => soldierAnim;
        /// <summary>空降途中：AI 与寻路暂停，由 BotAirdrop 驱动位置与姿势。</summary>
        public bool Airborne { get; set; }

        /// <summary>设置高优先级战术目标（例如玩家安装炸弹后，所有守卫冲向铁门拆弹）。</summary>
        public void SetPriorityObjective(Vector3 worldPos, bool active)
        {
            priorityObjectiveActive = active;
            priorityObjectivePos = worldPos;
            if (active && team && team.TeamId >= 2)
                Say(EnemyVoiceState.ThrowGrenade);
            if (active && agent)
            {
                agent.speed = 5.5f;
                repathTimer = 0f;
                if (agent.isOnNavMesh) SetSafeDestination(worldPos);
            }
            else if (agent)
            {
                agent.speed = (team && team.TeamId == 1) ? 5.6f : 4.8f;
            }
        }

        public static void BroadcastGunshot(Vector3 origin, int shooterTeamId, float rangeScale = 1f)
        {
            for (int i = 0; i < ActiveBots.Count; i++)
            {
                var b = ActiveBots[i];
                if (!b || !b.health || !b.health.IsAlive) continue;
                if (b.team && b.team.TeamId == shooterTeamId) continue;
                float r = b.hearingRange * Mathf.Clamp(rangeScale, 0.25f, 1.5f);
                if ((b.transform.position - origin).sqrMagnitude <= r * r)
                {
                    b.heardThreatPos = origin;
                    b.heardThreatTimer = 8f;
                }
            }
        }

        void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            team = GetComponent<TeamComponent>();
            health = GetComponent<HealthComponent>();

            // 禁用模型自带 Animator，防止每帧覆盖骨骼回退到张开双臂的 T-Pose
            foreach (var anim in GetComponentsInChildren<Animator>(true))
                anim.enabled = false;

            // Bot_Soldier.prefab 上早期残留的 SoldierAnim 脚本引用已失效，运行时兜底自动挂载在根节点并绑定骨骼
            soldierAnim = GetComponentInChildren<SoldierAnim>(true);
            if (!soldierAnim)
                soldierAnim = gameObject.AddComponent<SoldierAnim>();
            if (soldierAnim)
            {
                soldierAnim.Bind();
                soldierAnim.Pose(0f, false);
            }

            weaponMount = transform.Find("WeaponMount");
            voice = GetComponent<EnemyVoiceController>();
            if (!voice) voice = gameObject.AddComponent<EnemyVoiceController>();
            int idx = nextBotCounter++;
            animLodOffset = idx & 3;
            scanTimer = (idx % 7) * 0.035f; // 分帧错峰索敌射线，避免多守卫同帧峰值
        }

        void OnEnable()
        {
            if (!ActiveBots.Contains(this)) ActiveBots.Add(this);
            if (health) health.OnDied += HandleDeath;
            if (health) health.OnDamaged += HandleHurt;
        }

        void OnDisable()
        {
            ActiveBots.Remove(this);
            if (health) health.OnDied -= HandleDeath;
            if (health) health.OnDamaged -= HandleHurt;
        }

        public void Initialize(int teamId, int memberIdx, string displayName, Transform playerFollow, Vector3 patrolAnchor)
        {
            team.Configure(teamId, memberIdx, displayName, false);
            if (voice) voice.SetSquad(teamId);
            followTarget = playerFollow;
            squadPatrolAnchor = patrolAnchor;
            currentPatrolPoint = patrolAnchor;
            agent.speed = teamId == 1 ? 5.6f : 4.8f;
            agent.angularSpeed = 360f;
            agent.stoppingDistance = 1.2f;
        }

        void Update()
        {
            if (deadHandled || !health || !health.IsAlive || Airborne) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (heardThreatTimer > 0f) heardThreatTimer -= dt;

            scanTimer -= dt;
            if (scanTimer <= 0f)
            {
                scanTimer = 0.25f;
                AcquireTarget();
            }

            bool engaged = currentTarget && IsTargetAlive(currentTarget);
            if (engaged)
            {
                if (!wasEngaged)
                {
                    wasEngaged = true;
                    searchFromSound = false;
                    grenadeWarned = false;
                    Say(EnemyVoiceState.SpotTarget);
                }
                TickCombat(dt);
            }
            else
            {
                if (wasEngaged)
                {
                    wasEngaged = false;
                    grenadeWarned = false;
                    Say(EnemyVoiceState.Searching);
                }
                else if (heardThreatTimer > 0f && !searchFromSound)
                {
                    searchFromSound = true;
                    Say(EnemyVoiceState.Searching);
                }
                if (heardThreatTimer <= 0f) searchFromSound = false;
                currentTarget = null;
                TickTacticalMove(dt);
            }

            UpdateAnimationAndGun(dt);
        }

        void AcquireTarget()
        {
            TeamComponent best = null;
            float bestDist = sightRange;
            var allTeams = TeamComponent.AllActive;

            for (int i = 0; i < allTeams.Count; i++)
            {
                var other = allTeams[i];
                if (!other || other == team || !team.IsHostileTo(other)) continue;
                if (!IsTargetAlive(other)) continue;

                Vector3 eye = transform.position + Vector3.up * 1.55f;
                Vector3 targetEye = other.transform.position + Vector3.up * 1.45f;
                Vector3 to = targetEye - eye;
                float dist = to.magnitude;
                if (dist > bestDist || dist < 0.2f) continue;

                // 视野扇形检查（110°），若处于听觉警觉或近距 14m 内则 360° 察觉
                float ang = Vector3.Angle(transform.forward, new Vector3(to.x, 0f, to.z));
                if (dist > 14f && ang > sightHalfAngle) continue;

                if (HasLineOfSight(eye, targetEye, other.transform))
                {
                    bestDist = dist;
                    best = other;
                }
            }

            currentTarget = best;
        }

        void TickCombat(float dt)
        {
            Vector3 toTarget = currentTarget.transform.position - transform.position;
            toTarget.y = 0f;
            float dist = toTarget.magnitude;
            if (toTarget.sqrMagnitude > 0.01f)
            {
                Quaternion desired = Quaternion.LookRotation(toTarget.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, desired, 1f - Mathf.Exp(-10f * dt));
            }

            // 交火时左右战术横移；若处于拆弹紧急任务中，优先持续向炸弹点推进
            strafeTimer -= dt;
            if (strafeTimer <= 0f)
            {
                strafeTimer = priorityObjectiveActive ? 0.65f : Random.Range(1.2f, 2.4f);
                strafeSign = Random.value > 0.5f ? 1f : -1f;
                if (agent.isOnNavMesh)
                {
                    if (priorityObjectiveActive)
                    {
                        float distToObj = Vector3.Distance(transform.position, priorityObjectivePos);
                        if (distToObj > 2.2f)
                            SetSafeDestination(priorityObjectivePos);
                    }
                    else
                    {
                        Vector3 right = Vector3.Cross(Vector3.up, toTarget.normalized);
                        Vector3 moveGoal = transform.position + right * (strafeSign * Random.Range(3.0f, 5.5f));
                        if (dist > 34f) moveGoal += toTarget.normalized * 6f;
                        else if (dist < 10f) moveGoal -= toTarget.normalized * 5f;
                        SetSafeDestination(moveGoal);
                    }
                }
            }

            if (!grenadeWarned && dist > 7f && dist < 18f)
            {
                grenadeWarned = true;
                Say(EnemyVoiceState.ThrowGrenade);
            }

            // 点射逻辑（3~5 发点射 + 间隔停顿）
            if (Time.time >= nextShotTime)
            {
                if (burstLeft <= 0)
                {
                    burstLeft = Random.Range(burstMin, burstMax + 1);
                    nextShotTime = Time.time + Random.Range(burstCooldownMin, burstCooldownMax);
                    Say(EnemyVoiceState.CombatSuppress);
                }
                else if (shotsInMag >= MagSize)
                {
                    shotsInMag = 0;
                    burstLeft = 0;
                    nextShotTime = Time.time + 1.45f;
                    Say(EnemyVoiceState.Reloading);
                }
                else
                {
                    FireAtTarget();
                    burstLeft--;
                    nextShotTime = Time.time + (burstLeft > 0 ? burstInterval : Random.Range(burstCooldownMin, burstCooldownMax));
                }
            }
        }

        void TickTacticalMove(float dt)
        {
            repathTimer -= dt;
            if (repathTimer > 0f || !agent.isOnNavMesh) return;
            repathTimer = 0.7f;

            // 1. 最高优先级：紧急拆弹/防守目标（全速冲向铁门炸弹点）
            if (priorityObjectiveActive)
            {
                if (Vector3.Distance(transform.position, priorityObjectivePos) > 2.1f)
                    SetSafeDestination(priorityObjectivePos);
                return;
            }

            // 2. 优先响应安全区收缩（圈外立即向安全区内部转移）
            var zone = SafeZoneController.Instance;
            if (zone && zone.enabled && !zone.IsInsideSafeZone(transform.position))
            {
                Vector2 dir2 = (zone.CurrentCenter - new Vector2(transform.position.x, transform.position.z)).normalized;
                Vector3 inside = new Vector3(
                    zone.CurrentCenter.x - dir2.x * Mathf.Max(8f, zone.CurrentRadius * 0.45f),
                    transform.position.y,
                    zone.CurrentCenter.y - dir2.y * Mathf.Max(8f, zone.CurrentRadius * 0.45f));
                SetSafeDestination(inside);
                return;
            }

            // 2. 队友逻辑：保持 4m~12m 战术散开跟随玩家
            if (team.TeamId == 1 && followTarget)
            {
                float angle = (team.MemberIndex - 2) * 55f * Mathf.Deg2Rad;
                Vector3 back = -followTarget.forward;
                Vector3 side = followTarget.right;
                float ringDist = Mathf.Lerp(followMinDist, followMaxDist, 0.45f);
                Vector3 formationPos = followTarget.position + (back * Mathf.Cos(angle) + side * Mathf.Sin(angle)) * ringDist;

                float distToPlayer = Vector3.Distance(transform.position, followTarget.position);
                if (distToPlayer > followMaxDist || distToPlayer < followMinDist * 0.75f || Vector3.Distance(transform.position, formationPos) > 4.5f)
                    SetSafeDestination(formationPos);
                return;
            }

            // 3. 敌人逻辑：若听到枪声则战术前压警戒，否则在街区巡逻
            if (heardThreatTimer > 0f)
            {
                SetSafeDestination(heardThreatPos);
                return;
            }

            if (Vector3.Distance(transform.position, currentPatrolPoint) < 4.5f || !agent.hasPath)
            {
                Vector2 rnd = Random.insideUnitCircle * 34f;
                Vector3 candidate = squadPatrolAnchor + new Vector3(rnd.x, 0f, rnd.y);
                if (zone)
                {
                    Vector2 c2 = new Vector2(candidate.x, candidate.z);
                    if (Vector2.Distance(c2, zone.CurrentCenter) > zone.CurrentRadius * 0.85f)
                        candidate = new Vector3(zone.CurrentCenter.x + rnd.x * 0.5f, transform.position.y, zone.CurrentCenter.y + rnd.y * 0.5f);
                }
                currentPatrolPoint = candidate;
                SetSafeDestination(currentPatrolPoint);
            }
        }

        void FireAtTarget()
        {
            Vector3 muzzle = weaponMount ? weaponMount.position : transform.position + Vector3.up * 1.42f + transform.forward * 0.35f;
            Vector3 aimPoint = currentTarget.transform.position + Vector3.up * 1.25f;
            Vector3 dir = (aimPoint - muzzle).normalized;
            dir = Quaternion.Euler(Random.Range(-fireSpreadDeg, fireSpreadDeg), Random.Range(-fireSpreadDeg, fireSpreadDeg), 0f) * dir;
            shotsInMag++;

            BroadcastGunshot(muzzle, team.TeamId);
            Battlefield3D.Core.BattleAudioManager.PlayBotShot(muzzle);
            if (weaponMount)
                RifleShotFx.PlayMuzzleFlash(weaponMount);
            else
                GunshotFx.Muzzle(muzzle, dir);

            int hitCount = Physics.RaycastNonAlloc(muzzle, dir, botRayBuf, sightRange, visionMask, QueryTriggerInteraction.Ignore);
            float minDist = sightRange;
            RaycastHit bestHit = default;
            bool hitAny = false;

            for (int i = 0; i < hitCount; i++)
            {
                var col = botRayBuf[i].collider;
                if (!col || col.transform == transform || col.transform.IsChildOf(transform)) continue;
                var hitTeam = col.GetComponentInParent<TeamComponent>();
                if (hitTeam && team.IsFriendlyTo(hitTeam)) continue;
                if (botRayBuf[i].distance < minDist)
                {
                    minDist = botRayBuf[i].distance;
                    bestHit = botRayBuf[i];
                    hitAny = true;
                }
            }

            if (hitAny)
            {
                var dmg = bestHit.collider.GetComponentInParent<IDamageable>();
                if (dmg != null && dmg.IsAlive)
                    dmg.TakeDamage(damagePerShot, bestHit.point, bestHit.normal);
                RifleShotFx.SpawnImpact(bestHit.point, bestHit.normal, bestHit.collider);
            }
        }

        void HandleHurt()
        {
            if (deadHandled || !health || !health.IsAlive) return;
            Say(EnemyVoiceState.TakingDamage);
        }

        void Say(EnemyVoiceState state)
        {
            if (!voice || !team || team.TeamId < 2) return;
            voice.Say(state);
        }

        void HandleDeath()
        {
            if (deadHandled) return;
            deadHandled = true;
            if (agent && agent.enabled)
            {
                if (agent.isOnNavMesh) agent.ResetPath();
                agent.enabled = false;
            }
            foreach (var col in GetComponentsInChildren<Collider>(true))
                col.enabled = false;

            // 敌方阵亡生成可拾取战利品补给箱
            if (team && team.TeamId >= 2)
                LootSupplyCrate.Spawn(transform.position + Vector3.up * 0.05f);

            Destroy(gameObject, 6f);
        }

        void UpdateAnimationAndGun(float dt)
        {
            float speed = agent && agent.enabled ? agent.velocity.magnitude : 0f;
            if (speed > 0.25f) walkPhase += dt * Mathf.Clamp(speed * 1.9f, 4f, 12f);
            else walkPhase = Mathf.Lerp(walkPhase, Mathf.Round(walkPhase / Mathf.PI) * Mathf.PI, 1f - Mathf.Exp(-8f * dt));

            if (soldierAnim)
            {
                // 动画 LOD：视野外或超远距离士兵降频更新骨骼（不影响寻路与射击判定）
                var cam = Battlefield3D.Core.MatchContext.GetCamera();
                float sqCam = cam ? (cam.transform.position - transform.position).sqrMagnitude : 0f;
                bool skipPose = false;
                if (!soldierAnim.IsVisible && sqCam > 18f * 18f)
                    skipPose = ((Time.frameCount + animLodOffset) & 3) != 0;
                else if (sqCam > 95f * 95f)
                    skipPose = ((Time.frameCount + animLodOffset) & 3) != 0;
                else if (sqCam > 45f * 45f)
                    skipPose = ((Time.frameCount + animLodOffset) & 1) != 0;

                if (!skipPose)
                {
                    soldierAnim.Pose(walkPhase, false, false, speed);
                    if (weaponMount && soldierAnim.RightHand)
                    {
                        weaponMount.SetPositionAndRotation(
                            soldierAnim.RightHand.position + transform.rotation * new Vector3(-0.02f, 0.04f, 0.14f),
                            transform.rotation);
                    }
                }
            }
        }

        void SetSafeDestination(Vector3 targetPos)
        {
            if (!agent || !agent.isOnNavMesh) return;
            var vault = StageCampaignManager.Instance ? StageCampaignManager.Instance.ActiveVault : null;
            if (vault) vault.PushOutOfVault(ref targetPos, 0.85f);

            if (NavMesh.SamplePosition(targetPos, out NavMeshHit hit, 12f, NavMesh.AllAreas))
            {
                Vector3 dest = hit.position;
                if (vault && vault.PushOutOfVault(ref dest, 0.85f))
                {
                    if (NavMesh.SamplePosition(dest, out NavMeshHit hit2, 6f, NavMesh.AllAreas))
                        dest = hit2.position;
                }
                agent.SetDestination(dest);
            }
        }

        bool HasLineOfSight(Vector3 from, Vector3 to, Transform targetRoot)
        {
            Vector3 d = to - from;
            float dist = d.magnitude;
            if (dist < 0.1f) return true;
            int hitCount = Physics.RaycastNonAlloc(from, d / dist, botRayBuf, dist, visionMask, QueryTriggerInteraction.Ignore);
            float minDist = dist;
            Transform first = null;
            for (int i = 0; i < hitCount; i++)
            {
                var col = botRayBuf[i].collider;
                if (!col || col.transform == transform || col.transform.IsChildOf(transform)) continue;
                if (botRayBuf[i].distance < minDist)
                {
                    minDist = botRayBuf[i].distance;
                    first = col.transform;
                }
            }
            return first == null || first == targetRoot || first.IsChildOf(targetRoot);
        }

        static bool IsTargetAlive(TeamComponent t)
        {
            var h = t.Health;
            if (h) return h.IsAlive;
            return t.gameObject.activeInHierarchy;
        }
    }
}
