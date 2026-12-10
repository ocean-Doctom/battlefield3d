using UnityEngine;

namespace Battlefield3D.AI
{
    /// <summary>
    /// 敌人 3D 无线电语音。高通和轻微失真把合成人声收成对讲机质感。
    /// </summary>
    [DisallowMultipleComponent]
    public class EnemyVoiceController : MonoBehaviour
    {
        const float MaxHearDistance = 55f;

        [SerializeField] EnemyVoiceProfile profile;

        AudioSource source;
        int slot = -1;
        int squadId = 1;
        static AudioClip[][] banks;
        static bool banksReady;

        public int PlayingPriority { get; private set; }

        void Awake()
        {
            if (!profile)
                profile = Resources.Load<EnemyVoiceProfile>("EnemyVoiceProfile");
            EnsureBanks();
            source = GetComponent<AudioSource>();
            if (!source) source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.minDistance = 4f;
            source.maxDistance = MaxHearDistance;
            source.volume = 1f;

            var highPass = GetComponent<AudioHighPassFilter>();
            if (!highPass) highPass = gameObject.AddComponent<AudioHighPassFilter>();
            highPass.enabled = true;
            highPass.cutoffFrequency = 450f;
            highPass.highpassResonanceQ = 1f;

            var distort = GetComponent<AudioDistortionFilter>();
            if (!distort) distort = gameObject.AddComponent<AudioDistortionFilter>();
            distort.enabled = true;
            distort.distortionLevel = 0.22f;
        }

        void OnEnable()
        {
            if (slot < 0) slot = SquadVoiceCoordinator.Rent();
        }

        void OnDisable()
        {
            if (source && source.isPlaying) source.Stop();
            PlayingPriority = 0;
            SquadVoiceCoordinator.Return(slot, this);
            slot = -1;
        }

        public void SetSquad(int id)
        {
            squadId = id;
        }

        public void Say(EnemyVoiceState state)
        {
            if (!source || slot < 0) return;
            var clips = ClipsFor(state);
            if (clips == null || clips.Length == 0) return;
            int pick = Random.Range(0, clips.Length);
            var clip = clips[pick];
            if (!clip)
            {
                for (int i = 0; i < clips.Length; i++)
                {
                    if (!clips[i]) continue;
                    clip = clips[i];
                    break;
                }
            }
            if (!clip) return;
            if (clip.loadState != AudioDataLoadState.Loaded)
                clip.LoadAudioData();
            if (!SquadVoiceCoordinator.TryAcquire(slot, squadId, state, this)) return;

            source.pitch = Random.Range(0.94f, 1.06f);
            source.clip = clip;
            PlayingPriority = SquadVoiceCoordinator.PriorityOf(state);
            source.Play();
        }

        public void StopIfLowerPriority(int incomingPriority)
        {
            if (PlayingPriority <= 0 || incomingPriority <= PlayingPriority) return;
            if (source && source.isPlaying) source.Stop();
            PlayingPriority = 0;
        }

        void Update()
        {
            if (PlayingPriority > 0 && source && !source.isPlaying)
                PlayingPriority = 0;
        }

        AudioClip[] ClipsFor(EnemyVoiceState state)
        {
            if (profile)
            {
                var assigned = profile.GetClips(state);
                if (assigned != null && assigned.Length > 0 && assigned[0])
                    return assigned;
            }
            EnsureBanks();
            int index = (int)state;
            if (banks == null || index < 0 || index >= banks.Length) return null;
            return banks[index];
        }

        static void EnsureBanks()
        {
            if (banksReady) return;
            banksReady = true;
            banks = new AudioClip[6][];
            var all = Resources.LoadAll<AudioClip>("EnemyVoices");
            int[] counts = new int[6];
            for (int i = 0; i < all.Length; i++)
            {
                int bucket = Bucket(all[i] ? all[i].name : null);
                if (bucket >= 0) counts[bucket]++;
            }
            for (int i = 0; i < banks.Length; i++)
                banks[i] = new AudioClip[counts[i]];
            int[] fill = new int[6];
            for (int i = 0; i < all.Length; i++)
            {
                if (!all[i]) continue;
                int bucket = Bucket(all[i].name);
                if (bucket < 0) continue;
                banks[bucket][fill[bucket]++] = all[i];
                if (all[i].loadState != AudioDataLoadState.Loaded)
                    all[i].LoadAudioData();
            }
        }

        static int Bucket(string clipName)
        {
            if (string.IsNullOrEmpty(clipName)) return -1;
            if (clipName.StartsWith("spot_")) return (int)EnemyVoiceState.SpotTarget;
            if (clipName.StartsWith("combat_")) return (int)EnemyVoiceState.CombatSuppress;
            if (clipName.StartsWith("reload_")) return (int)EnemyVoiceState.Reloading;
            if (clipName.StartsWith("grenade_")) return (int)EnemyVoiceState.ThrowGrenade;
            if (clipName.StartsWith("hurt_")) return (int)EnemyVoiceState.TakingDamage;
            if (clipName.StartsWith("search_")) return (int)EnemyVoiceState.Searching;
            return -1;
        }
    }
}
