using System;
using UnityEngine;

namespace Battlefield3D.Core
{
    /// <summary>
    /// 离线零资源依赖的程序化战斗音效管理器：
    /// - 启动时一次性合成高响度、适配手机外放频段（中高频清晰 + 低频有力）的战斗音效；
    /// - 2D 玩家音效与 3D 环境音效分池播放，互不抢占 pitch，且确保 AudioListener 始终开启。
    /// </summary>
    public class BattleAudioManager : MonoBehaviour
    {
        public static BattleAudioManager Instance { get; private set; }

        const int SampleRate = 22050;
        const int Pool2DSize = 8;
        const int Pool3DSize = 14;

        AudioSource[] pool2D;
        int cursor2D;
        AudioSource[] pool3D;
        int cursor3D;

        AudioClip clipAssaultShot;
        AudioClip clipSniperShot;
        AudioClip clipHeavyShot;
        AudioClip clipExplosion;
        AudioClip clipMeleeSlash;
        AudioClip clipHitMarker;
        AudioClip clipBotShot;
        AudioClip clipBombPlant;
        AudioClip clipBombBeep;
        AudioClip clipDefuseWarn;
        AudioClip clipKeyPickup;
        AudioClip clipDoorOpen;
        AudioClip clipDoorClose;
        AudioClip clipHeal;
        AudioClip clipEnergyOrb;
        AudioClip clipFormSwitch;

        float masterVolume = 0.90f;

        public static BattleAudioManager EnsureInstance()
        {
            if (Instance) return Instance;
            var existing = FindFirstObjectByType<BattleAudioManager>();
            if (existing) { Instance = existing; return existing; }
            var go = new GameObject("BattleAudioManager");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<BattleAudioManager>();
            return Instance;
        }

