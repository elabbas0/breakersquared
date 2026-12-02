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
        private static bool _startedHere { get => SessionState.GetBool("breaker.remote.play", false); set => SessionState.SetBool("breaker.remote.play", value); }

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

        /// <summary>What is on the screen of the running game, interface and all.</summary>
        private static string GameShot(string file)
        {
            Directory.CreateDirectory("Library/BreakerShots");
            string path = "Library/BreakerShots/" + file + ".png";
            if (File.Exists(path)) File.Delete(path);
            ScreenCapture.CaptureScreenshot(path, 2);
            return "ok " + path;
        }

        /// <summary>Put the running game into a state worth a picture: walk, look, stand the camera off, use the phone, set the hour or the body.</summary>
        private static string Game(string[] a)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            float F(int i) => a.Length > i ? float.Parse(a[i], inv) : 0f;
            string verb = a.Length > 1 ? a[1] : "";
            var rig = UnityEngine.Object.FindFirstObjectByType<Breaker.Vehicle.PlayerRig>();
            switch (verb)
            {
                case "move":
                    Breaker.Vehicle.PlayerRig.DevMove = new Vector2(F(2), F(3));
                    Breaker.Vehicle.PlayerRig.DevRun = a.Length > 4 && a[4] == "run";
                    return "ok";
                case "place":
                    if (rig == null) return "failed: no player";
                    rig.DevPlace(new Vector3(F(2), F(3), F(4)));
                    return "ok";
                case "placeat":
                    // game placeat <x> <y> <z> <object path>: a place given in some object's own space
                    if (rig == null) return "failed: no player";
                    GameObject near = GameObject.Find(string.Join(" ", a, 5, a.Length - 5));
                    if (near == null) return "failed: nothing of that name";
                    rig.DevPlace(near.transform.TransformPoint(new Vector3(F(2), F(3), F(4))));
                    return "ok";
                case "turn":
                    // game turn <yaw> <pitch> <file> <count> <seconds apart>: look that way now, and take pictures of what the body does about it
                    if (rig == null) return "failed: no player";
                    rig.DevAim(F(2), F(3));
                    Directory.CreateDirectory("Library/BreakerShots");
                    _burstName = a.Length > 4 ? a[4] : "turn";
                    _burstLeft = a.Length > 5 ? int.Parse(a[5]) : 6;
                    _burstEvery = a.Length > 6 ? F(6) : 0.12f;
                    _burstTaken = 0;
                    _burstNext = 0;
                    return "ok";
                case "drive":
                    // game drive [n]: take the keys of the n-th vehicle (by name) and climb into its driver's seat
                    {
                        if (rig == null) return "failed: no player";
                        var all = new System.Collections.Generic.List<Breaker.Net.NetVehicle>(UnityEngine.Object.FindObjectsByType<Breaker.Net.NetVehicle>(FindObjectsSortMode.None));
                        all.Sort((x, y) => string.CompareOrdinal(x.name, y.name));
                        int pick = a.Length > 2 ? int.Parse(a[2]) : 0;
                        if (pick < 0 || pick >= all.Count) return $"failed: {all.Count} vehicles";
                        Breaker.Net.NetVehicle v = all[pick];
                        if (v.Seat(0) == null) return "failed: no driver's seat";
                        if (rig.Perched) return "failed: stand up from the bench first (game stand)";
                        if (rig.Seated) return "failed: already in a seat (game leave first)";
                        Breaker.Vehicle.CrewKeys.Take(v);
                        rig.DevPlace(v.Seat(0).position - v.transform.right * 1.9f - Vector3.up * 1.2f);
                        rig.Enter(v, 0);
                        return "ok " + v.DisplayName;
                    }
                case "leave":
                    // game leave: get out of the seat
                    if (rig == null || !rig.Seated) return "failed: not in a seat";
                    rig.Leave();
                    return "ok";
                case "stand":
                    // game stand <file> <count> <seconds apart>: get up from the bench now, and take pictures of it
                    if (rig == null || !rig.Perched) return "failed: not sitting on a bench";
                    rig.StandUp();
                    Directory.CreateDirectory("Library/BreakerShots");
                    _burstName = a.Length > 2 ? a[2] : "stand";
                    _burstLeft = a.Length > 3 ? int.Parse(a[3]) : 24;
                    _burstEvery = a.Length > 4 ? F(4) : 0.1f;
                    _burstTaken = 0;
                    _burstNext = 0;
                    return "ok";
                case "aim":
                    if (rig == null) return "failed: no player";
                    rig.DevAim(F(2), F(3));
                    return "ok";
                case "orbit":
                    if (rig == null) return "failed: no player";
                    rig.DevOrbit(a.Length > 2 && a[2] == "on", F(3), F(4), a.Length > 5 ? F(5) : 4f);
                    return "ok";
                case "phone":
                    Breaker.Vehicle.Phone phone = Breaker.Vehicle.Phone.Instance;
                    if (phone == null) return "failed: no phone";
                    string what = a.Length > 2 ? a[2] : "";
                    if (what == "out") phone.Show(true);
                    else if (what == "in") phone.Show(false);
                    else if (what == "call") phone.Call("day1.mast", "MARTA", null);
                    else if (what == "text") phone.Text("TEST MESSAGE. THE SECTION IS ON THE DECK AT THE SAWMILL. M");
                    else if (what == "torch") { phone.Show(true); phone.DevPress(3 - phone.Cursor, true); }
                    else if (what == "down") phone.DevPress(1, false);
                    else if (what == "open") phone.DevPress(0, true);
                    else if (what == "back") phone.DevPress(0, false, true);
                    else if (what == "wheelup" || what == "wheeldown" || what == "lmb" || what == "rmb") phone.DevMouse(what);
                    else return "failed: game phone out|in|call|text|down|open|back|torch|wheelup|wheeldown|lmb|rmb";
                    return "ok";
                case "sip":
                    Breaker.Vehicle.HeldCup.Ensure().Sip();
                    return "ok";
                case "hour":
                    var clock = UnityEngine.Object.FindFirstObjectByType<Breaker.Vehicle.TimeOfDay>();
                    if (clock == null) return "failed: no clock";
                    clock.Hours = F(2);
                    return "ok";
                case "needs":
                    if (Breaker.Vehicle.PlayerNeeds.Instance == null) return "failed: no needs";
                    Breaker.Vehicle.PlayerNeeds.Instance.Body.Thirst = F(2);
                    Breaker.Vehicle.PlayerNeeds.Instance.Body.Hunger = F(3);
                    Breaker.Vehicle.PlayerNeeds.Instance.Body.Warmth = F(4);
                    return "ok";
                case "where":
                    return rig == null ? "failed: no player" : "ok " + rig.transform.position.ToString("0.00") + " " + rig.name;
                default:
                    return "failed: game move|aim|orbit|phone|hour|needs|where";
            }
        }

        // A run of pictures, so many seconds apart: for looking at a movement, which one picture cannot show.
        private static string _burstName;
        private static int _burstLeft, _burstTaken;
        private static double _burstNext, _burstEvery;

        private static void Burst()
        {
            if (_burstLeft <= 0 || !EditorApplication.isPlaying || EditorApplication.timeSinceStartup < _burstNext) return;
            _burstNext = EditorApplication.timeSinceStartup + _burstEvery;
            _burstLeft--;
            ScreenCapture.CaptureScreenshot($"Library/BreakerShots/{_burstName}{_burstTaken++}.png", 1);
        }

        private static void Look()
        {
            Burst();
            if (EditorApplication.timeSinceStartup < _nextLook) return;
            _nextLook = EditorApplication.timeSinceStartup + 0.25;
            if (EditorApplication.isPlaying && _burstLeft > 0) _nextLook = 0;          // every frame while a run of pictures is being taken
            // A game started from here is being watched from outside the editor: it must not stop when the window is behind others.
            if (EditorApplication.isPlaying && _startedHere && !Application.runInBackground) Application.runInBackground = true;
            if (!File.Exists(CommandPath) || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode != EditorApplication.isPlaying) return;          // on the way in or out of play
            string command;
            try { command = File.ReadAllText(CommandPath).Trim(); File.Delete(CommandPath); }
            catch (IOException) { return; }             // still being written: next time
            string result;
            try
            {
                bool forPlay = command == "state" || command == "stop" || command.StartsWith("shot ", StringComparison.Ordinal) || command.StartsWith("gameshot ", StringComparison.Ordinal) || command.StartsWith("game ", StringComparison.Ordinal);
                if (EditorApplication.isPlaying && !forPlay) result = "failed: the game is playing (send stop first)";
                else if (!EditorApplication.isPlaying && (command.StartsWith("gameshot ", StringComparison.Ordinal) || command.StartsWith("game ", StringComparison.Ordinal))) result = "failed: the game is not playing (send play first)";
                else switch (command)
                {
                    case "state":
                        // Is someone playing in the editor? (Whoever sends commands should not walk in on them.)
                        result = EditorApplication.isPlaying ? (_startedHere ? "ok playing (started from here)" : "ok playing (started by hand)") : "ok idle";
                        break;
                    case "play":
                        EditorApplication.ExecuteMenuItem("Window/General/Game");
                        _startedHere = true;
                        EditorApplication.isPlaying = true;
                        result = "ok";
                        break;
                    case "stop":
                        _startedHere = false;
                        EditorApplication.isPlaying = false;
                        result = "ok";
                        break;
                    case "assets":
                        // The small saved assets the game loads by name (the phone's screen material).
                        PhoneAssets.Ensure();
                        AssetDatabase.SaveAssets();
                        result = "ok";
                        break;
                    case "refresh":
                        // Look for changed files now (the editor otherwise only does when its window comes to the front).
                        AssetDatabase.Refresh();
                        result = "ok";
                        break;
                    case "rebuild-demo":
                        result = HaulerTestSceneBuilder.BuildWorld("Demo", 44, false, true) ? "ok" : "failed: the demo map could not be built (see the Console)";
                        break;
                    case "car-materials":
                        // Which materials the vehicles wear, and on what, into Library/BreakerCarMaterials.txt.
                        result = CarWeathering.Survey("Library/BreakerCarMaterials.txt");
                        break;
                    case "weather-cars":
                        result = CarWeathering.Run();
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
                        result = command.StartsWith("gameshot ", StringComparison.Ordinal) ? GameShot(command.Substring(9).Trim())
                               : command.StartsWith("game ", StringComparison.Ordinal) ? Game(command.Split(' '))
                               : command.StartsWith("shot ", StringComparison.Ordinal) ? Shot(command.Split(' '))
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
