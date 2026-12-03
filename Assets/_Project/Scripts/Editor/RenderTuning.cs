using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Breaker.EditorTools
{
    /// <summary>
    /// The render settings the game ships with, written into each quality level's HDRP asset (editor remote
    /// <c>render-settings</c>, or Breaker ▸ Apply Render Settings). Every level may render below the window's resolution
    /// and is brought back up by STP, which also takes the jagged edges off; the scale itself is chosen at run time by
    /// <c>GameSettings</c>. Lower levels drop the costs the measurements showed are worth the least to the picture.
    /// </summary>
    public static class RenderTuning
    {
        [MenuItem("Breaker/Apply Render Settings")]
        private static void Menu() => Debug.Log(Apply());

        public static string Apply()
        {
            var sb = new StringBuilder("ok");
            foreach (string guid in AssetDatabase.FindAssets("t:HDRenderPipelineAsset", new[] { "Assets/Settings" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(path);
                if (asset == null) continue;
                var so = new SerializedObject(asset);
                SerializedProperty dyn = so.FindProperty("m_RenderPipelineSettings.dynamicResolutionSettings");
                if (dyn == null) { sb.Append($" | {path}: no dynamic resolution settings"); continue; }
                dyn.FindPropertyRelative("enabled").boolValue = true;
                dyn.FindPropertyRelative("useMipBias").boolValue = true;
                dyn.FindPropertyRelative("minPercentage").floatValue = 50f;
                dyn.FindPropertyRelative("maxPercentage").floatValue = 100f;
                dyn.FindPropertyRelative("forceResolution").boolValue = false;
                dyn.FindPropertyRelative("dynResType").enumValueIndex = (int)DynamicResolutionType.Software;        // "hardware" did nothing on integrated Intel graphics; STP runs in software anyway
                SerializedProperty ups = dyn.FindPropertyRelative("advancedUpscalersByPriority");
                if (ups != null && ups.isArray)
                {
                    ups.arraySize = 1;
                    ups.GetArrayElementAtIndex(0).intValue = (int)AdvancedUpscalers.STP;
                }
                // Screen-space reflections (wet paint, glass, puddles) only where there is room for them: High Fidelity.
                bool ssr = asset.name.Contains("High Fidelity");
                SerializedProperty ssrProp = so.FindProperty("m_RenderPipelineSettings.supportSSR");
                if (ssrProp != null) ssrProp.boolValue = ssr;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(asset);
                sb.Append($" | {asset.name}: dynamic resolution 50–100 %, STP, SSR {(ssr ? "on" : "off")}");
            }
            PlayerSettings.enableFrameTimingStats = true;
            AssetDatabase.SaveAssets();
            return sb.ToString();
        }
    }
}
