using Battlefield3D.Combat;
using UnityEditor;
using UnityEngine;

namespace Battlefield3D.EditorTools
{
    public static class AugSurfaceSetup
    {
        [MenuItem("Tools/Configure AUG Surface")]
        public static void Configure()
        {
            var mat = Resources.Load<Material>("Weapons/SaltlineRifle");
            if (!mat)
            {
                var shader = Shader.Find("Saltline/Rifle");
                if (!shader)
                {
                    Debug.LogError("找不到 Saltline/Rifle。");
                    return;
                }
                mat = new Material(shader) { name = "SaltlineRifle" };
            }

            LootCatalog.ApplyAugSurface(mat);
            EditorUtility.SetDirty(mat);

            var volume = GameObject.Find("RifleVolume");
            if (volume)
            {
                var renderer = volume.GetComponent<Renderer>();
                if (renderer) renderer.sharedMaterial = mat;
            }

            Debug.Log("AUG 表面参数已写入 Saltline/Rifle。枪托、金属和镜片由同一条光线步进按材质号区分，没有独立子网格。");
        }
    }
}
