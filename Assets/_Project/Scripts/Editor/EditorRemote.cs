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

        private static string _lastError = "none";

        static EditorRemote()
        {
            Application.logMessageReceived += (msg, stack, type) => { if (type == LogType.Exception || type == LogType.Error) _lastError = msg + " @ " + (stack ?? "").Split('\n')[0]; };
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

        /// <summary>Moves an automatic's selector to D (once the engine runs, so the starter never fights a gear).</summary>
        private static void InDrive(Breaker.Vehicle.HaulerDriverInput input)
        {
            if (input.Mode == Breaker.Vehicle.DrivingMode.Automatic && input.Selector <= 0)
                input.Command(Breaker.Vehicle.VehicleCommand.ShiftUp);
        }

        /// <summary>Height of the ground itself at (x, z): the terrain where there is one, so a vehicle is never stood on a tree.</summary>
        private static float GroundAt(Vector3 p, LayerMask mask)
        {
            foreach (Terrain t in Terrain.activeTerrains)
            {
                Vector3 o = t.transform.position, s = t.terrainData.size;
                if (p.x >= o.x && p.x <= o.x + s.x && p.z >= o.z && p.z <= o.z + s.z) return o.y + t.SampleHeight(p);
            }
            return Physics.Raycast(new Vector3(p.x, 600f, p.z), Vector3.down, out RaycastHit hit, 1200f, mask, QueryTriggerInteraction.Ignore) ? hit.point.y : 50f;
        }

        private static Breaker.Vehicle.VehicleController _goto;
        private static Vector2 _gotoAt;
        private static float _gotoThrottle, _gotoRadius, _gotoStuck;
        /// <summary>Where the autopilot stands: "driving 140 m", "there", "stuck", or "" when off.</summary>
        private static string _gotoState = "";

        /// <summary>
        /// A crude autopilot for testing from the remote: steer at the point, ease off for sharp turns, back up and try
        /// again when it has not moved for a few seconds, and stop with the brake on when it gets there.
        /// </summary>
        private static void GotoTick()
        {
            if (!EditorApplication.isPlaying || _goto == null) { EditorApplication.update -= GotoTick; _gotoState = ""; return; }
            Transform t = _goto.transform;
            Vector2 to = _gotoAt - new Vector2(t.position.x, t.position.z);
            float dist = to.magnitude;
            Breaker.Vehicle.HaulerDriverInput.DevPedals = true;
            if (dist < _gotoRadius)
            {
                Breaker.Vehicle.HaulerDriverInput.DevThrottle = 0f;
                Breaker.Vehicle.HaulerDriverInput.DevSteer = 0f;
                Breaker.Vehicle.HaulerDriverInput.DevBrake = 1f;
                _gotoState = "there";
                _goto = null;
                EditorApplication.update -= GotoTick;
                return;
            }
            Vector3 fwd = t.forward;
            float err = Vector2.SignedAngle(new Vector2(fwd.x, fwd.z), to);      // + = target to the left
            float speed = _goto.ForwardSpeed;
            _gotoStuck = Mathf.Abs(speed) < 0.5f ? _gotoStuck + 0.02f : Mathf.Max(0f, _gotoStuck - 0.04f);
            bool backing = _gotoStuck > 4f && _gotoStuck < 6f;          // rocking it out: full power, wheel the other way
            if (_gotoStuck >= 6f) _gotoStuck = 0f;
            Breaker.Vehicle.HaulerDriverInput.DevSteer = Mathf.Clamp(-err / 35f, -1f, 1f) * (backing ? -1f : 1f);
            Breaker.Vehicle.HaulerDriverInput.DevThrottle = backing ? 1f : _gotoThrottle * Mathf.Lerp(1f, 0.55f, Mathf.Abs(err) / 90f);
            Breaker.Vehicle.HaulerDriverInput.DevBrake = 0f;
            _gotoState = backing ? "stuck" : $"driving {dist:0} m";
        }

        private static Camera _photoCam;
        private static RenderTexture _photoRt;
        private static int _photoFrames;
        private static string _photoPath;

        /// <summary>
        /// The game camera rendered into a texture of its own for a few frames (so its temporal filtering settles),
        /// then saved: a clean picture at any size, with none of the on-screen panels, which draw over the screen and
        /// not into the camera.
        /// </summary>
        private static string Photo(Breaker.Vehicle.PlayerRig rig, string file, int w, int h, int frames)
        {
            Camera cam = rig != null && rig.View != null ? rig.View : Camera.main;
            if (cam == null) return "failed: no camera";
            if (_photoRt != null) return "failed: a photo is still being taken";
            Directory.CreateDirectory("Library/BreakerShots");
            _photoPath = "Library/BreakerShots/" + file + ".png";
            if (File.Exists(_photoPath)) File.Delete(_photoPath);
            _photoRt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { name = "BreakerPhoto" };
            _photoCam = cam;
            _photoFrames = Mathf.Max(2, frames);
            cam.targetTexture = _photoRt;
            EditorApplication.update -= PhotoTick; EditorApplication.update += PhotoTick;
            return "ok " + _photoPath;
        }

        private static void PhotoTick()
        {
            if (_photoRt == null) { EditorApplication.update -= PhotoTick; return; }
            if (EditorApplication.isPlaying && _photoCam != null && --_photoFrames > 0) return;
            EditorApplication.update -= PhotoTick;
            if (_photoCam != null)
            {
                RenderTexture was = RenderTexture.active;
                RenderTexture.active = _photoRt;
                var tex = new Texture2D(_photoRt.width, _photoRt.height, TextureFormat.RGB24, false, false);
                tex.ReadPixels(new Rect(0, 0, _photoRt.width, _photoRt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = was;
                File.WriteAllBytes(_photoPath, tex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(tex);
                _photoCam.targetTexture = null;
            }
            _photoRt.Release();
            UnityEngine.Object.DestroyImmediate(_photoRt);
            _photoRt = null;
            _photoCam = null;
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
                case "part":
                    // game part <bone>: open or shut that part of the vehicle the player sits in (engine_lid, hood, glovebox_lid...)
                    {
                        var parts = rig != null && rig.Current != null ? rig.Current.GetComponent<Breaker.Vehicle.VehicleParts>() : null;
                        if (parts == null) return "failed: not in a vehicle with parts";
                        foreach (var p in parts.Parts)
                            if (a.Length > 2 && p.Spec.Bone == a[2]) { parts.Toggle(p); return "ok"; }
                        return "failed: no part " + (a.Length > 2 ? a[2] : "(none given)");
                    }
                case "lamps":
                    // game lamps on|off: hazards, headlamps on main beam and the park brake latched, to light the tell-tales
                    {
                        var el = rig != null && rig.Current != null ? rig.Current.GetComponent<Breaker.Vehicle.VehicleElectrics>() : null;
                        var cab = rig != null && rig.Current != null ? rig.Current.GetComponent<Breaker.Vehicle.VehicleCabin>() : null;
                        if (el == null) return "failed: not in a vehicle";
                        bool on = a.Length > 2 && a[2] == "on";
                        el.Hazard = on; el.HighBeam = on;
                        el.Lights = on ? Breaker.Vehicle.LightSwitch.Low : Breaker.Vehicle.LightSwitch.Off;
                        if (cab != null) cab.ParkBrake = on;
                        return "ok";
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
                    else if (what == "answer") phone.DevAnswer();
                    else if (what == "wheelup" || what == "wheeldown" || what == "lmb" || what == "rmb") phone.DevMouse(what);
                    else return "failed: game phone out|in|answer|call|text|down|open|back|torch|wheelup|wheeldown|lmb|rmb";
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
                case "cam":
                    // game cam off | fixed|ride|track <x y z> <look x y z> [fov]: a camera for pictures (see PlayerRig.DevCamera)
                    {
                        if (rig == null) return "failed: no player";
                        string how = a.Length > 2 ? a[2] : "off";
                        int mode = how == "fixed" ? 1 : how == "ride" ? 2 : how == "track" ? 3 : 0;
                        if (mode != 0 && a.Length < 9) return "failed: game cam fixed|ride|track x y z lx ly lz [fov]";
                        rig.DevCamera(mode, new Vector3(F(3), F(4), F(5)), new Vector3(F(6), F(7), F(8)), a.Length > 9 ? F(9) : 0f);
                        return "ok";
                    }
                case "hud":
                    // game hud on|off: every on-screen panel, for clean pictures
                    {
                        bool on = a.Length > 2 && a[2] == "on";
                        foreach (var doc in UnityEngine.Object.FindObjectsByType<UnityEngine.UIElements.UIDocument>(FindObjectsSortMode.None))
                            if (doc.rootVisualElement != null) doc.rootVisualElement.style.display = on ? UnityEngine.UIElements.DisplayStyle.Flex : UnityEngine.UIElements.DisplayStyle.None;
                        return "ok";
                    }
                case "engine":
                    // game engine: running, park brake off, in D (the vehicle the player sits in)
                    {
                        var input = rig != null && rig.Current != null ? rig.Current.GetComponent<Breaker.Vehicle.HaulerDriverInput>() : null;
                        if (input == null) return "failed: not at the wheel of a truck";
                        var ctl = input.GetComponent<Breaker.Vehicle.VehicleController>();
                        input.Mode = Breaker.Vehicle.DrivingMode.Automatic;
                        if (ctl != null) ctl.DevStartEngine();
                        if (input.Cabin != null) { input.Cabin.ParkBrake = false; input.Cabin.ParkHold = 0f; }
                        if (ctl != null && ctl.Sim != null && ctl.Sim.Engine.Running) InDrive(input);
                        var sim = ctl != null ? ctl.Sim : null;
                        return sim == null ? "ok" : $"ok running {sim.Engine.Running} rpm {sim.EngineRpm:0} gear {sim.Transmission.Gear} selector {input.Selector} speed {ctl.ForwardSpeed:0.0} park {(input.Cabin != null && input.Cabin.ParkBrake)} brake {ctl.LastControls.Brake:0.00}";
                    }
                case "pedal":
                    // game pedal <throttle> <steer> [brake] | game pedal off
                    if (a.Length > 2 && a[2] == "off") { Breaker.Vehicle.HaulerDriverInput.DevPedals = false; return "ok"; }
                    Breaker.Vehicle.HaulerDriverInput.DevPedals = true;
                    Breaker.Vehicle.HaulerDriverInput.DevThrottle = Mathf.Clamp01(F(2));
                    Breaker.Vehicle.HaulerDriverInput.DevSteer = Mathf.Clamp(F(3), -1f, 1f);
                    Breaker.Vehicle.HaulerDriverInput.DevBrake = Mathf.Clamp01(F(4));
                    return "ok";
                case "hold":
                    // game hold: what the player's right hand is holding, where it was asked to be and where it is
                    {
                        var body = rig != null ? rig.GetComponent<Breaker.Vehicle.PlayerBody>() : null;
                        if (body == null) return "failed: no body";
                        var hand = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None);
                        Transform shown = null;
                        foreach (var t in hand) if (t.name == "hand_R" && t.root.name == "PlayerBody") shown = t;
                        return $"ok holding {body.Holding} enabled {body.enabled} down {body.Down} wrist {body.HoldWrist.ToString("0.00")} hand {(shown != null ? shown.position.ToString("0.00") : "?")} cup {(Breaker.Vehicle.HeldCup.Instance != null && Breaker.Vehicle.HeldCup.Instance.InHand)}";
                    }
                case "results":
                    // game results: the end-of-day card, as day one shows it, with made-up figures
                    Breaker.Vehicle.DayResults.Show("DAY ONE  ·  THE VILLAGE IS CUT OFF", new[] { ("THE VILLAGE HAS ITS BRIDGE", true), ("NO MORE THAN ONE RECOVERY", true), ("NO RECOVERY, INSIDE 11 HOURS", false) }, new[] { ("TIME ON THE JOB", "11 H 12 M"), ("RECOVERIES PAID FOR", "0"), ("DRIVERS LOST", "0") }, ("EARNED", "1,840"));
                    return "ok";
                case "ending":
                    // game ending: the demo's ending (fade, credits, then the main menu on a key)
                    Breaker.Vehicle.DemoEnding.Play();
                    return "ok";
                case "dent":
                case "smash":
                    // game dent <depth> [side x] [height y] [along z]: dent the vehicle the player sits in, at a point in its own frame (front left by default), pushed in from outside
                    {
                        var ctl = rig != null && rig.Current != null ? rig.Current.GetComponent<Breaker.Vehicle.VehicleController>() : null;
                        var dmg = ctl != null ? ctl.GetComponent<Breaker.Vehicle.VehicleDamage>() : null;
                        if (dmg == null) return "failed: not in a vehicle with damage";
                        Bounds b = new Bounds(ctl.transform.position, Vector3.zero);
                        foreach (var r in ctl.GetComponentsInChildren<MeshRenderer>()) b.Encapsulate(r.bounds);
                        Vector3 local = new Vector3(a.Length > 3 ? F(3) : -0.6f, a.Length > 4 ? F(4) : 0.9f, a.Length > 5 ? F(5) : 99f);
                        Vector3 world = ctl.transform.TransformPoint(local);
                        // Start from outside the body and find the skin along the push.
                        Vector3 inward = local.z > 50f ? -ctl.transform.forward : -ctl.transform.right * Mathf.Sign(local.x);
                        if (local.z > 50f) world = ctl.transform.TransformPoint(new Vector3(local.x, local.y, 0f)) + ctl.transform.forward * (b.extents.magnitude + 2f);
                        else world -= inward * 2f;
                        Vector3 at = world;
                        foreach (var h in Physics.RaycastAll(world, inward, 12f, ~0, QueryTriggerInteraction.Ignore))
                            if (h.collider.transform.IsChildOf(ctl.transform) && (at == world || h.distance < Vector3.Distance(world, at))) at = h.point;
                        if (a.Length > 1 && a[1] == "smash")
                        {
                            // game smash <m/s> [side x] [height y] [along z]: a hit of that closing speed against a wall there: dent, glass, parts
                            float ms = F(2);
                            var brk = ctl.GetComponent<Breaker.Vehicle.VehicleBreakage>();
                            dmg.Dent(at, inward, Mathf.Min(dmg.MaxDepth, dmg.DepthPerMs * Mathf.Max(0f, ms - dmg.DentFrom)), Mathf.Min(dmg.MaxRadius, dmg.BaseRadius + dmg.RadiusPerMs * ms));
                            if (brk != null) brk.Hit(at, inward, ms, 1f);
                            return $"ok dents {dmg.Dents} panes {(brk != null ? brk.PanesBroken : -1)} parts {(brk != null ? brk.PartsLost : -1)} at {ctl.transform.InverseTransformPoint(at).ToString("0.00")}";
                        }
                        dmg.Dent(at, inward, F(2), 0.35f);
                        return $"ok dents {dmg.Dents} worst {dmg.Worst:0.00} at {ctl.transform.InverseTransformPoint(at).ToString("0.00")}";
                    }
                case "trial":
                    // game trial [launch | roll <km/h> | run <s>]: a timed driving trial (DriveTrial); alone, the last result
                    return DriveTrial.Run(a, rig != null && rig.Current != null ? rig.Current.GetComponent<Breaker.Vehicle.VehicleController>() : null);
                case "spot":
                    // game spot road|wild: somewhere clear to run a trial, as "x z yaw" for game tp
                    return DriveTrial.Spot(a.Length > 2 ? a[2] : "road", rig != null ? rig.transform.position : Vector3.zero);
                case "perf":
                    // game perf | game perf reset | game perf off|on <what> [value]: frame time and what costs it (PerfProbe)
                    return PerfProbe.Run(a);
                case "map":
                case "guide":
                    // game map: the road network, the story's place and the way to it along the roads (what the phone's map draws)
                    {
                        var sb = new System.Text.StringBuilder("ok");
                        var net = Breaker.Vehicle.RoadNetwork.Instance;
                        var story = Breaker.Vehicle.StoryDirector.Instance;
                        var dg = UnityEngine.Object.FindFirstObjectByType<Breaker.Vehicle.DeliveryGame>();
                        sb.Append($" roads {(net != null ? net.Count : -1)} goal {(story != null ? story.Goal : -9)}");
                        if (net != null && dg != null)
                        {
                            Vector3 here = dg.Here();
                            int nr = net.Nearest(here, 400f);
                            sb.Append($" here {here:0} nearestRoad {(nr >= 0 ? Vector3.Distance(here, net.At(nr)).ToString("0") : "none")}");
                            if (story != null && story.Goal >= 0)
                            {
                                var route = new System.Collections.Generic.List<Vector3>();
                                net.Route(here, dg.SiteAt(story.Goal), 20000f, route);
                                sb.Append($" goalAt {dg.SiteAt(story.Goal):0} route {route.Count} reachable {net.Reachable} pts {(route.Count > 0 ? route[0].ToString("0") : "-")} {(route.Count > 10 ? route[10].ToString("0") : "-")} {(route.Count > 25 ? route[25].ToString("0") : "-")}");
                            }
                        }
                        { var vm = UnityEngine.Object.FindFirstObjectByType<Breaker.Vehicle.VehicleMirrors>(); sb.Append($" mirrors {(vm != null ? vm.Report : "none")}"); }
                        foreach (var p in UnityEngine.Object.FindObjectsByType<UnityEngine.Rendering.HighDefinition.PlanarReflectionProbe>(FindObjectsSortMode.None))
                            sb.Append($" | probe {p.transform.parent?.name} pos {p.transform.position:0.00} fwd {p.transform.forward:0.00} tex {(p.realtimeTexture != null ? p.realtimeTexture.width.ToString() : "null")} box {p.settings.influence.boxSize:0.00}");
                        return sb.ToString();
                    }
                case "vehicles":
                    // game vehicles: each vehicle, where it stands, which way it faces, and how far it can go ahead and back
                    {
                        var sb = new System.Text.StringBuilder("ok");
                        foreach (var v in UnityEngine.Object.FindObjectsByType<Breaker.Vehicle.VehicleController>(FindObjectsSortMode.None))
                        {
                            Bounds b = new Bounds(v.transform.position, Vector3.zero);
                            foreach (var c in v.GetComponentsInChildren<Collider>()) if (!c.isTrigger) b.Encapsulate(c.bounds);
                            Vector3 half = new Vector3(1.0f, 0.5f, 0.3f);
                            Vector3 o = v.transform.position + Vector3.up * 1.2f;
                            float Clear(Vector3 dir)
                            {
                                float best = 30f;
                                foreach (var h in Physics.BoxCastAll(o, half, dir, v.transform.rotation, 30f, ~0, QueryTriggerInteraction.Ignore))
                                    if (!h.collider.transform.IsChildOf(v.transform) && !(h.collider is TerrainCollider) && h.distance > 0f) best = Mathf.Min(best, h.distance);
                                return best;
                            }
                            var dmg = v.GetComponent<Breaker.Vehicle.VehicleDamage>(); var el = v.GetComponent<Breaker.Vehicle.VehicleElectrics>();
                            sb.Append($" | {v.name} {v.transform.position.ToString("0.0")} yaw {v.transform.eulerAngles.y:0} ahead {Clear(v.transform.forward):0.0} back {Clear(-v.transform.forward):0.0} dents {(dmg != null ? dmg.Dents : -1)} worst {(dmg != null ? dmg.Worst : 0f):0.00} lamps-out {(el != null ? el.BrokenLamps : 0)}");
                        }
                        return sb.ToString();
                    }
                case "push":
                    // game push <m/s>: a shove forward on the vehicle the player sits in (diagnostics)
                    {
                        var ctl = rig != null && rig.Current != null ? rig.Current.GetComponent<Breaker.Vehicle.VehicleController>() : null;
                        if (ctl == null) return "failed: not in a vehicle";
                        ctl.Body.AddForce(ctl.transform.forward * F(2), ForceMode.VelocityChange);
                        return $"ok sim {Physics.simulationMode} v {ctl.Body.linearVelocity.magnitude:0.00} pos {ctl.Body.position.ToString("0.00")} tf {ctl.transform.position.ToString("0.00")}";
                    }
                case "tp":
                    // game tp <x> <z> <yaw>: the vehicle the player sits in, stood on the ground there
                    {
                        var ctl = rig != null && rig.Current != null ? rig.Current.GetComponent<Breaker.Vehicle.VehicleController>() : null;
                        if (ctl == null) return "failed: not in a vehicle";
                        Vector3 p = new Vector3(F(2), 500f, F(3));
                        p.y = GroundAt(p, ctl.GroundMask) + 1.2f;
                        ctl.DevTeleport(p, F(4));
                        return "ok " + p.ToString("0.0");
                    }
                case "goto":
                    // game goto <x> <z> [throttle] [stop radius] | game goto off: steer the vehicle the player drives to a point
                    {
                        if (a.Length > 2 && a[2] == "off") { _goto = null; Breaker.Vehicle.HaulerDriverInput.DevPedals = false; return "ok"; }
                        var ctl = rig != null && rig.Current != null ? rig.Current.GetComponent<Breaker.Vehicle.VehicleController>() : null;
                        if (ctl == null) return "failed: not in a vehicle";
                        _goto = ctl;
                        _gotoAt = new Vector2(F(2), F(3));
                        _gotoThrottle = a.Length > 4 ? F(4) : 0.6f;
                        _gotoRadius = a.Length > 5 ? F(5) : 12f;
                        _gotoStuck = 0f;
                        EditorApplication.update -= GotoTick; EditorApplication.update += GotoTick;
                        return "ok";
                    }
                case "mudspots":
                    // game mudspots: where the mud is (centre, size, facing), for driving through it
                    {
                        var sb = new System.Text.StringBuilder("ok");
                        foreach (var m in Breaker.Vehicle.MudField.All)
                            sb.Append($" | {m.transform.position.x:0},{m.transform.position.z:0} {m.Size.x:0}x{m.Size.y:0} yaw {m.transform.eulerAngles.y:0}");
                        return sb.ToString();
                    }
                case "story":
                    // game story | game story stage <Hut|Mast|Section|Supply|DayDone>: where day 1 stands, the yards, the loads
                    {
                        var story = Breaker.Vehicle.StoryDirector.Instance;
                        var dg = UnityEngine.Object.FindFirstObjectByType<Breaker.Vehicle.DeliveryGame>();
                        if (story == null || dg == null) return "failed: no story or delivery game";
                        if (a.Length > 3 && a[2] == "stage")
                        {
                            if (!System.Enum.TryParse(a[3], true, out Breaker.Vehicle.StoryDirector.Stage s)) return "failed: Hut|Mast|Section|Supply|DayDone";
                            story.DevSet(s);
                        }
                        var ph = Breaker.Vehicle.Phone.Instance;
                        var sb = new System.Text.StringBuilder($"ok stage {story.Now} | goto {(_gotoState == "" ? "-" : _gotoState)} | \"{story.Objective}\" | money {dg.Money} | truck {dg.TruckName}");
                        sb.Append($" | cargo {(dg.Cargo != null && dg.Cargo.Type != null ? dg.Cargo.What + " -> " + dg.SiteName(dg.To) : "-")} | here {dg.SiteName(dg.SiteHere)} handling {dg.Handling:0.00}");
                        sb.Append($" | phone {(ph == null ? "-" : ph.Ringing ? "RINGING" : ph.InCall ? "in call" : "idle")} bars {Breaker.Vehicle.Coverage.Bars}");
                        for (int i = 0; i < dg.Offers.Count; i++) sb.Append($" | offer{i} {dg.Offers[i].Cargo.Name} -> {dg.SiteName(dg.Offers[i].To)} {dg.Offers[i].Pay}");
                        if (a.Length > 2 && a[2] == "sites")
                            for (int i = 0; i < dg.SiteCount; i++) sb.Append($" | {i} {dg.SiteName(i)} {dg.SiteAt(i).x:0},{dg.SiteAt(i).z:0}{(dg.Known(i) ? "" : " (unknown)")}");
                        return sb.ToString();
                    }
                case "load":
                    // game load <0..2>: take that offered load, as the 1-3 keys do
                    {
                        var dg = UnityEngine.Object.FindFirstObjectByType<Breaker.Vehicle.DeliveryGame>();
                        if (dg == null || dg.Offers.Count == 0) return "failed: no loads offered here (stop inside a yard, empty)";
                        dg.Choose((int)F(2));
                        return "ok";
                    }
                case "tpsite":
                    // game tpsite <site name part> [ahead metres] [yaw]: the vehicle stood at a yard
                    {
                        var dg = UnityEngine.Object.FindFirstObjectByType<Breaker.Vehicle.DeliveryGame>();
                        var ctl = rig != null && rig.Current != null ? rig.Current.GetComponent<Breaker.Vehicle.VehicleController>() : null;
                        if (dg == null || ctl == null) return "failed: not in a vehicle";
                        int site = -1;
                        for (int i = 0; i < dg.SiteCount; i++) if (dg.SiteName(i).IndexOf(a.Length > 2 ? a[2] : "", System.StringComparison.OrdinalIgnoreCase) >= 0) { site = i; break; }
                        if (site < 0) return "failed: no such site";
                        float yaw = a.Length > 4 ? F(4) : 0f, ahead = a.Length > 3 ? F(3) : 0f;
                        Vector3 p = dg.SiteAt(site) - Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * ahead;
                        p.y = 500f;
                        p.y = GroundAt(p, ctl.GroundMask) + 1.2f;
                        ctl.DevTeleport(p, yaw);
                        return $"ok {dg.SiteName(site)} {p.ToString("0")}";
                    }
                case "photo":
                    // game photo <file> [w h] [frames]: the view without any on-screen panel, at w x h (default 3840 x 2160)
                    return Photo(rig, a.Length > 2 ? a[2] : "photo", a.Length > 4 ? (int)F(3) : 3840, a.Length > 4 ? (int)F(4) : 2160, a.Length > 5 ? (int)F(5) : 12);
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
                        result = (EditorApplication.isPlaying ? (_startedHere ? "ok playing (started from here)" : "ok playing (started by hand)") : "ok idle") +(EditorApplication.isPaused ? " PAUSED" : "") + " | last error: " + _lastError;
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
                    case "rebuild-banz":
                        // The BANZ prefab again from its model, configs and all (the scenes that place it follow)
                        result = HaulerTestSceneBuilder.RebuildVehicle("BANZ") ?? "ok";
                        break;
                    case "rebuild-forilla":
                        result = HaulerTestSceneBuilder.RebuildVehicle("FORILLA") ?? "ok";
                        break;
                    case "rebuild-grog":
                        result = HaulerTestSceneBuilder.RebuildVehicle("GROG") ?? "ok";
                        break;
                    case "weather-cars":
                        result = CarWeathering.Run();
                        break;
                    case "rebuild-menu":
                        MenuSceneBuilder.Build();
                        result = "ok";
                        break;
                    case "bake-roads":
                        result = RoadBake.Bake();
                        break;
                    case "add-ford":
                        // The demo's ford into the map as it stands, then its roads baked again (FordPatch)
                        result = FordPatch.Apply();
                        if (result.StartsWith("ok", StringComparison.Ordinal)) result += " | roads: " + RoadBake.Bake();
                        break;
                    case "prop-lods":
                        // A far level of detail into each scanned prop's prefab (WorldProps; run tools/blender/common/prop_lod.py first)
                        result = WorldProps.AddLods();
                        break;
                    case "render-settings":
                        result = RenderTuning.Apply();
                        break;
                    case "build-bench":
                        string benchProblem = CiBuild.BuildBench();
                        result = benchProblem == null ? "ok" : "failed: " + benchProblem;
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
