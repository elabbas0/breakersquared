using System;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Writing the player's progress to disk, in one place, so the interface can say it is happening (the save
    /// indicator, design/quick-specs/ui-overhaul-2026-12-07.md). Game code calls <see cref="Flush"/> where it used to call
    /// <c>PlayerPrefs.Save</c>; the interface listens to <see cref="Saved"/>.
    /// </summary>
    public static class GameSave
    {
        /// <summary>Progress was just written.</summary>
        public static event Action Saved;
        /// <summary>When it last was (unscaled seconds since start; −1 never), and the game clock then (hours; −1 unknown).</summary>
        public static float LastAt { get; private set; } = -1f;
        public static float LastGameHours { get; private set; } = -1f;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() { LastAt = -1f; LastGameHours = -1f; Saved = null; }

        public static void Flush()
        {
            PlayerPrefs.Save();
            LastAt = Time.unscaledTime;
            TimeOfDay clock = UnityEngine.Object.FindFirstObjectByType<TimeOfDay>();
            LastGameHours = clock != null ? clock.Hours : -1f;
            Saved?.Invoke();
        }
    }

    /// <summary>
    /// Short news for the toasts (H7): money paid or charged, a job taken, a place found. The game posts; the
    /// interface (<see cref="Toasts"/>) queues and shows.
    /// </summary>
    public static class News
    {
        /// <summary>The kinds, most important first: money is shown before a job, a job before a find.</summary>
        public enum Kind { Money = 0, Job = 1, Found = 2 }

        /// <summary>kind, label (a caps word: PAID, CHARGED, JOB, FOUND), title, seconds to stay.</summary>
        public static event Action<Kind, string, string, float> Posted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() => Posted = null;

        public static void Post(Kind kind, string label, string title, float seconds = 3.5f) => Posted?.Invoke(kind, label, title, seconds);
    }
}
