using System;
using System.Collections.Generic;
using Breaker.Net;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The recorded voices: every spoken line's key and its clip, plus how the voices are played. One asset,
    /// <c>Resources/Voice/VoiceLines</c>, filled from <c>Assets/_Project/Audio/Voice/</c> by the batch method
    /// <c>Breaker.EditorTools.VoiceLinesBuilder.Build</c> (the key is the clip's file name). A line with no clip still
    /// shows its subtitle. The driver's lines have a woman's take under <c>&lt;key&gt;.f</c>, chosen by
    /// <see cref="GameSettings.DriverVoice"/>. Spec: design/quick-specs/voice-lines-2026-12-07.md.
    /// </summary>
    [CreateAssetMenu(menuName = "Breaker/Voice Lines")]
    public sealed class VoiceLines : ScriptableObject
    {
        /// <summary>One recorded line.</summary>
        [Serializable]
        public struct Entry
        {
            public string Key;
            public AudioClip Clip;
        }

        public List<Entry> Lines = new List<Entry>();

        [Tooltip("Volume of the driver's own voice (0..1), before the master volume.")]
        [Range(0f, 1f)] public float DriverVolume = 0.85f;
        [Tooltip("Volume of a recorded voice in the phone's earpiece (0..1), before the master volume.")]
        [Range(0f, 1f)] public float PhoneVolume = 0.8f;
        [Tooltip("The phone's band: frequencies below this are cut from a recorded voice on a call (Hz).")]
        public float PhoneHighPass = 300f;
        [Tooltip("The phone's band: frequencies above this are cut from a recorded voice on a call (Hz).")]
        public float PhoneLowPass = 3400f;
        [Tooltip("Seconds of quiet after a recorded line on a call before the next one.")]
        public float PhoneGap = 0.25f;
        [Tooltip("Seconds a subtitle stays after its clip has finished.")]
        public float SubtitleAfter = 0.3f;

        private static VoiceLines _table;
        private static bool _looked;
        private Dictionary<string, AudioClip> _byKey;

        /// <summary>The table, or null if the build has none.</summary>
        public static VoiceLines Table
        {
            get
            {
                if (!_looked) { _looked = true; _table = Resources.Load<VoiceLines>("Voice/VoiceLines"); }
                return _table;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Forget() { _table = null; _looked = false; }

        /// <summary>The clip recorded for <paramref name="key"/>, or null.</summary>
        public static AudioClip Clip(string key)
        {
            VoiceLines t = Table;
            if (t == null || string.IsNullOrEmpty(key)) return null;
            if (t._byKey == null)
            {
                t._byKey = new Dictionary<string, AudioClip>(t.Lines.Count);
                foreach (Entry e in t.Lines) if (!string.IsNullOrEmpty(e.Key) && e.Clip != null) t._byKey[e.Key] = e.Clip;
            }
            return t._byKey.TryGetValue(key, out AudioClip clip) ? clip : null;
        }

        /// <summary>The driver's clip for <paramref name="key"/> in the voice this player chose (the woman's falls back to the man's).</summary>
        public static AudioClip DriverClip(string key) =>
            GameSettings.DriverVoice == 1 ? Clip(key + ".f") ?? Clip(key) : Clip(key);

        /// <summary>What a line says on screen: its translation if there is one, else the English given.</summary>
        public static string Words(string key, string english) => MenuUi.Has(key) ? MenuUi.T(key) : english;

        /// <summary>Note in the log whether a line spoke (so a build's log shows which lines have voices).</summary>
        public static void Log(string key, AudioClip clip) =>
            Debug.Log(clip != null ? $"[voice] {key} clip {clip.length:0.00}s" : $"[voice] {key} no clip");
    }

    /// <summary>
    /// The driver's own voice: their remarks to themselves, said with their subtitle. One line at a time; a new one
    /// stops the one before, as a new subtitle replaces the old. Unfiltered and close, on a voice of its own.
    /// </summary>
    public static class DriverVoice
    {
        private static AudioSource _source;
        private static int _last = -1;

        /// <summary>Say a line: its subtitle, and its clip if it has one. <paramref name="seconds"/> is the least the subtitle stays.</summary>
        public static void Say(string key, string english, float seconds = 3.5f)
        {
            AudioClip clip = VoiceLines.DriverClip(key);
            VoiceLines.Log(key, clip);
            if (clip != null)
            {
                AudioSource s = Source();
                s.Stop();
                s.clip = clip;
                s.volume = VoiceLines.Table.DriverVolume;
                s.Play();
                seconds = Mathf.Max(seconds, clip.length + VoiceLines.Table.SubtitleAfter);
            }
            Subtitle.Say(VoiceLines.Words(key, english), seconds);
        }

        /// <summary>One of several ways of saying the same thing (key, English), never the same one twice running.</summary>
        public static void SayOneOf((string key, string english)[] lines, float seconds = 3.5f)
        {
            if (lines == null || lines.Length == 0) return;
            int pick = UnityEngine.Random.Range(0, lines.Length);
            if (pick == _last && lines.Length > 1) pick = (pick + 1) % lines.Length;
            _last = pick;
            Say(lines[pick].key, lines[pick].english, seconds);
        }

        private static AudioSource Source()
        {
            if (_source != null) return _source;
            var go = new GameObject("DriverVoice");
            UnityEngine.Object.DontDestroyOnLoad(go);
            _source = go.AddComponent<AudioSource>();
            _source.playOnAwake = false;
            _source.spatialBlend = 0f;
            _source.priority = 32;
            return _source;
        }
    }
}
