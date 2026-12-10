using UnityEngine;
using Battlefield3D.Combat;
using Battlefield3D.Core;

namespace Battlefield3D.Match
{
    /// <summary>
    /// 地图医疗补给装置：哑光白+红十字战术补给台（仅使用简化 BoxCollider，零 MeshCollider）。
    /// 玩家靠近自动补充血包（补满或 +2 个），使用后进入 20s 充能冷却，顶部指示灯由绿变暗并在就绪后恢复亮绿。
    /// </summary>
    public class MedSupplyStation : MonoBehaviour
    {
        [SerializeField] int refillAmount = 2;
        [SerializeField] float interactRadius = 3.2f;
        [SerializeField] float cooldownDuration = 20f;

        float cooldownTimer;
        Renderer beaconRenderer;

        static Material bodyMat;
        static Material crossMat;
        static Material readyLightMat;
        static Material coolLightMat;

        public static MedSupplyStation Spawn(Vector3 groundPos, Transform parent = null)
        {
            EnsureMats();
            var go = new GameObject("MedSupplyStation");
            if (parent) go.transform.SetParent(parent, true);
            go.transform.position = groundPos;

            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.75f, 0f);
            col.size = new Vector3(0.95f, 1.5f, 0.95f);

            AddPart(go.transform, "Pillar", PrimitiveType.Cube, new Vector3(0f, 0.65f, 0f), new Vector3(0.86f, 1.30f, 0.86f), bodyMat);
            AddPart(go.transform, "CrossH_F", PrimitiveType.Cube, new Vector3(0f, 0.78f, 0.44f), new Vector3(0.42f, 0.12f, 0.03f), crossMat);
            AddPart(go.transform, "CrossV_F", PrimitiveType.Cube, new Vector3(0f, 0.78f, 0.44f), new Vector3(0.12f, 0.42f, 0.03f), crossMat);
            AddPart(go.transform, "CrossH_B", PrimitiveType.Cube, new Vector3(0f, 0.78f, -0.44f), new Vector3(0.42f, 0.12f, 0.03f), crossMat);
            AddPart(go.transform, "CrossV_B", PrimitiveType.Cube, new Vector3(0f, 0.78f, -0.44f), new Vector3(0.12f, 0.42f, 0.03f), crossMat);

            var beacon = AddPart(go.transform, "ReadyBeacon", PrimitiveType.Cylinder, new Vector3(0f, 1.38f, 0f), new Vector3(0.55f, 0.08f, 0.55f), readyLightMat);

            var st = go.AddComponent<MedSupplyStation>();
            st.beaconRenderer = beacon.GetComponent<Renderer>();
            return st;
        }

        void Update()
        {
            if (cooldownTimer > 0f)
            {
                cooldownTimer -= Time.deltaTime;
                if (cooldownTimer <= 0f && beaconRenderer)
                    beaconRenderer.sharedMaterial = readyLightMat;
                return;
            }

            var player = MatchContext.PlayerTransform;
            var forms = CombatFormController.Instance;
            if (!player || !forms) return;
            if (forms.MedpackCount >= forms.MaxMedpacks) return;

            if ((player.position - transform.position).sqrMagnitude <= interactRadius * interactRadius)
            {
                int gained = forms.RefillMedpacks(refillAmount);
                if (gained > 0)
                {
                    cooldownTimer = cooldownDuration;
                    if (beaconRenderer) beaconRenderer.sharedMaterial = coolLightMat;
                }
            }
        }

        static GameObject AddPart(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
        {
            var p = GameObject.CreatePrimitive(type);
            p.name = name;
            p.transform.SetParent(parent, false);
            p.transform.localPosition = pos;
            p.transform.localScale = scale;
            Destroy(p.GetComponent<Collider>());
            var r = p.GetComponent<Renderer>();
            if (r) r.sharedMaterial = mat;
            return p;
        }

        static void EnsureMats()
        {
            var std = Shader.Find("Standard") ?? Shader.Find("Diffuse");
            var unlit = Shader.Find("Unlit/Color") ?? std;
            if (!bodyMat)
            {
                bodyMat = new Material(std) { color = new Color(0.86f, 0.89f, 0.91f) };
                if (bodyMat.HasProperty("_Glossiness")) bodyMat.SetFloat("_Glossiness", 0.06f);
                if (bodyMat.HasProperty("_Smoothness")) bodyMat.SetFloat("_Smoothness", 0.06f);
            }
            if (!crossMat) crossMat = new Material(unlit) { color = new Color(0.92f, 0.22f, 0.22f) };
            if (!readyLightMat) readyLightMat = new Material(unlit) { color = new Color(0.14f, 0.96f, 0.56f) };
            if (!coolLightMat) coolLightMat = new Material(std) { color = new Color(0.28f, 0.32f, 0.36f) };
        }
    }
}
