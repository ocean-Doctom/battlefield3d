using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Battlefield3D.Combat;

public static class CombatSetupEditor
{
    const string WeaponPrefabDir = "Assets/Prefabs/Weapons";
    const string WeaponDataDir = "Assets/Data/Weapons";
    const string MatDir = "Assets/Art/Whitebox";
    const string PlayerPrefabPath = "Assets/Prefabs/Player.prefab";
    const string ScenePath = "Assets/Scenes/TownMap_Whitebox.unity";

    [InitializeOnLoadMethod]
    static void AutoSetupOnce()
    {
        EditorApplication.update -= RunOnce;
        EditorApplication.update += RunOnce;
    }

    static void RunOnce()
    {
        if (EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (SessionState.GetBool("CombatSetupDone_v5", false))
        {
            EditorApplication.update -= RunOnce;
            return;
        }
        EditorApplication.update -= RunOnce;
        SessionState.SetBool("CombatSetupDone_v5", true);
        SetupAll();
    }

    [MenuItem("Tools/Setup Combat & Weapons")]
    public static void SetupAll()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        EnsureDir(WeaponPrefabDir);
        EnsureDir(WeaponDataDir);
        EnsureDir(MatDir);
        AssetDatabase.Refresh();

        var gunMat = EnsureGunPaletteMaterial();

        var arPrefab = BuildWeaponPrefab(
            "Weapon_AR",
            "Assets/Resources/Guns/m416.obj",
            gunMat,
            0.68f,
            new Vector3(0f, 0.04f, -0.06f),
            new Vector3(0f, 0.075f, -0.02f));

        var pistolPrefab = BuildWeaponPrefab(
            "Weapon_Pistol",
            "Assets/Resources/Guns/uzi.obj",
            gunMat,
            0.44f,
            new Vector3(0f, 0.03f, -0.04f),
            new Vector3(0f, 0.065f, -0.02f));

        var arData = EnsureWeaponData(
            WeaponDataDir + "/WeaponData_AR.asset",
            "M416 突击步枪",
            FireMode.FullAuto,
            arPrefab,
            600f, 28f, 30, 120, 2.1f,
            0.42f, 0.14f, 0.016f,
            1.15f, 0.72f, 4.2f, 16f, 22f,
            2.0f, 0.30f, 54f,
            new Vector3(0.24f, -0.22f, 0.46f));

        var pistolData = EnsureWeaponData(
            WeaponDataDir + "/WeaponData_Pistol.asset",
            "UZI 战术副武器",
            FireMode.SemiAuto,
            pistolPrefab,
            480f, 22f, 15, 90, 1.4f,
            0.26f, 0.18f, 0.011f,
            1.10f, 0.75f, 3.0f, 20f, 26f,
            1.8f, 0.40f, 62f,
            new Vector3(0.22f, -0.20f, 0.42f));

        ConfigurePlayerPrefab(arData, pistolData);
        DeployTargetsInScene();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[CombatSetup] 武器 Prefab、WeaponData、Player.prefab 与 4 个测试靶子已全部配置完成（未改动任何既有移动参数与地形建筑）。");
    }

