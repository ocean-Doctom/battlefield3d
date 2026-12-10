using UnityEditor;
using UnityEngine;
using Battlefield3D.Combat;

namespace Battlefield3D.EditorTools
{
    public static class ExplosionPrefabBuilder
    {
        [MenuItem("Tools/VFX/Generate Explosion Prefab")]
        public static void Generate()
        {
            const string dir = "Assets/Prefabs/VFX";
            if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
                AssetDatabase.CreateFolder("Assets", "Prefabs");
            if (!AssetDatabase.IsValidFolder(dir))
                AssetDatabase.CreateFolder("Assets/Prefabs", "VFX");

            ExplosionVfx.Spawn(Vector3.zero, Vector3.up);
            var instance = GameObject.Find("Explosion_VFX");
            if (!instance)
            {
                Debug.LogError("压制炮爆炸没有生成出来。");
                return;
            }

            string path = dir + "/Explosion_VFX.prefab";
            PrefabUtility.SaveAsPrefabAsset(instance, path);
            Object.DestroyImmediate(instance);
            AssetDatabase.SaveAssets();
            Debug.Log("已生成 " + path);
        }
    }
}
