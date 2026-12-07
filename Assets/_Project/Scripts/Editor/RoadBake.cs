using System.Collections.Generic;
using System.IO;
using Breaker.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// Keeps the demo map's roads in its scene, for the phone's map and the way to a place (<see cref="RoadNetwork"/>):
    /// plans the demo country again from its seed (the same plan the map was built from, so the same roads) and writes
    /// every centre line, and whether it is metalled, into a <see cref="RoadNetwork"/>. Editor remote <c>bake-roads</c>.
    /// The map's buildings and trees are not touched.
    /// </summary>
    public static class RoadBake
    {
        private const string Scene = "Assets/_Project/Scenes/Map_Demo.unity";
        private const int DemoSeed = 44;

        public static string Bake()
        {
            if (EditorApplication.isPlaying) return "failed: stop playing first";
            if (EditorSceneManager.GetActiveScene().path != Scene) EditorSceneManager.OpenScene(Scene, OpenSceneMode.Single);

            WorldPlan.ConfigureDemo();
            WorldPlan plan = WorldPlan.Generate(DemoSeed);
            var xs = new List<float>(); var ys = new List<float>(); var zs = new List<float>(); var starts = new List<int>(); var paved = new List<bool>();
            foreach (WorldPlan.Path p in plan.Paths)
            {
                if (p.X.Length < 2) continue;
                starts.Add(xs.Count);
                paved.Add(p.Paved);
                for (int i = 0; i < p.X.Length; i++) { xs.Add(p.X[i]); zs.Add(p.Z[i]); ys.Add(p.Y[i] - WorldPlan.WaterLevel); }
            }

            // Check the plan is the map's: its depot must be where the scene's depot is.
            var game = Object.FindFirstObjectByType<DeliveryGame>();
            string check = "";
            if (game != null && plan.Sites.Count > 0 && game.SiteCount > 0)
            {
                Vector3 depot = game.SiteAt(0);
                float off = new Vector2(depot.x - plan.Sites[0].X, depot.z - plan.Sites[0].Z).magnitude;
                if (off > 5f)
                {
                    var s = new System.Text.StringBuilder($"failed: the plan's depot is {off:0} m from the map's. plan:");
                    foreach (var site in plan.Sites) s.Append($" {site.Name} {site.X:0},{site.Z:0};");
                    s.Append(" map:");
                    for (int i = 0; i < game.SiteCount; i++) s.Append($" {game.SiteName(i)} {game.SiteAt(i).x:0},{game.SiteAt(i).z:0};");
                    return s.ToString();
                }
                check = $" depot matches ({off:0.0} m)";
            }

            GameObject go = GameObject.Find("RoadNetwork") ?? new GameObject("RoadNetwork");
            RoadNetwork net = go.GetComponent<RoadNetwork>() ?? go.AddComponent<RoadNetwork>();
            net.Load(xs.ToArray(), ys.ToArray(), zs.ToArray(), starts.ToArray(), paved.ToArray());
            EditorUtility.SetDirty(net);
            EditorSceneManager.MarkSceneDirty(go.scene);
            EditorSceneManager.SaveScene(go.scene);

            return $"ok {starts.Count} roads, {xs.Count} samples ({xs.Count * 2f / 1000f:0.0} km){check}";
        }

    }
}
