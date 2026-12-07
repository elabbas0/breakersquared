using System.IO;
using System.Linq;
using Breaker.Vehicle;
using UnityEditor;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// Fills the voice table (<see cref="VoiceLines"/>, <c>Assets/_Project/Resources/Voice/VoiceLines.asset</c>) from the
    /// clips under <c>Assets/_Project/Audio/Voice/</c>: a clip's file name is its line's key. Sets every clip's import to
    /// mono Vorbis, decompressed on load. Keeps the table's other settings. Run it again after adding or redoing a clip:
    /// <c>-batchmode -quit -executeMethod Breaker.EditorTools.VoiceLinesBuilder.Build</c>.
    /// Spec: design/quick-specs/voice-lines-2026-12-07.md.
    /// </summary>
    public static class VoiceLinesBuilder
    {
        private const string Clips = "Assets/_Project/Audio/Voice";
        private const string TablePath = "Assets/_Project/Resources/Voice/VoiceLines.asset";

        /// <summary>Set the clips' import settings and write the table. Exits 0 in batch mode when done.</summary>
        [MenuItem("Breaker/Voice/Build Voice Table")]
        public static void Build()
        {
            int clips = Fill();
            Debug.Log($"[breaker²] Voice table: {clips} clips in {TablePath}");
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>Does the work; returns how many clips the table holds.</summary>
        public static int Fill()
        {
            AssetDatabase.Refresh();
            string[] guids = AssetDatabase.IsValidFolder(Clips) ? AssetDatabase.FindAssets("t:AudioClip", new[] { Clips }) : new string[0];
            var paths = guids.Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p, System.StringComparer.Ordinal).ToList();

            foreach (string path in paths)
            {
                if (!(AssetImporter.GetAtPath(path) is AudioImporter importer)) continue;
                AudioImporterSampleSettings s = importer.defaultSampleSettings;
                bool changed = !importer.forceToMono || importer.loadInBackground
                    || s.loadType != AudioClipLoadType.DecompressOnLoad || s.compressionFormat != AudioCompressionFormat.Vorbis
                    || !Mathf.Approximately(s.quality, 0.5f) || s.sampleRateSetting != AudioSampleRateSetting.PreserveSampleRate;
                if (!changed) continue;
                importer.forceToMono = true;
                importer.loadInBackground = false;
                s.loadType = AudioClipLoadType.DecompressOnLoad;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = 0.5f;
                s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
                importer.defaultSampleSettings = s;
                importer.SaveAndReimport();
            }

            Directory.CreateDirectory(Path.GetDirectoryName(TablePath));
            var table = AssetDatabase.LoadAssetAtPath<VoiceLines>(TablePath);
            if (table == null)
            {
                table = ScriptableObject.CreateInstance<VoiceLines>();
                AssetDatabase.CreateAsset(table, TablePath);
            }
            table.Lines.Clear();
            foreach (string path in paths)
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null) table.Lines.Add(new VoiceLines.Entry { Key = Path.GetFileNameWithoutExtension(path), Clip = clip });
            }
            EditorUtility.SetDirty(table);
            AssetDatabase.SaveAssets();
            return table.Lines.Count;
        }
    }
}
