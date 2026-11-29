using System.Collections.Generic;
using Breaker.Net;
using Breaker.Vehicle.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Breaker.Vehicle
{
    /// <summary>
    /// A winch on the front bumper. <b>R</b> hooks the cable to the nearest solid thing ahead (a tree, a rock, another
    /// truck) or lets it go; <b>U</b> winds in, <b>Y</b> pays out. The cable only ever pulls, up to what the winch can hold.
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class VehicleWinch : MonoBehaviour
    {
        public float Reach = 28f;
        [Tooltip("Cable speed (m/s).")]
        public float Speed = 0.55f;
        [Tooltip("Most the winch pulls, in multiples of the truck's own weight.")]
        public float PullWeights = 1.1f;

        public bool Hooked { get; private set; }
        public float Tension { get; private set; }
        /// <summary>Set by whoever is driving: +1 wind in, −1 pay out.</summary>
        [System.NonSerialized] public float Wind;

        private VehicleController _vehicle;
        private Vector3 _mount;               // vehicle space
        private Collider _anchor;
        private Vector3 _anchorLocal;
        private bool _fixedAnchor;            // hooked to a point in the world (a tree of the terrain), not to a collider
        private Vector3 _fixedPoint;
        private float _length;
        private LineRenderer _line;
        private static readonly Collider[] Found = new Collider[64];

        private void Start()
        {
            _vehicle = GetComponent<VehicleController>();
            // The bumper: front of the foremost collider, at its height.
            float front = 1.5f, height = 0.8f;
            foreach (BoxCollider b in GetComponentsInChildren<BoxCollider>())
            {
                Vector3 c = transform.InverseTransformPoint(b.transform.TransformPoint(b.center));
                float f = c.z + 0.5f * b.size.z * b.transform.lossyScale.z;
                if (f > front) { front = f; height = Mathf.Clamp(c.y, 0.5f, 1.2f); }
            }
            _mount = new Vector3(0f, height, front);

            var go = new GameObject("WinchCable");
            go.transform.SetParent(transform, false);
            _line = go.AddComponent<LineRenderer>();
            _line.positionCount = 2;
            _line.startWidth = _line.endWidth = 0.022f;
            _line.useWorldSpace = true;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Shader sh = Shader.Find("HDRP/Unlit");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh != null)
            {
                var m = new Material(sh) { name = "WinchCable" };
                if (m.HasProperty("_UnlitColor")) m.SetColor("_UnlitColor", new Color(0.05f, 0.05f, 0.055f));
                _line.sharedMaterial = m;
            }
            _line.enabled = false;
        }

        public Vector3 MountWorld => transform.TransformPoint(_mount);
        private Vector3 AnchorWorld => _fixedAnchor ? _fixedPoint : _anchor != null ? _anchor.transform.TransformPoint(_anchorLocal) : MountWorld;

        /// <summary>Hook on to the nearest solid thing ahead, or let go.</summary>
        public bool Toggle()
        {
            if (Hooked) { Release(); return false; }
            Vector3 from = MountWorld, fwd = transform.forward;
            int n = Physics.OverlapSphereNonAlloc(from + fwd * (Reach * 0.5f), Reach * 0.55f, Found, ~(1 << 2), QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                Collider c = Found[i];
                if (c.transform.IsChildOf(transform)) continue;
                // Something to tie on to: a tree, a rock, another truck. Not the ground.
                if (c is MeshCollider mc && !mc.convex) continue;
                if (c is TerrainCollider) continue;
                Vector3 p = c.ClosestPoint(from + Vector3.up * 0.4f);
                Vector3 to = p - from;
                float d = to.magnitude;
                if (d < 1.5f || d > Reach || Vector3.Dot(to / d, fwd) < 0.35f) continue;
                if (d < best) { best = d; _anchor = c; _anchorLocal = c.transform.InverseTransformPoint(p); _fixedAnchor = false; }
            }
            // The trees of a terrain are not objects: look through the ones planted near here for a trunk worth a cable.
            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                TerrainData data = terrain.terrainData;
                if (data == null) continue;
                Vector3 o = terrain.transform.position, size = data.size;
                if (from.x < o.x - Reach || from.z < o.z - Reach || from.x > o.x + size.x + Reach || from.z > o.z + size.z + Reach) continue;
                TreePrototype[] kinds = data.treePrototypes;
                var trunk = new bool[kinds.Length];
                for (int k = 0; k < kinds.Length; k++) trunk[k] = kinds[k].prefab != null && kinds[k].prefab.GetComponent<Collider>() != null;
                foreach (TreeInstance tree in data.treeInstances)
                {
                    if (tree.prototypeIndex < 0 || tree.prototypeIndex >= trunk.Length || !trunk[tree.prototypeIndex]) continue;
                    float tx = o.x + tree.position.x * size.x - from.x, tz = o.z + tree.position.z * size.z - from.z;
                    if (tx > Reach || tx < -Reach || tz > Reach || tz < -Reach) continue;
                    var p = new Vector3(from.x + tx, o.y + tree.position.y * size.y + 1.1f, from.z + tz);
                    Vector3 to = p - from;
                    float d = to.magnitude;
                    if (d < 2f || d > Reach || Vector3.Dot(to / d, fwd) < 0.35f) continue;
                    if (d < best) { best = d; _anchor = null; _fixedAnchor = true; _fixedPoint = p; }
                }
            }
            if (best == float.MaxValue) { _anchor = null; _fixedAnchor = false; return false; }
            _length = best;
            Hooked = true;
            _line.enabled = true;
            return true;
        }

        public void Release()
        {
            Hooked = false;
            _anchor = null;
            _fixedAnchor = false;
            Tension = 0f;
            if (_line != null) _line.enabled = false;
        }

        private void FixedUpdate()
        {
            if (!Hooked) return;
            if ((!_fixedAnchor && _anchor == null) || _vehicle.Body == null) { Release(); return; }
            float dt = Time.fixedDeltaTime;
            Vector3 from = MountWorld, to = AnchorWorld - from;
            float dist = to.magnitude;
            if (dist < 0.05f) return;
            _length = Mathf.Clamp(_length - Wind * Speed * dt, 1.2f, Reach + 4f);
            float stretch = dist - _length;
            Tension = 0f;
            if (stretch <= 0f) return;                                  // slack: a cable does not push
            Vector3 dir = to / dist;
            Rigidbody body = _vehicle.Body, other = _fixedAnchor ? null : _anchor.attachedRigidbody;
            float closing = Vector3.Dot(body.GetPointVelocity(from) - (other != null ? other.GetPointVelocity(AnchorWorld) : Vector3.zero), dir);
            float weight = body.mass * 9.81f;
            float pull = Mathf.Clamp(stretch * weight * 3f - closing * body.mass * 4f, 0f, weight * PullWeights);
            if (stretch > 1.2f && Wind <= 0f) _length = dist - 1.2f;      // the drum slips rather than hold more than it can
            Tension = pull;
            body.AddForceAtPosition(dir * pull, from, ForceMode.Force);
            if (other != null) other.AddForceAtPosition(-dir * pull, AnchorWorld, ForceMode.Force);
        }

        private void LateUpdate()
        {
            if (!Hooked || _line == null) return;
            _line.SetPosition(0, MountWorld);
            _line.SetPosition(1, AnchorWorld);
        }
    }
}