    static Material EnsureGunPaletteMaterial()
    {
        string path = MatDir + "/WeaponPalette_Matte.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            var sh = Shader.Find("Standard") ?? Shader.Find("Diffuse");
            mat = new Material(sh);
            AssetDatabase.CreateAsset(mat, path);
        }
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Resources/Guns/uv_palette.png");
        if (tex) mat.mainTexture = tex;
        mat.color = Color.white;
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.08f);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.08f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.1f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static Material EnsureMatteMat(string name, Color color)
    {
        string path = MatDir + "/" + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            var sh = Shader.Find("Standard") ?? Shader.Find("Diffuse");
            mat = new Material(sh);
            AssetDatabase.CreateAsset(mat, path);
        }
        mat.color = color;
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.06f);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.06f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static GameObject BuildWeaponPrefab(string name, string modelAssetPath, Material gunMat, float targetLength, Vector3 gripOffset, Vector3 aimOffset)
    {
        var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelAssetPath);
        var root = new GameObject(name);

        Vector3 muzzlePos = new Vector3(0f, 0.05f, targetLength * 0.55f);
        if (modelAsset)
        {
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, root.transform);
            visual.name = "Model";
            visual.transform.localPosition = Vector3.zero;
            // low_poly_guns_obj 原始枪口朝 -Z，绕 Y 旋转 180° 使枪口统一朝向局部 +Z
            visual.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            visual.transform.localScale = Vector3.one;

            foreach (var col in visual.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(col);

            bool hasB = false;
            Bounds b = default;
            foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
            {
                r.sharedMaterial = gunMat;
                if (!hasB) { b = r.bounds; hasB = true; }
                else b.Encapsulate(r.bounds);
            }

            if (hasB && b.size.z > 0.01f)
            {
                float longest = Mathf.Max(b.size.x, b.size.y, b.size.z);
                float scale = targetLength / longest;
                visual.transform.localScale = Vector3.one * scale;
                // 握把对齐原点 (0,0,0)
                visual.transform.localPosition = -b.center * scale + gripOffset;
                float frontZ = (b.max.z - b.center.z) * scale + gripOffset.z;
                float barrelY = (b.center.y - b.min.y) * scale * 0.12f + gripOffset.y + 0.02f;
                muzzlePos = new Vector3(0f, barrelY, frontZ + 0.02f);
            }
        }

        var muzzle = new GameObject("MuzzlePoint");
        muzzle.transform.SetParent(root.transform, false);
        muzzle.transform.localPosition = muzzlePos;

        var aim = new GameObject("AimPoint");
        aim.transform.SetParent(root.transform, false);
        aim.transform.localPosition = aimOffset;

        string prefabPath = WeaponPrefabDir + "/" + name + ".prefab";
        var saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        Object.DestroyImmediate(root);
        return saved;
    }

    static WeaponData EnsureWeaponData(
        string assetPath, string weaponName, FireMode fireMode, GameObject prefab,
        float rpm, float damage, int magSize, int reserve, float reloadTime,
        float recoilPitch, float recoilYaw, float kickback,
        float firstShotMult, float adsMult, float maxPitch, float returnSpeed, float snappiness,
        float hipSpread, float adsSpread, float adsFov, Vector3 hipPos)
    {
        var data = AssetDatabase.LoadAssetAtPath<WeaponData>(assetPath);
        if (!data)
        {
            data = ScriptableObject.CreateInstance<WeaponData>();
            AssetDatabase.CreateAsset(data, assetPath);
        }
        data.weaponName = weaponName;
        data.fireMode = fireMode;
        data.weaponPrefab = prefab;
        data.fireRateRpm = rpm;
        data.damage = damage;
        data.magazineSize = magSize;
        data.reserveAmmo = reserve;
        data.reloadTime = reloadTime;
        data.recoilPitch = recoilPitch;
        data.recoilYaw = recoilYaw;
        data.recoilKickback = kickback;
        data.firstShotRecoilMultiplier = firstShotMult;
        data.adsRecoilMultiplier = adsMult;
        data.maxRecoilPitch = maxPitch;
        data.recoilReturnSpeed = returnSpeed;
        data.recoilSnappiness = snappiness;
        data.hipSpreadAngle = hipSpread;
        data.adsSpreadAngle = adsSpread;
        data.adsFov = adsFov;
        data.hipLocalPosition = hipPos;
        EditorUtility.SetDirty(data);
        return data;
    }

    static void ConfigurePlayerPrefab(WeaponData arData, WeaponData pistolData)
    {
        if (!File.Exists(Abs(PlayerPrefabPath))) return;
        var root = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
        try
        {
            // 严禁修改既有 PlayerInput / PlayerLook / PlayerMovement / CharacterController 参数，只追加视角与武器组件
            var pivot = FindOrCreateChild(root.transform, "CameraPivot", new Vector3(0f, 1.58f, 0f));
            var fppHolder = FindOrCreateChild(root.transform, "FPP_WeaponHolder", Vector3.zero);
            var tppRoot = FindOrCreateChild(root.transform, "TPP_VisualRoot", Vector3.zero);
            var tppMount = FindOrCreateChild(tppRoot, "TPP_WeaponMount", new Vector3(0.22f, 1.15f, 0.36f));

            // 清理旧白盒块或旧角色，替换为导入的 soldier.fbx 模型（后续不同角色/技能可通过 PerspectiveController.SetCharacterModel 热切换）
            for (int i = tppRoot.childCount - 1; i >= 0; i--)
            {
                var child = tppRoot.GetChild(i);
                if (child == tppMount) continue;
                Object.DestroyImmediate(child.gameObject);
            }

            var soldierAsset = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Characters/soldier.fbx")
                ?? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Characters/swat.fbx");
            if (soldierAsset)
            {
                var modelGo = (GameObject)PrefabUtility.InstantiatePrefab(soldierAsset, tppRoot);
                modelGo.name = "CharacterModel";
                modelGo.transform.localPosition = Vector3.zero;
                modelGo.transform.localRotation = Quaternion.identity;
                foreach (var animator in modelGo.GetComponentsInChildren<Animator>(true))
                    animator.enabled = false;
                foreach (var col in modelGo.GetComponentsInChildren<Collider>(true))
                    Object.DestroyImmediate(col);

                bool hasB = false;
                Bounds b = default;
                foreach (var r in modelGo.GetComponentsInChildren<Renderer>(true))
                {
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                    r.receiveShadows = true;
                    if (!hasB) { b = r.bounds; hasB = true; }
                    else b.Encapsulate(r.bounds);
                }
                if (hasB && b.size.y > 0.05f)
                {
                    float scale = 1.78f / b.size.y;
                    modelGo.transform.localScale *= scale;
                    float footOffset = (tppRoot.position.y - b.min.y) * scale;
                    modelGo.transform.localPosition = new Vector3(0f, footOffset, 0f);
                }
            }
            if (!tppRoot.GetComponent<SoldierAnim>())
                tppRoot.gameObject.AddComponent<SoldierAnim>();

            var perspective = root.GetComponent<PerspectiveController>() ?? root.AddComponent<PerspectiveController>();
            var sway = root.GetComponent<WeaponSway>() ?? root.AddComponent<WeaponSway>();
            var weapons = root.GetComponent<WeaponController>() ?? root.AddComponent<WeaponController>();
            var hud = root.GetComponent<CombatHud>() ?? root.AddComponent<CombatHud>();
            // 闯关动作模式不再挂载旧背包组件

            var pSo = new SerializedObject(perspective);
            pSo.FindProperty("cameraPivot").objectReferenceValue = pivot;
            pSo.FindProperty("fppWeaponHolder").objectReferenceValue = fppHolder;
            pSo.FindProperty("tppVisualRoot").objectReferenceValue = tppRoot.gameObject;
            pSo.FindProperty("tppWeaponMount").objectReferenceValue = tppMount;
            pSo.ApplyModifiedPropertiesWithoutUndo();

            var wSo = new SerializedObject(weapons);
            wSo.FindProperty("perspective").objectReferenceValue = perspective;
            wSo.FindProperty("weaponSway").objectReferenceValue = sway;
            var slotsProp = wSo.FindProperty("weaponSlots");
            slotsProp.arraySize = 2;
            slotsProp.GetArrayElementAtIndex(0).objectReferenceValue = arData;
            slotsProp.GetArrayElementAtIndex(1).objectReferenceValue = pistolData;
            wSo.ApplyModifiedPropertiesWithoutUndo();

            var hSo = new SerializedObject(hud);
            hSo.FindProperty("perspective").objectReferenceValue = perspective;
            hSo.FindProperty("weapons").objectReferenceValue = weapons;
            hSo.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static void DeployTargetsInScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (!File.Exists(Abs(ScenePath))) return;
        var active = SceneManager.GetActiveScene();
        bool needOpen = active.path != ScenePath;
        if (needOpen)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            active = EditorSceneManager.OpenScene(ScenePath);
        }

        // 仅增量更新 ShootingRange_Targets 节点，绝不改动 TownMap 下的任何建筑与地形
        var old = GameObject.Find("ShootingRange_Targets");
        if (old) Object.DestroyImmediate(old);

        var holder = new GameObject("ShootingRange_Targets");
        var terrain = Object.FindFirstObjectByType<Terrain>();
        var bodyMat = EnsureMatteMat("Target_White", new Color(0.86f, 0.85f, 0.82f));
        var bullMat = EnsureMatteMat("Target_Red", new Color(0.76f, 0.22f, 0.20f));
        var standMat = EnsureMatteMat("Target_Stand", new Color(0.32f, 0.31f, 0.30f));

        // 出生点 (0, y, -108) 正前方 15m / 22m / 30m / 40m
        Vector2[] offsets =
        {
            new Vector2(-3.0f, -93.0f), // 15m
            new Vector2( 2.8f, -86.0f), // 22m
            new Vector2(-4.2f, -78.0f), // 30m
            new Vector2( 3.6f, -68.0f)  // 40m
        };
        string[] names = { "Target_15m", "Target_22m", "Target_30m", "Target_40m" };

        for (int i = 0; i < offsets.Length; i++)
        {
            float x = offsets[i].x;
            float z = offsets[i].y;
            float y = terrain ? terrain.transform.position.y + terrain.SampleHeight(new Vector3(x, 0f, z)) : 1.5f;

            var target = new GameObject(names[i]);
            target.transform.SetParent(holder.transform, false);
            target.transform.position = new Vector3(x, y, z);
            target.AddComponent<HealthComponent>();

            // 简化 BoxCollider（禁用 MeshCollider）
            var col = target.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1.0f, 0f);
            col.size = new Vector3(0.85f, 1.85f, 0.3f);

            AddNoColPart(target.transform, "Stand", PrimitiveType.Cube, new Vector3(0f, 0.22f, 0f), new Vector3(0.55f, 0.44f, 0.36f), standMat);
            AddNoColPart(target.transform, "Board", PrimitiveType.Cube, new Vector3(0f, 1.15f, 0f), new Vector3(0.75f, 1.45f, 0.12f), bodyMat);
            AddNoColPart(target.transform, "Bullseye", PrimitiveType.Cube, new Vector3(0f, 1.28f, -0.07f), new Vector3(0.32f, 0.32f, 0.03f), bullMat);
            AddNoColPart(target.transform, "HeadZone", PrimitiveType.Cube, new Vector3(0f, 1.72f, -0.07f), new Vector3(0.24f, 0.24f, 0.03f), bullMat);
        }

        EditorSceneManager.MarkSceneDirty(active);
        EditorSceneManager.SaveScene(active, ScenePath);
    }

    static Transform FindOrCreateChild(Transform parent, string name, Vector3 localPos)
    {
        var found = parent.Find(name);
        if (found) return found;
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        return go.transform;
    }

    static void AddNoColPart(Transform parent, string name, PrimitiveType type, Vector3 pos, Vector3 scale, Material mat)
    {
        var go = GameObject.CreatePrimitive(type);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        var col = go.GetComponent<Collider>();
        if (col) Object.DestroyImmediate(col);
        var r = go.GetComponent<Renderer>();
        if (r) r.sharedMaterial = mat;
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
