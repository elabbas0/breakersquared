using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// Command-line build entry point (GitHub Actions: <c>buildMethod: Breaker.EditorTools.CiBuild.Windows</c>).
    /// Generated scenes are not committed, so the build regenerates the hauler test scene first.
    /// </summary>
    public static class CiBuild
    {
        public static void Windows()
        {
            try
            {
                if (!File.Exists(HaulerTestSceneBuilder.ScenePath) && !HaulerTestSceneBuilder.BuildScene())
                    throw new Exception("Could not generate " + HaulerTestSceneBuilder.ScenePath);

                string[] scenes = EditorBuildSettings.scenes.Where(s => s.enabled && File.Exists(s.path)).Select(s => s.path).ToArray();
                if (scenes.Length == 0) scenes = new[] { HaulerTestSceneBuilder.ScenePath };

                string path = Arg("-customBuildPath");
                if (string.IsNullOrEmpty(path)) path = "build/StandaloneWindows64/breaker2.exe";
                Directory.CreateDirectory(Path.GetDirectoryName(path));

                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = path,
                    target = BuildTarget.StandaloneWindows64,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = BuildOptions.None,
                });
                Debug.Log($"[breaker²] Build {report.summary.result}: {report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalErrors} error(s) → {path}");
                EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
            }
            catch (Exception e)
            {
                Debug.LogError("[breaker²] CI build failed: " + e);
                EditorApplication.Exit(1);
            }
        }

        private static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == name) return args[i + 1];
            return null;
        }
    }
}
