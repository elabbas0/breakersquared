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
            /// <summary>The same for the cab inside (dash, trims, seat cloth): a finer repeat, so the grain of the plastic and the weave of the cloth are baked at their real size.</summary>
            public float interiorTileMetres = 0.5f;
            public float normalStrength = 1f;
            public float paintFade = 0.25f, paintChips = 0.25f, paintRust = 0.20f, paintStreaks = 0.35f, paintGrime = 0.40f;
            public float frameChips = 0.7f, frameRust = 0.55f, frameGrime = 0.7f;
            public float steelRust = 0.6f;
            public float dashWear = 0.35f;
            public float paintScratches = 0.5f, paintDents = 0.5f, paintDust = 0.4f, paintMud = 0.3f, paintSpots = 0.3f;
            public float dashScuffs = 0.4f;
            /// <summary>Paint over metal: flake in the paint (0 solid, 1 full metallic), gloss of intact paint, and the lacquer coat over it (worn off where it is chipped, scratched, rusty or muddy).</summary>
            public float paintMetallic = 0.4f, paintGloss = 0.8f, paintCoat = 0.85f;
            /// <summary>Bare steel and aluminium parts: how metallic, before rust and grime.</summary>
            public float steelMetallic = 0.95f;

            /// <summary>Metres per texture repeat for a surface class: the cab inside repeats finer than the body.</summary>
            internal float TileFor(Surface s) => s == Surface.Dash || s == Surface.Fabric ? interiorTileMetres : tileMetres;
        }

        internal enum Surface { Skip, Paint, PaintInside, Frame, Steel, Dash, Fabric, Rubber }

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
                case "plastic_dark":
                    return Surface.Dash;
                case "int_seat_cloth": case "int_blanket": case "int_headliner":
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
            // A lacquer coat over painted metal: the second, sharp highlight is most of what tells paint on steel from plastic.
            m.SetTexture("_CoatMaskMap", set.Coat);
            m.SetFloat("_CoatMask", set.Coat != null ? bake.Settings.paintCoat : 0f);
            m.SetFloat("_UVBase", 5f);                          // triplanar
            m.SetFloat("_ObjectSpaceUVMapping", 1f);            // ... in the vehicle's own space, so it moves with it
            m.SetColor("_UVMappingMask", new Color(0f, 0f, 0f, 0f));
            // Object space is in the renderer's own units: scale back to metres, one repeat per tileMetres.
            m.SetFloat("_TexWorldScale", objectScale / Mathf.Max(0.05f, bake.Settings.TileFor(surface)));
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

            public sealed class Set { public Texture2D Colour, Mask, Normal, Coat; }

            public Bake(Settings s) { Settings = s; _n = s.size; }

            /// <summary>What one surface class is made of, per pixel: fields from 0 to 1, and the height.</summary>
            private sealed class Layers
            {
                public float[] Height, Chip, Bare, Rust, Streak, Grime, Shade, Wear, Dust, Crack, RustTone, Scratch, Mud, Spot, Freckle, Stain, Oil;
                public Texture2D Mask, Normal, Coat;
            }

            public Set Get(Surface surface, Color tint)
            {
                string tintKey = ColorUtility.ToHtmlStringRGB(tint);
                string key = surface + "_" + tintKey;
                if (_sets.TryGetValue(key, out Set set)) return set;
                Layers l = LayersFor(surface);
                set = new Set { Mask = l.Mask, Normal = l.Normal, Coat = l.Coat, Colour = SaveColour(surface, tint, l, $"{surface}_{tintKey}_color") };
                _sets[key] = set;
                return set;
            }

            private Layers LayersFor(Surface surface)
            {
                if (_layers.TryGetValue(surface, out Layers l)) return l;
                l = Make(surface);
                string name = surface.ToString();
                l.Mask = SaveMask(surface, l, name + "_mask");
                l.Normal = SaveNormal(l.Height, name + "_normal", Settings.TileFor(surface));
                if (surface == Surface.Paint || surface == Surface.PaintInside) l.Coat = SaveCoat(surface, l, name + "_coat");
                SaveGrey(l.Height, name + "_height");
                _layers[surface] = l;
                return l;
            }

            // ---- the fields

            private Layers Make(Surface surface)
            {
                Settings s = Settings;
                int n = _n, seed = s.seed + (int)surface * 7919;
                float px = n / 1024f;                                                   // sizes below are in pixels of a 1024 tile
                var l = new Layers();
                float[] A(Func<float, float, float> f) => Field(n, f);
                float[] Z(float[] f) => ZScore(f);
                float[] Zero() => new float[n * n];

                switch (surface)
                {
                    case Surface.Paint:
                    case Surface.PaintInside:
                    case Surface.Frame:
                    {
                        bool inside = surface == Surface.PaintInside, frame = surface == Surface.Frame;
                        float chips = frame ? s.frameChips : s.paintChips * (inside ? 0.3f : 1f);
                        float rust = frame ? s.frameRust : (inside ? 0f : s.paintRust);
                        float streaks = inside ? 0f : s.paintStreaks * (frame ? 0.6f : 1f);
                        float grime = frame ? s.frameGrime : s.paintGrime * (inside ? 0.6f : 1f);
                        float scratches = s.paintScratches * (inside ? 0.3f : 1f), dust = s.paintDust * (inside ? 0.5f : 1f);
                        float mud = inside ? 0f : s.paintMud * (frame ? 1.6f : 1f), spots = inside ? 0f : s.paintSpots;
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
                        float[] film = Z(A((u, v) => Fbm(u, v, 4, 4, 4, seed + 10)));
                        float[] speck = Z(A((u, v) => Fbm(u, v, 80, 80, 2, seed + 11)));
                        float[] mudWhere = Z(A((u, v) => Fbm(u, v, 3, 3, 3, seed + 12)));
                        float[] freck = Z(A((u, v) => Fbm(u, v, 110, 110, 2, seed + 13)));
                        float chipCov = 0.008f + 0.12f * chips, rustCov = 0.16f * rust;
                        float tChip = Quantile(c, 1f - chipCov), tBare = Quantile(c, 1f - chipCov * 0.45f);
                        var score = new float[c.Length];
                        for (int i = 0; i < c.Length; i++) score[i] = 0.65f * c[i] + 0.35f * rn[i] * 1.4f;
                        float tRust = Quantile(score, 1f - (chipCov * 0.35f * Mathf.Min(1f, rust * 4f) + rustCov));
                        l.Chip = Step(c, tChip, 0.08f); l.Bare = Step(c, tBare, 0.08f); l.Rust = Step(score, tRust, 0.3f);
                        // Branch scrapes: bundles of long, nearly level scratches; and a scatter of short ones every way.
                        int count = Mathf.RoundToInt(360f * scratches);
                        l.Scratch = Scratches(n, Mathf.RoundToInt(count * 0.5f), seed + 20, 0f, 14f, 0.06f, 0.32f, 0.9f * px, 4, 0.7f);
                        Max(l.Scratch, Scratches(n, Mathf.RoundToInt(count * 0.5f), seed + 21, 0f, 180f, 0.008f, 0.06f, 0.8f * px, 1, 0.8f));
                        l.Spot = Rings(n, Mathf.RoundToInt(140f * spots), seed + 22, 3f * px, 9f * px, 1.1f * px, 0.15f);
                        l.Streak = Zero(); l.Grime = Zero(); l.Shade = Zero(); l.Height = Zero(); l.Dust = Zero(); l.Mud = Zero(); l.Freckle = Zero();
                        l.RustTone = tone;
                        for (int i = 0; i < c.Length; i++)
                        {
                            l.Streak[i] = streaks * Sat((streak[i] - 0.9f) / 0.9f);
                            l.Grime[i] = grime * Sat(0.45f + 0.35f * big[i]);
                            l.Shade[i] = big[i];
                            l.Dust[i] = dust * Sat(0.45f + 0.35f * film[i]);
                            l.Mud[i] = mud * Sat((speck[i] - 1.9f) / 0.4f) * Sat((mudWhere[i] - 0.2f) / 0.6f) * 1.5f;
                            l.Freckle[i] = Mathf.Min(1f, rust * 3f) * Sat((freck[i] - 2.5f) / 0.35f) * Sat(zone[i] + 0.6f);
                            l.Height[i] = 0.5f + 0.004f * peel[i] + 0.006f * big[i] - 0.045f * l.Chip[i] - 0.03f * l.Bare[i]
                                          + l.Rust[i] * (0.03f + 0.022f * Mathf.Clamp(pits[i], -2f, 2f))
                                          - 0.012f * l.Scratch[i] + 0.012f * l.Mud[i] + 0.006f * l.Freckle[i] + 0.002f * l.Spot[i];
                        }
                        Dents(l.Height, n, Mathf.RoundToInt(10f * s.paintDents * (inside ? 0.3f : 1f)), seed + 23, 18f * px, 60f * px, 0.035f);
                        break;
                    }
                    case Surface.Steel:
                    {
                        float[] a = Z(A((u, v) => Fbm(u, v, 5, 5, 5, seed + 1)));
                        float[] b = Z(A((u, v) => Fbm(u, v, 18, 18, 4, seed + 2)));
                        float[] fine = Z(A((u, v) => Fbm(u, v, 110, 110, 2, seed + 3)));
                        float[] pits = Z(A((u, v) => Fbm(u, v, 48, 48, 3, seed + 4)));
                        float[] tone = A((u, v) => Fbm(u, v, 20, 20, 3, seed + 5));
                        float[] brush = Z(A((u, v) => Fbm(u, v, 2, 180, 2, seed + 6)));      // brushed / rolled marks, one way
                        float[] oil = Z(A((u, v) => Fbm(u, v, 4, 4, 4, seed + 7)));
                        float[] film = Z(A((u, v) => Fbm(u, v, 5, 5, 3, seed + 8)));
                        var score = new float[a.Length];
                        for (int i = 0; i < a.Length; i++) score[i] = 0.6f * a[i] + 0.4f * b[i];
                        float tRust = Quantile(score, 1f - (0.04f + 0.4f * s.steelRust));
                        l.Rust = Step(score, tRust, 0.3f); l.RustTone = tone;
                        l.Scratch = Scratches(n, Mathf.RoundToInt(260f * s.paintScratches), seed + 20, 0f, 180f, 0.01f, 0.1f, 0.8f * px, 2, 0.9f);
                        l.Grime = Zero(); l.Shade = Zero(); l.Height = Zero(); l.Oil = Zero(); l.Dust = Zero();
                        for (int i = 0; i < a.Length; i++)
                        {
                            l.Shade[i] = 0.7f * b[i] + 0.3f * brush[i];
                            l.Oil[i] = 0.8f * Sat((oil[i] - 0.7f) / 0.5f) * (1f - l.Rust[i]);
                            l.Grime[i] = 0.5f * Sat(0.3f - 0.35f * a[i]);
                            l.Dust[i] = s.paintDust * Sat(0.4f + 0.35f * film[i]) * (1f - l.Oil[i]);
                            l.Height[i] = 0.5f + 0.006f * fine[i] + 0.002f * brush[i] - 0.01f * l.Scratch[i]
                                          + l.Rust[i] * (0.025f + 0.02f * Mathf.Clamp(pits[i], -2f, 2f));
                        }
                        break;
                    }
                    default:                                                            // dash, fabric, rubber
                    {
                        bool fabric = surface == Surface.Fabric, rubber = surface == Surface.Rubber;
                        // The cab inside repeats finer than the body (Settings.TileFor): k is how many times finer, so
                        // the sizes below, set for the body's repeat, stay the same in millimetres.
                        float k = s.tileMetres / s.TileFor(surface);
                        int F(float cycles) => Mathf.Max(1, Mathf.RoundToInt(cycles / k));
                        float[] grain, weave = null;
                        if (fabric)
                        {
                            // Plain weave, a thread about 2.4 mm across, over and under; a heather of slightly
                            // different yarns over it, and fibres.
                            int t = Mathf.RoundToInt(s.TileFor(surface) * 1000f / 2.4f);
                            float[] heather = Z(A((u, v) => Fbm(u, v, 160, 160, 2, seed + 7)));
                            float[] fibre = Z(A((u, v) => Fbm(u, v, 700, 700, 1, seed + 1)));
                            weave = A((u, v) => Mathf.Sin(2f * Mathf.PI * t * u) * Mathf.Sin(2f * Mathf.PI * t * v));
                            grain = new float[weave.Length];
                            for (int i = 0; i < grain.Length; i++) grain[i] = 0.9f * weave[i] + 0.3f * heather[i] + 0.15f * fibre[i];
                        }
                        else if (rubber) grain = Z(A((u, v) => Fbm(u, v, 140, 140, 2, seed + 1)));
                        else grain = Z(A((u, v) => Fbm(u, v, 340, 340, 2, seed + 1)));     // a fine pebble grain, about 1.5 mm
                        float[] wear = Z(A((u, v) => Fbm(u, v, Mathf.Max(2, F(3)), Mathf.Max(2, F(3)), 4, seed + 2)));
                        float[] dust = Z(A((u, v) => Fbm(u, v, Mathf.Max(2, F(5)), Mathf.Max(2, F(5)), 4, seed + 3)));
                        float[] crackLine = fabric ? null : Z(A((u, v) => Fbm(u, v, F(rubber ? 36 : 9), F(rubber ? 36 : 9), 3, seed + 4)));
                        float[] crackWhere = fabric ? null : Z(A((u, v) => Fbm(u, v, F(4), F(4), 3, seed + 5)));
                        float[] pill = fabric ? Z(A((u, v) => Fbm(u, v, F(300), F(300), 1, seed + 6))) : null;
                        // Scuffs from boots and hands, and on the dash a ring where a mug of tea stood.
                        l.Scratch = Scratches(n, Mathf.RoundToInt((fabric ? 0f : 140f) * s.dashScuffs / (k * k)), seed + 20, 0f, 180f,
                                              Mathf.Min(0.3f, 0.008f * k), Mathf.Min(0.5f, 0.05f * k), 1.3f * px * Mathf.Sqrt(k), 2, 0.8f);
                        l.Stain = Rings(n, rubber || fabric ? 0 : Mathf.Max(1, Mathf.RoundToInt(7f * s.dashScuffs / (k * k))), seed + 21, 16f * px * k, 22f * px * k, 1.8f * px * k, 0.25f);
                        l.Wear = Zero(); l.Dust = Zero(); l.Crack = Zero();
                        l.Shade = grain; l.Height = Zero();
                        for (int i = 0; i < grain.Length; i++)
                        {
                            l.Wear[i] = s.dashWear * Sat(0.4f * wear[i] - 0.1f);
                            l.Dust[i] = s.dashWear * Sat(0.35f + 0.3f * dust[i]);
                            if (crackLine != null)                                     // hairline cracks in old plastic, crazing in old rubber
                                l.Crack[i] = Sat(1f - Mathf.Abs(crackLine[i]) / (rubber ? 0.07f : 0.05f)) * Sat((crackWhere[i] - (rubber ? 0.6f : 1.1f)) / 0.4f) * s.dashWear * 2f;
                            float bump = pill != null ? 0.004f * Sat(pill[i] - 1.5f) : 0f;
                            float relief = fabric ? 0.025f * weave[i] + 0.006f * grain[i] : (rubber ? 0.006f : 0.0025f) * grain[i];
                            l.Height[i] = 0.5f + relief - 0.02f * l.Crack[i] - 0.006f * l.Scratch[i] + bump;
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
                      bare = new Color(0.52f, 0.52f, 0.53f), grime = new Color(0.17f, 0.15f, 0.12f), dust = new Color(0.55f, 0.5f, 0.43f),
                      mud = new Color(0.24f, 0.19f, 0.13f), tea = new Color(0.32f, 0.2f, 0.1f);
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
                                c = Color.Lerp(c, Color.Lerp(rustDark, rustLight, l.RustTone[i]), 0.8f * l.Rust[i]);          // thin rust lets some paint through
                                c = Color.Lerp(c, Color.Lerp(rustDark, grime, 0.5f), 0.3f * l.Streak[i]);
                                c = Color.Lerp(c, grime, 0.3f * l.Grime[i] + 0.2f * cavity);
                                c = Color.Lerp(c, dust, 0.25f * l.Dust[i]);
                                c = Color.Lerp(c, Color.Lerp(c, primer, 0.5f) * 1.15f, 0.55f * l.Scratch[i]);                 // the clear coat scraped dull
                                c = Color.Lerp(c, c * 1.08f + new Color(0.03f, 0.03f, 0.03f), 0.5f * l.Spot[i]);               // dried drops
                                c = Color.Lerp(c, Color.Lerp(rustDark, rustLight, 0.4f), 0.85f * l.Freckle[i]);
                                c = Color.Lerp(c, mud, 0.9f * Sat(l.Mud[i]));
                                break;
                            case Surface.Steel:
                                c = tint * (0.85f + 0.12f * l.Shade[i]);
                                c = Color.Lerp(c, grime, 0.5f * l.Grime[i]);
                                c = Color.Lerp(c, grime * 0.6f, 0.6f * l.Oil[i]);
                                c = Color.Lerp(c, Color.Lerp(rustDark, rustLight, 0.6f * l.RustTone[i]), 0.75f * l.Rust[i]);
                                c = Color.Lerp(c, bare * 1.2f, 0.7f * l.Scratch[i] * (1f - l.Rust[i]));
                                c = Color.Lerp(c, dust, 0.2f * l.Dust[i]);
                                c = Color.Lerp(c, grime, 0.25f * cavity);
                                break;
                            default:
                                c = tint * (surface == Surface.Fabric ? 0.92f + 0.06f * l.Shade[i] : 0.96f + 0.03f * l.Shade[i]);     // cloth shows its weave and yarns in its colour, plastic hardly
                                c = Color.Lerp(c, dust, (surface == Surface.Rubber ? 0.4f : 0.3f) * l.Dust[i]);
                                c = Color.Lerp(c, c * 1.12f, l.Wear[i] * 0.5f);
                                c = Color.Lerp(c, c * 0.45f, l.Crack[i]);
                                c = Color.Lerp(c, c * 1.35f + new Color(0.03f, 0.03f, 0.03f), 0.5f * l.Scratch[i]);            // scuffs
                                c = Color.Lerp(c, Color.Lerp(c, tea, 0.6f), 0.55f * l.Stain[i]);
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
                            {
                                // Intact paint: metal flake under it and a gloss on it. Primer, rust and mud have neither.
                                float flake = Settings.paintMetallic * (surface == Surface.Paint ? 1f : surface == Surface.PaintInside ? 0.6f : 0.35f);
                                metal = flake * Intact(l, i) * (1f - 0.6f * l.Grime[i]) + l.Bare[i] * (1f - l.Rust[i]);
                                smooth = Mathf.Lerp(Settings.paintGloss - 0.25f * Settings.paintFade - (surface == Surface.Frame ? 0.2f : 0f), 0.25f, l.Chip[i]);
                                smooth = Mathf.Lerp(smooth, 0.5f, l.Bare[i]);
                                smooth = Mathf.Lerp(smooth, 0.12f, l.Rust[i]);
                                smooth *= 1f - 0.5f * l.Grime[i];
                                smooth -= 0.15f * l.Dust[i] + 0.18f * l.Scratch[i] + 0.05f * l.Spot[i];
                                smooth = Mathf.Lerp(smooth, 0.12f, Sat(l.Mud[i]) + l.Freckle[i]);
                                break;
                            }
                            case Surface.Steel:
                                metal = Settings.steelMetallic * (1f - l.Rust[i]) * (1f - 0.4f * l.Grime[i]) + 0.2f * l.Scratch[i];
                                smooth = Mathf.Lerp(0.42f + 0.2f * l.Grime[i], 0.1f, l.Rust[i]);
                                smooth = Mathf.Lerp(smooth, 0.7f, l.Oil[i]);
                                smooth = Mathf.Lerp(smooth, 0.6f, l.Scratch[i] * (1f - l.Rust[i]));
                                smooth -= 0.12f * l.Dust[i];
                                break;
                            case Surface.Fabric:
                                metal = 0f; smooth = 0.08f;
                                break;
                            case Surface.Rubber:
                                metal = 0f; smooth = 0.22f - 0.12f * l.Dust[i] - 0.08f * l.Scratch[i] - 0.1f * l.Crack[i];
                                break;
                            default:
                                metal = 0f; smooth = 0.32f + 0.3f * l.Wear[i] - 0.18f * l.Dust[i] - 0.2f * l.Crack[i] - 0.1f * l.Scratch[i] + 0.1f * l.Stain[i];
                                break;
                        }
                        float ao = 1f - 0.55f * cavity;
                        px[i] = new Color(Sat(metal), Sat(ao), 0f, Sat(smooth));
                    }
                });
                return Save(px, name, srgb: false, normal: false);
            }

            private Texture2D SaveNormal(float[] h, string name, float tileMetres)
            {
                int n = _n;
                float pixelMm = tileMetres * 1000f / n;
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

            /// <summary>How much of the paint is still whole there (0 where chipped to primer or metal, rusted, muddy or freckled).</summary>
            private static float Intact(Layers l, int i) => Sat((1f - l.Chip[i]) * (1f - l.Bare[i]) * (1f - l.Rust[i]) * (1f - Sat(l.Mud[i])) * (1f - l.Freckle[i]));

            /// <summary>The lacquer over the paint: whole on intact paint, dulled by scratches, dust and grime, gone on chips and rust.</summary>
            private Texture2D SaveCoat(Surface surface, Layers l, string name)
            {
                int n = _n;
                var px = new Color32[n * n];
                float most = surface == Surface.Paint ? 1f : 0.35f;
                Parallel.For(0, n, y =>
                {
                    for (int x = 0; x < n; x++)
                    {
                        int i = y * n + x;
                        float c = Sat(most * Intact(l, i) * (1f - 0.8f * l.Scratch[i]) * (1f - 0.6f * l.Dust[i]) * (1f - 0.5f * l.Grime[i]) * (1f - 0.4f * l.Spot[i]));
                        px[i] = new Color(c, c, c, 1f);
                    }
                });
                return Save(px, name, srgb: false, normal: false);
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

        // ------------------------------------------------------------------ marks drawn into the tile

        /// <summary>
        /// Scratches: <paramref name="count"/> strokes (each a bundle of up to <paramref name="bundle"/> near-parallel
        /// lines), at <paramref name="angle"/> ± <paramref name="spread"/> degrees, a share of the tile long, broken in
        /// places and fading at the ends. Wraps round the tile.
        /// </summary>
        private static float[] Scratches(int n, int count, int seed, float angle, float spread, float minLen, float maxLen, float width, int bundle, float strength)
        {
            var f = new float[n * n];
            var rnd = new System.Random(seed);
            float R() => (float)rnd.NextDouble();
            for (int k = 0; k < count; k++)
            {
                var start = new Vector2(R() * n, R() * n);
                float a = (angle + (R() * 2f - 1f) * spread) * Mathf.Deg2Rad;
                int lines = 1 + rnd.Next(Mathf.Max(1, bundle));
                float len = Mathf.Lerp(minLen, maxLen, R() * R()) * n;              // mostly short, a few long
                float bend = (R() - 0.5f) * 0.6f / Mathf.Max(1f, len);
                for (int b = 0; b < lines; b++)
                {
                    float off = (b - (lines - 1) * 0.5f) * (2f + R() * 4f) * (width + 0.5f);
                    float ang = a + (R() - 0.5f) * 0.04f, mine = len * (0.6f + 0.4f * R()), power = strength * (0.35f + 0.65f * R());
                    var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                    var side = new Vector2(-dir.y, dir.x);
                    int gapSeed = rnd.Next();
                    int steps = Mathf.CeilToInt(mine * 2f);
                    for (int st = 0; st <= steps; st++)
                    {
                        float t = (float)st / Mathf.Max(1, steps), along = t * mine;
                        if (((int)(along / 9f) * 31 + gapSeed) % 7 == 0) continue;     // broken in places
                        Vector2 p = start + side * (off + bend * along * along) + dir * along;
                        Splat(f, n, p, width * (0.7f + 0.3f * Mathf.Sin(t * Mathf.PI)), power * Mathf.Sqrt(Mathf.Sin(t * Mathf.PI)));
                    }
                }
            }
            return f;
        }

        /// <summary>Rings (dried drops, a mug's foot): thin circles with a faint fill.</summary>
        private static float[] Rings(int n, int count, int seed, float minR, float maxR, float thick, float fill)
        {
            var f = new float[n * n];
            var rnd = new System.Random(seed);
            for (int k = 0; k < count; k++)
            {
                float cx = (float)rnd.NextDouble() * n, cy = (float)rnd.NextDouble() * n;
                float r = Mathf.Lerp(minR, maxR, (float)rnd.NextDouble()), power = 0.5f + 0.5f * (float)rnd.NextDouble();
                int box = Mathf.CeilToInt(r + thick + 1f);
                for (int dy = -box; dy <= box; dy++)
                    for (int dx = -box; dx <= box; dx++)
                    {
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        float w = Sat(1f - Mathf.Abs(d - r) / thick) + (d < r ? fill * (0.6f + 0.4f * d / r) : 0f);
                        if (w <= 0f) continue;
                        int i = Wrap((int)cy + dy, n) * n + Wrap((int)cx + dx, n);
                        f[i] = Mathf.Max(f[i], Sat(w) * power);
                    }
            }
            return f;
        }

        /// <summary>Shallow dents pressed into a height field: smooth bowls of a random size.</summary>
        private static void Dents(float[] h, int n, int count, int seed, float minR, float maxR, float depth)
        {
            var rnd = new System.Random(seed);
            for (int k = 0; k < count; k++)
            {
                float cx = (float)rnd.NextDouble() * n, cy = (float)rnd.NextDouble() * n;
                float r = Mathf.Lerp(minR, maxR, (float)rnd.NextDouble()), d = depth * (0.4f + 0.6f * (float)rnd.NextDouble());
                float sx = 0.6f + 0.8f * (float)rnd.NextDouble();                   // not all round
                int box = Mathf.CeilToInt(r * Mathf.Max(1f, sx) + 1f);
                for (int dy = -box; dy <= box; dy++)
                    for (int dx = -box; dx <= box; dx++)
                    {
                        float q = Mathf.Sqrt(dx * dx / (sx * sx) + dy * dy) / r;
                        if (q >= 1f) continue;
                        float bowl = (1f - q * q) * (1f - q * q);
                        h[Wrap((int)cy + dy, n) * n + Wrap((int)cx + dx, n)] -= d * bowl;
                    }
            }
        }

        private static void Splat(float[] f, int n, Vector2 p, float r, float a)
        {
            if (a <= 0f) return;
            int box = Mathf.CeilToInt(r + 1f), x0 = Mathf.FloorToInt(p.x), y0 = Mathf.FloorToInt(p.y);
            for (int dy = -box; dy <= box; dy++)
                for (int dx = -box; dx <= box; dx++)
                {
                    float ex = x0 + dx + 0.5f - p.x, ey = y0 + dy + 0.5f - p.y;
                    float w = Sat(1f - Mathf.Sqrt(ex * ex + ey * ey) / Mathf.Max(0.5f, r));
                    if (w <= 0f) continue;
                    int i = Wrap(y0 + dy, n) * n + Wrap(x0 + dx, n);
                    f[i] = Mathf.Max(f[i], a * w);
                }
        }

        private static int Wrap(int v, int n) => ((v % n) + n) % n;

        private static void Max(float[] into, float[] other)
        {
            for (int i = 0; i < into.Length; i++) into[i] = Mathf.Max(into[i], other[i]);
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
