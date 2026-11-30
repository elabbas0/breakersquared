using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Rubber sliding on a hard road. There is no recording that follows a slide as it builds and lets go, so the
    /// sound is made as it plays: broad noise with a soft hump in it, shuddering as the rubber catches and lets go.
    /// A heavy truck tyre scrubs and growls; it does not sing like a car's.
    /// <para>Sits on an AudioSource playing <see cref="Carrier"/> (a clip of ones), so that Unity's own distance and
    /// direction still shape it: the filter multiplies what the source was about to play. Loudness is the source's
    /// volume, which <see cref="VehicleAudio"/> sets like any other voice.</para>
    /// </summary>
    public sealed class TyreSqueal : MonoBehaviour
    {
        /// <summary>How fast the tread is sliding over the road (m/s).</summary>
        [System.NonSerialized] public float Slide;
        [Tooltip("Where the hump of the scrub lies at a slow slide and at a fast one (Hz).")]
        public Vector2 Pitch = new Vector2(520f, 900f);

        private static AudioClip _carrier;
        private float _rate = 48000f, _f;
        private uint _seed = 0x1234ABCDu;

        /// <summary>A clip that is all ones: something for a made sound to be multiplied into.</summary>
        public static AudioClip Carrier()
        {
            if (_carrier != null) return _carrier;
            var ones = new float[4096];
            for (int i = 0; i < ones.Length; i++) ones[i] = 1f;
            _carrier = AudioClip.Create("carrier", ones.Length, 1, 44100, false);
            _carrier.SetData(ones, 0);
            _carrier.hideFlags = HideFlags.HideAndDontSave;
            return _carrier;
        }

        private static AudioClip _recorded;
        private static bool _looked;

        /// <summary>
        /// A loop of real tyres sliding, cut from the recording in Resources/Audio/tyre_skid (null if it is not there):
        /// the three seconds of it that are loudest and steadiest, with the end folded into the start so that it
        /// goes round without a join.
        /// </summary>
        public static AudioClip Recorded()
        {
            if (_looked) return _recorded;
            _looked = true;
            AudioClip source = Resources.Load<AudioClip>("Audio/tyre_skid");
            if (source == null || source.samples < source.frequency * 4) return null;
            int ch = source.channels, rate = source.frequency, n = source.samples;
            var raw = new float[n * ch];
            if (!source.GetData(raw, 0)) return null;
            var mono = new float[n];
            for (int i = 0; i < n; i++) { float v = 0f; for (int c = 0; c < ch; c++) v += raw[i * ch + c]; mono[i] = v / ch; }
            // Loudness in twentieths of a second, then the stretch where it is highest and wavers least.
            int hop = rate / 20, frames = n / hop, span = 64, fold = rate / 3;
            if (frames <= span + 8) return null;
            var loud = new float[frames];
            for (int f = 0; f < frames; f++) { double sq = 0; for (int i = 0; i < hop; i++) { float v = mono[f * hop + i]; sq += v * v; } loud[f] = Mathf.Sqrt((float)(sq / hop)); }
            int best = 0;
            float bestScore = float.MinValue;
            for (int f = 0; f + span + 8 < frames; f++)
            {
                float mean = 0f, dev = 0f;
                for (int k = 0; k < span; k++) mean += loud[f + k];
                mean /= span;
                for (int k = 0; k < span; k++) dev += (loud[f + k] - mean) * (loud[f + k] - mean);
                float score = mean - 2.5f * Mathf.Sqrt(dev / span);
                if (score > bestScore) { bestScore = score; best = f; }
            }
            int start = best * hop, length = span * hop - fold;
            if (start + length + fold > n) return null;
            var loop = new float[length];
            double sum = 0;
            for (int i = 0; i < length; i++)
            {
                float v = mono[start + i];
                if (i < fold)
                {
                    // The tail that would have followed the end is laid under the start, fading out as the start fades in.
                    float t = i / (float)fold;
                    v = v * Mathf.Sin(t * Mathf.PI * 0.5f) + mono[start + length + i] * Mathf.Cos(t * Mathf.PI * 0.5f);
                }
                loop[i] = v;
                sum += v * v;
            }
            float gain = 0.3f / Mathf.Max(1e-4f, Mathf.Sqrt((float)(sum / length)));
            for (int i = 0; i < length; i++) loop[i] = Mathf.Clamp(loop[i] * gain, -1f, 1f);
            _recorded = AudioClip.Create("tyre_skid_loop", length, 1, rate, false);
            _recorded.SetData(loop, 0);
            _recorded.hideFlags = HideFlags.HideAndDontSave;
            Resources.UnloadAsset(source);
            return _recorded;
        }

        private void Awake()
        {
            _rate = Mathf.Max(8000f, AudioSettings.outputSampleRate);
            _f = Pitch.x;
        }

        private float White()
        {
            _seed ^= _seed << 13; _seed ^= _seed >> 17; _seed ^= _seed << 5;
            return (_seed & 0xFFFFFF) / 8388608f - 1f;
        }

        private float _hp, _lp, _bandLow, _band, _rough, _roughSlow;

        private void OnAudioFilterRead(float[] data, int channels)
        {
            // A heavy tyre dragged across a road does not sing: it scrubs. Broad noise from a few hundred hertz up to
            // a couple of thousand, a soft hump where the tread blocks chatter, and the whole of it shuddering as the
            // rubber catches and lets go many times a second.
            float want = Mathf.Lerp(Pitch.x, Pitch.y, Mathf.Clamp01((Slide - 1f) / 11f));
            float shudder = Mathf.Lerp(0.0030f, 0.0075f, Mathf.Clamp01(Slide / 10f));        // catches faster the faster it slides
            for (int i = 0; i < data.Length; i += channels)
            {
                float n = White();
                _f += (want - _f) * 0.001f;
                // Take off the rumble below and the hiss above.
                _hp += (n - _hp) * 0.045f;
                float body = n - _hp;
                _lp += (body - _lp) * 0.30f;
                // The hump: a wide band, nothing like a ringing note.
                float w = 2f * Mathf.Sin(Mathf.PI * _f / _rate);
                _bandLow += w * _band;
                float high = _lp - _bandLow - 0.9f * _band;
                _band += w * high;
                // Stick and slip.
                _rough += (n - _rough) * shudder;
                _roughSlow += (Mathf.Abs(_rough) - _roughSlow) * 0.0008f;
                float grab = Mathf.Clamp01(0.45f + Mathf.Abs(_rough) / Mathf.Max(1e-4f, _roughSlow) * 0.4f);
                float s = (_lp * 0.55f + _band * 0.5f) * grab * 1.1f;
                s = s > 1f ? 1f : s < -1f ? -1f : s;
                for (int c = 0; c < channels; c++) data[i + c] *= s;
            }
        }
    }
}
