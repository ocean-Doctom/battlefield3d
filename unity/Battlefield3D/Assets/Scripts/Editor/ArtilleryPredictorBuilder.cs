using UnityEditor;
using UnityEngine;
using Battlefield3D.Combat;

namespace Battlefield3D.EditorTools
{
    public static class ArtilleryPredictorBuilder
    {
        [MenuItem("Tools/VFX/Generate Artillery Predictor")]
        public static void Generate()
        {
            const string dir = "Assets/Prefabs/VFX";
            if (!AssetDatabase.IsValidFolder("Assets/Prefabs"))
                AssetDatabase.CreateFolder("Assets", "Prefabs");
            if (!AssetDatabase.IsValidFolder(dir))
                AssetDatabase.CreateFolder("Assets/Prefabs", "VFX");

            var go = new GameObject("ArtilleryTrajectory");
            var predictor = go.AddComponent<ArtilleryTrajectoryPredictor>();
            predictor.BuildVisuals();
            PrefabUtility.SaveAsPrefabAsset(go, dir + "/ArtilleryTrajectory.prefab");
            Object.DestroyImmediate(go);
            AssetDatabase.SaveAssets();
            Debug.Log("已生成压制炮预测线预制体。进游戏时不依赖这个预制体，也会自动建一份。");
        }
    }
}
