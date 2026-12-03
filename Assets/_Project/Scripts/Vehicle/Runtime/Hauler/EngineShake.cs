using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Rocks the engine on its rubber mounts (the model's <c>engine</c> bone): a lope once per two turns of the crank,
    /// a buzz from the firing strokes, a lean against the torque it is making, and a lurch when it catches or dies.
    /// All of it is strongest at tick-over and settles as the revs rise, as a real engine on soft mounts does.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public sealed class EngineShake : MonoBehaviour
    {
        public VehicleController Vehicle;
        public VehicleRig Rig;

        [Tooltip("Cylinders: the firing strokes come cylinders/2 times a turn of the crank.")]
        public int Cylinders = 8;
        [Tooltip("Revs at which the shake is as given below (rpm); below it the shake grows, above it it falls away.")]
        public float IdleRpm = 700f;
        [Tooltip("Roll of the lope at idle (degrees), once every two turns of the crank: the uneven beat of a cold or tired engine.")]
        public float LopeDeg = 0.55f;
        [Tooltip("Buzz from the firing strokes at idle (degrees and millimetres).")]
        public float BuzzDeg = 0.25f;
        public float BuzzMm = 0.8f;
        [Tooltip("How far the engine leans on its mounts against full torque (degrees).")]
        public float TorqueRollDeg = 2.2f;
        [Tooltip("The lurch when the engine catches or stops (degrees), and how fast it rings out on the mounts (Hz, seconds).")]
        public float LurchDeg = 3.5f;
        public float MountHz = 2.6f;
        public float MountDecay = 0.45f;

        /// <summary>How hard the engine is shaking now, 0..1, for anything that wants to follow it.</summary>
        public float Intensity { get; private set; }

        private VehicleRig.Bone _engine;
        private float _crank, _lean, _lurchT = 99f, _lurchSign, _run;
        private bool _wasRunning;

        private void Awake()
        {
            if (Vehicle == null) Vehicle = GetComponent<VehicleController>();
            if (Rig == null) Rig = GetComponent<VehicleRig>();
        }

        private void Start()
        {
            if (Rig == null || !Rig.Ready) { enabled = false; return; }
            _engine = Rig.Bind("engine");
            if (_engine == null) enabled = false;
        }

        private void LateUpdate()
        {
            VehicleSim sim = Vehicle != null ? Vehicle.Sim : null;
            if (sim == null) return;
            float dt = Time.deltaTime;
            bool running = sim.Engine.Running;
            float rpm = Mathf.Max(0f, sim.EngineRpm);
            if (running != _wasRunning) { _lurchT = 0f; _lurchSign = running ? 1f : -1f; _wasRunning = running; }
            _run = Mathf.MoveTowards(_run, running ? 1f : 0f, dt * 3f);

            _crank += rpm / 60f * dt;                              // turns of the crank
            _crank %= 1000f;
            float settle = rpm > 1f ? Mathf.Clamp(IdleRpm / rpm, 0.25f, 1.6f) : 0f;
            float a = _run * settle;
            float lope = LopeDeg * a * Mathf.Sin(_crank * Mathf.PI) * (0.75f + 0.25f * Mathf.Sin(_crank * 0.37f));
            float fire = _crank * Mathf.Max(1, Cylinders) * 0.5f;
            float buzz = BuzzDeg * a * Mathf.Sin(fire * 2f * Mathf.PI);
            float load = running ? Mathf.Clamp01(sim.Engine.EffectiveThrottle) : 0f;
            _lean = Mathf.Lerp(_lean, load, 1f - Mathf.Exp(-dt * 6f));
            _lurchT += dt;
            float lurch = _lurchSign * LurchDeg * Mathf.Exp(-_lurchT / Mathf.Max(0.05f, MountDecay)) * Mathf.Sin(_lurchT * MountHz * 2f * Mathf.PI);

            float roll = lope + buzz - TorqueRollDeg * _lean + lurch;
            float pitch = 0.3f * lope + 0.4f * lurch;
            Vector3 jig = new Vector3(0f, BuzzMm * 0.001f * a * Mathf.Sin(fire * 2f * Mathf.PI + 1.3f), 0f);
            Intensity = Mathf.Clamp01((Mathf.Abs(lope) + Mathf.Abs(lurch)) / Mathf.Max(0.01f, LurchDeg));
            Quaternion rot = Quaternion.AngleAxis(roll, Vector3.forward) * Quaternion.AngleAxis(pitch, Vector3.right);
            Rig.Apply(_engine, VehicleRig.Pose.Translate(jig) * VehicleRig.Pose.About(_engine.RestPos, rot));
        }
    }
}
