using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Battlefield3D.AI;

namespace Battlefield3D.EditorTools
{
    public static class EnemyVoiceAutoSetup
    {
        const string ProfilePath = "Assets/Resources/EnemyVoiceProfile.asset";
        const string PrefabPath = "Assets/Prefabs/AI/Bot_Soldier.prefab";

        static readonly string[] ScanFolders =
        {
            "Assets/Resources/EnemyVoices",
            "Assets/EnemyVoices",
            "Assets/Audio/EnemyVoices"
        };

        [MenuItem("Tools/Audio/Build Enemy Voice Profile")]
        public static void Build()
        {
            var buckets = new Dictionary<string, List<AudioClip>>
            {
                { "spot_", new List<AudioClip>() },
                { "combat_", new List<AudioClip>() },
                { "reload_", new List<AudioClip>() },
                { "grenade_", new List<AudioClip>() },
                { "hurt_", new List<AudioClip>() },
                { "search_", new List<AudioClip>() }
            };

            int found = 0;
            for (int f = 0; f < ScanFolders.Length; f++)
            {
                string folder = ScanFolders[f];
                if (!AssetDatabase.IsValidFolder(folder)) continue;
                string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { folder });
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                    if (!clip) continue;
                    string file = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                    foreach (var pair in buckets)
                    {
                        if (!file.StartsWith(pair.Key)) continue;
                        pair.Value.Add(clip);
                        found++;
                        break;
                    }
                }
            }

            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
                AssetDatabase.CreateFolder("Assets", "Resources");

            var profile = AssetDatabase.LoadAssetAtPath<EnemyVoiceProfile>(ProfilePath);
            if (!profile)
            {
                profile = ScriptableObject.CreateInstance<EnemyVoiceProfile>();
                AssetDatabase.CreateAsset(profile, ProfilePath);
            }

            var so = new SerializedObject(profile);
            Assign(so, "spotTarget", buckets["spot_"]);
            Assign(so, "combatSuppress", buckets["combat_"]);
            Assign(so, "reloading", buckets["reload_"]);
            Assign(so, "throwGrenade", buckets["grenade_"]);
            Assign(so, "takingDamage", buckets["hurt_"]);
            Assign(so, "searching", buckets["search_"]);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(profile);

            AttachToPrefab(profile);
            AssetDatabase.SaveAssets();
            Debug.Log($"Enemy voice profile updated with {found} clips at {ProfilePath}");
        }

        static void Assign(SerializedObject so, string propertyName, List<AudioClip> clips)
        {
            var prop = so.FindProperty(propertyName);
            if (prop == null) return;
            clips.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            prop.arraySize = clips.Count;
            for (int i = 0; i < clips.Count; i++)
                prop.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
        }

        static void AttachToPrefab(EnemyVoiceProfile profile)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (!prefab) return;
            var root = PrefabUtility.LoadPrefabContents(PrefabPath);
            var voice = root.GetComponent<EnemyVoiceController>();
            if (!voice) voice = root.AddComponent<EnemyVoiceController>();
            var voiceSo = new SerializedObject(voice);
            var profileProp = voiceSo.FindProperty("profile");
            if (profileProp != null)
            {
                profileProp.objectReferenceValue = profile;
                voiceSo.ApplyModifiedPropertiesWithoutUndo();
            }
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
