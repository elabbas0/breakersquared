using Breaker.Core;
using Breaker.Vehicle;
using Breaker.Vehicle.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Breaker.DebugTools
{
    /// <summary>
    /// M1 debug overlay. F1 = show/hide, F2 = cycle detail:
    /// 0 panel · 1 + friction circles · 2 + 3D force vectors/struts · 3 + every contact sample.
    /// IMGUI-based (allocates strings) — dev tool only.
    /// </summary>
    public sealed class VehicleDebugOverlay : MonoBehaviour
    {
        public VehicleController Vehicle;
        public Camera ViewCamera;
        public bool Visible = true;
        [Range(0, 3)] public int Detail = 2;
        [Tooltip("Metres of arrow per newton.")]
        public float ForceScale = 0.00025f;

        private static readonly string[] WheelNames = { "FL", "FR", "RL", "RR", "L3", "R3", "L4", "R4" };
        private GUIStyle _style, _header;
        private int _lastStallCount;
        private float _stallFlash;

        private void Awake()
        {
            if (Vehicle == null) Vehicle = GetComponent<VehicleController>();
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.f1Key.wasPressedThisFrame) Visible = !Visible;
                if (kb.f2Key.wasPressedThisFrame) Detail = (Detail + 1) % 4;
            }
            if (Vehicle != null && Vehicle.Sim != null)
            {
                int stalls = Vehicle.Sim.Engine.StallCount;
                if (stalls != _lastStallCount) { _lastStallCount = stalls; _stallFlash = 2f; }
            }
            _stallFlash = Mathf.Max(0f, _stallFlash - Time.deltaTime);
        }

        private void OnGUI()
        {
            if (Vehicle == null || Vehicle.Sim == null) return;
            if (Event.current.type != EventType.Repaint) return;
            EnsureStyles();
            Camera cam = ViewCamera != null ? ViewCamera : Camera.main;

            if (!Visible)
            {
                DrawMiniHud();
                return;
            }
            if (Detail >= 2 && cam != null) Draw3D(cam);
            DrawPanel();
            if (Detail >= 1) DrawFrictionCircles();
        }

        private void EnsureStyles()
        {
            if (_style != null) return;
            _style = new GUIStyle(GUI.skin.label) { fontSize = 13, richText = true };
            _style.normal.textColor = Color.white;
            _header = new GUIStyle(_style) { fontStyle = FontStyle.Bold };
        }

        private void DrawMiniHud()
        {
            VehicleSim sim = Vehicle.Sim;
            GuiDraw.Rect(new Rect(8, 8, 300, 24), new Color(0, 0, 0, 0.45f));
            GUI.Label(new Rect(14, 10, 300, 22),
                $"{Vehicle.SpeedKmh,6:0} km/h   {sim.EngineRpm,5:0} rpm   {sim.Transmission.GearLabel}   (F1 debug)", _style);
        }

        private void DrawPanel()
        {
            VehicleSim sim = Vehicle.Sim;
            EngineSim eng = sim.Engine;
            TransmissionSim tr = sim.Transmission;
            VehicleControls c = Vehicle.LastControls;

            float x = 8f, y = 8f, w = 640f;
            int rows = 9 + sim.Wheels.Length;
            GuiDraw.Rect(new Rect(x, y, w, 20f * rows + 12f), new Color(0f, 0f, 0f, 0.55f));
            x += 8f; y += 6f;

            GUI.Label(new Rect(x, y, w, 20), $"<b>breaker² · M1 vehicle debug</b>   F1 hide · F2 detail {Detail} · F3 orbit cam · Backspace unflip · F5 respawn", _style);
            y += 20f;
            GUI.Label(new Rect(x, y, w, 20),
                $"Speed <b>{Vehicle.SpeedKmh,6:0.0}</b> km/h    RPM <b>{eng.Rpm,5:0}</b>    Gear <b>{tr.GearLabel}</b>   {tr.Type}{(tr.Type == TransmissionType.Manual ? (tr.ClutchAssist ? " · clutch assist ON (C)" : " · clutch assist OFF (C)") : (tr.LockupEngaged ? " · lock-up" : ""))}", _style);
            y += 20f;

            string engineState = eng.Running ? "<color=#7f7>RUNNING</color>" : (Vehicle.Ignition ? "<color=#fc6>OFF (hold T to crank)</color>" : "<color=#f77>IGNITION OFF (I)</color>");
            if (_stallFlash > 0f) engineState = "<color=#f44><b>STALLED!</b></color>";
            GUI.Label(new Rect(x, y, w, 20),
                $"Engine {engineState}   thr {eng.EffectiveThrottle:0.00}{(eng.LimiterActive ? "  <color=#f77>LIMITER</color>" : "")}   net {eng.NetTorque,5:0} N·m   stalls {eng.StallCount}   grinds {tr.GrindCount}", _style);
            y += 20f;

            float bx = x;
            GUI.Label(new Rect(bx, y, 60, 20), "Throttle", _style);
            GuiDraw.Bar(new Rect(bx + 60, y + 5, 90, 10), c.Throttle, new Color(0.3f, 0.9f, 0.3f));
            GUI.Label(new Rect(bx + 160, y, 50, 20), "Brake", _style);
            GuiDraw.Bar(new Rect(bx + 205, y + 5, 90, 10), c.Brake, new Color(0.95f, 0.3f, 0.3f));
            GUI.Label(new Rect(bx + 305, y, 50, 20), "Clutch", _style);
            GuiDraw.Bar(new Rect(bx + 355, y + 5, 90, 10), tr.Type == TransmissionType.Manual ? tr.EffectiveClutchPedal : 0f, new Color(0.4f, 0.6f, 1f));
            GUI.Label(new Rect(bx + 455, y, 60, 20), "Steer", _style);
            GuiDraw.Bar(new Rect(bx + 500, y + 5, 90, 10), (Vehicle.SteerInput + 1f) * 0.5f, new Color(0.9f, 0.9f, 0.4f));
            y += 20f;

            GUI.Label(new Rect(x, y, w, 20),
                $"Clutch {sim.ClutchTorque,5:0} N·m   Converter {sim.ConverterTorque,5:0}   Driveshaft {sim.DriveshaftTorque,6:0} N·m   Transfer <b>{TransferLabel(sim.Transfer)}</b> (1/2/3)   Rear locker <b>{(Vehicle.DiffLock ? "<color=#f96>LOCKED</color>" : "open")}</b> (L)   HB {(c.Handbrake > 0f ? "<color=#f77>ON</color>" : "off")}", _style);
            y += 20f;
            GUI.Label(new Rect(x, y, w, 20),
                $"Physics tick {Vehicle.StepMilliseconds:0.000} ms (casts + {sim.Substeps} sub-steps)   Δt {Time.fixedDeltaTime * 1000f:0} ms   samples/wheel {(Vehicle.Sampler != null ? Vehicle.Sampler.SampleCount(0) : 0)}", _style);
            y += 22f;

            GUI.Label(new Rect(x, y, w, 20), "<b>Whl   Fz kN   Fx kN   Fy kN    slip κ    α deg   susp %   ω rpm  hits  surface</b>", _style);
            y += 20f;
            for (int i = 0; i < sim.Wheels.Length; i++)
            {
                WheelSim ws = sim.Wheels[i];
                WheelRuntime wr = Vehicle.Wheels[i];
                float susp = ws.Compression / Mathf.Max(0.001f, ws.Suspension.Travel) * 100f;
                string surf = wr.Surface != null ? wr.Surface.name : (wr.Patch.Grounded ? "default" : "air");
                string rim = ws.RimContact ? " <color=#f44>RIM</color>" : "";
                string bump = susp > 97f ? "<color=#f77>" : (susp < 3f ? "<color=#99f>" : "<color=#fff>");
                GUI.Label(new Rect(x, y, w, 20),
                    $"{WheelNames[i % WheelNames.Length],-3} {ws.AvgNormalForce / 1000f,7:0.00} {ws.AvgLongForce / 1000f,7:0.00} {ws.AvgLatForce / 1000f,7:0.00}   {ws.SlipRatio,7:0.000}  {ws.SlipAngle * MathX.Rad2Deg,6:0.0}   {bump}{susp,5:0}</color>   {ws.AngularVelocity * MathX.RadPerSecToRpm,6:0}   {wr.Patch.HitCount,3}  {surf}{rim}",
                    _style);
                y += 20f;
            }
        }

        private static string TransferLabel(TransferMode m) =>
            m == TransferMode.TwoHigh ? "2H" : (m == TransferMode.FourHigh ? "4H" : "4L");

        private void DrawFrictionCircles()
        {
            VehicleSim sim = Vehicle.Sim;
            const float r = 38f;
            int n = sim.Wheels.Length;
            int axles = (n + 1) / 2;
            // Laid out like the car seen from above: front axle on top, left wheels on the left.
            float baseX = 14f + r + 4f;
            float baseY = Screen.height - 14f - r - 4f - (axles - 1) * (2f * r + 30f);
            for (int i = 0; i < n; i++)
            {
                int axle = i / 2;
                bool left = (i & 1) == 0;
                var c = new Vector2(baseX + (left ? 0f : 2f * r + 20f), baseY + axle * (2f * r + 30f));
                WheelSim ws = sim.Wheels[i];
                float max = ws.Model.MaxForce(ws.AvgNormalForce, Mathf.Max(0.01f, Vehicle.Wheels[i].SurfaceGrip));
                GuiDraw.Rect(new Rect(c.x - r - 4, c.y - r - 18, 2 * r + 8, 2 * r + 24), new Color(0, 0, 0, 0.45f));
                GUI.Label(new Rect(c.x - r, c.y - r - 18, 2 * r, 18), WheelNames[i % WheelNames.Length], _style);
                GuiDraw.Circle(c, r, new Color(1f, 1f, 1f, 0.6f));
                GuiDraw.Line(c - new Vector2(r, 0), c + new Vector2(r, 0), new Color(1, 1, 1, 0.15f), 1f);
                GuiDraw.Line(c - new Vector2(0, r), c + new Vector2(0, r), new Color(1, 1, 1, 0.15f), 1f);
                if (max <= 1f) continue;
                Vector2 u = new Vector2(ws.AvgLatForce / max, -ws.AvgLongForce / max) * r; // screen up = forward force
                Color col = u.magnitude > r * 0.95f ? new Color(1f, 0.3f, 0.2f) : new Color(0.3f, 1f, 0.4f);
                GuiDraw.Line(c, c + u, col, 2f);
                GuiDraw.Dot(c + u, col, 7f);
            }
        }

        private void Draw3D(Camera cam)
        {
            VehicleSim sim = Vehicle.Sim;
            WheelContactSampler sampler = Vehicle.Sampler;
            Transform tr = Vehicle.transform;
            for (int i = 0; i < sim.Wheels.Length; i++)
            {
                WheelSim ws = sim.Wheels[i];
                WheelRuntime wr = Vehicle.Wheels[i];
                ContactPatch cp = wr.Patch;

                // Strut: top → hub, coloured by travel used.
                Vector3 top = tr.TransformPoint(wr.LocalStrutTop + Vector3.up * 0.15f);
                Vector3 hub = wr.HubWorld;
                float t = ws.Compression / Mathf.Max(0.001f, ws.Suspension.Travel);
                GuiDraw.WorldLine(cam, top, hub, Color.Lerp(new Color(0.3f, 0.6f, 1f), new Color(1f, 0.2f, 0.2f), t), 3f);
                GuiDraw.WorldDot(cam, hub, Color.white, 6f);

                if (Detail >= 3 && sampler != null)
                {
                    int start = sampler.SampleOffset(i), count = sampler.SampleCount(i);
                    for (int k = start; k < start + count; k++)
                    {
                        if (sampler.SampleHit[k])
                        {
                            float d = Mathf.Clamp01(sampler.SampleDepth[k] / 0.05f);
                            GuiDraw.WorldDot(cam, sampler.SamplePoint[k], Color.Lerp(Color.yellow, Color.red, d), 5f);
                        }
                        else
                        {
                            GuiDraw.WorldDot(cam, sampler.SamplePoint[k], new Color(0.6f, 0.6f, 0.6f, 0.35f), 3f);
                        }
                    }
                }

                if (!cp.Grounded) continue;
                Vector3 p = cp.Point;
                GuiDraw.WorldDot(cam, p, ws.RimContact ? Color.red : Color.yellow, 9f);
                GuiDraw.WorldLine(cam, p, p + cp.Normal * (ws.AvgNormalForce * ForceScale), new Color(0.3f, 0.6f, 1f), 3f);
                GuiDraw.WorldLine(cam, p, p + cp.Forward * (ws.AvgLongForce * ForceScale), new Color(1f, 0.25f, 0.25f), 3f);
                GuiDraw.WorldLine(cam, p, p + cp.Lateral * (ws.AvgLatForce * ForceScale), new Color(0.3f, 1f, 0.3f), 3f);
            }

            // Centre of mass.
            if (Vehicle.Body != null)
                GuiDraw.WorldDot(cam, Vehicle.Body.worldCenterOfMass, Color.magenta, 10f);
        }

        private void OnDrawGizmos()
        {
            if (!Application.isPlaying || Vehicle == null || Vehicle.Sim == null) return;
            VehicleSim sim = Vehicle.Sim;
            for (int i = 0; i < sim.Wheels.Length; i++)
            {
                WheelSim ws = sim.Wheels[i];
                ContactPatch cp = Vehicle.Wheels[i].Patch;
                Gizmos.color = Color.white;
                Gizmos.DrawWireSphere(Vehicle.Wheels[i].HubWorld, ws.CurrentRadius);
                if (!cp.Grounded) continue;
                Gizmos.color = Color.yellow;
                Gizmos.DrawSphere(cp.Point, 0.03f);
                Gizmos.color = Color.blue;
                Gizmos.DrawLine(cp.Point, cp.Point + cp.Normal * (ws.AvgNormalForce * ForceScale));
                Gizmos.color = Color.red;
                Gizmos.DrawLine(cp.Point, cp.Point + cp.Forward * (ws.AvgLongForce * ForceScale));
                Gizmos.color = Color.green;
                Gizmos.DrawLine(cp.Point, cp.Point + cp.Lateral * (ws.AvgLatForce * ForceScale));
            }
        }
    }
}
