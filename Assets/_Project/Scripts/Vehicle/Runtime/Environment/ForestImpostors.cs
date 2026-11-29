using System.Collections.Generic;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The forest beyond arm's length. The terrain draws its trees as real meshes only out to
    /// <see cref="Near"/>; from there to <see cref="Far"/> every tree is two crossed cards carrying a picture of
    /// itself, drawn here a thousand at a time. A whole hillside of forest then costs a few draw calls and four
    /// triangles a tree, and it can be seen for kilometres instead of ending at the terrain's tree distance.
    /// <para>At start the trees are read from every terrain and sorted into square cells; each frame only the cells
    /// in view and in range are drawn. Cells that straddle <see cref="Near"/> are drawn as well as the real trees
    /// standing in them (the cards sit inside the crowns), so there is never a ring with no trees in it.</para>
    /// </summary>
    public sealed class ForestImpostors : MonoBehaviour
    {
        [Tooltip("For each tree prototype of the terrains (same order): the card mesh that stands in for it, or none.")]
        public Mesh[] Cards = new Mesh[0];
        public Material[] Materials = new Material[0];
        [Tooltip("Where the terrain stops drawing real trees (m). Set the terrains' tree distance to the same.")]
        public float Near = 150f;
        public float Far = 2800f;
        [Tooltip("Side of a cell (m). Smaller cells waste less on the overlap with the real trees and cull tighter; larger ones are fewer draw calls.")]
        public float CellSize = 125f;

        private sealed class Cell
        {
            public Bounds Bounds;
            public Matrix4x4[][] Trees;            // per prototype
        }

        private Cell[] _cells = new Cell[0];
        private readonly Plane[] _planes = new Plane[6];
        private Camera _cam;
        public int Drawn { get; private set; }

        private void Start()
        {
            var lists = new Dictionary<long, List<Matrix4x4>[]>(4096);
            var low = new Dictionary<long, float>(4096);
            var high = new Dictionary<long, float>(4096);
            int kinds = Cards.Length;
            foreach (Terrain terrain in Terrain.activeTerrains)
            {
                TerrainData data = terrain.terrainData;
                if (data == null) continue;
                Vector3 o = terrain.transform.position, size = data.size;
                foreach (TreeInstance t in data.treeInstances)
                {
                    int k = t.prototypeIndex;
                    if (k < 0 || k >= kinds || Cards[k] == null || k >= Materials.Length || Materials[k] == null) continue;
                    var p = new Vector3(o.x + t.position.x * size.x, o.y + t.position.y * size.y, o.z + t.position.z * size.z);
                    long key = ((long)Mathf.FloorToInt(p.x / CellSize) << 32) ^ (uint)Mathf.FloorToInt(p.z / CellSize);
                    if (!lists.TryGetValue(key, out List<Matrix4x4>[] cell))
                    {
                        cell = new List<Matrix4x4>[kinds];
                        lists.Add(key, cell);
                        low[key] = p.y; high[key] = p.y;
                    }
                    if (cell[k] == null) cell[k] = new List<Matrix4x4>(64);
                    cell[k].Add(Matrix4x4.TRS(p, Quaternion.Euler(0f, t.rotation * Mathf.Rad2Deg, 0f), new Vector3(t.widthScale, t.heightScale, t.widthScale)));
                    if (p.y < low[key]) low[key] = p.y;
                    if (p.y > high[key]) high[key] = p.y;
                }
            }
            _cells = new Cell[lists.Count];
            int n = 0;
            foreach (KeyValuePair<long, List<Matrix4x4>[]> kv in lists)
            {
                int cx = (int)(kv.Key >> 32), cz = (int)(uint)(kv.Key & 0xFFFFFFFF);
                var cell = new Cell { Trees = new Matrix4x4[kinds][] };
                for (int k = 0; k < kinds; k++) if (kv.Value[k] != null) cell.Trees[k] = kv.Value[k].ToArray();
                float y0 = low[kv.Key], y1 = high[kv.Key] + 32f;
                cell.Bounds = new Bounds(new Vector3((cx + 0.5f) * CellSize, 0.5f * (y0 + y1), (cz + 0.5f) * CellSize), new Vector3(CellSize + 12f, y1 - y0, CellSize + 12f));
                _cells[n++] = cell;
            }
        }

        private void LateUpdate()
        {
            if (_cam == null) _cam = Camera.main;
            if (_cam == null || _cells.Length == 0) return;
            GeometryUtility.CalculateFrustumPlanes(_cam, _planes);
            Vector3 eye = _cam.transform.position;
            float half = CellSize * 0.7072f, farSq = (Far + half) * (Far + half);
            int drawn = 0;
            for (int i = 0; i < _cells.Length; i++)
            {
                Cell cell = _cells[i];
                Vector3 c = cell.Bounds.center;
                float dx = c.x - eye.x, dz = c.z - eye.z, dSq = dx * dx + dz * dz;
                if (dSq > farSq) continue;
                // Wholly inside the range of the real trees: they are all there is to see.
                float d = Mathf.Sqrt(dSq);
                if (d + half < Near) continue;
                if (!GeometryUtility.TestPlanesAABB(_planes, cell.Bounds)) continue;
                for (int k = 0; k < cell.Trees.Length; k++)
                {
                    Matrix4x4[] trees = cell.Trees[k];
                    if (trees == null) continue;
                    var rp = new RenderParams(Materials[k])
                    {
                        worldBounds = cell.Bounds, shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off, receiveShadows = true, layer = gameObject.layer,
                    };
                    for (int from = 0; from < trees.Length; from += 1023)
                        Graphics.RenderMeshInstanced(rp, Cards[k], 0, trees, Mathf.Min(1023, trees.Length - from), from);
                    drawn += trees.Length;
                }
            }
            Drawn = drawn;
        }
    }
}
