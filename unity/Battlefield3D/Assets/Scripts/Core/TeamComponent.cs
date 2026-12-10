using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Battlefield3D.Combat
{
    /// <summary>
    /// 阵营与小队编号组件：玩家小队 TeamID = 1，敌方小队 TeamID = 2~4。
    /// 内置零 GC 静态活跃注册表 AllActive，替代热循环中的 FindObjectsByType&lt;TeamComponent&gt;。
    /// </summary>
    public class TeamComponent : MonoBehaviour
    {
        public static readonly List<TeamComponent> AllActive = new List<TeamComponent>(32);

        [SerializeField] int teamId = 1;
        [SerializeField] int memberIndex = 1;
        [SerializeField] string displayName = "特战干员-01";
        [SerializeField] bool isPlayer;

        HealthComponent cachedHealth;
        NavMeshAgent cachedAgent;
        bool healthResolved;
        bool agentResolved;

        public int TeamId => teamId;
        public int MemberIndex => memberIndex;
        public string DisplayName => displayName;
        public bool IsPlayer => isPlayer;

        /// <summary>缓存同节点上的 HealthComponent，彻底消除各系统遍历 AllActive 时的每帧 GetComponent。</summary>
        public HealthComponent Health
        {
            get
            {
                if (!healthResolved || (!cachedHealth && isActiveAndEnabled))
                {
                    cachedHealth = GetComponent<HealthComponent>();
                    healthResolved = true;
                }
                return cachedHealth;
            }
        }

        /// <summary>缓存同节点上的 NavMeshAgent，消除密室防穿模等热循环的每帧 GetComponent。</summary>
        public NavMeshAgent NavAgent
        {
            get
            {
                if (!agentResolved)
                {
                    cachedAgent = GetComponent<NavMeshAgent>();
                    agentResolved = true;
                }
                return cachedAgent;
            }
        }

        void OnEnable()
        {
            if (!AllActive.Contains(this)) AllActive.Add(this);
        }

        void OnDisable()
        {
            AllActive.Remove(this);
        }

        public void Configure(int team, int member, string nameLabel, bool playerFlag = false)
        {
            teamId = team;
            memberIndex = member;
            displayName = nameLabel;
            isPlayer = playerFlag;
        }

        public bool IsFriendlyTo(TeamComponent other)
        {
            return other != null && other.teamId == teamId;
        }

        public bool IsHostileTo(TeamComponent other)
        {
            return other != null && other.teamId != teamId;
        }
    }
}
