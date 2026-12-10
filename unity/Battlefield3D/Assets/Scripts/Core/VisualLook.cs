using System;
using UnityEngine;
using UnityEngine.Rendering;

/* Procedural materials, sky and shadow settings. The match stays in C++; this only raises how it looks. */
public static class VisualLook
{
    static Material ground, concrete, cover, wood, sand, metal, skin, gunMetal, gunDark, gunWood;
    static Material sky;
    static Camera activeCam;
    static Light activeSun;
    static bool ready;
    static bool subscribedSettings;

    public static void Apply(Camera cam, Light sun)
    {
        Ensure();
        activeCam = cam;
        activeSun = sun;

        if (!subscribedSettings && Battlefield3D.Core.GameSettingsManager.Instance)
        {
            subscribedSettings = true;
            Battlefield3D.Core.GameSettingsManager.Instance.OnSettingsChanged -= RefreshQualityTier;
            Battlefield3D.Core.GameSettingsManager.Instance.OnSettingsChanged += RefreshQualityTier;
        }
        RefreshQualityTier();

        cam.clearFlags = CameraClearFlags.Skybox;

        bool port = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "SaltlineTerminal";
        bool town = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "TownMap_Whitebox";
        if (port)
        {
            RenderSettings.skybox = sky;
            if (sky)
            {
                sky.SetFloat("_Exposure", 0.72f);
                sky.SetFloat("_AtmosphereThickness", 1.35f);
                sky.SetFloat("_SunSize", 0.02f);
                sky.SetColor("_SkyTint", new Color(0.42f, 0.46f, 0.50f));
                sky.SetColor("_GroundColor", new Color(0.20f, 0.21f, 0.22f));
            }
            sun.transform.rotation = Quaternion.Euler(16f, -58f, 0f);
            sun.color = new Color(1f, 0.74f, 0.50f);
            sun.intensity = 0.95f;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.32f, 0.36f, 0.40f);
            RenderSettings.ambientEquatorColor = new Color(0.24f, 0.25f, 0.26f);
            RenderSettings.ambientGroundColor = new Color(0.08f, 0.08f, 0.08f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 1.15f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.52f, 0.56f, 0.60f);
            RenderSettings.fogDensity = 0.010f;
            DynamicGI.UpdateEnvironment();
            RefreshQualityTier();
            sun.shadowStrength = 0.82f;
            sun.shadowBias = 0.04f;
            sun.shadowNormalBias = 0.3f;
            return;
        }
        RenderSettings.skybox = sky;
        if (town)
        {
            // 场景里生成器自带的 Sun 会与运行时太阳叠加成双重光照，只保留运行时这一盏主光
            foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l != sun && l.type == LightType.Directional && l.shadows != LightShadows.None)
                    l.enabled = false;