        void Awake()
        {
            if (Instance && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            AudioListener.pause = false;

            pool2D = new AudioSource[Pool2DSize];
            for (int i = 0; i < Pool2DSize; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                src.bypassEffects = true;
                src.bypassListenerEffects = true;
                src.bypassReverbZones = true;
                pool2D[i] = src;
            }

            pool3D = new AudioSource[Pool3DSize];
            for (int i = 0; i < Pool3DSize; i++)
            {
                var child = new GameObject($"SFX3D_{i}");
                child.transform.SetParent(transform, false);
                var src = child.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0.35f; // 兼顾空间方位感与手机扬声器清晰响度
                src.rolloffMode = AudioRolloffMode.Linear;
                src.minDistance = 12f;
                src.maxDistance = 95f;
                pool3D[i] = src;
            }

            SynthesizeAllClips();

            var settings = GameSettingsManager.EnsureInstance();
            masterVolume = Mathf.Max(0.15f, settings.MasterVolume);
            AudioListener.volume = masterVolume;
            settings.OnSettingsChanged += OnSettingsChanged;
        }

        void OnDestroy()
        {
            if (GameSettingsManager.Instance)
                GameSettingsManager.Instance.OnSettingsChanged -= OnSettingsChanged;
            if (Instance == this) Instance = null;
        }

        void OnSettingsChanged()
        {
            if (GameSettingsManager.Instance)
            {
                masterVolume = GameSettingsManager.Instance.MasterVolume;
                AudioListener.volume = masterVolume;
            }
        }

        static void EnsureActiveListener()
        {
            AudioListener.pause = false;
            var cam = MatchContext.GetCamera();
            if (cam)
            {
                var listener = cam.GetComponent<AudioListener>();
                if (!listener) listener = cam.gameObject.AddComponent<AudioListener>();
                if (!listener.enabled) listener.enabled = true;
            }
        }

        // ==================== 公共播放接口 ====================

        public static void PlayAssaultShot() => EnsureInstance().Play2D(Instance.clipAssaultShot, 0.92f, UnityEngine.Random.Range(0.95f, 1.06f));
        public static void PlaySniperShot() => EnsureInstance().Play2D(Instance.clipSniperShot, 1.00f, UnityEngine.Random.Range(0.96f, 1.03f));
        public static void PlayHeavyShot() => EnsureInstance().Play2D(Instance.clipHeavyShot, 0.98f, UnityEngine.Random.Range(0.94f, 1.04f));
        public static void PlayMeleeSlash() => EnsureInstance().Play2D(Instance.clipMeleeSlash, 0.85f, UnityEngine.Random.Range(0.92f, 1.12f));
        public static void PlayHitMarker() => EnsureInstance().Play2D(Instance.clipHitMarker, 0.88f, UnityEngine.Random.Range(0.97f, 1.06f));
        public static void PlayFormSwitch() => EnsureInstance().Play2D(Instance.clipFormSwitch, 0.72f, 1.0f);
        public static void PlayHeal() => EnsureInstance().Play2D(Instance.clipHeal, 0.82f, 1.0f);
        public static void PlayEnergyOrb() => EnsureInstance().Play2D(Instance.clipEnergyOrb, 0.78f, UnityEngine.Random.Range(0.96f, 1.08f));
        public static void PlayKeyPickup() => EnsureInstance().Play2D(Instance.clipKeyPickup, 0.95f, 1.0f);
        public static void PlayBombPlant() => EnsureInstance().Play2D(Instance.clipBombPlant, 0.92f, 1.0f);

        public static void PlayExplosion(Vector3 pos) => EnsureInstance().Play3D(Instance.clipExplosion, pos, 1.00f, UnityEngine.Random.Range(0.92f, 1.05f), 120f);
        public static void PlayBotShot(Vector3 pos) => EnsureInstance().Play3D(Instance.clipBotShot, pos, 0.78f, UnityEngine.Random.Range(0.88f, 1.14f), 85f);
        public static void PlayBombBeep(Vector3 pos, float pitch = 1f) => EnsureInstance().Play3D(Instance.clipBombBeep, pos, 0.88f, pitch, 75f);
        public static void PlayDefuseWarn(Vector3 pos) => EnsureInstance().Play3D(Instance.clipDefuseWarn, pos, 0.88f, 1.0f, 75f);
        public static void PlayDoor(Vector3 pos, bool open) => EnsureInstance().Play3D(open ? Instance.clipDoorOpen : Instance.clipDoorClose, pos, 0.78f, UnityEngine.Random.Range(0.94f, 1.06f), 36f);

        void Play2D(AudioClip clip, float vol, float pitch)
        {
            if (!clip || pool2D == null || pool2D.Length == 0) return;
            EnsureActiveListener();
            var src = pool2D[cursor2D];
            cursor2D = (cursor2D + 1) % pool2D.Length;
            src.pitch = pitch;
            src.volume = Mathf.Clamp01(vol);
            src.clip = clip;
            src.Play();
        }

        void Play3D(AudioClip clip, Vector3 pos, float vol, float pitch, float maxDist)
        {
            if (!clip || pool3D == null || pool3D.Length == 0) return;
            EnsureActiveListener();

            // 按与玩家/相机距离计算衰减，避免手机端线性空间音频过轻
            var cam = MatchContext.GetCamera();
            Vector3 refPos = cam ? cam.transform.position : (MatchContext.PlayerTransform ? MatchContext.PlayerTransform.position : pos);
            float dist = Vector3.Distance(refPos, pos);
            if (dist > maxDist) return;
            float atten = 1f - Mathf.Clamp01((dist - 10f) / Mathf.Max(1f, maxDist - 10f));

            var src = pool3D[cursor3D];
            cursor3D = (cursor3D + 1) % pool3D.Length;
            src.transform.position = pos;
            src.maxDistance = maxDist;
            src.pitch = pitch;
            src.volume = Mathf.Clamp01(vol * (0.28f + 0.72f * atten));
            src.clip = clip;
            src.Play();
        }

        // ==================== 程序化音效波形合成（针对手机外放增强中高频冲击力） ====================

        void SynthesizeAllClips()
        {
            clipAssaultShot = MakeClip("SFX_Assault", 0.22f, (t, rng) =>
            {
                float punch = Mathf.Exp(-t * 16f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(320f, 88f, Mathf.Clamp01(t * 7f)) * t) * 0.95f;
                float crack = Mathf.Exp(-t * 26f) * Mathf.Sin(2f * Mathf.PI * 1150f * t) * 0.55f;
                float body = Mathf.Exp(-t * 15f) * NextNoise(rng) * 0.95f;
                return (float)Math.Tanh((punch + crack + body) * 1.45f);
            });

            clipBotShot = MakeClip("SFX_BotShot", 0.19f, (t, rng) =>
            {
                float punch = Mathf.Exp(-t * 18f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(280f, 76f, Mathf.Clamp01(t * 7f)) * t) * 0.85f;
                float noise = Mathf.Exp(-t * 17f) * NextNoise(rng) * 0.85f;
                return (float)Math.Tanh((punch + noise) * 1.35f);
            });

            clipSniperShot = MakeClip("SFX_Sniper", 0.55f, (t, rng) =>
            {
                float snap = Mathf.Exp(-t * 32f) * NextNoise(rng) * 1.1f;
                float boom = Mathf.Exp(-t * 7.5f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(260f, 58f, Mathf.Clamp01(t * 3.5f)) * t) * 1.0f;
                float tail = Mathf.Exp(-t * 5.2f) * NextNoise(rng) * 0.65f;
                float ring = Mathf.Exp(-t * 14f) * Mathf.Sin(2f * Mathf.PI * 840f * t) * 0.35f;
                return (float)Math.Tanh((snap + boom + tail + ring) * 1.4f);
            });

            clipHeavyShot = MakeClip("SFX_Heavy", 0.42f, (t, rng) =>
            {
                float thump = Mathf.Exp(-t * 8.5f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(210f, 52f, Mathf.Clamp01(t * 3.5f)) * t) * 1.0f;
                float whoosh = Mathf.Exp(-t * 5.8f) * NextNoise(rng) * 0.75f;
                return (float)Math.Tanh((thump + whoosh) * 1.35f);
            });

            clipExplosion = MakeClip("SFX_Explosion", 0.90f, (t, rng) =>
            {
                float sub = Mathf.Exp(-t * 4.0f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(160f, 36f, Mathf.Clamp01(t * 2f)) * t) * 1.0f;
                float roar = Mathf.Exp(-t * 3.2f) * NextNoise(rng) * 0.95f;
                float crack = Mathf.Exp(-t * 16f) * NextNoise(rng) * 0.80f;
                return (float)Math.Tanh((sub + roar + crack) * 1.35f);
            });

            clipMeleeSlash = MakeClip("SFX_Melee", 0.22f, (t, rng) =>
            {
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.22f) * Mathf.PI);
                float swish = NextNoise(rng) * env * 0.72f;
                float edge = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(960f, 340f, t / 0.22f) * t) * env * 0.55f;
                return (float)Math.Tanh((swish + edge) * 1.3f);
            });

