using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine.AI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class TownMapGenerator
{
    const string ScenePath = "Assets/Scenes/TownMap_Whitebox.unity";
    const string JsonPath = "Assets/Data/town_layout.json";
    const string PrefabDir = "Assets/Prefabs/Buildings";
    const string MatDir = "Assets/Art/Whitebox";
    const string TerrainDir = "Assets/Art/Terrain";
    const float FloorH = 3.5f;
    const float Slope = 31f;
    const float WallT = 0.3f;
    const float FoundationDepth = 1.5f;
    const float PlinthH = 0.32f;
    const float TerrainSize = 650f;
    const float TerrainBaseY = -5.0f;
    const float TerrainMaxH = 60.0f;

    static Shader shader;
    static Material wallMat, slabMat, stepMat, foundationMat;
    static Material sidewalkMat, curbMat, lineWhiteMat, lineYellowMat;
    static Material roadMat, dirtMat, yardMat, groundMat, hillMat, trunkMat, leafMat, seaMat, crateMat, bagMat;
    static Material sandMat, bushMat, rockMat, carMat, barrierMat;
    static Material natureTreeMat, naturePalmMat, natureBushMat, natureRockMat, natureGrassMat;
    const string NatureModelRoot = "Assets/Models/Environment/Nature/";
    const string FoliageFolder = "Realistic";
    const string FoliageTexDir = "Assets/Textures/Environment/Foliage/";
    static readonly string[] InlandTrees = {
        "tree_broad_A.fbx", "tree_broad_B.fbx", "tree_broad_C.fbx", "tree_tropical_A.fbx",
        "tree_tropical_B.fbx", "tree_pine_A.fbx", "tree_pine_B.fbx", "tree_pine_C.fbx"
    };
    static readonly string[] CoastTrees = {
        "tree_palm_A.fbx", "tree_palm_B.fbx", "tree_palm_C.fbx"
    };
    static readonly string[] BushModels = {
        "bush_A.fbx", "bush_B.fbx", "bush_C.fbx"
    };
    static readonly Dictionary<string, Material> foliageMats = new Dictionary<string, Material>();
    static readonly string[] RockModels = {
        "rock_largeA.fbx", "rock_largeC.fbx", "rock_tallA.fbx", "rock_smallC.fbx",
        "stone_largeB.fbx", "stone_tallC.fbx"
    };
    static readonly string[] GrassModels = {
        "grass_tuft_A.fbx", "grass_tuft_B.fbx"
    };
    static readonly Color Asphalt = new Color(0.231f, 0.243f, 0.259f);
    static readonly Color Sand = new Color(0.722f, 0.651f, 0.494f); // #B8A67E
    static readonly Color GrassCol = new Color(0.353f, 0.388f, 0.267f); // #5A6344
    static readonly Color RockCol = new Color(0.400f, 0.384f, 0.357f); // #66625B
    static IslandFile island;
    static Terrain activeTerrain;

    [MenuItem("Tools/Generate Town Map")]
    public static void Generate()
    {
        PrepareAssets();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        BuildScene(scene);
    }

    static void PrepareAssets()
    {
        Directory.CreateDirectory(Abs("Assets/Scenes"));
        Directory.CreateDirectory(Abs("Assets/Data"));
        Directory.CreateDirectory(Abs(PrefabDir));
        Directory.CreateDirectory(Abs(MatDir));
        Directory.CreateDirectory(Abs(TerrainDir));
        AssetDatabase.Refresh();
        shader = Shader.Find("Standard") ?? Shader.Find("Diffuse") ?? Shader.Find("Unlit/Color");

        island = JsonUtility.FromJson<IslandFile>(File.ReadAllText(Abs(JsonPath)));
        if (island == null || island.buildings == null || island.buildings.Length == 0)
            throw new System.InvalidOperationException("town_layout.json 没有建筑");

        var red = Mat("f3", new Color(0.55f, 0.12f, 0.12f));
        var orange = Mat("f2", new Color(0.86f, 0.38f, 0.14f));
        var yellow = Mat("f1", new Color(0.93f, 0.78f, 0.32f));
        var blue = Mat("warehouse", new Color(0.45f, 0.56f, 0.64f));
        var church = Mat("church", new Color(0.12f, 0.2f, 0.4f));
        slabMat = Mat("slab", new Color(0.72f, 0.7f, 0.66f));
        foundationMat = Mat("foundation", new Color(0.38f, 0.37f, 0.35f));
        stepMat = Mat("step", new Color(0.55f, 0.54f, 0.5f));
        roadMat = Mat("road", Asphalt);
        dirtMat = Mat("dirt", new Color(0.42f, 0.34f, 0.24f));
        yardMat = Mat("yard", new Color(0.45f, 0.44f, 0.40f));
        groundMat = Mat("ground", GrassCol);
        hillMat = Mat("hill", GrassCol);
        seaMat = MatOcean("sea", new Color(0.10f, 0.32f, 0.43f, 0.72f));
        sandMat = Mat("sand", Sand);
        crateMat = Mat("crate", new Color(0.40f, 0.32f, 0.22f));
        bagMat = Mat("sandbag", new Color(0.48f, 0.44f, 0.32f));
        trunkMat = Mat("trunk", new Color(0.32f, 0.24f, 0.16f));
        leafMat = Mat("leaf", new Color(0.24f, 0.36f, 0.18f));
        bushMat = Mat("bush", new Color(0.24f, 0.32f, 0.16f));
        rockMat = Mat("rock", new Color(0.42f, 0.40f, 0.36f));
        carMat = Mat("car", new Color(0.18f, 0.19f, 0.20f));
        barrierMat = Mat("barrier", new Color(0.54f, 0.53f, 0.50f));
        sidewalkMat = Mat("sidewalk", new Color(0.62f, 0.61f, 0.58f));
        curbMat = Mat("curb", new Color(0.70f, 0.69f, 0.66f));
        lineWhiteMat = Mat("road_line_white", new Color(0.86f, 0.86f, 0.82f));
        lineYellowMat = Mat("road_line_yellow", new Color(0.86f, 0.66f, 0.12f));
        const string RoadTex = "Assets/Textures/Environment/Road/";
        ConfigureFoliageTexture(RoadTex + "Road_Asphalt_Albedo.jpg", false, false);
        ConfigureFoliageTexture(RoadTex + "Road_Asphalt_Normal.jpg", true, false);
        ConfigureFoliageTexture(RoadTex + "Sidewalk_Pavers_Albedo.jpg", false, false);
        ConfigureFoliageTexture(RoadTex + "Sidewalk_Pavers_Normal.jpg", true, false);
        BindPhoto(roadMat, RoadTex + "Road_Asphalt_Albedo.jpg", RoadTex + "Road_Asphalt_Normal.jpg", Vector2.one);
        BindPhoto(sidewalkMat, RoadTex + "Sidewalk_Pavers_Albedo.jpg", RoadTex + "Sidewalk_Pavers_Normal.jpg", Vector2.one);
        BindPhoto(curbMat, "Assets/Textures/Environment/Concrete/Concrete_Albedo.jpg", "Assets/Textures/Environment/Concrete/Concrete_Normal.jpg", Vector2.one);
        if (sidewalkMat.HasProperty("_Color")) sidewalkMat.SetColor("_Color", new Color(0.92f, 0.92f, 0.9f));
        if (curbMat.HasProperty("_Color")) curbMat.SetColor("_Color", new Color(0.86f, 0.86f, 0.84f));
        BindPhoto(sandMat, "Assets/Textures/Environment/Sand/Sand_Albedo.jpg", "Assets/Textures/Environment/Sand/Sand_Normal.jpg", new Vector2(3f, 3f));
        BindPhoto(dirtMat, "Assets/Textures/Environment/GrassDirt/GrassDirt_Albedo.jpg", "Assets/Textures/Environment/GrassDirt/GrassDirt_Normal.jpg", new Vector2(3f, 3f));
        BindPhoto(groundMat, "Assets/Textures/Environment/GrassDirt/GrassDirt_Albedo.jpg", "Assets/Textures/Environment/GrassDirt/GrassDirt_Normal.jpg", new Vector2(4f, 4f));
        BindPhoto(hillMat, "Assets/Textures/Environment/GrassDirt/GrassDirt_Albedo.jpg", "Assets/Textures/Environment/GrassDirt/GrassDirt_Normal.jpg", new Vector2(4f, 4f));
        if (roadMat.HasProperty("_Color")) roadMat.SetColor("_Color", Color.white);
        if (sandMat.HasProperty("_Color")) sandMat.SetColor("_Color", Color.white);
        if (groundMat.HasProperty("_Color")) groundMat.SetColor("_Color", Color.white);
        if (hillMat.HasProperty("_Color")) hillMat.SetColor("_Color", Color.white);
        if (dirtMat.HasProperty("_Color")) dirtMat.SetColor("_Color", new Color(0.72f, 0.62f, 0.42f));
        natureTreeMat = NatureMat("tree", new Color(0.58f, 0.66f, 0.40f));
        naturePalmMat = NatureMat("palm", new Color(0.46f, 0.58f, 0.32f));
        natureBushMat = NatureMat("bush", new Color(0.40f, 0.52f, 0.28f));
        natureRockMat = NatureMat("rock", new Color(0.72f, 0.70f, 0.66f));
        natureGrassMat = NatureMat("tuft", new Color(0.45f, 0.56f, 0.30f));
        PrepareFoliage();
        EnsureTerrainLayer("Layer_Sand", Sand, 6f, 101, "Assets/Textures/Environment/Sand/Sand_Albedo.jpg", "Assets/Textures/Environment/Sand/Sand_Normal.jpg");
        EnsureTerrainLayer("Layer_Grass", GrassCol, 8f, 202, "Assets/Textures/Environment/GrassDirt/GrassDirt_Albedo.jpg", "Assets/Textures/Environment/GrassDirt/GrassDirt_Normal.jpg");
        EnsureTerrainLayer("Layer_Rock", RockCol, 9f, 303, "Assets/Textures/Environment/Rock/Rock_Albedo.jpg", "Assets/Textures/Environment/Rock/Rock_Normal.jpg");

        // 原砖墙民居改为外贴瓷砖：二层民居米黄条砖，一层小屋白色方砖
        const string TileTex = "Assets/Textures/Environment/Tile/";
        foreach (var t in new[] { "Tile_Cream", "Tile_White" })
        {
            ConfigureFoliageTexture(TileTex + t + "_Albedo.png", false, false);
            ConfigureFoliageTexture(TileTex + t + "_Normal.png", true, false);
        }
        orange = BoxMapMat("f2", TileTex + "Tile_Cream_Albedo.png", TileTex + "Tile_Cream_Normal.png", 1.2f, Color.white);
        yellow = BoxMapMat("f1", TileTex + "Tile_White_Albedo.png", TileTex + "Tile_White_Normal.png", 1.2f, Color.white);
        PrepareWindowMaterials();
        PrepareRocks();

        wallMat = red;
        SaveBuilding("Apt_3F_LShape", () => BuildL(red, 3));
        SaveBuilding("Apt_3F_UShape", () => BuildU(red, 3));
        SaveBuilding("Apt_3F_Rect", () => BuildRect(18f, 10f, 3, red));
        wallMat = orange;
        SaveBuilding("House_2F_Standard", () => BuildRect(12f, 8f, 2, orange));
        SaveBuilding("House_2F_LShape", () => BuildL(orange, 2));
        SaveBuilding("House_2F_UShape", () => BuildU(orange, 2));
        wallMat = yellow;
        SaveBuilding("House_1F_Small", () => BuildRect(8f, 6f, 1, yellow));
        wallMat = blue;
        SaveBuilding("Warehouse_Large", () => BuildHall(32f, 18f, 7f, 4.2f, 4.4f, true, blue));
        SaveBuilding("Garage_Small", () => BuildHall(7f, 5.5f, 3.4f, 2.8f, 2.5f, false, blue));
        wallMat = church;
        SaveBuilding("Church_Landmark", BuildChurch);
        PrepareModernMaterials();
        SaveBuilding("Modern_2F", () => BuildModern(10f, 8f));
        PrepareLandmarkMaterials();
        SaveBuilding("Shooting_2F_Hall", () => BuildShootingHall(30f, 14f));
        SaveBuilding("Pavilion_2F_GFP", () => BuildPavilion(12f, 9f));
    }

    [InitializeOnLoadMethod]
    static void AutoGenerateOnce()
    {
        EditorApplication.update -= WatchLayout;
        EditorApplication.update += WatchLayout;
    }

    // 用生成器源码 + 布局 JSON 的内容哈希判断是否需要再生成。
    // 不能比较文件时间：LobbyAndMatchSetupEditor / CombatSetupEditor 每次启动都会打开并保存城镇场景，场景永远比生成器新。
    const string StampPath = "Library/TownGenStamp.txt";

    static string ContentStamp()
    {
        using (var md5 = System.Security.Cryptography.MD5.Create())
        {
            var a = File.ReadAllBytes(Abs("Assets/Scripts/Editor/TownMapGenerator.cs"));
            var b = File.ReadAllBytes(Abs(JsonPath));
            var all = new byte[a.Length + b.Length];
            System.Buffer.BlockCopy(a, 0, all, 0, a.Length);
            System.Buffer.BlockCopy(b, 0, all, a.Length, b.Length);
            return System.BitConverter.ToString(md5.ComputeHash(all));
        }
    }

    static void WatchLayout()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
        // 等启动时的其它自动配置脚本跑完，避免互相切换场景
        if (EditorApplication.timeSinceStartup < 20.0) return;
        if (!File.Exists(Abs(JsonPath)) || !File.Exists(Abs(ScenePath))) return;
        string stamp = ContentStamp();
        string stampFile = Abs(StampPath);
        if (File.Exists(stampFile) && File.ReadAllText(stampFile) == stamp) return;

        var active = SceneManager.GetActiveScene();
        string returnTo = null;
        if (active.path != ScenePath)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty) return; // 不打断用户未保存的编辑
            returnTo = active.path;
            active = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        File.WriteAllText(stampFile, stamp);
        try
        {
            PrepareAssets();
            if (FindTown(active))
                RefreshGround(active);
            else
            {
                foreach (var go in active.GetRootGameObjects())
                    Object.DestroyImmediate(go);
                BuildScene(active);
            }
            Debug.Log("[TownMapGenerator] 城镇已按最新生成器代码重新生成并保存");
        }
        catch (System.Exception e)
        {
            // 保留标记避免每帧重试刷屏；修复后用 Tools/Regenerate Town Now 手动重跑
            Debug.LogException(e);
        }
        if (!string.IsNullOrEmpty(returnTo) && File.Exists(Abs(returnTo)))
            EditorSceneManager.OpenScene(returnTo, OpenSceneMode.Single);
    }

    [MenuItem("Tools/Regenerate Town Now")]
    static void RegenerateNow()
    {
        File.Delete(Abs(StampPath));
        WatchLayout();
    }

    static Transform FindTown(Scene scene)
    {
        foreach (var go in scene.GetRootGameObjects())
            if (go.name == "TownMap") return go.transform;
        return null;
    }

    static void EnsureMatchSystems()
    {
        if (UnityEngine.Object.FindFirstObjectByType<Battlefield3D.Match.MatchManager>()) return;
        var sys = new GameObject("MatchSystems");
        sys.AddComponent<Battlefield3D.Match.SafeZoneController>();
        var match = sys.AddComponent<Battlefield3D.Match.MatchManager>();
        var bot = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/AI/Bot_Soldier.prefab");
        var nav = AssetDatabase.LoadAssetAtPath<NavMeshData>("Assets/Data/TownNavMesh.asset");
        var so = new SerializedObject(match);
        so.FindProperty("botPrefab").objectReferenceValue = bot;
        so.FindProperty("prebakedNavMesh").objectReferenceValue = nav;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // 原地更新 NavMeshData，保留资产 GUID，MatchManager.prebakedNavMesh 引用不断
    static void RebakeNavMesh(Transform town)
    {
        var nav = AssetDatabase.LoadAssetAtPath<NavMeshData>("Assets/Data/TownNavMesh.asset");
        if (!nav) return;
        var sources = new List<NavMeshBuildSource>();
        UnityEngine.AI.NavMeshBuilder.CollectSources(town, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, new List<NavMeshBuildMarkup>(), sources);
        var settings = NavMesh.GetSettingsByID(0);
        settings.agentRadius = 0.35f;
        settings.agentHeight = 1.8f;
        settings.agentSlope = 42f;
        settings.agentClimb = 0.45f;
        var bounds = new Bounds(new Vector3(0f, 8f, 0f), new Vector3(620f, 40f, 620f));
        UnityEngine.AI.NavMeshBuilder.UpdateNavMeshData(nav, settings, sources, bounds);
        EditorUtility.SetDirty(nav);
    }

    static bool HasGameplayRoots(Scene scene)
    {
        foreach (var go in scene.GetRootGameObjects())
        {
            if (go.name != "TownMap" && go.name != "Player") return true;
        }
        return false;
    }

    static void RefreshGround(Scene scene)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isPlaying) return;
        Transform town = null;
        foreach (var go in scene.GetRootGameObjects())
            if (go.name == "TownMap") town = go.transform;
        if (!town || island == null || island.meta == null) return;
        activeTerrain = town.GetComponentInChildren<Terrain>();
        var rebuilt = new HashSet<string> { "Streets", "Wreck", "Barrier", "CrateStack", "Yard" };
        if (island.roads != null)
            foreach (var r in island.roads) if (!string.IsNullOrEmpty(r.id)) rebuilt.Add(r.id);
        if (island.courtyardWalls != null)
            foreach (var y in island.courtyardWalls) if (!string.IsNullOrEmpty(y.id)) rebuilt.Add(y.id);
        var remove = new System.Collections.Generic.List<GameObject>();
        for (int i = 0; i < town.childCount; i++)
        {
            var child = town.GetChild(i);
            string n = child.name;
            if (n == "Tree" || n == "Bush" || n == "Rock" || rebuilt.Contains(n)
                || n.StartsWith("tree_") || n.StartsWith("plant_") || n.StartsWith("grass") || n.StartsWith("bush_")
                || n.StartsWith("rock_") || n.StartsWith("stone_") || n.StartsWith("log"))
                remove.Add(child.gameObject);
        }
        foreach (var go in remove) Object.DestroyImmediate(go);
        var elev = island.meta.elevation;
        RestoreTerrainHeights(elev);
        foreach (var spot in FitBuildings(1.0f))
        {
            var placed = town.Find(spot.piece.id);
            if (!placed) continue;
            var source = PrefabUtility.GetCorrespondingObjectFromSource(placed.gameObject);
            if (!source || source.name != spot.piece.prefab)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + spot.piece.prefab + ".prefab");
                if (prefab)
                {
                    int sibling = placed.GetSiblingIndex();
                    Object.DestroyImmediate(placed.gameObject);
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, town);
                    go.name = spot.piece.id;
                    go.transform.SetSiblingIndex(sibling);
                    MarkStatic(go);
                    placed = go.transform;
                }
            }
            var native = NativeSize(spot.piece.prefab);
            placed.localScale = new Vector3(spot.sx / native.x, spot.sy / native.y, spot.sz / native.z);
            placed.position = new Vector3(spot.pos.x, GroundY(spot.pos.x, spot.pos.z), spot.pos.z);
            placed.rotation = Quaternion.Euler(0f, spot.piece.rotY, 0f);
        }
        if (activeTerrain) PaintGround(activeTerrain.terrainData);
        BuildStreets(town);
        if (island.courtyardWalls != null)
            foreach (var yard in island.courtyardWalls)
                PlaceCourtyard(town, yard, yardMat);
        PlaceStreetCover(town, elev.townBaseY);
        ScatterNature(town, elev.townBaseY, elev.churchHillY);
        if (island.coverProps != null)
            foreach (var prop in island.coverProps)
                if (prop.type == "Tree") PlaceProp(town, prop);
        EnsureMatchSystems();
        RebakeNavMesh(town);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Debug.Log("地面贴图与自然模型已写入当前城镇，对局物体保留");
    }

    static void BuildScene(Scene scene)
    {
        var root = new GameObject("TownMap");
        var elev = island.meta.elevation;
        var land = island.meta.islandSize;

        // 1. 生成 650x650 原生 Terrain（含单张 TerrainCollider 与分层哑光纹理）
        activeTerrain = BuildIslandTerrain(root.transform, elev);
        // 2. 半透明海面 (Y=0.0m) 与深水越界检测节点
        BuildOcean(root.transform, elev, land);

        // 3. 柏油街道、人行道与标线（含 R_Church_Ramp 爬坡路）
        BuildStreets(root.transform);

        // 4. 建筑按中心点 SampleHeight 对齐地形（底部带 1.5m 地基底座防悬空）
        var spots = FitBuildings(1.0f);
        int placed = 0;
        foreach (var spot in spots)
        {
            var piece = spot.piece;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "/" + piece.prefab + ".prefab");
            if (!prefab) continue;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
            go.name = piece.id;
            var native = NativeSize(piece.prefab);
            go.transform.localScale = new Vector3(spot.sx / native.x, spot.sy / native.y, spot.sz / native.z);
            float gy = GroundY(spot.pos.x, spot.pos.z);
            go.transform.position = new Vector3(spot.pos.x, gy, spot.pos.z);
            go.transform.rotation = Quaternion.Euler(0f, piece.rotY, 0f);
            MarkStatic(go);
            placed++;
        }

        // 5. 院墙、掩体、植被全部 SampleHeight 贴合地表
        if (island.courtyardWalls != null)
            foreach (var yard in island.courtyardWalls)
                PlaceCourtyard(root.transform, yard, yardMat);
        if (island.coverProps != null)
            foreach (var prop in island.coverProps)
                PlaceProp(root.transform, prop);
        PlaceStreetCover(root.transform, elev.townBaseY);
        ScatterNature(root.transform, elev.townBaseY, elev.churchHillY);

        var sun = new GameObject("Sun");
        sun.transform.SetParent(root.transform, false);
        var light = sun.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.0f;
        light.shadows = LightShadows.Soft;
        sun.transform.rotation = Quaternion.Euler(46f, -32f, 0f);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.40f, 0.40f, 0.38f);

        PlacePlayer();
        MarkStatic(root);
        EnsureMatchSystems();
        RebakeNavMesh(root.transform);
        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log("海岛城镇 Terrain 已写入 " + ScenePath + "，建筑 " + placed);
    }

    public static void GenerateBatch()
    {
        Generate();
    }

    static void SaveBuilding(string name, System.Func<GameObject> build)
    {
        var temp = build();
        temp.name = name;
        // 首层地面高出车道一级台阶，地基仍埋入地表
        foreach (Transform child in temp.transform)
        {
            child.localPosition += Vector3.up * PlinthH;
            if (child.name.StartsWith("Foundation"))
                child.localScale += new Vector3(WallT, 0f, WallT);
        }
        MarkStatic(temp);
        var path = PrefabDir + "/" + name + ".prefab";
        PrefabUtility.SaveAsPrefabAsset(temp, path);
        Object.DestroyImmediate(temp);
    }

    static GameObject BuildRect(float sx, float sz, int floors, Material mat)
    {
        wallMat = mat;
        var root = new GameObject("building");
        float x0 = -sx * 0.5f, x1 = sx * 0.5f, z0 = -sz * 0.5f, z1 = sz * 0.5f;
        bool stairs = floors > 1;
        // 沿长边 X 方向布设楼梯，前后留足转身平台，避开南门且缩放后不顶墙、不超坡度
        float run = Mathf.Min(FloorH / Mathf.Tan(Slope * Mathf.Deg2Rad), Mathf.Max(3.6f, sx - 3.6f));
        float stairW = Mathf.Min(2.5f, sz * 0.38f);
        float stairStartX = x0 + Mathf.Max(1.6f, (sx - run) * 0.5f);
        Rect hole = default;
        if (stairs)
        {
            hole = new Rect(stairStartX - 0.35f, z1 - stairW - 0.35f, run + 0.7f, stairW);
        }
        for (int side = 0; side < 4; side++)
        {
            bool south = side == 0;
            for (int f = 0; f < floors; f++)
            {
                Hole holeKind = f == 0 && south ? Hole.Door : Hole.Window;
                WallSide(root.transform, side, x0, x1, z0, z1, f * FloorH, FloorH, holeKind);
            }
        }
        for (int f = 1; f <= floors; f++)
        {
            bool open = stairs && f < floors;
            Slab(root.transform, x0, z0, x1, z1, f * FloorH, open ? hole : default, open);
        }
        if (stairs)
        {
            for (int f = 0; f < floors - 1; f++)
                FlightX(root.transform, stairStartX, hole.y + hole.height * 0.5f, f * FloorH, run, stairW - 0.1f);
        }
        Box(root.transform, "Foundation", new Vector3(0f, -FoundationDepth * 0.5f, 0f), new Vector3(sx + 0.1f, FoundationDepth, sz + 0.1f), foundationMat, true);
        Stoop(root.transform, (x0 + x1) * 0.5f, z0, -1f, 1.4f);
        return root;
    }

    // 门外半级踏步：与外露地基侧面构成两级台阶，坐标为抬升前（首层地面 y=0）
    static void Stoop(Transform root, float x, float wallZ, float outward, float doorW)
    {
        const float depth = 0.7f;
        float width = doorW + 1.2f;
        float top = -PlinthH * 0.5f;
        float bottom = -PlinthH - 0.5f;
        float z = wallZ + outward * (WallT * 0.5f + 0.05f + depth * 0.5f);
        Box(root, "DoorStep", new Vector3(x, (top + bottom) * 0.5f, z), new Vector3(width, top - bottom, depth), stepMat, true);
    }

    static void StoopSide(Transform root, float wallX, float z, float outward, float doorW)
    {
        const float depth = 0.7f;
        float top = -PlinthH * 0.5f;
        float bottom = -PlinthH - 0.5f;
        float x = wallX + outward * (WallT * 0.5f + 0.05f + depth * 0.5f);
        Box(root, "DoorStep", new Vector3(x, (top + bottom) * 0.5f, z), new Vector3(depth, top - bottom, doorW + 1.2f), stepMat, true);
    }

    // ---------- 现代公建：浅灰大板外墙 + 蓝色玻璃条窗 + 二层退台露台 ----------
    static Material modernPanelMat, modernGlassMat, railMat;

    static Material BoxMapMat(string name, string albedo, string normal, float meters, Color tint)
    {
        var sh = Shader.Find("Bf/BoxMap") ?? shader;
        var path = MatDir + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            mat = new Material(sh);
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (mat.shader != sh) mat.shader = sh;
        mat.SetColor("_Color", tint);
        mat.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(albedo));
        if (!string.IsNullOrEmpty(normal) && mat.HasProperty("_BumpMap"))
            mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normal));
        if (mat.HasProperty("_Meters")) mat.SetFloat("_Meters", meters);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.08f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void PrepareModernMaterials()
    {
        const string dir = "Assets/Textures/Environment/Modern/";
        ConfigureFoliageTexture(dir + "Facade_Panel_Albedo.png", false, false);
        ConfigureFoliageTexture(dir + "Facade_Panel_Normal.png", true, false);
        ConfigureFoliageTexture(dir + "Glass_Curtain_Albedo.png", false, false);
        modernPanelMat = BoxMapMat("modern_panel", dir + "Facade_Panel_Albedo.png", dir + "Facade_Panel_Normal.png", 2.4f, Color.white);
        modernGlassMat = BoxMapMat("modern_glass", dir + "Glass_Curtain_Albedo.png", null, 1.5f, Color.white);
        railMat = Mat("modern_rail", new Color(0.22f, 0.23f, 0.25f));
    }

    // 沿 X（alongX，墙线 z=c）或沿 Z（墙线 x=c）的立面：两端墙垛 + 窗下墙 + 玻璃条窗 + 窗上墙，可在中部开门
    static Material facadeWallOverride, facadeGlassOverride;

    static void Facade(Transform root, bool alongX, float c, float a0, float a1, float y, float h, float sill, float head, bool door, float doorW = 1.8f)
    {
        var modernPanelMat = facadeWallOverride ? facadeWallOverride : TownMapGenerator.modernPanelMat;
        void Piece(string name, float u0, float u1, float v0, float v1, Material m)
        {
            if (name == "Glass")
            {
                // 整条玻璃带拆成 ≤3.2m 的木框透明窗扇
                if (u1 - u0 < 0.3f || v1 - v0 < 0.3f) return;
                int panes = Mathf.Max(1, Mathf.CeilToInt((u1 - u0) / 3.2f));
                float w = (u1 - u0) / panes;
                for (int i = 0; i < panes; i++)
                    Window(root, alongX, c, u0 + i * w, u0 + (i + 1) * w, v0, v1);
                return;
            }
            WallPiece(root, alongX, c, u0, u1, v0, v1, m, name);
        }
        const float pier = 0.45f;
        float g0 = a0 + pier, g1 = a1 - pier;
        Piece("Wall", a0, g0, y, y + h, modernPanelMat);
        Piece("Wall", g1, a1, y, y + h, modernPanelMat);
        Piece("Wall", g0, g1, y + head, y + h, modernPanelMat);
        if (!door)
        {
            Piece("Wall", g0, g1, y, y + sill, modernPanelMat);
            Piece("Glass", g0, g1, y + sill, y + head, modernGlassMat);
            return;
        }
        float mid = (a0 + a1) * 0.5f, d0 = mid - doorW * 0.5f, d1 = mid + doorW * 0.5f;
        Piece("Wall", g0, d0, y, y + sill, modernPanelMat);
        Piece("Wall", d1, g1, y, y + sill, modernPanelMat);
        Piece("Glass", g0, d0 - 0.12f, y + sill, y + head, modernGlassMat);
        Piece("Glass", d1 + 0.12f, g1, y + sill, y + head, modernGlassMat);
        Piece("Wall", d0 - 0.12f, d0, y, y + head, windowWoodMat);
        Piece("Wall", d1, d1 + 0.12f, y, y + head, windowWoodMat);
    }

    static void GlassRail(Transform root, bool alongX, float c, float a0, float a1, float y)
    {
        const float h = 1.05f;
        float cu = (a0 + a1) * 0.5f, len = a1 - a0;
        Vector3 Pos(float v) => alongX ? new Vector3(cu, v, c) : new Vector3(c, v, cu);
        Vector3 Size(float t, float hh) => alongX ? new Vector3(len, hh, t) : new Vector3(t, hh, len);
        var pane = Box(root, "Rail", Pos(y + h * 0.5f), Size(0.04f, h), windowGlassMat, true);
        pane.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        Box(root, "Rail", Pos(y + h + 0.03f), Size(0.08f, 0.06f), railMat, false);
    }

    static GameObject BuildModern(float sx, float sz)
    {
        var root = new GameObject("building");
        float x0 = -sx * 0.5f, x1 = sx * 0.5f, z0 = -sz * 0.5f, z1 = sz * 0.5f;
        float uz0 = z0 + 2.4f;
        float top = FloorH * 2f;

        // 一层：正面通高玻璃门面，西侧开侧门，其余为条窗
        Facade(root.transform, true, z0, x0, x1, 0f, FloorH, 0.15f, 2.95f, true);
        Facade(root.transform, true, z1, x0, x1, 0f, FloorH, WinSill, WinHead, false);
        Facade(root.transform, false, x0, z0, z1, 0f, FloorH, WinSill, WinHead, true, 1.5f);
        Facade(root.transform, false, x1, z0, z1, 0f, FloorH, WinSill, WinHead, false);

        // 楼梯沿后墙布置，二层楼板前部即露台
        float run = Mathf.Min(FloorH / Mathf.Tan(Slope * Mathf.Deg2Rad), Mathf.Max(3.6f, sx - 3.6f));
        float stairW = Mathf.Min(2.5f, sz * 0.38f);
        float stairStartX = x0 + Mathf.Max(1.6f, (sx - run) * 0.5f);
        var hole = new Rect(stairStartX - 0.35f, z1 - stairW - 0.35f, run + 0.7f, stairW);
        Slab(root.transform, x0, z0, x1, z1, FloorH, hole, true);
        FlightX(root.transform, stairStartX, hole.y + hole.height * 0.5f, 0f, run, stairW - 0.1f);

        // 二层：退台 2.4m，朝露台开门
        Facade(root.transform, true, uz0, x0, x1, FloorH, FloorH, WinSill, WinHead, true, 1.5f);
        Facade(root.transform, true, z1, x0, x1, FloorH, FloorH, WinSill, WinHead, false);
        Facade(root.transform, false, x0, uz0, z1, FloorH, FloorH, WinSill, WinHead, false);
        Facade(root.transform, false, x1, uz0, z1, FloorH, FloorH, WinSill, WinHead, false);
        Box(root.transform, "Wall", new Vector3(0f, FloorH - 0.22f, z0), new Vector3(sx + 0.3f, 0.5f, WallT + 0.1f), modernPanelMat, true);
        GlassRail(root.transform, true, z0, x0 + 0.2f, x1 - 0.2f, FloorH);
        GlassRail(root.transform, false, x0, z0, uz0, FloorH);
        GlassRail(root.transform, false, x1, z0, uz0, FloorH);

        // 平屋顶 + 女儿墙 + 屋顶机房体块
        Slab(root.transform, x0, uz0, x1, z1, top, default, false);
        const float parapet = 0.6f;
        Box(root.transform, "Wall", new Vector3(0f, top + parapet * 0.5f, uz0), new Vector3(sx, parapet, 0.25f), modernPanelMat, true);
        Box(root.transform, "Wall", new Vector3(0f, top + parapet * 0.5f, z1), new Vector3(sx, parapet, 0.25f), modernPanelMat, true);
        Box(root.transform, "Wall", new Vector3(x0, top + parapet * 0.5f, (uz0 + z1) * 0.5f), new Vector3(0.25f, parapet, z1 - uz0), modernPanelMat, true);
        Box(root.transform, "Wall", new Vector3(x1, top + parapet * 0.5f, (uz0 + z1) * 0.5f), new Vector3(0.25f, parapet, z1 - uz0), modernPanelMat, true);
        float penW = Mathf.Min(3.4f, sx * 0.35f);
        Box(root.transform, "Tower", new Vector3(x1 - penW * 0.5f - 0.6f, top + 0.9f, (uz0 + z1) * 0.5f + 0.4f), new Vector3(penW, 1.8f, (z1 - uz0) - 1.6f), modernPanelMat, true);

        Box(root.transform, "Foundation", new Vector3(0f, -FoundationDepth * 0.5f, 0f), new Vector3(sx + 0.1f, FoundationDepth, sz + 0.1f), foundationMat, true);
        Stoop(root.transform, 0f, z0, -1f, 1.8f);
        StoopSide(root.transform, x0, 0f, -1f, 1.5f);
        return root;
    }

    // ---------- 射击训练馆 / GAME FOR PEACE 展厅 ----------
    static Material hallDarkMat, hallLightMat, hallRedMat, hallGoldMat, hallGlassMat, signShootMat, signIndoorMat;
    static Material pavYellowMat, pavNavyMat, pavCreamMat, pavGlassMat, signGfpMat;

    static Material SignMat(string name, string texPath)
    {
        ConfigureFoliageTexture(texPath, false, false);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        var mat = Mat(name, Color.white);
        mat.SetColor("_Color", Color.white);
        mat.SetTexture("_MainTex", tex);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.05f);
        if (mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetTexture("_EmissionMap", tex);
            mat.SetColor("_EmissionColor", new Color(0.32f, 0.32f, 0.32f));
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void PrepareLandmarkMaterials()
    {
        const string dir = "Assets/Textures/Environment/Modern/";
        string pa = dir + "Facade_Panel_Albedo.png", pn = dir + "Facade_Panel_Normal.png", ga = dir + "Glass_Curtain_Albedo.png";
        hallDarkMat = BoxMapMat("hall_dark", pa, pn, 2.4f, new Color(0.36f, 0.39f, 0.43f));
        hallLightMat = BoxMapMat("hall_light", pa, pn, 2.4f, new Color(0.86f, 0.87f, 0.88f));
        hallRedMat = BoxMapMat("hall_red", pa, pn, 2.4f, new Color(0.80f, 0.24f, 0.20f));
        hallGlassMat = BoxMapMat("hall_glass", ga, null, 1.5f, new Color(0.62f, 0.78f, 1f));
        hallGoldMat = Mat("hall_gold", new Color(0.93f, 0.72f, 0.20f));
        pavYellowMat = BoxMapMat("pav_yellow", pa, pn, 2.4f, new Color(0.97f, 0.80f, 0.16f));
        pavNavyMat = BoxMapMat("pav_navy", pa, pn, 2.4f, new Color(0.22f, 0.28f, 0.48f));
        pavCreamMat = BoxMapMat("pav_cream", pa, pn, 2.4f, new Color(0.94f, 0.92f, 0.85f));
        pavGlassMat = BoxMapMat("pav_glass", ga, null, 1.5f, new Color(0.66f, 0.92f, 0.66f));
        signShootMat = SignMat("sign_shooting", dir + "Sign_Shooting.png");
        signIndoorMat = SignMat("sign_indoor", dir + "Sign_Indoor.png");
        signGfpMat = SignMat("sign_gfp", dir + "Sign_GFP.png");
    }

    // 长条两层训练馆：一层深灰三开间玻璃门面，二层通高玻璃幕墙，红色腰线与檐口，屋顶 SHOOTING 大招牌与“室内训练”塔楼
    static GameObject BuildShootingHall(float sx, float sz)
    {
        var root = new GameObject("building");
        var t = root.transform;
        float x0 = -sx * 0.5f, x1 = sx * 0.5f, z0 = -sz * 0.5f, z1 = sz * 0.5f;
        const float upperH = 4f;
        float top = FloorH + upperH;

        facadeWallOverride = hallDarkMat;
        facadeGlassOverride = hallGlassMat;
        float bay = sx / 3f;
        for (int i = 0; i < 3; i++)
            Facade(t, true, z0, x0 + i * bay, x0 + (i + 1) * bay, 0f, FloorH, 0.15f, 2.9f, true, 2.0f);
        Facade(t, true, z1, x0, x1, 0f, FloorH, 1.1f, 2.85f, false);
        Facade(t, false, x0, z0, z1, 0f, FloorH, 1.1f, 2.85f, true, 1.5f);
        Facade(t, false, x1, z0, z1, 0f, FloorH, 1.1f, 2.85f, false);

        float run = FloorH / Mathf.Tan(Slope * Mathf.Deg2Rad);
        const float stairW = 2.5f;
        float stairStartX = x0 + 2.2f;
        var hole = new Rect(stairStartX - 0.35f, z1 - stairW - 0.35f, run + 0.7f, stairW);
        Slab(t, x0, z0, x1, z1, FloorH, hole, true);
        FlightX(t, stairStartX, hole.y + hole.height * 0.5f, 0f, run, stairW - 0.1f);

        facadeWallOverride = hallLightMat;
        int bays = Mathf.Max(2, Mathf.RoundToInt(sx / 5f));
        float ub = sx / bays;
        for (int i = 0; i < bays; i++)
            Facade(t, true, z0, x0 + i * ub, x0 + (i + 1) * ub, FloorH, upperH, 0.5f, 3.6f, false);
        Facade(t, true, z1, x0, x1, FloorH, upperH, 1.1f, 3.05f, false);
        Facade(t, false, x0, z0, z1, FloorH, upperH, 1.1f, 3.05f, false);
        Facade(t, false, x1, z0, z1, FloorH, upperH, 1.1f, 3.05f, false);
        facadeWallOverride = null;
        facadeGlassOverride = null;

        Box(t, "Wall", new Vector3(0f, FloorH - 0.1f, z0 - 0.25f), new Vector3(sx + 0.4f, 0.8f, 0.5f), hallRedMat, true);
        Box(t, "Trim", new Vector3(0f, FloorH + 0.32f, z0 - 0.28f), new Vector3(sx + 0.5f, 0.1f, 0.55f), hallGoldMat, false);

        Slab(t, x0, z0, x1, z1, top, default, false);
        Box(t, "Wall", new Vector3(0f, top + 0.1f, z0 - 0.25f), new Vector3(sx + 0.4f, 1.0f, 0.5f), hallRedMat, true);
        Box(t, "Trim", new Vector3(0f, top + 0.62f, z0 - 0.28f), new Vector3(sx + 0.5f, 0.12f, 0.56f), hallGoldMat, false);
        const float parapet = 0.8f;
        Box(t, "Wall", new Vector3(0f, top + parapet * 0.5f, z1), new Vector3(sx, parapet, 0.25f), hallLightMat, true);
        Box(t, "Wall", new Vector3(x0, top + parapet * 0.5f, 0f), new Vector3(0.25f, parapet, sz), hallLightMat, true);
        Box(t, "Wall", new Vector3(x1, top + parapet * 0.5f, 0f), new Vector3(0.25f, parapet, sz), hallLightMat, true);

        float signW = Mathf.Min(18f, sx * 0.6f), signX = x0 + 1.5f + signW * 0.5f;
        for (int i = 0; i < 3; i++)
            Box(t, "Post", new Vector3(signX + (i - 1) * signW * 0.4f, top + 0.6f, z0 + 1.0f), new Vector3(0.3f, 1.2f, 0.3f), hallDarkMat, false);
        Box(t, "Sign", new Vector3(signX, top + 2.8f, z0 + 0.9f), new Vector3(signW, signW * 0.1875f, 0.25f), signShootMat, true);

        const float towerW = 6f;
        float towerX = x1 - towerW * 0.5f - 0.3f;
        Box(t, "Tower", new Vector3(towerX, top + 1.8f, 0.6f), new Vector3(towerW, 3.6f, sz - 3f), hallDarkMat, true);
        Box(t, "Trim", new Vector3(towerX, top + 3.55f, 0.6f), new Vector3(towerW + 0.2f, 0.15f, sz - 2.8f), hallGoldMat, false);
        Box(t, "Sign", new Vector3(towerX, top + 2.0f, 0.6f - (sz - 3f) * 0.5f - 0.07f), new Vector3(4.2f, 1.05f, 0.12f), signIndoorMat, false);

        Box(t, "Foundation", new Vector3(0f, -FoundationDepth * 0.5f, 0f), new Vector3(sx + 0.1f, FoundationDepth, sz + 0.1f), foundationMat, true);
        for (int i = 0; i < 3; i++)
            Stoop(t, x0 + (i + 0.5f) * bay, z0, -1f, 2.0f);
        StoopSide(t, x0, 0f, -1f, 1.5f);
        return root;
    }

    // 小型两层展厅：黄色一层 + 白色双开门，奶白大挑檐，二层退台深蓝外墙配绿色玻璃，屋顶射灯与 GAME FOR PEACE 招牌
    static GameObject BuildPavilion(float sx, float sz)
    {
        var root = new GameObject("building");
        var t = root.transform;
        float x0 = -sx * 0.5f, x1 = sx * 0.5f, z0 = -sz * 0.5f, z1 = sz * 0.5f;
        float uz0 = z0 + 1.6f;
        float top = FloorH * 2f;

        facadeWallOverride = pavYellowMat;
        facadeGlassOverride = modernGlassMat;
        Facade(t, true, z0, x0, x1, 0f, FloorH, 0.5f, 2.8f, true, 2.2f);
        Facade(t, true, z1, x0, x1, 0f, FloorH, 1.1f, 2.85f, false);
        Facade(t, false, x0, z0, z1, 0f, FloorH, 1.1f, 2.85f, false);
        Facade(t, false, x1, z0, z1, 0f, FloorH, 1.1f, 2.85f, true, 1.2f);
        Box(t, "Trim", new Vector3(0f, 2.95f, z0 - 0.17f), new Vector3(2.9f, 0.3f, 0.06f), pavCreamMat, false);
        Box(t, "Wall", new Vector3(x0 + 0.3f, FloorH * 0.5f, z0 - 0.05f), new Vector3(0.6f, FloorH, 0.42f), pavNavyMat, true);
        Box(t, "Wall", new Vector3(x1 - 0.3f, FloorH * 0.5f, z0 - 0.05f), new Vector3(0.6f, FloorH, 0.42f), pavNavyMat, true);

        float run = Mathf.Min(FloorH / Mathf.Tan(Slope * Mathf.Deg2Rad), Mathf.Max(3.6f, sx - 3.6f));
        float stairW = Mathf.Min(2.5f, sz * 0.38f);
        float stairStartX = x0 + Mathf.Max(1.6f, (sx - run) * 0.5f);
        var hole = new Rect(stairStartX - 0.35f, z1 - stairW - 0.35f, run + 0.7f, stairW);
        Slab(t, x0, z0, x1, z1, FloorH, hole, true);
        FlightX(t, stairStartX, hole.y + hole.height * 0.5f, 0f, run, stairW - 0.1f);

        const float eave = 1.6f, side = 0.6f;
        Box(t, "Slab", new Vector3(0f, FloorH - 0.2f, z0 - eave * 0.5f), new Vector3(sx + side * 2f, 0.4f, eave), pavCreamMat, true);
        Box(t, "Slab", new Vector3(x0 - side * 0.5f, FloorH - 0.2f, 0f), new Vector3(side, 0.4f, sz), pavCreamMat, true);
        Box(t, "Slab", new Vector3(x1 + side * 0.5f, FloorH - 0.2f, 0f), new Vector3(side, 0.4f, sz), pavCreamMat, true);

        facadeWallOverride = pavNavyMat;
        facadeGlassOverride = pavGlassMat;
        Facade(t, true, uz0, x0, x1, FloorH, FloorH, 1.05f, 2.85f, true, 1.4f);
        Facade(t, true, z1, x0, x1, FloorH, FloorH, 1.05f, 2.85f, false);
        Facade(t, false, x0, uz0, z1, FloorH, FloorH, 1.05f, 2.85f, false);
        Facade(t, false, x1, uz0, z1, FloorH, FloorH, 1.05f, 2.85f, false);
        facadeWallOverride = null;
        facadeGlassOverride = null;
        GlassRail(t, true, z0 - eave + 0.05f, x0 - side + 0.05f, x1 + side - 0.05f, FloorH);
        GlassRail(t, false, x0 - side + 0.05f, z0 - eave, uz0, FloorH);
        GlassRail(t, false, x1 + side - 0.05f, z0 - eave, uz0, FloorH);

        Slab(t, x0, uz0, x1, z1, top, default, false);
        Box(t, "Slab", new Vector3(0f, top + 0.22f, (uz0 + z1) * 0.5f - 0.5f), new Vector3(sx + 2f, 0.45f, (z1 - uz0) + 2f), pavCreamMat, true);
        Box(t, "Trim", new Vector3(0f, top - 0.18f, uz0 - 0.02f), new Vector3(sx, 0.35f, 0.08f), pavNavyMat, false);
        for (int i = 0; i < 4; i++)
        {
            float lx = Mathf.Lerp(x0 + 1.5f, x1 - 1.5f, i / 3f);
            Box(t, "Lamp", new Vector3(lx, top + 0.62f, uz0 - 1.1f), new Vector3(0.3f, 0.3f, 0.5f), railMat, false);
            Box(t, "Lamp", new Vector3(lx, top + 0.5f, uz0 - 0.8f), new Vector3(0.08f, 0.12f, 0.08f), railMat, false);
        }
        Box(t, "Sign", new Vector3(-sx * 0.12f, FloorH + 0.5f, z0 - eave - 0.1f), new Vector3(Mathf.Min(5.6f, sx * 0.47f), 1.0f, 0.12f), signGfpMat, false);

        float planterX = sx * 0.5f - 1.9f;
        foreach (float px in new[] { -planterX, planterX })
        {
            Box(t, "Planter", new Vector3(px, (0.55f - PlinthH - 0.2f) * 0.5f, z0 - 0.85f), new Vector3(2.6f, 0.55f + PlinthH + 0.2f, 1.0f), pavCreamMat, true);
            Box(t, "Hedge", new Vector3(px, 0.72f, z0 - 0.85f), new Vector3(2.4f, 0.36f, 0.8f), bushMat, false);
        }

        Box(t, "Foundation", new Vector3(0f, -FoundationDepth * 0.5f, 0f), new Vector3(sx + 0.1f, FoundationDepth, sz + 0.1f), foundationMat, true);
        Stoop(t, 0f, z0, -1f, 3.2f);
        StoopSide(t, x1, 0f, 1f, 1.2f);
        return root;
    }

    static GameObject BuildL(Material mat, int floors = 3)
    {
        wallMat = mat;
        var root = new GameObject("building");
        float run = FloorH / Mathf.Tan(Slope * Mathf.Deg2Rad);
        // 放在西翼宽敞通道，前后各留 2.5m+ 转身平台，洞宽 2.8m
        float stairStartZ = -7.2f;
        var hole = new Rect(-9.6f, stairStartZ - 0.5f, 2.8f, run + 0.9f);
        Edge(root.transform, -10f, -10f, 10f, -10f, floors, false);
        Edge(root.transform, 10f, -10f, 10f, -2f, floors, false);
        Edge(root.transform, 10f, -2f, -2f, -2f, floors, true);
        Edge(root.transform, -2f, -2f, -2f, 10f, floors, false);
        Edge(root.transform, -2f, 10f, -10f, 10f, floors, false);
        Edge(root.transform, -10f, 10f, -10f, -10f, floors, false);
        for (int f = 1; f <= floors; f++)
        {
            bool open = f < floors;
            Slab(root.transform, -10f, -10f, -2f, 10f, f * FloorH, open ? hole : default, open);
            Slab(root.transform, -2f, -10f, 10f, -2f, f * FloorH, default, false);
        }
        for (int f = 0; f < floors - 1; f++)
            Flight(root.transform, hole.x + hole.width * 0.5f, stairStartZ, f * FloorH, hole.width - 0.1f);
        Box(root.transform, "FoundationA", new Vector3(0f, -FoundationDepth * 0.5f, -6f), new Vector3(20.1f, FoundationDepth, 8.1f), foundationMat, true);
        Box(root.transform, "FoundationB", new Vector3(-6f, -FoundationDepth * 0.5f, 4f), new Vector3(8.1f, FoundationDepth, 12.1f), foundationMat, true);
        Stoop(root.transform, 4f, -2f, 1f, 1.4f);
        return root;
    }

    static GameObject BuildU(Material mat, int floors = 3)
    {
        wallMat = mat;
        var root = new GameObject("building");
        float run = FloorH / Mathf.Tan(Slope * Mathf.Deg2Rad);
        float stairStartZ = -3.0f;
        var hole = new Rect(-9.6f, stairStartZ - 0.5f, 2.8f, run + 0.9f);
        // U型连体转角楼：主脊在西侧 x∈[-10,-2], z∈[-12,12]，北翼 z∈[4,12]，南翼 z∈[-12,-4]，开口朝东(+x)
        Edge(root.transform, -10f, -12f, -10f, 12f, floors, false);
        Edge(root.transform, -10f, 12f, 10f, 12f, floors, false);
        Edge(root.transform, 10f, 12f, 10f, 4f, floors, false);
        Edge(root.transform, 10f, 4f, -2f, 4f, floors, true);
        Edge(root.transform, -2f, 4f, -2f, -4f, floors, false);
        Edge(root.transform, -2f, -4f, 10f, -4f, floors, true);
        Edge(root.transform, 10f, -4f, 10f, -12f, floors, false);
        Edge(root.transform, 10f, -12f, -10f, -12f, floors, false);
        for (int f = 1; f <= floors; f++)
        {
            bool open = f < floors;
            Slab(root.transform, -10f, -12f, -2f, 12f, f * FloorH, open ? hole : default, open);
            Slab(root.transform, -2f, 4f, 10f, 12f, f * FloorH, default, false);
            Slab(root.transform, -2f, -12f, 10f, -4f, f * FloorH, default, false);
        }
        for (int f = 0; f < floors - 1; f++)
            Flight(root.transform, hole.x + hole.width * 0.5f, stairStartZ, f * FloorH, hole.width - 0.1f);
        Box(root.transform, "FoundationSpine", new Vector3(-6f, -FoundationDepth * 0.5f, 0f), new Vector3(8.1f, FoundationDepth, 24.1f), foundationMat, true);
        Box(root.transform, "FoundationN", new Vector3(4f, -FoundationDepth * 0.5f, 8f), new Vector3(12.1f, FoundationDepth, 8.1f), foundationMat, true);
        Box(root.transform, "FoundationS", new Vector3(4f, -FoundationDepth * 0.5f, -8f), new Vector3(12.1f, FoundationDepth, 8.1f), foundationMat, true);
        Stoop(root.transform, 4f, 4f, -1f, 1.4f);
        Stoop(root.transform, 4f, -4f, 1f, 1.4f);
        return root;
    }

    static GameObject BuildHall(float sx, float sz, float height, float doorW, float doorH, bool twoDoors, Material mat)
    {
        wallMat = mat;
        var root = new GameObject("building");
        float x0 = -sx * 0.5f, x1 = sx * 0.5f, z0 = -sz * 0.5f, z1 = sz * 0.5f;
        OpeningWall(root.transform, z0, x0, x1, 0f, height, true, doorW, doorH);
        OpeningWall(root.transform, z1, x0, x1, 0f, height, true, twoDoors ? doorW : 0f, doorH);
        SideWithWindow(root.transform, x0, z0, z1, height);
        SideWithWindow(root.transform, x1, z0, z1, height);
        Slab(root.transform, x0, z0, x1, z1, height, default, false);
        Box(root.transform, "Foundation", new Vector3(0f, -FoundationDepth * 0.5f, 0f), new Vector3(sx + 0.1f, FoundationDepth, sz + 0.1f), foundationMat, true);
        Stoop(root.transform, 0f, z0, -1f, doorW);
        if (twoDoors) Stoop(root.transform, 0f, z1, 1f, doorW);
        return root;
    }

    static GameObject BuildChurch()
    {
        wallMat = Mat("church", new Color(0.14f, 0.24f, 0.42f));
        var root = BuildHall(26f, 11f, 10f, 3.2f, 4.4f, false, wallMat);
        var innerStep = root.transform.Find("DoorStep");
        if (innerStep) Object.DestroyImmediate(innerStep.gameObject);
        // 北翼廊实心，南翼廊为门廊，大门开在门廊外侧
        Box(root.transform, "TranseptN", new Vector3(0f, 4.5f, 7.2f), new Vector3(9.5f, 9f, 4.2f), wallMat, true);
        const float porchZ = -9.3f;
        SpanX(root.transform, -4.75f, porchZ, -5.5f, 0f, 9f);
        SpanX(root.transform, 4.75f, porchZ, -5.5f, 0f, 9f);
        OpeningWall(root.transform, porchZ, -4.75f, 4.75f, 0f, 9f, true, 3.2f, 4.4f);
        Slab(root.transform, -4.75f, porchZ, 4.75f, -5.5f, 9f, default, false);
        Stoop(root.transform, 0f, porchZ, -1f, 3.2f);
        Box(root.transform, "FoundationTransept", new Vector3(0f, -FoundationDepth * 0.5f, 0f), new Vector3(9.6f, FoundationDepth, 18.8f), foundationMat, true);
        // 屋脊与中央钟楼
        Box(root.transform, "Tower", new Vector3(0f, 9.5f, 0f), new Vector3(6.5f, 17f, 6.5f), wallMat, true);
        Box(root.transform, "Cap", new Vector3(0f, 18.6f, 0f), new Vector3(7.4f, 1.2f, 7.4f), slabMat, true);
        return root;
    }

    enum Hole { None, Door, Window }

    static void WallSide(Transform root, int side, float x0, float x1, float z0, float z1, float y, float h, Hole hole)
    {
        if (side == 0) SpanZ(root, z0, x0, x1, y, h, hole, true);
        else if (side == 1) SpanZ(root, z1, x0, x1, y, h, hole, true);
        else if (side == 2) SpanX(root, x0, z0, z1, y, h, hole);
        else SpanX(root, x1, z0, z1, y, h, hole);
    }

    static void Edge(Transform root, float x0, float z0, float x1, float z1, int floors, bool door)
    {
        bool alongX = Mathf.Abs(z1 - z0) < 0.01f;
        for (int f = 0; f < floors; f++)
        {
            Hole hole = f == 0 && door ? Hole.Door : Hole.Window;
            if (alongX) SpanZ(root, z0, Mathf.Min(x0, x1), Mathf.Max(x0, x1), f * FloorH, FloorH, hole, true);
            else SpanX(root, x0, Mathf.Min(z0, z1), Mathf.Max(z0, z1), f * FloorH, FloorH, hole);
        }
    }

    static void SpanZ(Transform root, float z, float x0, float x1, float y, float h, Hole hole, bool open)
    {
        if (!open) hole = Hole.None;
        WallSpan(root, true, z, x0, x1, y, h, hole);
    }

    static void SpanX(Transform root, float x, float z0, float z1, float y, float h, Hole hole = Hole.None)
    {
        WallSpan(root, false, x, z0, z1, y, h, hole);
    }

    // ---------- 木框透明玻璃窗 ----------
    // 窗洞净高 2.45m（> 角色胶囊 1.85m），窗台 0.45m，可直接跨/跳过窗口
    const float WinW = 1.7f, WinSill = 0.95f, WinHead = 3.1f, WinMinPier = 0.6f;
    const float FrameBar = 0.08f, FrameDepth = 0.14f, PaneT = 0.03f;
    const float DoorW = 1.4f, DoorH = 2.3f;
    static Material windowGlassMat, windowWoodMat;
    static readonly Dictionary<string, Mesh> frameMeshes = new Dictionary<string, Mesh>();

    static void PrepareWindowMaterials()
    {
        const string woodTex = "Assets/Textures/Environment/Wood/WoodFrame_Albedo.png";
        ConfigureFoliageTexture(woodTex, false, false);
        windowWoodMat = BoxMapMat("window_wood", woodTex, null, 0.8f, Color.white);

        var path = MatDir + "/window_glass.mat";
        var glass = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!glass)
        {
            glass = new Material(shader);
            AssetDatabase.CreateAsset(glass, path);
        }
        glass.shader = shader;
        glass.color = new Color(0.78f, 0.88f, 0.92f, 0.16f);
        glass.SetFloat("_Mode", 3f);
        glass.SetInt("_SrcBlend", (int)BlendMode.One);
        glass.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        glass.SetInt("_ZWrite", 0);
        glass.DisableKeyword("_ALPHATEST_ON");
        glass.DisableKeyword("_ALPHABLEND_ON");
        glass.EnableKeyword("_ALPHAPREMULTIPLY_ON");
        glass.renderQueue = 3000;
        if (glass.HasProperty("_Glossiness")) glass.SetFloat("_Glossiness", 0.08f);
        if (glass.HasProperty("_Metallic")) glass.SetFloat("_Metallic", 0f);
        glass.enableInstancing = true;
        EditorUtility.SetDirty(glass);
        windowGlassMat = glass;
        frameMeshes.Clear();
    }

    // 沿墙线的一段墙（alongX：墙线 z=c，沿 x 展开；否则墙线 x=c，沿 z 展开）。门洞居中，其余位置尽量多开大窗
    static void WallSpan(Transform root, bool alongX, float c, float a0, float a1, float y, float h, Hole hole)
    {
        if (hole == Hole.None)
        {
            WallPiece(root, alongX, c, a0, a1, y, y + h, wallMat, "Wall");
            return;
        }
        if (hole == Hole.Door)
        {
            float mid = (a0 + a1) * 0.5f, d0 = mid - DoorW * 0.5f, d1 = mid + DoorW * 0.5f;
            WallPiece(root, alongX, c, d0, d1, y + DoorH, y + h, wallMat, "Lintel");
            WindowRun(root, alongX, c, a0, d0, y, h);
            WindowRun(root, alongX, c, d1, a1, y, h);
            return;
        }
        WindowRun(root, alongX, c, a0, a1, y, h);
    }

    static void WindowRun(Transform root, bool alongX, float c, float a0, float a1, float y, float h)
    {
        float len = a1 - a0;
        float head = Mathf.Min(WinHead, h - 0.35f);
        int fit = Mathf.FloorToInt((len - WinMinPier) / (WinW + WinMinPier));
        int n = (fit + 1) / 2;
        if (n < 1 || head - WinSill < 0.8f)
        {
            WallPiece(root, alongX, c, a0, a1, y, y + h, wallMat, "Wall");
            return;
        }
        float pier = (len - n * WinW) / (n + 1);
        WallPiece(root, alongX, c, a0, a1, y, y + WinSill, wallMat, "Sill");
        WallPiece(root, alongX, c, a0, a1, y + head, y + h, wallMat, "Lintel");
        float u = a0;
        for (int i = 0; i < n; i++)
        {
            WallPiece(root, alongX, c, u, u + pier, y + WinSill, y + head, wallMat, "Wall");
            u += pier;
            Window(root, alongX, c, u, u + WinW, y + WinSill, y + head);
            u += WinW;
        }
        WallPiece(root, alongX, c, u, a1, y + WinSill, y + head, wallMat, "Wall");
    }

    static void WallPiece(Transform root, bool alongX, float c, float u0, float u1, float v0, float v1, Material m, string name, float t = WallT)
    {
        if (u1 - u0 < 0.05f || v1 - v0 < 0.05f) return;
        float cu = (u0 + u1) * 0.5f, cv = (v0 + v1) * 0.5f;
        var pos = alongX ? new Vector3(cu, cv, c) : new Vector3(c, cv, cu);
        var size = alongX ? new Vector3(u1 - u0, v1 - v0, t) : new Vector3(t, v1 - v0, u1 - u0);
        Box(root, name, pos, size, m, true);
    }

    // 一樘窗：可击碎的透明玻璃 + 嵌在外侧的木窗框（中梃 + 上亮横档），窗框只做视觉不带碰撞
    static void Window(Transform root, bool alongX, float c, float u0, float u1, float v0, float v1)
    {
        float w = u1 - u0, hgt = v1 - v0;
        float cu = (u0 + u1) * 0.5f, cv = (v0 + v1) * 0.5f;
        var pos = alongX ? new Vector3(cu, cv, c) : new Vector3(c, cv, cu);
        var paneSize = alongX ? new Vector3(w - FrameBar, hgt - FrameBar, PaneT) : new Vector3(PaneT, hgt - FrameBar, w - FrameBar);
        var pane = Box(root, "Glass", pos, paneSize, windowGlassMat, true);
        pane.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        pane.gameObject.AddComponent<Battlefield3D.Combat.BreakableGlass>();

        var frame = new GameObject("WindowFrame");
        frame.transform.SetParent(root, false);
        frame.transform.localPosition = pos;
        frame.transform.localRotation = alongX ? Quaternion.identity : Quaternion.Euler(0f, 90f, 0f);
        frame.AddComponent<MeshFilter>().sharedMesh = FrameMesh(w, hgt);
        var mr = frame.AddComponent<MeshRenderer>();
        mr.sharedMaterial = windowWoodMat;
    }

    static Mesh FrameMesh(float w, float h)
    {
        string key = w.ToString("0.00") + "x" + h.ToString("0.00");
        if (frameMeshes.TryGetValue(key, out var cached) && cached) return cached;

        var verts = new List<Vector3>();
        var normals = new List<Vector3>();
        var tris = new List<int>();
        void Bar(Vector3 center, Vector3 size)
        {
            Vector3 e = size * 0.5f;
            Vector3[] n = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (var nn in n)
            {
                Vector3 a = new Vector3(nn.y, nn.z, nn.x), b = Vector3.Cross(nn, a);
                int start = verts.Count;
                Vector3 fc = center + Vector3.Scale(nn, e);
                Vector3 da = Vector3.Scale(a, e), db = Vector3.Scale(b, e);
                verts.Add(fc - da - db); verts.Add(fc + da - db); verts.Add(fc + da + db); verts.Add(fc - da + db);
                for (int k = 0; k < 4; k++) normals.Add(nn);
                tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
                tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
            }
        }
        float hw = w * 0.5f, hh = h * 0.5f, b2 = FrameBar * 0.5f;
        Bar(new Vector3(0f, -hh + b2, 0f), new Vector3(w, FrameBar, FrameDepth));
        Bar(new Vector3(0f, hh - b2, 0f), new Vector3(w, FrameBar, FrameDepth));
        Bar(new Vector3(-hw + b2, 0f, 0f), new Vector3(FrameBar, h - FrameBar * 2f, FrameDepth));
        Bar(new Vector3(hw - b2, 0f, 0f), new Vector3(FrameBar, h - FrameBar * 2f, FrameDepth));

        var meshDir = MatDir + "/WindowFrames";
        Directory.CreateDirectory(Abs(meshDir));
        var path = meshDir + "/WindowFrame_" + key + ".asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool isNew = !mesh;
        if (isNew) mesh = new Mesh();
        mesh.Clear();
        mesh.name = "WindowFrame_" + key;
        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        if (isNew) AssetDatabase.CreateAsset(mesh, path);
        else EditorUtility.SetDirty(mesh);
        frameMeshes[key] = mesh;
        return mesh;
    }

    static void OpeningWall(Transform root, float z, float x0, float x1, float y, float h, bool facing, float doorW, float doorH)
    {
        if (doorW < 0.2f)
        {
            Box(root, "Wall", new Vector3((x0 + x1) * 0.5f, y + h * 0.5f, z), new Vector3(x1 - x0, h, WallT), wallMat, true);
            return;
        }
        float mid = (x0 + x1) * 0.5f;
        float left = mid - doorW * 0.5f;
        float right = mid + doorW * 0.5f;
        if (left - x0 > 0.05f)
            Box(root, "Wall", new Vector3((x0 + left) * 0.5f, y + h * 0.5f, z), new Vector3(left - x0, h, WallT), wallMat, true);
        if (x1 - right > 0.05f)
            Box(root, "Wall", new Vector3((right + x1) * 0.5f, y + h * 0.5f, z), new Vector3(x1 - right, h, WallT), wallMat, true);
        float top = h - doorH;
        if (top > 0.05f)
            Box(root, "Lintel", new Vector3(mid, y + doorH + top * 0.5f, z), new Vector3(doorW, top, WallT), wallMat, true);
    }

    static void SideWithWindow(Transform root, float x, float z0, float z1, float height)
    {
        if (height < 4.5f)
        {
            SpanX(root, x, z0, z1, 0f, height);
            return;
        }
        SpanX(root, x, z0, z1, 0f, 2.6f);
        SpanX(root, x, z0, z1, 2.6f, 3.5f, Hole.Window);
        float top = height - 6.1f;
        if (top > 0.05f) SpanX(root, x, z0, z1, 6.1f, top);
    }

    static void Slab(Transform root, float x0, float z0, float x1, float z1, float y, Rect hole, bool useHole)
    {
        float t = 0.16f;
        float cy = y - t * 0.5f;
        if (!useHole)
        {
            Box(root, "Slab", new Vector3((x0 + x1) * 0.5f, cy, (z0 + z1) * 0.5f), new Vector3(x1 - x0, t, z1 - z0), slabMat, true);
            return;
        }
        float hx0 = hole.x, hz0 = hole.y, hx1 = hole.xMax, hz1 = hole.yMax;
        if (hz0 - z0 > 0.05f)
            Box(root, "Slab", new Vector3((x0 + x1) * 0.5f, cy, (z0 + hz0) * 0.5f), new Vector3(x1 - x0, t, hz0 - z0), slabMat, true);
        if (z1 - hz1 > 0.05f)
            Box(root, "Slab", new Vector3((x0 + x1) * 0.5f, cy, (hz1 + z1) * 0.5f), new Vector3(x1 - x0, t, z1 - hz1), slabMat, true);
        if (hx0 - x0 > 0.05f)
            Box(root, "Slab", new Vector3((x0 + hx0) * 0.5f, cy, (hz0 + hz1) * 0.5f), new Vector3(hx0 - x0, t, hz1 - hz0), slabMat, true);
        if (x1 - hx1 > 0.05f)
            Box(root, "Slab", new Vector3((hx1 + x1) * 0.5f, cy, (hz0 + hz1) * 0.5f), new Vector3(x1 - hx1, t, hz1 - hz0), slabMat, true);
    }

    static void Flight(Transform root, float x, float z0, float y0, float width)
    {
        float run = FloorH / Mathf.Tan(Slope * Mathf.Deg2Rad);
        int n = 14;
        float stepH = FloorH / n;
        float stepD = run / n;
        for (int i = 0; i < n; i++)
        {
            var step = Box(root, "Step", new Vector3(x, y0 + (i + 1) * stepH - stepH * 0.5f, z0 + (i + 0.5f) * stepD),
                new Vector3(width, stepH, stepD), stepMat, false);
            _ = step;
        }
        float hyp = Mathf.Sqrt(FloorH * FloorH + run * run);
        Vector3 forward = new Vector3(0f, FloorH, run).normalized;
        Vector3 up = new Vector3(0f, run, -FloorH).normalized;
        Vector3 mid = new Vector3(x, y0 + FloorH * 0.5f, z0 + run * 0.5f);
        var ramp = Box(root, "Ramp", mid - up * 0.11f, new Vector3(width, 0.22f, hyp + 0.5f), stepMat, true);
        ramp.localRotation = Quaternion.LookRotation(forward, up);
        ramp.GetComponent<Renderer>().enabled = false;
    }

    static void FlightX(Transform root, float x0, float z, float y0, float run, float width)
    {
        int n = 14;
        float stepH = FloorH / n;
        float stepD = run / n;
        for (int i = 0; i < n; i++)
        {
            var step = Box(root, "Step", new Vector3(x0 + (i + 0.5f) * stepD, y0 + (i + 1) * stepH - stepH * 0.5f, z),
                new Vector3(stepD, stepH, width), stepMat, false);
            _ = step;
        }
        float hyp = Mathf.Sqrt(FloorH * FloorH + run * run);
        Vector3 forward = new Vector3(run, FloorH, 0f).normalized;
        Vector3 up = new Vector3(-FloorH, run, 0f).normalized;
        Vector3 mid = new Vector3(x0 + run * 0.5f, y0 + FloorH * 0.5f, z);
        var ramp = Box(root, "Ramp", mid - up * 0.11f, new Vector3(width, 0.22f, hyp + 0.5f), stepMat, true);
        ramp.localRotation = Quaternion.LookRotation(forward, up);
        ramp.GetComponent<Renderer>().enabled = false;
    }

    static float GroundY(float x, float z)
    {
        if (!activeTerrain) return island != null && island.meta != null ? island.meta.elevation.townBaseY : 1.5f;
        return activeTerrain.transform.position.y + activeTerrain.SampleHeight(new Vector3(x, 0f, z));
    }

    static float SmoothStep01(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-5f, edge1 - edge0));
        return t * t * (3f - 2f * t);
    }

    static float RectDist(float x, float z, float minX, float maxX, float minZ, float maxZ)
    {
        float dx = Mathf.Max(0f, Mathf.Max(minX - x, x - maxX));
        float dz = Mathf.Max(0f, Mathf.Max(minZ - z, z - maxZ));
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    enum PeakKind { Crag, Mesa, Ridge }

    struct Peak
    {
        public PeakKind kind;
        public float x, z, x2, z2, r, h;
        public Peak(PeakKind kind, float x, float z, float r, float h, float x2 = 0f, float z2 = 0f)
        {
            this.kind = kind; this.x = x; this.z = z; this.r = r; this.h = h; this.x2 = x2; this.z2 = z2;
        }
    }

    static readonly Peak[] Peaks =
    {
        new Peak(PeakKind.Crag, -150f, 140f, 75f, 44f),
        new Peak(PeakKind.Ridge, -95f, 165f, 45f, 30f, -55f, 180f),
        new Peak(PeakKind.Crag, 10f, 188f, 50f, 32f),
        new Peak(PeakKind.Crag, 95f, 150f, 70f, 42f),
        new Peak(PeakKind.Mesa, 180f, 110f, 50f, 24f),
        new Peak(PeakKind.Crag, 228f, 20f, 60f, 36f),
        new Peak(PeakKind.Ridge, 55f, -178f, 45f, 30f, 130f, -165f),
        new Peak(PeakKind.Crag, -110f, -172f, 55f, 34f),
        new Peak(PeakKind.Mesa, -215f, -92f, 45f, 22f),
        new Peak(PeakKind.Crag, -232f, 42f, 65f, 40f),
    };

    // 可攀爬坡度上限：CharacterController.slopeLimit 为 45°，地形处处不超过约 40°
    const float ClimbSlopeDeg = 38f;
    const float MountainConeDeg = 34f;

    static float MountainHeight(float x, float z)
    {
        float best = 0f;
        foreach (var p in Peaks)
        {
            float d;
            if (p.kind == PeakKind.Ridge)
            {
                Vector2 a = new Vector2(p.x, p.z), b = new Vector2(p.x2, p.z2), q = new Vector2(x, z);
                Vector2 ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / ab.sqrMagnitude);
                d = Vector2.Distance(q, a + ab * t);
            }
            else
                d = Mathf.Sqrt((x - p.x) * (x - p.x) + (z - p.z) * (z - p.z));
            if (d > p.r * 1.4f) continue;
            float ang = Mathf.Atan2(z - p.z, x - p.x);
            float wob = 1f + 0.14f * Mathf.Sin(3f * ang + p.x * 0.1f) + 0.07f * Mathf.Sin(5f * ang + p.z * 0.07f);
            float u = d / (p.r * wob);
            if (u >= 1f) continue;
            float ridged = 1f - Mathf.Abs(Mathf.PerlinNoise(x * 0.05f + p.x, z * 0.05f + p.z) * 2f - 1f);
            float hgt;
            if (p.kind == PeakKind.Mesa)
                hgt = p.h * (1f - SmoothStep01(0.45f, 1f, u)) * (0.92f + 0.08f * ridged);
            else
                hgt = p.h * Mathf.Pow(1f - u, 1.5f) * (0.85f + 0.25f * ridged);
            best = Mathf.Max(best, hgt);
        }
        return best;
    }

    // 山体允许的最大高度：从城区、教堂台地与道路边缘按 MountainConeDeg 斜锥抬升，保证山脚坡度可爬
    static float MountainLimit(float x, float z, float dTown)
    {
        float cone = Mathf.Tan(MountainConeDeg * Mathf.Deg2Rad);
        float limit = Mathf.Max(0f, dTown - 10f) * cone;
        limit = Mathf.Min(limit, Mathf.Max(0f, RectDist(x, z, -50f, 40f, 55f, 128f) - 6f) * cone);
        if (island?.roads == null) return limit;
        var q = new Vector2(x, z);
        foreach (var road in island.roads)
        {
            if (road.start == null || road.end == null) continue;
            Vector2 a = new Vector2(road.start[0], road.start[1]), b = new Vector2(road.end[0], road.end[1]);
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(0.01f, ab.sqrMagnitude));
            float d = Vector2.Distance(q, a + ab * t);
            float half = road.width * 0.5f + 3f;
            limit = Mathf.Min(limit, Mathf.Max(0f, d - half - 4f) * cone);
            if (limit <= 0f) return 0f;
        }
        return limit;
    }

    static float ComputeIslandHeight(float x, float z, float townY, float hillY, float seabedY)
    {
        // 1. 城镇核心平地 X∈[-165,165], Z∈[-110,58]
        float dTown = RectDist(x, z, -165f, 165f, -110f, 58f);

        // 2. 北侧教堂高地台地 X∈[-45,35], Z∈[82,122]，南向 Z∈[55,82] 平滑斜坡
        float dChurchX = Mathf.Max(0f, Mathf.Max(-45f - x, x - 35f));
        float churchMaskX = 1f - SmoothStep01(0f, 22f, dChurchX);
        float churchRampN = SmoothStep01(55f, 82f, z);
        float churchBack = 1f - SmoothStep01(122f, 152f, z);
        float churchBlend = churchMaskX * churchRampN * churchBack;

        // 3. 城外为平缓起伏的野地（不再有一圈连续环山）
        float n1 = Mathf.PerlinNoise((x + 412.3f) * 0.014f, (z + 287.7f) * 0.014f);
        float n2 = Mathf.PerlinNoise((x + 831.1f) * 0.032f, (z + 619.4f) * 0.032f);
        float fbm = n1 * 0.7f + n2 * 0.3f;
        float h = Mathf.Lerp(townY, townY + Mathf.Lerp(0.2f, 1.8f, fbm), SmoothStep01(8f, 40f, dTown));
        h = Mathf.Lerp(h, hillY, churchBlend);

        float nx = x / 258f;
        float nz = z / 206f;
        float coastNoise = (Mathf.PerlinNoise((x + 500f) * 0.012f, (z + 500f) * 0.012f) - 0.5f) * 0.08f;
        float rEllip = Mathf.Sqrt(nx * nx + nz * nz) + coastNoise;

        // 4. 海岸沙滩与海底（覆盖 550x450 海岛外缘，平滑穿过 Y=0.0m 至 Y=-4.0m）
        float coastDrop = SmoothStep01(0.84f, 1.06f, rEllip);
        h = Mathf.Lerp(h, seabedY, coastDrop);

        // 5. 环岛独立大山（地形本身，可攀爬）：岩石尖峰 / 平顶台山 / 长条山脊，部分伸入海中成岬角
        float mountain = MountainHeight(x, z);
        if (mountain > 0.01f)
            h += Mathf.Min(mountain, MountainLimit(x, z, dTown));

        // 严格锁定主城区平地与教堂台地顶部
        if (dTown <= 0.001f && z <= 55.0f) h = townY;
        if (x >= -45f && x <= 35f && z >= 82f && z <= 122f) h = hillY;

        return Mathf.Clamp(h, TerrainBaseY, TerrainBaseY + TerrainMaxH);
    }

    const int HeightRes = 513;

    static void RestoreTerrainHeights(Elev elev)
    {
        if (!activeTerrain) return;
        var td = activeTerrain.terrainData;
        float origin = -TerrainSize * 0.5f;
        activeTerrain.transform.position = new Vector3(origin, TerrainBaseY, origin);
        if (td.heightmapResolution != HeightRes) td.heightmapResolution = HeightRes;
        td.size = new Vector3(TerrainSize, TerrainMaxH, TerrainSize);
        // GetHoles 在编辑器里可能读不到 Paint Holes 刷出的洞，因此无条件整张写回实心
        int hr = td.holesResolution;
        var holes = td.GetHoles(0, 0, hr, hr);
        int holeCount = 0;
        for (int iz = 0; iz < hr; iz++)
            for (int ix = 0; ix < hr; ix++)
            {
                if (!holes[iz, ix]) holeCount++;
                holes[iz, ix] = true;
            }
        td.SetHoles(0, 0, holes);
        td.SyncTexture(TerrainData.HolesTextureName);
        EditorUtility.SetDirty(td);
        Debug.Log($"地形挖洞已整张填实（检测到 {holeCount} 格）");
        var want = ComputeHeightmap(elev);
        var have = td.GetHeights(0, 0, HeightRes, HeightRes);
        int minX = int.MaxValue, minZ = int.MaxValue, maxX = -1, maxZ = -1, count = 0;
        for (int iz = 0; iz < HeightRes; iz++)
            for (int ix = 0; ix < HeightRes; ix++)
            {
                if (Mathf.Abs(want[iz, ix] - have[iz, ix]) * TerrainMaxH < 0.02f) continue;
                count++;
                minX = Mathf.Min(minX, ix); maxX = Mathf.Max(maxX, ix);
                minZ = Mathf.Min(minZ, iz); maxZ = Mathf.Max(maxZ, iz);
            }
        if (count == 0) return;
        td.SetHeights(0, 0, want);
        EditorUtility.SetDirty(td);
        float step = TerrainSize / (HeightRes - 1);
        Debug.Log($"地形高度已修复：{count} 个采样点，范围 X {origin + minX * step:F0}~{origin + maxX * step:F0}，Z {origin + minZ * step:F0}~{origin + maxZ * step:F0}");
    }

    static float[,] ComputeHeightmap(Elev elev)
    {
        const int res = HeightRes;
        float[,] raw = new float[res, res];
        float origin = -TerrainSize * 0.5f;
        float step = TerrainSize / (res - 1);
        float townY = elev.townBaseY;
        float hillY = Mathf.Max(9.0f, elev.churchHillY);
        float seabedY = elev.seabedMinY;

        for (int iz = 0; iz < res; iz++)
        {
            float z = origin + iz * step;
            for (int ix = 0; ix < res; ix++)
            {
                float x = origin + ix * step;
                raw[iz, ix] = ComputeIslandHeight(x, z, townY, hillY, seabedY);
            }
        }

        // 坡度上限：八邻域斜率削峰（只降不升），任意方向都不超过 ClimbSlopeDeg，城内与教堂台地保持锁定
        var locked = new bool[res, res];
        for (int iz = 0; iz < res; iz++)
        {
            float z = origin + iz * step;
            for (int ix = 0; ix < res; ix++)
            {
                float x = origin + ix * step;
                if (x >= -165f && x <= 165f && z >= -110f && z <= 55f) { raw[iz, ix] = townY; locked[iz, ix] = true; }
                else if (x >= -45f && x <= 35f && z >= 82f && z <= 122f) { raw[iz, ix] = hillY; locked[iz, ix] = true; }
            }
        }
        float lim = step * Mathf.Tan(ClimbSlopeDeg * Mathf.Deg2Rad);
        float diag = lim * 1.41421356f;
        for (int pass = 0; pass < 3; pass++)
        {
            for (int iz = 0; iz < res; iz++)
                for (int ix = 0; ix < res; ix++)
                {
                    if (locked[iz, ix]) continue;
                    float c = raw[iz, ix];
                    if (ix > 0) c = Mathf.Min(c, raw[iz, ix - 1] + lim);
                    if (iz > 0)
                    {
                        c = Mathf.Min(c, raw[iz - 1, ix] + lim);
                        if (ix > 0) c = Mathf.Min(c, raw[iz - 1, ix - 1] + diag);
                        if (ix < res - 1) c = Mathf.Min(c, raw[iz - 1, ix + 1] + diag);
                    }
                    raw[iz, ix] = c;
                }
            for (int iz = res - 1; iz >= 0; iz--)
                for (int ix = res - 1; ix >= 0; ix--)
                {
                    if (locked[iz, ix]) continue;
                    float c = raw[iz, ix];
                    if (ix < res - 1) c = Mathf.Min(c, raw[iz, ix + 1] + lim);
                    if (iz < res - 1)
                    {
                        c = Mathf.Min(c, raw[iz + 1, ix] + lim);
                        if (ix > 0) c = Mathf.Min(c, raw[iz + 1, ix - 1] + diag);
                        if (ix < res - 1) c = Mathf.Min(c, raw[iz + 1, ix + 1] + diag);
                    }
                    raw[iz, ix] = c;
                }
        }

        float[,] heights = new float[res, res];
        for (int iz = 0; iz < res; iz++)
            for (int ix = 0; ix < res; ix++)
                heights[iz, ix] = Mathf.Clamp01((raw[iz, ix] - TerrainBaseY) / TerrainMaxH);
        return heights;
    }

    static Terrain BuildIslandTerrain(Transform root, Elev elev)
    {
        const int res = HeightRes;
        float origin = -TerrainSize * 0.5f;
        var heights = ComputeHeightmap(elev);

        string dataPath = TerrainDir + "/TownTerrainData.asset";
        var td = AssetDatabase.LoadAssetAtPath<TerrainData>(dataPath);
        if (!td)
        {
            td = new TerrainData();
            AssetDatabase.CreateAsset(td, dataPath);
        }
        td.heightmapResolution = res;
        td.size = new Vector3(TerrainSize, TerrainMaxH, TerrainSize);
        td.SetHeights(0, 0, heights);

        PaintGround(td);

        var go = new GameObject("IslandTerrain");
        go.transform.SetParent(root, false);
        go.transform.position = new Vector3(origin, TerrainBaseY, origin);
        var terrain = go.AddComponent<Terrain>();
        terrain.terrainData = td;
        terrain.heightmapPixelError = 4f;
        terrain.drawInstanced = false;
        var tShader = Shader.Find("Nature/Terrain/Standard") ?? Shader.Find("Nature/Terrain/Diffuse");
        if (tShader)
        {
            string tMatPath = TerrainDir + "/TownTerrain.mat";
            var tMat = AssetDatabase.LoadAssetAtPath<Material>(tMatPath);
            if (!tMat)
            {
                tMat = new Material(tShader);
                AssetDatabase.CreateAsset(tMat, tMatPath);
            }
            if (tMat.HasProperty("_Glossiness")) tMat.SetFloat("_Glossiness", 0f);
            if (tMat.HasProperty("_Metallic")) tMat.SetFloat("_Metallic", 0f);
            EditorUtility.SetDirty(tMat);
            terrain.materialTemplate = tMat;
        }
        var col = go.AddComponent<TerrainCollider>();
        col.terrainData = td;
        MarkStatic(go);
        return terrain;
    }

    const int GroundRes = 512;
    static float[,] townZone;   // 建筑区权重（水泥/水泥砖）
    // 沙滩 / 泥草地 / 岩石按海拔坡度混合；建筑区内覆盖为水泥地，楼周边一圈为水泥砖
    static void PaintGround(TerrainData td)
    {
        td.terrainLayers = new TerrainLayer[]
        {
            EnsureTerrainLayer("Layer_Sand", Sand, 6f, 101, "Assets/Textures/Environment/Sand/Sand_Albedo.jpg", "Assets/Textures/Environment/Sand/Sand_Normal.jpg"),
            EnsureTerrainLayer("Layer_Grass", GrassCol, 8f, 202, "Assets/Textures/Environment/GrassDirt/GrassDirt_Albedo.jpg", "Assets/Textures/Environment/GrassDirt/GrassDirt_Normal.jpg"),
            EnsureTerrainLayer("Layer_Rock", RockCol, 9f, 303, "Assets/Textures/Environment/Rock/Rock_Albedo.jpg", "Assets/Textures/Environment/Rock/Rock_Normal.jpg"),
            EnsureTerrainLayer("Layer_Concrete", new Color(0.62f, 0.62f, 0.60f), 4f, 404, "Assets/Textures/Environment/Concrete/Concrete_Albedo.jpg", "Assets/Textures/Environment/Concrete/Concrete_Normal.jpg"),
            EnsureTerrainLayer("Layer_Pavers", new Color(0.60f, 0.60f, 0.58f), PaverTile, 505, "Assets/Textures/Environment/Road/Sidewalk_Pavers_Albedo.jpg", "Assets/Textures/Environment/Road/Sidewalk_Pavers_Normal.jpg")
        };
        ComputeTownZone();
        td.alphamapResolution = GroundRes;
        var alpha = new float[GroundRes, GroundRes, 5];
        for (int iz = 0; iz < GroundRes; iz++)
        {
            float nz = (iz + 0.5f) / GroundRes;
            for (int ix = 0; ix < GroundRes; ix++)
            {
                float nx = (ix + 0.5f) / GroundRes;
                float worldY = TerrainBaseY + td.GetInterpolatedHeight(nx, nz);
                float steepDeg = td.GetSteepness(nx, nz);
                float wSand = 1f - SmoothStep01(0.45f, 1.25f, worldY);
                float wRock = SmoothStep01(24f, 32f, steepDeg) * (1f - wSand * 0.7f);
                float wGrass = Mathf.Clamp01(1f - wSand - wRock);
                float sum = wSand + wGrass + wRock;
                if (sum < 1e-4f) { wGrass = 1f; sum = 1f; }
                float town = townZone[iz, ix];
                float wild = (1f - town) / sum;
                alpha[iz, ix, 0] = wSand * wild;
                alpha[iz, ix, 1] = wGrass * wild;
                alpha[iz, ix, 2] = wRock * wild;
                alpha[iz, ix, 3] = town;
                alpha[iz, ix, 4] = 0f;
            }
        }
        td.SetAlphamaps(0, 0, alpha);
        EditorUtility.SetDirty(td);
    }

    static void ComputeTownZone()
    {
        int n = GroundRes;
        float cell = TerrainSize / n;
        float origin = -TerrainSize * 0.5f;
        var near = new float[n, n];
        for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++) near[iz, ix] = 99f;
        if (island.buildings != null)
        {
            foreach (var b in island.buildings)
            {
                if (b.pos == null || b.size == null) continue;
                float hx = b.size[0] * 0.5f, hz = b.size[2] * 0.5f;
                float reach = Mathf.Sqrt(hx * hx + hz * hz) + 16f;
                float r = -b.rotY * Mathf.Deg2Rad;
                float co = Mathf.Cos(r), si = Mathf.Sin(r);
                int ix0 = Mathf.Max(0, (int)((b.pos[0] - reach - origin) / cell)), ix1 = Mathf.Min(n - 1, (int)((b.pos[0] + reach - origin) / cell));
                int iz0 = Mathf.Max(0, (int)((b.pos[2] - reach - origin) / cell)), iz1 = Mathf.Min(n - 1, (int)((b.pos[2] + reach - origin) / cell));
                for (int iz = iz0; iz <= iz1; iz++)
                    for (int ix = ix0; ix <= ix1; ix++)
                    {
                        float dx = origin + (ix + 0.5f) * cell - b.pos[0];
                        float dz = origin + (iz + 0.5f) * cell - b.pos[2];
                        float lx = Mathf.Max(0f, Mathf.Abs(dx * co + dz * si) - hx);
                        float lz = Mathf.Max(0f, Mathf.Abs(-dx * si + dz * co) - hz);
                        near[iz, ix] = Mathf.Min(near[iz, ix], Mathf.Sqrt(lx * lx + lz * lz));
                    }
            }
        }
        // 楼外 11m 内为建筑区，再做 ±4 格盒式模糊：填平楼间小缝并柔化边缘
        var mask = new float[n, n];
        for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++) mask[iz, ix] = near[iz, ix] <= 11f ? 1f : 0f;
        mask = BoxBlur(BoxBlur(mask, 4, true), 4, false);
        townZone = new float[n, n];
        for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                // 城镇矩形内整片水泥地，矩形外仍按楼栋距离铺水泥
                float wx = origin + (ix + 0.5f) * cell, wz = origin + (iz + 0.5f) * cell;
                float rect = 1f - SmoothStep01(0f, 6f, RectDist(wx, wz, -165f, 165f, -110f, 58f));
                townZone[iz, ix] = Mathf.Max(rect, SmoothStep01(0.3f, 0.7f, mask[iz, ix]));
            }
    }

    static float[,] BoxBlur(float[,] src, int radius, bool horizontal)
    {
        int n = src.GetLength(0);
        var dst = new float[n, n];
        for (int a = 0; a < n; a++)
        {
            float acc = 0f;
            int count = 0;
            for (int k = -radius; k <= radius; k++)
            {
                int b = Mathf.Clamp(k, 0, n - 1);
                acc += horizontal ? src[a, b] : src[b, a];
                count++;
            }
            for (int b = 0; b < n; b++)
            {
                if (horizontal) dst[a, b] = acc / count; else dst[b, a] = acc / count;
                int add = Mathf.Min(n - 1, b + radius + 1), sub = Mathf.Max(0, b - radius);
                acc += (horizontal ? src[a, add] : src[add, a]) - (horizontal ? src[a, sub] : src[sub, a]);
            }
        }
        return dst;
    }

    static float TownZoneAt(float x, float z)
    {
        if (townZone == null) return 0f;
        int ix = Mathf.Clamp((int)((x + TerrainSize * 0.5f) / TerrainSize * GroundRes), 0, GroundRes - 1);
        int iz = Mathf.Clamp((int)((z + TerrainSize * 0.5f) / TerrainSize * GroundRes), 0, GroundRes - 1);
        return townZone[iz, ix];
    }

    static TerrainLayer EnsureTerrainLayer(string name, Color baseColor, float tileSize, int seed, string albedoPath = null, string normalPath = null)
    {
        string texPath = TerrainDir + "/" + name + ".png";
        string absTex = Abs(texPath);
        if (!File.Exists(absTex))
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float g = (Hash01(x * 73 + y * 151, seed) - 0.5f) * 0.06f;
                    var c = new Color(
                        Mathf.Clamp01(baseColor.r + g),
                        Mathf.Clamp01(baseColor.g + g),
                        Mathf.Clamp01(baseColor.b + g),
                        1f);
                    tex.SetPixel(x, y, c);
                }
            }
            tex.Apply();
            File.WriteAllBytes(absTex, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
        }
        var diffuse = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
        string layerPath = TerrainDir + "/" + name + ".terrainlayer";
        var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(layerPath);
        if (!layer)
        {
            layer = new TerrainLayer();
            AssetDatabase.CreateAsset(layer, layerPath);
        }
        if (!string.IsNullOrEmpty(albedoPath))
        {
            var photo = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
            if (photo) diffuse = photo;
        }
        layer.diffuseTexture = diffuse;
        if (!string.IsNullOrEmpty(normalPath))
        {
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            if (normal) layer.normalMapTexture = normal;
        }
        layer.tileSize = new Vector2(tileSize, tileSize);
        layer.normalScale = 0.55f;
        layer.smoothness = 0.05f;
        layer.metallic = 0f;
        layer.specular = Color.black;
        EditorUtility.SetDirty(layer);
        return layer;
    }

    static void BuildOcean(Transform root, Elev elev, Size land)
    {
        float span = TerrainSize + 240f;
        var ocean = Box(root, "Ocean", new Vector3(0f, elev.seaLevelY, 0f), new Vector3(span, 0.04f, span), seaMat, false);
        ocean.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        MarkStatic(ocean.gameObject);
        var bounds = new GameObject("DeepWater");
        bounds.transform.SetParent(root, false);
        MarkStatic(bounds);
    }

    // ---------- 街道：柏油双向车道 + 路缘石 + 人行道 + 标线 ----------
    const float CurbH = 0.15f;
    const float CurbW = 0.18f;
    const float AsphaltTile = 3f;
    const float PaverTile = 1.92f;

    class Street
    {
        public RoadSeg road;
        public Vector2 a, dir, right;
        public float len, half, walk, lift;
        public bool paved, main, startJunction, endJunction;
        public float T0 => startJunction ? -half : 0f;
        public float T1 => endJunction ? len + half : len;
        public Vector2 At(float t, float lateral) => a + dir * t + right * lateral;
    }

    static readonly List<Street> streets = new List<Street>();

    class MeshBuf
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int>[] sub;
        public MeshBuf(int subCount)
        {
            sub = new List<int>[subCount];
            for (int i = 0; i < subCount; i++) sub[i] = new List<int>();
        }

        // p0..p3 沿周长顺序
        public void Quad(int s, Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector2 u0, Vector2 u1, Vector2 u2, Vector2 u3, Vector3 facing)
        {
            int i = v.Count;
            v.Add(p0); v.Add(p1); v.Add(p2); v.Add(p3);
            uv.Add(u0); uv.Add(u1); uv.Add(u2); uv.Add(u3);
            bool flip = Vector3.Dot(Vector3.Cross(p1 - p0, p2 - p0), facing) < 0f;
            if (flip) { sub[s].Add(i); sub[s].Add(i + 2); sub[s].Add(i + 1); sub[s].Add(i); sub[s].Add(i + 3); sub[s].Add(i + 2); }
            else { sub[s].Add(i); sub[s].Add(i + 1); sub[s].Add(i + 2); sub[s].Add(i); sub[s].Add(i + 2); sub[s].Add(i + 3); }
        }

        public Mesh Build(string name)
        {
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.subMeshCount = sub.Length;
            for (int i = 0; i < sub.Length; i++) m.SetTriangles(sub[i], i);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }
    }

    static void PlanStreets()
    {
        streets.Clear();
        if (island == null || island.roads == null) return;
        int idx = 0;
        foreach (var road in island.roads)
        {
            if (road.start == null || road.end == null) continue;
            var s = new Street { road = road };
            s.a = new Vector2(road.start[0], road.start[1]);
            Vector2 delta = new Vector2(road.end[0], road.end[1]) - s.a;
            s.len = delta.magnitude;
            if (s.len < 0.1f) continue;
            s.dir = delta / s.len;
            s.right = new Vector2(s.dir.y, -s.dir.x);
            string type = road.type ?? "";
            s.paved = !type.Contains("dirt");
            s.main = type == "main_asphalt";
            // 国标双向两车道（宽度写在 town_layout.json，建筑已按此退让）：
            // 主干道 2×3.5m 车道 + 两侧 0.5m 路缘带 = 8.0m，人行道 3.0m；次干道 2×3.5m = 7.0m，人行道 2.5m
            s.half = road.width * 0.5f;
            s.walk = !s.paved ? 0f : s.main ? 3.0f : 2.5f;
            s.lift = (s.paved ? (s.main ? 0.08f : 0.065f) : 0.04f) + idx * 0.0015f;
            idx++;
            streets.Add(s);
        }
        foreach (var s in streets)
        {
            s.startJunction = TouchesOther(s, s.a);
            s.endJunction = TouchesOther(s, s.At(s.len, 0f));
        }
    }

    static float SegDist(Street s, Vector2 q, float t0, float t1)
    {
        float t = Mathf.Clamp(Vector2.Dot(q - s.a, s.dir), t0, t1);
        return Vector2.Distance(q, s.a + s.dir * t);
    }

    static bool TouchesOther(Street s, Vector2 p)
    {
        foreach (var o in streets)
            if (o != s && SegDist(o, p, 0f, o.len) < o.half + 0.5f) return true;
        return false;
    }

    // 位于其他街道车行道（pad 外扩）之内
    static bool InOtherStreet(Street self, Vector2 q, float pad, bool pavedOnly, bool withWalk)
    {
        foreach (var o in streets)
        {
            if (o == self || (pavedOnly && !o.paved)) continue;
            float reach = o.half + pad + (withWalk ? o.walk : 0f);
            if (SegDist(o, q, o.T0, o.T1) < reach) return true;
        }
        return false;
    }

    static float SurfaceY(Street s, float t, float lateral)
    {
        Vector2 l = s.At(t, -s.half), r = s.At(t, s.half);
        float yl = GroundY(l.x, l.y), yr = GroundY(r.x, r.y);
        return Mathf.Lerp(yl, yr, (lateral + s.half) / (2f * s.half)) + s.lift;
    }

    static Vector3 SurfacePoint(Street s, float t, float lateral, float up)
    {
        Vector2 p = s.At(t, lateral);
        return new Vector3(p.x, SurfaceY(s, t, lateral) + up, p.y);
    }

    static List<Vector2> FreeRuns(float t0, float t1, float step, System.Func<float, bool> blocked)
    {
        var runs = new List<Vector2>();
        float start = float.NaN;
        int n = Mathf.Max(1, Mathf.CeilToInt((t1 - t0) / step));
        for (int i = 0; i <= n; i++)
        {
            float t = Mathf.Lerp(t0, t1, (float)i / n);
            bool free = !blocked(t);
            if (free && float.IsNaN(start)) start = t;
            if ((!free || i == n) && !float.IsNaN(start))
            {
                float end = free ? t : Mathf.Lerp(t0, t1, (i - 1f) / n);
                if (end - start > 0.4f) runs.Add(new Vector2(start, end));
                start = float.NaN;
            }
        }
        return runs;
    }

    static void BuildStreets(Transform root)
    {
        PlanStreets();
        var holder = new GameObject("Streets").transform;
        holder.SetParent(root, false);
        foreach (var s in streets)
        {
            string id = string.IsNullOrEmpty(s.road.id) ? "Road" : s.road.id;
            var go = MeshObject(holder, id, BuildCarriageway(s), s.paved ? roadMat : dirtMat);
            if (!s.paved) continue;
            MeshObject(go.transform, "Sidewalk_" + id, BuildSidewalks(s, go.transform), sidewalkMat, curbMat);
            MeshObject(go.transform, "Markings_" + id, BuildMarkings(s), lineWhiteMat, lineYellowMat);
        }
        MarkStatic(holder.gameObject);
    }

    static GameObject MeshObject(Transform parent, string name, Mesh mesh, params Material[] mats)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = mats;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        return go;
    }

    static Mesh BuildCarriageway(Street s)
    {
        var buf = new MeshBuf(1);
        float uvScale = s.paved ? 1f / AsphaltTile : 0.33f;
        float t0 = s.T0, t1 = s.T1;
        int n = Mathf.Max(2, Mathf.CeilToInt(t1 - t0));
        for (int i = 0; i < n; i++)
        {
            float ta = Mathf.Lerp(t0, t1, (float)i / n), tb = Mathf.Lerp(t0, t1, (i + 1f) / n);
            var p0 = SurfacePoint(s, ta, -s.half, 0f);
            var p1 = SurfacePoint(s, ta, s.half, 0f);
            var p2 = SurfacePoint(s, tb, s.half, 0f);
            var p3 = SurfacePoint(s, tb, -s.half, 0f);
            buf.Quad(0, p0, p1, p2, p3, Uv(p0, uvScale), Uv(p1, uvScale), Uv(p2, uvScale), Uv(p3, uvScale), Vector3.up);
        }
        return buf.Build(s.road.id + "_Road");
    }

    static Vector2 Uv(Vector3 p, float scale) => new Vector2(p.x * scale, p.z * scale);

    static Mesh BuildSidewalks(Street s, Transform colliderParent)
    {
        var buf = new MeshBuf(2);
        float uvPaver = 1f / PaverTile;
        float t0 = s.startJunction ? -(s.half + s.walk) : 0f;
        float t1 = s.endJunction ? s.len + s.half + s.walk : s.len;
        for (int side = -1; side <= 1; side += 2)
        {
            float inner = side * s.half;
            float curbOut = side * (s.half + CurbW);
            float outer = side * (s.half + s.walk);
            float mid = side * (s.half + s.walk * 0.5f);
            var runs = FreeRuns(t0, t1, 0.5f, t =>
            {
                Vector2 c = s.At(t, mid);
                return InOtherStreet(s, c, 0.1f, false, false) || GroundY(c.x, c.y) < 0.3f;
            });
            foreach (var run in runs)
            {
                int n = Mathf.Max(1, Mathf.CeilToInt((run.y - run.x) / 1f));
                Vector3 lateralOut = new Vector3(s.right.x, 0f, s.right.y) * side;
                for (int i = 0; i < n; i++)
                {
                    float ta = Mathf.Lerp(run.x, run.y, (float)i / n), tb = Mathf.Lerp(run.x, run.y, (i + 1f) / n);
                    float ya = SurfaceY(s, ta, inner), yb = SurfaceY(s, tb, inner);
                    Vector3 Pt(float t, float lat, float y) { var q = s.At(t, lat); return new Vector3(q.x, y, q.y); }
                    // 路缘石顶面与朝车道立面
                    var ci0 = Pt(ta, inner, ya + CurbH); var ci1 = Pt(tb, inner, yb + CurbH);
                    var co0 = Pt(ta, curbOut, ya + CurbH); var co1 = Pt(tb, curbOut, yb + CurbH);
                    buf.Quad(1, ci0, co0, co1, ci1, new Vector2(0f, ta), new Vector2(CurbW, ta), new Vector2(CurbW, tb), new Vector2(0f, tb), Vector3.up);
                    var cb0 = Pt(ta, inner, ya - 0.02f); var cb1 = Pt(tb, inner, yb - 0.02f);
                    buf.Quad(1, cb0, ci0, ci1, cb1, new Vector2(0f, ta), new Vector2(CurbH, ta), new Vector2(CurbH, tb), new Vector2(0f, tb), -lateralOut);
                    // 人行道铺装面
                    var w0 = Pt(ta, outer, ya + CurbH); var w1 = Pt(tb, outer, yb + CurbH);
                    buf.Quad(0, co0, w0, w1, co1, Uv(co0, uvPaver), Uv(w0, uvPaver), Uv(w1, uvPaver), Uv(co1, uvPaver), Vector3.up);
                    // 外侧立面下探到地表以下，避免地形起伏处悬空
                    Vector2 oa = s.At(ta, outer), ob = s.At(tb, outer);
                    var ob0 = new Vector3(oa.x, Mathf.Min(GroundY(oa.x, oa.y), ya) - 0.15f, oa.y);
                    var ob1 = new Vector3(ob.x, Mathf.Min(GroundY(ob.x, ob.y), yb) - 0.15f, ob.y);
                    buf.Quad(1, w0, ob0, ob1, w1, new Vector2(0f, ta), new Vector2(0.4f, ta), new Vector2(0.4f, tb), new Vector2(0f, tb), lateralOut);
                }
                Vector3 along = new Vector3(s.dir.x, 0f, s.dir.y);
                SidewalkCap(buf, s, run.x, inner, outer, -along);
                SidewalkCap(buf, s, run.y, inner, outer, along);
                SidewalkColliders(colliderParent, s, run, mid);
            }
        }
        return buf.Build(s.road.id + "_Sidewalk");
    }

    static void SidewalkCap(MeshBuf buf, Street s, float t, float inner, float outer, Vector3 facing)
    {
        float y = SurfaceY(s, t, inner);
        Vector2 a = s.At(t, inner), b = s.At(t, outer);
        var a0 = new Vector3(a.x, y - 0.02f, a.y); var a1 = new Vector3(a.x, y + CurbH, a.y);
        var b0 = new Vector3(b.x, y - 0.15f, b.y); var b1 = new Vector3(b.x, y + CurbH, b.y);
        float w = Mathf.Abs(outer - inner);
        buf.Quad(1, a0, b0, b1, a1, Vector2.zero, new Vector2(w, 0f), new Vector2(w, CurbH), new Vector2(0f, CurbH), facing);
    }

    static void SidewalkColliders(Transform parent, Street s, Vector2 run, float midLateral)
    {
        float inner = Mathf.Sign(midLateral) * s.half;
        int n = Mathf.Max(1, Mathf.CeilToInt((run.y - run.x) / 4f));
        for (int i = 0; i < n; i++)
        {
            float ta = Mathf.Lerp(run.x, run.y, (float)i / n), tb = Mathf.Lerp(run.x, run.y, (i + 1f) / n);
            Vector2 qa = s.At(ta, midLateral), qb = s.At(tb, midLateral);
            var pa = new Vector3(qa.x, SurfaceY(s, ta, inner) + CurbH, qa.y);
            var pb = new Vector3(qb.x, SurfaceY(s, tb, inner) + CurbH, qb.y);
            var go = new GameObject("SidewalkCollider");
            go.transform.SetParent(parent, false);
            go.transform.position = (pa + pb) * 0.5f;
            go.transform.rotation = Quaternion.LookRotation(pb - pa, Vector3.up);
            var box = go.AddComponent<BoxCollider>();
            box.size = new Vector3(s.walk, 0.6f, Vector3.Distance(pa, pb));
            box.center = new Vector3(0f, -0.3f, 0f);
        }
    }

    static Mesh BuildMarkings(Street s)
    {
        var buf = new MeshBuf(2);
        const int White = 0, Yellow = 1;
        var runs = FreeRuns(0f, s.len, 0.5f, t => InOtherStreet(s, s.At(t, 0f), 0f, true, true));
        float edge = s.main ? s.half - 0.5f : s.half - 0.25f;
        foreach (var run in runs)
        {
            float a = run.x, b = run.y;
            bool cutStart = a > 0.3f || s.startJunction;
            bool cutEnd = b < s.len - 0.3f || s.endJunction;
            if (b - a > 12f)
            {
                // 路口前：斑马线 + 停止线（右侧通行，停止线只画驶入路口一侧车道）
                if (cutStart)
                {
                    Zebra(buf, s, a + 0.5f, a + 3.5f, White);
                    Stripe(buf, s, White, -edge, -0.2f, a + 4.0f, a + 4.4f);
                    a += 4.8f;
                }
                if (cutEnd)
                {
                    Zebra(buf, s, b - 3.5f, b - 0.5f, White);
                    Stripe(buf, s, White, 0.2f, edge, b - 4.4f, b - 4.0f);
                    b -= 4.8f;
                }
            }
            if (b - a < 1f) continue;
            Stripe(buf, s, White, -edge - 0.075f, -edge + 0.075f, a, b);
            Stripe(buf, s, White, edge - 0.075f, edge + 0.075f, a, b);
            if (s.main)
            {
                Stripe(buf, s, Yellow, -0.17f, -0.05f, a, b);
                Stripe(buf, s, Yellow, 0.05f, 0.17f, a, b);
            }
            else
            {
                for (float d = a; d < b; d += 10f)
                    Stripe(buf, s, Yellow, -0.07f, 0.07f, d, Mathf.Min(b, d + 4f));
            }
        }
        return buf.Build(s.road.id + "_Markings");
    }

    static void Zebra(MeshBuf buf, Street s, float t0, float t1, int sub)
    {
        for (float l = -s.half + 0.5f; l + 0.45f <= s.half - 0.5f; l += 0.9f)
            Stripe(buf, s, sub, l, l + 0.45f, t0, t1);
    }

    static void Stripe(MeshBuf buf, Street s, int sub, float lat0, float lat1, float t0, float t1)
    {
        const float up = 0.012f;
        int n = Mathf.Max(1, Mathf.CeilToInt((t1 - t0) / 1f));
        for (int i = 0; i < n; i++)
        {
            float ta = Mathf.Lerp(t0, t1, (float)i / n), tb = Mathf.Lerp(t0, t1, (i + 1f) / n);
            var p0 = SurfacePoint(s, ta, lat0, up);
            var p1 = SurfacePoint(s, ta, lat1, up);
            var p2 = SurfacePoint(s, tb, lat1, up);
            var p3 = SurfacePoint(s, tb, lat0, up);
            buf.Quad(sub, p0, p1, p2, p3, Vector2.zero, Vector2.right, Vector2.one, Vector2.up, Vector3.up);
        }
    }

    static void PlaceCourtyard(Transform root, Yard yard, Material mat)
    {
        if (yard.center == null || yard.size == null) return;
        var holder = new GameObject(string.IsNullOrEmpty(yard.id) ? "Yard" : yard.id);
        holder.transform.SetParent(root, false);
        float gy = GroundY(yard.center[0], yard.center[2]);
        holder.transform.position = new Vector3(yard.center[0], gy, yard.center[2]);
        holder.transform.rotation = Quaternion.Euler(0f, yard.rotY, 0f);
        float hx = yard.size[0] * 0.5f, hz = yard.size[1] * 0.5f;
        float height = yard.height > 0.2f ? yard.height : 1.6f;
        float embed = 0.6f;
        float totalH = height + embed;
        float y = height * 0.5f - embed * 0.5f;
        float gap = yard.gateWidth > 0.5f ? yard.gateWidth : 2.5f;
        string gate = yard.gateSide ?? "";
        Side(holder.transform, -hx, -hz, hx, -hz, y, totalH, gate == "South", gap, mat);
        Side(holder.transform, -hx, hz, hx, hz, y, totalH, gate == "North", gap, mat);
        Side(holder.transform, -hx, -hz, -hx, hz, y, totalH, gate == "West", gap, mat);
        Side(holder.transform, hx, -hz, hx, hz, y, totalH, gate == "East", gap, mat);
        MarkStatic(holder);
    }

    static void Side(Transform root, float x0, float z0, float x1, float z1, float y, float height, bool gate, float gap, Material mat)
    {
        Vector3 a = new Vector3(x0, y, z0);
        Vector3 b = new Vector3(x1, y, z1);
        if (!gate)
        {
            Stretch(root, a, b, height, mat);
            return;
        }
        Vector3 mid = (a + b) * 0.5f;
        Vector3 dir = b - a;
        float len = dir.magnitude;
        if (len < gap + 1.2f)
        {
            Stretch(root, a, b, height, mat);
            return;
        }
        dir /= len;
        Stretch(root, a, mid - dir * gap * 0.5f, height, mat);
        Stretch(root, mid + dir * gap * 0.5f, b, height, mat);
    }

    static bool InsideAnyBuilding(float wx, float wz, float pad)
    {
        if (island == null || island.buildings == null) return false;
        foreach (var b in island.buildings)
        {
            if (b.pos == null || b.size == null) continue;
            float dx = wx - b.pos[0];
            float dz = wz - b.pos[2];
            float r = -b.rotY * Mathf.Deg2Rad;
            float co = Mathf.Cos(r), si = Mathf.Sin(r);
            // 世界偏移转建筑局部坐标 (逆旋转 -rotY)
            float lx = dx * co + dz * si;
            float lz = -dx * si + dz * co;
            float hx = b.size[0] * 0.5f + pad;
            float hz = b.size[2] * 0.5f + pad;
            if (Mathf.Abs(lx) <= hx && Mathf.Abs(lz) <= hz)
                return true;
        }
        return false;
    }

    // 围墙不得压在车行道或人行道内侧半幅上
    static bool OnStreet(Vector3 p)
    {
        var q = new Vector2(p.x, p.z);
        foreach (var s in streets)
            if (SegDist(s, q, s.T0, s.T1) < s.half + s.walk * 0.5f + 0.15f) return true;
        return false;
    }

    static void Stretch(Transform root, Vector3 a, Vector3 b, float height, Material mat)
    {
        Vector3 delta = b - a;
        float len = delta.magnitude;
        if (len < 0.2f) return;
        bool alongX = Mathf.Abs(delta.x) >= Mathf.Abs(delta.z);
        // 按 0.5m 采样裁剪掉所有穿入建筑内部的围墙段，防止室内出现围墙
        int steps = Mathf.Max(2, Mathf.CeilToInt(len / 0.5f));
        bool inSeg = false;
        float segStart = 0f;
        for (int i = 0; i <= steps; i++)
        {
            float t = (float)i / steps;
            bool blocked = true;
            if (i < steps)
            {
                Vector3 localPt = Vector3.Lerp(a, b, (i + 0.5f) / steps);
                Vector3 worldPt = root.TransformPoint(localPt);
                blocked = InsideAnyBuilding(worldPt.x, worldPt.z, 0.45f) || OnStreet(worldPt);
            }
            if (!blocked && !inSeg)
            {
                inSeg = true;
                segStart = t;
            }
            else if (blocked && inSeg)
            {
                inSeg = false;
                float segEnd = t;
                Vector3 p0 = Vector3.Lerp(a, b, segStart);
                Vector3 p1 = Vector3.Lerp(a, b, segEnd);
                float segLen = Vector3.Distance(p0, p1);
                if (segLen >= 0.35f)
                {
                    Vector3 midLocal = (p0 + p1) * 0.5f;
                    Vector3 midWorld = root.TransformPoint(midLocal);
                    float localGroundY = GroundY(midWorld.x, midWorld.z) - root.position.y;
                    midLocal.y = localGroundY + (height - 0.6f) * 0.5f - 0.3f;
                    Vector3 size = alongX ? new Vector3(segLen, height, 0.25f) : new Vector3(0.25f, height, segLen);
                    var go = Box(root, "YardWall", midLocal, size, mat, true);
                    MarkStatic(go.gameObject);
                }
            }
        }
    }

    static void PlaceStreetCover(Transform root, float groundY)
    {
        int n = 0;
        foreach (var s in streets)
        {
            var road = s.road;
            if (road.type != "main_asphalt" && road.type != "secondary_asphalt") continue;
            float len = s.len;
            if (len < 30f) continue;
            Vector3 a = new Vector3(s.a.x, groundY, s.a.y);
            Vector3 dir = new Vector3(s.dir.x, 0f, s.dir.y);
            Vector3 side = new Vector3(s.right.x, 0f, s.right.y);
            float step = 36f;
            for (float d = 20f; d < len - 16f; d += step)
            {
                // 废弃车辆/路障停靠在路缘石内侧车道
                float flip = ((int)(d / step) % 2 == 0) ? 1f : -1f;
                Vector3 p = a + dir * d + side * flip * (s.half - 1.25f);
                p.y = SurfaceY(s, d, flip * (s.half - 1.25f));
                if (p.y < 0.3f || NearJunction(p) || InOtherStreet(s, new Vector2(p.x, p.z), 2f, false, true)) continue;
                int kind = n % 3;
                float yaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                if (kind == 0)
                    CoverBox(root, "Wreck", p, yaw, new Vector3(4.2f, 1.5f, 1.8f), carMat);
                else if (kind == 1)
                    CoverBox(root, "Barrier", p, yaw + 90f, new Vector3(2.5f, 1.1f, 0.8f), barrierMat);
                else
                    CoverBox(root, "CrateStack", p, yaw, new Vector3(1.4f, 1.5f, 1.4f), crateMat);
                n++;
            }
        }
    }

    static void CoverBox(Transform root, string name, Vector3 feet, float yaw, Vector3 size, Material mat)
    {
        var box = Box(root, name, feet + new Vector3(0f, size.y * 0.5f, 0f), size, mat, true);
        box.rotation = Quaternion.Euler(0f, yaw, 0f);
        MarkStatic(box.gameObject);
    }

    static bool NearJunction(Vector3 p)
    {
        Vector3[] joints = {
            new Vector3(0f, 0f, -45f), new Vector3(0f, 0f, 25f),
            new Vector3(-75f, 0f, -45f), new Vector3(75f, 0f, -45f),
            new Vector3(-75f, 0f, 25f), new Vector3(75f, 0f, 25f),
            new Vector3(-130f, 0f, -8f), new Vector3(0f, 0f, 55f)
        };
        foreach (var j in joints)
            if (Flat(p, j) < 14f) return true;
        return false;
    }

    static bool Blocked(Vector3 p, float pad)
    {
        if (island.buildings == null) return false;
        foreach (var b in island.buildings)
        {
            if (b.pos == null) continue;
            float reach = 6f;
            if (b.size != null) reach = Mathf.Max(b.size[0], b.size[2]) * 0.5f + pad;
            if (Flat(p, new Vector3(b.pos[0], 0f, b.pos[2])) < reach) return true;
        }
        return false;
    }

    static float Flat(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x, dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    static float Hash01(int i, int salt)
    {
        uint n = (uint)(i * 374761393 + salt * 668265263);
        n = (n ^ (n >> 13)) * 1274126177u;
        return (n & 0xffff) / 65535f;
    }

    static void ScatterNature(Transform root, float groundY, float hillY)
    {
        ScatterWild(root);
        if (activeTerrain) PaintGrass(activeTerrain);
        int trees = 0, bushes = 0, rocks = 0, tufts = 0;
        for (int i = 0; i < 780; i++)
        {
            float u = Hash01(i, 1);
            float v = Hash01(i, 2);
            int band = i % 4;
            float x, z, y = groundY;
            if (band == 0)
            {
                x = Mathf.Lerp(-255f, 255f, u);
                z = v < 0.5f ? Mathf.Lerp(168f, 210f, Hash01(i, 4)) : Mathf.Lerp(-210f, -150f, Hash01(i, 5));
            }
            else if (band == 1)
            {
                z = Mathf.Lerp(-200f, 200f, v);
                x = u < 0.5f ? Mathf.Lerp(200f, 255f, Hash01(i, 4)) : Mathf.Lerp(-255f, -190f, Hash01(i, 5));
            }
            else if (band == 2)
            {
                x = Mathf.Lerp(-48f, 36f, u);
                z = Mathf.Lerp(76f, 122f, v);
                y = hillY;
            }
            else
            {
                x = Mathf.Lerp(-150f, 150f, u);
                z = Mathf.Lerp(-110f, 50f, v);
            }
            if (TownZoneAt(x, z) <= WildZoneMax) continue;
            y = GroundY(x, z);
            if (y < 0.6f) continue; // 不在海里或水线沙滩生成树木灌木
            var p = new Vector3(x, y, z);
            if (Mathf.Abs(x) > 268f || Mathf.Abs(z) > 218f) continue;
            if (Blocked(p, band == 3 ? 2.2f : 3.5f)) continue;
            if (band != 2 && NearRoad(p, 3.2f)) continue;
            float roll = Hash01(i, 7);
            if (TownZoneAt(x, z) > 0.3f && !(roll < 0.30f && Hash01(i, 12) < 0.35f)) continue;
            if (band == 2 && z > 100f && x < -4f && x > -34f) continue;
            bool shore = IsShore(p);
            if (roll < 0.36f && trees < 110)
            {
                PlaceTree(root, p, Mathf.Lerp(shore ? 5f : 6f, shore ? 8f : 11f, Hash01(i, 8)), shore);
                trees++;
            }
            else if (roll < 0.58f && bushes < 80)
            {
                PlaceBush(root, p, Mathf.Lerp(1.1f, 2.2f, Hash01(i, 9)));
                bushes++;
            }
            else if (roll < 0.78f && tufts < 100)
            {
                PlaceGrass(root, p, Mathf.Lerp(0.45f, 1.05f, Hash01(i, 11)));
                tufts++;
            }
        }
        if (island.courtyardWalls != null)
        {
            foreach (var yard in island.courtyardWalls)
            {
                if (yard.center == null || yard.size == null || bushes >= 64) continue;
                float cx = yard.center[0], cz = yard.center[2];
                float hx = yard.size[0] * 0.5f + 2.2f, hz = yard.size[1] * 0.5f + 2.2f;
                Vector3[] corners = {
                    new Vector3(cx - hx, groundY, cz - hz), new Vector3(cx + hx, groundY, cz - hz),
                    new Vector3(cx - hx, groundY, cz + hz), new Vector3(cx + hx, groundY, cz + hz)
                };
                foreach (var c in corners)
                {
                    float cy = GroundY(c.x, c.z);
                    if (cy < 0.6f || Blocked(c, 1.2f) || bushes >= 64 || TownZoneAt(c.x, c.z) > 0.3f) continue;
                    PlaceBush(root, new Vector3(c.x, cy, c.z), 1.4f);
                    bushes++;
                }
            }
        }
    }

    const float WildZoneMax = 0.12f;

    static bool NearAnyStreet(Vector2 q, float extra)
    {
        foreach (var s in streets)
            if (SegDist(s, q, s.T0, s.T1) < s.half + s.walk + extra) return true;
        return false;
    }

    // 野区：抖动网格铺满全岛城外区域，Perlin 噪声分出密林与林间空地，海岸带以椰树为主
    static void ScatterWild(Transform root)
    {
        const float step = 7.5f;
        int trees = 0, bushes = 0, rocks = 0, tufts = 0, i = 0;
        for (float gz = -218f; gz <= 218f; gz += step)
            for (float gx = -268f; gx <= 268f; gx += step)
            {
                i++;
                float x = gx + (Hash01(i, 21) - 0.5f) * step * 0.9f;
                float z = gz + (Hash01(i, 22) - 0.5f) * step * 0.9f;
                if (TownZoneAt(x, z) > WildZoneMax) continue;
                float y = GroundY(x, z);
                if (y < 0.6f) continue;
                var p = new Vector3(x, y, z);
                if (Blocked(p, 3.5f) || NearAnyStreet(new Vector2(x, z), 2.5f)) continue;
                float roll = Hash01(i, 23);
                if (y < 1.3f)
                {
                    if (roll < 0.10f) { PlaceTree(root, p, Mathf.Lerp(6f, 9f, Hash01(i, 24)), true); trees++; }
                    continue;
                }
                float steep = activeTerrain ? activeTerrain.terrainData.GetSteepness((x + TerrainSize * 0.5f) / TerrainSize, (z + TerrainSize * 0.5f) / TerrainSize) : 0f;
                if (steep > 30f)
                {
                    // 陡坡：不再放岩石，改为稀疏松林与灌木，保证山体可攀爬
                    if (roll < 0.55f && steep < 46f) { PlaceTree(root, p, Mathf.Lerp(7f, 11f, Hash01(i, 24)), false); trees++; }
                    else if (roll < 0.75f && steep < 40f) { PlaceBush(root, p, Mathf.Lerp(1.0f, 2.0f, Hash01(i, 26))); bushes++; }
                    continue;
                }
                float forest = Mathf.PerlinNoise(x * 0.021f + 31.7f, z * 0.021f + 77.3f);
                float dens = Mathf.Lerp(0.4f, 1f, SmoothStep01(0.28f, 0.6f, forest));
                float tTree = dens * 0.78f, tBush = tTree + 0.14f, tTuft = tBush + 0.08f;
                if (roll < tTree)
                {
                    PlaceTree(root, p, Mathf.Lerp(7f, 13f, Hash01(i, 24)), IsShore(p) && Hash01(i, 25) < 0.6f);
                    trees++;
                    // 密林区在同一格内再补一棵错位小树
                    if (dens > 0.75f && Hash01(i, 31) < 0.45f)
                    {
                        float ox = x + (Hash01(i, 32) - 0.5f) * step * 0.7f, oz = z + (Hash01(i, 33) - 0.5f) * step * 0.7f;
                        float oy = GroundY(ox, oz);
                        var q = new Vector3(ox, oy, oz);
                        if (oy >= 1.3f && TownZoneAt(ox, oz) <= WildZoneMax && !Blocked(q, 2.8f) && !NearAnyStreet(new Vector2(ox, oz), 2.5f))
                        {
                            PlaceTree(root, q, Mathf.Lerp(5.5f, 9f, Hash01(i, 34)), false);
                            trees++;
                        }
                    }
                }
                else if (roll < tBush)
                {
                    PlaceBush(root, p, Mathf.Lerp(1.0f, 2.4f, Hash01(i, 26)));
                    bushes++;
                }
                else if (roll < tTuft)
                {
                    PlaceGrass(root, p, Mathf.Lerp(0.6f, 1.2f, Hash01(i, 28)));
                    tufts++;
                }
            }
        Debug.Log($"野区植被：树 {trees}，灌木 {bushes}，岩石 {rocks}，草丛 {tufts}");
    }

    // 野区地表草：Terrain Detail 草片，只长在草地贴图上，避开所有道路与人行道
    static void PaintGrass(Terrain terrain)
    {
        var td = terrain.terrainData;
        string path = FoliageTexDir + "T_Grass_Clump.png";
        ConfigureFoliageTexture(path, false, true);
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (!tex) return;
        var proto = new DetailPrototype
        {
            prototypeTexture = tex,
            usePrototypeMesh = false,
            renderMode = DetailRenderMode.Grass,
            useInstancing = false,
            minWidth = 0.7f, maxWidth = 1.3f,
            minHeight = 0.35f, maxHeight = 0.8f,
            noiseSpread = 0.35f,
            healthyColor = new Color(0.66f, 0.80f, 0.44f),
            dryColor = new Color(0.80f, 0.74f, 0.46f)
        };
        td.detailPrototypes = new[] { proto };
        const int n = 1024;
        td.SetDetailResolution(n, 32);
        td.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
        td.wavingGrassAmount = 0.25f;
        td.wavingGrassSpeed = 0.35f;
        td.wavingGrassStrength = 0.3f;
        td.wavingGrassTint = new Color(0.82f, 0.86f, 0.72f);

        int ar = td.alphamapResolution;
        var alpha = td.GetAlphamaps(0, 0, ar, ar);
        var layer = new int[n, n];
        float cell = TerrainSize / n, origin = -TerrainSize * 0.5f;
        for (int iz = 0; iz < n; iz++)
            for (int ix = 0; ix < n; ix++)
            {
                float g = alpha[iz * ar / n, ix * ar / n, 1];
                if (g < 0.55f) continue;
                float x = origin + (ix + 0.5f) * cell, z = origin + (iz + 0.5f) * cell;
                float patch = Mathf.PerlinNoise(x * 0.06f + 5.1f, z * 0.06f + 9.3f);
                layer[iz, ix] = Mathf.RoundToInt(3f * SmoothStep01(0.55f, 0.9f, g) * Mathf.Lerp(0.35f, 1f, patch));
            }
        foreach (var s in streets)
        {
            float reach = s.half + s.walk + 0.8f;
            Vector2 a = s.a + s.dir * s.T0, b = s.a + s.dir * s.T1;
            int ix0 = Mathf.Max(0, (int)((Mathf.Min(a.x, b.x) - reach - origin) / cell));
            int ix1 = Mathf.Min(n - 1, (int)((Mathf.Max(a.x, b.x) + reach - origin) / cell));
            int iz0 = Mathf.Max(0, (int)((Mathf.Min(a.y, b.y) - reach - origin) / cell));
            int iz1 = Mathf.Min(n - 1, (int)((Mathf.Max(a.y, b.y) + reach - origin) / cell));
            for (int iz = iz0; iz <= iz1; iz++)
                for (int ix = ix0; ix <= ix1; ix++)
                {
                    if (layer[iz, ix] == 0) continue;
                    var q = new Vector2(origin + (ix + 0.5f) * cell, origin + (iz + 0.5f) * cell);
                    if (SegDist(s, q, s.T0, s.T1) < reach) layer[iz, ix] = 0;
                }
        }
        td.SetDetailLayer(0, 0, 0, layer);
        terrain.detailObjectDistance = 70f;
        terrain.detailObjectDensity = 1f;
        terrain.drawTreesAndFoliage = true;
        EditorUtility.SetDirty(td);
        EditorUtility.SetDirty(terrain);
    }

    // 城镇基准面 townBaseY=1.5m，海岸只取水线附近或岛屿外圈
    static bool IsShore(Vector3 p)
    {
        return p.y < 1.2f || Mathf.Abs(p.x) > 205f || Mathf.Abs(p.z) > 160f;
    }

    static bool NearRoad(Vector3 p, float extra)
    {
        if (streets.Count > 0)
        {
            var q = new Vector2(p.x, p.z);
            foreach (var s in streets)
                if (s.road.type != "hill_ramp" && SegDist(s, q, s.T0, s.T1) < s.half + s.walk + extra) return true;
            return false;
        }
        if (island.roads == null) return false;
        foreach (var road in island.roads)
        {
            if (road.start == null || road.end == null || road.type == "hill_ramp") continue;
            Vector2 a = new Vector2(road.start[0], road.start[1]);
            Vector2 b = new Vector2(road.end[0], road.end[1]);
            Vector2 q = new Vector2(p.x, p.z);
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(0.01f, ab.sqrMagnitude));
            if (Vector2.Distance(q, a + ab * t) < road.width * 0.5f + extra) return true;
        }
        return false;
    }

    static void PlaceProp(Transform root, Prop prop)
    {
        if (prop.pos == null || prop.size == null) return;
        float gy = GroundY(prop.pos[0], prop.pos[2]);
        if (prop.type == "Tree")
        {
            var treePos = new Vector3(prop.pos[0], gy, prop.pos[2]);
            PlaceTree(root, treePos, Mathf.Clamp(prop.size[1], 5f, 11f), IsShore(treePos));
            return;
        }
        var mat = prop.type == "Sandbag" ? bagMat : crateMat;
        var box = Box(root, prop.type, new Vector3(prop.pos[0], gy + prop.size[1] * 0.5f, prop.pos[2]), new Vector3(prop.size[0], prop.size[1], prop.size[2]), mat, true);
        box.rotation = Quaternion.Euler(0f, prop.rotY, 0f);
        MarkStatic(box.gameObject);
    }

    static void PlaceTree(Transform root, Vector3 position, float height, bool shore = false)
    {
        var names = shore ? CoastTrees : InlandTrees;
        var file = names[Mathf.Abs((int)(position.x * 10f + position.z)) % names.Length];
        if (SpawnNature(root, FoliageFolder, file, position, height, null, true) != null)
            return;
        var go = new GameObject("Tree");
        go.transform.SetParent(root, false);
        go.transform.position = position;
        float trunkH = height * 0.42f;
        var stem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stem.name = "Trunk";
        stem.transform.SetParent(go.transform, false);
        stem.transform.localPosition = new Vector3(0f, trunkH * 0.5f, 0f);
        stem.transform.localScale = new Vector3(0.6f, trunkH * 0.5f, 0.6f);
        stem.GetComponent<Renderer>().sharedMaterial = trunkMat;
        Object.DestroyImmediate(stem.GetComponent<Collider>());
        var hit = new GameObject("TrunkHit");
        hit.transform.SetParent(go.transform, false);
        hit.transform.localPosition = new Vector3(0f, trunkH * 0.5f, 0f);
        var cap = hit.AddComponent<CapsuleCollider>();
        cap.radius = 0.3f;
        cap.height = trunkH;
        cap.direction = 1;
        var box = hit.AddComponent<BoxCollider>();
        box.size = new Vector3(0.6f, trunkH, 0.6f);
        float crown = height - trunkH;
        Vector3[] puffs = {
            new Vector3(0f, trunkH + crown * 0.45f, 0f),
            new Vector3(crown * 0.22f, trunkH + crown * 0.62f, 0.1f),
            new Vector3(-crown * 0.18f, trunkH + crown * 0.7f, -0.12f)
        };
        float[] scales = { crown * 0.72f, crown * 0.5f, crown * 0.42f };
        for (int i = 0; i < puffs.Length; i++)
        {
            var leaf = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            leaf.name = "Crown";
            leaf.transform.SetParent(go.transform, false);
            leaf.transform.localPosition = puffs[i];
            leaf.transform.localScale = Vector3.one * scales[i];
            leaf.GetComponent<Renderer>().sharedMaterial = leafMat;
            Object.DestroyImmediate(leaf.GetComponent<Collider>());
        }
        MarkStatic(go);
    }

    static void PlaceBush(Transform root, Vector3 position, float height)
    {
        var file = BushModels[Mathf.Abs((int)(position.x * 3f + position.z * 7f)) % BushModels.Length];
        if (SpawnNature(root, FoliageFolder, file, position, height, null, false) != null)
            return;
        var go = new GameObject("Bush");
        go.transform.SetParent(root, false);
        go.transform.position = position;
        Vector3[] puffs = { new Vector3(0f, height * 0.45f, 0f), new Vector3(height * 0.35f, height * 0.38f, 0.1f), new Vector3(-0.28f, height * 0.5f, -0.12f) };
        for (int i = 0; i < puffs.Length; i++)
        {
            var clump = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            clump.name = "Clump";
            clump.transform.SetParent(go.transform, false);
            clump.transform.localPosition = puffs[i];
            clump.transform.localScale = Vector3.one * (height * (0.7f - i * 0.12f));
            clump.GetComponent<Renderer>().sharedMaterial = bushMat;
            Object.DestroyImmediate(clump.GetComponent<Collider>());
        }
        MarkStatic(go);
    }

    static void PlaceGrass(Transform root, Vector3 position, float height)
    {
        var file = GrassModels[Mathf.Abs((int)(position.x * 5f - position.z)) % GrassModels.Length];
        var tuft = SpawnNature(root, FoliageFolder, file, position, height, null, false);
        if (tuft)
            foreach (var r in tuft.GetComponentsInChildren<Renderer>())
                r.shadowCastingMode = ShadowCastingMode.Off;
    }

    // ---------- 写实岩石：程序生成的劈裂巨石网格 + 三平面照片岩石材质 ----------
    const int RockVariants = 8;
    static Mesh[] rockMeshes;
    static Material rockRealMat;

    static void PrepareRocks()
    {
        const string rockTex = "Assets/Textures/Environment/Rock/Rock_Albedo.jpg";
        var sh = Shader.Find("Bf/Rock") ?? shader;
        var matPath = MatDir + "/rock_real.mat";
        rockRealMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (!rockRealMat)
        {
            rockRealMat = new Material(sh);
            AssetDatabase.CreateAsset(rockRealMat, matPath);
        }
        rockRealMat.shader = sh;
        rockRealMat.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(rockTex));
        rockRealMat.SetColor("_Color", new Color(0.86f, 0.84f, 0.80f));
        if (rockRealMat.HasProperty("_Meters")) rockRealMat.SetFloat("_Meters", 3.2f);
        if (rockRealMat.HasProperty("_Glossiness")) rockRealMat.SetFloat("_Glossiness", 0.06f);
        rockRealMat.enableInstancing = true;
        EditorUtility.SetDirty(rockRealMat);

        var dir = MatDir + "/Rocks";
        Directory.CreateDirectory(Abs(dir));
        rockMeshes = new Mesh[RockVariants];
        for (int i = 0; i < RockVariants; i++)
        {
            var path = dir + "/RockMesh_" + i + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            bool isNew = !mesh;
            if (isNew) mesh = new Mesh();
            BuildRockMesh(mesh, 7919 + i * 131);
            mesh.name = "RockMesh_" + i;
            if (isNew) AssetDatabase.CreateAsset(mesh, path);
            else EditorUtility.SetDirty(mesh);
            rockMeshes[i] = mesh;
        }
    }

    static float Noise3(Vector3 p)
    {
        return (Mathf.PerlinNoise(p.x, p.y) + Mathf.PerlinNoise(p.y + 31.4f, p.z) + Mathf.PerlinNoise(p.z + 71.9f, p.x)) / 3f;
    }

    // 细分二十面体 → 多频噪声起伏 → 若干平面劈裂出岩石断面 → 底部埋平；归一化为底面 y=0、高 1
    static void BuildRockMesh(Mesh mesh, int seed)
    {
        var rng = new System.Random(seed);
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

        float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
        var verts = new List<Vector3>
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1)
        };
        for (int i = 0; i < verts.Count; i++) verts[i] = verts[i].normalized;
        var tris = new List<int>
        {
            0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
            3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1
        };
        for (int level = 0; level < 3; level++)
        {
            var cache = new Dictionary<long, int>();
            int Mid(int a, int b)
            {
                long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                if (cache.TryGetValue(key, out int idx)) return idx;
                verts.Add(((verts[a] + verts[b]) * 0.5f).normalized);
                cache[key] = verts.Count - 1;
                return verts.Count - 1;
            }
            var next = new List<int>(tris.Count * 4);
            for (int i = 0; i < tris.Count; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                next.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }
            tris = next;
        }

        Vector3 stretch = new Vector3(R(0.95f, 1.45f), R(0.6f, 0.95f), R(0.8f, 1.2f));
        Vector3 o1 = new Vector3(R(0f, 50f), R(0f, 50f), R(0f, 50f)), o2 = new Vector3(R(0f, 50f), R(0f, 50f), R(0f, 50f));
        var pts = new Vector3[verts.Count];
        for (int i = 0; i < verts.Count; i++)
        {
            Vector3 v = verts[i];
            float d = 1f + (Noise3(v * 1.4f + o1) - 0.5f) * 0.5f + (Noise3(v * 4.2f + o2) - 0.5f) * 0.16f;
            pts[i] = Vector3.Scale(v * d, stretch);
        }
        int cuts = rng.Next(5, 9);
        for (int k = 0; k < cuts; k++)
        {
            Vector3 n = new Vector3(R(-1f, 1f), R(-0.35f, 1f), R(-1f, 1f)).normalized;
            float max = float.MinValue;
            foreach (var p in pts) max = Mathf.Max(max, Vector3.Dot(p, n));
            float plane = max * R(0.72f, 0.9f);
            for (int i = 0; i < pts.Length; i++)
            {
                float over = Vector3.Dot(pts[i], n) - plane;
                if (over > 0f) pts[i] -= n * over;
            }
        }
        float minY = float.MaxValue, maxY = float.MinValue;
        foreach (var p in pts) { minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y); }
        float floor = minY + (maxY - minY) * 0.22f;
        float height = maxY - floor;
        for (int i = 0; i < pts.Length; i++)
        {
            var p = pts[i];
            p.y = Mathf.Max(p.y, floor) - floor;
            pts[i] = p / height;
        }

        mesh.Clear();
        mesh.SetVertices(pts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
    }

    static void PlaceRock(Transform root, Vector3 position, float size)
    {
        int seed = Mathf.Abs((int)(position.x * 4f + position.z * 9f));
        if (rockMeshes != null && rockMeshes.Length > 0 && rockRealMat)
        {
            var rock = new GameObject("rock_" + seed % RockVariants);
            rock.transform.SetParent(root, false);
            float h0 = Hash01(seed, 41), h1 = Hash01(seed, 42), h2 = Hash01(seed, 43);
            rock.transform.position = position - Vector3.up * size * 0.12f;
            rock.transform.rotation = Quaternion.Euler((h1 - 0.5f) * 14f, h0 * 360f, (h2 - 0.5f) * 14f);
            // 网格水平宽约为高的 2~3 倍，这里收窄使其与原模型占地相当
            float w = size * Mathf.Lerp(0.5f, 0.75f, h1);
            rock.transform.localScale = new Vector3(w, size, w * Mathf.Lerp(0.8f, 1.15f, h2));
            rock.AddComponent<MeshFilter>().sharedMesh = rockMeshes[seed % rockMeshes.Length];
            var mr = rock.AddComponent<MeshRenderer>();
            mr.sharedMaterial = rockRealMat;
            mr.shadowCastingMode = ShadowCastingMode.On;
            AddRockCollider(rock);
            MarkStatic(rock);
            return;
        }
        var go = Box(root, "Rock", position + new Vector3(0f, size * 0.35f, 0f), new Vector3(size * 1.4f, size * 0.7f, size), rockMat, true);
        go.rotation = Quaternion.Euler(0f, Hash01((int)(position.x * 10f), 3) * 180f, 0f);
        MarkStatic(go.gameObject);
    }

    // 岩石用略内缩的包围 BoxCollider（禁用 MeshCollider），玩家可以站上去、不会穿模
    static void AddRockCollider(GameObject rock)
    {
        Matrix4x4 toLocal = rock.transform.worldToLocalMatrix;
        bool has = false;
        Bounds b = default;
        foreach (var mf in rock.GetComponentsInChildren<MeshFilter>())
        {
            if (!mf.sharedMesh) continue;
            Bounds mb = mf.sharedMesh.bounds;
            Matrix4x4 m = toLocal * mf.transform.localToWorldMatrix;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = m.MultiplyPoint3x4(corner);
                if (!has) { b = new Bounds(p, Vector3.zero); has = true; }
                else b.Encapsulate(p);
            }
        }
        if (!has) return;
        var box = rock.AddComponent<BoxCollider>();
        box.center = new Vector3(b.center.x, b.min.y + b.size.y * 0.45f, b.center.z);
        box.size = new Vector3(b.size.x * 0.78f, b.size.y * 0.9f, b.size.z * 0.78f);
    }

    static GameObject SpawnNature(Transform root, string folder, string file, Vector3 position, float targetHeight, Material mat, bool trunkCollider)
    {
        var src = AssetDatabase.LoadAssetAtPath<GameObject>(NatureModelRoot + folder + "/" + file);
        if (!src) return null;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(src, root);
        if (!go) return null;
        go.name = Path.GetFileNameWithoutExtension(file);
        go.transform.position = position;
        go.transform.rotation = Quaternion.Euler(0f, Hash01((int)(position.x * 13f + position.z * 7f), 12) * 360f, 0f);
        float meshH = 0.01f;
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
        {
            if (mf.sharedMesh == null) continue;
            meshH = Mathf.Max(meshH, mf.sharedMesh.bounds.size.y);
        }
        go.transform.localScale = Vector3.one * (targetHeight / meshH);
        foreach (var col in go.GetComponentsInChildren<Collider>())
            Object.DestroyImmediate(col);
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            if (mat) r.sharedMaterial = mat;
            else BindFoliageSlots(r);
            r.shadowCastingMode = ShadowCastingMode.On;
        }
        if (trunkCollider)
        {
            var hit = new GameObject("TrunkHit");
            hit.transform.SetParent(go.transform, false);
            var cap = hit.AddComponent<CapsuleCollider>();
            cap.direction = 1;
            cap.center = new Vector3(0f, meshH * 0.22f, 0f);
            cap.height = meshH * 0.45f;
            cap.radius = meshH * 0.045f;
        }
        MarkStatic(go);
        return go;
    }

    static void BindPhoto(Material mat, string albedoPath, string normalPath, Vector2 scale)
    {
        if (!mat) return;
        var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
        var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
        if (albedo && mat.HasProperty("_MainTex"))
        {
            mat.SetTexture("_MainTex", albedo);
            mat.SetTextureScale("_MainTex", scale);
        }
        if (normal && mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", normal);
            mat.SetTextureScale("_BumpMap", scale);
            mat.EnableKeyword("_NORMALMAP");
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 0.55f);
        }
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.06f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
    }

    static Material NatureMat(string name, Color tint)
    {
        Directory.CreateDirectory(Abs("Assets/Art/Nature"));
        var lit = Shader.Find("Bf/NatureVertex");
        string path = "Assets/Art/Nature/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            mat = new Material(lit ? lit : shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (lit)
            mat.shader = lit;
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", tint);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.05f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    // 低模插片植被：FBX 材质槽名 -> 照片贴图材质（树皮 Standard + 法线，叶片 Bf/Foliage 镂空双面）
    static void PrepareFoliage()
    {
        foreach (var name in new[] { "T_Leaf_Broad", "T_Leaf_Tropical", "T_Leaf_Pine", "T_Leaf_Palm", "T_Grass_Blades" })
            ConfigureFoliageTexture(FoliageTexDir + name + ".png", false, true);
        ConfigureFoliageTexture(FoliageTexDir + "T_Bark_Albedo.png", false, false);
        ConfigureFoliageTexture(FoliageTexDir + "T_Bark_Normal.png", true, false);

        foliageMats.Clear();
        foliageMats["Bark"] = BarkMat("Foliage_Bark", Color.white);
        foliageMats["PalmBark"] = BarkMat("Foliage_PalmBark", new Color(0.82f, 0.78f, 0.72f));
        foliageMats["Leaf_Broad"] = LeafMat("Foliage_Leaf_Broad", "T_Leaf_Broad", new Color(0.86f, 0.92f, 0.80f), 0.10f);
        foliageMats["Leaf_Tropical"] = LeafMat("Foliage_Leaf_Tropical", "T_Leaf_Tropical", new Color(0.92f, 0.95f, 0.85f), 0.10f);
        foliageMats["Leaf_Pine"] = LeafMat("Foliage_Leaf_Pine", "T_Leaf_Pine", new Color(0.95f, 1f, 0.95f), 0.06f);
        foliageMats["Leaf_Palm"] = LeafMat("Foliage_Leaf_Palm", "T_Leaf_Palm", Color.white, 0.12f);
        foliageMats["Grass"] = LeafMat("Foliage_Grass", "T_Grass_Blades", new Color(0.80f, 0.86f, 0.70f), 0.08f);
    }

    static void BindFoliageSlots(Renderer r)
    {
        var slots = r.sharedMaterials;
        bool changed = false;
        for (int i = 0; i < slots.Length; i++)
        {
            if (!slots[i]) continue;
            string slot = slots[i].name;
            Material best = null;
            int bestLen = 0;
            foreach (var kv in foliageMats)
                if (slot.Contains(kv.Key) && kv.Key.Length > bestLen) { best = kv.Value; bestLen = kv.Key.Length; }
            if (best) { slots[i] = best; changed = true; }
        }
        if (changed) r.sharedMaterials = slots;
    }

    static void ConfigureFoliageTexture(string path, bool normal, bool cutout)
    {
        var imp = AssetImporter.GetAtPath(path) as TextureImporter;
        if (!imp) return;
        bool dirty = false;
        var wantType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        if (imp.textureType != wantType) { imp.textureType = wantType; dirty = true; }
        if (imp.maxTextureSize != 1024) { imp.maxTextureSize = 1024; dirty = true; }
        if (cutout)
        {
            if (!imp.alphaIsTransparency) { imp.alphaIsTransparency = true; dirty = true; }
            if (!imp.mipMapsPreserveCoverage) { imp.mipMapsPreserveCoverage = true; imp.alphaTestReferenceValue = 0.45f; dirty = true; }
            if (imp.wrapMode != TextureWrapMode.Clamp) { imp.wrapMode = TextureWrapMode.Clamp; dirty = true; }
        }
        var android = imp.GetPlatformTextureSettings("Android");
        if (!android.overridden || android.maxTextureSize != 512)
        {
            android.overridden = true;
            android.maxTextureSize = 512;
            android.format = TextureImporterFormat.ASTC_6x6;
            imp.SetPlatformTextureSettings(android);
            dirty = true;
        }
        if (dirty) imp.SaveAndReimport();
    }

    static Material LoadOrCreateMat(string name, Shader sh)
    {
        Directory.CreateDirectory(Abs("Assets/Art/Nature"));
        string path = "Assets/Art/Nature/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            mat = new Material(sh);
            AssetDatabase.CreateAsset(mat, path);
        }
        else if (mat.shader != sh)
            mat.shader = sh;
        return mat;
    }

    static Material BarkMat(string name, Color tint)
    {
        var mat = LoadOrCreateMat(name, shader);
        mat.SetColor("_Color", tint);
        mat.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(FoliageTexDir + "T_Bark_Albedo.png"));
        var nor = AssetDatabase.LoadAssetAtPath<Texture2D>(FoliageTexDir + "T_Bark_Normal.png");
        if (nor && mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", nor);
            mat.EnableKeyword("_NORMALMAP");
            if (mat.HasProperty("_BumpScale")) mat.SetFloat("_BumpScale", 0.8f);
        }
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.05f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Material LeafMat(string name, string tex, Color tint, float wind)
    {
        var sh = Shader.Find("Bf/Foliage");
        if (!sh) return null;
        var mat = LoadOrCreateMat(name, sh);
        mat.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(FoliageTexDir + tex + ".png"));
        mat.SetColor("_Color", tint);
        mat.SetFloat("_Cutoff", 0.45f);
        mat.SetFloat("_Glossiness", 0.06f);
        mat.SetFloat("_WindStrength", wind);
        mat.renderQueue = (int)RenderQueue.AlphaTest;
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void PlacePlayer()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Player.prefab");
        GameObject player;
        if (prefab) player = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        else player = new GameObject("Player");
        player.name = "Player";
        player.transform.SetParent(null, false);
        var spawn = island.meta.playerSpawn;
        float spawnY = GroundY(spawn.x, spawn.z) + 0.05f;
        player.transform.position = new Vector3(spawn.x, spawnY, spawn.z);
        player.transform.rotation = Quaternion.Euler(0f, spawn.rotY, 0f);
        if (!player.GetComponent<PlayerInput>()) player.AddComponent<PlayerInput>();
        if (!player.GetComponent<TownPlayDriver>()) player.AddComponent<TownPlayDriver>();
        player.isStatic = false;
    }

    static Transform Box(Transform parent, string name, Vector3 center, Vector3 size, Material mat, bool solid)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = center;
        go.transform.localScale = new Vector3(Mathf.Max(0.05f, size.x), Mathf.Max(0.05f, size.y), Mathf.Max(0.05f, size.z));
        var renderer = go.GetComponent<Renderer>();
        renderer.sharedMaterial = mat;
        renderer.shadowCastingMode = ShadowCastingMode.On;
        if (!solid) Object.DestroyImmediate(go.GetComponent<Collider>());
        return go.transform;
    }

    static void MarkStatic(GameObject go)
    {
        foreach (var t in go.GetComponentsInChildren<Transform>(true))
        {
            if (t.GetComponent<TownPlayDriver>() || t.GetComponent<Camera>() || t.GetComponent<CharacterController>()) continue;
            t.gameObject.isStatic = true;
        }
    }

    class Spot
    {
        public Bld piece;
        public Vector3 pos;
        public Vector3 origin;
        public float sx, sy, sz, hx, hz;
    }

    static System.Collections.Generic.List<Spot> FitBuildings(float grow)
    {
        var list = new System.Collections.Generic.List<Spot>();
        foreach (var piece in island.buildings)
        {
            if (piece.pos == null || piece.size == null || piece.pos.Length < 3 || piece.size.Length < 3) continue;
            var s = new Spot();
            s.piece = piece;
            s.sx = piece.size[0] * grow;
            s.sy = piece.size[1];
            s.sz = piece.size[2] * grow;
            s.pos = new Vector3(piece.pos[0], piece.pos[1], piece.pos[2]);
            s.origin = s.pos;
            Footprint(s);
            list.Add(s);
        }
        return list;
    }

    static float pieceWidth(Bld piece, int axis)
    {
        return piece.size[axis];
    }

    static void Footprint(Spot s)
    {
        float r = s.piece.rotY * Mathf.Deg2Rad;
        float c = Mathf.Abs(Mathf.Cos(r));
        float sn = Mathf.Abs(Mathf.Sin(r));
        s.hx = s.sx * 0.5f * c + s.sz * 0.5f * sn;
        s.hz = s.sx * 0.5f * sn + s.sz * 0.5f * c;
    }

    static void Separate(Spot a, Spot b)
    {
        float dx = b.pos.x - a.pos.x;
        float dz = b.pos.z - a.pos.z;
        float ox = a.hx + b.hx + 0.5f - Mathf.Abs(dx);
        float oz = a.hz + b.hz + 0.5f - Mathf.Abs(dz);
        if (ox <= 0f || oz <= 0f) return;
        if (ox < oz)
        {
            float dir = Mathf.Abs(dx) < 0.05f ? 1f : Mathf.Sign(dx);
            a.pos.x -= dir * ox * 0.5f;
            b.pos.x += dir * ox * 0.5f;
        }
        else
        {
            float dir = Mathf.Abs(dz) < 0.05f ? 1f : Mathf.Sign(dz);
            a.pos.z -= dir * oz * 0.5f;
            b.pos.z += dir * oz * 0.5f;
        }
    }

    static Vector3 NativeSize(string prefab)
    {
        switch (prefab)
        {
            case "Apt_3F_LShape": return new Vector3(20f, 10.5f, 20f);
            case "Apt_3F_UShape": return new Vector3(20f, 10.5f, 24f);
            case "Apt_3F_Rect": return new Vector3(18f, 10.5f, 10f);
            case "House_2F_Standard": return new Vector3(12f, 7f, 8f);
            case "House_2F_LShape": return new Vector3(20f, 7f, 20f);
            case "House_2F_UShape": return new Vector3(20f, 7f, 24f);
            case "House_1F_Small": return new Vector3(8f, 3.5f, 6f);
            case "Warehouse_Large": return new Vector3(32f, 7f, 18f);
            case "Garage_Small": return new Vector3(7f, 3.4f, 5.5f);
            case "Church_Landmark": return new Vector3(26f, 10f, 18.6f);
            case "Modern_2F": return new Vector3(10f, 7f, 8f);
            case "Shooting_2F_Hall": return new Vector3(30f, 7.5f, 14f);
            case "Pavilion_2F_GFP": return new Vector3(12f, 7f, 9f);
            default: return new Vector3(24f, 12f, 16f);
        }
    }

    static Material MatOcean(string name, Color color)
    {
        var mat = Mat(name, color);
        mat.SetFloat("_Mode", 2f);
        mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        mat.SetInt("_ZWrite", 0);
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_ALPHABLEND_ON");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.renderQueue = 3000;
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.35f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Material Mat(string name, Color color)
    {
        var path = MatDir + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        bool keepPhoto = mat.HasProperty("_MainTex") && mat.GetTexture("_MainTex") != null;
        if (!keepPhoto)
        {
            mat.color = color;
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.04f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.04f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        }
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static string Abs(string assetPath)
    {
        return Path.Combine(Application.dataPath, assetPath.Substring("Assets/".Length));
    }

    [System.Serializable]
    class IslandFile
    {
        public Meta meta;
        public RoadSeg[] roads;
        public Bld[] buildings;
        public Yard[] courtyardWalls;
        public Prop[] coverProps;
    }

    [System.Serializable]
    class Meta
    {
        public Elev elevation;
        public Spawn playerSpawn;
        public Size islandSize;
    }

    [System.Serializable]
    class Elev
    {
        public float seaLevelY;
        public float townBaseY;
        public float churchHillY;
        public float seabedMinY;
    }

    [System.Serializable]
    class Spawn
    {
        public float x, y, z, rotY;
    }

    [System.Serializable]
    class Size
    {
        public float width, depth;
    }

    [System.Serializable]
    class RoadSeg
    {
        public string id;
        public string type;
        public float width;
        public float[] start;
        public float[] end;
    }

    [System.Serializable]
    class Bld
    {
        public string id;
        public string prefab;
        public float[] pos;
        public float[] size;
        public float rotY;
    }

    [System.Serializable]
    class Yard
    {
        public string id;
        public float[] center;
        public float[] size;
        public float height;
        public float rotY;
        public string gateSide;
        public float gateWidth;
    }

    [System.Serializable]
    class Prop
    {
        public string type;
        public float[] pos;
        public float[] size;
        public float rotY;
    }
}
