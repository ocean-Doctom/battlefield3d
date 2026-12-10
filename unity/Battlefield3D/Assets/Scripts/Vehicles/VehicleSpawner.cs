using UnityEngine;

namespace Battlefield3D.Match
{
    /// <summary>
    /// 全岛载具刷新器：在主干道、东侧车库仓库、中心十字街区、西侧民宅路边与北侧高地坡道刷出 8 台可驾驶载具。
    /// 复用 Assets/Resources/Vehicles/ 下的 3D 载具模型 + 网上下载的 Poly Haven CC0 涂装贴图，仅使用简化 BoxCollider（禁用 MeshCollider）。
    /// </summary>
    public class VehicleSpawner : MonoBehaviour
    {
        struct SpawnSpec
        {
            public string prefabRes;
            public string displayName;
            public Vector3 pos;
            public float yaw;
            public float topSpeed;
            public Color paintTint;
        }

        void Start()
        {
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "SaltlineTerminal")
            {
                SpawnPortVehicles();
                return;
            }
            var terrain = FindAnyObjectByType<Terrain>();
            var root = new GameObject("WorldVehicles_Container").transform;
            Texture2D paintTex = Resources.Load<Texture2D>("Textures/Vehicles/vehicle_paint_albedo");

            SpawnSpec[] specs =
            {
                new SpawnSpec { prefabRes = "Vehicles/suv",          displayName = "战术越野 SUV",   pos = new Vector3(   6f, 1.5f, -45f), yaw =  90f, topSpeed = 24f, paintTint = new Color(0.32f, 0.42f, 0.28f) },
                new SpawnSpec { prefabRes = "Vehicles/sedan-sports", displayName = "高速战术轿跑",   pos = new Vector3( -58f, 1.5f, -45f), yaw =  90f, topSpeed = 28f, paintTint = new Color(0.76f, 0.28f, 0.22f) },
                new SpawnSpec { prefabRes = "Vehicles/police",       displayName = "战术巡逻警车",   pos = new Vector3(  68f, 1.5f, -45f), yaw = -90f, topSpeed = 27f, paintTint = new Color(0.86f, 0.88f, 0.92f) },
                new SpawnSpec { prefabRes = "Vehicles/truck",        displayName = "重型军用皮卡",   pos = new Vector3( 104f, 1.5f, -10f), yaw =   0f, topSpeed = 22f, paintTint = new Color(0.58f, 0.50f, 0.34f) },
                new SpawnSpec { prefabRes = "Vehicles/suv",          displayName = "战术越野 SUV",   pos = new Vector3( 116f, 1.5f,  26f), yaw = 180f, topSpeed = 24f, paintTint = new Color(0.28f, 0.36f, 0.46f) },
                new SpawnSpec { prefabRes = "Vehicles/sedan-sports", displayName = "高速战术轿跑",   pos = new Vector3( -72f, 1.5f,  36f), yaw =  45f, topSpeed = 28f, paintTint = new Color(0.82f, 0.64f, 0.24f) },
                new SpawnSpec { prefabRes = "Vehicles/truck",        displayName = "重型军用皮卡",   pos = new Vector3(   0f, 1.5f, -96f), yaw =   0f, topSpeed = 22f, paintTint = new Color(0.38f, 0.44f, 0.36f) },
                new SpawnSpec { prefabRes = "Vehicles/police",       displayName = "战术巡逻警车",   pos = new Vector3( -12f, 6.5f,  74f), yaw = 175f, topSpeed = 27f, paintTint = new Color(0.84f, 0.87f, 0.90f) }
            };

            for (int i = 0; i < specs.Length; i++)
            {
                var sp = specs[i];
                Vector3 pos = sp.pos;
                if (terrain) pos.y = terrain.transform.position.y + terrain.SampleHeight(pos);
                if (Physics.Raycast(pos + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 12f, ~0, QueryTriggerInteraction.Ignore))
                    pos.y = hit.point.y;

                SpawnOne(sp, pos, root, paintTex);
            }
        }

