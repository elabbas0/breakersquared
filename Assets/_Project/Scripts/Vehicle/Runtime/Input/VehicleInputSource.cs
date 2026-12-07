using Breaker.Vehicle.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Local keyboard + gamepad driver input (polled from the Input System; no action asset needed for M1).
    /// Keyboard axes are ramped so digital keys behave like pedals.
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class VehicleInputSource : MonoBehaviour
    {
        [Header("Keyboard ramps (units/s)")]
        public float ThrottleRise = 0.62f;
        public float ThrottleFall = 4f;
        public float BrakeRise = 2.2f;
        public float BrakeFall = 6.7f;
        public float SteerRise = 2.5f;
        public float SteerReturn = 4f;
        [Tooltip("Clutch pedal: pressing is fast, releasing is slow so a key can do a progressive launch.")]
        public float ClutchPress = 6f;
        public float ClutchRelease = 1.2f;

        [Header("Gamepad")]
        [Range(0f, 0.4f)] public float StickDeadzone = 0.08f;
        [Tooltip(">1 = less sensitive around centre.")]
        [Range(1f, 3f)] public float SteerExponent = 1.6f;

        private VehicleController _vehicle;
        private float _throttle, _brake, _steer, _clutch;

        private void Awake() => _vehicle = GetComponent<VehicleController>();

        private void Update()
        {
            float dt = Time.deltaTime;
            Keyboard kb = Keyboard.current;
            Gamepad gp = Gamepad.current;
            var input = new DriverInput { SelectTransfer = -1 };

            // ---- Keyboard ----
            float kThrottle = 0f, kBrake = 0f, kSteer = 0f, kClutch = 0f, kHand = 0f;
            if (kb != null)
            {
                kThrottle = kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1f : 0f;
                kBrake = kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1f : 0f;
                kSteer = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f)
                       - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
                kClutch = kb.leftShiftKey.isPressed ? 1f : 0f;
                kHand = kb.spaceKey.isPressed ? 1f : 0f;

                input.Starter = kb.tKey.isPressed;
                if (kb.eKey.wasPressedThisFrame) input.ShiftUp++;
                if (kb.qKey.wasPressedThisFrame) input.ShiftDown++;
                input.ToggleIgnition = kb.iKey.wasPressedThisFrame;
                input.ToggleDiffLock = kb.lKey.wasPressedThisFrame;
                input.ToggleClutchAssist = kb.cKey.wasPressedThisFrame;
                if (kb.digit1Key.wasPressedThisFrame) input.SelectTransfer = (int)TransferMode.TwoHigh;
                if (kb.digit2Key.wasPressedThisFrame) input.SelectTransfer = (int)TransferMode.FourHigh;
                if (kb.digit3Key.wasPressedThisFrame) input.SelectTransfer = (int)TransferMode.FourLow;
                if (BreakerBuild.Dev && kb.backspaceKey.wasPressedThisFrame) _vehicle.ResetVehicle(true);
                if (BreakerBuild.Dev && kb.f5Key.wasPressedThisFrame) _vehicle.ResetVehicle(false);
            }

            _throttle = Ramp(_throttle, kThrottle, ThrottleRise, ThrottleFall, dt);
            _brake = Ramp(_brake, kBrake, BrakeRise, BrakeFall, dt);
            _clutch = Ramp(_clutch, kClutch, ClutchPress, ClutchRelease, dt);
            if (Mathf.Approximately(kSteer, 0f) || Mathf.Sign(kSteer) != Mathf.Sign(_steer))
                _steer = Mathf.MoveTowards(_steer, 0f, SteerReturn * dt);
            if (!Mathf.Approximately(kSteer, 0f))
                _steer = Mathf.MoveTowards(_steer, kSteer, SteerRise * dt);

            float throttle = _throttle, brake = _brake, steer = _steer, clutch = _clutch, hand = kHand;

            // ---- Gamepad (takes over whenever it is actively used) ----
            if (gp != null)
            {
                float gThrottle = gp.rightTrigger.ReadValue();
                float gBrake = gp.leftTrigger.ReadValue();
                float gSteer = gp.leftStick.ReadValue().x;
                float mag = Mathf.Abs(gSteer);
                gSteer = mag < StickDeadzone ? 0f
                    : Mathf.Sign(gSteer) * Mathf.Pow((mag - StickDeadzone) / (1f - StickDeadzone), SteerExponent);

                throttle = Mathf.Max(throttle, gThrottle);
                brake = Mathf.Max(brake, gBrake);
                if (Mathf.Abs(gSteer) > Mathf.Abs(steer)) steer = gSteer;
                if (gp.leftShoulder.isPressed) clutch = 1f;
                if (gp.buttonEast.isPressed) hand = 1f;

                input.Starter |= gp.buttonSouth.isPressed;
                if (gp.rightShoulder.wasPressedThisFrame) input.ShiftUp++;
                if (gp.buttonWest.wasPressedThisFrame) input.ShiftDown++;
                input.ToggleIgnition |= gp.buttonNorth.wasPressedThisFrame;
                input.ToggleDiffLock |= gp.dpad.left.wasPressedThisFrame;
                if (gp.dpad.up.wasPressedThisFrame) input.SelectTransfer = Mathf.Min(2, (int)_vehicle.Transfer + 1);
                if (gp.dpad.down.wasPressedThisFrame) input.SelectTransfer = Mathf.Max(0, (int)_vehicle.Transfer - 1);
                if (gp.selectButton.wasPressedThisFrame) _vehicle.ResetVehicle(true);
            }

            input.Throttle = throttle;
            input.Brake = brake;
            input.Steer = steer;
            input.Clutch = clutch;
            input.Handbrake = hand;
            _vehicle.SetInput(input);
        }

        private static float Ramp(float current, float target, float rise, float fall, float dt) =>
            Mathf.MoveTowards(current, target, (target > current ? rise : fall) * dt);
    }
}
