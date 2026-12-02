using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// Lets the long jobs of this project be started from outside the editor, by a file: write one word into
    /// <c>Library/BreakerCommand.txt</c> and the open editor does it and writes how it went into
    /// <c>Library/BreakerCommand.result</c>. For scripts and tools that prepare a build without anyone clicking
    /// through the menus.
    /// <para>Commands: <c>rebuild-demo</c> (generate the demo map again, without asking: anything changed by hand
    /// in that scene is lost), <c>rebuild-menu</c> (the main menu scene), <c>build-demo</c> (the demo player),
    /// <c>refresh</c> (notice changed scripts and compile them, without the window having to come to the front).</para>
    /// <c>open &lt;scene path&gt;</c> opens a scene. <c>shot &lt;file&gt; &lt;object&gt; &lt;x&gt; &lt;y&gt; &lt;z&gt; &lt;yaw&gt; &lt;pitch&gt; [fov]</c>
    /// takes a picture of the open scene into <c>Library/BreakerShots/&lt;file&gt;.png</c>: the camera stands at x y z in
    /// the named object's own space (or in the world if the object is <c>-</c>), turned by yaw and pitch from that
    /// object's forward. So what the builders make can be looked at without anyone at the screen.
    /// Nothing happens while the game is playing or scripts are compiling; the command waits.
    /// </summary>
    [InitializeOnLoad]
    public static class EditorRemote
    {
        private const string CommandPath = "Library/BreakerCommand.txt", ResultPath = "Library/BreakerCommand.result", LoadedPath = "Library/BreakerCommand.loaded";
        private static double _nextLook;

        static EditorRemote()
        {
            EditorApplication.update += Look;
            // Say when this code was loaded: between a compile finishing and the new code being loaded the old code
            // is still running, and whoever sends a command wants it done by the new.
            try { File.WriteAllText(LoadedPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")); } catch (IOException) { }
        }

        private static string OpenScene(string path)
        {
            if (!File.Exists(path)) return "failed: no scene at " + path;
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(path, UnityEditor.SceneManagement.OpenSceneMode.Single);
            return "ok";
        }

        private static string Shot(string[] a)
        {
            if (a.Length < 8) return "failed: shot <file> <object|-> <x> <y> <z> <yaw> <pitch> [fov]";
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            float F(int i) => float.Parse(a[i], inv);
            Vector3 at = new Vector3(F(3), F(4), F(5));
            Quaternion turn = Quaternion.Euler(F(7), F(6), 0f);
            if (a[2] != "-")
            {
                GameObject anchor = GameObject.Find(a[2]);
                if (anchor == null)
                    foreach (Transform t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                        if (t.name == a[2]) { anchor = t.gameObject; break; }
                if (anchor == null) return "failed: nothing in the scene is called " + a[2];
                at = anchor.transform.TransformPoint(at);
                turn = anchor.transform.rotation * turn;
            }
            const int w = 1280, h = 720;
            var go = new GameObject("RemoteShot") { hideFlags = HideFlags.HideAndDontSave };
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            try
            {
                Camera cam = go.AddComponent<Camera>();
                cam.transform.SetPositionAndRotation(at, turn);
                cam.fieldOfView = a.Length > 8 ? F(8) : 70f;
                cam.nearClipPlane = 0.05f;
                cam.farClipPlane = 6000f;
                cam.targetTexture = rt;
                go.AddComponent<UnityEngine.Rendering.HighDefinition.HDAdditionalCameraData>();
                // Several frames: the exposure has to find its level.
                for (int i = 0; i < 12; i++) cam.Render();
                RenderTexture was = RenderTexture.active;
                RenderTexture.active = rt;
                var picture = new Texture2D(w, h, TextureFormat.RGB24, false);
                picture.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                picture.Apply();
                RenderTexture.active = was;
                Directory.CreateDirectory("Library/BreakerShots");
                string path = "Library/BreakerShots/" + a[1] + ".png";
                File.WriteAllBytes(path, picture.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(picture);
                return "ok " + path;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
        }

        private static void Look()
        {
            if (EditorApplication.timeSinceStartup < _nextLook) return;
            _nextLook = EditorApplication.timeSinceStartup + 1.0;
            if (!File.Exists(CommandPath) || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            string command;
            try { command = File.ReadAllText(CommandPath).Trim(); File.Delete(CommandPath); }
            catch (IOException) { return; }             // still being written: next time
            string result;
            try
            {
                switch (command)
                {
                    case "refresh":
                        // Look for changed files now (the editor otherwise only does when its window comes to the front).
                        AssetDatabase.Refresh();
                        result = "ok";
                        break;
                    case "rebuild-demo":
                        result = HaulerTestSceneBuilder.BuildWorld("Demo", 44, false, true) ? "ok" : "failed: the demo map could not be built (see the Console)";
                        break;
                    case "rebuild-menu":
                        MenuSceneBuilder.Build();
                        result = "ok";
                        break;
                    case "build-demo":
                        string problem = CiBuild.BuildDemo("build/Demo/breaker2.exe");
                        result = problem == null ? "ok" : "failed: " + problem;
                        break;
                    default:
                        result = command.StartsWith("shot ", StringComparison.Ordinal) ? Shot(command.Split(' '))
                               : command.StartsWith("open ", StringComparison.Ordinal) ? OpenScene(command.Substring(5).Trim())
                               : "failed: unknown command '" + command + "'";
                        break;
                }
            }
            catch (Exception e)
            {
                result = "failed: " + e.Message;
                Debug.LogException(e);
            }
            File.WriteAllText(ResultPath, $"{command}: {result}\n{DateTime.Now:yyyy-MM-dd HH:mm:ss}\n");
            Debug.Log($"[breaker²] remote command '{command}': {result}");
        }
    }
}
