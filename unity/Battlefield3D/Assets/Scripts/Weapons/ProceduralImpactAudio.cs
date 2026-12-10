using UnityEngine;
using Battlefield3D.Core;

namespace Battlefield3D.Combat
{
    /// <summary>
    /// 启动时用波形合成四种命中声，缓存在内存里，不读外部音频文件。
    /// </summary>
    public class ProceduralImpactAudio : MonoBehaviour
    {
        const int Rate = 22050;
        const int Voices = 8;

        public static ProceduralImpactAudio Instance { get; private set; }

        AudioSource[] voices;
        int cursor;
        AudioClip concrete;
        AudioClip metal;
        AudioClip dirt;
        AudioClip flesh;

        public static void Play(Vector3 point, ImpactSurface surface)
        {
            Ensure().PlayAt(point, surface);
        }

        public static ProceduralImpactAudio Ensure()
        {
            if (Instance) return Instance;
            var go = new GameObject("ProceduralImpactAudio");
            return go.AddComponent<ProceduralImpactAudio>();
        }

        void Awake()
        {
            if (Instance && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            voices = new AudioSource[Voices];
            for (int i = 0; i < Voices; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.minDistance = 3.5f;
                src.maxDistance = 46f;
                src.dopplerLevel = 0f;
                src.bypassEffects = true;
                src.bypassListenerEffects = true;
                src.bypassReverbZones = true;
                voices[i] = src;
            }
            concrete = Build("ImpactConcrete", 0.32f, FillConcrete);
            metal = Build("ImpactMetal", 0.40f, FillMetal);
            dirt = Build("ImpactDirt", 0.26f, FillDirt);
            flesh = Build("ImpactFlesh", 0.08f, FillFlesh);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void PlayAt(Vector3 point, ImpactSurface surface)
        {
            var cam = MatchContext.GetCamera();
            float atten = 1f;
            if (cam)
            {
                float dist = Vector3.Distance(cam.transform.position, point);
                if (dist > 48f) return;
                atten = 1f - Mathf.Clamp01((dist - 6f) / 42f);
            }

            AudioClip clip;
            float vol;
            int priority;
            switch (surface)
            {
                case ImpactSurface.Metal:
                    clip = metal; vol = 0.92f; priority = 48; break;
                case ImpactSurface.Dirt:
                    clip = dirt; vol = 0.8f; priority = 80; break;
                case ImpactSurface.Flesh:
                    clip = flesh; vol = 1f; priority = 16; break;
                default:
                    clip = concrete; vol = 0.86f; priority = 64; break;
            }
            if (!clip) return;

            var src = voices[cursor];
            cursor = (cursor + 1) % voices.Length;
            src.transform.position = point;
            src.clip = clip;
            src.pitch = Random.Range(0.9f, 1.15f);
            src.volume = Mathf.Clamp01(vol * (0.35f + 0.65f * atten));
            src.priority = priority;
            src.Play();
        }

        delegate void Filler(float[] data, int n);

        static AudioClip Build(string name, float seconds, Filler fill)
        {
            int n = Mathf.Max(8, Mathf.RoundToInt(seconds * Rate));
            var data = new float[n];
            fill(data, n);
            float peak = 0.0001f;
            for (int i = 0; i < n; i++)
            {
                float a = data[i] < 0f ? -data[i] : data[i];
                if (a > peak) peak = a;
            }
            float gain = 0.86f / peak;
            for (int i = 0; i < n; i++)
                data[i] = Mathf.Clamp(data[i] * gain, -1f, 1f);
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        static float White(ref uint s)
        {
            s = s * 1664525u + 1013904223u;
            return (s & 65535) / 32768f - 1f;
        }

        static void FillConcrete(float[] data, int n)
        {
            uint s = 11u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float w = White(ref s);
                lp += (w - lp) * 0.11f;
                float thud = Mathf.Sin(t * 78f * Mathf.PI * 2f) * Mathf.Exp(-t * 16f);
                float body = lp * Mathf.Exp(-t * 8.5f);
                float crack = (s & 255u) > 246u ? w * Mathf.Exp(-t * 3.2f) : 0f;
                data[i] = thud * 0.78f + body * 0.5f + crack * 0.42f;
            }
        }

        static void FillMetal(float[] data, int n)
        {
            uint s = 29u;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.Exp(-t * 5.4f);
                float f = Mathf.Lerp(3400f, 620f, Mathf.Clamp01(t / 0.34f));
                phase += f / Rate * Mathf.PI * 2f;
                float chirp = Mathf.Sin(phase) * Mathf.Exp(-t * 3.2f);
                float ring =
                    Mathf.Sin(t * 1540f * Mathf.PI * 2f) * 0.55f +
                    Mathf.Sin(t * 2310f * Mathf.PI * 2f) * 0.28f +
                    Mathf.Sin(t * 3890f * Mathf.PI * 2f) * 0.15f +
                    Mathf.Sin(t * 640f * Mathf.PI * 2f) * 0.22f;
                float click = White(ref s) * Mathf.Exp(-t * 85f);
                data[i] = ring * env + chirp * 0.62f + click * 0.45f;
            }
        }

        static void FillDirt(float[] data, int n)
        {
            uint s = 47u;
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float w = White(ref s);
                lp += (w - lp) * 0.045f;
                float thud = Mathf.Sin(t * 58f * Mathf.PI * 2f) * Mathf.Exp(-t * 9f);
                data[i] = thud * 0.85f + lp * Mathf.Exp(-t * 7f) * 0.55f;
            }
        }

        static void FillFlesh(float[] data, int n)
        {
            uint s = 71u;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float click = White(ref s) * Mathf.Exp(-t * 70f);
                float tick =
                    Mathf.Sin(t * 1760f * Mathf.PI * 2f) * Mathf.Exp(-t * 42f) +
                    Mathf.Sin(t * 2680f * Mathf.PI * 2f) * Mathf.Exp(-t * 36f) * 0.65f +
                    Mathf.Sin(t * 880f * Mathf.PI * 2f) * Mathf.Exp(-t * 28f) * 0.35f;
                data[i] = click * 0.55f + tick * 0.7f;
            }
        }
    }
}
