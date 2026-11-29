using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Keeps a world of many terrain tiles cheap: only the tiles round the camera are drawn in full. A tile further
    /// off than <see cref="FullRange"/> stops drawing its trees and grass altogether (the far forest is
    /// <see cref="ForestImpostors"/>' business) and is drawn from a much coarser mesh; it comes back as the camera
    /// nears it. Checked a few times a second, one tile after another, so it costs nothing to speak of.
    /// <para>The tiles stay loaded and their colliders stay on: a truck left standing on a far tile must not fall
    /// through it. Unloading far tiles altogether would need the world split into scenes.</para>
    /// </summary>
    public sealed class WorldStreamer : MonoBehaviour
    {
        public Terrain[] Tiles = new Terrain[0];
        [Tooltip("A tile within this of the camera is drawn in full (m, from the tile's nearest edge).")]
        public float FullRange = 350f;
        [Tooltip("Mesh error allowed on a tile in full, and on one far off (pixels). More = fewer triangles.")]
        public Vector2 PixelError = new Vector2(7f, 22f);
        [Tooltip("How far the ground keeps its full eight-layer paint before it falls back to one flat picture of itself (m).")]
        public float PaintDistance = 220f;

        private Camera _cam;
        private int _next;
        private float _wait;
        private bool[] _full = new bool[0];

        private void Start()
        {
            _full = new bool[Tiles.Length];
            for (int i = 0; i < Tiles.Length; i++) Apply(i, Near(i), true);
        }

        private bool Near(int i)
        {
            if (_cam == null) _cam = Camera.main;
            Terrain t = Tiles[i];
            if (t == null || t.terrainData == null || _cam == null) return true;
            Vector3 o = t.transform.position, size = t.terrainData.size, eye = _cam.transform.position;
            float dx = Mathf.Max(0f, Mathf.Max(o.x - eye.x, eye.x - (o.x + size.x))), dz = Mathf.Max(0f, Mathf.Max(o.z - eye.z, eye.z - (o.z + size.z)));
            // A little slack either way, so a camera sitting on the line does not flip the tile every check.
            float range = FullRange * (_full.Length > i && _full[i] ? 1.15f : 1f);
            return dx * dx + dz * dz < range * range;
        }

        private void Apply(int i, bool full, bool force)
        {
            Terrain t = Tiles[i];
            if (t == null || (!force && _full[i] == full)) return;
            _full[i] = full;
            t.drawTreesAndFoliage = full;
            t.heightmapPixelError = full ? PixelError.x : PixelError.y;
            t.basemapDistance = full ? PaintDistance : 0f;
        }

        private void Update()
        {
            if (Tiles.Length == 0) return;
            _wait -= Time.unscaledDeltaTime;
            if (_wait > 0f) return;
            _wait = 0.08f;
            _next = (_next + 1) % Tiles.Length;
            Apply(_next, Near(_next), false);
        }
    }
}
