using System.Collections.Generic;
using UnityEngine;

namespace Battlefield3D.Core
{
    /// <summary>
    /// FPS Sample 的材质是自定义管线，内置管线会显示成洋红。
    /// 这里按部件名套上内置 Standard，只保留能在当前工程里看见的贴图。
    /// </summary>
    public static class FpsSampleLook
    {
        static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();

        public static bool IsSampleCharacter(string resourceId)
        {
            return resourceId == "terraformer" || resourceId == "robot";
        }

        public static void ApplyCharacter(GameObject model)
        {
            if (!model) return;
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (!r) continue;
                string n = r.gameObject.name;
                if (IsHiddenPart(n))
                {
                    r.enabled = false;
                    continue;
                }
                var src = r.sharedMaterials;
                if (src == null || src.Length == 0)
                {
                    r.sharedMaterial = CharacterMat(n, n);
                    continue;
                }
                var dst = new Material[src.Length];
                for (int m = 0; m < src.Length; m++)
                {
                    string matName = src[m] ? src[m].name : n;
                    dst[m] = CharacterMat(matName, n);
                }
                r.sharedMaterials = dst;
            }
        }

        public static void ApplyWeapon(GameObject model, string weaponId)
        {
            if (!model) return;
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (!r) continue;
                var src = r.sharedMaterials;
                if (src == null || src.Length == 0)
                {
                    r.sharedMaterial = WeaponMat(weaponId, r.gameObject.name, r.gameObject.name);
                    continue;
                }
                var dst = new Material[src.Length];
                for (int m = 0; m < src.Length; m++)
                {
                    string matName = src[m] ? src[m].name : r.gameObject.name;
                    dst[m] = WeaponMat(weaponId, matName, r.gameObject.name);
                }
                r.sharedMaterials = dst;
            }
        }

        static bool IsHiddenPart(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            return name.IndexOf("Firstperson", System.StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("FirstPerson", System.StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("LOD1", System.StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("LOD2", System.StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("LOD3", System.StringComparison.OrdinalIgnoreCase) >= 0
                || name.IndexOf("Weapon", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static Material CharacterMat(string materialName, string objectName)
        {
            string key = ((materialName ?? "") + " " + (objectName ?? "")).ToLowerInvariant();
            bool robot = key.Contains("robot");
            string tex;
            Color tint = Color.white;
            float smooth = 0.18f;
            float metal = 0.05f;
            if (key.Contains("eye"))
            {
                tex = robot ? "Robot_A_Eye_Diffuse" : "Terraformer_A_Eye_Albedo";
                smooth = 0.45f;
            }
            else if (key.Contains("teeth") || key.Contains("tooth"))
                tex = "Terraformer_A_Teeth_Albedo";
            else if (key.Contains("hair"))
                tex = "Terraformer_A_Hair_Albedo";
            else if (key.Contains("helmet"))
            {
                tex = "Terraformer_A_Helmet_Albedo";
                metal = 0.35f;
                smooth = 0.28f;
            }
            else if (key.Contains("backpack") || key.Contains("pack"))
            {
                tex = "Terraformer_A_Backpack_Albedo";
                metal = 0.2f;
            }
            else if (key.Contains("head") || key.Contains("face"))
                tex = robot ? "Robot_A_Head_Diffuse" : "Terraformer_A_Head_Albedo";
            else if (robot)
            {
                tex = "Robot_A_Body_Diffuse";
                metal = 0.45f;
                smooth = 0.32f;
            }
            else
                tex = "Terraformer_A_Body_Albedo";

            if (key.Contains("eye") && robot) tint = Color.white;
            return Lit("char:" + tex + ":" + smooth.ToString("0.00"), "Characters/FpsTex/" + tex, tint, smooth, metal, false);
        }

        static Material WeaponMat(string weaponId, string materialName, string objectName)
        {
            string key = ((materialName ?? "") + " " + (objectName ?? "")).ToLowerInvariant();
            if (weaponId == "fps_cannon")
                return Lit("gun:robot", "Guns/FpsSample/Robot_Weapon_A_Diffuse", Color.white, 0.2f, 0.2f, false, true);

            if (key.Contains("glass"))
                return Lit("gun:glass", "Guns/FpsSample/Terraformer_Weapon_A_Glass_A_BaseColor_A", new Color(0.75f, 0.9f, 1f, 0.18f), 0.2f, 0f, true, true);
            if (key.Contains("liquid"))
                return Lit("gun:liquid", "Guns/FpsSample/Terraformer_Weapon_A_Liquids_A_BaseColor_A", new Color(0.35f, 1f, 0.55f, 1f), 0.2f, 0f, false, true);
            if (key.Contains("container"))
                return Lit("gun:container", "Guns/FpsSample/Terraformer_Weapon_A_Container_A_BaseColor_A", Color.white, 0.2f, 0f, false, true);
            return Lit("gun:body", "Guns/FpsSample/Terraformer_Weapon_A_BaseColor_A", Color.white, 0.2f, 0f, false, true);
        }

        static Material Lit(string cacheKey, string resourcePath, Color tint, float smooth, float metal, bool transparent, bool unlit = false)
        {
            if (Mats.TryGetValue(cacheKey, out var existing) && existing)
            {
                if (!existing.mainTexture)
                {
                    var again = Resources.Load<Texture2D>(resourcePath);
                    if (again) existing.mainTexture = again;
                }
                return existing;
            }
            Shader sh;
            if (unlit && transparent)
                sh = Shader.Find("Unlit/Transparent") ?? Shader.Find("Sprites/Default") ?? Shader.Find("Standard");
            else if (unlit)
                sh = Shader.Find("Unlit/Texture") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Diffuse");
            else
                sh = Shader.Find("Standard") ?? Shader.Find("Diffuse");
            var mat = new Material(sh) { name = cacheKey, color = tint };
            var tex = Resources.Load<Texture2D>(resourcePath);
            if (tex) mat.mainTexture = tex;
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smooth);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smooth);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metal);
            if (transparent)
            {
                mat.SetFloat("_Mode", 3f);
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.EnableKeyword("_ALPHABLEND_ON");
                mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.renderQueue = 3000;
            }
            Mats[cacheKey] = mat;
            return mat;
        }
    }
}
