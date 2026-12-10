using UnityEngine;
using UnityEngine.SceneManagement;

namespace Battlefield3D.Core
{
    /// <summary>
    /// 城镇场景天空云层：若干团由软边面片拼成的积云，高度 210~290m，随风缓慢漂移，面片始终朝向相机。
    /// </summary>
    public class SkyClouds : MonoBehaviour
    {
        const string TownSceneName = "TownMap_Whitebox";
        const int CloudCount = 30;
        const float Area = 600f;
        static readonly Vector3 Wind = new Vector3(2.2f, 0f, 0.8f);

        static SkyClouds instance;
        static Material[] cloudMats;

        Transform[] clouds;
        Transform[] puffs;
        Vector3 lastBillboardCamPos = new Vector3(float.MinValue, 0f, 0f);
        float billboardTimer;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Bootstrap()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (instance || scene.name != TownSceneName) return;
            var go = new GameObject("SkyClouds");
            SceneManager.MoveGameObjectToScene(go, scene);
            instance = go.AddComponent<SkyClouds>();
        }

        void Awake()
        {
            if (cloudMats == null)
            {
                var sh = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Transparent");
                cloudMats = new Material[3];
                for (int i = 0; i < cloudMats.Length; i++)
                    cloudMats[i] = new Material(sh) { mainTexture = BuildPuffTex(i * 37 + 11), renderQueue = 2990 };
            }

            var rng = new System.Random(20261210);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var cloudList = new System.Collections.Generic.List<Transform>(CloudCount);
            var list = new System.Collections.Generic.List<Transform>(CloudCount * 7);
            var quadMesh = FxPool.GetMesh(PrimitiveType.Quad);
            for (int c = 0; c < CloudCount; c++)
            {
                var cloud = new GameObject("Cloud").transform;
                cloud.SetParent(transform, false);
                cloud.position = new Vector3(R(-Area, Area), R(210f, 290f), R(-Area, Area));
                cloudList.Add(cloud);
                float scale = R(0.7f, 1.5f);
                int n = rng.Next(5, 9);
                float len = R(50f, 110f) * scale;
                for (int i = 0; i < n; i++)
                {
                    var q = new GameObject("Puff");
                    q.transform.SetParent(cloud, false);
                    q.AddComponent<MeshFilter>().sharedMesh = quadMesh;
                    float t = n == 1 ? 0f : i / (float)(n - 1) - 0.5f;
                    float centre = 1f - Mathf.Abs(t) * 1.4f;
                    q.transform.localPosition = new Vector3(t * len + R(-8f, 8f), centre * R(4f, 12f) * scale, R(-18f, 18f) * scale);
                    float s = R(38f, 64f) * scale * Mathf.Lerp(0.65f, 1.15f, centre);
                    q.transform.localScale = new Vector3(s * R(1.1f, 1.5f), s, 1f);
                    var r = q.AddComponent<MeshRenderer>();
                    r.sharedMaterial = cloudMats[rng.Next(cloudMats.Length)];
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                    r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                    list.Add(q.transform);
                }
            }
            clouds = cloudList.ToArray();
            puffs = list.ToArray();
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            Camera cam = MatchContext.GetCamera();
            Vector3 camPos = cam ? cam.transform.position : Vector3.zero;
            Vector3 drift = Wind * dt;
            for (int c = 0; c < clouds.Length; c++)
            {
                var cloud = clouds[c];
                Vector3 p = cloud.position + drift;
                if (p.x > camPos.x + Area) p.x -= Area * 2f;
                else if (p.x < camPos.x - Area) p.x += Area * 2f;
                if (p.z > camPos.z + Area) p.z -= Area * 2f;
                else if (p.z < camPos.z - Area) p.z += Area * 2f;
                cloud.position = p;
            }
            if (!cam) return;

            // 高空 250m 云片朝向角变化极慢：仅在相机位移 > 6m 或每 0.25s 刷新一次 ~210 个面片旋转，省去每帧大量 Quaternion 运算
            billboardTimer -= dt;
            if (billboardTimer > 0f && (camPos - lastBillboardCamPos).sqrMagnitude < 36f) return;
            billboardTimer = 0.25f;
            lastBillboardCamPos = camPos;
            for (int i = 0; i < puffs.Length; i++)
            {
                Vector3 d = puffs[i].position - camPos;
                if (d.sqrMagnitude > 1f) puffs[i].rotation = Quaternion.LookRotation(d, Vector3.up);
            }
        }

        static Texture2D BuildPuffTex(int seed)
        {
            const int n = 128;
            var px = new Color32[n * n];
            float ox = seed * 3.7f, oy = seed * 1.9f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Sqrt(u * u + v * v * 1.25f);
                    float f = Mathf.PerlinNoise(x * 0.045f + ox, y * 0.045f + oy) * 0.55f
                            + Mathf.PerlinNoise(x * 0.11f + oy, y * 0.11f + ox) * 0.3f
                            + Mathf.PerlinNoise(x * 0.26f + ox, y * 0.26f - oy) * 0.15f;
                    float a = Mathf.Clamp01((1f - d) * 1.6f - (1f - f) * 0.9f);
                    a = a * a * (3f - 2f * a);
                    // 云底略灰、云顶亮白
                    float shade = Mathf.Lerp(0.80f, 1f, Mathf.Clamp01(v * 0.6f + 0.55f + (f - 0.5f) * 0.4f));
                    byte c = (byte)(shade * 255f);
                    px[y * n + x] = new Color32(c, c, (byte)Mathf.Min(255f, c + 6f), (byte)(a * 235f));
                }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }
    }
}
