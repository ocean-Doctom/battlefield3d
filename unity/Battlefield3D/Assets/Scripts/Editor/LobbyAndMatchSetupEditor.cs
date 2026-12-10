using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Battlefield3D.AI;
using Battlefield3D.Combat;
using Battlefield3D.Core;
using Battlefield3D.Match;
using Battlefield3D.Menu;

public static class LobbyAndMatchSetupEditor
{
    const string BotPrefabPath = "Assets/Prefabs/AI/Bot_Soldier.prefab";
    const string NavMeshAssetPath = "Assets/Data/TownNavMesh.asset";
    const string MainMenuScenePath = "Assets/Scenes/MainMenu.unity";
    const string TownScenePath = "Assets/Scenes/TownMap_Whitebox.unity";
    const string PlayerPrefabPath = "Assets/Prefabs/Player.prefab";

    [InitializeOnLoadMethod]
    static void AutoSetupOnce()
    {
        EditorApplication.update -= RunOnce;
        EditorApplication.update += RunOnce;
    }

    static void RunOnce()
    {
        if (EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (SessionState.GetBool("LobbyAndMatchSetup_v1", false))
        {
            EditorApplication.update -= RunOnce;
            return;
        }
        EditorApplication.update -= RunOnce;
        SessionState.SetBool("LobbyAndMatchSetup_v1", true);
        SetupAll();
    }

    [MenuItem("Tools/Setup Lobby & Match Systems")]
    public static void SetupAll()
    {
        EnsureDir("Assets/Prefabs/AI");
        EnsureDir("Assets/Scenes");
        EnsureDir("Assets/Data");

        var botPrefab = BuildBotPrefab();
        EnsurePlayerTeamComponent();
        BuildMainMenuScene();
        ConfigureTownMatchSystemsAndNavMesh(botPrefab);
        RegisterBuildSettings();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[LobbyAndMatch] 已完成 Bot_Soldier.prefab、MainMenu.unity、预烘焙 NavMesh 与 TownMap_Whitebox 联调配置。");
    }

    static GameObject BuildBotPrefab()
    {
        var root = new GameObject("Bot_Soldier");

        // 单个 CapsuleCollider（禁用 MeshCollider）
        var cap = root.AddComponent<CapsuleCollider>();
        cap.center = new Vector3(0f, 0.9f, 0f);
        cap.radius = 0.35f;
        cap.height = 1.8f;

        var agent = root.AddComponent<NavMeshAgent>();
        agent.radius = 0.35f;
        agent.height = 1.8f;
        agent.speed = 4.8f;
        agent.angularSpeed = 360f;

        var health = root.AddComponent<HealthComponent>();
        var hSo = new SerializedObject(health);
        hSo.FindProperty("autoResetTarget").boolValue = false;
        hSo.ApplyModifiedPropertiesWithoutUndo();

        root.AddComponent<TeamComponent>();
        root.AddComponent<BotAIController>();

        var soldierAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Characters/soldier.fbx")
            ?? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Characters/swat.fbx");
        if (soldierAsset)
        {
            var modelGo = (GameObject)PrefabUtility.InstantiatePrefab(soldierAsset, root.transform);
            modelGo.name = "CharacterModel";
            StripAndNormalizeCharacter(modelGo, root.transform);
        }
        root.AddComponent<SoldierAnim>();

        var mount = new GameObject("WeaponMount");
        mount.transform.SetParent(root.transform, false);
        mount.transform.localPosition = new Vector3(0.22f, 1.15f, 0.36f);

        var arPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Weapons/Weapon_AR.prefab");
        if (arPrefab)
        {
            var gun = (GameObject)PrefabUtility.InstantiatePrefab(arPrefab, mount.transform);
            gun.name = "BotWeapon";
            gun.transform.localPosition = Vector3.zero;
            gun.transform.localRotation = Quaternion.identity;
            foreach (var c in gun.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(c);
        }

        var saved = PrefabUtility.SaveAsPrefabAsset(root, BotPrefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    static void EnsurePlayerTeamComponent()
    {
        if (!File.Exists(Abs(PlayerPrefabPath))) return;
        var root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            // 严禁改动 Player.prefab 既有移动、下蹲与相机逻辑，仅追加阵营组件
            var tc = root.GetComponent<TeamComponent>() ?? root.AddComponent<TeamComponent>();
            var so = new SerializedObject(tc);
            so.FindProperty("teamId").intValue = 1;
            so.FindProperty("memberIndex").intValue = 1;
            so.FindProperty("displayName").stringValue = "玩家01";
            so.FindProperty("isPlayer").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static void BuildMainMenuScene()
    {
        string prevScenePath = SceneManager.GetActiveScene().path;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 暗调战术整备室环境光
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.14f, 0.18f, 0.24f);
        RenderSettings.ambientEquatorColor = new Color(0.10f, 0.12f, 0.15f);
        RenderSettings.ambientGroundColor = new Color(0.05f, 0.06f, 0.07f);
        RenderSettings.fog = true;
        RenderSettings.fogColor = new Color(0.055f, 0.07f, 0.09f);
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = 8f;
        RenderSettings.fogEndDistance = 26f;

        // 相机
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.055f, 0.071f, 0.086f);
        cam.fieldOfView = 42f;
        camGo.AddComponent<AudioListener>();
        camGo.transform.position = new Vector3(0f, 1.55f, -4.35f);
        camGo.transform.rotation = Quaternion.Euler(4.5f, 0f, 0f);

        // 柔和三点布光（主光 + 冷蓝轮廓光 + 暖灰补光）
        AddDirLight("KeyLight", new Vector3(32f, -34f, 0f), new Color(0.95f, 0.97f, 1f), 1.35f, true);
        AddDirLight("RimLight", new Vector3(18f, 152f, 0f), new Color(0.28f, 0.78f, 0.96f), 0.95f, false);
        AddDirLight("FillLight", new Vector3(12f, 52f, 0f), new Color(0.42f, 0.48f, 0.54f), 0.45f, false);

        // 冷灰战术整备室地面与底座（哑光 Smoothness = 0.06）
        var floorMat = EnsureMatteMat("Lobby_Floor", new Color(0.13f, 0.15f, 0.18f));
        var podiumMat = EnsureMatteMat("Lobby_Podium", new Color(0.18f, 0.21f, 0.25f));
        var accentMat = EnsureMatteMat("Lobby_Accent", new Color(0.098f, 0.961f, 0.573f));

        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "BriefingFloor";
        floor.transform.localScale = new Vector3(4f, 1f, 4f);
        floor.GetComponent<Renderer>().sharedMaterial = floorMat;

        var stagePivot = new GameObject("SquadStagePivot");
        stagePivot.transform.position = new Vector3(0f, 0f, 0.2f);

        var podium = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        podium.name = "PodiumBase";
        podium.transform.SetParent(stagePivot.transform, false);
        podium.transform.position = new Vector3(0f, 0.05f, 0.2f);
        podium.transform.localScale = new Vector3(3.6f, 0.05f, 3.6f);
        Object.DestroyImmediate(podium.GetComponent<Collider>());
        podium.GetComponent<Renderer>().sharedMaterial = podiumMat;

        var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "PodiumAccentRing";
        ring.transform.SetParent(stagePivot.transform, false);
        ring.transform.position = new Vector3(0f, 0.02f, 0.2f);
        ring.transform.localScale = new Vector3(3.75f, 0.015f, 3.75f);
        Object.DestroyImmediate(ring.GetComponent<Collider>());
        ring.GetComponent<Renderer>().sharedMaterial = accentMat;

        // 前 1 后 3 站位摆放 4 人小队展示模型
        var soldierAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Characters/soldier.fbx")
            ?? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Characters/swat.fbx");
        Vector3[] positions =
        {
            new Vector3( 0.0f, 0.10f, -0.55f), // 1 号位领队（前排居中）
            new Vector3(-1.15f, 0.10f,  0.55f), // 2 号位（后排左）
            new Vector3( 0.0f, 0.10f,  0.80f), // 3 号位（后排中）
            new Vector3( 1.15f, 0.10f,  0.55f)  // 4 号位（后排右）
        };

        var models = new GameObject[4];
        Transform leaderWeaponMount = null;
        for (int i = 0; i < 4; i++)
        {
            var slotGo = new GameObject("Showcase_Slot_" + (i + 1));
            slotGo.transform.SetParent(stagePivot.transform, false);
            slotGo.transform.localPosition = positions[i];
            slotGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // 面向相机
            if (soldierAsset)
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(soldierAsset, slotGo.transform);
                visual.name = "CharacterModel";
                StripAndNormalizeCharacter(visual, slotGo.transform);
            }
            if (i == 0)
            {
                var mount = new GameObject("LeaderWeaponMount");
                mount.transform.SetParent(slotGo.transform, false);
                mount.transform.localPosition = new Vector3(0.22f, 1.12f, 0.32f);
                mount.transform.localRotation = Quaternion.Euler(0f, 0f, 0f);
                leaderWeaponMount = mount.transform;
            }
            else
            {
                slotGo.SetActive(false); // 匹配入队时依次现身
            }
            models[i] = slotGo;
        }

        // 挂载 GameSettingsManager 与 MainMenuController
        var sysGo = new GameObject("LobbySystems");
        var settingsMgr = sysGo.AddComponent<GameSettingsManager>();
        var menuCtrl = sysGo.AddComponent<MainMenuController>();

        var arData = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Data/Weapons/WeaponData_AR.asset");
        var pistolData = AssetDatabase.LoadAssetAtPath<WeaponData>("Assets/Data/Weapons/WeaponData_Pistol.asset");
        var wList = new List<WeaponData>();
        if (arData) wList.Add(arData);
        if (pistolData) wList.Add(pistolData);

        var sSo = new SerializedObject(settingsMgr);
        var sWeapons = sSo.FindProperty("availableWeapons");
        sWeapons.arraySize = wList.Count;
        for (int i = 0; i < wList.Count; i++) sWeapons.GetArrayElementAtIndex(i).objectReferenceValue = wList[i];
        sSo.ApplyModifiedPropertiesWithoutUndo();

        var mSo = new SerializedObject(menuCtrl);
        mSo.FindProperty("stagePivot").objectReferenceValue = stagePivot.transform;
        mSo.FindProperty("leaderWeaponMount").objectReferenceValue = leaderWeaponMount;
        var mModels = mSo.FindProperty("squadShowcaseModels");
        mModels.arraySize = 4;
        for (int i = 0; i < 4; i++) mModels.GetArrayElementAtIndex(i).objectReferenceValue = models[i];
        var mWeapons = mSo.FindProperty("availableWeapons");
        mWeapons.arraySize = wList.Count;
        for (int i = 0; i < wList.Count; i++) mWeapons.GetArrayElementAtIndex(i).objectReferenceValue = wList[i];
        mSo.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, MainMenuScenePath);

        if (!string.IsNullOrEmpty(prevScenePath) && File.Exists(Abs(prevScenePath)))
            EditorSceneManager.OpenScene(prevScenePath);
    }

    static void ConfigureTownMatchSystemsAndNavMesh(GameObject botPrefab)
    {
        if (!File.Exists(Abs(TownScenePath))) return;
        var active = SceneManager.GetActiveScene();
        if (active.path != TownScenePath)
            active = EditorSceneManager.OpenScene(TownScenePath);

        // 1. Edit Mode 预烘焙城镇 NavMeshData（仅读取 TownMap 碰撞体，绝不修改任何地形与建筑）
        var navData = BakeTownNavMesh();

        // 2. 增量创建/更新 MatchSystems（不触碰 TownMap 与现有 HUD）
        var oldSys = GameObject.Find("MatchSystems");
        if (oldSys) Object.DestroyImmediate(oldSys);

        var sys = new GameObject("MatchSystems");
        sys.AddComponent<SafeZoneController>();
        var matchMgr = sys.AddComponent<MatchManager>();

        var mSo = new SerializedObject(matchMgr);
        mSo.FindProperty("botPrefab").objectReferenceValue = botPrefab;
        mSo.FindProperty("prebakedNavMesh").objectReferenceValue = navData;
        mSo.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(active);
        EditorSceneManager.SaveScene(active, TownScenePath);
    }

    static NavMeshData BakeTownNavMesh()
    {
        var sources = new List<NavMeshBuildSource>();
        var markups = new List<NavMeshBuildMarkup>();
        var townRoot = GameObject.Find("TownMap");
        var bounds = new Bounds(new Vector3(0f, 8f, 0f), new Vector3(620f, 40f, 620f));

        if (townRoot)
            NavMeshBuilder.CollectSources(townRoot.transform, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, markups, sources);
        else
            NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, markups, sources);

        var buildSettings = NavMesh.GetSettingsByID(0);
        buildSettings.agentRadius = 0.35f;
        buildSettings.agentHeight = 1.8f;
        buildSettings.agentSlope = 42f;
        buildSettings.agentClimb = 0.45f;

        var data = NavMeshBuilder.BuildNavMeshData(buildSettings, sources, bounds, Vector3.zero, Quaternion.identity);
        if (data)
        {
            var existing = AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshAssetPath);
            if (existing) AssetDatabase.DeleteAsset(NavMeshAssetPath);
            AssetDatabase.CreateAsset(data, NavMeshAssetPath);
        }
        return AssetDatabase.LoadAssetAtPath<NavMeshData>(NavMeshAssetPath);
    }

    static void RegisterBuildSettings()
    {
        var list = new List<EditorBuildSettingsScene>
        {
            new EditorBuildSettingsScene(MainMenuScenePath, true),
            new EditorBuildSettingsScene("Assets/Scenes/CharacterSelect.unity", true),
            new EditorBuildSettingsScene(TownScenePath, true)
        };
        EditorBuildSettings.scenes = list.ToArray();
    }

    static void StripAndNormalizeCharacter(GameObject modelGo, Transform parent)
    {
        modelGo.transform.localPosition = Vector3.zero;
        modelGo.transform.localRotation = Quaternion.identity;
        foreach (var anim in modelGo.GetComponentsInChildren<Animator>(true))
            anim.enabled = false;
        foreach (var col in modelGo.GetComponentsInChildren<Collider>(true))
            Object.DestroyImmediate(col);

        bool hasB = false;
        Bounds b = default;
        foreach (var r in modelGo.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = ShadowCastingMode.On;
            r.receiveShadows = true;
            if (!hasB) { b = r.bounds; hasB = true; }
            else b.Encapsulate(r.bounds);
        }
        if (hasB && b.size.y > 0.05f)
        {
            float s = 1.78f / b.size.y;
            modelGo.transform.localScale *= s;
            float footOffset = (parent.position.y - b.min.y) * s;
            modelGo.transform.localPosition = new Vector3(0f, footOffset, 0f);
        }
    }

    static void AddDirLight(string name, Vector3 euler, Color col, float intensity, bool shadows)
    {
        var go = new GameObject(name);
        var l = go.AddComponent<Light>();
        l.type = LightType.Directional;
        l.color = col;
        l.intensity = intensity;
        l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        go.transform.rotation = Quaternion.Euler(euler);
    }

    static Material EnsureMatteMat(string name, Color color)
    {
        EnsureDir("Assets/Art/Whitebox");
        string path = "Assets/Art/Whitebox/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            mat = new Material(Shader.Find("Standard") ?? Shader.Find("Diffuse"));
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.color = color;
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.06f);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.06f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void EnsureDir(string assetDir)
    {
        Directory.CreateDirectory(Abs(assetDir));
    }

    static string Abs(string assetPath)
    {
        return Path.Combine(Application.dataPath, assetPath.Substring("Assets/".Length));
    }
}