            if (sky)
            {
                sky.SetFloat("_Exposure", 1.15f);
                sky.SetFloat("_AtmosphereThickness", 0.95f);
                sky.SetFloat("_SunSize", 0.035f);
                sky.SetColor("_SkyTint", new Color(0.50f, 0.52f, 0.56f));
                sky.SetColor("_GroundColor", new Color(0.36f, 0.35f, 0.33f));
            }
            // 午后晴天：暖色直射光 + 天空蓝/地面褐的三色环境光（替代平板单色环境光）+ 远景大气雾
            sun.transform.rotation = Quaternion.Euler(42f, -38f, 0f);
            sun.color = new Color(1f, 0.93f, 0.82f);
            sun.intensity = 1.3f;
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.44f, 0.54f, 0.68f);
            RenderSettings.ambientEquatorColor = new Color(0.40f, 0.41f, 0.40f);
            RenderSettings.ambientGroundColor = new Color(0.20f, 0.18f, 0.15f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 0.75f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.70f, 0.77f, 0.84f);
            RenderSettings.fogDensity = 0.0021f;
        }
        else
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.72f, 0.84f);
            RenderSettings.ambientEquatorColor = new Color(0.48f, 0.46f, 0.40f);
            RenderSettings.ambientGroundColor = new Color(0.22f, 0.20f, 0.16f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.67f, 0.73f, 0.78f);
            RenderSettings.fogStartDistance = 35f;
            RenderSettings.fogEndDistance = 190f;
            sun.color = new Color(1f, 0.93f, 0.80f);
            sun.intensity = 1.35f;
        }
        DynamicGI.UpdateEnvironment();
        RefreshQualityTier();
        sun.shadowStrength = town ? 0.88f : 0.72f;
        sun.shadowBias = 0.04f;
        sun.shadowNormalBias = 0.3f;
    }

    /// <summary>
    /// 按玩家画质设置 (0=低 / 1=中 / 2=高) 与平台动态分级阴影级联、距离、MSAA 与 HDR，
    /// 避免在移动端或中低画质下强制 4 级联 VeryHigh 160m 阴影把建筑渲染 4~5 遍。
    /// </summary>
    public static void RefreshQualityTier()
    {
        var gsm = Battlefield3D.Core.GameSettingsManager.Instance;
        if (gsm && !subscribedSettings)
        {
            subscribedSettings = true;
            gsm.OnSettingsChanged -= RefreshQualityTier;
            gsm.OnSettingsChanged += RefreshQualityTier;
        }

        bool mobile = Application.isMobilePlatform;
        int tier = gsm ? gsm.QualityLevel : (mobile ? 1 : 2); // 0=低, 1=中, 2=高
        int maxQ = QualitySettings.names.Length - 1;
        if (maxQ >= 0)
        {
            int qIdx = tier == 0 ? Mathf.Min(1, maxQ) : (tier == 1 ? Mathf.Max(2, maxQ - 2) : maxQ);
            if (QualitySettings.GetQualityLevel() != qIdx)
                QualitySettings.SetQualityLevel(qIdx, false);
        }

        if (tier <= 0)
        {
            QualitySettings.antiAliasing = 0;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
            QualitySettings.shadows = mobile ? ShadowQuality.Disable : ShadowQuality.HardOnly;
            QualitySettings.shadowResolution = ShadowResolution.Low;
            QualitySettings.shadowDistance = mobile ? 0f : 38f;
            QualitySettings.shadowCascades = 1;
            QualitySettings.pixelLightCount = 0;
            QualitySettings.lodBias = 0.7f;
        }
        else if (tier == 1)
        {
            QualitySettings.antiAliasing = 2;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
            QualitySettings.shadows = mobile ? ShadowQuality.HardOnly : ShadowQuality.All;
            QualitySettings.shadowResolution = ShadowResolution.Medium;
            QualitySettings.shadowDistance = mobile ? 50f : 85f;
            QualitySettings.shadowCascades = mobile ? 1 : 2;
            QualitySettings.pixelLightCount = 1;
            QualitySettings.lodBias = 1.15f;
        }
        else
        {
            QualitySettings.antiAliasing = mobile ? 2 : 4;
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = mobile ? ShadowResolution.High : ShadowResolution.VeryHigh;
            QualitySettings.shadowDistance = mobile ? 80f : 135f;
            QualitySettings.shadowCascades = mobile ? 2 : 4;
            QualitySettings.pixelLightCount = mobile ? 1 : 2;
            QualitySettings.lodBias = 1.6f;
        }

        if (activeCam)
        {
            activeCam.allowMSAA = tier >= 1;
            activeCam.allowHDR = !mobile && tier >= 2;
        }
        if (activeSun)
        {
            activeSun.shadows = tier <= 0
                ? (mobile ? LightShadows.None : LightShadows.Hard)
                : (tier == 1 && mobile ? LightShadows.Hard : LightShadows.Soft);
        }
    }

    public static void PaintGround(GameObject go)
    {
        Ensure();
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = ground;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = true;
        var block = new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        block.SetVector("_MainTex_ST", new Vector4(48f, 48f, 0f, 0f));
        block.SetVector("_BumpMap_ST", new Vector4(48f, 48f, 0f, 0f));
        r.SetPropertyBlock(block);
    }

    public static void PaintSolid(GameObject go, int kind, Vector3 worldSize)
    {
        Ensure();
        Material src = concrete;
        switch (kind)
        {
            case Bf.SolidCover: src = cover; break;
            case Bf.SolidProp: src = wood; break;
            case Bf.SolidSand: src = sand; break;
            case Bf.SolidMetal: src = metal; break;
            case Bf.SolidFence: src = concrete; break;
            case Bf.SolidBldg: src = concrete; break;
        }
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = src;
        r.shadowCastingMode = ShadowCastingMode.On;
        r.receiveShadows = true;
        float tx = Mathf.Max(0.6f, worldSize.x / 1.6f);
        float ty = Mathf.Max(0.6f, worldSize.y / 1.6f);
        var block = new MaterialPropertyBlock();
        r.GetPropertyBlock(block);
        block.SetVector("_MainTex_ST", new Vector4(tx, ty, 0f, 0f));
        block.SetVector("_BumpMap_ST", new Vector4(tx, ty, 0f, 0f));
        r.SetPropertyBlock(block);
    }

    public static Material Cloth(Color tint)
    {
        Ensure();
        var m = new Material(concrete);
        m.color = tint;
        m.SetFloat("_Metallic", 0.02f);
        m.SetFloat("_Glossiness", 0.18f);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.18f);
        return m;
    }

    public static Material Skin() { Ensure(); return skin; }
    public static Material GunMetal() { Ensure(); return gunMetal; }
    public static Material GunDark() { Ensure(); return gunDark; }
    public static Material GunWood() { Ensure(); return gunWood; }

    public static Material Unlit(Color c)
    {
        var shader = Shader.Find("Unlit/Color");
        if (!shader) shader = Shader.Find("Sprites/Default");
        var m = new Material(shader);
        m.color = c;
        return m;
    }

    static void Ensure()
    {
        if (ready) return;
        ready = true;
        var shader = Shader.Find("Standard");
        if (!shader) shader = Shader.Find("Diffuse");

        var gH = Field(256, (x, y) =>
        {
            float n = Fbm(x * 0.04f, y * 0.04f, 4);
            float p = Fbm(x * 0.15f, y * 0.15f, 2);
            Color dirt = new Color(0.38f, 0.34f, 0.22f);
            Color grass = new Color(0.30f, 0.36f, 0.20f);
            Color dry = Color.Lerp(dirt, grass, Mathf.Clamp01(n));
            return dry * (0.82f + p * 0.28f);
        });
        ground = Lit(shader, gH, 0f, 0.08f);

        concrete = Lit(shader, Field(256, (x, y) =>
        {
            float n = Fbm(x * 0.08f, y * 0.08f, 3);
            float crack = Mathf.Abs(Mathf.Sin(x * 0.17f + n * 4f) * Mathf.Sin(y * 0.13f));
            Color baseC = new Color(0.55f, 0.52f, 0.46f);
            if (crack < 0.08f) baseC *= 0.72f;
            return baseC * (0.86f + n * 0.22f);
        }), 0.04f, 0.22f);

        cover = Lit(shader, Field(128, (x, y) =>
        {
            float n = Fbm(x * 0.1f, y * 0.1f, 2);
            return new Color(0.48f, 0.45f, 0.38f) * (0.85f + n * 0.25f);
        }), 0.02f, 0.16f);

        wood = Lit(shader, Field(128, (x, y) =>
        {
            float grain = 0.75f + 0.25f * Mathf.Sin(y * 0.45f + Fbm(x * 0.05f, y * 0.02f, 2) * 3f);
            return new Color(0.42f, 0.28f, 0.14f) * grain;
        }), 0f, 0.2f);

        sand = Lit(shader, Field(128, (x, y) =>
        {
            float n = Fbm(x * 0.12f, y * 0.12f, 3);
            return new Color(0.62f, 0.54f, 0.34f) * (0.88f + n * 0.2f);
        }), 0f, 0.08f);

        metal = Lit(shader, Field(128, (x, y) =>
        {
            float n = Fbm(x * 0.2f, y * 0.05f, 2);
            float rust = n > 0.62f ? 0.35f : 0f;
            return Color.Lerp(new Color(0.34f, 0.32f, 0.30f), new Color(0.45f, 0.28f, 0.16f), rust);
        }), 0.72f, 0.48f);

        skin = Lit(shader, Field(32, (x, y) => new Color(0.72f, 0.56f, 0.44f)), 0f, 0.28f);
        gunMetal = Lit(shader, Field(32, (x, y) => new Color(0.22f, 0.23f, 0.25f)), 0.85f, 0.62f);
        gunDark = Lit(shader, Field(32, (x, y) => new Color(0.08f, 0.08f, 0.09f)), 0.7f, 0.45f);
        gunWood = Lit(shader, Field(32, (x, y) => new Color(0.28f, 0.16f, 0.08f)), 0f, 0.22f);

        var skyShader = Shader.Find("Skybox/Procedural");
        if (skyShader)
        {
            sky = new Material(skyShader);
            sky.SetFloat("_SunSize", 0.04f);
            sky.SetFloat("_SunSizeConvergence", 5f);
            sky.SetFloat("_AtmosphereThickness", 0.9f);
            sky.SetColor("_SkyTint", new Color(0.45f, 0.56f, 0.74f));
            sky.SetColor("_GroundColor", new Color(0.28f, 0.26f, 0.20f));
            sky.SetFloat("_Exposure", 1.25f);
        }
    }

    static readonly System.Collections.Generic.Dictionary<string, Material> named =
        new System.Collections.Generic.Dictionary<string, Material>();

    public class MtlMaps
    {
        public string albedo, normal, packed;
        public bool arm;
        public bool glass;
    }

    public static Material FromMaps(string raw, MtlMaps maps)
    {
        if (maps == null || string.IsNullOrEmpty(maps.albedo) || !System.IO.File.Exists(maps.albedo))
            return ByName(raw);
        Ensure();
        bool glass = maps.glass;
        var shader = Shader.Find(glass ? "Bf/LifeGlass" : "Bf/Life");
        if (!shader) shader = Shader.Find(glass ? "Standard" : "Standard");
        var m = new Material(shader);
        m.name = string.IsNullOrEmpty(raw) ? "map" : raw;
        var diff = LoadImageFile(maps.albedo, false);
        if (!diff) return ByName(raw);
        m.mainTexture = diff;
        m.color = glass ? new Color(1f, 1f, 1f, 0.45f) : Color.white;
        var nor = !string.IsNullOrEmpty(maps.normal) && System.IO.File.Exists(maps.normal)
            ? LoadImageFile(maps.normal, true) : null;
        var pack = !string.IsNullOrEmpty(maps.packed) && System.IO.File.Exists(maps.packed)
            ? LoadImageFile(maps.packed, true) : null;
        if (!glass && nor && m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", nor);
        if (!glass && pack && m.HasProperty("_Rough")) m.SetTexture("_Rough", pack);
        if (m.HasProperty("_UseMaps")) m.SetFloat("_UseMaps", (!glass && nor && pack) ? 1f : 0f);
        if (m.HasProperty("_ArmPack")) m.SetFloat("_ArmPack", maps.arm ? 1f : 0f);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        if (glass && m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.85f);
        return m;
    }

    public static Material ByName(string raw)
    {
        Ensure();
        string n = string.IsNullOrEmpty(raw) ? "" : raw.ToLowerInvariant();
        string key = "plaster";
        if (n.Contains("floortile")) key = "floortile";
        else if (n.Contains("wallpaper")) key = "wallpaper";
        else if (n.Contains("ceiling")) key = "ceiling";
        else if (n.Contains("glass")) key = "glass";
        else if (n.Contains("brick")) key = "brick";
        else if (n.Contains("wood")) key = "wood";
        else if (n.Contains("asphalt")) key = "asphalt";
        else if (n.Contains("metal")) key = "metal";
        else if (n.Contains("leaf")) key = "leaf";
        else if (n.Contains("tile")) key = "tile";
        else if (n.Contains("concrete")) key = "concrete";
        else if (n.Contains("dark")) key = "dark";
        else if (n.Contains("trunk")) key = "trunk";
        Material m;
        if (named.TryGetValue(key, out m) && m) return m;
        m = NamedMat(key);
        named[key] = m;
        return m;
    }

    static Texture2D LoadImageFile(string path, bool linear)
    {
        if (!System.IO.File.Exists(path)) return null;
        var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear);
        if (!tex.LoadImage(System.IO.File.ReadAllBytes(path))) return null;
        tex.wrapMode = TextureWrapMode.Repeat;
        tex.filterMode = FilterMode.Trilinear;
        tex.anisoLevel = 16;
        tex.Apply(true);
        return tex;
    }

    static bool TryPbr(Material m, string key)
    {
        string dir = System.IO.Path.Combine(Application.dataPath, "Art/PBR");
        string fileKey = key == "ceiling" ? "wallpaper" : key;
        var diff = LoadImageFile(System.IO.Path.Combine(dir, fileKey + "_diff.jpg"), false);
        if (!diff) return false;
        var nor = LoadImageFile(System.IO.Path.Combine(dir, fileKey + "_nor.jpg"), true);
        var rough = LoadImageFile(System.IO.Path.Combine(dir, fileKey + "_rough.jpg"), true);
        m.mainTexture = diff;
        if (nor && m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", nor);
        if (rough && m.HasProperty("_Rough")) m.SetTexture("_Rough", rough);
        var ao = LoadImageFile(System.IO.Path.Combine(dir, fileKey + "_ao.jpg"), true);
        if (ao && m.HasProperty("_Occlusion"))
        {
            m.SetTexture("_Occlusion", ao);
            if (m.HasProperty("_UseAo")) m.SetFloat("_UseAo", 1f);
        }
        if (m.HasProperty("_UseMaps")) m.SetFloat("_UseMaps", (nor && rough) ? 1f : 0f);
        Vector2 tile = Vector2.one;
        switch (key)
        {
            case "brick": tile = new Vector2(1.4f, 1.4f); break;
            case "plaster": tile = new Vector2(0.85f, 0.85f); break;
            case "asphalt": tile = new Vector2(0.28f, 0.28f); break;
            case "tile": tile = new Vector2(1.5f, 1.5f); break;
            case "floortile": tile = new Vector2(0.55f, 0.55f); break;
            case "wallpaper": tile = new Vector2(0.5f, 0.5f); break;
            case "ceiling": tile = new Vector2(0.22f, 0.22f); break;
            case "wood": tile = new Vector2(1.8f, 1.8f); break;
            case "concrete": tile = new Vector2(0.7f, 0.7f); break;
            case "metal": tile = new Vector2(2.2f, 2.2f); break;
        }
        m.mainTextureScale = tile;
        if (m.HasProperty("_BumpMap")) m.SetTextureScale("_BumpMap", tile);
        if (m.HasProperty("_Rough")) m.SetTextureScale("_Rough", tile);
        m.color = Color.white;
        return true;
    }

    static Material treeTrunk, treeBranch, treeLeaf;

    public static void ApplyScannedTree(Renderer[] renderers)
    {
        Ensure();
        if (!treeTrunk) treeTrunk = TreeMat("island_tree_02");
        if (!treeBranch) treeBranch = TreeMat("island_tree_02_branches");
        if (!treeLeaf) treeLeaf = TreeMat("island_tree_02_leaves");
        if (!treeTrunk) return;
        foreach (var r in renderers)
        {
            var src = r.sharedMaterials;
            var dst = new Material[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                string n = src[i] ? src[i].name.ToLowerInvariant() : "";
                if (n.Contains("leaf")) dst[i] = treeLeaf ? treeLeaf : treeTrunk;
                else if (n.Contains("branch")) dst[i] = treeBranch ? treeBranch : treeTrunk;
                else dst[i] = treeTrunk;
            }
            r.sharedMaterials = dst;
        }
    }

    static Material TreeMat(string prefix)
    {
        var shader = Shader.Find("Bf/Life");
        if (!shader) return null;
        string dir = System.IO.Path.Combine(Application.dataPath, "Art/TreeSource/textures");
        var diff = LoadImageFile(System.IO.Path.Combine(dir, prefix + "_diff_2k.jpg"), false);
        if (!diff) return null;
        var nor = LoadImageFile(System.IO.Path.Combine(dir, prefix + "_nor_gl_2k.jpg"), true);
        var arm = LoadImageFile(System.IO.Path.Combine(dir, prefix + "_arm_2k.jpg"), true);
        var m = new Material(shader);
        m.name = prefix;
        m.mainTexture = diff;
        m.color = Color.white;
        if (nor && m.HasProperty("_BumpMap")) m.SetTexture("_BumpMap", nor);
        if (arm && m.HasProperty("_Rough")) m.SetTexture("_Rough", arm);
        if (m.HasProperty("_UseMaps")) m.SetFloat("_UseMaps", (nor && arm) ? 1f : 0f);
        if (m.HasProperty("_ArmPack")) m.SetFloat("_ArmPack", arm ? 1f : 0f);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        m.enableInstancing = true;
        return m;
    }

    static Material NamedMat(string key)
    {
        var shader = Shader.Find(key == "glass" ? "Bf/LifeGlass" : "Bf/Life");
        if (!shader) shader = Shader.Find("Standard");
        var m = new Material(shader);
        if (key != "glass" && key != "leaf" && key != "trunk" && key != "dark" && TryPbr(m, key))
        {
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", key == "metal" ? 0.7f : 0f);
            return m;
        }
        Color c = new Color(0.72f, 0.66f, 0.56f);
        float metal = 0f, gloss = 0.18f;
        TextureSet tex = default(TextureSet);
        bool hasTex = true;
        switch (key)
        {
            case "brick":
                c = Color.white;
                tex = Field(128, (x, y) => {
                    int bx = x % 32, by = (y + ((x / 32) % 2) * 8) % 20;
                    bool mortar = bx < 2 || by < 2;
                    return mortar ? new Color(0.62f, 0.58f, 0.52f) : new Color(0.58f, 0.32f, 0.22f) * (0.9f + 0.15f * Hash(x / 4, y / 4));
                });
                gloss = 0.12f;
                break;
            case "wood":
                c = Color.white;
                tex = Field(128, (x, y) => new Color(0.48f, 0.31f, 0.16f) * (0.8f + 0.25f * Mathf.Sin(y * 0.45f)));
                gloss = 0.22f;
                break;
            case "asphalt":
                c = Color.white;
                tex = Field(128, (x, y) => new Color(0.16f, 0.16f, 0.17f) * (0.85f + Fbm(x * 0.08f, y * 0.08f, 3) * 0.3f));
                gloss = 0.08f;
                break;
            case "metal":
                c = new Color(0.45f, 0.47f, 0.5f); hasTex = false; metal = 0.75f; gloss = 0.55f; break;
            case "leaf":
                c = new Color(0.24f, 0.42f, 0.18f); hasTex = false; gloss = 0.12f; break;
            case "tile":
                c = new Color(0.62f, 0.28f, 0.18f); hasTex = false; gloss = 0.28f; break;
            case "concrete":
                c = Color.white; tex = concrete ? new TextureSet() : Field(64, (x, y) => new Color(0.55f, 0.53f, 0.48f));
                if (concrete && concrete.mainTexture) { m.mainTexture = concrete.mainTexture; hasTex = false; }
                gloss = 0.16f; break;
            case "dark":
                c = new Color(0.07f, 0.07f, 0.08f); hasTex = false; gloss = 0.35f; metal = 0.2f; break;
            case "trunk":
                c = new Color(0.32f, 0.2f, 0.1f); hasTex = false; gloss = 0.12f; break;
            case "glass":
                c = new Color(0.65f, 0.78f, 0.86f, 0.35f); hasTex = false; gloss = 0.85f; metal = 0.05f; break;
            default:
                c = Color.white;
                tex = Field(128, (x, y) => new Color(0.74f, 0.68f, 0.58f) * (0.9f + Fbm(x * 0.05f, y * 0.05f, 3) * 0.18f));
                gloss = 0.2f;
                break;
        }
        m.color = c;
        if (hasTex && tex.albedo)
        {
            m.mainTexture = tex.albedo;
            if (m.HasProperty("_BumpMap") && tex.normal)
            {
                m.SetTexture("_BumpMap", tex.normal);
                m.EnableKeyword("_NORMALMAP");
            }
        }
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", gloss);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", gloss);
        if (key == "glass")
        {
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.DisableKeyword("_ALPHATEST_ON");
            m.EnableKeyword("_ALPHABLEND_ON");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = 3000;
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }
        return m;
    }

    static Material Lit(Shader shader, TextureSet tex, float metallic, float gloss)
    {
        var m = new Material(shader);
        m.mainTexture = tex.albedo;
        if (m.HasProperty("_BumpMap") && tex.normal)
        {
            m.SetTexture("_BumpMap", tex.normal);
            m.EnableKeyword("_NORMALMAP");
        }
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Glossiness", gloss);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", gloss);
        return m;
    }

    struct TextureSet { public Texture2D albedo, normal; }

    static TextureSet Field(int n, Func<int, int, Color> fn)
    {
        var albedo = new Texture2D(n, n, TextureFormat.RGB24, true);
        var heights = new float[n * n];
        var cols = new Color[n * n];
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            Color c = fn(x, y);
            cols[y * n + x] = c;
            heights[y * n + x] = c.grayscale;
        }
        albedo.SetPixels(cols);
        albedo.wrapMode = TextureWrapMode.Repeat;
        albedo.filterMode = FilterMode.Trilinear;
        albedo.anisoLevel = 8;
        albedo.Apply(true);

        var normal = new Texture2D(n, n, TextureFormat.RGB24, true);
        var npx = new Color[n * n];
        float str = 2.2f;
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            float l = heights[y * n + (x - 1 + n) % n];
            float r = heights[y * n + (x + 1) % n];
            float d = heights[((y - 1 + n) % n) * n + x];
            float u = heights[((y + 1) % n) * n + x];
            Vector3 v = new Vector3((l - r) * str, (d - u) * str, 1f).normalized;
            npx[y * n + x] = new Color(v.x * 0.5f + 0.5f, v.y * 0.5f + 0.5f, v.z * 0.5f + 0.5f);
        }
        normal.SetPixels(npx);
        normal.wrapMode = TextureWrapMode.Repeat;
        normal.filterMode = FilterMode.Trilinear;
        normal.Apply(true);
        return new TextureSet { albedo = albedo, normal = normal };
    }

    static float Hash(int x, int y)
    {
        uint n = (uint)(x * 374761393 + y * 668265263);
        n = (n ^ (n >> 13)) * 1274126177u;
        return (n & 65535u) / 65535f;
    }

    static float Noise(float x, float y)
    {
        int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
        float fx = x - x0, fy = y - y0;
        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);
        float a = Hash(x0, y0), b = Hash(x0 + 1, y0);
        float c = Hash(x0, y0 + 1), d = Hash(x0 + 1, y0 + 1);
        return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
    }

    static float Fbm(float x, float y, int oct)
    {
        float a = 0f, w = 0.5f, s = 0f;
        for (int i = 0; i < oct; i++)
        {
            a += Noise(x, y) * w;
            s += w;
            x *= 2.1f; y *= 2.1f; w *= 0.5f;
        }
        return a / s;
    }
}

