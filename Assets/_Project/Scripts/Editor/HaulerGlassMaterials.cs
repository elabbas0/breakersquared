using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// The FBX carries Blender "transmission" materials, which Unity imports as opaque HDRP/Lit: the glass hid the
    /// lamp reflectors, bulbs and the cab interior. This swaps every glass material for a real HDRP transparent
    /// material and gives the filament material an emissive slot the lamp electrics can drive.
    /// </summary>
    internal static class HaulerGlassMaterials
    {
        private struct Glass { public string Name; public Color Tint; public float Alpha; }

        private static readonly Glass[] GlassList =
        {
            new Glass { Name = "glass",            Tint = new Color(0.62f, 0.78f, 0.74f), Alpha = 0.18f },
            new Glass { Name = "lamp_glass_clear", Tint = new Color(0.96f, 0.96f, 0.94f), Alpha = 0.12f },
            new Glass { Name = "lamp_glass_amber", Tint = new Color(0.95f, 0.40f, 0.03f), Alpha = 0.45f },
            new Glass { Name = "lamp_glass_red",   Tint = new Color(0.70f, 0.03f, 0.02f), Alpha = 0.55f },
            new Glass { Name = "lamp_bulb_glass",  Tint = new Color(0.95f, 0.95f, 0.95f), Alpha = 0.10f },
        };

        public static void Apply(GameObject model, string materialDir)
        {
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string n = Clean(mats[i].name);
                    foreach (Glass g in GlassList)
                    {
                        if (n != g.Name) continue;
                        mats[i] = GlassMaterial(g, materialDir);
                        changed = true;
                        break;
                    }
                    if (n == "lamp_filament") { mats[i] = FilamentMaterial(mats[i], materialDir); changed = true; }
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        // Unity names material instances "name (Instance)" in some import modes.
        private static string Clean(string name)
        {
            int p = name.IndexOf(" (", StringComparison.Ordinal);
            return p > 0 ? name.Substring(0, p) : name;
        }

        private static Material GlassMaterial(Glass g, string dir)
        {
            string path = $"{dir}/M_{g.Name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("HDRP/Lit")) { name = "M_" + g.Name };
            Color c = g.Tint; c.a = g.Alpha;
            m.SetColor("_BaseColor", c);
            m.SetFloat("_Smoothness", 0.96f);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_SurfaceType", 1f);          // transparent
            m.SetFloat("_BlendMode", 0f);            // alpha
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_TransparentZWrite", 0f);
            m.SetFloat("_DoubleSidedEnable", 1f);
            m.SetFloat("_CullMode", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = 3000;
            ValidateHdrp(m);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        private static Material FilamentMaterial(Material source, string dir)
        {
            string path = $"{dir}/M_lamp_filament.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("HDRP/Lit")) { name = "M_lamp_filament" };
            m.SetColor("_BaseColor", new Color(0.85f, 0.80f, 0.70f));
            m.SetFloat("_Smoothness", 0.35f);
            m.SetFloat("_UseEmissiveIntensity", 1f);
            m.SetColor("_EmissiveColorLDR", new Color(1f, 0.70f, 0.38f));
            m.SetFloat("_EmissiveIntensity", 0f);
            m.SetColor("_EmissiveColor", Color.black);
            m.EnableKeyword("_EMISSIVE_COLOR");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            ValidateHdrp(m);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        // HDMaterial.ValidateMaterial sets every keyword and pass for the chosen surface type; reflection avoids
        // a hard assembly reference to the HDRP editor package.
        internal static void ValidateHdrp(Material m)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = a.GetType("UnityEditor.Rendering.HighDefinition.HDMaterial");
                MethodInfo mi = t?.GetMethod("ValidateMaterial", BindingFlags.Public | BindingFlags.Static);
                if (mi == null) continue;
                mi.Invoke(null, new object[] { m });
                return;
            }
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.EnableKeyword("_BLENDMODE_ALPHA");
            m.EnableKeyword("_ENABLE_FOG_ON_TRANSPARENT");
        }
    }
}
