using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Battlefield3D.EditorTools
{
    /// <summary>
    /// 工程一键健康检查工具（Tools/Validate Project Integrity）：
    /// 自动扫描 MainMenu.unity、TownMap_Whitebox.unity、Assets/Prefabs/ 与白盒材质，
    /// 精准报告 Missing Script、违规 MeshCollider 与异常反光材质（Smoothness > 0.08）。
    /// </summary>
    public static class ProjectIntegrityValidator
    {
        static readonly string[] TargetScenes =
        {
            "Assets/Scenes/MainMenu.unity",
            "Assets/Scenes/CharacterSelect.unity",
            "Assets/Scenes/TownMap_Whitebox.unity"
        };

        [MenuItem("Tools/Validate Project Integrity")]
        public static void ValidateAll()
        {
            var issues = new List<string>();
            int missingScripts = 0;
            int meshColliders = 0;
            int shinyMaterials = 0;

            string originalScenePath = SceneManager.GetActiveScene().path;

            // 1. 扫描正式场景
            foreach (var scenePath in TargetScenes)
            {
                if (!System.IO.File.Exists(scenePath))
                {
                    issues.Add($"[场景缺失] {scenePath}");
                    continue;
                }
                var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                foreach (var root in scene.GetRootGameObjects())
                    ScanHierarchy(root, scenePath, issues, ref missingScripts, ref meshColliders);
            }

            // 恢复原打开场景
            if (!string.IsNullOrEmpty(originalScenePath) && System.IO.File.Exists(originalScenePath))
                EditorSceneManager.OpenScene(originalScenePath, OpenSceneMode.Single);

            // 2. 扫描全部 Prefab
            string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" });
            for (int i = 0; i < prefabGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(prefabGuids[i]);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!prefab) continue;
                ScanHierarchy(prefab, path, issues, ref missingScripts, ref meshColliders);
            }

            // 3. 扫描白盒材质反光规范（Smoothness / Glossiness <= 0.08，水面 sea.mat 除外）
            string[] matGuids = AssetDatabase.FindAssets("t:Material", new[] { "Assets/Art/Whitebox" });
            for (int i = 0; i < matGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(matGuids[i]);
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (!mat) continue;
                if (mat.name.ToLowerInvariant().Contains("sea") || mat.name.ToLowerInvariant().Contains("water"))
                    continue;

                float g = mat.HasProperty("_Glossiness") ? mat.GetFloat("_Glossiness") : 0f;
                float s = mat.HasProperty("_Smoothness") ? mat.GetFloat("_Smoothness") : 0f;
                if (g > 0.081f || s > 0.081f)
                {
                    shinyMaterials++;
                    issues.Add($"[材质过亮] {path} (_Glossiness={g:0.##}, _Smoothness={s:0.##} > 0.08)");
                }
            }

            // 输出汇总报告
            if (issues.Count == 0)
            {
                Debug.Log("<color=#19F592>[ProjectIntegrityValidator] 校验通过！0 Missing Script，0 MeshCollider，0 异常反光材质。</color>");
            }
            else
            {
                Debug.LogWarning($"[ProjectIntegrityValidator] 发现 {issues.Count} 项待处理问题（MissingScript={missingScripts}, MeshCollider={meshColliders}, ShinyMat={shinyMaterials}）：\n" + string.Join("\n", issues));
            }
        }

        [MenuItem("Tools/Clean Missing Scripts In Prefabs")]
        public static void CleanMissingScriptsInPrefabs()
        {
            int totalRemoved = 0;
            string[] prefabGuids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" });
            for (int i = 0; i < prefabGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(prefabGuids[i]);
                using (var scope = new PrefabUtility.EditPrefabContentsScope(path))
                {
                    int removed = RemoveMissingRecursive(scope.prefabContentsRoot);
                    if (removed > 0)
                    {
                        totalRemoved += removed;
                        Debug.Log($"[ProjectIntegrityValidator] 已从 {path} 清理 {removed} 个 Missing Script");
                    }
                }
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[ProjectIntegrityValidator] 清理完毕，共移除 {totalRemoved} 个 Missing Script。");
        }

        static void ScanHierarchy(GameObject go, string assetTag, List<string> issues, ref int missingCount, ref int meshColCount)
        {
            foreach (var tr in go.GetComponentsInChildren<Transform>(true))
            {
                int miss = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(tr.gameObject);
                if (miss > 0)
                {
                    missingCount += miss;
                    issues.Add($"[Missing Script ×{miss}] {assetTag} -> {GetPath(tr)}");
                }
                if (tr.GetComponent<MeshCollider>() != null)
                {
                    meshColCount++;
                    issues.Add($"[违规 MeshCollider] {assetTag} -> {GetPath(tr)}");
                }
            }
        }

        static int RemoveMissingRecursive(GameObject root)
        {
            int removed = 0;
            foreach (var tr in root.GetComponentsInChildren<Transform>(true))
                removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(tr.gameObject);
            return removed;
        }

        static string GetPath(Transform t)
        {
            string p = t.name;
            while (t.parent != null)
            {
                t = t.parent;
                p = t.name + "/" + p;
            }
            return p;
        }
    }
}
