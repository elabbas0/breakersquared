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
            exp.limitMin.Override(1f);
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
            Add<Bloom>(p).intensity.Override(0.12f);
            Add<ScreenSpaceAmbientOcclusion>(p).intensity.Override(0.9f);
            Add<HDShadowSettings>(p).maxShadowDistance.Override(250f);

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
