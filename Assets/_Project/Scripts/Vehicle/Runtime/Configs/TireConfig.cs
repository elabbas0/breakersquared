using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    [CreateAssetMenu(menuName = "Breaker/Vehicle/Tire Config", fileName = "Tire_")]
    public sealed class TireConfig : ScriptableObject
    {
        public TireParams Params = TireParams.ScoutAllTerrain;

        [Header("Full-wheel contact sampling")]
        [Tooltip("Sphere casts per column around the lower circumference (odd numbers keep one sample straight down).")]
        [Range(3, 41)] public int RadialSamples = 19;

        [Tooltip("Columns across the tread width. 1 = centre line only, 3 = shoulders + centre.")]
        [Range(1, 5)] public int LateralColumns = 3;

        [Tooltip("Half-angle of the sampled arc around 'down' (deg). 90 = from straight forward to straight back.")]
        [Range(20f, 120f)] public float SampleArcDegrees = 90f;

        [Tooltip("Radius of each sample sphere (m). Larger closes the gaps between rays (sharp edges are detected earlier) but blurs detail. Keep ≤ half the tread width when using several columns.")]
        [Range(0.01f, 0.2f)] public float SampleSphereRadius = 0.08f;
    }
}
