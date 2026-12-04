using System.Text;
using Breaker.Vehicle;
using UnityEditor;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// Timed driving trials for checking handling from the editor remote, measured in game time (a remote call takes
    /// seconds, far too slow to time a launch by). <c>game trial launch</c>: full throttle from rest for eight seconds,
    /// then full brake to a stop. <c>game trial roll &lt;km/h&gt;</c>: up to that speed, then full lock for six seconds,
    /// noting the most the body leans. <c>game trial run &lt;s&gt;</c>: full throttle for that long, noting how far it
    /// got and how wild the ground was. <c>game trial</c> alone reports the last trial. <c>game spot road|wild</c>
    /// finds a clear straight to run on. Spec: design/quick-specs/handling-and-wild-ground-2026-12-04.md.
    /// </summary>
    public static class DriveTrial
    {
        private static VehicleController _v;
        private static string _kind = "", _result = "none";
        private static int _phase;
        private static float _t0, _phaseAt, _next, _target, _hold, _maxLean, _dist, _wild;
        private static int _wildN;
        private static Vector3 _last;
        private static StringBuilder _log;

        /// <summary>Start a trial on <paramref name="v"/> or, with no kind, report the last one.</summary>
        public static string Run(string[] a, VehicleController v)
        {
            if (a.Length < 3) return "ok " + (_v != null ? "running " : "") + _result;
            if (v == null) return "failed: not in a vehicle";
            _v = v;
            _kind = a[2];
            _target = a.Length > 3 ? float.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture) : 0f;
            _phase = 0;
            _t0 = _phaseAt = Time.time;
            _next = 0f;
            _maxLean = _dist = _wild = 0f;
            _wildN = 0;
            _last = v.transform.position;
            _log = new StringBuilder(_kind + ":");
            _result = "running";
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            return "ok started " + _kind;
        }

        private static void Pedals(float throttle, float steer, float brake)
        {
            HaulerDriverInput.DevPedals = true;
            HaulerDriverInput.DevThrottle = throttle;
            HaulerDriverInput.DevSteer = steer;
            HaulerDriverInput.DevBrake = brake;
        }

        private static void Finish(string tail)
        {
            HaulerDriverInput.DevPedals = false;
            _result = _log + " " + tail;
            _v = null;
            EditorApplication.update -= Tick;
        }

        private static void Tick()
        {
            if (!EditorApplication.isPlaying || _v == null) { EditorApplication.update -= Tick; HaulerDriverInput.DevPedals = false; return; }
            float t = Time.time - _t0, tp = Time.time - _phaseAt;
            float kmh = _v.SpeedKmh;
            Vector3 p = _v.transform.position;
            _dist += Vector3.Distance(new Vector3(p.x, 0f, p.z), new Vector3(_last.x, 0f, _last.z));
            _last = p;
            // Lean against the ground under it, so a slope or a ditch does not count as the body rolling.
            Vector3 ground = Vector3.up;
            foreach (RaycastHit h in Physics.RaycastAll(p + Vector3.up * 3f, Vector3.down, 12f, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider is TerrainCollider) { ground = h.normal; break; }
            float lean = Vector3.Angle(_v.transform.up, ground);
            if (Vector3.Angle(_v.transform.up, Vector3.up) > 75f) lean = 90f;
            _maxLean = Mathf.Max(_maxLean, lean);
            if (lean > 75f && _phase < 9) { Finish($"ROLLED OVER at {t:0.0} s"); return; }
            bool sample = t >= _next;
            if (sample) _next += 0.5f;

            switch (_kind)
            {
                case "launch":
                    if (_phase == 0)
                    {
                        Pedals(1f, 0f, 0f);
                        if (sample) _log.Append($" {t:0.0}s {kmh:0}kmh thr{_v.LastControls.Throttle:0.00}");
                        if (tp >= 8f) { _phase = 1; _phaseAt = Time.time; _dist = 0f; _log.Append($" | brake from {kmh:0} km/h:"); }
                    }
                    else
                    {
                        Pedals(0f, 0f, _target > 0f ? 0f : 1f);        // launch 1: let it coast instead, to see what slows it besides the brakes
                        if (sample) _log.Append($" {tp:0.0}s {kmh:0}kmh brk{_v.LastControls.Brake:0.00} g{_v.Sim?.Transmission.Gear} y{p.y:0.0}");
                        if (Mathf.Abs(kmh) < 1f || tp > (_target > 0f ? 4f : 15f)) Finish($"| stopped in {tp:0.0} s over {_dist:0} m");
                    }
                    break;
                case "roll":
                    if (_phase == 0)
                    {
                        Pedals(1f, 0f, 0f);
                        if (kmh >= _target) { _phase = 1; _phaseAt = Time.time; _maxLean = 0f; _log.Append($" at {kmh:0} km/h full lock:"); }
                        if (tp > 30f) Finish("never reached the speed");
                    }
                    else
                    {
                        Pedals(0.25f, 1f, 0f);
                        if (sample) _log.Append($" {tp:0.0}s {kmh:0}kmh lean{lean:0}");
                        if (tp >= 6f) Finish($"| most lean {_maxLean:0}°, stayed on its wheels");
                    }
                    break;
                case "run":
                    Pedals(1f, 0f, 0f);
                    float w = 0f;
                    RoadNetwork net = RoadNetwork.Instance;
                    if (net != null) { w = net.Wildness(p); _wild += w; _wildN++; }
                    if (sample && (_next / 0.5f) % 4 < 0.5f) _log.Append($" {t:0}s {kmh:0}kmh gear{_v.Sim?.Transmission.Gear}");
                    if (t >= _target)
                    {
                        var wheels = new StringBuilder();
                        foreach (WheelRuntime wr in _v.Wheels)
                            wheels.Append($" [{(wr.Surface != null ? wr.Surface.name.Replace("Surface_", "") : "-")} wild{wr.Wild:0.00} grip{wr.SurfaceGrip:0.00}]");
                        Finish($"| {_dist:0} m in {_target:0} s, wild {(_wildN > 0 ? _wild / _wildN : 0f):0.00}, wheels" + wheels);
                    }
                    break;
                default:
                    Finish("unknown trial");
                    break;
            }
        }

        /// <summary>
        /// A place to run a trial: <c>road</c>, the start of a straight stretch of road at least 120 m long;
        /// <c>wild</c>, natural ground at least the full wild distance from every road with 100 m clear ahead.
        /// Returns "x z yaw" for <c>game tp</c>.
        /// </summary>
        public static string Spot(string what, Vector3 near)
        {
            RoadNetwork net = RoadNetwork.Instance;
            if (net == null || net.Count == 0) return "failed: no roads";
            if (what == "road")
            {
                float bestD = float.MaxValue; string best = null;
                for (int s = 0; s < net.Starts.Length; s++)
                {
                    int end = s + 1 < net.Starts.Length ? net.Starts[s + 1] : net.Count;
                    for (int i = net.Starts[s]; i < end; i++)
                    {
                        int j = i; float run = 0f;
                        while (j + 1 < end && run < 120f) { run += Vector3.Distance(net.At(j), net.At(j + 1)); j++; }
                        if (run < 120f) break;
                        Vector3 a = net.At(i), b = net.At(j), dir = (b - a); dir.y = 0f; dir.Normalize();
                        bool straight = true;
                        for (int k = i; k <= j && straight; k++)
                        {
                            Vector3 o = net.At(k) - a; o.y = 0f;
                            if (Vector3.Cross(dir, o).magnitude > 1.5f || Mathf.Abs(net.At(k).y - a.y) > 6f) straight = false;
                        }
                        if (!straight) continue;
                        float d = (a - near).sqrMagnitude;
                        if (d < bestD) { bestD = d; best = $"{a.x:0.0} {a.z:0.0} {Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg:0}"; }
                    }
                }
                return best != null ? "ok " + best : "failed: no straight road";
            }
            // wild: walk out in rings from near
            for (float r = 40f; r < 900f; r += 20f)
                for (float ang = 0f; ang < 360f; ang += 15f)
                {
                    Vector3 q = near + Quaternion.Euler(0f, ang, 0f) * Vector3.forward * r;
                    if (!Physics.Raycast(new Vector3(q.x, 600f, q.z), Vector3.down, out RaycastHit hit, 1200f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (!(hit.collider is TerrainCollider)) continue;
                    if (!TerrainSurfaces.TryResolve(hit.collider, hit.point, out SurfaceConfig sc) || sc == null || !sc.Wild || !sc.name.Contains("Grass")) continue;
                    if (net.Wildness(hit.point) < 1f) continue;
                    for (float yaw = 0f; yaw < 360f; yaw += 30f)
                    {
                        Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                        Vector3 o = hit.point + Vector3.up * 1.6f;
                        if (Physics.BoxCast(o, new Vector3(1.3f, 0.6f, 0.5f), dir, Quaternion.LookRotation(dir), 100f, ~0, QueryTriggerInteraction.Ignore)) continue;
                        bool allWild = true;
                        for (float s = 10f; s <= 100f && allWild; s += 10f)
                        {
                            Vector3 at = hit.point + dir * s;
                            allWild = net.Wildness(at) >= 0.99f
                                && Physics.Raycast(new Vector3(at.x, 600f, at.z), Vector3.down, out RaycastHit h2, 1200f, ~0, QueryTriggerInteraction.Ignore)
                                && h2.collider is TerrainCollider && Mathf.Abs(h2.point.y - hit.point.y) < 8f
                                && TerrainSurfaces.TryResolve(h2.collider, h2.point, out SurfaceConfig s2) && s2 != null
                                && s2.name.Contains("Grass");          // open meadow: trees in a forest would stop the run for their own reasons
                        }
                        if (!allWild) continue;
                        return $"ok {hit.point.x:0.0} {hit.point.z:0.0} {yaw:0} on {sc.name}";
                    }
                }
            return "failed: no clear wild ground found";
        }
    }
}