            clipHitMarker = MakeClip("SFX_HitMarker", 0.09f, (t, rng) =>
            {
                float env = Mathf.Exp(-t * 34f);
                return (float)Math.Tanh((Mathf.Sin(2f * Mathf.PI * 1950f * t) * 0.70f + Mathf.Sin(2f * Mathf.PI * 2900f * t) * 0.45f) * env * 1.4f);
            });

            clipBombPlant = MakeClip("SFX_BombPlant", 0.36f, (t, rng) =>
            {
                float b1 = t < 0.12f ? Mathf.Sin(2f * Mathf.PI * 1100f * t) * Mathf.Exp(-t * 12f) : 0f;
                float b2 = t > 0.15f ? Mathf.Sin(2f * Mathf.PI * 1520f * (t - 0.15f)) * Mathf.Exp(-(t - 0.15f) * 11f) : 0f;
                return Mathf.Clamp((b1 + b2) * 0.9f, -1f, 1f);
            });

            clipBombBeep = MakeClip("SFX_BombBeep", 0.13f, (t, rng) =>
            {
                float env = Mathf.Exp(-t * 18f);
                return Mathf.Sin(2f * Mathf.PI * 1760f * t) * env * 0.90f;
            });

            clipDefuseWarn = MakeClip("SFX_DefuseWarn", 0.24f, (t, rng) =>
            {
                float env = Mathf.Exp(-t * 8.5f);
                float f = t < 0.12f ? 1050f : 780f;
                return Mathf.Sin(2f * Mathf.PI * f * t) * env * 0.88f;
            });

