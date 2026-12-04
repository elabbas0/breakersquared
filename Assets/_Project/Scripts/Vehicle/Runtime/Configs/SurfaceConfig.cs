using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    [CreateAssetMenu(menuName = "Breaker/Surfaces/Surface Config", fileName = "Surface_")]
    public sealed class SurfaceConfig : ScriptableObject
    {
        public SurfaceParams Params = SurfaceParams.Default;
        [Tooltip("How much this surface cakes tyres and bodywork: 0 = clean and firm, 1 = deep wet mud.")]
        [Range(0f, 1f)] public float Mud;
        [Tooltip("Colour used by the debug overlay for contacts on this surface.")]
        public Color DebugColor = Color.gray;
        [Tooltip("Natural ground (forest floor, grass): far from the roads it is hard going, see RoadNetwork.WildFrom.")]
        public bool Wild;
    }
}
