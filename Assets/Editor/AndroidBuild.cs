using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShortDrive.EditorTools
{
    /// <summary>Short Drive > Build APK, or from a shell with Unity closed: Tools/android-build.sh</summary>
    public static class AndroidBuild
    {
        public const string PackageId = "com.Tony3974.ShortDrive";
        public const string ApkPath = "Builds/Android/ShortDrive.apk";
        const string IconFolder = "Assets/Icon"; // rendered by Tools/make_icon.py

        public static void ApplySettings()
        {
            var android = NamedBuildTarget.Android;
            PlayerSettings.productName = "Short Drive";
            PlayerSettings.companyName = "Tony3974";
            PlayerSettings.SetApplicationIdentifier(android, PackageId);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, PackageId);
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android,
                new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });

            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            if (PlayerSettings.Android.bundleVersionCode < 1) PlayerSettings.Android.bundleVersionCode = 1;
            EditorUserBuildSettings.buildAppBundle = false;
            ApplyIcons();
        }

        /// <summary>
        /// Android gets the two layers for its adaptive icons; its older kinds, and every other platform, get both together.
        /// </summary>
        static void ApplyIcons()
        {
            var whole = IconTexture("Icon");
            var background = IconTexture("IconBackground");
            var foreground = IconTexture("IconForeground");
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { whole }, IconKind.Any);

            var android = NamedBuildTarget.Android;
            foreach (var kind in PlayerSettings.GetSupportedIconKinds(android))
            {
                var icons = PlayerSettings.GetPlatformIcons(android, kind);
                foreach (var icon in icons)
                {
                    if (icon.maxLayerCount > 1) icon.SetTextures(background, foreground);
                    else icon.SetTextures(whole);
                }
                PlayerSettings.SetPlatformIcons(android, kind, icons);
            }
        }

        static Texture2D IconTexture(string name)
        {
            string path = $"{IconFolder}/{name}.png";
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) throw new FileNotFoundException("Run Tools/make_icon.py to render the icon.", path);
            if (importer.mipmapEnabled || importer.npotScale != TextureImporterNPOTScale.None ||
                importer.textureCompression != TextureImporterCompression.Uncompressed)
            {
                importer.mipmapEnabled = false;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        [MenuItem("Short Drive/Build APK")]
        public static bool Build()
        {
            ApplySettings();
            Directory.CreateDirectory(Path.GetDirectoryName(ApkPath));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath },
                locationPathName = ApkPath,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
            });
            var s = report.summary;
            if (s.result == BuildResult.Succeeded)
            {
                Debug.Log($"Short Drive: built {ApkPath} ({new FileInfo(ApkPath).Length / (1024f * 1024f):0.0} MB, " +
                          $"{s.totalTime.TotalSeconds:0} s).");
                return true;
            }
            Debug.LogError($"Short Drive: Android build {s.result} with {s.totalErrors} errors.");
            return false;
        }

        /// <summary>Batch mode entry.</summary>
        public static void CommandLine()
        {
            bool ok;
            try { ok = Build(); }
            catch (Exception e) { Debug.LogException(e); ok = false; }
            EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
