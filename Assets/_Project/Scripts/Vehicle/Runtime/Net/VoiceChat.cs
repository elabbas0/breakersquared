using Breaker.Core;
using Breaker.Vehicle;
using UnityEngine;

namespace Breaker.Net
{
    /// <summary>
    /// Talking to the other player. Two ways, one pipeline:
    /// <para><b>Up close</b> you simply talk: within earshot (about 18 m) your voice is sent whenever you speak,
    /// and is heard coming from where you stand.</para>
    /// <para><b>The walkie-talkie</b> (hold the walkie key) carries a few kilometres with a clear line and much
    /// less through a hill. What arrives has been through the radio (<see cref="RadioDsp"/>): narrow, a little
    /// coarse, and breaking up as the signal goes (<see cref="SignalModel"/>).</para>
    /// Speech is sent as it is spoken, 8000 samples a second squeezed to a byte each, unreliably: a lost packet is
    /// a missing tenth of a second, which on a radio is as it should be. Lives on the session; does nothing alone.
    /// </summary>
    public sealed class VoiceChat : MonoBehaviour
    {
        public const int Rate = 8000;
        [Tooltip("How far a spoken voice carries (m).")]
        public float Earshot = 18f;
        [Tooltip("How far the walkie-talkie reaches over open ground (m).")]
        public float WalkieReach = 2600f;
        [Tooltip("How loud the microphone has to be before speech is sent up close (0..1).")]
        public float Gate = 0.018f;

        /// <summary>This player is sending on the walkie now.</summary>
        public bool Transmitting { get; private set; }
        /// <summary>The other player is being heard on the walkie now.</summary>
        public bool Receiving => Time.unscaledTime < _heardUntil && _lastChannel == 1;

        private NetSession _session;
        private AudioClip _mic;
        private string _device;
        private int _micAt;
        private readonly float[] _grab = new float[Rate];
        private readonly byte[] _packet = new byte[640];

        private AudioSource _speaker;
        private readonly float[] _ring = new float[Rate * 2];
        private int _write, _read, _held;
        private readonly object _gate = new object();
        private RadioDsp _radio;
        private readonly float[] _block = new float[2048];
        private volatile float _quality = 1f;
        private volatile int _lastChannel;
        private float _heardUntil, _qualityIn;

        private void Awake()
        {
            _session = GetComponent<NetSession>();
            _radio = new RadioDsp(Rate, 3);
            var go = new GameObject("VoiceSpeaker");
            go.transform.SetParent(transform, false);
            _speaker = go.AddComponent<AudioSource>();
            _speaker.clip = AudioClip.Create("voice", Rate, 1, Rate, true, Read);
            _speaker.loop = true;
            _speaker.playOnAwake = false;
            _speaker.dopplerLevel = 0f;
            _speaker.minDistance = 2f;
            _speaker.maxDistance = 30f;
            _speaker.rolloffMode = AudioRolloffMode.Linear;
        }

        private void OnDisable()
        {
            StopMic();
        }

        private void StopMic()
        {
            if (_mic != null) Microphone.End(_device);
            _mic = null;
        }

        /// <summary>The speaker asks for the next samples: what has arrived, through the radio if it came by radio; silence if nothing has.</summary>
        private void Read(float[] data)
        {
            int n = data.Length;
            lock (_gate)
            {
                for (int i = 0; i < n; i++)
                {
                    if (_held > 0) { data[i] = _ring[_read]; _read = (_read + 1) % _ring.Length; _held--; }
                    else data[i] = 0f;
                }
            }
            if (_lastChannel != 1) return;
            for (int at = 0; at < n; at += _block.Length)
            {
                int count = Mathf.Min(_block.Length, n - at);
                System.Array.Copy(data, at, _block, 0, count);
                _radio.Process(_block, count, _quality);
                System.Array.Copy(_block, 0, data, at, count);
            }
        }

        /// <summary>Speech from the other player (called by the session).</summary>
        public void Receive(ref NetReader r)
        {
            int channel = r.Byte(), count = r.UShort();
            if (r.Bad || count <= 0 || count > _packet.Length) return;
            lock (_gate)
            {
                for (int i = 0; i < count; i++)
                {
                    float s = RadioDsp.Decode(r.Byte());
                    if (_held >= _ring.Length) { _read = (_read + 1) % _ring.Length; _held--; }       // far behind: drop the oldest
                    _ring[_write] = s;
                    _write = (_write + 1) % _ring.Length;
                    _held++;
                }
            }
            _lastChannel = channel;
            _heardUntil = Time.unscaledTime + 0.4f;
        }

        private void Update()
        {
            if (_session == null || !_session.Online || Microphone.devices.Length == 0)
            {
                StopMic();
                Transmitting = false;
                if (_speaker.isPlaying) _speaker.Stop();
                return;
            }
            if (!_speaker.isPlaying) _speaker.Play();

            // Where the other player is decides how they are heard and whether a spoken voice reaches them.
            Vector3 me = _session.Player != null ? _session.Player.transform.position : transform.position, them = _session.PeerPosition;
            float apart = Vector3.Distance(me, them);
            _speaker.transform.position = them + Vector3.up * 1.6f;
            _speaker.spatialBlend = _lastChannel == 1 ? 0f : 1f;
            _qualityIn -= Time.unscaledDeltaTime;
            if (_qualityIn <= 0f)
            {
                _qualityIn = 0.4f;
                bool blocked = Physics.Linecast(me + Vector3.up * 2f, them + Vector3.up * 2f, ~(1 << 2), QueryTriggerInteraction.Ignore);
                _quality = SignalModel.Strength(apart, WalkieReach, blocked, 0.35f) * 1.25f;
            }

            if (_mic == null)
            {
                _device = Microphone.devices[0];
                _mic = Microphone.Start(_device, true, 1, Rate);
                _micAt = 0;
                return;
            }
            int now = Microphone.GetPosition(_device), total = _mic.samples;
            int fresh = (now - _micAt + total) % total;
            if (fresh < 320) return;                       // send in pieces of at least a twenty-fifth of a second
            fresh = Mathf.Min(fresh, _packet.Length);
            // The recording goes round and round: take the new part, in two pieces if it runs over the end.
            int first = Mathf.Min(fresh, total - _micAt);
            var piece = new float[first];
            _mic.GetData(piece, _micAt);
            System.Array.Copy(piece, 0, _grab, 0, first);
            if (first < fresh)
            {
                var rest = new float[fresh - first];
                _mic.GetData(rest, 0);
                System.Array.Copy(rest, 0, _grab, first, fresh - first);
            }
            _micAt = (_micAt + fresh) % total;

            bool walkie = Controls.Walkie.Down;
            Transmitting = walkie;
            float sum = 0f;
            for (int i = 0; i < fresh; i++) sum += _grab[i] * _grab[i];
            bool speaking = Mathf.Sqrt(sum / fresh) > Gate;
            if (!walkie && !(speaking && apart < Earshot)) return;
            for (int i = 0; i < fresh; i++) _packet[i] = RadioDsp.Encode(_grab[i] * 2.2f);
            _session.SendVoice((byte)(walkie ? 1 : 0), _packet, fresh);
        }
    }
}
