using UnityEngine;
using Battlefield3D.Core;

namespace Battlefield3D.Combat
{
    /// <summary>
    /// 枪声表现：枪口火焰、地面弹孔、命中烟尘。不生成沿弹道拉长的圆柱或方条。
    /// 火焰贴图是自己烘焙的火球，弹孔是程序生成的。
    /// </summary>
    public static class GunshotFx
    {
        static Material flameMat;
        static Material coreMat;
        static Material[] decalMats;
        static Texture2D fireTex;

        public static void Muzzle(Vector3 pos, Vector3 forward)
        {
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
            forward.Normalize();
            EnsureFlame();
            Camera cam = MatchContext.GetCamera();
            Vector3 face = cam ? (pos - cam.transform.position) : forward;
            if (face.sqrMagnitude < 1e-6f) face = forward;
            Quaternion rot = Quaternion.LookRotation(face.normalized, Vector3.up);
            Vector3 at = pos + forward * 0.12f;
            FxPool.Spawn(PrimitiveType.Quad, coreMat, at, rot * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)),
                Vector3.one * Random.Range(0.16f, 0.24f), 0.045f);
            FxPool.Spawn(PrimitiveType.Quad, flameMat, at, rot * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)),
                Vector3.one * Random.Range(0.28f, 0.42f), 0.07f);
        }

        public static void WorldHit(Vector3 point, Vector3 normal, float decalLife = 8f)
        {
            if (normal.sqrMagnitude < 1e-6f) normal = Vector3.up;
            normal.Normalize();
            SpawnDecal(point, normal, decalLife);
            ImpactSmoke.Spawn(point, normal);
            var spark = FxPool.UnlitColor(new Color(1f, 0.72f, 0.32f));
            for (int i = 0; i < 3; i++)
            {
                Vector3 p = point + normal * 0.04f + Random.insideUnitSphere * 0.06f;
                FxPool.Spawn(PrimitiveType.Cube, spark, p, Quaternion.identity, Vector3.one * 0.03f, 0.12f);
            }
        }

        public static Material FlameMaterial(Color tint)
        {
            EnsureFlame();
            var sh = flameMat.shader;
            var m = new Material(sh) { mainTexture = fireTex, color = tint };
            return m;
        }

        static void EnsureFlame()
        {
            if (flameMat) return;
            fireTex = Resources.Load<Texture2D>("Vfx/Fireball");
            var sh = Shader.Find("Battlefield3D/FxAdditive");
            if (!sh || !sh.isSupported)
                sh = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default") ?? Shader.Find("Unlit/Transparent");
            flameMat = new Material(sh) { mainTexture = fireTex, color = new Color(1f, 0.55f, 0.16f, 1f) };
            coreMat = new Material(sh) { mainTexture = fireTex, color = new Color(1f, 0.95f, 0.72f, 1f) };
        }

        static void SpawnDecal(Vector3 pos, Vector3 normal, float life)
        {
            if (decalMats == null)
            {
                var sh = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Transparent");
                decalMats = new Material[4];
                for (int i = 0; i < decalMats.Length; i++)
                    decalMats[i] = new Material(sh) { mainTexture = BuildBulletHoleTex(1000 + i * 77) };
            }
            Vector3 up = Mathf.Abs(normal.y) > 0.95f ? Vector3.forward : Vector3.up;
            Quaternion rot = Quaternion.LookRotation(-normal, up) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            FxPool.Spawn(PrimitiveType.Quad, decalMats[Random.Range(0, decalMats.Length)],
                pos + normal * 0.012f, rot, Vector3.one * Random.Range(0.11f, 0.16f), life);
        }

        static Texture2D BuildBulletHoleTex(int seed)
        {
            const int n = 128;
            var rnd = new System.Random(seed);
            float[] ph = new float[6];
            for (int i = 0; i < ph.Length; i++) ph[i] = (float)rnd.NextDouble() * 6.283f;
            int crackCount = 4 + rnd.Next(3);
            var crackAng = new float[crackCount];
            var crackLen = new float[crackCount];
            for (int i = 0; i < crackCount; i++)
            {
                crackAng[i] = (float)rnd.NextDouble() * 6.283f;
                crackLen[i] = 0.55f + (float)rnd.NextDouble() * 0.4f;
            }
            float Wobble(float ang, float amt)
            {
                float s = 0f;
                for (int k = 0; k < ph.Length; k++) s += Mathf.Sin((k + 2) * ang + ph[k]) / (k + 1.5f);
                return 1f + amt * s;
            }
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);
                    float core = 0.17f * Wobble(ang, 0.45f);
                    float chip = 0.44f * Wobble(ang + 1.3f, 0.55f);
                    float grain = Mathf.PerlinNoise(x * 0.21f + seed, y * 0.21f);
                    float a = 0f, shade = 0.3f;
                    if (d < core)
                    {
                        a = 1f;
                        shade = 0.04f;
                    }
                    else if (d < chip)
                    {
                        float t = (d - core) / Mathf.Max(0.01f, chip - core);
                        a = (1f - Mathf.Pow(t, 0.7f)) * Mathf.Lerp(0.55f, 1f, grain);
                        shade = Mathf.Lerp(0.1f, 0.32f, t);
                    }
                    for (int i = 0; i < crackCount; i++)
                    {
                        if (d > crackLen[i] || d < core) continue;
                        float da = Mathf.Abs(Mathf.DeltaAngle(ang * Mathf.Rad2Deg, crackAng[i] * Mathf.Rad2Deg)) * Mathf.Deg2Rad;
                        float width = 0.028f * (1f - d / crackLen[i]);
                        if (da * d < width)
                        {
                            a = Mathf.Max(a, 0.9f * (1f - d / crackLen[i]));
                            shade = Mathf.Min(shade, 0.08f);
                        }
                    }
                    byte c = (byte)(shade * 255f);
                    px[y * n + x] = new Color32(c, c, c, (byte)(Mathf.Clamp01(a) * 255f));
                }
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }
    }
}
