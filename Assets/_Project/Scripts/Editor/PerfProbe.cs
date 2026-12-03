using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Breaker.EditorTools
{
    /// <summary>
    /// Measuring the frame for the editor remote: <c>game perf</c> gives the last few seconds of frame time (CPU and,
    /// where the driver reports it, GPU), draw calls and triangles; <c>game perf off &lt;what&gt;</c> /
    /// <c>game perf on &lt;what&gt;</c> switches one thing off or back on so its cost shows in the next reading.
    /// &lt;what&gt; is an HDRP frame setting (Volumetrics, SSAO, ShadowMaps, Postprocess …) or one of grass, trees,
    /// lights, res &lt;percent&gt;. Observations only: nothing here decides what to keep.
    /// </summary>
    [InitializeOnLoad]
    public static class PerfProbe
    {
        private static readonly Queue<float> _frames = new Queue<float>();
        private static readonly Queue<double> _gpu = new Queue<double>();
        private static readonly FrameTiming[] _timing = new FrameTiming[1];
        private static double _last;
        private static readonly Dictionary<string, float> _terrainSaved = new Dictionary<string, float>();
        private static readonly List<Light> _lightsOff = new List<Light>();
        private static readonly Queue<string> _errors = new Queue<string>();

        static PerfProbe()
        {
            EditorApplication.update += Sample;
            Application.logMessageReceivedThreaded += (text, stack, type) =>
            {
                if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
                string first = stack != null ? stack.Split('\n')[0] : "";
                lock (_errors) { _errors.Enqueue($"{type}: {text.Split('\n')[0]} @ {first}"); while (_errors.Count > 12) _errors.Dequeue(); }
            };
        }

        private static void Sample()
        {
            if (!EditorApplication.isPlaying || EditorApplication.isPaused) { _frames.Clear(); _gpu.Clear(); return; }
            int frame = Time.frameCount;
            if (frame == (int)_last) return;
            _last = frame;
            _frames.Enqueue(Time.unscaledDeltaTime * 1000f);
            while (_frames.Count > 300) _frames.Dequeue();
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _timing) > 0 && _timing[0].gpuFrameTime > 0.0)
            {
                _gpu.Enqueue(_timing[0].gpuFrameTime);
                while (_gpu.Count > 300) _gpu.Dequeue();
            }
        }

        /// <summary>The remote verb: <c>perf</c>, <c>perf reset</c>, <c>perf off|on &lt;what&gt; [value]</c>.</summary>
        public static string Run(string[] a)
        {
            if (a.Length > 2 && a[2] == "errors") { lock (_errors) return _errors.Count == 0 ? "ok no errors" : "ok " + string.Join(" || ", _errors); }
            if (a.Length > 2 && a[2] == "trees") return Trees();
            if (!EditorApplication.isPlaying) return "failed: not playing";
            if (a.Length > 2 && a[2] == "reset") { _frames.Clear(); _gpu.Clear(); return "ok"; }
            if (a.Length > 3 && (a[2] == "off" || a[2] == "on"))
            {
                string r = Switch(a[3], a[2] == "on", a.Length > 4 ? a[4] : "");
                _frames.Clear(); _gpu.Clear();
                return r;
            }
            return Read();
        }

        /// <summary>Each terrain tree prototype: how many stand, its triangles per level of detail, and its materials' shader.</summary>
        private static string Trees()
        {
            var sb = new StringBuilder("ok");
            Terrain t = Terrain.activeTerrain;
            if (t == null) foreach (Terrain x in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None)) { t = x; break; }
            if (t == null) return "failed: no terrain (open the map)";
            TerrainData d = t.terrainData;
            var count = new int[d.treePrototypes.Length];
                foreach (TreeInstance ti in d.treeInstances) if (ti.prototypeIndex < count.Length) count[ti.prototypeIndex]++;
            sb.Append($" terrains {Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None).Length} pixelError {t.heightmapPixelError} basemap {t.basemapDistance}");
            for (int i = 0; i < d.treePrototypes.Length; i++)
            {
                GameObject p = d.treePrototypes[i].prefab;
                sb.Append($" | {i} {(p != null ? p.name : "none")} x{count[i]}");
                if (p == null) continue;
                LODGroup g = p.GetComponent<LODGroup>();
                if (g != null)
                {
                    LOD[] lods = g.GetLODs();
                    sb.Append(" lods");
                    foreach (LOD l in lods)
                    {
                        int tris = 0;
                        foreach (Renderer r in l.renderers)
                            if (r != null && r.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null) tris += Tris(mf.sharedMesh);
                        sb.Append($" {tris}@{l.screenRelativeTransitionHeight:0.00}");
                    }
                }
                else
                {
                    int tris = 0;
                    foreach (MeshFilter mf in p.GetComponentsInChildren<MeshFilter>()) if (mf.sharedMesh != null) tris += Tris(mf.sharedMesh);
                    sb.Append($" nolod {tris}");
                }
                Renderer any = p.GetComponentInChildren<Renderer>();
                if (any != null && any.sharedMaterial != null) sb.Append($" {any.sharedMaterial.shader.name} shadow {any.shadowCastingMode}");
            }
            return sb.ToString();
        }

        private static int Tris(Mesh m)
        {
            int n = 0;
            for (int s = 0; s < m.subMeshCount; s++) n += (int)m.GetIndexCount(s) / 3;
            return n;
        }

        private static string Read()
        {
            if (_frames.Count < 10) return "failed: not enough frames yet";
            var list = new List<float>(_frames);
            list.Sort();
            float sum = 0f;
            foreach (float f in list) sum += f;
            float avg = sum / list.Count, p95 = list[(int)(list.Count * 0.95f)];
            double gpu = 0.0;
            foreach (double g in _gpu) gpu += g;
            var sb = new StringBuilder($"ok {list.Count} frames  avg {avg:0.0} ms ({1000f / avg:0.0} fps)  p95 {p95:0.0} ms");
            sb.Append(_gpu.Count > 0 ? $"  gpu {gpu / _gpu.Count:0.0} ms" : "  gpu n/a");
            sb.Append($"  batches {UnityStats.batches}  setpass {UnityStats.setPassCalls}  tris {UnityStats.triangles / 1000}k  shadowcasters {UnityStats.shadowCasters}");
            Camera cam = Camera.main;
            if (cam != null)
            {
                HDCamera hdc = HDCamera.GetOrCreate(cam);
                sb.Append($"  view {cam.pixelWidth}x{cam.pixelHeight} renders {hdc.actualWidth}x{hdc.actualHeight} dyn {cam.allowDynamicResolution} aa {cam.GetComponent<HDAdditionalCameraData>()?.antialiasing}");
            }
            int lights = 0, shadowed = 0;
            foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (!l.isActiveAndEnabled || l.intensity <= 0f) continue;
                lights++;
                if (l.shadows != LightShadows.None) shadowed++;
            }
            sb.Append($"  lights {lights} (shadowed {shadowed})");
            return sb.ToString();
        }

        private static string Switch(string what, bool on, string value)
        {
            switch (what.ToLowerInvariant())
            {
                case "grass":
                    foreach (Terrain t in Terrain.activeTerrains)
                    {
                        if (!on) { if (!_terrainSaved.ContainsKey(t.name + ".d")) _terrainSaved[t.name + ".d"] = t.detailObjectDensity; t.detailObjectDensity = 0f; }
                        else if (_terrainSaved.TryGetValue(t.name + ".d", out float d)) t.detailObjectDensity = d;
                    }
                    return "ok grass " + (on ? "on" : "off");
                case "trees":
                    foreach (Terrain t in Terrain.activeTerrains)
                    {
                        if (!on) { if (!_terrainSaved.ContainsKey(t.name + ".t")) _terrainSaved[t.name + ".t"] = t.treeDistance; t.treeDistance = 0f; }
                        else if (_terrainSaved.TryGetValue(t.name + ".t", out float d)) t.treeDistance = d;
                    }
                    return "ok trees " + (on ? "on" : "off");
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
                case "quality":
                    {
                        int level = int.TryParse(value, out int q) ? q : 0;
                        Breaker.Vehicle.GameSettings.Quality = Mathf.Clamp(level, 0, QualitySettings.names.Length - 1);
                        Breaker.Vehicle.GameSettings.Apply();
                        return $"ok quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}";
                    }
                case "res":
                    {
                        float pct = on ? 100f : (float.TryParse(value, out float p) ? p : 70f);
                        foreach (Camera c in Camera.allCameras) c.allowDynamicResolution = pct < 100f;
                        DynamicResolutionHandler.SetDynamicResScaler(() => pct, DynamicResScalePolicyType.ReturnsPercentage);
                        return $"ok res {pct:0}% (needs dynamic resolution on in the HDRP asset)";
                    }
            }
            if (!System.Enum.TryParse(what, true, out FrameSettingsField field)) return "failed: grass|trees|lights|res <pct>|<FrameSettingsField>";
            int n = 0;
            foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!c.enabled) continue;
                var hd = c.GetComponent<HDAdditionalCameraData>() ?? c.gameObject.AddComponent<HDAdditionalCameraData>();
                hd.customRenderingSettings = true;
                hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)field] = true;
                hd.renderingPathCustomFrameSettings.SetEnabled(field, on);
                n++;
            }
            return $"ok {field} {(on ? "on" : "off")} on {n} cameras";
        }
    }
}
