using UnityEditor;
using UnityEngine;
using Battlefield3D.Combat;

namespace Battlefield3D.EditorTools
{
    public static class RifleShotPrefabBuilder
    {
        [MenuItem("Tools/VFX/Generate Rifle Shot Prefabs")]
        public static void Generate()
        {
            const string dir = "Assets/Prefabs/VFX";
            if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
                AssetDatabase.CreateFolder("Assets", "Prefabs");
            if (!AssetDatabase.IsValidFolder(dir))
                AssetDatabase.CreateFolder("Assets/Prefabs", "VFX");

            SaveTex(RifleShotFx.SoftCircle(64), dir + "/RifleSoftCircle.asset");
            SaveTex(RifleShotFx.Star(64), dir + "/RifleStar.asset");
            SaveTex(RifleShotFx.BulletHole(128), dir + "/RifleBulletHole.asset");
            SaveTex(RifleShotFx.DustGrain(128), dir + "/RifleDustGrain.asset");
            SaveTex(RifleShotFx.MetalDent(128), dir + "/RifleMetalDent.asset");
            SaveTex(RifleShotFx.MudMark(128), dir + "/RifleMudMark.asset");

            var go = new GameObject("RifleShotFx");
            go.AddComponent<RifleShotFx>();
            PrefabUtility.SaveAsPrefabAsset(go, dir + "/RifleShotFx.prefab");
            Object.DestroyImmediate(go);
            AssetDatabase.SaveAssets();
            Debug.Log("已生成步枪枪口焰、弹坑贴图和 RifleShotFx 预制体。");
        }

        static void SaveTex(Texture2D tex, string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing)
                AssetDatabase.DeleteAsset(path);
            tex.Apply(false, false);
            AssetDatabase.CreateAsset(tex, path);
        }
    }
}
