using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace FullEnvelope.EditorTools
{
    /// <summary>Builds from the command line: see tools/build.ps1.</summary>
    public static class Builds
    {
        [MenuItem("Full Envelope/Build for Windows")]
        public static void Windows() => Make(BuildTarget.StandaloneWindows64, "Build/Windows/FullEnvelope.exe");

        /// <summary>
        /// A signed APK. The key's place and password come from the environment (tools/build.ps1 asks for them)
        /// and are taken out of the settings again, so that they are never saved in the project.
        /// </summary>
        public static void Android()
        {
            string key = Environment.GetEnvironmentVariable("FE_KEYSTORE"), password = Environment.GetEnvironmentVariable("FE_KEY_PASSWORD");
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(password)) throw new Exception("No signing key: build with tools/build.ps1. An APK signed any other way could never be updated.");
            try
            {
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = key;
                PlayerSettings.Android.keystorePass = password;
                PlayerSettings.Android.keyaliasName = "fullenvelope";
                PlayerSettings.Android.keyaliasPass = password;
                Icons();
                Make(BuildTarget.Android, "Build/Android/full-envelope-unity.apk");
            }
            finally
            {
                PlayerSettings.Android.useCustomKeystore = false;
                PlayerSettings.Android.keystoreName = PlayerSettings.Android.keystorePass = PlayerSettings.Android.keyaliasName = PlayerSettings.Android.keyaliasPass = "";
                AssetDatabase.SaveAssets();
            }
        }

        /// <summary>In two layers, so that every phone can cut it to its own shape. Unity knows of them only while set to Android (-buildTarget).</summary>
        private static void Icons()
        {
#if UNITY_ANDROID
            var kind = UnityEditor.Android.AndroidPlatformIconKind.Adaptive;
            var icons = PlayerSettings.GetPlatformIcons(UnityEditor.Build.NamedBuildTarget.Android, kind);
            foreach (var i in icons)
                i.SetTextures(AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/FullEnvelope/IconBack.png"), AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/FullEnvelope/IconFront.png"));
            PlayerSettings.SetPlatformIcons(UnityEditor.Build.NamedBuildTarget.Android, kind, icons);
#else
            throw new Exception("Start Unity with -buildTarget Android for this");
#endif
        }

        private static void Make(BuildTarget target, string to)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = new[] { "Assets/FullEnvelope/Flight.unity" }, target = target, locationPathName = to });
            Debug.Log($"BUILD {r.summary.result}: {to}, {r.summary.totalSize / 1048576.0:0.0} MB in {r.summary.totalTime.TotalSeconds:0} s, {r.summary.totalErrors} errors");
            if (r.summary.result != BuildResult.Succeeded) throw new Exception("The build failed: see the log above");
        }
    }
}
