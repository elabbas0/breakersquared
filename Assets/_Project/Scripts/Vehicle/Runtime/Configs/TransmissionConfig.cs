using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    [CreateAssetMenu(menuName = "Breaker/Vehicle/Transmission Config", fileName = "Transmission_")]
    public sealed class TransmissionConfig : ScriptableObject
    {
        public TransmissionParams Params = TransmissionParams.Scout;
    }
}
