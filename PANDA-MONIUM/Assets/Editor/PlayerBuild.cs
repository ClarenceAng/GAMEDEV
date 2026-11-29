using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Pandamonium.EditorTools
{
    /// <summary>
    /// Builds the packaged Windows game into Builds/Windows/ (git-ignored). From the menu
    /// (PANDA-MONIUM > Build Windows Player) or headlessly:
    ///   Unity -batchmode -quit -projectPath . -executeMethod Pandamonium.EditorTools.PlayerBuild.BuildWindowsFromCommandLine
    /// Zip the Builds/Windows folder to hand the game in.
    /// </summary>
    public static class PlayerBuild
    {
        public const string OutputDir = "Builds/Windows";
        public const string ExeName = "PANDA-MONIUM.exe";

        [MenuItem("PANDA-MONIUM/Build Windows Player")]
        static void BuildFromMenu()
        {
            var report = BuildWindows();
            if (report.summary.result == BuildResult.Succeeded)
                EditorUtility.RevealInFinder(Path.Combine(OutputDir, ExeName));
        }

        public static void BuildWindowsFromCommandLine()
        {
            try
            {
                var report = BuildWindows();
                EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        static BuildReport BuildWindows()
        {
            PlayerSettings.productName = "PANDA-MONIUM";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultScreenWidth = 1920;
            PlayerSettings.defaultScreenHeight = 1080;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = false;

            if (Directory.Exists(OutputDir)) Directory.Delete(OutputDir, true);
            var options = new BuildPlayerOptions
            {
                scenes = new[] { PandamoniumSceneBuilder.ScenePath },
                locationPathName = Path.Combine(OutputDir, ExeName),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };
            var report = BuildPipeline.BuildPlayer(options);
            Debug.Log($"[PANDA-MONIUM] Windows build {report.summary.result}: {report.summary.totalSize / (1024 * 1024)} MB, " +
                      $"{report.summary.totalErrors} errors -> {Path.GetFullPath(options.locationPathName)}");
            return report;
        }
    }
}
