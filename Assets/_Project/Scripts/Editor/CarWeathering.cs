using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// Weathers the vehicles (design/quick-specs/vehicle-weathering-2026-12-03.md). Out of Blender they wear flat
    /// factory colours; here every surface class gets a baked, tileable texture set (a height map, the normal map worked
    /// out from it, an HDRP mask map and a colour map with the material's own colour in it): worn and chipped paint
    /// with primer, bare steel and rust blooms and streaks, rusty chassis steel, grained and dusty dashboards, dusty
    /// rubber. Each vehicle material gets a weathered copy that wears them by triplanar mapping in object space (the
    /// models have no UVs to rely on), so the wear moves with the vehicle. Glass, lamps, instruments, switches and
    /// the driver are left alone.
    /// <para>The amounts are in <c>Configs/vehicle_weathering.json</c>. The same seed bakes the same textures.</para>
    /// </summary>
    internal static class CarWeathering
    {
        internal static readonly string[] Prefabs =
        {
            "Assets/_Project/Prefabs/Vehicles/Hauler.prefab",
            "Assets/_Project/Prefabs/Vehicles/Grog.prefab",
            "Assets/_Project/Prefabs/Vehicles/Banz.prefab",
        };

        private const string Root = "Assets/_Project/Generated/Weathering";
        private const string ConfigPath = "Assets/_Project/Configs/vehicle_weathering.json";

        /// <summary>How worn things are. Kept in <see cref="ConfigPath"/>; written out with these defaults when missing.</summary>
        [Serializable]
        internal sealed class Settings
        {
            public int seed = 1977;
            public int size = 1024;
            /// <summary>One texture repeat per this many metres of the vehicle.</summary>
            public float tileMetres = 2.4f;
            public float normalStrength = 1f;
            public float paintFade = 0.25f, paintChips = 0.25f, paintRust = 0.20f, paintStreaks = 0.35f, paintGrime = 0.40f;
            public float frameChips = 0.7f, frameRust = 0.55f, frameGrime = 0.7f;
            public float steelRust = 0.6f;
            public float dashWear = 0.45f;
        }

        private enum Surface { Skip, Paint, PaintInside, Frame, Steel, Dash, Fabric, Rubber }

        /// <summary>Which surface a material is, by the name Blender gave it.</summary>
        private static Surface Classify(string name)
        {
            switch (name)
            {
                case "paint_cab": case "paint_body": case "paint_bed": case "paint_white": case "paint_rim": case "M_JackRed":
                    return Surface.Paint;
                case "interior_paint": case "paint_cab_inside": case "paint_body_inside":
                    return Surface.PaintInside;
                case "paint_frame": case "M_JackBlack":
                    return Surface.Frame;
                case "steel": case "dark_metal": case "engine_cast": case "int_metal": case "M_JackSteel":
                    return Surface.Steel;
                case "int_dash_crinkle": case "int_dash_insert": case "int_dash_plastic": case "int_dash": case "int_dash_grey":
                case "int_black": case "int_trim_grey": case "int_vinyl_black": case "seat_vinyl": case "int_engine_cover":
                case "plastic_dark": case "int_headliner":
                    return Surface.Dash;
                case "int_seat_cloth": case "int_blanket":
                    return Surface.Fabric;
                case "rubber": case "rubber_flap": case "int_floor_rubber":
                    return Surface.Rubber;
                default:
                    return Surface.Skip;          // glass, lamps, dials, needles, switches, tell-tales, mirrors, chrome, wood
            }
        }

        // ------------------------------------------------------------------ entry points

        [MenuItem("Breaker/Vehicles/Weather Vehicles", priority = 30)]
        private static void FromMenu()
        {
            string r = Run();
            EditorUtility.DisplayDialog("breaker² — weathering", r, "OK");
        }

        /// <summary>Bakes the textures and weathers the three vehicle prefabs. Returns a line for the remote.</summary>
        public static string Run()
        {
            Settings s = LoadSettings();
            var bake = new Bake(s);
            int total = 0;
            var report = new StringBuilder();
            foreach (string path in Prefabs)
            {
                if (!File.Exists(path)) { report.Append($" {Path.GetFileNameWithoutExtension(path)}: missing;"); continue; }
                GameObject root = PrefabUtility.LoadPrefabContents(path);
                try
                {
                    int n = Apply(root, Path.GetFileNameWithoutExtension(path), bake);
                    total += n;
                    report.Append($" {root.name}: {n} materials;");
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            AssetDatabase.SaveAssets();
            return total > 0 ? "ok" + report : "failed: nothing weathered —" + report;
        }

        /// <summary>Weathers one vehicle model that is being built (<see cref="HaulerTestSceneBuilder"/>).</summary>
        public static void ApplyTo(GameObject model, string vehicle)
        {
            int n = Apply(model, vehicle, new Bake(LoadSettings()));
            Debug.Log($"[breaker²] Weathered {n} materials on {vehicle}.");
        }

        private static Settings LoadSettings()
        {
            if (File.Exists(ConfigPath))
            {
                var s = JsonUtility.FromJson<Settings>(File.ReadAllText(ConfigPath));
                if (s != null) { s.size = Mathf.Clamp(Mathf.ClosestPowerOfTwo(s.size), 256, 2048); return s; }
            }
            var d = new Settings();
            File.WriteAllText(ConfigPath, JsonUtility.ToJson(d, true));
            AssetDatabase.ImportAsset(ConfigPath);
            return d;
        }

        /// <summary>Gives every weatherable material slot under <paramref name="root"/> its weathered copy.</summary>
        private static int Apply(GameObject root, string vehicle, Bake bake)
        {
            string matDir = $"{Root}/Materials/{vehicle}";
            Directory.CreateDirectory(matDir);
            var made = new Dictionary<string, Material>();
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                Material[] mats = r.sharedMaterials;
                // The FBX's own renderer, for the materials before any weathering (so running this again starts clean).
                Renderer source = PrefabUtility.GetCorrespondingObjectFromOriginalSource(r);
                Material[] originals = source != null && source != r && source.sharedMaterials.Length == mats.Length ? source.sharedMaterials : null;
                bool changed = false;
                Vector3 ls = r.transform.lossyScale;
                float scale = Mathf.Max(1e-4f, (Mathf.Abs(ls.x) + Mathf.Abs(ls.y) + Mathf.Abs(ls.z)) / 3f);
                int key = Mathf.RoundToInt(Mathf.Log(scale, 2f) * 4f);
                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = mats[i];
                    if (m == null) continue;
                    if (AssetDatabase.GetAssetPath(m).StartsWith(Root, StringComparison.Ordinal))
                    {
                        m = originals != null && originals[i] != null ? originals[i] : Original(m);
                        if (m == null) continue;
                    }
                    Surface surface = Classify(Clean(m.name));
                    if (surface == Surface.Skip) continue;
                    string name = Clean(m.name) + (key != 0 ? $"_s{key}" : "");
                    if (!made.TryGetValue(name, out Material w))
                    {
                        w = Weathered(m, surface, $"{matDir}/W_{name}.mat", Mathf.Pow(2f, key / 4f), bake);
                        made[name] = w;
                    }
                    if (w != null && mats[i] != w) { mats[i] = w; changed = true; }
                }
                if (changed) r.sharedMaterials = mats;
            }
            return made.Count;
        }

        private const string OriginalTag = "BreakerUnweathered";

        /// <summary>The material a weathered copy was made from (kept in a tag on it), or null.</summary>
        private static Material Original(Material weathered)
        {
            string tag = weathered.GetTag(OriginalTag, false, "");
            int bar = tag.LastIndexOf('|');
            if (bar <= 0)
            {
                // Made before the tag was kept: find a material of the same name outside the weathered ones.
                string bare = weathered.name.StartsWith("W_", StringComparison.Ordinal) ? weathered.name.Substring(2) : weathered.name;
                int s = bare.LastIndexOf("_s", StringComparison.Ordinal);
                if (s > 0 && int.TryParse(bare.Substring(s + 2), out _)) bare = bare.Substring(0, s);
                foreach (string guid in AssetDatabase.FindAssets(bare + " t:Material"))
                {
                    string p = AssetDatabase.GUIDToAssetPath(guid);
                    if (p.StartsWith(Root, StringComparison.Ordinal)) continue;
                    var found = AssetDatabase.LoadAssetAtPath<Material>(p);
                    if (found != null && found.name == bare) return found;
                }
                return null;
            }
            string path = tag.Substring(0, bar), name = tag.Substring(bar + 1);
            foreach (UnityEngine.Object o in AssetDatabase.LoadAllAssetsAtPath(path))
                if (o is Material mat && mat.name == name) return mat;
            return null;
        }

        private static string Clean(string name)
        {
            int p = name.IndexOf(" (", StringComparison.Ordinal);
            return p > 0 ? name.Substring(0, p) : name;
        }

        private static Material Weathered(Material original, Surface surface, string path, float objectScale, Bake bake)
        {
            if (original.shader == null || original.shader.name != "HDRP/Lit") return null;
            Color tint = original.HasProperty("_BaseColor") ? original.GetColor("_BaseColor") : Color.grey;
            tint.a = 1f;
            Bake.Set set = bake.Get(surface, tint);
            Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(original); AssetDatabase.CreateAsset(m, path); }
            else { m.shader = original.shader; m.CopyPropertiesFromMaterial(original); }
            m.name = Path.GetFileNameWithoutExtension(path);
            m.SetOverrideTag(OriginalTag, AssetDatabase.GetAssetPath(original) + "|" + original.name);   // to start from it again next time
            m.SetColor("_BaseColor", Color.white);              // the colour is in the map
            m.SetTexture("_BaseColorMap", set.Colour);
            m.SetTexture("_MaskMap", set.Mask);
            m.SetTexture("_NormalMap", set.Normal);
            m.SetFloat("_NormalScale", 1f);
            m.SetFloat("_MetallicRemapMin", 0f); m.SetFloat("_MetallicRemapMax", 1f);
            m.SetFloat("_SmoothnessRemapMin", 0f); m.SetFloat("_SmoothnessRemapMax", 1f);
            m.SetFloat("_AORemapMin", 0f); m.SetFloat("_AORemapMax", 1f);
            m.SetFloat("_UVBase", 5f);                          // triplanar
            m.SetFloat("_ObjectSpaceUVMapping", 1f);            // ... in the vehicle's own space, so it moves with it
            m.SetColor("_UVMappingMask", new Color(0f, 0f, 0f, 0f));
            // Object space is in the renderer's own units: scale back to metres, one repeat per tileMetres.
            m.SetFloat("_TexWorldScale", objectScale / Mathf.Max(0.1f, bake.Settings.tileMetres));
            m.SetTextureScale("_BaseColorMap", Vector2.one);
            m.SetTextureOffset("_BaseColorMap", Vector2.zero);
            HaulerGlassMaterials.ValidateHdrp(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------------ the bake

        /// <summary>Makes, saves and remembers the texture sets for one run.</summary>
        private sealed class Bake
        {
            public readonly Settings Settings;
            private readonly int _n;
            private readonly Dictionary<Surface, Layers> _layers = new Dictionary<Surface, Layers>();
            private readonly Dictionary<string, Set> _sets = new Dictionary<string, Set>();

            public sealed class Set { public Texture2D Colour, Mask, Normal; }

            public Bake(Settings s) { Settings = s; _n = s.size; }

            /// <summary>What one surface class is made of, per pixel: fields from 0 to 1, and the height.</summary>
            private sealed class Layers
            {
                public float[] Height, Chip, Bare, Rust, Streak, Grime, Shade, Wear, Dust, Crack, RustTone;
                public Texture2D Mask, Normal;
            }

            public Set Get(Surface surface, Color tint)
            {
                string tintKey = ColorUtility.ToHtmlStringRGB(tint);
                string key = surface + "_" + tintKey;
                if (_sets.TryGetValue(key, out Set set)) return set;
                Layers l = LayersFor(surface);
                set = new Set { Mask = l.Mask, Normal = l.Normal, Colour = SaveColour(surface, tint, l, $"{surface}_{tintKey}_color") };
                _sets[key] = set;
                return set;
            }

            private Layers LayersFor(Surface surface)
            {
                if (_layers.TryGetValue(surface, out Layers l)) return l;
                l = Make(surface);
                string name = surface.ToString();
                l.Mask = SaveMask(surface, l, name + "_mask");
                l.Normal = SaveNormal(l.Height, name + "_normal");
                SaveGrey(l.Height, name + "_height");
                _layers[surface] = l;
                return l;
            }

            // ---- the fields

            private Layers Make(Surface surface)
            {
                Settings s = Settings;
                int n = _n, seed = s.seed + (int)surface * 7919;
                var l = new Layers();
                float[] A(Func<float, float, float> f) => Field(n, f);
                float[] Z(float[] f) => ZScore(f);

                switch (surface)
                {
                    case Surface.Paint:
                    case Surface.PaintInside:
                    case Surface.Frame:
                    {
                        bool inside = surface == Surface.PaintInside, frame = surface == Surface.Frame;
                        float chips = frame ? s.frameChips : s.paintChips * (inside ? 0.2f : 1f);
                        float rust = frame ? s.frameRust : s.paintRust * (inside ? 0.15f : 1f);
                        float streaks = inside ? 0f : s.paintStreaks * (frame ? 0.6f : 1f);
                        float grime = frame ? s.frameGrime : s.paintGrime * (inside ? 0.6f : 1f);
                        float[] warp = A((u, v) => Fbm(u, v, 6, 6, 3, seed + 1));
                        float[] big = Z(A((u, v) => Fbm(u, v, 3, 3, 4, seed + 4)));
                        float[] zone = Z(A((u, v) => Fbm(u, v, 2, 2, 3, seed + 9)));
                        // wear gathers in zones (as it does at edges and low down on a real truck), with clean paint between
                        float[] c = Z(A((u, v) => Fbm(u + 0.06f * warp[Index(u, v, n)], v, 18, 18, 5, seed + 2)));
                        for (int i = 0; i < c.Length; i++) c[i] = 0.55f * c[i] + 0.85f * zone[i];
                        c = Z(c);
                        float[] rn = Z(A((u, v) => Fbm(u, v, 5, 5, 5, seed + 3)));
                        float[] peel = Z(A((u, v) => Fbm(u, v, 160, 160, 2, seed + 5)));
                        float[] pits = Z(A((u, v) => Fbm(u, v, 48, 48, 3, seed + 6)));
                        float[] streak = Z(A((u, v) => Fbm(u, v, 40, 2, 4, seed + 7)));
                        float[] tone = A((u, v) => Fbm(u, v, 20, 20, 3, seed + 8));
                        float chipCov = 0.03f + 0.12f * chips, rustCov = 0.01f + 0.16f * rust;
                        float tChip = Quantile(c, 1f - chipCov), tBare = Quantile(c, 1f - chipCov * 0.45f);
                        var score = new float[c.Length];
                        for (int i = 0; i < c.Length; i++) score[i] = 0.65f * c[i] + 0.35f * rn[i] * 1.4f;
                        float tRust = Quantile(score, 1f - (chipCov * 0.5f + rustCov));
                        l.Chip = Step(c, tChip, 0.08f); l.Bare = Step(c, tBare, 0.08f); l.Rust = Step(score, tRust, 0.18f);
                        l.Streak = new float[c.Length]; l.Grime = new float[c.Length]; l.Shade = new float[c.Length]; l.Height = new float[c.Length]; l.RustTone = tone;
                        for (int i = 0; i < c.Length; i++)
                        {
                            l.Streak[i] = streaks * Sat((streak[i] - 0.9f) / 0.9f);
                            l.Grime[i] = grime * Sat(0.45f + 0.35f * big[i]);
                            l.Shade[i] = big[i];
                            l.Height[i] = 0.5f + 0.004f * peel[i] + 0.006f * big[i] - 0.045f * l.Chip[i] - 0.03f * l.Bare[i]
                                          + l.Rust[i] * (0.03f + 0.022f * Mathf.Clamp(pits[i], -2f, 2f));
                        }
                        break;
                    }
                    case Surface.Steel:
                    {
                        float[] a = Z(A((u, v) => Fbm(u, v, 5, 5, 5, seed + 1)));
                        float[] b = Z(A((u, v) => Fbm(u, v, 18, 18, 4, seed + 2)));
                        float[] fine = Z(A((u, v) => Fbm(u, v, 110, 110, 2, seed + 3)));
                        float[] pits = Z(A((u, v) => Fbm(u, v, 48, 48, 3, seed + 4)));
                        float[] tone = A((u, v) => Fbm(u, v, 20, 20, 3, seed + 5));
                        var score = new float[a.Length];
                        for (int i = 0; i < a.Length; i++) score[i] = 0.6f * a[i] + 0.4f * b[i];
                        float tRust = Quantile(score, 1f - (0.06f + 0.5f * s.steelRust));
                        l.Rust = Step(score, tRust, 0.25f); l.RustTone = tone;
                        l.Grime = new float[a.Length]; l.Shade = b; l.Height = new float[a.Length];
                        for (int i = 0; i < a.Length; i++)
                        {
                            l.Grime[i] = 0.6f * Sat(0.3f - 0.35f * a[i]);              // oily where it is not rusty
                            l.Height[i] = 0.5f + 0.006f * fine[i] + l.Rust[i] * (0.025f + 0.02f * Mathf.Clamp(pits[i], -2f, 2f));
                        }
                        break;
                    }
                    default:                                                            // dash, fabric, rubber
                    {
                        bool fabric = surface == Surface.Fabric, rubber = surface == Surface.Rubber;
                        float[] grain = Z(A((u, v) => Fbm(u, v, fabric ? 220 : 140, fabric ? 220 : 140, 2, seed + 1)));
                        float[] wear = Z(A((u, v) => Fbm(u, v, 3, 3, 4, seed + 2)));
                        float[] dust = Z(A((u, v) => Fbm(u, v, 5, 5, 4, seed + 3)));
                        float[] crackLine = rubber || fabric ? null : Z(A((u, v) => Fbm(u, v, 9, 9, 4, seed + 4)));
                        float[] crackWhere = rubber || fabric ? null : Z(A((u, v) => Fbm(u, v, 4, 4, 3, seed + 5)));
                        l.Wear = new float[grain.Length]; l.Dust = new float[grain.Length]; l.Crack = new float[grain.Length];
                        l.Shade = grain; l.Height = new float[grain.Length];
                        for (int i = 0; i < grain.Length; i++)
                        {
                            l.Wear[i] = s.dashWear * Sat(0.4f * wear[i] - 0.1f);
                            l.Dust[i] = s.dashWear * Sat(0.35f + 0.3f * dust[i]);
                            if (crackLine != null)
                                l.Crack[i] = Sat(1f - Mathf.Abs(crackLine[i]) / 0.05f) * Sat((crackWhere[i] - 1.1f) / 0.4f) * s.dashWear * 2f;
                            l.Height[i] = 0.5f + (fabric ? 0.012f : rubber ? 0.006f : 0.008f) * grain[i] - 0.02f * l.Crack[i];
                        }
                        break;
                    }
                }
                return l;
            }

            // ---- the maps

            private Texture2D SaveColour(Surface surface, Color tint, Layers l, string name)
            {
                Settings s = Settings;
                int n = _n;
                var px = new Color32[n * n];
                Color rustDark = new Color(0.2f, 0.1f, 0.06f), rustLight = new Color(0.44f, 0.23f, 0.1f), primer = new Color(0.45f, 0.45f, 0.42f),
                      bare = new Color(0.52f, 0.52f, 0.53f), grime = new Color(0.17f, 0.15f, 0.12f), dust = new Color(0.52f, 0.48f, 0.42f);
                float lum = tint.r * 0.3f + tint.g * 0.59f + tint.b * 0.11f;
                Color faded = Color.Lerp(tint, new Color(lum, lum, lum) * 1.25f + new Color(0.08f, 0.08f, 0.08f), 0.6f);
                Parallel.For(0, n, y =>
                {
                    for (int x = 0; x < n; x++)
                    {
                        int i = y * n + x;
                        float cavity = Sat((0.5f - l.Height[i]) * 30f);
                        Color c;
                        switch (surface)
                        {
                            case Surface.Paint:
                            case Surface.PaintInside:
                            case Surface.Frame:
                                c = Color.Lerp(tint, faded, s.paintFade * Sat(0.55f + 0.3f * l.Shade[i]));
                                c = Color.Lerp(c, primer, l.Chip[i]);
                                c = Color.Lerp(c, bare, l.Bare[i]);
                                c = Color.Lerp(c, Color.Lerp(rustDark, rustLight, l.RustTone[i]), l.Rust[i]);
                                c = Color.Lerp(c, Color.Lerp(rustDark, grime, 0.5f), 0.45f * l.Streak[i]);
                                c = Color.Lerp(c, grime, 0.45f * l.Grime[i] + 0.3f * cavity);
                                break;
                            case Surface.Steel:
                                c = tint * (0.85f + 0.12f * l.Shade[i]);
                                c = Color.Lerp(c, grime, 0.5f * l.Grime[i]);
                                c = Color.Lerp(c, Color.Lerp(rustDark, rustLight, l.RustTone[i]), l.Rust[i]);
                                c = Color.Lerp(c, grime, 0.25f * cavity);
                                break;
                            default:
                                c = tint * (0.95f + 0.05f * l.Shade[i]);
                                c = Color.Lerp(c, dust, (surface == Surface.Rubber ? 0.4f : 0.3f) * l.Dust[i]);
                                c = Color.Lerp(c, c * 1.12f, l.Wear[i] * 0.5f);
                                c = Color.Lerp(c, c * 0.45f, l.Crack[i]);
                                break;
                        }
                        c.a = 1f;
                        px[i] = c;
                    }
                });
                return Save(px, name, srgb: true, normal: false);
            }

            private Texture2D SaveMask(Surface surface, Layers l, string name)
            {
                int n = _n;
                var px = new Color32[n * n];
                Parallel.For(0, n, y =>
                {
                    for (int x = 0; x < n; x++)
                    {
                        int i = y * n + x;
                        float cavity = Sat((0.5f - l.Height[i]) * 30f);
                        float metal, smooth;
                        switch (surface)
                        {
                            case Surface.Paint:
                            case Surface.PaintInside:
                            case Surface.Frame:
                                metal = l.Bare[i] * (1f - l.Rust[i]);
                                smooth = Mathf.Lerp(0.55f - 0.2f * Settings.paintFade, 0.25f, l.Chip[i]);
                                smooth = Mathf.Lerp(smooth, 0.5f, l.Bare[i]);
                                smooth = Mathf.Lerp(smooth, 0.12f, l.Rust[i]);
                                smooth *= 1f - 0.5f * l.Grime[i];
                                break;
                            case Surface.Steel:
                                metal = 0.8f * (1f - l.Rust[i]);
                                smooth = Mathf.Lerp(0.42f + 0.2f * l.Grime[i], 0.1f, l.Rust[i]);
                                break;
                            case Surface.Fabric:
                                metal = 0f; smooth = 0.08f;
                                break;
                            case Surface.Rubber:
                                metal = 0f; smooth = 0.22f - 0.12f * l.Dust[i];
                                break;
                            default:
                                metal = 0f; smooth = 0.32f + 0.3f * l.Wear[i] - 0.18f * l.Dust[i] - 0.2f * l.Crack[i];
                                break;
                        }
                        float ao = 1f - 0.55f * cavity;
                        px[i] = new Color(Sat(metal), Sat(ao), 0f, Sat(smooth));
                    }
                });
                return Save(px, name, srgb: false, normal: false);
            }

            private Texture2D SaveNormal(float[] h, string name)
            {
                int n = _n;
                float pixelMm = Settings.tileMetres * 1000f / n;
                float k = Settings.normalStrength * 10f / (2f * pixelMm);            // height 1 = 10 mm of relief
                var px = new Color32[n * n];
                Parallel.For(0, n, y =>
                {
                    for (int x = 0; x < n; x++)
                    {
                        int xl = (x + n - 1) % n, xr = (x + 1) % n, yd = (y + n - 1) % n, yu = (y + 1) % n;
                        float dx = (h[y * n + xr] - h[y * n + xl]) * 2f + (h[yu * n + xr] - h[yu * n + xl]) + (h[yd * n + xr] - h[yd * n + xl]);
                        float dy = (h[yu * n + x] - h[yd * n + x]) * 2f + (h[yu * n + xr] - h[yd * n + xr]) + (h[yu * n + xl] - h[yd * n + xl]);
                        var v = new Vector3(-dx * k * 0.25f, -dy * k * 0.25f, 1f).normalized;
                        px[y * n + x] = new Color(v.x * 0.5f + 0.5f, v.y * 0.5f + 0.5f, v.z * 0.5f + 0.5f, 1f);
                    }
                });
                return Save(px, name, srgb: false, normal: true);
            }

            private void SaveGrey(float[] h, string name)
            {
                int n = _n;
                var px = new Color32[n * n];
                for (int i = 0; i < px.Length; i++) { float g = Sat(0.5f + (h[i] - 0.5f) * 8f); px[i] = new Color(g, g, g, 1f); }
                Save(px, name, srgb: false, normal: false);
            }

            private Texture2D Save(Color32[] px, string name, bool srgb, bool normal)
            {
                string dir = Root + "/Textures";
                Directory.CreateDirectory(dir);
                string path = $"{dir}/{name}.png";
                var t = new Texture2D(_n, _n, TextureFormat.RGBA32, false, !srgb);
                t.SetPixels32(px);
                t.Apply(false);
                File.WriteAllBytes(path, t.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                if (AssetImporter.GetAtPath(path) is TextureImporter imp)
                {
                    imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                    imp.sRGBTexture = srgb;
                    imp.wrapMode = TextureWrapMode.Repeat;
                    imp.mipmapEnabled = true;
                    imp.anisoLevel = 4;
                    imp.maxTextureSize = _n;
                    imp.textureCompression = TextureImporterCompression.CompressedHQ;
                    imp.SaveAndReimport();
                }
                return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            }
        }

        // ------------------------------------------------------------------ noise that tiles

        private static float Sat(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        private static int Index(float u, float v, int n)
        {
            int x = Mathf.Clamp((int)(u * n), 0, n - 1), y = Mathf.Clamp((int)(v * n), 0, n - 1);
            return y * n + x;
        }

        /// <summary>A field over the tile, u and v in [0, 1), worked out in parallel.</summary>
        private static float[] Field(int n, Func<float, float, float> f)
        {
            var a = new float[n * n];
            Parallel.For(0, n, y =>
            {
                float v = (y + 0.5f) / n;
                for (int x = 0; x < n; x++) a[y * n + x] = f((x + 0.5f) / n, v);
            });
            return a;
        }

        /// <summary>A field turned into how many standard deviations each pixel is from its mean.</summary>
        private static float[] ZScore(float[] a)
        {
            double sum = 0, sq = 0;
            foreach (float v in a) { sum += v; sq += v * v; }
            float mean = (float)(sum / a.Length), sd = Mathf.Sqrt(Mathf.Max(1e-8f, (float)(sq / a.Length) - mean * mean));
            var z = new float[a.Length];
            for (int i = 0; i < a.Length; i++) z[i] = (a[i] - mean) / sd;
            return z;
        }

        /// <summary>The value below which <paramref name="q"/> of the field lies (from a sample).</summary>
        private static float Quantile(float[] a, float q)
        {
            var sample = new float[Math.Min(a.Length, 40000)];
            int stride = Math.Max(1, a.Length / sample.Length);
            for (int i = 0; i < sample.Length; i++) sample[i] = a[(i * stride + (i * 7919) % stride) % a.Length];
            Array.Sort(sample);
            return sample[Mathf.Clamp(Mathf.RoundToInt(q * (sample.Length - 1)), 0, sample.Length - 1)];
        }

        private static float[] Step(float[] a, float at, float soft)
        {
            var m = new float[a.Length];
            for (int i = 0; i < a.Length; i++) { float t = Sat((a[i] - at) / soft + 0.5f); m[i] = t * t * (3f - 2f * t); }
            return m;
        }

        /// <summary>Gradient noise that repeats every <paramref name="px"/> by <paramref name="py"/> lattice cells.</summary>
        private static float Perlin(float x, float y, int px, int py, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            float u = fx * fx * fx * (fx * (fx * 6f - 15f) + 10f), v = fy * fy * fy * (fy * (fy * 6f - 15f) + 10f);
            float n00 = Grad(x0, y0, px, py, seed, fx, fy), n10 = Grad(x0 + 1, y0, px, py, seed, fx - 1f, fy);
            float n01 = Grad(x0, y0 + 1, px, py, seed, fx, fy - 1f), n11 = Grad(x0 + 1, y0 + 1, px, py, seed, fx - 1f, fy - 1f);
            return Mathf.Lerp(Mathf.Lerp(n00, n10, u), Mathf.Lerp(n01, n11, u), v);
        }

        private static float Grad(int ix, int iy, int px, int py, int seed, float dx, float dy)
        {
            ix = ((ix % px) + px) % px; iy = ((iy % py) + py) % py;
            unchecked
            {
                uint h = (uint)ix * 374761393u + (uint)iy * 668265263u + (uint)seed * 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                float a = (h & 0xffffu) / 65536f * 6.2831853f;
                return Mathf.Cos(a) * dx + Mathf.Sin(a) * dy;
            }
        }

        /// <summary>Octaves of <see cref="Perlin"/> over the tile, from fx by fy cells up, about 0..1.</summary>
        private static float Fbm(float u, float v, int fx, int fy, int octaves, int seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int o = 0; o < octaves; o++)
            {
                int ox = fx << o, oy = fy << o;
                sum += amp * Perlin(Repeat(u) * ox, Repeat(v) * oy, ox, oy, seed + o * 101);
                norm += amp;
                amp *= 0.5f;
            }
            return 0.5f + 0.7f * sum / norm;
        }

        private static float Repeat(float t) => t - Mathf.Floor(t);

        // ------------------------------------------------------------------ survey

        /// <summary>Writes which materials each vehicle wears, on how many renderers and which, to <paramref name="file"/>.</summary>
        public static string Survey(string file)
        {
            var sb = new StringBuilder();
            foreach (string path in Prefabs)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefab == null) { sb.AppendLine("MISSING " + path); continue; }
                sb.AppendLine("== " + path);
                var seen = new SortedDictionary<string, List<string>>();
                foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
                    foreach (Material m in r.sharedMaterials)
                    {
                        if (m == null) continue;
                        string key = $"{m.name} [{Classify(Clean(m.name))}] {AssetDatabase.GetAssetPath(m)}";
                        if (!seen.TryGetValue(key, out List<string> on)) seen[key] = on = new List<string>();
                        if (on.Count < 4) on.Add($"{r.name} x{r.transform.lossyScale.x:0.###}");
                    }
                foreach (var kv in seen) sb.AppendLine($"  {kv.Key}  <- {string.Join(", ", kv.Value)}");
            }
            File.WriteAllText(file, sb.ToString());
            return "ok " + file;
        }
    }
}
