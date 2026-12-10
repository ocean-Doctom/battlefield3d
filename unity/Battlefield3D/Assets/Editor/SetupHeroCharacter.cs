using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Imports Hero01: normal map, Mixamo humanoid avatar, matte material, and a prefab.
/// Runs automatically the first time Unity imports the rigged FBX. Menu: Tools/Setup Hero01 Character.
/// </summary>
public class SetupHeroCharacter : AssetPostprocessor
{
    const string HeroDir = "Assets/Characters/Hero01";
    const string FbxPath = HeroDir + "/Hero01_Rigged.fbx";
    const string RuntimeFbx = "Assets/Resources/Characters/hero01.fbx";
    const string ColorPath = HeroDir + "/Color.png";
    const string NormalPath = HeroDir + "/Normal.png";
    const string MatPath = HeroDir + "/Hero01.mat";
    const string PrefabPath = HeroDir + "/Hero01_Prefab.prefab";

    static readonly (string human, string bone)[] HumanMap =
    {
        ("Hips", "mixamorig:Hips"),
        ("Spine", "mixamorig:Spine"),
        ("Chest", "mixamorig:Spine1"),
        ("UpperChest", "mixamorig:Spine2"),
        ("Neck", "mixamorig:Neck"),
        ("Head", "mixamorig:Head"),
        ("LeftShoulder", "mixamorig:LeftShoulder"),
        ("LeftUpperArm", "mixamorig:LeftArm"),
        ("LeftLowerArm", "mixamorig:LeftForeArm"),
        ("LeftHand", "mixamorig:LeftHand"),
        ("RightShoulder", "mixamorig:RightShoulder"),
        ("RightUpperArm", "mixamorig:RightArm"),
        ("RightLowerArm", "mixamorig:RightForeArm"),
        ("RightHand", "mixamorig:RightHand"),
        ("LeftUpperLeg", "mixamorig:LeftUpLeg"),
        ("LeftLowerLeg", "mixamorig:LeftLeg"),
        ("LeftFoot", "mixamorig:LeftFoot"),
        ("LeftToes", "mixamorig:LeftToeBase"),
        ("RightUpperLeg", "mixamorig:RightUpLeg"),
        ("RightLowerLeg", "mixamorig:RightLeg"),
        ("RightFoot", "mixamorig:RightFoot"),
        ("RightToes", "mixamorig:RightToeBase"),
    };

    void OnPreprocessTexture()
    {
        if (Normalize(assetPath) != NormalPath) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.NormalMap;
        ti.sRGBTexture = false;
    }

    void OnPreprocessModel()
    {
        string path = Normalize(assetPath);
        if (path != FbxPath && path != RuntimeFbx) return;
        var mi = (ModelImporter)assetImporter;
        mi.animationType = ModelImporterAnimationType.Human;
        mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        mi.importAnimation = false;
        mi.materialImportMode = ModelImporterMaterialImportMode.None;
        mi.globalScale = 1f;

        var desc = mi.humanDescription;
        var human = new HumanBone[HumanMap.Length];
        for (int i = 0; i < HumanMap.Length; i++)
        {
            human[i] = new HumanBone
            {
                humanName = HumanMap[i].human,
                boneName = HumanMap[i].bone,
                limit = new HumanLimit { useDefaultValues = true }
            };
        }
        desc.human = human;
        mi.humanDescription = desc;
    }

    void OnPostprocessModel(GameObject root)
    {
        string path = Normalize(assetPath);
        if (path != FbxPath && path != RuntimeFbx) return;
        var mat = GetOrCreateMaterial();
        if (!mat) return;
        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
        {
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            r.receiveShadows = true;
        }
    }

    static bool reimporting;

    static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        if (reimporting) return;
        bool touched = false;
        for (int i = 0; i < imported.Length; i++)
        {
            string p = Normalize(imported[i]);
            if (p == FbxPath || p == RuntimeFbx) touched = true;
        }
        if (!touched) return;
        GetOrCreateMaterial();
        EnsurePrefab();
        reimporting = true;
        AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceUpdate);
        if (File.Exists(RuntimeFbx))
            AssetDatabase.ImportAsset(RuntimeFbx, ImportAssetOptions.ForceUpdate);
        reimporting = false;
        LogAvatar(FbxPath);
        LogAvatar(RuntimeFbx);
    }

    [MenuItem("Tools/Setup Hero01 Character")]
    public static void SetupFromMenu()
    {
        AssetDatabase.ImportAsset(NormalPath, ImportAssetOptions.ForceUpdate);
        AssetDatabase.ImportAsset(FbxPath, ImportAssetOptions.ForceUpdate);
        if (File.Exists(RuntimeFbx))
            AssetDatabase.ImportAsset(RuntimeFbx, ImportAssetOptions.ForceUpdate);
        EnsurePrefab();
        LogAvatar(FbxPath);
        LogAvatar(RuntimeFbx);
        AssetDatabase.SaveAssets();
    }

    static Material GetOrCreateMaterial()
    {
        var color = AssetDatabase.LoadAssetAtPath<Texture2D>(ColorPath);
        var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(NormalPath);
        if (!color) return null;
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (!mat)
        {
            var shader = Shader.Find("Standard") ?? Shader.Find("Diffuse");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, MatPath);
        }
        mat.color = Color.white;
        mat.mainTexture = color;
        if (normal && mat.HasProperty("_BumpMap"))
        {
            mat.SetTexture("_BumpMap", normal);
            mat.EnableKeyword("_NORMALMAP");
        }
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.2f);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.2f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static void EnsurePrefab()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (!model) return;
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.SaveAsPrefabAsset(inst, PrefabPath);
        Object.DestroyImmediate(inst);
    }

    static void LogAvatar(string path)
    {
        var assets = AssetDatabase.LoadAllAssetsAtPath(path);
        if (assets == null) return;
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is Avatar avatar)
                Debug.Log($"[Hero01] {path} humanoid={avatar.isHuman} valid={avatar.isValid}");
        }
    }

    static string Normalize(string path) => path.Replace('\\', '/');
}
