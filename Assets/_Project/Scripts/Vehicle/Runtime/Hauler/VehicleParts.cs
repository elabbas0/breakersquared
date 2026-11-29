using System;
using System.Collections.Generic;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The parts of the model that open on a hinge: doors, bonnet, tailgate, hatches. Each is a bone at its hinge;
    /// this turns it between shut and open. Parts are local to each player's game (not sent to the other player).
    /// </summary>
    public sealed class VehicleParts : MonoBehaviour
    {
        [Serializable]
        public struct Spec
        {
            public string Bone;
            [Tooltip("Key of the part's name in UiStrings.")]
            public string LabelKey;
            [Tooltip("Hinge axis in vehicle space (x right, y up, z forward).")]
            public Vector3 Axis;
            public float OpenAngle;
            [Tooltip("Seat this door belongs to (0 driver, 1 passenger), or -1.")]
            public int Seat;
        }

        public sealed class Part
        {
            public Spec Spec;
            public Transform Bone;
            public Quaternion Rest;
            public Vector3 LocalAxis, AnchorLocal;
            public float Open, Target;
            /// <summary>Swing open, then shut again by itself: someone getting in or out.</summary>
            public bool AutoClose;
            public bool IsOpen => Target > 0.5f;
        }

        public Transform Model;
        public Spec[] Specs = new Spec[0];
        [Tooltip("Seconds to swing fully open.")]
        public float SwingTime = 0.7f;

        private readonly List<Part> _parts = new List<Part>();
        public IReadOnlyList<Part> Parts => _parts;

        private void Awake()
        {
            if (Model == null) return;
            var byName = new Dictionary<string, Transform>();
            foreach (Transform t in Model.GetComponentsInChildren<Transform>(true)) if (!byName.ContainsKey(t.name)) byName.Add(t.name, t);
            foreach (Spec s in Specs)
            {
                if (!byName.TryGetValue(s.Bone, out Transform bone)) continue;
                var part = new Part { Spec = s, Bone = bone, Rest = bone.localRotation };
                part.LocalAxis = bone.InverseTransformDirection(transform.TransformDirection(s.Axis.normalized)).normalized;
                // Where to point at it: the middle of what hangs on the hinge.
                Renderer[] rends = bone.GetComponentsInChildren<Renderer>(true);
                if (rends.Length > 0)
                {
                    Bounds b = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                    part.AnchorLocal = bone.InverseTransformPoint(b.center);
                }
                _parts.Add(part);
            }
        }

        public Part Find(string bone)
        {
            foreach (Part p in _parts) if (p.Spec.Bone == bone) return p;
            return null;
        }

        public Part DoorOfSeat(int seat)
        {
            foreach (Part p in _parts) if (p.Spec.Seat == seat) return p;
            return null;
        }

        /// <summary>The latch lets go and the part starts to swing open.</summary>
        public event Action<Part> Opening;
        /// <summary>The part has swung shut.</summary>
        public event Action<Part> Closed;

        public void Toggle(Part p) { if (p != null) { p.AutoClose = false; p.Target = p.IsOpen ? 0f : 1f; } }
        public void Set(Part p, bool open) { if (p != null) { p.AutoClose = false; p.Target = open ? 1f : 0f; } }

        /// <summary>Someone passes through: a shut part opens and shuts behind them, an open one is pulled shut.</summary>
        public void PassThrough(Part p)
        {
            if (p == null) return;
            if (p.Open <= 0f && p.Target <= 0f) { p.Target = 1f; p.AutoClose = true; }
            else { p.Target = 0f; p.AutoClose = false; }
        }

        private void Update()
        {
            float step = Time.deltaTime / Mathf.Max(0.05f, SwingTime);
            foreach (Part p in _parts)
            {
                if (Mathf.Approximately(p.Open, p.Target)) continue;
                bool wasShut = p.Open <= 0f;
                p.Open = Mathf.MoveTowards(p.Open, p.Target, step);
                if (wasShut && p.Open > 0f) Opening?.Invoke(p);
                else if (!wasShut && p.Open <= 0f) Closed?.Invoke(p);
                if (p.AutoClose && p.Open >= 1f) { p.AutoClose = false; p.Target = 0f; }
                float eased = p.Open * p.Open * (3f - 2f * p.Open);
                p.Bone.localRotation = p.Rest * Quaternion.AngleAxis(p.Spec.OpenAngle * eased, p.LocalAxis);
            }
        }
    }
}
