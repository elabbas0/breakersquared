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
    /// shortens the shadows. How far below the window's size the world is rendered (brought back up by STP) is the
    /// player's own RENDER SCALE setting, apart from the level. STP also takes the jagged edges off. Every camera that shows the world gets temporal anti-aliasing. See
    /// <c>design/quick-specs/performance-and-look-2026-12-04.md</c>.
    /// </summary>
    public static class RenderBudget
    {
        /// <summary>One quality level's budget. Named after the quality level it belongs to.</summary>
        public struct Level
        {
            public string Name;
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
            [Tooltip("Where each slice of the sun's shadow ends, as a share of ShadowRange (one fewer than Cascades). A bigger first slice keeps the ground near the player sharp on the levels with few slices.")]
            public float[] Splits;
            [Tooltip("How far the sun's shadow is pushed off the surface along its normal: a coarse shadow map needs more, or open ground shadows itself in blotches.")]
            public float SunNormalBias;
            [Tooltip("How far, in pixels, the terrain's surface may stray from its true shape before it is drawn finer: higher is fewer triangles.")]
            public float TerrainError;
            [Tooltip("Metres beyond which the terrain is drawn from one pre-blended picture of its ground instead of blending every layer.")]
            public float BasemapRange;
            [Tooltip("Screen effects this level does without (HDRP frame settings), on every world camera.")]
            public FrameSettingsField[] Off;
            [Tooltip("Metres to which the world is drawn at all (the camera's far plane). Fog closes in before it, so the world fades rather than ends. 0 leaves the scene's own far plane and fog alone.")]
            public float DrawDistance;
        }

        /// <summary>
        /// How many fog lengths (HDRP mean free path) fit in a level's <see cref="Level.DrawDistance"/>. At 3.8 the fog has
        /// taken all but 2 % of the world by the far plane, so where the drawing stops cannot be seen.
        /// </summary>
        public static float FogClosure = 3.8f;

        /// <summary>Metres above the highest ground over which the fog thins out (HDRP fog's maximum height above its base).</summary>
        public static float FogAbove = 150f;

        /// <summary>The budgets, lowest first. A quality level whose name contains a level's name takes that level.</summary>
        public static readonly Level[] Levels =
        {
            new Level { Name = "Performant", LodBias = 0.5f, TreeRange = 65f, GrassDensity = 0.45f, GrassRange = 35f, ShadowRange = 100f, Cascades = 2, Splits = new[] { 0.12f }, SunNormalBias = 1.8f, TerrainError = 14f, BasemapRange = 60f, DrawDistance = 900f,
                        Off = new[] { FrameSettingsField.Volumetrics, FrameSettingsField.ContactShadows, FrameSettingsField.SSR, FrameSettingsField.SSGI,
                                      FrameSettingsField.MotionBlur, FrameSettingsField.DepthOfField, FrameSettingsField.ChromaticAberration } },
            new Level { Name = "Balanced", LodBias = 0.75f, TreeRange = 115f, GrassDensity = 0.8f, GrassRange = 60f, ShadowRange = 140f, Cascades = 3, Splits = new[] { 0.07f, 0.25f }, SunNormalBias = 1.2f, TerrainError = 9f, BasemapRange = 130f, DrawDistance = 1500f, Off = new[] { FrameSettingsField.SSGI } },
            new Level { Name = "High", LodBias = 1.00f, TreeRange = 150f, GrassDensity = 1f, GrassRange = 70f, ShadowRange = 180f, Cascades = 4, Splits = new[] { 0.05f, 0.15f, 0.35f }, SunNormalBias = 0.75f, TerrainError = 7f, BasemapRange = 220f, DrawDistance = 2400f, Off = new FrameSettingsField[0] },
        };

        /// <summary>Share of the shadow range over which the sun's shadows fade out at its far edge (HDRP cascade border).</summary>
        public static float ShadowFade = 0.2f;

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

            // The share of the window the world is drawn at is the player's own setting (GameSettings.RenderScale), not the level's.
            float scale = Mathf.Clamp(GameSettings.RenderScale, 0.5f, 1f) * 100f;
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
            // The sun: pushed off the ground as far as this level's shadow map is coarse.
            foreach (Light sun in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (sun.type == LightType.Directional && sun.TryGetComponent(out HDAdditionalLightData hd)) hd.normalBias = l.SunNormalBias;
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
            if (_shadows.sharedProfile.TryGet(out HDShadowSettings s)) { s.maxShadowDistance.Override(l.ShadowRange); s.cascadeShadowSplitCount.Override(Mathf.Clamp(l.Cascades, 1, 4));
                // The last slice fades out over its outer fifth, so the shadows end softly rather than at a hard ring round the player.
                int last = Mathf.Clamp(l.Cascades, 1, 4) - 1;
                CascadeEndBorderParameter[] borders = { s.cascadeShadowBorder0, s.cascadeShadowBorder1, s.cascadeShadowBorder2, s.cascadeShadowBorder3 };
                for (int i = 0; i < borders.Length; i++) borders[i].Override(i == last ? ShadowFade : 0f);
                CascadePartitionSplitParameter[] splits = { s.cascadeShadowSplit0, s.cascadeShadowSplit1, s.cascadeShadowSplit2 };
                for (int i = 0; i < splits.Length; i++)
                    if (l.Splits != null && i < l.Splits.Length) splits[i].Override(Mathf.Clamp01(l.Splits[i]));
            }
            ApplyFog(l);
        }

        private static Volume _fog;

        /// <summary>
        /// The fog that hides where the drawing stops: as thick at every height the ground reaches (its base is the top of
        /// the scene's terrain, measured, so any map works), closing in over <see cref="FogClosure"/> fog lengths to the far
        /// plane, and laid on the sky out to the same distance so the horizon and the last hills are one colour. It sits
        /// over the scene's own fog and under the rain's (<see cref="Weather"/>, priority 40), which still thickens it.
        /// </summary>
        private static void ApplyFog(Level l)
        {
            if (_fog == null)
            {
                var go = new GameObject("RenderBudget Fog");
                Object.DontDestroyOnLoad(go);
                _fog = go.AddComponent<Volume>();
                _fog.isGlobal = true;
                _fog.priority = 20f;
                _fog.sharedProfile = ScriptableObject.CreateInstance<VolumeProfile>();
                _fog.sharedProfile.Add<Fog>(false);           // only what is set below: the scene keeps its colour, volumetrics and the rest
            }
            _fog.enabled = l.DrawDistance > 0f;
            if (l.DrawDistance <= 0f || !_fog.sharedProfile.TryGet(out Fog f)) return;

            float top = float.MinValue;
            foreach (Terrain t in Terrain.activeTerrains)
                if (t.terrainData != null) top = Mathf.Max(top, t.GetPosition().y + t.terrainData.bounds.max.y);
            if (top == float.MinValue) top = (Camera.main != null ? Camera.main.transform.position.y : 0f) + FogAbove;

            f.enabled.Override(true);
            f.meanFreePath.Override(l.DrawDistance / Mathf.Max(1f, FogClosure));
            f.baseHeight.Override(top);
            f.maximumHeight.Override(top + FogAbove);
            f.maxFogDistance.Override(l.DrawDistance);
            f.mipFogFar.Override(l.DrawDistance);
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
            // Nothing beyond the level's draw distance is drawn; the fog has already hidden it.
            if (Current.DrawDistance > 0f) c.farClipPlane = Mathf.Max(c.nearClipPlane + 1f, Current.DrawDistance);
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
