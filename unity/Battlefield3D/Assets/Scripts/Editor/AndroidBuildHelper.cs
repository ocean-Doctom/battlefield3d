using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace Battlefield3D.EditorTools
{
    /// <summary>
    /// 安卓真机快速开发打包工具：
    /// - Fast Dev 配置：关闭 Clang 重度优化（Il2CppCompilerConfiguration.Debug）+ Minimal 裁剪 + 跳过 R8/Minify + Development Build，
    ///   将单次 IL2CPP 编译耗时缩短 50%~70%；
    /// - 提供一键「Tools/Quick Patch And Run (Android)」，只增量更新脚本并推送到已连手机（约 20~40 秒）。
    /// </summary>
    public static class AndroidBuildHelper
    {
        const string ApkOutputPath = "Builds/Android/Battlefield3D_Dev.apk";

        [MenuItem("Tools/Prepare Android Build Settings")]
        public static void PrepareAndroidSettings()
        {
            ApplyCommonSettings();

            // 极速开发迭代核心配置：跳过 LLVM/Clang 重度优化与 R8 混淆，大幅压缩编译时间
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android, Il2CppCompilerConfiguration.Debug);
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android, Il2CppCodeGeneration.OptimizeSize);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.Minimal);
            PlayerSettings.Android.minifyDebug = false;
            PlayerSettings.Android.minifyRelease = false;
            EditorUserBuildSettings.development = true;
            EditorUserBuildSettings.allowDebugging = false;
            EditorUserBuildSettings.connectProfiler = false;
            EditorUserBuildSettings.buildAppBundle = false;

            AssetDatabase.SaveAssets();
            Debug.Log("<color=#19F592>[AndroidBuildHelper] 已切换为【极速开发打包模式】（ARM64 + IL2CPP Debug + Minimal 裁剪 + 免混淆 + Development）。" +
                      "首次点 Build And Run 后，改代码直接点 Tools/Quick Patch And Run (Android) 即可 20~40 秒热更到手机！</color>");
        }

        [MenuItem("Tools/Prepare Android Build Settings (Release)")]
        public static void PrepareAndroidReleaseSettings()
        {
            ApplyCommonSettings();
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android, Il2CppCompilerConfiguration.Release);
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.Android, Il2CppCodeGeneration.OptimizeSpeed);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.Low);
            EditorUserBuildSettings.development = false;
            EditorUserBuildSettings.buildAppBundle = false;

            AssetDatabase.SaveAssets();
            Debug.Log("<color=#FACC38>[AndroidBuildHelper] 已切换为【正式发布模式】（IL2CPP Release + OptimizeSpeed）。</color>");
        }

        [MenuItem("Tools/Quick Patch And Run (Android)")]
        public static void QuickPatchAndRun()
        {
            PrepareAndroidSettings();
            string dir = Path.GetDirectoryName(ApkOutputPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            bool hasBaseApk = File.Exists(ApkOutputPath);
            var opts = BuildOptions.Development | BuildOptions.AutoRunPlayer;
            if (hasBaseApk)
                opts |= BuildOptions.PatchPackage;

            var buildOpts = new BuildPlayerOptions
            {
                scenes = new[]
                {
                    "Assets/Scenes/MainMenu.unity",
                    "Assets/Scenes/CharacterSelect.unity",
                    "Assets/Scenes/TownMap_Whitebox.unity"
                },
                locationPathName = ApkOutputPath,
                target = BuildTarget.Android,
                options = opts
            };

            Debug.Log(hasBaseApk
                ? "<color=#19F592>[AndroidBuildHelper] 正在执行增量 Patch And Run（仅更新脚本并推送手机）...</color>"
                : "<color=#FACC38>[AndroidBuildHelper] 首次构建开发底包到 Builds/Android/Battlefield3D_Dev.apk，之后每次改脚本都将自动走极速 Patch！</color>");

            BuildPipeline.BuildPlayer(buildOpts);
        }

        static void ApplyCommonSettings()
        {
            PlayerSettings.companyName = "Battlefield3D";
            PlayerSettings.productName = "Battlefield3D";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.battlefield3d.action");
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);

            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene("Assets/Scenes/MainMenu.unity", true),
                new EditorBuildSettingsScene("Assets/Scenes/CharacterSelect.unity", true),
                new EditorBuildSettingsScene("Assets/Scenes/TownMap_Whitebox.unity", true)
            };
        }
    }
}
