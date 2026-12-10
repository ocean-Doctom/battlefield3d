using UnityEngine;

namespace Battlefield3D.AI
{
    public enum EnemyVoiceState
    {
        SpotTarget = 0,
        CombatSuppress = 1,
        Reloading = 2,
        ThrowGrenade = 3,
        TakingDamage = 4,
        Searching = 5
    }

    [CreateAssetMenu(fileName = "EnemyVoiceProfile", menuName = "Battlefield3D/Enemy Voice Profile")]
    public class EnemyVoiceProfile : ScriptableObject
    {
        [SerializeField] AudioClip[] spotTarget;
        [SerializeField] AudioClip[] combatSuppress;
        [SerializeField] AudioClip[] reloading;
        [SerializeField] AudioClip[] throwGrenade;
        [SerializeField] AudioClip[] takingDamage;
        [SerializeField] AudioClip[] searching;

        public AudioClip[] GetClips(EnemyVoiceState state)
        {
            switch (state)
            {
                case EnemyVoiceState.SpotTarget: return spotTarget;
                case EnemyVoiceState.CombatSuppress: return combatSuppress;
                case EnemyVoiceState.Reloading: return reloading;
                case EnemyVoiceState.ThrowGrenade: return throwGrenade;
                case EnemyVoiceState.TakingDamage: return takingDamage;
                default: return searching;
            }
        }
    }
}
