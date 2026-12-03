using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Switches one cost off (or back on) for measuring: an HDRP frame setting by name (Volumetrics, SSAO, ShadowMaps …),
    /// or grass, trees, lights. Used by the editor remote's <c>game perf</c> and by <see cref="PerfBench"/>.
    /// </summary>
    public static class PerfSwitches
    {
        private static readonly Dictionary<Terrain, float> _grass = new Dictionary<Terrain, float>(), _trees = new Dictionary<Terrain, float>();
        private static readonly List<Light> _lightsOff = new List<Light>();

        public static string Set(string what, bool on)
        {
            switch (what.ToLowerInvariant())
            {
                case "grass":
                    foreach (Terrain t in Terrain.activeTerrains)
                    {
                        if (!on) { if (!_grass.ContainsKey(t)) _grass[t] = t.detailObjectDensity; t.detailObjectDensity = 0f; }
                        else if (_grass.TryGetValue(t, out float d)) t.detailObjectDensity = d;
                    }
                    return "ok grass " + (on ? "on" : "off");
                case "trees":
                    foreach (Terrain t in Terrain.activeTerrains)
                    {
                        if (!on) { if (!_trees.ContainsKey(t)) _trees[t] = t.treeDistance; t.treeDistance = 0f; }
                        else if (_trees.TryGetValue(t, out float d)) t.treeDistance = d;
                    }
                    return "ok trees " + (on ? "on" : "off");
                case "firs":
                case "props":
                    // Off only (for measuring): the terrains' real trees (the first six prototypes) or what is planted among them (the rest).
                    if (on) return "failed: firs|props can only be switched off";
                    if (Application.isEditor) return "failed: firs|props only in a build (in the editor it would change the terrain asset)";
                    {
                        int removed = 0;
                        foreach (Terrain t in Terrain.activeTerrains)
                        {
                            var keep = new List<TreeInstance>();
                            foreach (TreeInstance ti in t.terrainData.treeInstances)
                                if ((ti.prototypeIndex < 6) == (what == "props")) keep.Add(ti);
                                else removed++;
                            t.terrainData.SetTreeInstances(keep.ToArray(), false);
                        }
                        return $"ok {removed} {what} removed";
                    }
                case "lights":
                    if (!on)
                    {
                        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                            if (l.type != LightType.Directional && l.enabled) { l.enabled = false; _lightsOff.Add(l); }
                        return $"ok {_lightsOff.Count} lights off";
                    }
                    foreach (Light l in _lightsOff) if (l != null) l.enabled = true;
                    _lightsOff.Clear();
                    return "ok lights on";
            }
            if (!System.Enum.TryParse(what, true, out FrameSettingsField field)) return "failed: grass|trees|lights|<FrameSettingsField>";
            int n = 0;
            foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!c.enabled) continue;
                var hd = c.GetComponent<HDAdditionalCameraData>();
                if (hd == null) hd = c.gameObject.AddComponent<HDAdditionalCameraData>();
                hd.customRenderingSettings = true;
                hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)field] = true;
                hd.renderingPathCustomFrameSettings.SetEnabled(field, on);
                n++;
            }
            return $"ok {field} {(on ? "on" : "off")} on {n} cameras";
        }
    }

    /// <summary>
    /// A repeatable measurement of the built game: started with <c>-perfbench</c>, it opens the demo map, puts a camera
    /// at a few fixed places (the yard, the forest track, the sawmill, a long view), and writes the frame time at each
    /// to the log as <c>PERF</c> lines, then quits. <c>-perfoff a,b</c> switches those costs off first (see
    /// <see cref="PerfSwitches"/>), <c>-perfquality n</c> picks a quality level, <c>-perfres pct</c> a render scale.
    /// It measures only; nothing in it changes the game for players.
    /// </summary>
    public sealed class PerfBench : MonoBehaviour
    {
        private const string Scene = "Map_Demo";
        private static readonly (string name, Vector3 at, float yaw, float pitch)[] Spots =
        {
            ("yard", new Vector3(-239f, 0f, -226f), 0f, 4f),
            ("track", new Vector3(-120f, 0f, -300f), 100f, 2f),
            ("sawmill", new Vector3(-1017f, 0f, -812f), 45f, 4f),
            ("long", new Vector3(300f, 0f, 300f), 30f, 8f),
        };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            if (!Has("-perfbench")) return;
            var go = new GameObject("PerfBench");
            DontDestroyOnLoad(go);
            go.AddComponent<PerfBench>();
        }

        private static bool Has(string flag)
        {
            foreach (string a in System.Environment.GetCommandLineArgs()) if (a == flag) return true;
            return false;
        }

        private static string Arg(string flag)
        {
            string[] a = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < a.Length - 1; i++) if (a[i] == flag) return a[i + 1];
            return null;
        }

        private IEnumerator Start()
        {
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            yield return SceneManager.LoadSceneAsync(Scene);
            for (int i = 0; i < 300; i++) yield return null;               // the map settles: streaming, the hut start, the first frames
            if (int.TryParse(Arg("-perfquality"), out int q)) { GameSettings.Quality = Mathf.Clamp(q, 0, QualitySettings.names.Length - 1); GameSettings.VSync = false; GameSettings.Apply(); }
            QualitySettings.vSyncCount = 0;

            // Our own camera, a copy of the game's, so nothing the player rig does moves it.
            Camera game = Camera.main;
            var go = new GameObject("PerfCamera");
            Camera cam = go.AddComponent<Camera>();
            var hd = go.AddComponent<HDAdditionalCameraData>();
            if (game != null)
            {
                cam.CopyFrom(game);
                var gameHd = game.GetComponent<HDAdditionalCameraData>();
                if (gameHd != null) gameHd.CopyTo(hd);
                foreach (Camera c in FindObjectsByType<Camera>(FindObjectsSortMode.None)) if (c != cam) c.enabled = false;
                game.tag = "Untagged";
            }
            cam.fieldOfView = 70f;
            go.tag = "MainCamera";
            RenderBudget.Dress(cam);
            if (float.TryParse(Arg("-perfres"), out float pct) && pct > 0f && pct <= 100f)
            {
                cam.allowDynamicResolution = true;
                DynamicResolutionHandler.SetDynamicResScaler(() => pct, DynamicResScalePolicyType.ReturnsPercentage);
            }
            string off = Arg("-perfoff");
            if (!string.IsNullOrEmpty(off))
                foreach (string what in off.Split(',')) Debug.Log("PERF switch " + PerfSwitches.Set(what.Trim(), false));

            var all = new StringBuilder();
            float worst = 0f, total = 0f;
            foreach (var spot in Spots)
            {
                Vector3 p = spot.at;
                p.y = Physics.Raycast(new Vector3(p.x, 2000f, p.z), Vector3.down, out RaycastHit hit, 4000f, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y + 1.8f : 40f;
                go.transform.SetPositionAndRotation(p, Quaternion.Euler(spot.pitch, spot.yaw, 0f));
                for (int i = 0; i < 90; i++) yield return null;            // warm up: shadows, streaming, exposure
                var frames = new List<float>();
                double gpu = 0.0;
                int gpuN = 0;
                var timing = new FrameTiming[1];
                float until = Time.realtimeSinceStartup + 6f;
                while (Time.realtimeSinceStartup < until)
                {
                    yield return null;
                    frames.Add(Time.unscaledDeltaTime * 1000f);
                    FrameTimingManager.CaptureFrameTimings();
                    if (FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].gpuFrameTime > 0.0) { gpu += timing[0].gpuFrameTime; gpuN++; }
                }
                frames.Sort();
                float avg = 0f;
                foreach (float f in frames) avg += f;
                avg /= frames.Count;
                float p95 = frames[(int)(frames.Count * 0.95f)];
                total += avg;
                worst = Mathf.Max(worst, avg);
                string line = $"PERF {spot.name,-8} avg {avg:0.0} ms ({1000f / avg:0.0} fps)  p95 {p95:0.0} ms  gpu {(gpuN > 0 ? (gpu / gpuN).ToString("0.0") : "n/a")} ms  {cam.pixelWidth}x{cam.pixelHeight} renders {HDCamera.GetOrCreate(cam).actualWidth}x{HDCamera.GetOrCreate(cam).actualHeight} dyn {cam.allowDynamicResolution} aa {cam.GetComponent<HDAdditionalCameraData>()?.antialiasing}";
                Debug.Log(line);
                all.AppendLine(line);
            }
            string summary = $"PERF summary  mean {total / Spots.Length:0.0} ms ({1000f * Spots.Length / total:0.0} fps)  worst {worst:0.0} ms  quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}  off [{off}]  budget {RenderBudget.Current.Name}";
            Debug.Log(summary);
            all.AppendLine(summary);
            System.IO.File.AppendAllText(System.IO.Path.Combine(Application.persistentDataPath, "perfbench.txt"), all.ToString() + "\n");
            Application.Quit();
        }
    }
}
