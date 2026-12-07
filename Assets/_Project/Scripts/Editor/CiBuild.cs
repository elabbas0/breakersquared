using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Breaker.EditorTools
{
    /// <summary>
    /// Builds of the game.
    /// <para><b>The demo</b> (menu: Breaker ▸ Build ▸ Demo (Windows); command line:
    /// <c>-executeMethod Breaker.EditorTools.CiBuild.Demo</c>) is what players get: the main menu and the demo map
    /// and nothing else, compiled with <c>BREAKER_DEMO</c> (so no developer keys), release code through IL2CPP, and
    /// the version taken from the newest <c>demo-v*</c> git tag. It refuses to build without the scenes, the sound
    /// banks or the ground photographs: a demo that quietly falls back to bare ground and placeholder engines is
    /// not a demo.</para>
    /// <para><b>The test build</b> (<c>CiBuild.Windows</c>, used by CI on every push) builds whatever scenes are
    /// in the build settings, generating the hauler test scene if there is none.</para>
    /// </summary>
    public static class CiBuild
    {
        private const string MenuScene = "Assets/_Project/Scenes/MainMenu.unity";
        private const string DemoScene = "Assets/_Project/Scenes/Map_Demo.unity";
        private const string DemoDefine = "BREAKER_DEMO";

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

        /// <summary>The demo, from the command line: exits 0 if it built.</summary>
        public static void Demo()
        {
            string path = Arg("-customBuildPath");
            string problem = BuildDemo(string.IsNullOrEmpty(path) ? "build/Demo/breaker2.exe" : path);
            if (problem != null) Debug.LogError("[breaker²] Demo build failed: " + problem);
            EditorApplication.Exit(problem == null ? 0 : 1);
        }

        /// <summary>
        /// Lays the ford into the demo map as it stands (<see cref="FordPatch"/>) and bakes its roads again, from the
        /// command line: exits 0 if both went through (or the ford was already there).
        /// </summary>
        public static void DemoFord()
        {
            string ford, roads = "not baked";
            try
            {
                ford = FordPatch.Apply();
                if (ford.StartsWith("ok")) roads = RoadBake.Bake();
            }
            catch (System.Exception e) { ford = "failed: " + e; }
            Debug.Log($"[breaker²] Ford: {ford} | Roads: {roads}");
            EditorApplication.Exit(ford.StartsWith("ok") && roads.StartsWith("ok") ? 0 : 1);
        }

        [MenuItem("Breaker/Build/Demo (Windows)", priority = 200)]
        public static void DemoFromMenu()
        {
            string problem = BuildDemo("build/Demo/breaker2.exe");
            if (problem != null) EditorUtility.DisplayDialog("breaker² — demo build", problem, "OK");
            else EditorUtility.RevealInFinder("build/Demo/breaker2.exe");
        }

        /// <summary>What a demo build needs that is not in the repository or has to be built first. Empty when it is all there.</summary>
        public static List<string> DemoMissing()
        {
            var missing = new List<string>();
            if (!File.Exists(MenuScene)) missing.Add("The main menu scene (Breaker ▸ Menu ▸ Build Main Menu Scene, or perl tools/assets/fetch_demo.pl).");
            if (!File.Exists(DemoScene)) missing.Add("The demo map (Breaker ▸ Maps ▸ Demo 3 km, or perl tools/assets/fetch_demo.pl).");
            foreach (string bank in new[] { "master.bank", "master.strings.bank", "master.assets.bank", "engines.bank", "engines.assets.bank" })
                if (!File.Exists("Assets/StreamingAssets/Banks/" + bank)) { missing.Add("The sound banks (perl tools/assets/fetch_sounds.pl)."); break; }
            if (!Directory.Exists("Assets/_Project/Audio/Vehicles/Hauler/Local")) missing.Add("The recorded clips (perl tools/assets/fetch_sounds.pl).");
            if (!HaulerTestSceneBuilder.NatureAssetsPresent) missing.Add("The ground and vegetation photographs (perl tools/assets/fetch_polyhaven.pl).");
            if (!File.Exists("Assets/Resources/Characters/driver.fbx")) missing.Add("The driver model (tools/blender/driver).");
            return missing;
        }

        /// <summary>Build the demo to <paramref name="exe"/>. Returns null if it built, or what stopped it.</summary>
        /// <summary>A build for measuring (run it with -perfbench): the menu and the demo map into build/Bench, reusing the build cache, leaving build/Demo alone. Null when it built.</summary>
        public static string BuildBench()
        {
            const string exe = "build/Bench/breaker2.exe";
            Directory.CreateDirectory(Path.GetDirectoryName(exe));
            BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { MenuScene, DemoScene },
                locationPathName = exe,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None,
                extraScriptingDefines = new[] { DemoDefine },
            });
            Debug.Log($"[breaker²] Bench {report.summary.result}: {report.summary.totalTime.TotalMinutes:0.0} min → {exe}");
            return report.summary.result == BuildResult.Succeeded ? null : $"The build ended as {report.summary.result} with {report.summary.totalErrors} error(s).";
        }

        public static string BuildDemo(string exe)
        {
            List<string> missing = DemoMissing();
            if (missing.Count > 0) return "The demo cannot be built yet. Missing:\n\n  " + string.Join("\n  ", missing);

            NamedBuildTarget target = NamedBuildTarget.Standalone;
            string definesBefore = PlayerSettings.GetScriptingDefineSymbols(target);
            ScriptingImplementation backendBefore = PlayerSettings.GetScriptingBackend(target);
            string versionBefore = PlayerSettings.bundleVersion;
            try
            {
                var defines = definesBefore.Split(';').Select(d => d.Trim()).Where(d => d.Length > 0 && d != "BREAKER_DEV" && d != DemoDefine).ToList();
                defines.Add(DemoDefine);
                PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", defines));
                // IL2CPP if this editor has the module for it; otherwise say so and build with Mono rather than not at all.
                bool il2cpp = BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64)
                              && Directory.Exists(Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines/windowsstandalonesupport/Variations/win64_player_nondevelopment_il2cpp"))
                              && CppToolchain();
                PlayerSettings.SetScriptingBackend(target, il2cpp ? ScriptingImplementation.IL2CPP : ScriptingImplementation.Mono2x);
                if (!il2cpp) Debug.LogWarning("[breaker²] IL2CPP cannot be used here (it needs the Windows IL2CPP module in Unity Hub, and Visual Studio with the C++ compilers and a Windows 10 SDK): the demo is built with Mono. That is fine for testing; install them for a release.");
                string version = VersionFromTag();
                if (version != null) PlayerSettings.bundleVersion = version;

                // Always from nothing: a demo built over an older one, after the map has been generated again, comes out
                // with scene files that do not match their assets and will not load.
                string folder = Path.GetDirectoryName(exe);
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
                Directory.CreateDirectory(folder);
                BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
                {
                    scenes = new[] { MenuScene, DemoScene },
                    locationPathName = exe,
                    target = BuildTarget.StandaloneWindows64,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = BuildOptions.CleanBuildCache,
                    extraScriptingDefines = new[] { DemoDefine },
                });
                Debug.Log($"[breaker²] Demo {PlayerSettings.bundleVersion} {report.summary.result}: {report.summary.totalSize / (1024 * 1024)} MB, {report.summary.totalErrors} error(s) → {exe}");
                return report.summary.result == BuildResult.Succeeded ? null : $"The build ended as {report.summary.result} with {report.summary.totalErrors} error(s). See the Console.";
            }
            catch (Exception e)
            {
                return e.Message;
            }
            finally
            {
                PlayerSettings.SetScriptingDefineSymbols(target, definesBefore);
                PlayerSettings.SetScriptingBackend(target, backendBefore);
                PlayerSettings.bundleVersion = versionBefore;
                AssetDatabase.SaveAssets();          // or the settings file on disk keeps the demo switch until someone saves the project
            }
        }

        /// <summary>
        /// Is there a C++ compiler IL2CPP can use: Visual Studio (found by its installer\x27s vswhere) and a Windows SDK?
        /// On a build machine that is not Windows (CI in a container) the answer is left to Unity.
        /// </summary>
        private static bool CppToolchain()
        {
            if (Application.platform != RuntimePlatform.WindowsEditor) return true;
            string x86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)") ?? @"C:\Program Files (x86)";
            bool visualStudio = File.Exists(Path.Combine(x86, @"Microsoft Visual Studio\Installer\vswhere.exe"));
            string kits = Path.Combine(x86, @"Windows Kits\10\Include");
            bool sdk = Directory.Exists(kits) && Directory.GetDirectories(kits, "10.0.*").Length > 0;
            return visualStudio && sdk;
        }

        /// <summary>"0.3.1" from the newest tag named demo-v0.3.1, or null if there is no such tag or no git.</summary>
        private static string VersionFromTag()
        {
            try
            {
                var git = new Process
                {
                    StartInfo = new ProcessStartInfo("git", "describe --tags --abbrev=0 --match demo-v*") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true },
                };
                git.Start();
                string tag = git.StandardOutput.ReadToEnd().Trim();
                git.WaitForExit(5000);
                return git.ExitCode == 0 && tag.StartsWith("demo-v", StringComparison.Ordinal) && tag.Length > 6 ? tag.Substring(6) : null;
            }
            catch (Exception)
            {
                return null;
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
