using Breaker.Vehicle.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Driver controls for the truck. Same pedals and gearbox keys as <see cref="VehicleInputSource"/>, plus what a
    /// truck has that the scout does not: a latching parking-brake valve, air brakes that need pressure, a
    /// high/low range, lights, indicators and wipers. While nobody is in the seat the pedals are released but
    /// nothing is switched off: the engine keeps running and the lights stay as they were left.
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    [DefaultExecutionOrder(-60)]
    public sealed class HaulerDriverInput : MonoBehaviour
    {
        public VehicleCabin Cabin;
        public VehicleElectrics Electrics;
        public VehicleCtis Ctis;
        [Tooltip("Set by the player rig when someone sits in the driver's seat.")]
        public bool Occupied;

        [Header("Keyboard ramps (units/s)")]
        public float ThrottleRise = 2.2f;
        public float ThrottleFall = 5f;
        public float BrakeRise = 3f;
        public float BrakeFall = 7f;
        public float SteerRise = 1.4f;
        public float SteerReturn = 2.2f;
        public float ClutchPress = 6f;
        public float ClutchRelease = 1.0f;
        [Range(0f, 0.4f)] public float StickDeadzone = 0.08f;

        private VehicleController _vehicle;
        private float _throttle, _brake, _steer, _clutch;
        private bool _turnCancelArmed;

        private void Awake()
        {
            _vehicle = GetComponent<VehicleController>();
            if (Cabin == null) Cabin = GetComponent<VehicleCabin>();
            if (Ctis == null) Ctis = GetComponent<VehicleCtis>();
            if (Electrics == null) Electrics = GetComponent<VehicleElectrics>();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            Keyboard kb = Occupied ? Keyboard.current : null;
            Gamepad gp = Occupied ? Gamepad.current : null;
            var input = new DriverInput { SelectTransfer = -1 };
            float kThrottle = 0f, kBrake = 0f, kSteer = 0f, kClutch = 0f;

            if (kb != null)
            {
                kThrottle = kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1f : 0f;
                kBrake = kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1f : 0f;
                kSteer = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
                kClutch = kb.leftShiftKey.isPressed ? 1f : 0f;

                input.Starter = kb.tKey.isPressed;
                if (kb.eKey.wasPressedThisFrame) input.ShiftUp++;
                if (kb.qKey.wasPressedThisFrame) input.ShiftDown++;
                input.ToggleIgnition = kb.iKey.wasPressedThisFrame;
                input.ToggleDiffLock = kb.lKey.wasPressedThisFrame;
                input.ToggleClutchAssist = kb.cKey.wasPressedThisFrame;
                if (kb.digit1Key.wasPressedThisFrame) input.SelectTransfer = (int)TransferMode.TwoHigh;     // high range
                if (kb.digit3Key.wasPressedThisFrame) input.SelectTransfer = (int)TransferMode.FourLow;     // low range (only when stopped)
                if (kb.backspaceKey.wasPressedThisFrame) _vehicle.ResetVehicle(true);
                if (kb.f5Key.wasPressedThisFrame) _vehicle.ResetVehicle(false);
                if (Ctis != null)
                {
                    if (kb.commaKey.wasPressedThisFrame || kb.gKey.wasPressedThisFrame || kb.pageDownKey.wasPressedThisFrame) Ctis.StepMode(-1);    // less air
                    if (kb.periodKey.wasPressedThisFrame || kb.hKey.wasPressedThisFrame || kb.pageUpKey.wasPressedThisFrame) Ctis.StepMode(1);    // more air
                }

                if (Cabin != null)
                {
                    if (kb.spaceKey.wasPressedThisFrame) Cabin.ParkBrake = !Cabin.ParkBrake;
                    if (kb.vKey.wasPressedThisFrame) Cabin.Wipers = !Cabin.Wipers;
                }
                if (Electrics != null)
                {
                    if (kb.kKey.wasPressedThisFrame) Electrics.Lights = (LightSwitch)(((int)Electrics.Lights + 1) % 3);
                    if (kb.jKey.wasPressedThisFrame) Electrics.HighBeam = !Electrics.HighBeam;
                    if (kb.nKey.wasPressedThisFrame) Electrics.Fog = !Electrics.Fog;
                    if (kb.mKey.wasPressedThisFrame) Electrics.DriveLamps = !Electrics.DriveLamps;
                    if (kb.oKey.wasPressedThisFrame) Electrics.Dome = !Electrics.Dome;
                    if (kb.pKey.wasPressedThisFrame) Electrics.Search = !Electrics.Search;
                    if (kb.bKey.wasPressedThisFrame) Electrics.Hazard = !Electrics.Hazard;
                    if (kb.zKey.wasPressedThisFrame) Electrics.Turn = Electrics.Turn < 0 ? 0 : -1;
                    if (kb.xKey.wasPressedThisFrame) Electrics.Turn = Electrics.Turn > 0 ? 0 : 1;
                }
            }

            _throttle = Ramp(_throttle, kThrottle, ThrottleRise, ThrottleFall, dt);
            _brake = Ramp(_brake, kBrake, BrakeRise, BrakeFall, dt);
            _clutch = Ramp(_clutch, kClutch, ClutchPress, ClutchRelease, dt);
            if (Mathf.Approximately(kSteer, 0f) || Mathf.Sign(kSteer) != Mathf.Sign(_steer)) _steer = Mathf.MoveTowards(_steer, 0f, SteerReturn * dt);
            if (!Mathf.Approximately(kSteer, 0f)) _steer = Mathf.MoveTowards(_steer, kSteer, SteerRise * dt);
            float throttle = _throttle, brake = _brake, steer = _steer, clutch = _clutch;

            if (gp != null)
            {
                float gSteer = gp.leftStick.ReadValue().x;
                float mag = Mathf.Abs(gSteer);
                gSteer = mag < StickDeadzone ? 0f : Mathf.Sign(gSteer) * Mathf.Pow((mag - StickDeadzone) / (1f - StickDeadzone), 1.6f);
                throttle = Mathf.Max(throttle, gp.rightTrigger.ReadValue());
                brake = Mathf.Max(brake, gp.leftTrigger.ReadValue());
                if (Mathf.Abs(gSteer) > Mathf.Abs(steer)) steer = gSteer;
                if (gp.leftShoulder.isPressed) clutch = 1f;
                input.Starter |= gp.buttonSouth.isPressed;
                if (gp.rightShoulder.wasPressedThisFrame) input.ShiftUp++;
                if (gp.buttonWest.wasPressedThisFrame) input.ShiftDown++;
                input.ToggleIgnition |= gp.buttonNorth.wasPressedThisFrame;
                input.ToggleDiffLock |= gp.dpad.left.wasPressedThisFrame;
                if (Ctis != null)
                {
                    if (gp.dpad.down.wasPressedThisFrame) Ctis.StepMode(-1);
                    if (gp.dpad.up.wasPressedThisFrame) Ctis.StepMode(1);
                }
                if (Cabin != null && gp.buttonEast.wasPressedThisFrame) Cabin.ParkBrake = !Cabin.ParkBrake;
                if (Electrics != null && gp.dpad.right.wasPressedThisFrame) Electrics.Lights = (LightSwitch)(((int)Electrics.Lights + 1) % 3);
            }

            // Indicators self-cancel when the wheel comes back after a turn, like the real stalk.
            if (Electrics != null && Electrics.Turn != 0)
            {
                float into = steer * Electrics.Turn;
                if (into > 0.45f) _turnCancelArmed = true;
                else if (_turnCancelArmed && into < 0.12f) { Electrics.Turn = 0; _turnCancelArmed = false; }
            }
            else _turnCancelArmed = false;

            // Air brakes: the pedal only works as well as the reservoir pressure allows, and the spring brakes
            // come on by themselves when the handle is pulled or the air is gone.
            float air = Cabin != null ? Cabin.Air.ServiceBrakeFactor : 1f;
            input.Throttle = throttle;
            input.Brake = brake * air;
            input.Steer = steer;
            input.Clutch = clutch;
            input.Handbrake = Cabin != null && Cabin.ParkBrakeApplied ? 1f : 0f;
            _vehicle.SetInput(input);
        }

        private static float Ramp(float current, float target, float rise, float fall, float dt) =>
            Mathf.MoveTowards(current, target, (target > current ? rise : fall) * dt);
    }
}
