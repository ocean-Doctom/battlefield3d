using UnityEngine;
using Battlefield3D.Combat;
using Battlefield3D.Core;

namespace Battlefield3D.Match
{
    /// <summary>
    /// 地图补给火球：金色是弹药（共享能量），红色是血包。靠近自动吸收。零 MeshCollider。
    /// </summary>
    public class EnergyOrb : MonoBehaviour
    {
        public enum SupplyKind
        {
            Ammo,
            Medkit
        }

        float energyAmount = 180f;
        float absorbRadius = 2.6f;
        Vector3 basePos;
        float phase;
        SupplyKind kind;
        Transform flameA;
        Transform flameB;
        Transform crystal;
        bool isCrystal;

        static Material ammoMat;
        static Material medMat;
        static Material ammoShell;
        static Material ammoCore;
        static Material medShell;
        static Material medCore;
        static Mesh crystalMesh;

        public static EnergyOrb Spawn(Vector3 groundPos, float amount = 180f, Transform parent = null)
        {
            return Spawn(groundPos, SupplyKind.Ammo, amount, parent);
        }

        public static EnergyOrb Spawn(Vector3 groundPos, SupplyKind kind, float amount, Transform parent)
        {
            return Spawn(groundPos, kind, amount, parent, false);
        }

        public static EnergyOrb Spawn(Vector3 groundPos, SupplyKind kind, float amount, Transform parent, bool crystal)
        {
            var go = new GameObject(crystal
                ? (kind == SupplyKind.Medkit ? "MedCore" : "AmmoCore")
                : (kind == SupplyKind.Medkit ? "MedOrb" : "AmmoOrb"));
            if (parent) go.transform.SetParent(parent, true);
            go.transform.position = groundPos + Vector3.up * 0.95f;

            Transform flameA = null;
            Transform flameB = null;
            Transform gem = null;
            if (crystal)
            {
                EnsureCrystalMats();
                var shell = kind == SupplyKind.Medkit ? medShell : ammoShell;
                var core = kind == SupplyKind.Medkit ? medCore : ammoCore;
                gem = MakeCrystal("Shell", go.transform, shell, 0.34f);
                MakeCrystal("Nucleus", gem, core, 0.41f);
            }
            else
            {
                EnsureMats();
                var mat = kind == SupplyKind.Medkit ? medMat : ammoMat;
                flameA = MakeFlame("FlameA", go.transform, mat, 0.72f);
                flameB = MakeFlame("FlameB", go.transform, mat, 0.48f);
            }

            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Marker";
            ring.transform.SetParent(go.transform, false);
            ring.transform.localPosition = new Vector3(0f, -0.72f, 0f);
            ring.transform.localScale = new Vector3(0.72f, 0.012f, 0.72f);
            Object.Destroy(ring.GetComponent<Collider>());
            var rr = ring.GetComponent<Renderer>();
            if (rr)
            {
                rr.sharedMaterial = FxPool.UnlitColor(crystal
                    ? (kind == SupplyKind.Medkit ? new Color(0.72f, 0.28f, 0.34f) : new Color(0.45f, 0.78f, 0.95f))
                    : (kind == SupplyKind.Medkit ? new Color(0.85f, 0.16f, 0.08f) : new Color(1f, 0.72f, 0.22f)));
                rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            var orb = go.AddComponent<EnergyOrb>();
            orb.energyAmount = amount;
            orb.kind = kind;
            orb.basePos = go.transform.position;
            orb.phase = Random.Range(0f, 6.28f);
            orb.flameA = flameA;
            orb.flameB = flameB;
            orb.crystal = gem;
            orb.isCrystal = crystal;
            return orb;
        }

        static Transform MakeFlame(string name, Transform parent, Material mat, float scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = FxPool.GetMesh(PrimitiveType.Quad);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        void Update()
        {
            var player = MatchContext.PlayerTransform;
            Vector3 curPos = basePos;
            float sqToPlayer = player ? ((player.position + Vector3.up * 0.9f) - basePos).sqrMagnitude : float.MaxValue;

            if (sqToPlayer <= 65f * 65f)
            {
                curPos = basePos + Vector3.up * (Mathf.Sin(Time.time * 2.2f + phase) * 0.14f);
                transform.position = curPos;
                if (isCrystal && crystal)
                    crystal.Rotate(0f, 42f * Time.deltaTime, 18f * Time.deltaTime, Space.Self);
                Camera cam = MatchContext.GetCamera();
                if (cam && flameA)
                {
                    Vector3 toCam = flameA.position - cam.transform.position;
                    if (toCam.sqrMagnitude > 1e-6f)
                    {
                        Quaternion face = Quaternion.LookRotation(toCam.normalized, Vector3.up);
                        flameA.rotation = face * Quaternion.Euler(0f, 0f, Time.time * 48f + phase);
                        if (flameB) flameB.rotation = face * Quaternion.Euler(0f, 0f, -Time.time * 70f);
                    }
                }
            }

            var forms = CombatFormController.Instance;
            if (!player || !forms) return;
            if (((player.position + Vector3.up * 0.9f) - curPos).sqrMagnitude > absorbRadius * absorbRadius)
                return;

            if (kind == SupplyKind.Medkit)
            {
                if (forms.MedpackCount >= forms.MaxMedpacks) return;
                if (forms.RefillMedpacks(1) <= 0) return;
            }
            else
            {
                if (forms.CurrentEnergy >= forms.MaxEnergy - 0.5f) return;
                forms.AddEnergy(energyAmount);
            }
            BattleAudioManager.PlayEnergyOrb();
            Destroy(gameObject);
        }

        static void EnsureMats()
        {
            if (!ammoMat) ammoMat = GunshotFx.FlameMaterial(new Color(1f, 0.78f, 0.32f, 1f));
            if (!medMat) medMat = GunshotFx.FlameMaterial(new Color(1f, 0.28f, 0.12f, 1f));
        }

        static Transform MakeCrystal(string name, Transform parent, Material mat, float scale)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = CrystalMesh();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        static void EnsureCrystalMats()
        {
            if (ammoShell) return;
            ammoShell = CrystalMat(new Color(0.55f, 0.82f, 1f, 0.38f), 0.9f);
            ammoCore = CrystalMat(new Color(0.75f, 0.95f, 1f, 0.92f), 0.96f);
            medShell = CrystalMat(new Color(1f, 0.35f, 0.42f, 0.4f), 0.9f);
            medCore = CrystalMat(new Color(1f, 0.72f, 0.78f, 0.92f), 0.96f);
        }

        static Material CrystalMat(Color color, float gloss)
        {
            var sh = Shader.Find("Standard") ?? Shader.Find("Legacy Shaders/Transparent/Diffuse") ?? Shader.Find("Sprites/Default");
            var m = new Material(sh);
            if (m.HasProperty("_Mode"))
            {
                m.SetFloat("_Mode", 3f);
                m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.DisableKeyword("_ALPHATEST_ON");
                m.EnableKeyword("_ALPHABLEND_ON");
                m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                m.renderQueue = 3000;
            }
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            else m.color = color;
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.05f);
            return m;
        }

        static Mesh CrystalMesh()
        {
            if (crystalMesh) return crystalMesh;
            const int lat = 8;
            const int lon = 14;
            var v = new Vector3[(lat + 1) * (lon + 1)];
            var nrm = new Vector3[v.Length];
            int vi = 0;
            for (int y = 0; y <= lat; y++)
            {
                float phi = y / (float)lat * Mathf.PI;
                for (int x = 0; x <= lon; x++)
                {
                    float theta = x / (float)lon * Mathf.PI * 2f;
                    var p = new Vector3(Mathf.Sin(phi) * Mathf.Cos(theta), Mathf.Cos(phi), Mathf.Sin(phi) * Mathf.Sin(theta));
                    v[vi] = p * 0.5f;
                    nrm[vi] = p;
                    vi++;
                }
            }
            var tris = new int[lat * lon * 6];
            int ti = 0;
            for (int y = 0; y < lat; y++)
            {
                for (int x = 0; x < lon; x++)
                {
                    int a = y * (lon + 1) + x;
                    int b = a + lon + 1;
                    tris[ti++] = a;
                    tris[ti++] = b;
                    tris[ti++] = a + 1;
                    tris[ti++] = a + 1;
                    tris[ti++] = b;
                    tris[ti++] = b + 1;
                }
            }
            crystalMesh = new Mesh { name = "CrystalCore" };
            crystalMesh.vertices = v;
            crystalMesh.normals = nrm;
            crystalMesh.triangles = tris;
            return crystalMesh;
        }
    }
}
