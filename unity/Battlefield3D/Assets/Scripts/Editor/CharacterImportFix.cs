using System.IO;
using UnityEditor;

public class CharacterImportFix : AssetPostprocessor
{
    void OnPreprocessModel()
    {
        if (!assetPath.EndsWith("Characters/soldier.fbx")) return;
        var importer = assetImporter as ModelImporter;
        if (!importer) return;
        importer.importAnimation = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        importer.materialLocation = ModelImporterMaterialLocation.InPrefab;
    }

    static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
    {
        foreach (var path in imported)
        {
            if (!path.EndsWith("Characters/soldier.fbx")) continue;
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (!importer) continue;
            string texDir = Path.GetDirectoryName(path).Replace("\\", "/") + "/soldier.fbm";
            if (!AssetDatabase.IsValidFolder(texDir))
            {
                Directory.CreateDirectory(texDir);
                importer.ExtractTextures(texDir);
            }
        }
    }
}
