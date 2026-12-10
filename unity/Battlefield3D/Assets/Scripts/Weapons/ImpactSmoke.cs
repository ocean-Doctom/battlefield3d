using UnityEngine;
using Battlefield3D.Core;

namespace Battlefield3D.Combat
{
    /// <summary>
    /// 子弹击中场景时的灰色粉尘烟团：数片朝向相机的软边面片向外扩散、上飘并淡出，约 1.6 秒后自毁。
    /// </summary>
    public class ImpactSmoke : MonoBehaviour
    {
        const int PuffCount = 5;
        const float Life = 1.6f;

        static Material smokeMat;
        static MaterialPropertyBlock mpb;
        static readonly int ColorId = Shader.PropertyToID("_Color");

        readonly Transform[] puffs = new Transform[PuffCount];
        readonly Renderer[] renderers = new Renderer[PuffCount];
        readonly Vector3[] velocity = new Vector3[PuffCount];
        readonly float[] startSize = new float[PuffCount];
        readonly float[] spin = new float[PuffCount];
        readonly Vector4[] sheetSt = new Vector4[PuffCount];
        static readonly int MainTexSt = Shader.PropertyToID("_MainTex_ST");
        float age;
        bool built;

        // 对象池：突击射击时每秒数十团烟雾，复用实例避免反复创建 GameObject / Collider
        static readonly System.Collections.Generic.Stack<ImpactSmoke> pool = new System.Collections.Generic.Stack<ImpactSmoke>(16);

        public static void Spawn(Vector3 pos, Vector3 normal)
        {
            ImpactSmoke smoke = null;
            while (pool.Count > 0 && !smoke) smoke = pool.Pop();
            if (!smoke) smoke = new GameObject("ImpactSmoke").AddComponent<ImpactSmoke>();
            smoke.transform.position = pos + normal * 0.05f;
            smoke.gameObject.SetActive(true);
            smoke.Init(normal);
        }

        void Init(Vector3 normal)
        {
            if (!smokeMat)
            {
                var sh = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Transparent");
                smokeMat = new Material(sh) { mainTexture = BuildSmokeTex() };
            }
            if (mpb == null) mpb = new MaterialPropertyBlock();
            if (!built)
            {
                built = true;
                var quad = FxPool.GetMesh(PrimitiveType.Quad);
                for (int i = 0; i < PuffCount; i++)
                {
                    var q = new GameObject("Puff");
                    q.transform.SetParent(transform, false);
                    q.AddComponent<MeshFilter>().sharedMesh = quad;
                    var r = q.AddComponent<MeshRenderer>();
                    r.sharedMaterial = smokeMat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                    r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                    puffs[i] = q.transform;
                    renderers[i] = r;
                }
            }
            age = 0f;
            for (int i = 0; i < PuffCount; i++)
            {
                puffs[i].localPosition = Random.insideUnitSphere * 0.04f;
                velocity[i] = normal * Random.Range(0.5f, 1.3f) + Random.insideUnitSphere * 0.35f + Vector3.up * Random.Range(0.1f, 0.35f);
                startSize[i] = Random.Range(0.16f, 0.28f);
                spin[i] = Random.Range(-40f, 40f);
                sheetSt[i] = new Vector4(1f, 1f, 0f, 0f);
            }
            Tick(0f);
        }

        void Update() => Tick(Time.deltaTime);

        void Tick(float dt)
        {
            age += dt;
            float t = age / Life;
            if (t >= 1f)
            {
                gameObject.SetActive(false);
                pool.Push(this);
                return;
            }
            Camera cam = MatchContext.GetCamera();
            float alpha = 0.7f * (1f - t) * (1f - t) * Mathf.Clamp01(age * 20f);
            Vector3 camPos = cam ? cam.transform.position : Vector3.zero;
            for (int i = 0; i < PuffCount; i++)
            {
                velocity[i] *= 1f - Mathf.Clamp01(2.6f * dt);
                velocity[i].y += 0.18f * dt;
                Vector3 p = puffs[i].position + velocity[i] * dt;
                float size = startSize[i] * (1f + 3.2f * Mathf.Sqrt(t));
                puffs[i].localScale = new Vector3(size, size, size);
                if (cam)
                    puffs[i].SetPositionAndRotation(p, Quaternion.LookRotation(p - camPos) * Quaternion.Euler(0f, 0f, spin[i] * age));
                else
                    puffs[i].position = p;
                mpb.Clear();
                mpb.SetColor(ColorId, new Color(0.72f, 0.7f, 0.66f, alpha));
                mpb.SetVector(MainTexSt, sheetSt[i]);
                renderers[i].SetPropertyBlock(mpb);
            }
        }

        static Texture2D BuildSmokeTex()
        {
            const int n = 64;
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float noise = Mathf.PerlinNoise(x * 0.12f + 3.1f, y * 0.12f + 7.7f) * 0.6f + Mathf.PerlinNoise(x * 0.31f, y * 0.31f) * 0.4f;
                    float a = Mathf.Clamp01(1f - d) * Mathf.Lerp(0.45f, 1f, noise);
                    a = a * a * (3f - 2f * a);
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
                }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }
    }
}
