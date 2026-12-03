using System;
using UnityEditor;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// The FBX carries the instrument faces and plates with UVs and a material slot each (<c>face_dial_speed</c>,
    /// <c>plate_int_plate_gears</c> …) but not their pictures, so in Unity every dial was a blank disc. This gives
    /// each slot a lit material with its texture from <c>Art/Vehicles/Kamaz43114/Textures</c> (drawn by
    /// <c>tools/blender/kamaz_43114/make_dial_textures.py</c>); the same picture is the emissive map, so the
    /// instrument lighting shines through the print. Pointers get a fluorescent orange that the lighting also picks up.
    /// </summary>
    internal static class HaulerInteriorMaterials
    {
        public static void Apply(GameObject model, string textureDir, string materialDir)
        {
            int dials = 0, pointers = 0, icons = 0;
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                bool changed = false;
                bool pointer = r.name.StartsWith("needle_", StringComparison.Ordinal);
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string n = Clean(mats[i].name);
                    if (n.StartsWith("icon_", StringComparison.Ordinal))
                    {
                        // A tell-tale's symbol: faint grey through the dark lens until VehicleCabin lights it in its colour
                        Material m = Printed(n, textureDir, materialDir, true, new Color(0.16f, 0.16f, 0.16f));
                        if (m != null) { mats[i] = m; changed = true; icons++; }
                        continue;
                    }
                    string tex = n.StartsWith("face_dial_", StringComparison.Ordinal) ? "dial_" + n.Substring(10)
                               : n.StartsWith("plate_int_plate_", StringComparison.Ordinal) ? "plate_" + n.Substring(16) : null;
                    if (tex != null)
                    {
                        Material m = Printed(tex, textureDir, materialDir, tex.StartsWith("dial_", StringComparison.Ordinal));
                        if (m != null) { mats[i] = m; changed = true; dials++; }
                    }
                    else if (pointer && n != "int_knob")
                    {
                        mats[i] = Pointer(materialDir); changed = true; pointers++;      // the blade; the hub cap stays black
                    }
                }
                // Light-faced gauges have a black blade in the model: all blades on one colour reads as one set of instruments.
                if (pointer && mats.Length == 1 && Clean(mats[0].name) == "int_knob") { mats[0] = Pointer(materialDir); changed = true; pointers++; }
                if (changed) r.sharedMaterials = mats;
            }
            if (dials == 0) Debug.LogWarning("[breaker²] No instrument faces were textured: is " + textureDir + " there (Git LFS), and is this the hauler FBX?");
            else Debug.Log($"[breaker²] Instruments: {dials} printed faces and plates, {icons} tell-tale symbols, {pointers} pointers.");
        }

        private static string Clean(string name)
        {
            int p = name.IndexOf(" (", StringComparison.Ordinal);
            return p > 0 ? name.Substring(0, p) : name;
        }

        private static Material Printed(string texture, string textureDir, string materialDir, bool backlit, Color? tint = null)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>($"{textureDir}/{texture}.png");
            if (tex == null) return null;
            string path = $"{materialDir}/M_{texture}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool fresh = m == null;
            if (fresh) m = new Material(Shader.Find("HDRP/Lit")) { name = "M_" + texture };
            m.SetTexture("_BaseColorMap", tex);
            m.SetColor("_BaseColor", tint ?? Color.white);
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", 0.28f);                 // printed card behind glass, not gloss paint
            if (backlit)
            {
                m.SetTexture("_EmissiveColorMap", tex);       // the lamp behind lights the print, not the black
                m.SetColor("_EmissiveColor", Color.black);    // VehicleCabin drives it with the panel-light circuit
                m.SetFloat("_UseEmissiveIntensity", 0f);
                m.EnableKeyword("_EMISSIVE_COLOR_MAP");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            HaulerGlassMaterials.ValidateHdrp(m);
            if (fresh) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
            return m;
        }

        private static Material Pointer(string materialDir)
        {
            string path = $"{materialDir}/M_gauge_pointer.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = new Material(Shader.Find("HDRP/Lit")) { name = "M_gauge_pointer" };
            m.SetColor("_BaseColor", new Color(0.93f, 0.27f, 0.05f));
            m.SetFloat("_Metallic", 0f);
            m.SetFloat("_Smoothness", 0.35f);
            m.SetColor("_EmissiveColor", new Color(0.93f, 0.27f, 0.05f) * 0.6f);   // fluorescent paint: a little of its own glow
            m.SetFloat("_UseEmissiveIntensity", 0f);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            HaulerGlassMaterials.ValidateHdrp(m);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
