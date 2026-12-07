using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Breaker.Vehicle.Sim;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The mud's test drive (design/quick-specs/mud-bearing-2026-12-07.md). Started with <c>-mudbench &lt;folder&gt;</c>, the
    /// built game loads the demo map and drives every vehicle on it straight through fresh mud fields twice: gently
    /// (low range, first gear, throttle <see cref="Gentle"/>) and flat out (full throttle, the wheels free to spin). Twice
    /// a second it logs the speed, how far the tyres sit below the mud's resting surface, and how many wheels are in
    /// the mud. It takes a picture in the mud and one at the end, writes mud-bench.txt to the folder, then quits. It only
    /// watches and drives: nothing in it is reached without the flag.
    /// </summary>
    public sealed class MudBench : MonoBehaviour
    {
        private const string Scene = "Map_Demo";
        /// <summary>The throttle for the gentle run, and how long any run may take (s).</summary>
        public const float Gentle = 0.5f, RunFor = 30f;
        /// <summary>Below this speed (km/h) for <see cref="StuckAfter"/> s in the mud, the truck is stuck.</summary>
        public const float StuckBelow = 0.5f, StuckAfter = 6f;

        private string _dir;
        private Camera _cam;
        private VehicleController _drive;
        private MudField _field;
        private float _throttle;
        private bool _shift, _reverse;
        private readonly StringBuilder _log = new StringBuilder();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            string dir = Arg("-mudbench");
            if (string.IsNullOrEmpty(dir)) return;
            var go = new GameObject("MudBench");
            DontDestroyOnLoad(go);
            go.AddComponent<MudBench>()._dir = dir;
        }

        private static string Arg(string flag)
        {
            string[] a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == flag) return a[i + 1];
            return null;
        }

        private void Say(string line)
        {
            _log.AppendLine(line);
            Debug.Log("[breaker²] MUD " + line);
        }

        private static IEnumerator Wait(float seconds)
        {
            float until = Time.time + seconds;
            while (Time.time < until) yield return null;
        }

        private IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            var tex = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0f, 0f, Screen.width, Screen.height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(_dir, $"mud-{name}.png"), tex.EncodeToPNG());
            Destroy(tex);
        }

        private IEnumerator Start()
        {
            Directory.CreateDirectory(_dir);
            Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
            yield return SceneManager.LoadSceneAsync(Scene);
            for (int i = 0; i < 300; i++) yield return null;

            // Our own camera, a copy of the game's, so nothing the player rig does moves it.
            Camera game = Camera.main;
            var go = new GameObject("MudCamera");
            _cam = go.AddComponent<Camera>();
            var hd = go.AddComponent<HDAdditionalCameraData>();
            if (game != null)
            {
                _cam.CopyFrom(game);
                var gameHd = game.GetComponent<HDAdditionalCameraData>();
                if (gameHd != null) gameHd.CopyTo(hd);
                foreach (Camera c in FindObjectsByType<Camera>(FindObjectsSortMode.None)) if (c != _cam) c.enabled = false;
                game.tag = "Untagged";
            }
            _cam.fieldOfView = 55f;
            go.tag = "MainCamera";
            RenderBudget.Dress(_cam);

            var vehicles = new List<VehicleController>(FindObjectsByType<VehicleController>(FindObjectsSortMode.None));
            vehicles.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            string only = Arg("-mudonly");                                // e.g. -mudonly banz,hauler
            if (!string.IsNullOrEmpty(only)) vehicles.RemoveAll(v => System.Array.FindIndex(only.ToLowerInvariant().Split(','), o => v.name.ToLowerInvariant().Contains(o.Trim())) < 0);
            Vector3 home = Vector3.zero;
            foreach (VehicleController v in vehicles) home += v.transform.position / Mathf.Max(1, vehicles.Count);
            var fields = new List<MudField>();
            foreach (MudField f in MudField.All) if (f.Size.y >= 40f) fields.Add(f);
            fields.Sort((a, b) => (a.transform.position - home).sqrMagnitude.CompareTo((b.transform.position - home).sqrMagnitude));
            Say($"{vehicles.Count} vehicles, {MudField.All.Count} mud fields ({fields.Count} long enough), wetness {Weather.Wetness:0.00} rain {Weather.Rain:0.00}");

            // -mudset Sink=0.18,DigRate=0.025,DigFrom=1.5: try other values on every field without a new build.
            string set = Arg("-mudset");
            if (!string.IsNullOrEmpty(set))
                foreach (string kv in set.Split(','))
                {
                    string[] p = kv.Split('=');
                    if (p.Length != 2 || !float.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float x)) continue;
                    foreach (MudField f in MudField.All)
                        switch (p[0])
                        {
                            case "Sink": f.Sink = x; break;
                            case "DigRate": f.DigRate = x; break;
                            case "DigFrom": f.DigFrom = x; break;
                            case "BellyDrag": f.BellyDrag = x; break;
                            case "ClingDepth": f.ClingDepth = x; break;
                            case "SinkLoad": f.SinkLoad = x; break;
                            case "BellyMax": f.BellyMax = x; break;
                        }
                }
            MudField f0 = MudField.All.Count > 0 ? MudField.All[0] : null;
            if (f0 != null) Say($"values: Sink {f0.Sink} SinkLoad {f0.SinkLoad} DigRate {f0.DigRate} DigFrom {f0.DigFrom} BellyDrag {f0.BellyDrag} BellyMax {f0.BellyMax} ClingDepth {f0.ClingDepth}");

            int next = 0;
            foreach (VehicleController v in vehicles)
            {
                if (v.Sim == null || v.Body == null) continue;
                for (int run = 0; run < 2 && next < fields.Count; run++)
                {
                    bool gentle = run == 0;
                    yield return Drive(v, fields[next++], gentle);
                }
            }
            Say("done");
            File.WriteAllText(Path.Combine(_dir, "mud-bench.txt"), _log.ToString());
            yield return Wait(0.5f);
            Application.Quit();
        }

        private IEnumerator Drive(VehicleController v, MudField field, bool gentle)
        {
            string tag = $"{v.name.ToLowerInvariant()}-{(gentle ? "gentle" : "floored")}";
            Transform ft = field.transform;
            Vector3 fwd = Vector3.ProjectOnPlane(ft.forward, Vector3.up).normalized;
            Vector3 start = ft.TransformPoint(new Vector3(0f, 0f, -0.5f * field.Size.y - 7f));
            int mask = ~(1 << v.gameObject.layer) & ~(1 << 2);
            if (Physics.Raycast(start + Vector3.up * 40f, Vector3.down, out RaycastHit hit, 80f, mask, QueryTriggerInteraction.Ignore)) start = hit.point;

            // Hands off the truck: the bench works its pedals.
            foreach (HaulerDriverInput d in v.GetComponents<HaulerDriverInput>()) d.enabled = false;
            foreach (VehicleInputSource s in v.GetComponents<VehicleInputSource>()) s.enabled = false;
            VehicleCabin cabin = v.GetComponent<VehicleCabin>();
            if (cabin != null) { cabin.ParkBrake = false; cabin.ParkHold = 0f; }

            Quaternion rot = Quaternion.LookRotation(fwd, Vector3.up);
            Vector3 pos = start + Vector3.up * 1.0f;
            v.Body.position = pos;
            v.Body.rotation = rot;
            v.transform.SetPositionAndRotation(pos, rot);
            v.Body.linearVelocity = Vector3.zero;
            v.Body.angularVelocity = Vector3.zero;
            v.Sim.Reset(true);
            v.Sim.Transmission.ClutchAssist = true;
            _drive = v;
            _field = field;
            _throttle = 0f;
            _shift = true;
            yield return Wait(3f);                                  // the field wakes for the truck beside it and surveys its bed

            _throttle = gentle ? Gentle : 1f;
            float t = 0f, slow = 0f, nextLog = 0f, deepest = 0f, sumSink = 0f;
            int samples = 0;
            bool shot = false;
            string result = "ran out of time";
            float half = 0.5f * field.Size.y;
            float limit = RunFor + field.Size.y / 1.4f;                          // time enough at 5 km/h
            bool stuck = false;
            while (t < limit)
            {
                t += Time.deltaTime;
                Vector3 local = ft.InverseTransformPoint(v.transform.position);
                float sink = 0f;
                int inMud = 0, n = Mathf.Min(v.Wheels.Length, v.Sim.Wheels.Length);
                for (int i = 0; i < n; i++)
                {
                    float r = v.Sim.Wheels[i].CurrentRadius;
                    sink += -(ft.InverseTransformPoint(v.Wheels[i].HubWorld).y - r) / n;
                    if (MudField.Plough(v, i, out _, out _) >= 0f) inMud++;
                }
                float kmh = Mathf.Abs(v.SpeedKmh);
                if (inMud > 0)
                {
                    deepest = Mathf.Max(deepest, sink);
                    sumSink += sink; samples++;
                    slow = kmh < StuckBelow ? slow + Time.deltaTime : 0f;
                    if (!shot && local.z > -half + 10f) { shot = true; yield return Shot(tag + "-in"); }
                }
                if (t >= nextLog)
                {
                    nextLog += 0.5f;
                    Say($"{tag} t {t:0.0} z {local.z + half:0.0}/{field.Size.y:0} speed {kmh:0.0} km/h gear {v.GearLabel} sink {sink:0.00} m wheels in mud {inMud}/{n}");
                }
                if (local.z > half + 2f) { result = $"through in {t:0.0} s"; break; }
                if (slow > StuckAfter) { result = $"stuck at {local.z + half:0.0} m of {field.Size.y:0} after {t:0.0} s"; stuck = true; break; }
                yield return null;
            }
            Say($"RESULT {tag}: {result}; mean sink {(samples > 0 ? sumSink / samples : 0f):0.00} m, deepest {deepest:0.00} m");
            yield return Shot(tag + "-end");
            if (stuck)
            {
                // Back out down its own ruts, gently, in reverse.
                _throttle = 0f;
                _reverse = true;
                yield return Wait(1.5f);
                float from = ft.InverseTransformPoint(v.transform.position).z;
                _throttle = Gentle;
                float back = 0f;
                for (float u = 0f; u < 15f && back < 4f; u += Time.deltaTime)
                {
                    back = from - ft.InverseTransformPoint(v.transform.position).z;
                    yield return null;
                }
                Say($"RESULT {tag}-reverse: backed {back:0.0} m {(back >= 4f ? "out" : "— still stuck")}");
                _reverse = false;
            }
            _throttle = 0f;
            _drive = null;
        }

        private void Update()
        {
            if (_drive == null || _field == null) return;
            Transform ft = _field.transform;
            Vector3 local = ft.InverseTransformPoint(_drive.transform.position);
            Vector3 fwd = Vector3.ProjectOnPlane(ft.forward, Vector3.up).normalized;
            float heading = Vector3.SignedAngle(fwd, Vector3.ProjectOnPlane(_drive.transform.forward, Vector3.up), Vector3.up);
            int gear = _drive.Sim != null ? _drive.Sim.Transmission.Gear : 0;
            var input = new DriverInput
            {
                Throttle = _throttle,
                Steer = _reverse ? 0f : Mathf.Clamp(-0.25f * local.x - heading / 25f, -1f, 1f),
                SelectTransfer = _shift ? (int)TransferMode.FourLow : -1,
                ShiftUp = _shift || (!_reverse && gear < 1) ? 1 : 0,
                ShiftDown = _reverse && gear > -1 ? 1 : 0,
            };
            _shift = false;
            _drive.SetInput(input);
        }

        private void LateUpdate()
        {
            if (_drive == null || _cam == null) return;
            Transform t = _drive.transform;
            Vector3 flat = Vector3.ProjectOnPlane(t.forward, Vector3.up).normalized;
            Vector3 side = Vector3.Cross(Vector3.up, flat);
            _cam.transform.position = t.position - flat * 7.5f + side * 5f + Vector3.up * 2.6f;
            _cam.transform.rotation = Quaternion.LookRotation(t.position + Vector3.up * 0.4f - _cam.transform.position, Vector3.up);
        }
    }
}
