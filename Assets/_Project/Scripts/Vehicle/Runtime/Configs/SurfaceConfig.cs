using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    [CreateAssetMenu(menuName = "Breaker/Surfaces/Surface Config", fileName = "Surface_")]
    public sealed class SurfaceConfig : ScriptableObject
    {
        public SurfaceParams Params = SurfaceParams.Default;
        [Tooltip("Colour used by the debug overlay for contacts on this surface.")]
        public Color DebugColor = Color.gray;
    }
}
