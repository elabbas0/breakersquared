using System;
using Breaker.Net;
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
    /// <summary>Controls of the truck that can be asked for by name (<see cref="HaulerDriverInput.Command"/>).</summary>
    public enum VehicleCommand
    {
        Ignition, Starter, ShiftUp, ShiftDown, DiffLock, DrivingMode, Range, ParkBrake, Wipers, Lights, HighBeam, Fog, Dome, Hazard,
        TurnLeft, TurnRight, CtisLess, CtisMore, Count,
    }

    public enum DrivingMode
    {
        /// <summary>Beginner: the gearbox shifts itself and cannot stall. E and Q move the selector R – N – D.</summary>
        Automatic = 0,
        /// <summary>You pick the gears; the clutch is worked for you, so it will not stall or grind.</summary>
        Assisted = 1,
        /// <summary>You work the clutch. Miss it and the gears grind; let it bite too fast and the engine stalls.</summary>
        Manual = 2,
    }

    [RequireComponent(typeof(VehicleController))]
    [DefaultExecutionOrder(-60)]
    public sealed class HaulerDriverInput : MonoBehaviour
    {
        public VehicleCabin Cabin;
        public VehicleElectrics Electrics;
        public VehicleCtis Ctis;
        [Tooltip("Set by the player rig when someone sits in the driver's seat.")]
        public bool Occupied;
        /// <summary>True while another peer drives this truck: the pedals come from the network, not from the keyboard.</summary>
        [NonSerialized] public bool Remote;
        /// <summary>The remote driver's pedals and wheel (0..1, steer −1..1).</summary>
        [NonSerialized] public float RemoteThrottle, RemoteBrake, RemoteSteer, RemoteClutch;
        /// <summary>Developer builds: pedals and wheel worked from outside the game (the editor's remote), for pictures of driving.</summary>
        public static bool DevPedals;
        public static float DevThrottle, DevBrake, DevSteer;
        /// <summary>What this peer's driver is doing with the pedals right now (sent to the other peer).</summary>
        public float LocalThrottle { get; private set; }
        public float LocalBrake { get; private set; }
        public float LocalSteer { get; private set; }
        public float LocalClutch { get; private set; }
        /// <summary>Network: the owner's selector position.</summary>
        public void NetApplySelector(DrivingMode mode, int selector) { Mode = mode; Selector = selector; }

        [Header("Driving mode (C cycles it)")]
        public DrivingMode Mode = DrivingMode.Automatic;
        [Tooltip("Automatic: engine speed for an upshift on a light pedal and with it flat.")]
        public Vector2 UpshiftRpm = new Vector2(1500f, 2200f);
        [Tooltip("Automatic: engine speed for a downshift on a light pedal and with it flat.")]
        public Vector2 DownshiftRpm = new Vector2(850f, 1050f);
        public float MinShiftInterval = 1.3f;
        [Tooltip("Automatic: once stopped in R or D with no pedal, the service brake holds the truck at this much (0..1) until the throttle is pressed, so it does not creep away on a slope.")]
        public float StandstillHold = 0.4f;
        [Tooltip("Automatic: below this speed (m/s) with no pedal the hold comes on.")]
        public float StandstillBelow = 0.35f;
        private bool _holding;

        /// <summary>Automatic selector: −1 reverse, 0 neutral, +1 drive.</summary>
        public int Selector { get; private set; }
        /// <summary>Counts up each time the mode or the selector changes (the HUD watches it).</summary>
        public int ModeStamp { get; private set; }
        private float _autoTimer, _spaceHeld;
        private bool _spaceMetering;

        [Header("Keyboard ramps (pedal travel per second)")]
        [Tooltip("A held key presses the pedal down this fast: 0.62 = floored in 1.6 s.")]
        public float ThrottleRise = 0.62f;
        public float ThrottleFall = 4f;
        [Tooltip("2.2 = the brake pedal floored in 0.45 s.")]
        public float BrakeRise = 2.2f;
        public float BrakeFall = 6.7f;
        [Header("Pedal curves (pedal travel 0..1 to what the engine and brakes get)")]
        [Tooltip("A light press does little; the last third of travel gives the most. Default pedal^1.8. Keyboard and gamepad both go through it.")]
        public AnimationCurve ThrottleCurve = PowerCurve(1.8f);
        [Tooltip("Default pedal^1.25: a touch of brake slows gently, a stamp stops hard.")]
        public AnimationCurve BrakeCurve = PowerCurve(1.25f);
        public float SteerRise = 1.4f;
        public float SteerReturn = 2.2f;
        [Tooltip("A held steering key turns the wheel only this far (share of full lock) at SteerFadeSpeed and above: a driver does not throw a tall vehicle to full lock at speed. A gamepad stick is not limited.")]
        public float SteerAtSpeed = 0.45f;
        [Tooltip("km/h at which held-key steering is down to SteerAtSpeed; full lock is allowed below about 10 km/h.")]
        public float SteerFadeSpeed = 60f;
        public float ClutchPress = 6f;
        public float ClutchRelease = 1.0f;
        [Range(0f, 0.4f)] public float StickDeadzone = 0.08f;

        private VehicleController _vehicle;
        private readonly bool[] _commands = new bool[(int)VehicleCommand.Count];
        private float _starterUntil;

        /// <summary>
        /// Ask for a control to be worked, exactly as its key would: the on-screen interface calls this and never
        /// touches the truck's state itself. <see cref="VehicleCommand.Starter"/> has to be repeated every frame it is held.
        /// </summary>
        public void Command(VehicleCommand c)
        {
            if (c == VehicleCommand.Starter) _starterUntil = Time.unscaledTime + 0.12f;
            else _commands[(int)c] = true;
        }

        private bool Take(VehicleCommand c)
        {
            bool v = _commands[(int)c];
            _commands[(int)c] = false;
            return v;
        }
        private float _throttle, _brake, _steer, _clutch;
        private float _heldBackAt = -99f;
        private static readonly (string key, string english)[] HeldBack =
        {
            ("driver.held.1", "Not going anywhere without the others."), ("driver.held.2", "I can't go alone. Wait for the crew."),
            ("driver.held.3", "Better let the others get here first."), ("driver.held.4", "Not yet. We go together."),
        };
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
            if (Remote)
            {
                // The other peer is at the wheel. Their pedals drive this copy of the truck; gears, switches and
                // the engine state arrive with the same snapshots (NetVehicle).
                float airR = Cabin != null ? Cabin.Air.ServiceBrakeFactor : 1f;
                var remote = new DriverInput { SelectTransfer = -1, Throttle = RemoteThrottle, Brake = RemoteBrake * airR, Steer = RemoteSteer, Clutch = RemoteClutch,
                                               Handbrake = Cabin != null ? Cabin.ParkBrakeForce : 0f };
                if (_vehicle.Sim != null) _vehicle.Sim.Transmission.ClutchAssist = Mode != DrivingMode.Manual;
                _vehicle.SetInput(remote);
                return;
            }
            Keyboard kb = Occupied ? Keyboard.current : null;
            Gamepad gp = Occupied ? Gamepad.current : null;
            var input = new DriverInput { SelectTransfer = -1 };
            float kThrottle = 0f, kBrake = 0f, kSteer = 0f, kClutch = 0f;

            if (kb != null)
            {
                // Every key is a control the player can move (Settings > Controls): see Controls.
                kThrottle = Controls.Throttle.Down ? 1f : 0f;
                kBrake = Controls.Brake.Down ? 1f : 0f;
                kSteer = (Controls.SteerRight.Down ? 1f : 0f) - (Controls.SteerLeft.Down ? 1f : 0f);
                kClutch = Controls.Clutch.Down ? 1f : 0f;

                input.Starter = Controls.Starter.Down;
                if (Controls.ShiftUp.Pressed) input.ShiftUp++;
                if (Controls.ShiftDown.Pressed) input.ShiftDown++;
                input.ToggleIgnition = Controls.Ignition.Pressed;
                input.ToggleDiffLock = Controls.DiffLock.Pressed;
                if (Controls.Mode.Pressed) { Mode = (DrivingMode)(((int)Mode + 1) % 3); ModeStamp++; }
                if (Controls.RangeHigh.Pressed) input.SelectTransfer = (int)TransferMode.TwoHigh;     // high range
                if (Controls.RangeLow.Pressed) input.SelectTransfer = (int)TransferMode.FourLow;     // low range (only when stopped)
                // Developer builds only: players recover a truck from the pause menu, and pay for it (VehicleRecovery).
                if (BreakerBuild.Dev && kb.backspaceKey.wasPressedThisFrame) _vehicle.ResetVehicle(true);
                if (BreakerBuild.Dev && kb.f5Key.wasPressedThisFrame) _vehicle.ResetVehicle(false);
                if (Ctis != null)
                {
                    if (Controls.LessAir.Pressed) Ctis.StepMode(-1);    // less air
                    if (Controls.MoreAir.Pressed) Ctis.StepMode(1);    // more air
                }

                if (Cabin != null)
                {
                    // Parking-brake handle: a tap throws it over (on or off); holding it pulls it back gradually for a
                    // gentle stop on the spring brakes, and it springs forward again when let go short of the latch.
                    if (Controls.ParkBrake.Down)
                    {
                        _spaceHeld += dt;
                        if (_spaceHeld > 0.22f && !Cabin.ParkBrake)
                        {
                            _spaceMetering = true;
                            Cabin.ParkHold = Mathf.MoveTowards(Cabin.ParkHold, 1f, dt / 1.6f);
                            if (Cabin.ParkHold >= 0.98f) { Cabin.ParkBrake = true; Cabin.ParkHold = 0f; }
                        }
                    }
                    else
                    {
                        if (_spaceHeld > 0f && !_spaceMetering) Cabin.ParkBrake = !Cabin.ParkBrake;      // it was a tap
                        _spaceHeld = 0f;
                        _spaceMetering = false;
                        Cabin.ParkHold = 0f;
                    }
                    if (Controls.Wipers.Pressed) Cabin.Wipers = !Cabin.Wipers;
                }
                if (Electrics != null)
                {
                    if (Controls.Lights.Pressed) Electrics.Lights = (LightSwitch)(((int)Electrics.Lights + 1) % 3);
                    if (Controls.HighBeam.Pressed) Electrics.HighBeam = !Electrics.HighBeam;
                    if (Controls.Fog.Pressed) Electrics.Fog = !Electrics.Fog;
                    if (Controls.DriveLamps.Pressed) Electrics.DriveLamps = !Electrics.DriveLamps;
                    if (Controls.Dome.Pressed) Electrics.Dome = !Electrics.Dome;
                    if (Controls.Search.Pressed) Electrics.Search = !Electrics.Search;
                    if (Controls.Hazard.Pressed) Electrics.Hazard = !Electrics.Hazard;
                    if (Controls.TurnLeft.Pressed) Electrics.Turn = Electrics.Turn < 0 ? 0 : -1;
                    if (Controls.TurnRight.Pressed) Electrics.Turn = Electrics.Turn > 0 ? 0 : 1;
                }
            }

            if (Occupied && DevPedals && BreakerBuild.Dev) { kThrottle = DevThrottle; kBrake = DevBrake; kSteer = DevSteer; }

            if (Occupied)
            {
                // The same controls, asked for through Command() (mouse on the cab's controls, on-screen prompts).
                input.Starter |= Time.unscaledTime < _starterUntil;
                if (Take(VehicleCommand.ShiftUp)) input.ShiftUp++;
                if (Take(VehicleCommand.ShiftDown)) input.ShiftDown++;
                input.ToggleIgnition |= Take(VehicleCommand.Ignition);
                input.ToggleDiffLock |= Take(VehicleCommand.DiffLock);
                if (Take(VehicleCommand.DrivingMode)) { Mode = (DrivingMode)(((int)Mode + 1) % 3); ModeStamp++; }
                if (Take(VehicleCommand.Range)) input.SelectTransfer = (int)(_vehicle.Transfer == TransferMode.FourLow ? TransferMode.TwoHigh : TransferMode.FourLow);
                if (Ctis != null)
                {
                    if (Take(VehicleCommand.CtisLess)) Ctis.StepMode(-1);
                    if (Take(VehicleCommand.CtisMore)) Ctis.StepMode(1);
                }
                if (Cabin != null)
                {
                    if (Take(VehicleCommand.ParkBrake)) Cabin.ParkBrake = !Cabin.ParkBrake;
                    if (Take(VehicleCommand.Wipers)) Cabin.Wipers = !Cabin.Wipers;
                }
                if (Electrics != null)
                {
                    if (Take(VehicleCommand.Lights)) Electrics.Lights = (LightSwitch)(((int)Electrics.Lights + 1) % 3);
                    if (Take(VehicleCommand.HighBeam)) Electrics.HighBeam = !Electrics.HighBeam;
                    if (Take(VehicleCommand.Fog)) Electrics.Fog = !Electrics.Fog;
                    if (Take(VehicleCommand.Dome)) Electrics.Dome = !Electrics.Dome;
                    if (Take(VehicleCommand.Hazard)) Electrics.Hazard = !Electrics.Hazard;
                    if (Take(VehicleCommand.TurnLeft)) Electrics.Turn = Electrics.Turn < 0 ? 0 : -1;
                    if (Take(VehicleCommand.TurnRight)) Electrics.Turn = Electrics.Turn > 0 ? 0 : 1;
                }
            }
            else System.Array.Clear(_commands, 0, _commands.Length);

            _throttle = Ramp(_throttle, kThrottle, ThrottleRise, ThrottleFall, dt);
            _brake = Ramp(_brake, kBrake, BrakeRise, BrakeFall, dt);
            _clutch = Ramp(_clutch, kClutch, ClutchPress, ClutchRelease, dt);
            if (Mathf.Approximately(kSteer, 0f) || Mathf.Sign(kSteer) != Mathf.Sign(_steer)) _steer = Mathf.MoveTowards(_steer, 0f, SteerReturn * dt);
            float steerReach = Mathf.Lerp(1f, SteerAtSpeed, Mathf.InverseLerp(10f, SteerFadeSpeed, Mathf.Abs(_vehicle != null ? _vehicle.SpeedKmh : 0f)));
            if (!Mathf.Approximately(kSteer, 0f)) _steer = Mathf.MoveTowards(_steer, kSteer * steerReach, SteerRise * dt);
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
                if (gp.startButton.wasPressedThisFrame) { Mode = (DrivingMode)(((int)Mode + 1) % 3); ModeStamp++; }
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
            input.Throttle = Mathf.Clamp01(ThrottleCurve.Evaluate(throttle));
            input.Brake = Mathf.Clamp01(BrakeCurve.Evaluate(brake)) * air;
            input.Steer = steer;
            input.Clutch = clutch;
            input.Handbrake = Cabin != null ? Cabin.ParkBrakeForce : 0f;
            LocalThrottle = throttle; LocalBrake = brake; LocalSteer = steer; LocalClutch = clutch;
            // Waiting for the crew: the engine, the heater and every switch work, but the parking brake will not come
            // off and no gear goes in. Trying to is answered by the driver, out loud, and by nothing else.
            NetSession session = NetSession.Instance;
            if (Occupied && session != null && session.CrewHold)
            {
                bool tried = input.ShiftUp > 0 || input.ShiftDown > 0 || (Cabin != null && !Cabin.ParkBrake);
                input.ShiftUp = 0;
                input.ShiftDown = 0;
                input.Handbrake = 1f;
                if (Cabin != null) Cabin.ParkBrake = true;
                if (tried && Time.unscaledTime > _heldBackAt + 6f)
                {
                    _heldBackAt = Time.unscaledTime;
                    DriverVoice.SayOneOf(HeldBack);
                }
            }
            DriveGearbox(ref input, throttle, dt);
            // Automatic: stopped with no pedal, it holds where it is (on the service brake, so only with air) until the
            // throttle asks it to go.
            if (Mode == DrivingMode.Automatic && Selector != 0)
            {
                if (throttle > 0.05f) _holding = false;
                else if (throttle < 0.02f && Mathf.Abs(_vehicle.ForwardSpeed) < StandstillBelow) _holding = true;
                if (_holding) input.Brake = Mathf.Max(input.Brake, StandstillHold * air);
            }
            else _holding = false;
            _vehicle.SetInput(input);
        }

        /// <summary>
        /// Applies the driving mode. Assisted and Manual only set who works the clutch. Automatic turns the driver's
        /// E/Q into a selector (R – N – D) and does the shifting: up when the engine has the revs to spare and would
        /// still be pulling in the next gear, down when it is about to labour. The heavier the foot, the later the shift.
        /// </summary>
        private void DriveGearbox(ref DriverInput input, float throttle, float dt)
        {
            VehicleSim sim = _vehicle.Sim;
            if (sim == null) return;
            TransmissionSim tr = sim.Transmission;
            tr.ClutchAssist = Mode != DrivingMode.Manual;
            if (Mode != DrivingMode.Automatic)
            {
                Selector = tr.Gear > 0 ? 1 : tr.Gear < 0 ? -1 : 0;
                return;
            }

            float speed = _vehicle.ForwardSpeed;
            int ask = input.ShiftUp - input.ShiftDown;
            input.ShiftUp = input.ShiftDown = 0;
            if (ask != 0)
            {
                int next = Mathf.Clamp(Selector + (ask > 0 ? 1 : -1), -1, 1);
                // no reverse while rolling forwards, no drive while rolling back
                if (!(next < 0 && speed > 1.5f) && !(next > 0 && speed < -1.5f) && next != Selector) { Selector = next; ModeStamp++; }
            }

            int gear = tr.Gear, want = gear;
            float rpm = sim.EngineRpm;
            if (Selector == 0) want = 0;
            else if (Selector < 0) want = -1;
            else if (gear <= 0) want = 1;
            else
            {
                float up = Mathf.Lerp(UpshiftRpm.x, UpshiftRpm.y, throttle), down = Mathf.Lerp(DownshiftRpm.x, DownshiftRpm.y, throttle);
                int top = tr.P.GearCount;
                if (gear < top && throttle > 0.05f && speed > 0.8f && rpm > up)
                {
                    // only if the next gear would not drop the engine straight back into a downshift
                    float after = rpm * Mathf.Abs(tr.RatioOf(gear + 1) / tr.RatioOf(gear));
                    if (after > down + 90f) want = gear + 1;
                }
                else if (gear > 1 && rpm < down) want = gear - 1;
            }

            _autoTimer -= dt;
            if (want == gear || tr.Shifting || _autoTimer > 0f) return;
            bool selecting = want <= 0 || gear <= 0;           // moving the selector is quick; changing ratio takes its time
            if (want > gear) input.ShiftUp = 1; else input.ShiftDown = 1;
            _autoTimer = selecting ? 0.2f : MinShiftInterval;
        }

        /// <summary>pedal^<paramref name="exponent"/> as a curve (eleven keys with matching slopes), for the pedal-curve defaults.</summary>
        public static AnimationCurve PowerCurve(float exponent)
        {
            var keys = new Keyframe[11];
            for (int i = 0; i <= 10; i++)
            {
                float x = i / 10f, slope = exponent * Mathf.Pow(Mathf.Max(x, 1e-4f), exponent - 1f);
                keys[i] = new Keyframe(x, Mathf.Pow(x, exponent), slope, slope);
            }
            return new AnimationCurve(keys);
        }

        private static float Ramp(float current, float target, float rise, float fall, float dt) =>
            Mathf.MoveTowards(current, target, (target > current ? rise : fall) * dt);
    }
}
