using System;
using System.Collections.Generic;
using Breaker.Vehicle.Sim;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Maps collider physics materials to tire surface parameters. M4 adds terrain-layer and rut-map lookup in front
    /// of this; the API (Resolve by collider) stays the same.
    /// </summary>
    [CreateAssetMenu(menuName = "Breaker/Surfaces/Surface Database", fileName = "SurfaceDatabase")]
    public sealed class SurfaceDatabase : ScriptableObject
    {
        [Serializable]
        public struct Entry
        {
            public PhysicsMaterial Material;
            public SurfaceConfig Surface;
        }

        public SurfaceConfig Default;
        public Entry[] Entries = Array.Empty<Entry>();

        private Dictionary<PhysicsMaterial, SurfaceConfig> _lookup;

        private void OnEnable() => _lookup = null;
        private void OnValidate() => _lookup = null;

        private void Build()
        {
            _lookup = new Dictionary<PhysicsMaterial, SurfaceConfig>(Entries != null ? Entries.Length : 0);
            if (Entries == null) return;
            foreach (var e in Entries)
                if (e.Material != null && e.Surface != null) _lookup[e.Material] = e.Surface;
        }

        /// <summary>Surface config for a collider (falls back to <see cref="Default"/>). Allocation-free after the first call.</summary>
        public SurfaceConfig Resolve(Collider collider)
        {
            if (_lookup == null) Build();
            if (collider != null)
            {
                PhysicsMaterial mat = collider.sharedMaterial;
                if (mat != null && _lookup.TryGetValue(mat, out SurfaceConfig s)) return s;
            }
            return Default;
        }

        public SurfaceParams ResolveParams(Collider collider)
        {
            SurfaceConfig s = Resolve(collider);
            return s != null ? s.Params : SurfaceParams.Default;
        }
    }
}
