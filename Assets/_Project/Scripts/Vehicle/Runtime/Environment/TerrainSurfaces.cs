using System.Collections.Generic;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// What a terrain is made of under a wheel. A terrain is one collider with one physics material, so the usual
    /// lookup by material cannot tell asphalt from forest floor on it; this reads the terrain's painted layers instead.
    /// The first time a wheel touches it, it boils the paint down to one byte a texel (the layer that dominates there), so a lookup is an array
    /// read and nothing is allocated while driving.
    /// </summary>
    [RequireComponent(typeof(Terrain))]
    public sealed class TerrainSurfaces : MonoBehaviour
    {
        [Tooltip("Surface for each terrain layer, in the terrain's own layer order. Missing or empty entries fall back to the database default.")]
        public SurfaceConfig[] Surfaces = new SurfaceConfig[0];

        private static readonly Dictionary<Collider, TerrainSurfaces> ByCollider = new Dictionary<Collider, TerrainSurfaces>();
        private byte[] _dominant;
        private int _width, _height;
        private Vector3 _origin, _size;
        private Collider _collider;
        private bool _surveyed;

        private void OnEnable()
        {
            _collider = GetComponent<Collider>();
            if (_collider != null) ByCollider[_collider] = this;
        }

        private void OnDisable()
        {
            if (_collider != null) ByCollider.Remove(_collider);
        }

        /// <summary>Read the paint once, the first time a wheel is on this terrain: a world has sixteen of these and a truck is on one or two.</summary>
        private void Survey()
        {
            _surveyed = true;
            TerrainData data = GetComponent<Terrain>().terrainData;
            if (data == null) return;
            _width = data.alphamapWidth;
            _height = data.alphamapHeight;
            _origin = transform.position;
            _size = data.size;
            int layers = data.alphamapLayers;
            float[,,] paint = data.GetAlphamaps(0, 0, _width, _height);
            _dominant = new byte[_width * _height];
            for (int y = 0; y < _height; y++)
                for (int x = 0; x < _width; x++)
                {
                    int best = 0;
                    float most = 0f;
                    for (int k = 0; k < layers; k++)
                        if (paint[y, x, k] > most) { most = paint[y, x, k]; best = k; }
                    _dominant[y * _width + x] = (byte)best;
                }
        }

        /// <summary>The surface at a point on a terrain collider, if that collider is a terrain that knows.</summary>
        public static bool TryResolve(Collider collider, Vector3 point, out SurfaceConfig surface)
        {
            surface = null;
            if (collider == null || !ByCollider.TryGetValue(collider, out TerrainSurfaces t)) return false;
            if (!t._surveyed) t.Survey();
            if (t._dominant == null) return false;
            int x = Mathf.Clamp((int)((point.x - t._origin.x) / t._size.x * t._width), 0, t._width - 1);
            int y = Mathf.Clamp((int)((point.z - t._origin.z) / t._size.z * t._height), 0, t._height - 1);
            int layer = t._dominant[y * t._width + x];
            if (layer < t.Surfaces.Length) surface = t.Surfaces[layer];
            return surface != null;
        }
    }
}
