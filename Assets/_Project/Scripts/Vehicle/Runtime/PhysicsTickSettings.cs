using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>Enforces the project's fixed physics tick (100 Hz) even if ProjectSettings drift.</summary>
    public static class PhysicsTickSettings
    {
        public const float FixedDeltaTime = 0.01f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Apply()
        {
            if (!Mathf.Approximately(Time.fixedDeltaTime, FixedDeltaTime))
            {
                Debug.Log($"[breaker²] Fixed timestep {Time.fixedDeltaTime:0.####} s → {FixedDeltaTime} s (100 Hz).");
                Time.fixedDeltaTime = FixedDeltaTime;
            }
            Time.maximumDeltaTime = 0.1f; // never run more than 10 physics ticks per frame
        }
    }
}
