using UnityEditor;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// What the phone in the hand needs from the editor: the material of its screen. The handset is made at run
    /// time, but a screen that is lit from behind needs a variant of the lit shader that a built game only carries
    /// if some saved material asks for it, so that material is saved here, under Resources, and the handset copies it.
    /// </summary>
    public static class PhoneAssets
    {
        private const string Folder = "Assets/Resources/Phone", Path = Folder + "/PhoneScreen.mat";

        public static void Ensure()
        {
            if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets/Resources", "Phone");
            var m = AssetDatabase.LoadAssetAtPath<Material>(Path);
            if (m == null)
            {
                m = new Material(Shader.Find("HDRP/Lit")) { name = "PhoneScreen" };
                AssetDatabase.CreateAsset(m, Path);
            }
            // In daylight the dots are read by the light that falls on them; in the dark by the lamp behind them,
            // which is as bright on the screen at midnight as at noon (the camera's exposure is not applied to it).
            m.SetColor("_BaseColor", new Color(0.62f, 0.62f, 0.62f));
            m.SetFloat("_Smoothness", 0.72f);
            m.SetFloat("_Metallic", 0f);
            m.SetTexture("_EmissiveColorMap", Texture2D.whiteTexture);
            m.SetColor("_EmissiveColor", new Color(0.42f, 0.42f, 0.42f));
            m.SetColor("_EmissiveColorLDR", new Color(0.42f, 0.42f, 0.42f));
            m.SetFloat("_UseEmissiveIntensity", 0f);
            m.SetFloat("_AlbedoAffectEmissive", 0f);
            m.SetFloat("_EmissiveExposureWeight", 0f);
            HaulerGlassMaterials.ValidateHdrp(m);
            EditorUtility.SetDirty(m);
        }
    }
}