public class CameraGrade : MonoBehaviour
{
    Material mat;
    void OnEnable()
    {
        // 主场景 TownMap_Whitebox 与缺少着色器时直接自动禁用组件，避免每帧触发无作用的 OnRenderImage 全屏 Blit 带宽开销
        string sceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        if (sceneName == "TownMap_Whitebox" || sceneName == "SaltlineTerminal")
        {
            enabled = false;
            return;
        }
        var shader = Shader.Find("Hidden/BfGrade");
        if (shader) mat = new Material(shader);
        else enabled = false;
    }
    void OnRenderImage(RenderTexture src, RenderTexture dst)
    {
        if (!mat) Graphics.Blit(src, dst);
        else Graphics.Blit(src, dst, mat);
    }
}

public class SoldierAnim : MonoBehaviour
{
    public Transform legL, legR, armL, armR;
    Transform thighL, thighR, shinL, shinR;
    Transform armUL, armUR, foreL, foreR, handR, handL, spine2, hips;
    Quaternion thighL0, thighR0, shinL0, shinR0;
    Quaternion armUL0, armUR0, foreL0, foreR0, spine20, hips0;
    bool rigged;

    struct FingerJoint
    {
        public Transform bone;
        public Quaternion rest;
        public Vector3 axis;
        public float weight;
        public float limit;
    }
    FingerJoint[] fingers = System.Array.Empty<FingerJoint>();
    SkinnedMeshRenderer skinnedMesh;
    float lastFingerDeg = -999f;
    float lastThumbDeg = -999f;

