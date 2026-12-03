using System;
using System.Collections.Generic;
using Breaker.Net;
using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>One thing on a truck the player can point at: where it is, what it says, what using it asks for.</summary>
    public sealed class InteractionPoint
    {
        public string LabelKey;
        public Transform Anchor;
        public Vector3 Local;
        public bool Interior;
        public bool DriverOnly;
        public Func<string> State;          // key of the current state's name, or null
        public Func<bool> Usable;           // false = shown dimmed, cannot be used
        public string PrimaryKey, SecondaryKey, HoldKey;      // action names (UiStrings keys)
        public string PrimaryHint, SecondaryHint;             // the keyboard key that does the same
        public Action Primary, Secondary, Hold;               // Hold is called every frame the button stays down
        public Vector3 World => Anchor != null ? Anchor.TransformPoint(Local) : Vector3.zero;
    }

    /// <summary>
    /// The list of things to point at on one truck: outside, the doors (get in) and whatever opens; inside, the
    /// controls. Using one never changes the truck directly: it asks the driver input for a
    /// <see cref="VehicleCommand"/>, the player rig for a seat or <see cref="VehicleParts"/> for a hinge, the same
    /// requests the keyboard makes.
    /// Interior points sit near each control, placed from the bones the model has (wheel, levers, stalks). The
    /// offsets written here suit the hauler's cab; a truck whose controls are elsewhere lists its own in
    /// <see cref="Placements"/>.
    /// </summary>
    public sealed class VehicleInteractions : MonoBehaviour
    {
        /// <summary>Where one interior point is in a particular cab.</summary>
        [Serializable]
        public struct Placement
        {
            [Tooltip("The point's label key: int.ignition, int.lights, int.turn, int.hazard, int.dome, int.wipers, int.park, int.gear, int.mode, int.transfer, int.ctis.")]
            public string Point;
            [Tooltip("Bone the offset is measured from; the point is fixed to that bone's parent.")]
            public string Bone;
            [Tooltip("Metres from the bone in vehicle axes (x right, y up, z forward).")]
            public Vector3 Offset;
        }

        public NetVehicle Net;
        public VehicleParts Parts;
        public Transform Model;
        [Tooltip("Left-hand drive: the driver's door is on the left.")]
        public bool LeftHandDrive = true;
        [Tooltip("Interior points this cab has somewhere other than the default place. Points not listed keep the default.")]
        public Placement[] Placements = new Placement[0];

        public readonly List<InteractionPoint> Points = new List<InteractionPoint>(24);
        [NonSerialized] public PlayerRig Player;

        private void Start()
        {
            if (Net == null) Net = GetComponent<NetVehicle>();
            if (Parts == null) Parts = GetComponent<VehicleParts>();
            if (Net == null) { enabled = false; return; }
            var bones = new Dictionary<string, Transform>();
            if (Model != null) foreach (Transform t in Model.GetComponentsInChildren<Transform>(true)) if (!bones.ContainsKey(t.name)) bones.Add(t.name, t);
            BuildExterior();
            BuildInterior(bones);
        }

        private bool Mine => Player != null && Player.Current == Net;
        private bool IDrive => Mine && Player.Driving;
        private HaulerDriverInput Driver => Net.Driver;
        private void Ask(VehicleCommand c) { if (IDrive && Driver != null) Driver.Command(c); }

        private void BuildExterior()
        {
            for (int seat = 0; seat < 2; seat++)
            {
                Transform st = Net.Seat(seat);
                if (st == null) continue;
                int s = seat;
                VehicleParts.Part door = Parts != null ? Parts.DoorOfSeat(seat) : null;
                float side = (seat == 0) == LeftHandDrive ? -1f : 1f;
                var p = new InteractionPoint
                {
                    LabelKey = seat == 0 ? "ext.driver_door" : "ext.passenger_door",
                    Anchor = door != null ? door.Bone : transform,
                    Local = door != null ? door.AnchorLocal : transform.InverseTransformPoint(st.position + transform.right * (side * 0.85f) - transform.up * 0.35f),
                    State = () => Net.PeerIn(s) >= 0 ? "state.occupied" : door != null ? (door.IsOpen ? "state.open" : "state.closed") : null,
                    Usable = () => Net.PeerIn(s) < 0,
                    PrimaryKey = seat == 0 ? "act.drive" : "act.ride", PrimaryHint = Controls.Use.Key,
                    Primary = () => { if (Player != null) Player.Enter(Net, s); },      // the door is worked by PlayerRig once the seat is really taken
                };
                if (door != null)
                {
                    p.SecondaryKey = "act.open";
                    p.Secondary = () => Parts.Toggle(door);
                }
                Points.Add(p);
            }
            if (Parts == null) return;
            foreach (VehicleParts.Part part in Parts.Parts)
            {
                if (part.Spec.Seat >= 0) continue;
                VehicleParts.Part pp = part;
                Points.Add(new InteractionPoint
                {
                    LabelKey = part.Spec.LabelKey, Anchor = part.Bone, Local = part.AnchorLocal, Interior = part.Spec.Bone == "glovebox_lid" || part.Spec.Bone == "engine_lid",
                    State = () => pp.IsOpen ? "state.open" : "state.closed",
                    PrimaryKey = "act.open", Primary = () => Parts.Toggle(pp),
                });
            }
        }

        /// <summary>
        /// The point named <paramref name="key"/>, fixed to <paramref name="bone"/>'s parent, <paramref name="offset"/> metres
        /// from the bone in vehicle axes; where this cab says otherwise (<see cref="Placements"/>), there instead.
        /// </summary>
        private InteractionPoint At(Dictionary<string, Transform> bones, string key, string bone, Vector3 offset, string fallbackBone, Vector3 fallbackOffset)
        {
            Transform seat = Net.Seat(0);
            if (Placements != null)
                foreach (Placement own in Placements)
                {
                    if (own.Point != key || string.IsNullOrEmpty(own.Bone) || !bones.ContainsKey(own.Bone)) continue;
                    bone = own.Bone; offset = own.Offset;
                    break;
                }
            if (!bones.TryGetValue(bone, out Transform b))
            {
                offset = fallbackOffset;
                if (fallbackBone == null || !bones.TryGetValue(fallbackBone, out b)) b = null;
            }
            Transform anchor = b != null && b.parent != null ? b.parent : seat != null ? seat : transform;
            Vector3 origin = b != null ? b.position : seat != null ? seat.position + transform.forward * 0.55f - transform.up * 0.35f : transform.position;
            return new InteractionPoint { LabelKey = key, Anchor = anchor, Local = anchor.InverseTransformPoint(origin + transform.TransformVector(offset)), Interior = true, DriverOnly = true };
        }

        private void BuildInterior(Dictionary<string, Transform> bones)
        {
            float lhd = LeftHandDrive ? 1f : -1f;
            VehicleController vc = Net.Vehicle;
            VehicleElectrics el = Net.Electrics;
            VehicleCabin cab = Net.Cabin;

            InteractionPoint p = At(bones, "int.ignition", "steering_wheel", new Vector3(0.17f, -0.11f, 0.04f), null, Vector3.zero);
            p.State = () => vc != null && vc.Sim != null && vc.Sim.Engine.Running ? "state.running" : vc != null && vc.Ignition ? "state.on" : "state.off";
            p.PrimaryKey = "act.key"; p.PrimaryHint = Controls.Ignition.Key; p.Primary = () => Ask(VehicleCommand.Ignition);
            p.HoldKey = "act.start"; p.SecondaryHint = Controls.Starter.Key; p.Hold = () => Ask(VehicleCommand.Starter);
            Points.Add(p);

            if (el != null)
            {
                p = At(bones, "int.lights", "steering_wheel", new Vector3(-0.24f, -0.06f, 0.10f), null, Vector3.zero);
                p.State = () => el.Lights == LightSwitch.Off ? "state.lights_off" : (int)el.Lights == 1 ? "state.lights_park" : "state.lights_low";
                p.PrimaryKey = "act.next"; p.PrimaryHint = Controls.Lights.Key; p.Primary = () => Ask(VehicleCommand.Lights);
                p.SecondaryKey = "act.high_beam"; p.SecondaryHint = Controls.HighBeam.Key; p.Secondary = () => Ask(VehicleCommand.HighBeam);
                Points.Add(p);

                p = At(bones, "int.turn", "stalk_turn", new Vector3(-0.05f, 0.02f, 0f), "steering_wheel", new Vector3(-0.21f, 0.05f, 0.02f));
                p.State = () => el.Turn < 0 ? "state.left" : el.Turn > 0 ? "state.right" : "state.off";
                p.PrimaryKey = "act.left"; p.PrimaryHint = Controls.TurnLeft.Key; p.Primary = () => Ask(VehicleCommand.TurnLeft);
                p.SecondaryKey = "act.right"; p.SecondaryHint = Controls.TurnRight.Key; p.Secondary = () => Ask(VehicleCommand.TurnRight);
                Points.Add(p);

                p = At(bones, "int.hazard", "steering_wheel", new Vector3(0.33f, 0.03f, 0.14f), null, Vector3.zero);
                p.State = () => el.Hazard ? "state.on" : "state.off";
                p.PrimaryKey = "act.toggle"; p.PrimaryHint = Controls.Hazard.Key; p.Primary = () => Ask(VehicleCommand.Hazard);
                Points.Add(p);

                p = At(bones, "int.dome", "steering_wheel", new Vector3(0.30f * lhd, 0.62f, -0.25f), null, Vector3.zero);
                p.DriverOnly = true;
                p.State = () => el.Dome ? "state.on" : "state.off";
                p.PrimaryKey = "act.toggle"; p.PrimaryHint = Controls.Dome.Key; p.Primary = () => Ask(VehicleCommand.Dome);
                Points.Add(p);
            }
            if (cab != null)
            {
                p = At(bones, "int.wipers", "stalk_wiper", new Vector3(0.05f, 0.02f, 0f), "steering_wheel", new Vector3(0.21f, 0.05f, 0.02f));
                p.State = () => cab.Wipers ? "state.on" : "state.off";
                p.PrimaryKey = "act.toggle"; p.PrimaryHint = Controls.Wipers.Key; p.Primary = () => Ask(VehicleCommand.Wipers);
                Points.Add(p);

                p = At(bones, "int.park", "handbrake", new Vector3(0f, 0.10f, 0f), "steering_wheel", new Vector3(0.42f, -0.35f, -0.25f));
                p.State = () => cab.ParkBrake ? "state.applied" : "state.released";
                p.PrimaryKey = "act.toggle"; p.PrimaryHint = Controls.ParkBrake.Key; p.Primary = () => Ask(VehicleCommand.ParkBrake);
                Points.Add(p);
            }

            p = At(bones, "int.gear", "gear_lever", new Vector3(0f, 0.38f, 0f), "steering_wheel", new Vector3(0.40f, -0.25f, 0f));
            p.State = () => Driver == null ? null : Driver.Mode == DrivingMode.Automatic ? "mode.auto" : Driver.Mode == DrivingMode.Assisted ? "mode.assisted" : "mode.manual";
            p.PrimaryKey = "act.up"; p.PrimaryHint = Controls.ShiftUp.Key; p.Primary = () => Ask(VehicleCommand.ShiftUp);
            p.SecondaryKey = "act.down"; p.SecondaryHint = Controls.ShiftDown.Key; p.Secondary = () => Ask(VehicleCommand.ShiftDown);
            Points.Add(p);

            p = At(bones, "int.mode", "gear_lever", new Vector3(-0.14f, 0.22f, 0.10f), "steering_wheel", new Vector3(0.28f, -0.28f, 0.08f));
            p.State = () => Driver == null ? null : Driver.Mode == DrivingMode.Automatic ? "mode.auto" : Driver.Mode == DrivingMode.Assisted ? "mode.assisted" : "mode.manual";
            p.PrimaryKey = "act.next"; p.PrimaryHint = Controls.Mode.Key; p.Primary = () => Ask(VehicleCommand.DrivingMode);
            Points.Add(p);

            p = At(bones, "int.transfer", "transfer_lever", new Vector3(0f, 0.28f, 0f), "gear_lever", new Vector3(0.16f, 0.24f, -0.10f));
            p.State = () => vc == null ? null : vc.DiffLock ? "state.locked" : vc.Transfer == TransferMode.FourLow ? "state.low" : "state.high";
            p.PrimaryKey = "act.range"; p.PrimaryHint = Controls.RangeHigh.Key + " / " + Controls.RangeLow.Key; p.Primary = () => Ask(VehicleCommand.Range);
            p.SecondaryKey = "act.diff"; p.SecondaryHint = Controls.DiffLock.Key; p.Secondary = () => Ask(VehicleCommand.DiffLock);
            Points.Add(p);

            if (Net.Ctis != null)
            {
                p = At(bones, "int.ctis", "steering_wheel", new Vector3(0.46f, -0.04f, 0.14f), null, Vector3.zero);
                p.PrimaryKey = "act.more_air"; p.PrimaryHint = Controls.MoreAir.Key; p.Primary = () => Ask(VehicleCommand.CtisMore);
                p.SecondaryKey = "act.less_air"; p.SecondaryHint = Controls.LessAir.Key; p.Secondary = () => Ask(VehicleCommand.CtisLess);
                Points.Add(p);
            }

            // The way out, for whoever sits on either side.
            for (int seat = 0; seat < 2; seat++)
            {
                Transform st = Net.Seat(seat);
                if (st == null) continue;
                int s = seat;
                float side = (seat == 0) == LeftHandDrive ? -1f : 1f;
                Points.Add(new InteractionPoint
                {
                    LabelKey = "int.door", Anchor = st, Local = st.InverseTransformPoint(st.position + transform.right * (side * 0.62f) - transform.up * 0.28f + transform.forward * 0.25f),
                    Interior = true,
                    State = () => Net.Vehicle != null && Mathf.Abs(Net.Vehicle.ForwardSpeed) > 0.5f ? "state.moving" : null,
                    Usable = () => Mine && Player.CurrentSeat == s && (Net.Vehicle == null || Mathf.Abs(Net.Vehicle.ForwardSpeed) <= 0.5f),
                    PrimaryKey = "act.get_out", PrimaryHint = Controls.Use.Key, Primary = () => { if (Mine && Player.CurrentSeat == s) Player.Leave(); },
                });
            }
        }
    }
}
