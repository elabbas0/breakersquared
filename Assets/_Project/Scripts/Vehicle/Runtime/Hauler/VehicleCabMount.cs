using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The KamAZ cab is not bolted to the frame: it sits on rubber and spring mounts (that is also what lets it tilt
    /// forward for engine access). It lags the chassis, nods under braking, leans out in corners and bobs over bumps,
    /// which is a large part of why a heavy truck feels heavy. Everything in the cab (gauges, wheel, pedals) is a
    /// child of the cab bone and follows; the driver's eye point follows too. The cargo bed is different: it is rigid
    /// on the frame, as on the real truck.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(VehicleController))]
    public sealed class VehicleCabMount : MonoBehaviour
    {
        public Transform Cab;
        public Transform Seat;

        [Header("Heave / surge / sway (cab body on its mounts)")]
        [Tooltip("Hz. Rubber cab mounts are stiff: 4-5 Hz. Lower = the cab floats.")]
        public float LinearFrequency = 4.5f;
        [Tooltip("Fraction of critical damping. Below about 0.5 the cab keeps bouncing after a bump.")]
        [Range(0.05f, 1.5f)] public float LinearDamping = 0.8f;
        public float MaxTravel = 0.012f;

        [Header("Pitch / roll about the front mounts")]
        public float PitchFrequency = 3.2f;
        public float RollFrequency = 3.6f;
        [Range(0.05f, 1.5f)] public float AngularDamping = 0.85f;
        [Tooltip("Radians of pitch per m/s² of braking or acceleration.")]
        public float PitchPerAccel = 0.0022f;
        [Tooltip("Radians of lean per m/s² of cornering.")]
        public float RollPerAccel = 0.0024f;
        public float MaxAngleDeg = 1.2f;
        [Tooltip("1 = fully on its mounts, 0 = bolted down.")]
        [Range(0f, 1.5f)] public float Amount = 1f;

        /// <summary>How hard the cab is working on its mounts right now, 0 (still) .. 1 (thrown about). Drives the creaks.</summary>
        public float Activity { get; private set; }
        /// <summary>Sharp vertical knocks coming up through the mounts, 0..1. Drives the rattles.</summary>
        public float Shake { get; private set; }

        private VehicleController _vehicle;
        private VehicleRig _rig;
        private Vector3 _smoothAccel;
        private Vector3 _pivotRoot;
        private Vector3 _cabPosRoot, _seatPosRoot;
        private Quaternion _cabRotRoot, _seatRotRoot;
        private bool _ready;

        private Vector3 _lastVel, _accel;
        private Vector3 _lin, _linVel;          // x right, y up, z forward (chassis space)
        private float _pitch, _pitchVel, _roll, _rollVel;

        private void Awake() { _vehicle = GetComponent<VehicleController>(); _rig = GetComponent<VehicleRig>(); }

        private void Capture()
        {
            if (Cab == null) return;
            Transform root = transform;
            _pivotRoot = root.InverseTransformPoint(Cab.position);
            _cabPosRoot = _pivotRoot;
            _cabRotRoot = Quaternion.Inverse(root.rotation) * Cab.rotation;
            if (Seat != null)
            {
                _seatPosRoot = root.InverseTransformPoint(Seat.position);
                _seatRotRoot = Quaternion.Inverse(root.rotation) * Seat.rotation;
            }
            _ready = true;
        }

        private void FixedUpdate()
        {
            Rigidbody body = _vehicle != null ? _vehicle.Body : null;
            if (body == null) return;
            Vector3 v = body.linearVelocity;
            Vector3 a = (v - _lastVel) / Time.fixedDeltaTime;
            _lastVel = v;
            a = transform.InverseTransformDirection(a);
            a = Vector3.ClampMagnitude(a, 30f);
            _accel = Vector3.Lerp(_accel, a, 0.18f);          // contact impulses are spiky; the rubber filters them
            _smoothAccel = Vector3.Lerp(_smoothAccel, _accel, 0.06f);
            float knock = (_accel - _smoothAccel).magnitude / 9f;
            Shake = Mathf.Max(Mathf.Clamp01(knock), Shake - Time.fixedDeltaTime * 2.5f);
        }

        private void LateUpdate()
        {
            if (Cab == null) return;
            if (!_ready) { Capture(); if (!_ready) return; }

            float dt = Mathf.Min(Time.deltaTime, 0.033f);
            const int steps = 3;
            float h = dt / steps;
            float wl = 2f * Mathf.PI * LinearFrequency, wp = 2f * Mathf.PI * PitchFrequency, wr = 2f * Mathf.PI * RollFrequency;
            float maxA = MaxAngleDeg * Mathf.Deg2Rad;
            for (int i = 0; i < steps; i++)
            {
                Vector3 acc = -_accel - 2f * LinearDamping * wl * _linVel - wl * wl * _lin;
                _linVel += acc * h;
                _lin += _linVel * h;
                _lin = Vector3.ClampMagnitude(_lin, MaxTravel);

                float pitchEq = -PitchPerAccel * _accel.z;
                float rollEq = RollPerAccel * _accel.x;
                _pitchVel += (-2f * AngularDamping * wp * _pitchVel - wp * wp * (_pitch - pitchEq)) * h;
                _pitch = Mathf.Clamp(_pitch + _pitchVel * h, -maxA, maxA);
                _rollVel += (-2f * AngularDamping * wr * _rollVel - wr * wr * (_roll - rollEq)) * h;
                _roll = Mathf.Clamp(_roll + _rollVel * h, -maxA, maxA);
            }

            Quaternion r = Quaternion.Euler(_pitch * Mathf.Rad2Deg * Amount, 0f, _roll * Mathf.Rad2Deg * Amount);
            Vector3 d = _lin * Amount;
            Transform root = transform;
            float moving = _linVel.magnitude / 0.10f + (Mathf.Abs(_pitchVel) + Mathf.Abs(_rollVel)) / 0.12f;
            Activity = Mathf.Lerp(Activity, Mathf.Clamp01(moving * Amount), 1f - Mathf.Exp(-dt * 8f));

            // The controls in the cab are posed in vehicle space by VehicleCabin: tell the rig where the cab went, or
            // the wheel, pedals and needles stay with the chassis and poke through the dashboard as the cab rocks.
            if (_rig != null)
                _rig.CabPose = new VehicleRig.Pose { Rot = r, Pos = _pivotRoot - r * _pivotRoot + d };

            Cab.SetPositionAndRotation(
                root.TransformPoint(_pivotRoot + r * (_cabPosRoot - _pivotRoot) + d),
                root.rotation * (r * _cabRotRoot));
            if (Seat != null)
                Seat.SetPositionAndRotation(
                    root.TransformPoint(_pivotRoot + r * (_seatPosRoot - _pivotRoot) + d),
                    root.rotation * (r * _seatRotRoot));
        }
    }
}
