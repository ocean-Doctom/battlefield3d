using UnityEngine;

namespace Battlefield3D.AI
{
    /// <summary>
    /// 敌人无线电调度：每人 4.5 秒才能再说一句，同一小队 2.5 秒内只占一条频道。
    /// 中弹和换弹可以打断正在说的搜寻等低优先级通话。
    /// </summary>
    public static class SquadVoiceCoordinator
    {
        public const float PersonalCooldown = 4.5f;
        public const float SquadCooldown = 2.5f;
        const int MaxSlots = 64;
        const int MaxSquads = 16;

        static readonly bool[] slotUsed = new bool[MaxSlots];
        static readonly float[] personalReadyAt = new float[MaxSlots];
        static readonly int[] personalPriority = new int[MaxSlots];
        static readonly float[] squadReadyAt = new float[MaxSquads];
        static readonly int[] squadPriority = new int[MaxSquads];
        static readonly EnemyVoiceController[] squadSpeaker = new EnemyVoiceController[MaxSquads];

        public static int PriorityOf(EnemyVoiceState state)
        {
            switch (state)
            {
                case EnemyVoiceState.TakingDamage: return 5;
                case EnemyVoiceState.Reloading: return 4;
                case EnemyVoiceState.ThrowGrenade: return 3;
                case EnemyVoiceState.SpotTarget: return 3;
                case EnemyVoiceState.CombatSuppress: return 2;
                default: return 1;
            }
        }

        public static int Rent()
        {
            for (int i = 0; i < MaxSlots; i++)
            {
                if (slotUsed[i]) continue;
                slotUsed[i] = true;
                personalReadyAt[i] = 0f;
                personalPriority[i] = 0;
                return i;
            }
            return -1;
        }

        public static void Return(int slot, EnemyVoiceController speaker)
        {
            if ((uint)slot < MaxSlots)
            {
                slotUsed[slot] = false;
                personalPriority[slot] = 0;
                personalReadyAt[slot] = 0f;
            }
            if (!speaker) return;
            for (int i = 0; i < MaxSquads; i++)
            {
                if (squadSpeaker[i] == speaker)
                    squadSpeaker[i] = null;
            }
        }

        public static bool TryAcquire(int slot, int squadId, EnemyVoiceState state, EnemyVoiceController speaker)
        {
            if ((uint)slot >= MaxSlots || !speaker) return false;
            int squad = squadId <= 0 ? 0 : (squadId >= MaxSquads ? squadId % MaxSquads : squadId);
            int priority = PriorityOf(state);
            float now = Time.time;
            bool personalOk = now >= personalReadyAt[slot] || priority > personalPriority[slot];
            bool squadOk = now >= squadReadyAt[squad] || priority >= 4;
            if (!personalOk || !squadOk) return false;

            var other = squadSpeaker[squad];
            if (other && other != speaker)
                other.StopIfLowerPriority(priority);

            personalReadyAt[slot] = now + PersonalCooldown;
            personalPriority[slot] = priority;
            squadReadyAt[squad] = now + SquadCooldown;
            squadPriority[squad] = priority;
            squadSpeaker[squad] = speaker;
            return true;
        }
    }
}