        static void SpawnOne(SpawnSpec sp, Vector3 pos, Transform parent, Texture2D paintTex)
        {
            var go = new GameObject($"Vehicle_{sp.displayName}");
            go.transform.SetParent(parent, true);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, sp.yaw, 0f);

            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0.85f, 0f);
            col.size = new Vector3(1.95f, 1.6f, 4.1f);

            var prefab = Resources.Load<GameObject>(sp.prefabRes);
            if (prefab)
            {
                var model = Instantiate(prefab, go.transform);
                model.name = "ChassisModel";
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one * 1.48f;
                foreach (var c in model.GetComponentsInChildren<Collider>(true)) Destroy(c);

                // 为车身、轮胎与车窗分别赋予真实质感材质（车身叠加网上下载的 CC0 金属漆面贴图，避免纯白素模）
                var sh = Shader.Find("Standard") ?? Shader.Find("Diffuse");
                var bodyMat = new Material(sh) { color = sp.paintTint };
                if (paintTex)
                {
                    bodyMat.mainTexture = paintTex;
                    bodyMat.mainTextureScale = new Vector2(2f, 2f);
                }
                if (bodyMat.HasProperty("_Glossiness")) bodyMat.SetFloat("_Glossiness", 0.08f);
                if (bodyMat.HasProperty("_Smoothness")) bodyMat.SetFloat("_Smoothness", 0.08f);
                if (bodyMat.HasProperty("_Metallic")) bodyMat.SetFloat("_Metallic", 0.15f);

                var tireMat = new Material(sh) { color = new Color(0.11f, 0.12f, 0.13f) };
                if (tireMat.HasProperty("_Glossiness")) tireMat.SetFloat("_Glossiness", 0.05f);
                if (tireMat.HasProperty("_Smoothness")) tireMat.SetFloat("_Smoothness", 0.05f);

                var glassMat = new Material(sh) { color = new Color(0.14f, 0.22f, 0.28f) };
                if (glassMat.HasProperty("_Glossiness")) glassMat.SetFloat("_Glossiness", 0.08f);

                foreach (var r in model.GetComponentsInChildren<Renderer>(true))
                {
                    string objName = r.gameObject.name.ToLowerInvariant();
                    bool isWheel = objName.Contains("wheel") || objName.Contains("tire");
                    bool isGlass = objName.Contains("window") || objName.Contains("glass") || objName.Contains("windshield");

                    var mats = r.sharedMaterials;
                    var next = new Material[mats.Length];
                    for (int m = 0; m < mats.Length; m++)
                    {
                        string mn = mats[m] ? mats[m].name.ToLowerInvariant() : "";
                        if (isWheel || mn.Contains("tire") || mn.Contains("wheel") || mn.Contains("dark"))
                            next[m] = tireMat;
                        else if (isGlass || mn.Contains("window") || mn.Contains("glass"))
                            next[m] = glassMat;
                        else
                            next[m] = bodyMat;
                    }
                    r.sharedMaterials = next;
                }
            }
            else
            {
                // 兜底简化方盒车身
                var body = GameObject.CreatePrimitive(PrimitiveType.Cube);
                body.transform.SetParent(go.transform, false);
                body.transform.localPosition = new Vector3(0f, 0.65f, 0f);
                body.transform.localScale = new Vector3(1.9f, 0.9f, 4.0f);
                Destroy(body.GetComponent<Collider>());
                var r = body.GetComponent<Renderer>();
                if (r)
                {
                    var mat = new Material(Shader.Find("Standard") ?? Shader.Find("Diffuse")) { color = sp.paintTint };
                    if (paintTex) mat.mainTexture = paintTex;
                    if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.08f);
                    r.sharedMaterial = mat;
                }
            }

            var ctrl = go.AddComponent<VehicleController>();
            ctrl.Configure(sp.displayName, sp.topSpeed);
        }

        void SpawnPortVehicles()
        {
            var root = new GameObject("WorldVehicles_Container").transform;
            Texture2D paintTex = Resources.Load<Texture2D>("Textures/Vehicles/vehicle_paint_albedo");
            SpawnSpec[] specs =
            {
                new SpawnSpec { prefabRes = "Vehicles/suv", displayName = "战术越野 SUV", pos = new Vector3(8f, 0f, -18f), yaw = 90f, topSpeed = 24f, paintTint = new Color(0.32f, 0.42f, 0.28f) },
                new SpawnSpec { prefabRes = "Vehicles/truck", displayName = "重型军用皮卡", pos = new Vector3(-20f, 0f, -8f), yaw = 0f, topSpeed = 22f, paintTint = new Color(0.58f, 0.50f, 0.34f) },
                new SpawnSpec { prefabRes = "Vehicles/police", displayName = "战术巡逻警车", pos = new Vector3(20f, 0f, 30f), yaw = 180f, topSpeed = 27f, paintTint = new Color(0.86f, 0.88f, 0.92f) }
            };
            for (int i = 0; i < specs.Length; i++)
            {
                var sp = specs[i];
                Vector3 pos = sp.pos;
                if (Physics.Raycast(pos + Vector3.up * 6f, Vector3.down, out RaycastHit hit, 12f, ~0, QueryTriggerInteraction.Ignore))
                    pos.y = hit.point.y;
                SpawnOne(sp, pos, root, paintTex);
            }
        }
    }
}
