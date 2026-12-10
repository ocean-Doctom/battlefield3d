using System.Collections.Generic;
using UnityEngine;
using Battlefield3D.Combat;
using Battlefield3D.Core;

namespace Battlefield3D.Match
{
    /// <summary>
    /// 运行时为 TownMap 全部 109 栋建筑自动安装可开关门扇（不改动场景文件，零 MeshCollider）：
    /// - 扫描所有建筑的 Lintel（门楣）与 DoorStep（门前踏步）精准定位门洞宽度、朝向与高度；
    /// - 集中管理全部 BuildingDoor 的靠近自动开门（和平精英手感）与 [F] 手动开关动画。
    /// </summary>
    public class BuildingDoorInstaller : MonoBehaviour
    {
        public static BuildingDoorInstaller Instance { get; private set; }

        static Material woodDoorMat;
        static Material steelDoorMat;
        static Material handleMat;

        Transform doorsRoot;
        readonly List<Vector3> installedPositions = new List<Vector3>(320);
        readonly List<Bounds> windowBoundsScratch = new List<Bounds>(64);
        readonly List<Vector3> windowCenters = new List<Vector3>(64);
        readonly RaycastHit[] floorRayBuf = new RaycastHit[12];
        readonly RaycastHit[] sideRayBuf = new RaycastHit[12];
        readonly Collider[] overlapBuf = new Collider[24];
        float proximityTimer;
        bool installed;

        public static BuildingDoorInstaller EnsureInstalled()
        {
            if (Instance)
            {
                if (!Instance.installed) Instance.InstallAllDoors();
                return Instance;
            }
            var go = new GameObject("BuildingDoorManager");
            Instance = go.AddComponent<BuildingDoorInstaller>();
            Instance.InstallAllDoors();
            return Instance;
        }

