using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    [CreateAssetMenu(menuName = "Breaker/Vehicle/Suspension Config", fileName = "Suspension_")]
    public sealed class SuspensionConfig : ScriptableObject
    {
        public SuspensionParams Params = SuspensionParams.ScoutFront;
    }
}
