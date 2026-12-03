using System.Collections.Generic;
using System.IO;
using Breaker.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// Keeps the demo map's roads in its scene for <see cref="GuidePath"/>: plans the demo country again from its seed
    /// (the same plan the map was built from, so the same roads) and writes every centre line into a
    /// <see cref="RoadNetwork"/>, then makes the guide line's material in Resources. Editor remote <c>bake-roads</c>.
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
            var xs = new List<float>(); var ys = new List<float>(); var zs = new List<float>(); var starts = new List<int>();
            foreach (WorldPlan.Path p in plan.Paths)
            {
                if (p.X.Length < 2) continue;
                starts.Add(xs.Count);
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
            net.X = xs.ToArray(); net.Y = ys.ToArray(); net.Z = zs.ToArray(); net.Starts = starts.ToArray();
            EditorUtility.SetDirty(net);
            EditorSceneManager.MarkSceneDirty(go.scene);
            EditorSceneManager.SaveScene(go.scene);

            MakeMaterial();
            return $"ok {starts.Count} roads, {xs.Count} samples ({xs.Count * 2f / 1000f:0.0} km){check}";
        }

        /// <summary>The guide line: the lamp glare's additive unlit material, with a texture of soft dashes.</summary>
        private static void MakeMaterial()
        {
            const string dir = "Assets/_Project/Resources", texPath = dir + "/GuidePathDash.png", matPath = dir + "/GuidePath.mat";
            Directory.CreateDirectory(dir);
            const int w = 64, h = 16;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = x / (float)w, v = (y + 0.5f) / h;
                    float across = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(v - 0.5f) * 2f), 1.6f);          // bright down the middle, soft to the edges
                    float dash = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.08f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((0.6f - u) / 0.12f));
                    float k = across * (0.15f + 0.85f * dash);
                    tex.SetPixel(x, y, new Color(k, k, k, k));
                }
            tex.Apply();
            File.WriteAllBytes(texPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(texPath);
            var imp = (TextureImporter)AssetImporter.GetAtPath(texPath);
            imp.wrapModeU = TextureWrapMode.Repeat;
            imp.wrapModeV = TextureWrapMode.Clamp;
            imp.mipmapEnabled = true;
            imp.SaveAndReimport();

            if (AssetDatabase.LoadAssetAtPath<Material>(matPath) == null)
                AssetDatabase.CopyAsset("Assets/_Project/Generated/Hauler/Materials/M_lamp_glare.mat", matPath);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            mat.SetTexture("_UnlitColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texPath));
            mat.SetColor("_UnlitColor", new Color(0.10f, 0.75f, 1.00f) * 0.55f);
            mat.SetFloat("_CullMode", 0f);
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
        }
    }
}
