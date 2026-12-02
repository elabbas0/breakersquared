using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Breaker.Vehicle;

namespace Breaker.EditorTools
{
    /// <summary>
    /// The default new scene has an HDRP sun at a few lux and no sky, exposure or fog, so everything is dark and flat.
    /// This builds a daylight rig: a physical sun, a physically based sky that lights the ambient, automatic exposure,
    /// aerial fog, soft shadows to 250 m, ambient occlusion and a touch of bloom so the lamps glow.
    /// </summary>
    internal static class HaulerLighting
    {
        /// <summary>Set while a big open world is being built: mist that lies in the valleys instead of lit volumes of fog, shorter shadows, a quieter picture.</summary>
        public static bool World;

        public static void Build(Light sun, string profileDir)
        {
            if (sun == null)
            {
                var go = new GameObject("Sun");
                sun = go.AddComponent<Light>();
            }
            sun.name = "Sun";
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;
            sun.lightUnit = LightUnit.Lux;

            var tod = sun.GetComponent<TimeOfDay>();
            if (tod == null) tod = sun.gameObject.AddComponent<TimeOfDay>();
            tod.Sun = sun;
            tod.Apply();

            var volGo = new GameObject("Sky and Post Volume");
            var vol = volGo.AddComponent<Volume>();
            vol.isGlobal = true;
            vol.priority = 10f;
            vol.sharedProfile = Profile(profileDir + "/HaulerSkyProfile.asset");
        }

        private static VolumeProfile Profile(string path)
        {
            var existing = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (existing != null) AssetDatabase.DeleteAsset(path);   // always rebuild so tuning here takes effect

            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(p, path);

            var env = Add<VisualEnvironment>(p);
            env.skyType.Override((int)SkyType.PhysicallyBased);
            env.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
            Add<PhysicallyBasedSky>(p);

            var exp = Add<Exposure>(p);
            exp.mode.Override(ExposureMode.Automatic);
            exp.limitMin.Override(2.5f);        // night stays dark: the camera does not open up until headlamps burn the road white
            exp.limitMax.Override(14f);
            exp.compensation.Override(0.4f);

            var fog = Add<Fog>(p);
            fog.enabled.Override(true);
            fog.meanFreePath.Override(2500f);
            // The exhaust plume is made of Local Volumetric Fog volumes: they only draw with volumetric fog on.
            fog.enableVolumetricFog.Override(true);
            fog.depthExtent.Override(96f);
            fog.sliceDistributionUniformity.Override(0.5f);      // spend the slices near the camera, where the plume is


            Add<Tonemapping>(p).mode.Override(TonemappingMode.ACES);
            Add<Bloom>(p).intensity.Override(World ? 0.08f : 0.12f);
            Add<ScreenSpaceAmbientOcclusion>(p).intensity.Override(0.9f);
            Add<HDShadowSettings>(p).maxShadowDistance.Override(World ? 150f : 250f);
            if (World)
            {
                // Volumetric fog is the dearest thing in the frame and a forest ten kilometres across does not need it:
                // plain fog, thick low down and thinning with height, so the valleys and the lakes lie in mist.
                fog.enableVolumetricFog.Override(false);
                fog.meanFreePath.Override(900f);
                fog.baseHeight.Override(-10f);
                fog.maximumHeight.Override(220f);
                // The look of a cold, wet country: colour held back a little, the shadows a little deeper.
                var grade = Add<ColorAdjustments>(p);
                grade.saturation.Override(-16f);
                grade.contrast.Override(9f);
                grade.colorFilter.Override(new Color(0.93f, 0.98f, 1f));
                // A cold morning: the low sun is not allowed to turn the whole country orange.
                var balance = Add<WhiteBalance>(p);
                balance.temperature.Override(-24f);
                Add<Vignette>(p).intensity.Override(0.2f);
            }

            EditorUtility.SetDirty(p);
            AssetDatabase.SaveAssets();
            return p;
        }

        // Components must be sub-assets of the profile to survive a domain reload.
        private static T Add<T>(VolumeProfile p) where T : VolumeComponent
        {
            T c = p.Add<T>(false);
            AssetDatabase.AddObjectToAsset(c, p);
            return c;
        }
    }
}