            clipKeyPickup = MakeClip("SFX_KeyPickup", 0.48f, (t, rng) =>
            {
                float n1 = t < 0.13f ? Mathf.Sin(2f * Mathf.PI * 880f * t) * Mathf.Exp(-t * 9f) : 0f;
                float n2 = (t >= 0.11f && t < 0.26f) ? Mathf.Sin(2f * Mathf.PI * 1175f * (t - 0.11f)) * Mathf.Exp(-(t - 0.11f) * 9f) : 0f;
                float n3 = t >= 0.22f ? Mathf.Sin(2f * Mathf.PI * 1760f * (t - 0.22f)) * Mathf.Exp(-(t - 0.22f) * 7f) : 0f;
                return Mathf.Clamp((n1 + n2 + n3) * 0.82f, -1f, 1f);
            });

            clipDoorOpen = MakeClip("SFX_DoorOpen", 0.26f, (t, rng) =>
            {
                float click = Mathf.Exp(-t * 45f) * NextNoise(rng) * 0.72f;
                float creak = Mathf.Exp(-t * 7f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(260f, 440f, t * 3.8f) * t) * 0.55f;
                return (float)Math.Tanh((click + creak) * 1.3f);
            });

            clipDoorClose = MakeClip("SFX_DoorClose", 0.20f, (t, rng) =>
            {
                float thud = Mathf.Exp(-t * 18f) * Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(210f, 75f, t * 5f) * t) * 0.85f;
                float latch = Mathf.Exp(-t * 38f) * NextNoise(rng) * 0.62f;
                return (float)Math.Tanh((thud + latch) * 1.3f);
            });

            clipHeal = MakeClip("SFX_Heal", 0.38f, (t, rng) =>
            {
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.38f) * Mathf.PI);
                return Mathf.Clamp((Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(540f, 940f, t / 0.38f) * t) * 0.65f +
                        Mathf.Sin(2f * Mathf.PI * 1380f * t) * 0.28f) * env, -1f, 1f);
            });

            clipEnergyOrb = MakeClip("SFX_EnergyOrb", 0.24f, (t, rng) =>
            {
                float env = Mathf.Exp(-t * 10f);
                return Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(680f, 1360f, t / 0.24f) * t) * env * 0.78f;
            });

            clipFormSwitch = MakeClip("SFX_FormSwitch", 0.13f, (t, rng) =>
            {
                float env = Mathf.Exp(-t * 24f);
                return Mathf.Clamp((Mathf.Sin(2f * Mathf.PI * 980f * t) * 0.62f + NextNoise(rng) * 0.35f) * env, -1f, 1f);
            });
        }

        static AudioClip MakeClip(string name, float durationSec, Func<float, System.Random, float> gen)
        {
            int samples = Mathf.Max(64, Mathf.RoundToInt(durationSec * SampleRate));
            var data = new float[samples];
            var rng = new System.Random(name.GetHashCode());
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                data[i] = Mathf.Clamp(gen(t, rng), -1f, 1f);
            }
            var clip = AudioClip.Create(name, samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float NextNoise(System.Random rng) => (float)(rng.NextDouble() * 2.0 - 1.0);
    }
}
