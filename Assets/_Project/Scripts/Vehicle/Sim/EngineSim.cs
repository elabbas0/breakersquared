using System;
using Breaker.Core;

namespace Breaker.Vehicle.Sim
{
    /// <summary>
    /// Lumped crank model. The drivetrain solver owns integration: it asks for the external (combustion + starter)
    /// torque and applies friction as a bounded constraint so the crank can stop dead without jitter.
    /// </summary>
    public sealed class EngineSim
    {
        public readonly EngineParams P;

        /// <summary>Crank speed (rad/s). Can go slightly negative if the vehicle rolls back in gear.</summary>
        public float AngularVelocity;
        public bool Running { get; private set; }
        public bool Ignition = true;
        /// <summary>Fuel reaching the engine (M6: fuel pump/tank). Cleared = engine dies.</summary>
        public bool FuelAvailable = true;
        /// <summary>Starter effectiveness (M6: battery charge/health). 1 = healthy.</summary>
        public float StarterScale = 1f;

        /// <summary>Throttle actually applied this sub-step (pedal, idle controller, limiter).</summary>
        public float EffectiveThrottle { get; private set; }
        public bool LimiterActive { get; private set; }
        /// <summary>Incremented every time the engine stalls (audio/UI hook).</summary>
        public int StallCount { get; private set; }
        /// <summary>Last combustion torque produced (N·m, net of friction at that RPM).</summary>
        public float NetTorque { get; private set; }

        private float _idleIntegral;

        public EngineSim(in EngineParams p)
        {
            P = p;
        }

        public float Rpm => AngularVelocity * MathX.RadPerSecToRpm;

        /// <summary>Network correction: take the owner's word for whether the engine is firing, and how fast it turns.</summary>
        public void NetApply(bool running, float angularVelocity, float blend)
        {
            Running = running;
            AngularVelocity += (angularVelocity - AngularVelocity) * MathX.Clamp01(blend);
        }
        public float InvInertia => 1f / Math.Max(0.01f, P.Inertia);

        public void Reset(bool running)
        {
            Running = running;
            AngularVelocity = running ? P.IdleRpm * MathX.RpmToRadPerSec : 0f;
            _idleIntegral = 0f;
            LimiterActive = false;
        }

        /// <summary>Combustion (gross) + starter torque for this sub-step (N·m). Friction is not included.</summary>
        public float ExternalTorque(float pedal, bool starter, float dt)
        {
            float rpm = Rpm;
            float torque = 0f;
            float friction = FrictionTorque();

            if (starter && !Running)
            {
                float k = Math.Max(0f, 1f - rpm / Math.Max(1f, P.StarterNoLoadRpm));
                torque += P.StarterTorque * StarterScale * k;
            }

            EffectiveThrottle = 0f;
            NetTorque = -friction;
            if (Running && rpm > 0f)
            {
                // Idle PI controller on normalised RPM error.
                float err = (P.IdleRpm - rpm) / Math.Max(1f, P.IdleRpm);
                _idleIntegral = MathX.Clamp(_idleIntegral + err * P.IdleGainI * dt, 0f, P.IdleMaxThrottle);
                float idleThrottle = MathX.Clamp(P.IdleGainP * err + _idleIntegral, 0f, P.IdleMaxThrottle);

                if (rpm > P.LimiterRpm) LimiterActive = true;
                else if (rpm < P.LimiterRpm - 150f) LimiterActive = false;

                float thr = Math.Max(MathX.Clamp01(pedal), idleThrottle);
                if (LimiterActive) thr = 0f;
                EffectiveThrottle = thr;

                // Torque curve is net at WOT, so the gross combustion torque adds the friction back.
                float gross = thr * (P.TorqueCurve.Evaluate(rpm) + friction);
                torque += gross;
                NetTorque = gross - friction;
            }
            return torque;
        }

        /// <summary>Friction/pumping torque magnitude at the current RPM (N·m).</summary>
        public float FrictionTorque() => Math.Max(0f, P.FrictionCurve.Evaluate(Math.Abs(Rpm)));

        /// <summary>Catch / stall / shutdown transitions. Call after the drivetrain solve.</summary>
        public void PostSubstep(bool starter)
        {
            float rpm = Rpm;
            if (!Running)
            {
                if (starter && Ignition && FuelAvailable && rpm >= P.CatchRpm)
                {
                    Running = true;
                    _idleIntegral = P.IdleMaxThrottle * 0.5f;
                }
                return;
            }

            if (!Ignition || !FuelAvailable)
            {
                Running = false;
                return;
            }

            if (!starter && rpm < P.StallRpm)
            {
                Running = false;
                StallCount++;
            }
        }
    }
}
