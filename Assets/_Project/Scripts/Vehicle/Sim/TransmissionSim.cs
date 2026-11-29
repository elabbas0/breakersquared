using System;
using Breaker.Core;

namespace Breaker.Vehicle.Sim
{
    /// <summary>Gear state machine for manual (sequential with clutch) and automatic (P/R/N/D + scheduler) gearboxes.</summary>
    public sealed class TransmissionSim
    {
        public readonly TransmissionParams P;
        public TransmissionType Type;
        /// <summary>Manual only: the sim operates the clutch for gear changes and low RPM (keyboard-friendly).</summary>
        public bool ClutchAssist;

        /// <summary>-1 = reverse, 0 = neutral (or park), 1..N = forward gears.</summary>
        public int Gear { get; private set; }
        public AutoSelector Selector { get; private set; }
        /// <summary>Incremented on every refused (grinding) manual shift (audio hook).</summary>
        public int GrindCount { get; private set; }
        public bool LockupEngaged { get; internal set; }
        /// <summary>Clutch pedal after assist (what the clutch actually sees).</summary>
        public float EffectiveClutchPedal { get; private set; }

        private float _shiftTimer;
        private float _sinceShift = 10f;
        private float _assistShiftTimer;

        public TransmissionSim(in TransmissionParams p, TransmissionType type, bool clutchAssist)
        {
            P = p;
            Type = type;
            ClutchAssist = clutchAssist;
            Reset();
        }

        public void Reset()
        {
            Gear = 0;
            Selector = Type == TransmissionType.Automatic ? AutoSelector.Park : AutoSelector.Neutral;
            _shiftTimer = 0f;
            _sinceShift = 10f;
            _assistShiftTimer = 0f;
            LockupEngaged = false;
        }

        public bool Shifting => _shiftTimer > 0f;

        /// <summary>Network correction: the owner's gear, without the shift sequence.</summary>
        public void NetApplyGear(int gear)
        {
            if (gear == Gear) return;
            Gear = MathX.Clamp(gear, -1, P.GearCount);
            _sinceShift = 0f;
        }
        public bool IsPark => Type == TransmissionType.Automatic && Selector == AutoSelector.Park;

        public float RatioOf(int gear)
        {
            if (gear > 0 && gear <= P.GearCount) return P.ForwardRatios[gear - 1];
            if (gear < 0) return -Math.Abs(P.ReverseRatio);
            return 0f;
        }

        /// <summary>Signed gearbox ratio currently transmitting torque (0 in neutral, park or mid-shift).</summary>
        public float CurrentRatio => Shifting ? 0f : RatioOf(Gear);

        /// <summary>Human-readable gear for HUD/debug.</summary>
        public string GearLabel
        {
            get
            {
                if (Type == TransmissionType.Automatic)
                {
                    switch (Selector)
                    {
                        case AutoSelector.Park: return "P";
                        case AutoSelector.Reverse: return "R";
                        case AutoSelector.Neutral: return "N";
                        default: return GearNames[MathX.Clamp(Gear, 0, GearNames.Length - 1)];
                    }
                }
                if (Gear < 0) return "R";
                return Gear == 0 ? "N" : GearNames[MathX.Clamp(Gear, 0, GearNames.Length - 1)];
            }
        }

        private static readonly string[] GearNames = { "N", "1", "2", "3", "4", "5", "6", "7", "8", "9", "10" };

        /// <summary>
        /// Sequential shift request. Manual: R ← N → 1 → 2 … (needs clutch unless assisted).
        /// Automatic: moves the selector P ↔ R ↔ N ↔ D (direction changes are refused above walking speed).
        /// </summary>
        /// <returns>True if the shift happened.</returns>
        public bool RequestShift(int direction, float clutchPedal, float forwardSpeed)
        {
            if (direction == 0) return false;
            direction = direction > 0 ? 1 : -1;

            if (Type == TransmissionType.Automatic)
            {
                int target = MathX.Clamp((int)Selector + direction, (int)AutoSelector.Park, (int)AutoSelector.Drive);
                var sel = (AutoSelector)target;
                if (sel == Selector) return false;
                if (sel == AutoSelector.Reverse && forwardSpeed > 2f) return false;
                if (sel == AutoSelector.Park && Math.Abs(forwardSpeed) > 1f) return false;
                if (sel == AutoSelector.Drive && forwardSpeed < -2f) return false;
                Selector = sel;
                Gear = sel == AutoSelector.Drive ? 1 : (sel == AutoSelector.Reverse ? -1 : 0);
                LockupEngaged = false;
                _sinceShift = 0f;
                return true;
            }

            int next = MathX.Clamp(Gear + direction, -1, P.GearCount);
            if (next == Gear) return false;
            bool clutchOk = ClutchAssist || clutchPedal >= P.ShiftClutchThreshold;
            if (next != 0 && !clutchOk)
            {
                GrindCount++;
                return false;
            }
            Gear = next;
            _sinceShift = 0f;
            if (ClutchAssist) _assistShiftTimer = 0.25f;
            return true;
        }

        /// <summary>Tick-rate update: shift timers and the automatic shift scheduler.</summary>
        /// <param name="shaftOmegaToTurbineRpm">Multiply a gear ratio by this to get turbine RPM (= |ω_shaft|·final·range·60/2π).</param>
        public void Update(float dt, float throttle, float shaftOmegaToTurbineRpm)
        {
            _sinceShift += dt;
            if (_shiftTimer > 0f) _shiftTimer = Math.Max(0f, _shiftTimer - dt);
            if (_assistShiftTimer > 0f) _assistShiftTimer = Math.Max(0f, _assistShiftTimer - dt);

            if (Type != TransmissionType.Automatic || Selector != AutoSelector.Drive || Shifting) return;
            if (_sinceShift < P.MinTimeBetweenShifts) return;

            float thr = MathX.Clamp01(throttle);
            float rpm = Math.Abs(RatioOf(Gear)) * shaftOmegaToTurbineRpm;
            float up = MathX.Lerp(P.UpshiftRpmLight, P.UpshiftRpmFull, thr);
            float down = MathX.Lerp(P.DownshiftRpmLight, P.DownshiftRpmFull, thr);

            if (Gear < P.GearCount && rpm > up)
            {
                Gear++;
                BeginAutoShift();
            }
            else if (Gear > 1 && rpm < down)
            {
                float rpmBelow = Math.Abs(RatioOf(Gear - 1)) * shaftOmegaToTurbineRpm;
                if (rpmBelow < up * 0.92f)
                {
                    Gear--;
                    BeginAutoShift();
                }
            }
        }

        private void BeginAutoShift()
        {
            _shiftTimer = P.ShiftTime;
            _sinceShift = 0f;
            LockupEngaged = false;
        }

        /// <summary>Manual clutch torque capacity (N·m) for the given pedal, including clutch assist.</summary>
        public float ManualClutchCapacity(float pedal, float engineRpm, float idleRpm)
        {
            float eff = MathX.Clamp01(pedal);
            if (ClutchAssist)
            {
                if (Gear != 0)
                {
                    float engage = MathX.Clamp01((engineRpm - idleRpm * 1.05f) / Math.Max(1f, idleRpm * 0.9f));
                    eff = Math.Max(eff, 1f - engage);
                }
                if (_assistShiftTimer > 0f) eff = 1f;
            }
            EffectiveClutchPedal = eff;
            float disengage = MathX.SmoothStep01(MathX.InverseLerp(P.ClutchEngagedPedal, P.ClutchDisengagedPedal, eff));
            return P.ClutchMaxTorque * (1f - disengage);
        }
    }
}
