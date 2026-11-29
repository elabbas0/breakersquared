using Breaker.Vehicle;
using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Net
{
    /// <summary>
    /// One truck on the network. Both players run the full simulation of every truck, so suspension, tyres, sound
    /// and smoke all work on both screens. One of them owns it: the peer in the driver's seat, or the host if the
    /// seat is empty. The owner sends its pedals and the truck's state twenty times a second; the other steers its
    /// own copy with those pedals and is pulled gently onto the owner's position, or snapped there if it is far off.
    /// </summary>
    [DefaultExecutionOrder(-70)]
    public sealed class NetVehicle : MonoBehaviour
    {
        public int Id;
        public string DisplayName = "truck";
        public VehicleController Vehicle;
        public HaulerDriverInput Driver;
        public VehicleCabin Cabin;
        public VehicleElectrics Electrics;
        public VehicleCtis Ctis;
        public Transform DriverSeat, PassengerSeat;

        [Header("Correction")]
        [Tooltip("Further off than this (m) and the copy is put straight onto the owner's position.")]
        public float SnapDistance = 4f;
        public float SnapAngle = 35f;
        [Tooltip("How hard the copy is pulled onto the owner's position (1/s).")]
        public float Pull = 2.5f;

        /// <summary>Peer in each seat, or −1.</summary>
        [System.NonSerialized] public int DriverPeer = -1, PassengerPeer = -1;
        public int OwnerPeer => DriverPeer >= 0 ? DriverPeer : 0;
        public bool LocallyOwned => NetSession.Instance == null || !NetSession.Instance.Online || OwnerPeer == NetSession.Instance.LocalPeer;

        private Vector3 _pos, _vel, _angVel;
        private Quaternion _rot = Quaternion.identity;
        private float _age = 99f;
        private bool _have, _snap;

        public Transform Seat(int seat) => seat == 0 ? DriverSeat : PassengerSeat;
        public int PeerIn(int seat) => seat == 0 ? DriverPeer : PassengerPeer;
        public void SetSeat(int seat, int peer) { if (seat == 0) DriverPeer = peer; else PassengerPeer = peer; }

        private void Awake()
        {
            if (Vehicle == null) Vehicle = GetComponent<VehicleController>();
            if (Driver == null) Driver = GetComponent<HaulerDriverInput>();
            if (Cabin == null) Cabin = GetComponent<VehicleCabin>();
            if (Electrics == null) Electrics = GetComponent<VehicleElectrics>();
            if (Ctis == null) Ctis = GetComponent<VehicleCtis>();
        }

        private void Update()
        {
            if (Driver == null) return;
            int local = NetSession.Instance != null ? NetSession.Instance.LocalPeer : 0;
            Driver.Occupied = DriverPeer == local;
            bool remote = !LocallyOwned;
            if (Driver.Remote && !remote) _have = false;        // we have just taken it over: forget the old target
            Driver.Remote = remote;
        }

        private void FixedUpdate()
        {
            if (LocallyOwned || !_have || Vehicle == null || Vehicle.Body == null) return;
            Rigidbody rb = Vehicle.Body;
            float dt = Time.fixedDeltaTime;
            _age += dt;
            if (_age > 1.5f) return;                                 // no news: let the local simulation carry on by itself
            Vector3 target = _pos + _vel * Mathf.Min(_age, 0.25f);   // where the owner's truck is by now
            Vector3 err = target - rb.position;
            Quaternion dq = _rot * Quaternion.Inverse(rb.rotation);
            dq.ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f) angle -= 360f;
            if (_snap || err.magnitude > SnapDistance || Mathf.Abs(angle) > SnapAngle)
            {
                rb.position = target;
                rb.rotation = _rot;
                rb.linearVelocity = _vel;
                rb.angularVelocity = _angVel;
                _snap = false;
                return;
            }
            float k = 1f - Mathf.Exp(-dt * 12f);
            rb.linearVelocity = Vector3.Lerp(rb.linearVelocity, _vel + err * Pull, k);
            Vector3 spin = float.IsNaN(axis.x) ? Vector3.zero : axis * (angle * Mathf.Deg2Rad * Pull);
            rb.angularVelocity = Vector3.Lerp(rb.angularVelocity, _angVel + spin, k);
        }

        /// <summary>Owner side: everything the other peer needs to keep its copy of this truck in step.</summary>
        public void Write(NetWriter w)
        {
            VehicleSim sim = Vehicle.Sim;
            Rigidbody rb = Vehicle.Body;
            w.Byte((byte)Id).Vec(rb.position).Quat(rb.rotation).Vec(rb.linearVelocity).Vec(rb.angularVelocity);
            w.Float(sim.Engine.AngularVelocity).SByte(sim.Transmission.Gear).Byte((byte)Vehicle.Transfer);
            int flags = (sim.Engine.Running ? 1 : 0) | (Vehicle.Ignition ? 2 : 0) | (Vehicle.DiffLock ? 4 : 0);
            if (Cabin != null) flags |= (Cabin.ParkBrake ? 8 : 0) | (Cabin.Wipers ? 16 : 0);
            if (Electrics != null) flags |= (Electrics.Hazard ? 32 : 0) | (Electrics.HighBeam ? 64 : 0) | (Electrics.Fog ? 128 : 0)
                                          | (Electrics.DriveLamps ? 256 : 0) | (Electrics.Dome ? 512 : 0) | (Electrics.Search ? 1024 : 0);
            w.UShort(flags);
            w.Byte(Electrics != null ? (byte)Electrics.Lights : (byte)0).SByte(Electrics != null ? Electrics.Turn : 0);
            w.Byte(Ctis != null && Ctis.System != null ? (byte)Ctis.System.Mode : (byte)0);
            w.Byte(Driver != null ? (byte)Driver.Mode : (byte)0).SByte(Driver != null ? Driver.Selector : 0);
            w.Unit(Driver != null ? Driver.LocalThrottle : 0f).Unit(Driver != null ? Driver.LocalBrake : 0f).Unit(Driver != null ? Driver.LocalSteer : 0f).Unit(Driver != null ? Driver.LocalClutch : 0f);
            w.Unit(Cabin != null ? Cabin.ParkHold : 0f).Float(Cabin != null ? Cabin.Air.Pressure : 0f);
        }

        /// <summary>Other side: take the owner's state. Call only for a truck this peer does not own.</summary>
        public void Read(ref NetReader r)
        {
            Vector3 pos = r.Vec();
            Quaternion rot = r.Quat();
            Vector3 vel = r.Vec(), ang = r.Vec();
            float omega = r.Float();
            int gear = r.SByte();
            var transfer = (TransferMode)Mathf.Clamp(r.Byte(), 0, 2);
            int flags = r.UShort();
            int lights = r.Byte(), turn = r.SByte(), ctis = r.Byte(), mode = r.Byte(), selector = r.SByte();
            float throttle = r.Unit(), brake = r.Unit(), steer = r.Unit(), clutch = r.Unit(), hold = r.Unit(), air = r.Float();
            if (r.Bad || LocallyOwned || Vehicle == null || Vehicle.Sim == null) return;

            _snap = !_have;
            _pos = pos; _rot = rot; _vel = vel; _angVel = ang; _age = 0f; _have = true;
            VehicleSim sim = Vehicle.Sim;
            sim.Engine.NetApply((flags & 1) != 0, omega, 0.5f);
            sim.Transmission.NetApplyGear(gear);
            Vehicle.NetApply((flags & 2) != 0, transfer, (flags & 4) != 0);
            if (Cabin != null)
            {
                Cabin.ParkBrake = (flags & 8) != 0;
                Cabin.Wipers = (flags & 16) != 0;
                Cabin.ParkHold = Mathf.Clamp01(hold);
                Cabin.Air.Pressure = Mathf.Lerp(Cabin.Air.Pressure, air, 0.3f);
            }
            if (Electrics != null)
            {
                Electrics.Hazard = (flags & 32) != 0; Electrics.HighBeam = (flags & 64) != 0; Electrics.Fog = (flags & 128) != 0;
                Electrics.DriveLamps = (flags & 256) != 0; Electrics.Dome = (flags & 512) != 0; Electrics.Search = (flags & 1024) != 0;
                Electrics.Lights = (LightSwitch)Mathf.Clamp(lights, 0, 2);
                Electrics.Turn = Mathf.Clamp(turn, -1, 1);
            }
            if (Ctis != null && Ctis.System != null && (int)Ctis.System.Mode != ctis) Ctis.System.SelectMode((CtisMode)Mathf.Clamp(ctis, 0, 3));
            if (Driver != null)
            {
                Driver.NetApplySelector((DrivingMode)Mathf.Clamp(mode, 0, 2), Mathf.Clamp(selector, -1, 1));
                Driver.RemoteThrottle = Mathf.Clamp01(throttle); Driver.RemoteBrake = Mathf.Clamp01(brake);
                Driver.RemoteSteer = Mathf.Clamp(steer, -1f, 1f); Driver.RemoteClutch = Mathf.Clamp01(clutch);
            }
        }
    }
}