        void Awake()
        {
            if (Instance && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void InstallAllDoors()
        {
            if (installed) return;
            installed = true;
            EnsureMaterials();

            doorsRoot = new GameObject("RuntimeBuildingDoors").transform;
            doorsRoot.SetParent(transform, false);
            installedPositions.Clear();

            var townObj = GameObject.Find("TownMap");
            if (!townObj) return;

            var townTr = townObj.transform;
            int childCount = townTr.childCount;
            for (int i = 0; i < childCount; i++)
            {
                var building = townTr.GetChild(i);
                if (!building || !building.gameObject.activeInHierarchy) continue;
                InstallDoorsForBuilding(building);
            }
        }

        public static void RemoveDoorsNear(Vector3 worldPos, float radius)
        {
            float rSq = radius * radius;
            for (int i = BuildingDoor.AllDoors.Count - 1; i >= 0; i--)
            {
                var d = BuildingDoor.AllDoors[i];
                if (!d) continue;
                Vector3 diff = d.CenterWorld - worldPos;
                diff.y = 0f;
                if (diff.sqrMagnitude <= rSq)
                    Destroy(d.gameObject);
            }
        }

        void InstallDoorsForBuilding(Transform building)
        {
            bool isIndustrial = building.name.StartsWith("B6") || building.name.StartsWith("B7")
                || building.name.Contains("Warehouse") || building.name.Contains("Garage");

            // 先收集本栋建筑所有窗台/玻璃/窗框，杜绝把窗户过梁或窗旁玻璃当成门洞
            windowBoundsScratch.Clear();
            windowCenters.Clear();
            bool hasAnyLintel = false;
            var allChildren = building.GetComponentsInChildren<Transform>(false);
            for (int i = 0; i < allChildren.Length; i++)
            {
                var t = allChildren[i];
                if (!t || t == building) continue;
                string n = t.name;
                if (n == "Lintel") hasAnyLintel = true;
                else if (n == "Sill" || n == "Glass" || n == "WindowFrame" || n == "Rail")
                {
                    var mr = t.GetComponent<Renderer>();
                    if (mr) windowBoundsScratch.Add(mr.bounds);
                    if (n == "Glass" || n == "WindowFrame")
                        windowCenters.Add(t.position);
                }
            }

            // 第一遍：扫描门楣 Lintel（过滤掉下方含窗台/玻璃/窗框/隔墙的所有窗户过梁）
            for (int i = 0; i < allChildren.Length; i++)
            {
                var t = allChildren[i];
                if (!t || t == building) continue;
                if (t.name == "Lintel")
                {
                    TrySpawnDoorFromLintel(t, building, isIndustrial);
                }
            }

            // 第二遍：仅针对无 Lintel 的现代公建/大厅/射击馆（Modern_2F / Pavilion_2F_GFP / Shooting_2F_Hall），通过 DoorStep 补齐大门
            if (!hasAnyLintel)
            {
                for (int i = 0; i < allChildren.Length; i++)
                {
                    var t = allChildren[i];
                    if (!t || t == building) continue;
                    if (t.name == "DoorStep")
                    {
                        TrySpawnDoorFromStep(t, building, isIndustrial);
                    }
                }
            }
        }

        void TrySpawnDoorFromLintel(Transform lintel, Transform building, bool industrial)
        {
            var r = lintel.GetComponent<Renderer>();
            if (!r) return;

            Vector3 lossy = lintel.lossyScale;
            float sx = Mathf.Abs(lossy.x);
            float sz = Mathf.Abs(lossy.z);
            bool alongLocalX = sx >= sz;
            float width = alongLocalX ? sx : sz;
            if (width < 0.85f || width > 4.6f) return;

            Bounds b = r.bounds;
            // 这条过梁正下方就是窗玻璃/窗框：它是窗上墙，不是门楣
            if (LintelSitsOnWindow(b)) return;

            float topY = b.min.y;
            if (!TrySampleWalkableFloorBelow(b.center.x, topY - 0.08f, b.center.z, out float floorY))
                return;

            float rawH = topY - floorY;
            if (rawH < 1.85f || rawH > 5.0f) return;
            float doorH = Mathf.Clamp(rawH, 1.95f, 4.5f);

            // 门的局部 +X 沿门宽方向，局部 +Z 为门法线方向
            Vector3 rightDir = alongLocalX ? lintel.right : lintel.forward;
            rightDir.y = 0f;
            if (rightDir.sqrMagnitude < 0.01f) rightDir = Vector3.right;
            rightDir.Normalize();
            Vector3 forwardDir = Vector3.Cross(Vector3.up, rightDir).normalized;
            Quaternion rot = Quaternion.LookRotation(forwardDir, Vector3.up);

            Vector3 center = new Vector3(b.center.x, floorY + doorH * 0.5f, b.center.z);
            if (HasNearbyDoor(center, 1.55f)) return;

            // 核心校验：真实门洞下方必须完全净空（无 Sill 窗台、无 Glass 玻璃、无 WindowFrame 窗框、无 Wall 墙垛）
            if (!IsClearDoorwayOpening(building, center, rot, width, doorH))
                return;
            if (DoorCoversWindow(center, rot, width, doorH))
                return;

            SpawnDoorLeaf(center, rot, width, doorH, industrial || width > 2.2f);
        }

        void TrySpawnDoorFromStep(Transform step, Transform building, bool industrial)
        {
            var r = step.GetComponent<Renderer>();
            if (!r) return;

            Vector3 lossy = step.lossyScale;
            float sx = Mathf.Abs(lossy.x);
            float sz = Mathf.Abs(lossy.z);
            bool alongLocalX = sx >= sz;
            float stepWidth = alongLocalX ? sx : sz;
            float doorW = Mathf.Clamp(stepWidth - 1.15f, 1.15f, 3.6f);

            Vector3 rightDir = alongLocalX ? step.right : step.forward;
            rightDir.y = 0f;
            if (rightDir.sqrMagnitude < 0.01f) rightDir = Vector3.right;
            rightDir.Normalize();
            Vector3 normalDir = Vector3.Cross(Vector3.up, rightDir).normalized;

            Bounds sb = r.bounds;
            Vector3 toBld = building.position - sb.center;
            toBld.y = 0f;
            if (Vector3.Dot(normalDir, toBld) < 0f) normalDir = -normalDir;

            // 测试朝内方向是否确实落在建筑首层地板上，否则翻转法线（兼容异形凹口）
            Vector3 doorwayXZ = sb.center + normalDir * 0.52f;
            if (!TrySampleWalkableFloorBelow(doorwayXZ.x, sb.max.y + 1.2f, doorwayXZ.z, out float floorY))
            {
                normalDir = -normalDir;
                doorwayXZ = sb.center + normalDir * 0.52f;
                if (!TrySampleWalkableFloorBelow(doorwayXZ.x, sb.max.y + 1.2f, doorwayXZ.z, out floorY))
                    return;
            }

            float doorH = 2.35f;
            Quaternion rot = Quaternion.LookRotation(normalDir, Vector3.up);
            Vector3 probeOrigin = new Vector3(doorwayXZ.x, floorY + 1.1f, doorwayXZ.z);

            // 向左右两侧门框立柱测距，精确适配实际门洞净宽（防止门扇过宽盖住门旁窗户）
            if (TryMeasureJambSpan(building, probeOrigin, rightDir, out float exactCenterOffset, out float exactWidth))
            {
                doorwayXZ += rightDir * exactCenterOffset;
                doorW = Mathf.Clamp(exactWidth, 1.05f, 3.6f);
            }

            Vector3 center = new Vector3(doorwayXZ.x, floorY + doorH * 0.5f, doorwayXZ.z);
            if (HasNearbyDoor(center, 2.0f)) return;
            if (!IsClearDoorwayOpening(building, center, rot, doorW, doorH))
                return;
            if (DoorCoversWindow(center, rot, doorW, doorH))
                return;

            SpawnDoorLeaf(center, rot, doorW, doorH, industrial || doorW > 2.1f);
        }

        void SpawnDoorLeaf(Vector3 center, Quaternion rot, float width, float height, bool steel)
        {
            installedPositions.Add(center);

            var root = new GameObject("BuildingDoor");
            root.transform.SetParent(doorsRoot, false);
            root.transform.position = center;
            root.transform.rotation = rot;

            // 铰链置于门左侧边缘
            var hinge = new GameObject("Hinge").transform;
            hinge.SetParent(root.transform, false);
            hinge.localPosition = new Vector3(-width * 0.5f, 0f, 0f);

            var leaf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leaf.name = "DoorLeaf";
            leaf.transform.SetParent(hinge, false);
            leaf.transform.localPosition = new Vector3(width * 0.5f, 0f, 0f);
            leaf.transform.localScale = new Vector3(Mathf.Max(0.75f, width - 0.06f), height - 0.04f, 0.08f);
            var lr = leaf.GetComponent<Renderer>();
            if (lr) lr.sharedMaterial = steel ? steelDoorMat : woodDoorMat;

            // 黄铜门把手（无碰撞体）
            var handle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            handle.name = "Handle";
            Destroy(handle.GetComponent<Collider>());
            handle.transform.SetParent(hinge, false);
            handle.transform.localPosition = new Vector3(Mathf.Max(0.45f, width - 0.22f), -0.10f, 0f);
            handle.transform.localScale = new Vector3(0.14f, 0.05f, 0.16f);
            var hr = handle.GetComponent<Renderer>();
            if (hr) hr.sharedMaterial = handleMat;

            var door = root.AddComponent<BuildingDoor>();
            door.Initialize(hinge, leaf.GetComponent<Collider>(), center);
        }

        bool LintelSitsOnWindow(Bounds lintel)
        {
            float down = 3.5f;
            var probe = new Bounds(
                new Vector3(lintel.center.x, lintel.min.y - down * 0.5f, lintel.center.z),
                new Vector3(Mathf.Max(0.08f, lintel.size.x - 0.16f), down, Mathf.Max(0.08f, lintel.size.z - 0.16f)));
            for (int i = 0; i < windowBoundsScratch.Count; i++)
            {
                if (probe.Intersects(windowBoundsScratch[i])) return true;
            }
            for (int i = 0; i < windowCenters.Count; i++)
            {
                Vector3 p = windowCenters[i];
                if (p.y > lintel.min.y + 0.02f || p.y < lintel.min.y - 4.0f) continue;
                if (p.x < probe.min.x || p.x > probe.max.x || p.z < probe.min.z || p.z > probe.max.z) continue;
                return true;
            }
            return false;
        }

        bool DoorCoversWindow(Vector3 center, Quaternion rot, float width, float height)
        {
            float halfW = Mathf.Max(0.35f, width * 0.5f - 0.06f);
            float halfH = Mathf.Max(0.4f, height * 0.5f - 0.05f);
            Quaternion inv = Quaternion.Inverse(rot);
            for (int i = 0; i < windowCenters.Count; i++)
            {
                Vector3 local = inv * (windowCenters[i] - center);
                if (Mathf.Abs(local.z) > 0.55f) continue;
                if (Mathf.Abs(local.x) <= halfW && Mathf.Abs(local.y) <= halfH)
                    return true;
            }
            return false;
        }

        bool HasNearbyDoor(Vector3 pos, float radiusSq = 1.55f)
        {
            for (int i = 0; i < installedPositions.Count; i++)
            {
                Vector3 d = installedPositions[i] - pos;
                if (Mathf.Abs(d.y) < 1.5f && (d.x * d.x + d.z * d.z) < radiusSq)
                    return true;
            }
            return false;
        }

        bool IsClearDoorwayOpening(Transform building, Vector3 center, Quaternion rot, float width, float height)
        {
            float halfW = Mathf.Max(0.18f, width * 0.5f - 0.14f);
            float halfH = Mathf.Max(0.25f, height * 0.5f - 0.16f);

            // 1. 渲染包围盒复核：门洞内绝不能包含任何窗框/玻璃/窗台/栏杆（即便无碰撞体也能拦截）
            Vector3 worldHalf = rot * new Vector3(halfW, 0f, 0f);
            Vector3 worldDepth = rot * new Vector3(0f, 0f, 0.22f);
            Vector3 ext = new Vector3(
                Mathf.Abs(worldHalf.x) + Mathf.Abs(worldDepth.x) + 0.04f,
                halfH,
                Mathf.Abs(worldHalf.z) + Mathf.Abs(worldDepth.z) + 0.04f);
            var doorAabb = new Bounds(center, ext * 2f);
            for (int i = 0; i < windowBoundsScratch.Count; i++)
            {
                if (doorAabb.Intersects(windowBoundsScratch[i]))
                    return false;
            }

            // 2. 物理碰撞体复核：门洞净空区内不能有任何墙体、窗台或玻璃碰撞体
            int hits = Physics.OverlapBoxNonAlloc(
                center, new Vector3(halfW, halfH, 0.20f), overlapBuf, rot, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                var c = overlapBuf[i];
                if (!c || !c.transform.IsChildOf(building)) continue;
                string n = c.gameObject.name;
                if (n == "Sill" || n == "Glass" || n == "WindowFrame" || n == "Wall" || n == "Rail" || n == "Trim")
                    return false;
                if (c.GetComponent<BreakableGlass>() != null)
                    return false;
            }
            return true;
        }

        bool TryMeasureJambSpan(Transform building, Vector3 origin, Vector3 rightDir, out float centerOffset, out float clearWidth)
        {
            centerOffset = 0f;
            clearWidth = 0f;
            if (!TryRayToBuildingWall(building, origin, -rightDir, 2.4f, out float leftDist)) return false;
            if (!TryRayToBuildingWall(building, origin, rightDir, 2.4f, out float rightDist)) return false;
            float span = leftDist + rightDist;
            if (span < 0.95f || span > 3.8f) return false;
            centerOffset = (rightDist - leftDist) * 0.5f;
            clearWidth = span;
            return true;
        }

        bool TryRayToBuildingWall(Transform building, Vector3 origin, Vector3 dir, float maxDist, out float bestDist)
        {
            bestDist = float.MaxValue;
            float windowDist = float.MaxValue;
            int count = Physics.RaycastNonAlloc(origin, dir, sideRayBuf, maxDist, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var c = sideRayBuf[i].collider;
                if (!c || !c.transform.IsChildOf(building)) continue;
                string n = c.gameObject.name;
                float dist = sideRayBuf[i].distance;
                if (n == "Glass" || n == "WindowFrame" || n == "Sill" || n == "Rail")
                {
                    if (dist < windowDist) windowDist = dist;
                }
                else if ((n == "Wall" || n == "Trim") && dist < bestDist)
                {
                    bestDist = dist;
                }
            }
            // 最近的是窗户而不是墙垛：这一侧是窗，不能把窗宽算进门洞
            if (windowDist <= bestDist) return false;
            return bestDist < float.MaxValue;
        }

        bool TrySampleWalkableFloorBelow(float x, float startY, float z, out float floorY)
        {
            floorY = 0f;
            int count = Physics.RaycastNonAlloc(
                new Vector3(x, startY, z), Vector3.down, floorRayBuf, 5.2f, ~0, QueryTriggerInteraction.Ignore);
            float bestY = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                var col = floorRayBuf[i].collider;
                if (!col) continue;
                string n = col.gameObject.name;
                // 严禁把窗台(Sill)、窗玻璃(Glass)、墙体(Wall)或栏杆当作门底地面
                if (n == "Sill" || n == "Glass" || n == "WindowFrame" || n == "Wall"
                    || n == "Lintel" || n == "Rail" || n == "Trim" || n == "Sign" || n == "DoorLeaf")
                    continue;
                if (col.GetComponent<BreakableGlass>() != null) continue;

                float py = floorRayBuf[i].point.y;
                if (py < startY - 0.15f && py > bestY)
                    bestY = py;
            }
            if (bestY <= float.MinValue) return false;
            floorY = bestY;
            return true;
        }

        void Update()
        {
            var doors = BuildingDoor.AllDoors;
            int count = doors.Count;
            if (count == 0) return;

            float dt = Mathf.Min(Time.deltaTime, 0.05f);

            // 1. 玩家手动按交互键开关最近一扇门（当不在铁门安装炸弹范围内时）
            var playerTr = MatchContext.PlayerTransform;
            if (playerTr && InputRouter.Current.GetInteractDown())
            {
                var vault = StageCampaignManager.Instance ? StageCampaignManager.Instance.ActiveVault : null;
                bool plantingVault = vault && vault.State == VaultState.Locked && vault.CanPlayerPlant(playerTr.position);
                if (!plantingVault)
                {
                    BuildingDoor nearest = null;
                    float bestSq = 2.6f * 2.6f;
                    Vector3 pp = playerTr.position;
                    for (int i = 0; i < count; i++)
                    {
                        var d = doors[i];
                        if (!d) continue;
                        Vector3 diff = d.CenterWorld - pp;
                        if (Mathf.Abs(diff.y) > 2.2f) continue;
                        float sq = diff.x * diff.x + diff.z * diff.z;
                        if (sq < bestSq) { bestSq = sq; nearest = d; }
                    }
                    if (nearest) nearest.Toggle(pp);
                }
            }

            // 2. 节流检测玩家与士兵靠近自动推开门（和平精英式顺畅进出）
            proximityTimer -= dt;
            if (proximityTimer <= 0f)
            {
                proximityTimer = 0.12f;
                var allTeams = TeamComponent.AllActive;
                const float autoOpenSq = 2.15f * 2.15f;

                for (int i = 0; i < count; i++)
                {
                    var d = doors[i];
                    if (!d) continue;
                    Vector3 dc = d.CenterWorld;
                    for (int t = 0; t < allTeams.Count; t++)
                    {
                        var tc = allTeams[t];
                        if (!tc) continue;
                        Vector3 tp = tc.transform.position;
                        if (Mathf.Abs(tp.y + 1.0f - dc.y) > 2.0f) continue;
                        float dx = tp.x - dc.x;
                        float dz = tp.z - dc.z;
                        if (dx * dx + dz * dz <= autoOpenSq)
                        {
                            d.SetOpen(true, tp, true);
                            break;
                        }
                    }
                }
            }

            // 3. 推进所有门扇平滑开合动画
            for (int i = 0; i < count; i++)
            {
                if (doors[i]) doors[i].TickAnimation(dt);
            }
        }

        static void EnsureMaterials()
        {
            if (woodDoorMat) return;
            var sh = Shader.Find("Standard") ?? Shader.Find("Unlit/Color");

            woodDoorMat = new Material(sh) { color = new Color(0.42f, 0.28f, 0.17f) };
            if (woodDoorMat.HasProperty("_Glossiness")) woodDoorMat.SetFloat("_Glossiness", 0.06f);
            if (woodDoorMat.HasProperty("_Metallic")) woodDoorMat.SetFloat("_Metallic", 0f);

            steelDoorMat = new Material(sh) { color = new Color(0.28f, 0.32f, 0.36f) };
            if (steelDoorMat.HasProperty("_Glossiness")) steelDoorMat.SetFloat("_Glossiness", 0.08f);
            if (steelDoorMat.HasProperty("_Metallic")) steelDoorMat.SetFloat("_Metallic", 0.25f);

            handleMat = new Material(sh) { color = new Color(0.86f, 0.72f, 0.32f) };
            if (handleMat.HasProperty("_Glossiness")) handleMat.SetFloat("_Glossiness", 0.08f);
            if (handleMat.HasProperty("_Metallic")) handleMat.SetFloat("_Metallic", 0.45f);
        }
    }
}
