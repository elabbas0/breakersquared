namespace Breaker.Vehicle.Sim
{
    /// <summary>Driver inputs consumed by <see cref="VehicleSim"/> each physics tick. Steering is applied by the contact frames.</summary>
    public struct VehicleControls
    {
        public float Throttle;   // 0..1
        public float Brake;      // 0..1
        public float Clutch;     // 0..1 (1 = pedal floored = disengaged)
        public float Handbrake;  // 0..1
        public bool Starter;     // held
        public bool Ignition;    // key on
        public TransferMode Transfer;
        public bool DiffLock;        // engage selectable axle lockers
        public bool CenterDiffLock;  // permanent AWD: lock centre (if Locker)
    }
}
