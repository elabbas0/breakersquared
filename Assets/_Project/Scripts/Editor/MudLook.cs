using UnityEditor;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// The look of the water standing in the mud's ruts (design/quick-specs/rut-water-look-2026-12-07.md): not a black
    /// mirror but slurry: the bog mud's own photograph and relief, darker, under a glossy wet film (HDRP clear coat).
    /// One place sets it: the world builder asks here, and it can be redone from the menu or in batch
    /// (<c>-executeMethod Breaker.EditorTools.MudLook.Apply</c>).
    /// </summary>
    public static class MudLook
    {
        /// <summary>Where the water material lives (shared by every map's mud fields).</summary>
        public const string WaterPath = "Assets/_Project/Generated/Hauler/Materials/M_MudWater.mat";
        /// <summary>The bog mud whose photograph and relief the slurry carries.</summary>
        public const string MudPath = "Assets/_Project/Generated/Nature/Materials/M_Mud_Bog.mat";

        /// <summary>Wet mud is darker and warmer than dry (the bog mud is tinted 0.62, 0.56, 0.50).</summary>
        public static readonly Color SlurryTint = new Color(0.40f, 0.34f, 0.27f);
        /// <summary>Smoothness of the mud under the film, the strength of its relief, and the film itself (0..1).</summary>
        public const float SlurrySmoothness = 0.35f, SlurryNormal = 0.6f, SlurryCoat = 1f;
        /// <summary>The mud mesh lays its texture coordinates at half a unit a metre; the water quad at one a metre.</summary>
        public const float MudUvPerMetre = 0.5f;

        [MenuItem("Breaker/Mud/Mud water look")]
        public static void Apply()
        {
            Material m = Water();
            AssetDatabase.SaveAssets();
            Debug.Log(m != null ? "[breaker²] mud water look set: " + WaterPath : "[breaker²] mud water look: no material");
        }

        /// <summary>The slurry material, made or brought up to date.</summary>
        public static Material Water()
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(WaterPath);
            if (m == null)
            {
                Shader lit = Shader.Find("HDRP/Lit");
                if (lit == null) return null;
                m = new Material(lit) { name = "M_MudWater" };
                AssetDatabase.CreateAsset(m, WaterPath);
            }
            var mud = AssetDatabase.LoadAssetAtPath<Material>(MudPath);
            m.SetColor("_BaseColor", SlurryTint);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", SlurrySmoothness);
            m.SetFloat("_SmoothnessRemapMin", 0f);
            m.SetFloat("_SmoothnessRemapMax", SlurrySmoothness);
            m.SetFloat("_CoatMask", SlurryCoat);
            if (mud != null)
            {
                // The same photograph at the same size as the mud round it, so the puddle is that mud, wet.
                float scale = mud.GetTextureScale("_BaseColorMap").x * MudUvPerMetre;
                m.SetTexture("_BaseColorMap", mud.GetTexture("_BaseColorMap"));
                m.SetTexture("_NormalMap", mud.GetTexture("_NormalMap"));
                m.SetFloat("_NormalScale", SlurryNormal);
                m.SetTexture("_MaskMap", null);                    // one even wetness under the film: no dry patches showing
                foreach (string map in new[] { "_BaseColorMap", "_NormalMap" }) m.SetTextureScale(map, new Vector2(scale, scale));
            }
            // Opaque Lit with its relief and the wet film. Set here, not left to HaulerGlassMaterials.ValidateHdrp: in a
            // batch run HDRP's own validator is not found and that falls back to glass (transparent) keywords.
            m.SetFloat("_SurfaceType", 0f);
            m.SetFloat("_MaterialID", 1f);                           // standard
            foreach (string k in new[] { "_SURFACE_TYPE_TRANSPARENT", "_BLENDMODE_ALPHA", "_ENABLE_FOG_ON_TRANSPARENT", "_MASKMAP" }) m.DisableKeyword(k);
            foreach (string k in new[] { "_NORMALMAP", "_NORMALMAP_TANGENT_SPACE", "_MATERIAL_FEATURE_CLEAR_COAT" }) m.EnableKeyword(k);
            m.SetOverrideTag("RenderType", "");
            m.renderQueue = 2225;                                    // HDRP's opaque queue for a surface that takes decals, as the bog mud
            EditorUtility.SetDirty(m);
            return m;
        }
    }
}
