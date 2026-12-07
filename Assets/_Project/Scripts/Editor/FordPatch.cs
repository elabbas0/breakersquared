using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// Lays the demo's ford (<see cref="WorldPlan.FordTo"/>) into the demo map as it stands, without building the map
    /// again: the demo is dressed by hand after it is built, and building it again would throw that away. The plan is
    /// worked out twice from the map's seed, without the ford and with it; only the ground the two differ on is written
    /// into the terrain (heights, ground paint, grass), and the trees standing on the ford's line are taken out.
    /// Nothing else in the scene is touched. Where the scene's ground there is not the plan's (shaped by hand), it
    /// changes nothing and says so. Then <c>bake-roads</c> gives the phone's map the ford.
    /// Editor remote <c>add-ford</c>; command line <c>-executeMethod Breaker.EditorTools.CiBuild.DemoFord</c>.
    /// Spec: design/quick-specs/demo-ford-2026-12-06.md.
    /// </summary>
    public static class FordPatch
    {
        private const string Scene = "Assets/_Project/Scenes/Map_Demo.unity";
        private const int Seed = 44;
        /// <summary>Metres the scene's ground may stand off the plan where the ford goes before it counts as shaped by hand.</summary>
        private const float HandTolerance = 0.15f;

        public static string Apply()
        {
            if (EditorApplication.isPlaying) return "failed: stop playing first";
            if (EditorSceneManager.GetActiveScene().path != Scene) EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);

            WorldPlan.ConfigureDemo();
            string fordTo = WorldPlan.FordTo;
            WorldPlan before;
            WorldPlan.FordTo = "";
            try { before = WorldPlan.Generate(Seed); }
            finally { WorldPlan.FordTo = fordTo; }
            WorldPlan after = WorldPlan.Generate(Seed);
            WorldPlan.Path ford = after.Paths.Find(p => p.Ford);
            if (ford == null) return "failed: the plan has no ford (WorldPlan.FordTo)";

            int grid = WorldPlan.Grid, n = grid * grid;
            // The nodes the ford changes; and, for the paint, two round each (the ground's paint reads the slope round it).
            var changed = new bool[n];
            var painted = new bool[n];
            int count = 0;
            for (int i = 0; i < n; i++)
            {
                if (Mathf.Abs(before.H[i] - after.H[i]) <= 1e-4f && before.Dirt[i] == after.Dirt[i] && before.Paved[i] == after.Paved[i]
                    && before.Pad[i] == after.Pad[i] && before.Wet[i] == after.Wet[i] && before.Forest[i] == after.Forest[i]) continue;
                changed[i] = true;
                count++;
                int cx = i % grid, cz = i / grid;
                for (int dz = -2; dz <= 2; dz++)
                    for (int dx = -2; dx <= 2; dx++)
                        if (cx + dx >= 0 && cz + dz >= 0 && cx + dx < grid && cz + dz < grid) painted[(cz + dz) * grid + cx + dx] = true;
            }
            if (count == 0) return "failed: the plans with and without the ford are the same";

            var removedTrees = new HashSet<(float, float)>();
            {
                var kept = new HashSet<(float, float)>();
                foreach (WorldPlan.Tree t in after.Trees) kept.Add((t.X, t.Z));
                foreach (WorldPlan.Tree t in before.Trees) if (!kept.Contains((t.X, t.Z))) removedTrees.Add((t.X, t.Z));
            }

            Terrain[] terrains = Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None);
            if (terrains.Length == 0) return "failed: no terrain in the scene";

            // First look, change nothing: is the ground where the ford goes still the plan's?
            int offBefore = 0, onAfter = 0, looked = 0;
            foreach (Terrain terrain in terrains)
                ForEachNode(terrain, changed, (TerrainData data, int lx, int lz, int gi, float[,] h, int ox, int oz) =>
                {
                    float scene = h[lz - oz, lx - ox] * WorldPlan.MaxHeight;
                    looked++;
                    if (Mathf.Abs(scene - before.H[gi]) > HandTolerance) offBefore++;
                    if (Mathf.Abs(scene - after.H[gi]) <= HandTolerance) onAfter++;
                    return false;
                });
            if (looked == 0) return "failed: the ford's ground is on no terrain tile";
            if (offBefore > 0)
            {
                if (onAfter == looked) return $"ok: the ford is already there ({looked} nodes)";
                return $"failed: the scene's ground where the ford goes is not the map's plan at {offBefore} of {looked} nodes (shaped by hand?): nothing changed";
            }

            // The ground.
            int heights = 0, paints = 0, treesOut = 0;
            var weights = new float[WorldPlan.Layers];
            foreach (Terrain terrain in terrains)
            {
                TerrainData data = terrain.terrainData;
                heights += ForEachNode(terrain, changed, (TerrainData d, int lx, int lz, int gi, float[,] h, int ox, int oz) =>
                {
                    h[lz - oz, lx - ox] = after.H[gi] / WorldPlan.MaxHeight;
                    return true;
                });
                paints += Paint(terrain, painted, after, weights);

                // Trees standing on the ford's line: those the plan no longer grows, and anything on the new track.
                Vector3 at = terrain.transform.position, size = data.size;
                var trees = new List<TreeInstance>(data.treeInstances);
                int was = trees.Count;
                trees.RemoveAll(t =>
                {
                    float x = at.x + t.position.x * size.x, z = at.z + t.position.z * size.z;
                    foreach ((float tx, float tz) in removedTrees)
                        if (Mathf.Abs(tx - x) < 0.05f && Mathf.Abs(tz - z) < 0.05f) return true;
                    int gx = Mathf.Clamp(Mathf.RoundToInt((x + WorldPlan.Half) / WorldPlan.Step), 0, grid - 1);
                    int gz = Mathf.Clamp(Mathf.RoundToInt((z + WorldPlan.Half) / WorldPlan.Step), 0, grid - 1);
                    int gi = gz * grid + gx;
                    return changed[gi] && after.Dirt[gi] > 0 && before.Dirt[gi] == 0;
                });
                if (trees.Count != was) { data.SetTreeInstances(trees.ToArray(), true); treesOut += was - trees.Count; }
                EditorUtility.SetDirty(data);
            }
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());

            float length = 0f;
            for (int i = 1; i < ford.X.Length; i++) length += Mathf.Sqrt((ford.X[i] - ford.X[i - 1]) * (ford.X[i] - ford.X[i - 1]) + (ford.Z[i] - ford.Z[i - 1]) * (ford.Z[i] - ford.Z[i - 1]));
            return $"ok ford {length:0} m from ({ford.X[0]:0},{ford.Z[0]:0}) to ({ford.X[ford.X.Length - 1]:0},{ford.Z[ford.Z.Length - 1]:0}); " +
                   $"{heights} heights, {paints} painted nodes, {treesOut} trees out (plan dropped {removedTrees.Count})";
        }

        /// <summary>
        /// Calls <paramref name="visit"/> for each node of <paramref name="which"/> on this tile's heightmap, with the
        /// block of heights round them; writes the block back if any visit returned true. Returns how many were written.
        /// </summary>
        private static int ForEachNode(Terrain terrain, bool[] which, System.Func<TerrainData, int, int, int, float[,], int, int, bool> visit)
        {
            TerrainData data = terrain.terrainData;
            int res = data.heightmapResolution - 1, grid = WorldPlan.Grid;
            int ox0 = Mathf.RoundToInt((terrain.transform.position.x + WorldPlan.Half) / WorldPlan.Step);
            int oz0 = Mathf.RoundToInt((terrain.transform.position.z + WorldPlan.Half) / WorldPlan.Step);
            int x0 = int.MaxValue, z0 = int.MaxValue, x1 = -1, z1 = -1;
            for (int lz = 0; lz <= res; lz++)
                for (int lx = 0; lx <= res; lx++)
                {
                    int gx = ox0 + lx, gz = oz0 + lz;
                    if (gx < 0 || gz < 0 || gx >= grid || gz >= grid || !which[gz * grid + gx]) continue;
                    x0 = Mathf.Min(x0, lx); z0 = Mathf.Min(z0, lz); x1 = Mathf.Max(x1, lx); z1 = Mathf.Max(z1, lz);
                }
            if (x1 < 0) return 0;
            float[,] h = data.GetHeights(x0, z0, x1 - x0 + 1, z1 - z0 + 1);
            int wrote = 0;
            for (int lz = z0; lz <= z1; lz++)
                for (int lx = x0; lx <= x1; lx++)
                {
                    int gi = (oz0 + lz) * grid + ox0 + lx;
                    if (which[gi] && visit(data, lx, lz, gi, h, x0, z0)) wrote++;
                }
            if (wrote > 0) data.SetHeights(x0, z0, h);
            return wrote;
        }

        /// <summary>The ground paint and the grass for the nodes of <paramref name="which"/> on this tile, from the plan.</summary>
        private static int Paint(Terrain terrain, bool[] which, WorldPlan plan, float[] w)
        {
            TerrainData data = terrain.terrainData;
            int res = data.alphamapResolution, grid = WorldPlan.Grid;
            int ox0 = Mathf.RoundToInt((terrain.transform.position.x + WorldPlan.Half) / WorldPlan.Step);
            int oz0 = Mathf.RoundToInt((terrain.transform.position.z + WorldPlan.Half) / WorldPlan.Step);
            int x0 = int.MaxValue, z0 = int.MaxValue, x1 = -1, z1 = -1;
            for (int lz = 0; lz < res; lz++)
                for (int lx = 0; lx < res; lx++)
                {
                    int gx = ox0 + lx, gz = oz0 + lz;
                    if (gx >= grid || gz >= grid || !which[gz * grid + gx]) continue;
                    x0 = Mathf.Min(x0, lx); z0 = Mathf.Min(z0, lz); x1 = Mathf.Max(x1, lx); z1 = Mathf.Max(z1, lz);
                }
            if (x1 < 0) return 0;
            int wide = x1 - x0 + 1, high = z1 - z0 + 1;
            float[,,] paint = data.GetAlphamaps(x0, z0, wide, high);
            bool grass = data.detailPrototypes.Length > 0 && data.detailResolution == res;
            int[,] blades = grass ? data.GetDetailLayer(x0, z0, wide, high, 0) : null;
            int layers = Mathf.Min(paint.GetLength(2), WorldPlan.Layers), done = 0;
            for (int lz = z0; lz <= z1; lz++)
                for (int lx = x0; lx <= x1; lx++)
                {
                    int gx = ox0 + lx, gz = oz0 + lz;
                    if (!which[gz * grid + gx]) continue;
                    plan.Ground(gx, gz, w);
                    for (int k = 0; k < layers; k++) paint[lz - z0, lx - x0, k] = w[k];
                    if (grass) blades[lz - z0, lx - x0] = HaulerTestSceneBuilder.GrassAt(w, gx, gz, Seed);
                    done++;
                }
            data.SetAlphamaps(x0, z0, paint);
            if (grass) data.SetDetailLayer(x0, z0, 0, blades);
            return done;
        }
    }
}
