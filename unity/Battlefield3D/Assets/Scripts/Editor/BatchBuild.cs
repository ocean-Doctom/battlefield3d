using System;
using System.IO;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Battlefield3D.EditorTools
{
    /// <summary>
    /// 命令行出包：桌面 Windows 可执行文件 + 安卓 ARM64 APK。
    /// Unity -batchmode -executeMethod Battlefield3D.EditorTools.BatchBuild.BuildDesktopAndMobile
    /// </summary>
    public static class BatchBuild
    {
        const string WindowsExe = "Builds/Windows/Battlefield3D.exe";
        const string AndroidApk = "Builds/Android/Battlefield3D.apk";

        static readonly string[] Scenes =
        {
            "Assets/Scenes/MainMenu.unity",
            "Assets/Scenes/CharacterSelect.unity",
            "Assets/Scenes/TownMap_Whitebox.unity"
        };

        public static void BuildAndroidOnly()
        {
            int code = 0;
            try
            {
                if (!BuildAndroid()) code = 1;
            }
            catch (Exception ex)
            {
                Debug.LogError("[BatchBuild] " + ex);
                code = 1;
            }

            EditorApplication.Exit(code);
        }

        public static void BuildDesktopAndMobile()
        {
            int code = 0;
            try
            {
                if (!BuildWindows()) code = 1;
                if (!BuildAndroid()) code = 1;
            }
            catch (Exception ex)
            {
                Debug.LogError("[BatchBuild] " + ex);
                code = 1;
            }

            EditorApplication.Exit(code);
        }

        static bool BuildWindows()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(WindowsExe) ?? "Builds/Windows");
            var opts = new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = WindowsExe,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None
            };
            Debug.Log("[BatchBuild] Windows player -> " + Path.GetFullPath(WindowsExe));
            return Report("Windows", BuildPipeline.BuildPlayer(opts));
        }

        static bool BuildAndroid()
        {
            string sdk = Environment.GetEnvironmentVariable("ANDROID_SDK_ROOT");
            if (string.IsNullOrEmpty(sdk))
                sdk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk");
            string ndk = Environment.GetEnvironmentVariable("ANDROID_NDK_ROOT");
            if (string.IsNullOrEmpty(ndk))
                ndk = @"G:\2.battlefield3d\tools\android-ndk-r27c";
            string jdk = Environment.GetEnvironmentVariable("JAVA_HOME");
            if (string.IsNullOrEmpty(jdk))
                jdk = @"G:\2.battlefield3d\tools\jdk-17";

            AndroidExternalToolsSettings.sdkRootPath = sdk;
            AndroidExternalToolsSettings.ndkRootPath = ndk;
            AndroidExternalToolsSettings.jdkRootPath = jdk;
            Debug.Log($"[BatchBuild] Android SDK={sdk} NDK={ndk} JDK={jdk}");

            PlayerSettings.companyName = "Battlefield3D";
            PlayerSettings.productName = "Battlefield3D";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.battlefield3d.action");
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            // API 24 is below Unity 6's supported floor and is logged as an error.
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            string gradleHome = @"G:\gh";
            Directory.CreateDirectory(gradleHome);
            Environment.SetEnvironmentVariable("GRADLE_USER_HOME", gradleHome);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.Android, Il2CppCompilerConfiguration.Release);
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.Android, ManagedStrippingLevel.Low);
            PlayerSettings.Android.useCustomKeystore = false;
            EditorUserBuildSettings.development = false;
            EditorUserBuildSettings.buildAppBundle = false;
            EditorUserBuildSettings.androidBuildSystem = AndroidBuildSystem.Gradle;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;

            Directory.CreateDirectory(Path.GetDirectoryName(AndroidApk) ?? "Builds/Android");
            var opts = new BuildPlayerOptions
            {
                scenes = Scenes,
                locationPathName = AndroidApk,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None
            };
            Debug.Log("[BatchBuild] Android APK -> " + Path.GetFullPath(AndroidApk));
            return Report("Android", BuildPipeline.BuildPlayer(opts));
        }

        static bool Report(string label, BuildReport report)
        {
            var s = report.summary;
            Debug.Log($"[BatchBuild] {label} result={s.result} errors={s.totalErrors} warnings={s.totalWarnings} size={s.totalSize} path={s.outputPath}");
            if (s.result == BuildResult.Succeeded)
                return true;
            if (report.steps != null)
            {
                foreach (var step in report.steps)
                {
                    foreach (var msg in step.messages)
                    {
                        if (msg.type == LogType.Error || msg.type == LogType.Exception)
                            Debug.LogError($"[BatchBuild] {label}: {msg.content}");
                    }
                }
            }
            return false;
        }
    }
}
