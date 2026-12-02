using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ShortDrive.EditorTools
{
    /// <summary>
    /// A Linux build of the game for trying two copies at once on this computer (Tools/test-together.sh): Mirror can only be
    /// one host or one client per program, so a test inside the editor can't play both sides.
    /// </summary>
    public static class TestPlayerBuild
    {
        public const string Path = "Builds/Linux/ShortDrive.x86_64";

        [MenuItem("Short Drive/Build Linux Test Player")]
        public static bool Build()
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path));
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ProjectSetup.ScenePath },
                locationPathName = Path,
                target = BuildTarget.StandaloneLinux64,
                targetGroup = BuildTargetGroup.Standalone,
            });
            var s = report.summary;
            if (s.result == BuildResult.Succeeded)
            {
                Debug.Log($"Short Drive: built {Path} ({s.totalTime.TotalSeconds:0} s).");
                return true;
            }
            Debug.LogError($"Short Drive: Linux build {s.result} with {s.totalErrors} errors.");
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
