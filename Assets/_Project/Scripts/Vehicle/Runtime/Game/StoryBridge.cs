using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// A bridge the storm took a span out of. The piers stand; the missing span is put back when the bridge section
    /// has been brought to the washout (<see cref="StoryDirector"/> calls <see cref="Repair"/>). While it is out, the
    /// way along the roads (<see cref="RoadNetwork"/>) does not lead over the gap.
    /// </summary>
    public sealed class StoryBridge : MonoBehaviour
    {
        [Tooltip("The missing span: its deck, rails and what makes them solid. Off until the bridge is repaired.")]
        public GameObject Span;

        public bool Repaired => Span == null || Span.activeSelf;

        /// <summary>Counts up whenever any story bridge breaks or is repaired, so routes worked out before are worked out again.</summary>
        public static int Version { get; private set; }

        private Bounds _gap;
        private bool _measured;

        public void Break() { if (Span != null && Span.activeSelf) { Measure(); Span.SetActive(false); Version++; } }
        public void Repair() { if (Span != null && !Span.activeSelf) { Span.SetActive(true); Version++; } }

        /// <summary>Where the missing span is, in the world (its box, worked out even while it is switched off).</summary>
        public Bounds Gap { get { Measure(); return _gap; } }

        private void Awake() => Measure();

        /// <summary>
        /// The span's box in the world, from what makes it solid (its box colliders, which keep their size while switched
        /// off) and from its models where they are still their own. Not from a model that has been batched: in a build,
        /// static batching gives every static model the whole scene's combined mesh, whose box covers most of the map,
        /// and every road near the player then counted as the missing span.
        /// </summary>
        private void Measure()
        {
            if (_measured || Span == null) return;
            _measured = true;
            bool first = true;
            void Add(Matrix4x4 m, Vector3 centre, Vector3 half)
            {
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = m.MultiplyPoint3x4(centre + Vector3.Scale(half, new Vector3((c & 1) == 0 ? -1 : 1, (c & 2) == 0 ? -1 : 1, (c & 4) == 0 ? -1 : 1)));
                    if (first) { _gap = new Bounds(corner, Vector3.zero); first = false; } else _gap.Encapsulate(corner);
                }
            }
            foreach (BoxCollider box in Span.GetComponentsInChildren<BoxCollider>(true))
                Add(box.transform.localToWorldMatrix, box.center, box.size * 0.5f);
            foreach (MeshFilter mf in Span.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                if (mf.TryGetComponent(out Renderer r) && r.isPartOfStaticBatch) continue;
                Add(mf.transform.localToWorldMatrix, mf.sharedMesh.bounds.center, mf.sharedMesh.bounds.extents);
            }
            if (first) _gap = new Bounds(Span.transform.position, Vector3.one * 8f);
        }
    }
}
