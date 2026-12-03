using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Breaker.Vehicle
{
    /// <summary>
    /// What each quality level spends on the picture, put into effect by <see cref="GameSettings.Apply"/>. Measured on a
    /// laptop with integrated graphics, the frame went mostly on the real trees and what grows with them (rocks, ferns,
    /// litter within <see cref="Level.TreeRange"/>), then shadows, then pixels. So a lower level draws the real forest
    /// less far (the far-forest cards take over sooner), switches to simpler levels of detail sooner, thins the grass,
    /// shortens the shadows, and renders below the window's size, brought back up by STP, which also takes the jagged
    /// edges off. Every camera that shows the world gets temporal anti-aliasing. See
    /// <c>design/quick-specs/performance-and-look-2026-12-04.md</c>.
    /// </summary>
    public static class RenderBudget
    {
        /// <summary>One quality level's budget. Named after the quality level it belongs to.</summary>
        public struct Level
        {
            public string Name;
            [Tooltip("Share of the window's resolution the world is rendered at (0.5–1); STP brings it back up.")]
            public float RenderScale;
            [Tooltip("Multiplies every level-of-detail distance: below 1 the simpler models come in sooner and small things are culled sooner.")]
            public float LodBias;
            [Tooltip("Metres to which the terrain draws real trees, rocks and litter; beyond, the far-forest cards.")]
            public float TreeRange;
            [Tooltip("Share of the grass drawn (0–1).")]
            public float GrassDensity;
            [Tooltip("Metres to which grass is drawn.")]
            public float GrassRange;
            [Tooltip("Metres to which the sun casts shadows.")]
            public float ShadowRange;
            [Tooltip("How many slices the sun's shadow is drawn in (1–4): fewer is cheaper, coarser far away.")]
            public int Cascades;
            [Tooltip("How far, in pixels, the terrain's surface may stray from its true shape before it is drawn finer: higher is fewer triangles.")]
            public float TerrainError;
            [Tooltip("Metres beyond which the terrain is drawn from one pre-blended picture of its ground instead of blending every layer.")]
            public float BasemapRange;
            [Tooltip("Screen effects this level does without (HDRP frame settings), on every world camera.")]
            public FrameSettingsField[] Off;
        }

        /// <summary>The budgets, lowest first. A quality level whose name contains a level's name takes that level.</summary>
        public static readonly Level[] Levels =
        {
            new Level { Name = "Performant", RenderScale = 0.60f, LodBias = 0.5f, TreeRange = 65f, GrassDensity = 0.45f, GrassRange = 35f, ShadowRange = 50f, Cascades = 2, TerrainError = 14f, BasemapRange = 60f,
                        Off = new[] { FrameSettingsField.Volumetrics, FrameSettingsField.ContactShadows, FrameSettingsField.SSR, FrameSettingsField.SSGI,
                                      FrameSettingsField.MotionBlur, FrameSettingsField.DepthOfField, FrameSettingsField.ChromaticAberration } },
            new Level { Name = "Balanced", RenderScale = 0.80f, LodBias = 0.75f, TreeRange = 115f, GrassDensity = 0.8f, GrassRange = 60f, ShadowRange = 100f, Cascades = 3, TerrainError = 9f, BasemapRange = 130f, Off = new[] { FrameSettingsField.SSGI } },
            new Level { Name = "High", RenderScale = 1.00f, LodBias = 1.00f, TreeRange = 150f, GrassDensity = 1f, GrassRange = 70f, ShadowRange = 150f, Cascades = 4, TerrainError = 7f, BasemapRange = 220f, Off = new FrameSettingsField[0] },
        };

        /// <summary>The budget in force now.</summary>
        public static Level Current { get; private set; } = Levels[Levels.Length - 1];

        private static Volume _shadows;

        /// <summary>The budget for a quality level name.</summary>
        public static Level For(string qualityName)
        {
            foreach (Level l in Levels) if (qualityName.IndexOf(l.Name, System.StringComparison.OrdinalIgnoreCase) >= 0) return l;
            return Levels[Levels.Length - 1];
        }

        /// <summary>The quality level a level of the budget is named after, or −1.</summary>
        public static int QualityIndex(string levelName)
        {
            string[] names = QualitySettings.names;
            for (int i = 0; i < names.Length; i++) if (names[i].IndexOf(levelName, System.StringComparison.OrdinalIgnoreCase) >= 0) return i;
            return -1;
        }

        /// <summary>Put the current quality level's budget on whatever is in the scene.</summary>
        public static void Apply()
        {
            Level l = For(QualitySettings.names[QualitySettings.GetQualityLevel()]);
            Current = l;
            QualitySettings.lodBias = l.LodBias;

            float scale = Mathf.Clamp(l.RenderScale, 0.5f, 1f) * 100f;
            DynamicResolutionHandler.SetDynamicResScaler(() => scale, DynamicResScalePolicyType.ReturnsPercentage);
            foreach (Camera c in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None)) Dress(c);

            foreach (Terrain t in Terrain.activeTerrains)
            {
                t.treeDistance = l.TreeRange;
                t.detailObjectDensity = l.GrassDensity;
                t.detailObjectDistance = l.GrassRange;
                t.heightmapPixelError = l.TerrainError;
                t.basemapDistance = l.BasemapRange;
                t.shadowCastingMode = ShadowCastingMode.On;                 // two-sided shadows from every tree doubled their cost for nothing seen
            }
            foreach (ForestImpostors f in Object.FindObjectsByType<ForestImpostors>(FindObjectsSortMode.None)) f.Near = l.TreeRange;

            // The sun's shadow range, over whatever the map's own volume says.
            if (_shadows == null)
            {
                var go = new GameObject("RenderBudget Shadows");
                Object.DontDestroyOnLoad(go);
                _shadows = go.AddComponent<Volume>();
                _shadows.isGlobal = true;
                _shadows.priority = 100f;
                _shadows.sharedProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                _shadows.sharedProfile.Add<HDShadowSettings>(true);
            }
            if (_shadows.sharedProfile.TryGet(out HDShadowSettings s)) { s.maxShadowDistance.Override(l.ShadowRange); s.cascadeShadowSplitCount.Override(Mathf.Clamp(l.Cascades, 1, 4)); }
        }

        /// <summary>A camera that shows the world: rendered at the budget's scale and anti-aliased. Render-texture cameras (mirrors) are left alone.</summary>
        public static void Dress(Camera c)
        {
            if (c == null || c.targetTexture != null) return;
            c.allowDynamicResolution = true;
            var hd = c.GetComponent<HDAdditionalCameraData>();
            if (hd == null) hd = c.gameObject.AddComponent<HDAdditionalCameraData>();      // a camera without one gets HDRP's defaults: no scaling, no anti-aliasing
            hd.allowDynamicResolution = true;
            hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
            hd.TAAQuality = HDAdditionalCameraData.TAAQualityLevel.Medium;
            // The effects any level does without: off where the current level says, back to on everywhere else.
            hd.customRenderingSettings = true;
            foreach (Level l in Levels)
                foreach (FrameSettingsField f in l.Off)
                {
                    hd.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true;
                    hd.renderingPathCustomFrameSettings.SetEnabled(f, System.Array.IndexOf(Current.Off, f) < 0);
                }
        }
    }
}