    public bool IsVisible => !skinnedMesh || skinnedMesh.isVisible;
    public Transform RightHand => handR;
    public Transform LeftHand => handL;

    public void Bind()
    {
        var skin = GetComponentInChildren<SkinnedMeshRenderer>(true);
        skinnedMesh = skin;
        if (!skin) return;
        Transform Bone(string token, string exclude = null)
        {
            foreach (var b in skin.bones)
            {
                if (!b) continue;
                if (b.name.IndexOf(token, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (!string.IsNullOrEmpty(exclude) && b.name.IndexOf(exclude, System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                return b;
            }
            return null;
        }
        thighL = Bone("LeftUpLeg");
        thighR = Bone("RightUpLeg");
        shinL = Bone("LeftLeg", "UpLeg");
        shinR = Bone("RightLeg", "UpLeg");
        armUL = Bone("LeftArm", "ForeArm");
        armUR = Bone("RightArm", "ForeArm");
        foreL = Bone("LeftForeArm");
        foreR = Bone("RightForeArm");
        handR = Bone("RightHand", "Thumb");
        handL = Bone("LeftHand", "Thumb");
        spine2 = Bone("Spine2");
        if (!thighL || !thighR || !armUL || !armUR) return;
        thighL0 = thighL.localRotation;
        thighR0 = thighR.localRotation;
        if (shinL) shinL0 = shinL.localRotation;
        if (shinR) shinR0 = shinR.localRotation;
        armUL0 = armUL.localRotation;
        armUR0 = armUR.localRotation;
        if (foreL) foreL0 = foreL.localRotation;
        if (foreR) foreR0 = foreR.localRotation;
        if (spine2) spine20 = spine2.localRotation;
        hips = Bone("Hips");
        if (hips) hips0 = hips.localRotation;
        BindFingers(skin.bones);
        rigged = true;
    }

    // 绑定时为 T-Pose（掌心朝下），据此求出每节指骨“向掌心卷曲”的局部旋转轴
    void BindFingers(Transform[] bones)
    {
        var list = new System.Collections.Generic.List<FingerJoint>();
        foreach (var hand in new[] { handL, handR })
        {
            if (!hand) continue;
            string side = hand == handL ? "Left" : "Right";
            Transform index1 = null, pinky1 = null;
            foreach (var b in bones)
            {
                if (!b) continue;
                if (b.name.EndsWith(side + "HandIndex1")) index1 = b;
                else if (b.name.EndsWith(side + "HandPinky1")) pinky1 = b;
            }
            if (!index1 || !pinky1) continue;
            Vector3 palm = -hand.root.up;
            Vector3 lateral = (index1.position - pinky1.position).normalized;
            foreach (var b in bones)
            {
                if (!b || b.childCount == 0 || b.name.IndexOf(side + "Hand", System.StringComparison.Ordinal) < 0) continue;
                char last = b.name[b.name.Length - 1];
                if (last != '1' && last != '2' && last != '3') continue;
                bool thumb = b.name.Contains("Thumb");
                Vector3 along = (b.GetChild(0).position - b.position).normalized;
                Vector3 worldAxis;
                float limit = 180f;
                if (thumb)
                {
                    // 拇指静止时已部分朝向掌心，不能用"转向掌心"判断方向（会判反导致外翻）；
                    // 直接让拇指朝"掌心 + 小指侧"折叠，压在食指/中指上，并限制最大角度防止转过头
                    Vector3 target = (palm * 0.55f - lateral).normalized;
                    worldAxis = Vector3.Cross(along, target).normalized;
                    limit = Vector3.Angle(along, target) * (last == '1' ? 0.45f : 0.7f);
                }
                else
                {
                    worldAxis = lateral;
                    if (Vector3.Dot(Quaternion.AngleAxis(30f, worldAxis) * along, palm) < Vector3.Dot(along, palm))
                        worldAxis = -worldAxis;
                }
                if (worldAxis.sqrMagnitude < 0.5f) continue;
                list.Add(new FingerJoint
                {
                    bone = b,
                    rest = b.localRotation,
                    axis = b.InverseTransformDirection(worldAxis),
                    weight = thumb ? 0.45f : (last == '1' ? 0.9f : 1f),
                    limit = limit
                });
            }
        }
        fingers = list.ToArray();
    }

    // deg = 四指每节弯曲角，thumbDeg = 拇指每节弯曲角（默认随四指按比例）
    void CurlFingers(float deg, float thumbDeg = -1f)
    {
        if (Mathf.Abs(deg - lastFingerDeg) < 0.05f && Mathf.Abs(thumbDeg - lastThumbDeg) < 0.05f) return;
        lastFingerDeg = deg;
        lastThumbDeg = thumbDeg;
        for (int i = 0; i < fingers.Length; i++)
        {
            var f = fingers[i];
            bool thumb = f.weight < 0.5f;
            float a = thumb && thumbDeg >= 0f ? thumbDeg : deg * f.weight;
            a = Mathf.Min(a, f.limit);
            f.bone.localRotation = f.rest * Quaternion.AngleAxis(a, f.axis);
        }
    }

    public void Pose(float phase, bool dead, bool holstered = false, float speed = 0f)
    {
        if (dead) return;
        if (rigged)
        {
            // run: 0 = 慢走，1 = 冲刺；空手时步幅、屈膝、摆臂、屈肘与躯干扭转随之增大
            float run = holstered ? Mathf.InverseLerp(2.2f, 6.5f, speed) : 0f;
            // 双腿屈曲与是否持枪无关：跑得越快，后摆腿折得越深，支撑腿也保持微屈缓冲
            float legRun = Mathf.InverseLerp(1.2f, 6f, speed);
            float stride = Mathf.Sin(phase);
            float legAng = stride * Mathf.Lerp(24f, 40f, legRun);
            thighL.localRotation = thighL0 * Quaternion.Euler(legAng + legRun * 6f, 0f, 0f);
            thighR.localRotation = thighR0 * Quaternion.Euler(-legAng + legRun * 6f, 0f, 0f);
            float knee = Mathf.Lerp(34f, 98f, legRun);
            float baseKnee = Mathf.Lerp(6f, 24f, legRun);
            // 蹬离地面后小腿向后上方收起（后踢折叠），随后衔接前摆屈膝
            float liftL = Mathf.Max(0f, -Mathf.Sin(phase - 0.5f)) * legRun * 30f;
            float liftR = Mathf.Max(0f, Mathf.Sin(phase - 0.5f)) * legRun * 30f;
            // 本骨架小腿绕本地 X 轴负向旋转才是正常屈膝（脚跟向后上方）
            if (shinL) shinL.localRotation = shinL0 * Quaternion.Euler(-(Mathf.Max(0f, -stride) * knee + liftL + baseKnee), 0f, 0f);
            if (shinR) shinR.localRotation = shinR0 * Quaternion.Euler(-(Mathf.Max(0f, stride) * knee + liftR + baseKnee), 0f, 0f);
            if (hips) hips.localRotation = hips0 * Quaternion.Euler(0f, stride * Mathf.Lerp(2f, 9f, run), 0f);
            // 空手跑动：半握拳；持枪：握把
            CurlFingers(holstered ? 42f : 55f);

            // 先恢复 T-Pose 基准，再按是否收枪分别对齐双臂世界方向
            armUR.localRotation = armUR0;
            if (foreR) foreR.localRotation = foreR0;
            armUL.localRotation = armUL0;
            if (foreL) foreL.localRotation = foreL0;

            Transform root = transform;
            if (holstered)
            {
                // 收枪/空手：与双腿反相摆臂（左腿向前时右臂向前，杜绝顺拐）；跑动时肩部反向扭转、身体前倾、屈肘约 90°
                if (spine2) spine2.localRotation = spine20 * Quaternion.Euler(run * 9f, -stride * Mathf.Lerp(4f, 17f, run), 0f);
                float swingDeg = Mathf.Lerp(19f, 52f, run);
                float bend = Mathf.Lerp(12f, 92f, run);
                float lean = run * 0.55f;
                if (foreR && handR)
                {
                    float upper = stride * swingDeg * Mathf.Deg2Rad;
                    float fore = upper + (bend + Mathf.Max(0f, stride) * 18f * run) * Mathf.Deg2Rad;
                    AimBone(armUR, foreR, root.TransformDirection(new Vector3(0.14f + 0.08f * run, -Mathf.Cos(upper), Mathf.Sin(upper)).normalized));
                    AimBone(foreR, handR, root.TransformDirection(new Vector3(0.06f - lean * Mathf.Max(0f, stride), -Mathf.Cos(fore), Mathf.Sin(fore)).normalized));
                }
                if (foreL && handL)
                {
                    float upper = -stride * swingDeg * Mathf.Deg2Rad;
                    float fore = upper + (bend + Mathf.Max(0f, -stride) * 18f * run) * Mathf.Deg2Rad;
                    AimBone(armUL, foreL, root.TransformDirection(new Vector3(-0.14f - 0.08f * run, -Mathf.Cos(upper), Mathf.Sin(upper)).normalized));
                    AimBone(foreL, handL, root.TransformDirection(new Vector3(-0.06f + lean * Mathf.Max(0f, -stride), -Mathf.Cos(fore), Mathf.Sin(fore)).normalized));
                }
                return;
            }

            // 持枪状态：战术双手端枪姿势
            float bob = Mathf.Sin(phase * 2f) * 0.025f;
            if (spine2) spine2.localRotation = spine20 * Quaternion.Euler(4f, -10f, 0f);

            if (foreR && handR)
            {
                // 右大臂：向前下微收；右小臂：折向前方略向左（托住枪托与握把）
                AimBone(armUR, foreR, root.TransformDirection(new Vector3(0.18f, -0.58f + bob, 0.79f).normalized));
                AimBone(foreR, handR, root.TransformDirection(new Vector3(-0.24f, 0.24f + bob, 0.94f).normalized));
            }
            if (foreL && handL)
            {
                // 左大臂：向前下略内收；左小臂：跨胸向右前方折起（托住前护木）
                AimBone(armUL, foreL, root.TransformDirection(new Vector3(0.22f, -0.52f + bob, 0.82f).normalized));
                AimBone(foreL, handL, root.TransformDirection(new Vector3(0.64f, 0.26f + bob, 0.72f).normalized));
            }
            return;
        }
        if (!legL) return;
        float a = Mathf.Sin(phase) * 32f;
        legL.localRotation = Quaternion.Euler(a, 0f, 0f);
        legR.localRotation = Quaternion.Euler(-a, 0f, 0f);
        armL.localRotation = holstered ? Quaternion.Euler(-a * 0.6f, 0f, 0f) : Quaternion.Euler(-38f, 16f, 8f);
        armR.localRotation = holstered ? Quaternion.Euler(a * 0.6f, 0f, 0f) : Quaternion.Euler(-52f, -8f, -6f);
    }

    // 翻越/攀爬姿势：t 0→1，前段双手前伸撑住台沿、中段收腿抬膝越过、后段双腿伸直落地
    public void PoseVault(float t)
    {
        float tuck = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI);
        float plant = 1f - Mathf.SmoothStep(0.55f, 0.95f, t);
        if (!rigged)
        {
            if (!legL) return;
            legL.localRotation = Quaternion.Euler(-70f * tuck, 0f, 0f);
            legR.localRotation = Quaternion.Euler(-55f * tuck, 0f, 0f);
            armL.localRotation = Quaternion.Euler(-70f * plant, 0f, 0f);
            armR.localRotation = Quaternion.Euler(-70f * plant, 0f, 0f);
            return;
        }
        thighL.localRotation = thighL0 * Quaternion.Euler(78f * tuck, 0f, 0f);
        thighR.localRotation = thighR0 * Quaternion.Euler(60f * tuck, 0f, 0f);
        if (shinL) shinL.localRotation = shinL0 * Quaternion.Euler(-(10f + 105f * tuck), 0f, 0f);
        if (shinR) shinR.localRotation = shinR0 * Quaternion.Euler(-(10f + 95f * tuck), 0f, 0f);
        if (hips) hips.localRotation = hips0;
        if (spine2) spine2.localRotation = spine20 * Quaternion.Euler(Mathf.Lerp(6f, 24f, tuck), 0f, 0f);
        CurlFingers(18f);
        armUR.localRotation = armUR0;
        armUL.localRotation = armUL0;
        if (foreR) foreR.localRotation = foreR0;
        if (foreL) foreL.localRotation = foreL0;
        if (!foreR || !foreL || !handR || !handL) return;

        Transform root = transform;
        // 撑台：双臂前下伸、手掌压在台沿；离手后双臂向两侧前方平衡
        Vector3 upperR = Vector3.Lerp(new Vector3(0.35f, -0.35f, 0.55f), new Vector3(0.26f, -0.62f, 0.74f), plant);
        Vector3 foreRDir = Vector3.Lerp(new Vector3(0.25f, 0.1f, 0.9f), new Vector3(0.05f, -0.82f, 0.56f), plant);
        AimBone(armUR, foreR, root.TransformDirection(upperR.normalized));
        AimBone(foreR, handR, root.TransformDirection(foreRDir.normalized));
        AimBone(armUL, foreL, root.TransformDirection(new Vector3(-upperR.x, upperR.y, upperR.z).normalized));
        AimBone(foreL, handL, root.TransformDirection(new Vector3(-foreRDir.x, foreRDir.y, foreRDir.z).normalized));
    }

    // 空降姿势：freefall = 俯身展臂（身体前倾由外部旋转根节点完成），否则为开伞悬挂双手拉操纵绳
    public void PoseAir(bool freefall, float t)
    {
        if (!rigged)
        {
            if (!legL) return;
            legL.localRotation = Quaternion.Euler(freefall ? -25f : 6f, 0f, 0f);
            legR.localRotation = Quaternion.Euler(freefall ? -25f : -6f, 0f, 0f);
            armL.localRotation = Quaternion.Euler(-160f, 0f, freefall ? -35f : 0f);
            armR.localRotation = Quaternion.Euler(-160f, 0f, freefall ? 35f : 0f);
            return;
        }
        float flutter = freefall ? Mathf.Sin(t * 11f) * 0.05f : Mathf.Sin(t * 1.6f) * 0.04f;
        thighL.localRotation = thighL0;
        thighR.localRotation = thighR0;
        float knee = freefall ? 60f + flutter * 60f : 14f + flutter * 80f;
        if (shinL) shinL.localRotation = shinL0 * Quaternion.Euler(-knee, 0f, 0f);
        if (shinR) shinR.localRotation = shinR0 * Quaternion.Euler(-(freefall ? knee : 14f - flutter * 80f), 0f, 0f);
        armUR.localRotation = armUR0;
        armUL.localRotation = armUL0;
        if (foreR) foreR.localRotation = foreR0;
        if (foreL) foreL.localRotation = foreL0;
        if (spine2) spine2.localRotation = spine20;
        if (!foreR || !foreL || !handR || !handL) return;

        Transform root = transform;
        if (freefall)
        {
            AimBone(armUR, foreR, root.TransformDirection(new Vector3(0.86f, 0.48f + flutter, 0.08f).normalized));
            AimBone(foreR, handR, root.TransformDirection(new Vector3(0.22f, 0.96f, 0.12f).normalized));
            AimBone(armUL, foreL, root.TransformDirection(new Vector3(-0.86f, 0.48f - flutter, 0.08f).normalized));
            AimBone(foreL, handL, root.TransformDirection(new Vector3(-0.22f, 0.96f, 0.12f).normalized));
        }
        else
        {
            AimBone(armUR, foreR, root.TransformDirection(new Vector3(0.32f, 0.92f, 0.16f).normalized));
            AimBone(foreR, handR, root.TransformDirection(new Vector3(0.06f, 0.98f, 0.12f + flutter).normalized));
            AimBone(armUL, foreL, root.TransformDirection(new Vector3(-0.32f, 0.92f, 0.16f).normalized));
            AimBone(foreL, handL, root.TransformDirection(new Vector3(-0.06f, 0.98f, 0.12f - flutter).normalized));
        }
    }

    // 空手格斗：guard = 双拳护脸架势权重；punch = 出拳进度 0..1（<0 表示未出拳），rightHand 决定出拳手。须在 Pose() 之后调用
    public void PoseBoxing(float guard, float punch, bool rightHand)
    {
        if (!rigged || !foreR || !foreL || !handR || !handL) return;
        float ext = 0f;
        if (punch >= 0f)
            ext = punch < 0.3f ? Mathf.SmoothStep(0f, 1f, punch / 0.3f) : 1f - Mathf.SmoothStep(0f, 1f, (punch - 0.3f) / 0.7f);
        guard = Mathf.Max(guard, punch >= 0f ? 1f : 0f);
        if (guard <= 0.001f) return;

        Transform root = transform;
        if (spine2)
        {
            float twist = (rightHand ? -1f : 1f) * 24f * ext;
            spine2.rotation = Quaternion.AngleAxis(twist, root.up) * Quaternion.AngleAxis(7f * guard + 5f * ext, root.right) * spine2.rotation;
        }
        // 出拳与护架：四指完全攥紧，拇指压在食指中指外侧
        CurlFingers(Mathf.Lerp(42f, 100f, guard), Mathf.Lerp(19f, 55f, guard));

        BoxArm(armUR, foreR, handR, 1f, guard, rightHand ? ext : 0f);
        BoxArm(armUL, foreL, handL, -1f, guard, rightHand ? 0f : ext);
    }

    void BoxArm(Transform upper, Transform fore, Transform hand, float side, float guard, float ext)
    {
        Transform root = transform;
        Vector3 guardUpper = root.TransformDirection(new Vector3(0.30f * side, -0.66f, 0.52f).normalized);
        Vector3 guardFore = root.TransformDirection(new Vector3(-0.22f * side, 0.80f, 0.52f).normalized);
        Vector3 jabUpper = root.TransformDirection(new Vector3(0.06f * side, 0.05f, 1f).normalized);
        Vector3 jabFore = root.TransformDirection(new Vector3(-0.10f * side, 0.06f, 1f).normalized);
        BlendBone(upper, fore, Vector3.Slerp(guardUpper, jabUpper, ext), guard);
        BlendBone(fore, hand, Vector3.Slerp(guardFore, jabFore, ext), guard);
    }

    static void BlendBone(Transform bone, Transform child, Vector3 targetDir, float w)
    {
        Vector3 cur = child.position - bone.position;
        if (cur.sqrMagnitude < 1e-6f) return;
        AimBone(bone, child, Vector3.Slerp(cur.normalized, targetDir, Mathf.Clamp01(w)));
    }

    static void AimBone(Transform bone, Transform child, Vector3 worldTargetDir)
    {
        Vector3 curDir = child.position - bone.position;
        if (curDir.sqrMagnitude < 1e-6f || worldTargetDir.sqrMagnitude < 1e-6f) return;
        bone.rotation = Quaternion.FromToRotation(curDir.normalized, worldTargetDir.normalized) * bone.rotation;
    }
}
