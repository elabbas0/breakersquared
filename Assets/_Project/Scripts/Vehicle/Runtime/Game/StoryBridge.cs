using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// A bridge the storm took a span out of. The piers stand; the missing span is put back when the bridge section
    /// has been brought to the washout (<see cref="StoryDirector"/> calls <see cref="Repair"/>).
    /// </summary>
    public sealed class StoryBridge : MonoBehaviour
    {
        [Tooltip("The missing span: its deck, rails and what makes them solid. Off until the bridge is repaired.")]
        public GameObject Span;

        public bool Repaired => Span == null || Span.activeSelf;

        public void Break() { if (Span != null) Span.SetActive(false); }
        public void Repair() { if (Span != null) Span.SetActive(true); }
    }
}
