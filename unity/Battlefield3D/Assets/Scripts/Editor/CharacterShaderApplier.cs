using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Battlefield3D.EditorTools
{
    public static class CharacterShaderApplier
    {
        const string ShaderName = "Battlefield3D/AnimeCharacterToon";

        [MenuItem("Tools/Characters/Apply Anime Toon Shader")]
        public static void ApplySelection()
        {
            var shader = Shader.Find(ShaderName);
            if (!shader)
            {
                Debug.LogError("找不到 " + ShaderName + "。确认 AnimeCharacterToon.shader 已导入。");
                return;
            }

            var materials = new HashSet<Material>();
            var renderers = new List<Renderer>();
            foreach (var obj in Selection.objects)
            {
                if (obj is Material mat)
                    materials.Add(mat);
                if (obj is GameObject go)
                    renderers.AddRange(go.GetComponentsInChildren<Renderer>(true));
            }

            int replaced = 0;
            var swapped = new Dictionary<Material, Material>();
            foreach (var src in materials)
            {
                var next = MakeToon(src, shader);
                if (next != null)
                {
                    swapped[src] = next;
                    replaced++;
                }
            }

            foreach (var renderer in renderers)
            {
                var slots = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < slots.Length; i++)
                {
                    var src = slots[i];
                    if (!src || src.shader == shader) continue;
                    if (!swapped.TryGetValue(src, out var next))
                    {
                        next = MakeToon(src, shader);
                        if (next == null) continue;
                        swapped[src] = next;
                        replaced++;
                    }
                    slots[i] = next;
                    changed = true;
                }
                if (!changed) continue;
                Undo.RecordObject(renderer, "Apply Anime Toon");
                renderer.sharedMaterials = slots;
                EditorUtility.SetDirty(renderer);
            }

            AssetDatabase.SaveAssets();
            Debug.Log(replaced > 0
                ? "已替换 " + replaced + " 个材质为二次元卡通着色，原颜色贴图已保留。"
                : "没有可替换的材质。请在场景或 Project 里选中角色模型或材质球。");
        }

        [MenuItem("Tools/Characters/Apply Anime Toon To Hero01")]
        public static void ApplyHero()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Characters/Hero01/Hero01_Prefab.prefab");
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Characters/Hero01/Hero01.mat");
            var list = new List<Object>();
            if (prefab) list.Add(prefab);
            if (mat) list.Add(mat);
            if (list.Count == 0)
            {
                Debug.LogError("找不到 Hero01 预制体或材质。");
                return;
            }
            Selection.objects = list.ToArray();
            ApplySelection();
        }

        static Material MakeToon(Material src, Shader shader)
        {
            if (!src || src.shader == shader) return src && src.shader == shader ? src : null;

            Texture tex = null;
            if (src.HasProperty("_BaseMap")) tex = src.GetTexture("_BaseMap");
            if (!tex && src.HasProperty("_MainTex")) tex = src.GetTexture("_MainTex");
            if (!tex) tex = src.mainTexture;

            Color tint = Color.white;
            if (src.HasProperty("_BaseColor")) tint = src.GetColor("_BaseColor");
            else if (src.HasProperty("_Color")) tint = src.GetColor("_Color");

            string folder = "Assets/Characters/Toon";
            string assetPath = AssetDatabase.GetAssetPath(src);
            if (!string.IsNullOrEmpty(assetPath) && assetPath.EndsWith(".mat"))
                folder = Path.GetDirectoryName(assetPath).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(folder))
            {
                if (!AssetDatabase.IsValidFolder("Assets/Characters"))
                    AssetDatabase.CreateFolder("Assets", "Characters");
                if (!AssetDatabase.IsValidFolder("Assets/Characters/Toon"))
                    AssetDatabase.CreateFolder("Assets/Characters", "Toon");
                folder = "Assets/Characters/Toon";
            }

            string path = folder + "/" + src.name + "_Toon.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            var mat = existing ? existing : new Material(shader);
            mat.shader = shader;
            mat.SetTexture("_MainTex", tex);
            mat.SetTexture("_BaseMap", tex ? tex : Texture2D.whiteTexture);
            mat.SetColor("_BaseColor", tint);
            mat.SetColor("_Color", Color.white);
            mat.SetColor("_ShadowColor", new Color(0.78f, 0.66f, 0.70f, 1f));
            mat.SetFloat("_ShadowSmoothness", 0.12f);
            mat.SetColor("_RimColor", new Color(1f, 0.94f, 0.82f, 1f));
            mat.SetFloat("_RimPower", 3.2f);
            mat.SetFloat("_RimIntensity", 0.42f);
            mat.SetFloat("_OutlineWidth", src.name.ToLowerInvariant().Contains("face") ? 0.0007f : 0.0022f);
            mat.SetColor("_OutlineColor", new Color(0.24f, 0.15f, 0.13f, 1f));
            mat.SetFloat("_OutlineFadeDistance", 26f);
            mat.SetFloat("_SpecularStep", 0.92f);
            mat.SetFloat("_SpecularIntensity", 0.04f);

            if (existing)
                EditorUtility.SetDirty(mat);
            else
                AssetDatabase.CreateAsset(mat, path);
            return mat;
        }
    }
}
