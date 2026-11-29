using System;
using System.Collections.Generic;
using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Mud that stays: tyres working in soft ground pack their tread (<see cref="MudState"/>), which costs grip on
    /// firm ground until wheel spin throws it off, and what is thrown off cakes the underbody. Shown three ways:
    /// the tyres darken to mud colour, clods fly off the wheels, and the model's <c>mud_*</c> clump meshes (laid
    /// down in the build by casting rays from the wheels) appear on the chassis as the body level rises.
    /// </summary>
    [DefaultExecutionOrder(62)]
    public sealed class VehicleMud : MonoBehaviour
    {
        public VehicleController Vehicle;
        public Transform Model;
        public string[] WheelNames = { "FL", "FR", "ML", "MR", "RL", "RR" };
        public Color MudColor = new Color(0.115f, 0.085f, 0.058f);
        [Tooltip("Colour a fully caked tyre goes. Lighter than the clods: a film of mud over black rubber has to read as mud.")]
        public Color FilmColor = new Color(0.23f, 0.17f, 0.115f);
        [Range(0f, 1f)] public float InitialBodyMud = 0.15f;
        [Tooltip("Clods per second at full throw.")]
        public float ParticleRate = 260f;

        public MudState State { get; private set; }
        /// <summary>Set by <see cref="VehicleMudDeposits"/> when it is running: it then throws the clods and builds the mud on the chassis.</summary>
        [NonSerialized] public VehicleMudDeposits Deposits;

        /// <summary>One flying clod from wheel <paramref name="wheel"/>'s spray.</summary>
        public void EmitClod(int wheel, Vector3 position, Vector3 velocity, float size)
        {
            if (wheel < 0 || wheel >= _spray.Length || _spray[wheel] == null) return;
            var p = new ParticleSystem.EmitParams { position = position, velocity = velocity, startSize = size, rotation3D = UnityEngine.Random.insideUnitSphere * 180f };
            _spray[wheel].Emit(p, 1);
        }

        private Renderer[] _tyres = Array.Empty<Renderer>();
        private ParticleSystem[] _spray = Array.Empty<ParticleSystem>();
        private readonly List<GameObject> _clumps = new List<GameObject>(64);
        private MaterialPropertyBlock _block;
        private int _shown = -1;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");

        private void Awake()
        {
            if (Vehicle == null) Vehicle = GetComponent<VehicleController>();
            _block = new MaterialPropertyBlock();
        }

        private void Start()
        {
            if (Vehicle == null || Vehicle.Sim == null || Model == null) { enabled = false; return; }
            // A prefab built before the deposits existed still gets them.
            if (GetComponent<VehicleMudDeposits>() == null)
            {
                var d = gameObject.AddComponent<VehicleMudDeposits>();
                d.Vehicle = Vehicle; d.Mud = this; d.Model = Model; d.WheelNames = WheelNames;
            }
            int n = Mathf.Min(WheelNames.Length, Vehicle.Sim.Wheels.Length);
            State = new MudState(n) { Body = InitialBodyMud };
            _tyres = new Renderer[n];
            _spray = new ParticleSystem[n];
            var byName = new Dictionary<string, Transform>(512);
            foreach (Transform t in Model.GetComponentsInChildren<Transform>(true))
            {
                if (!byName.ContainsKey(t.name)) byName.Add(t.name, t);
                if (t.name.StartsWith("mud_", StringComparison.Ordinal)) _clumps.Add(t.gameObject);
            }
            _clumps.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

            Material clod = null;
            Shader sh = Shader.Find("HDRP/Lit");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            if (sh != null)
            {
                clod = new Material(sh) { name = "MudClod" };
                if (clod.HasProperty(BaseColorId)) clod.SetColor(BaseColorId, MudColor);
                if (clod.HasProperty(ColorId)) clod.SetColor(ColorId, MudColor);
                if (clod.HasProperty(SmoothnessId)) clod.SetFloat(SmoothnessId, 0.35f);
            }
            Mesh clodMesh = BuildClodMesh();

            for (int i = 0; i < n; i++)
            {
                if (byName.TryGetValue("tire_" + WheelNames[i], out Transform tyre)) _tyres[i] = tyre.GetComponent<Renderer>();
                var go = new GameObject("MudSpray_" + WheelNames[i]);
                go.transform.SetParent(transform, false);
                ParticleSystem ps = go.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                ParticleSystem.MainModule main = ps.main;
                main.loop = true;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.07f);
                main.gravityModifier = 1f;
                main.maxParticles = 600;
                main.startRotation3D = true;
                ParticleSystem.EmissionModule em = ps.emission;
                em.rateOverTime = 0f;
                ParticleSystem.ShapeModule shape = ps.shape;
                shape.enabled = false;
                ParticleSystem.CollisionModule col = ps.collision;
                col.enabled = true;
                col.type = ParticleSystemCollisionType.World;
                col.collidesWith = Vehicle.GroundMask;
                col.bounce = 0.05f;
                col.dampen = 0.9f;
                col.lifetimeLoss = 0.6f;
                col.quality = ParticleSystemCollisionQuality.Low;
                var rend = go.GetComponent<ParticleSystemRenderer>();
                rend.renderMode = ParticleSystemRenderMode.Mesh;
                rend.mesh = clodMesh;
                if (clod != null) rend.sharedMaterial = clod;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _spray[i] = ps;
            }
        }

        private static Mesh BuildClodMesh()
        {
            // A lumpy octahedron: enough for a flying clod.
            var m = new Mesh { name = "MudClod" };
            m.vertices = new[]
            {
                new Vector3(0.9f, 0f, 0.1f), new Vector3(-1f, 0.1f, 0f), new Vector3(0f, 0.7f, 0.1f),
                new Vector3(0.1f, -0.6f, 0f), new Vector3(0f, 0.1f, 1.1f), new Vector3(0.1f, 0f, -0.8f),
            };
            m.triangles = new[] { 0, 2, 4, 2, 1, 4, 1, 3, 4, 3, 0, 4, 2, 0, 5, 1, 2, 5, 3, 1, 5, 0, 3, 5 };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        private void FixedUpdate()
        {
            if (State == null) return;
            VehicleSim sim = Vehicle.Sim;
            WheelRuntime[] wr = Vehicle.Wheels;
            float dt = Time.fixedDeltaTime;
            for (int i = 0; i < State.Wheel.Length; i++)
            {
                WheelSim ws = sim.Wheels[i];
                float surfaceMud = wr[i].Surface != null ? wr[i].Surface.Mud : 0f;
                State.StepWheel(i, dt, ws.Grounded, surfaceMud, ws.AngularVelocity, ws.SlipRatio, ws.CurrentRadius);
                ws.GripScale = State.GripScale(i, surfaceMud);
            }
        }

        private void LateUpdate()
        {
            if (State == null) return;
            VehicleSim sim = Vehicle.Sim;
            WheelRuntime[] wr = Vehicle.Wheels;
            Vector3 fwd = transform.forward, up = transform.up;

            for (int i = 0; i < State.Wheel.Length; i++)
            {
                float m = State.Wheel[i];
                Renderer tyre = _tyres[i];
                if (tyre != null)
                {
                    tyre.GetPropertyBlock(_block);
                    Color c = Color.Lerp(new Color(0.03f, 0.03f, 0.032f), FilmColor, Mathf.Sqrt(m));   // a film; the lumps are separate
                    _block.SetColor(BaseColorId, c);
                    _block.SetColor(ColorId, c);
                    _block.SetFloat(SmoothnessId, Mathf.Lerp(0.25f, 0.5f, m));     // wet mud is shinier than rubber
                    tyre.SetPropertyBlock(_block);
                }

                ParticleSystem ps = _spray[i];
                if (ps == null || (Deposits != null && Deposits.Active)) continue;      // the deposits throw their own lumps
                WheelSim ws = sim.Wheels[i];
                float rim = ws.AngularVelocity * ws.CurrentRadius;                  // tread speed relative to the hub
                float thrown = State.Thrown[i];
                float rate = ParticleRate * Mathf.Clamp01(thrown * 4f) * Mathf.Clamp01(Mathf.Abs(rim) / 3f);
                int count = Mathf.FloorToInt(rate * Time.deltaTime + UnityEngine.Random.value);
                if (count <= 0) continue;
                // Clods leave the tread tangentially from the rear upper quarter (front quarter in reverse).
                float dir = rim >= 0f ? 1f : -1f;
                for (int k = 0; k < count; k++)
                {
                    float a = UnityEngine.Random.Range(20f, 80f) * Mathf.Deg2Rad;           // angle above horizontal, behind the hub
                    Vector3 radial = -fwd * (dir * Mathf.Cos(a)) + up * Mathf.Sin(a);
                    Vector3 tangent = fwd * (dir * Mathf.Sin(a)) + up * Mathf.Cos(a);       // direction the tread moves there... see below
                    // At the rear of a forward-rolling wheel the tread travels upwards and forwards relative to the hub.
                    Vector3 pos = wr[i].HubWorld + radial * ws.CurrentRadius + transform.right * UnityEngine.Random.Range(-0.18f, 0.18f);
                    Vector3 vel = Vehicle.Body.GetPointVelocity(pos) + tangent * (Mathf.Abs(rim) * UnityEngine.Random.Range(0.35f, 0.8f))
                                  + UnityEngine.Random.insideUnitSphere * 0.6f;
                    var p = new ParticleSystem.EmitParams
                    {
                        position = pos,
                        velocity = vel,
                        startSize = UnityEngine.Random.Range(0.02f, 0.07f),
                        rotation3D = UnityEngine.Random.insideUnitSphere * 180f,
                    };
                    ps.Emit(p, 1);
                }
            }

            // Caked mud on the chassis: more of the model's clump meshes show as the body level rises. It does not come off.
            int show = Deposits != null && Deposits.Active ? 0 : Mathf.RoundToInt(Mathf.Clamp01(State.Body) * _clumps.Count);
            if (show != _shown)
            {
                for (int i = 0; i < _clumps.Count; i++)
                    if (_clumps[i].activeSelf != i < show) _clumps[i].SetActive(i < show);
                _shown = show;
            }
        }
    }
}
