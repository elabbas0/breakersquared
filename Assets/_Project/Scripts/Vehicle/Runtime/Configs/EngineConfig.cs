using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    [CreateAssetMenu(menuName = "Breaker/Vehicle/Engine Config", fileName = "Engine_")]
    public sealed class EngineConfig : ScriptableObject
    {
        [Tooltip("Torque/Friction curves: Values are sampled uniformly from 0 to XMax RPM.")]
        public EngineParams Params = EngineParams.ScoutPetrol;
    }
}
