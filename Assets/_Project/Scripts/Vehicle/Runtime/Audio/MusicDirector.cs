using UnityEngine;
using UnityEngine.SceneManagement;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The score: three tracks in <c>Resources/Music</c>, chosen by where the player is and what they are doing.
    /// <list type="bullet">
    /// <item><c>hut_theme</c> on the main menu and in and around the hut by day (a seamless loop).</item>
    /// <item><c>drive_loop</c> once the local player has been on the move in a vehicle for a few seconds; it holds
    /// through short stops (a seamless loop).</item>
    /// <item><c>credits</c> once, from the start, when the end of the demo starts rolling its credits. It plays through
    /// the listener pause that <see cref="DemoEnding"/> sets.</item>
    /// </list>
    /// Out on foot, and at night (the hours of the strange things), there is no music, so the place and the dark can be
    /// heard. Tracks cross-fade. Made at run time and kept across scene loads, so the menu's music carries into the
    /// game. The files are mastered to −18 LUFS; <see cref="Level"/> sets how loud they sit under everything else.
    /// </summary>
    public sealed class MusicDirector : MonoBehaviour
    {
        /// <summary>Linear gain of the music at full (before the master volume).</summary>
        public static float Level = 0.55f;

        /// <summary>Hours of the game clock with music; outside them it is night and the music stays away.</summary>
        public const float DayStarts = 6f, DayEnds = 20.5f;
        /// <summary>How near the hut (metres) counts as at the hut.</summary>
        public const float HutRadius = 16f;
        /// <summary>Seconds on the move before the driving music comes in, and seconds stopped or out of the cab before it goes.</summary>
        public const float DriveIn = 4f, DriveOut = 20f;
        /// <summary>Speed (km/h) that counts as on the move.</summary>
        public const float MovingKmh = 4f;
        public const float FadeIn = 2.5f, FadeOut = 3.5f;

        private enum Track { None, Hut, Drive, Credits }
        private static readonly string[] Paths = { null, "Music/hut_theme", "Music/drive_loop", "Music/credits" };

        private readonly AudioSource[] _src = new AudioSource[2];
        private readonly Track[] _on = new Track[2];      // what each source is meant to play (None: fading away)
        private readonly Track[] _has = new Track[2];     // what each source holds, fading or not
        private readonly float[] _gain = new float[2];
        private int _front;
        private Track _want;
        private float _moving, _stopped = 999f, _look;
        private bool _driving, _creditsPlayed;
        private PlayerRig _rig;
        private Transform _hut;
        private TimeOfDay _clock;
        private bool _menu;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (FindFirstObjectByType<MusicDirector>() != null) return;
            var go = new GameObject("Music");
            DontDestroyOnLoad(go);
            go.AddComponent<MusicDirector>();
        }

        private void Awake()
        {
            for (int i = 0; i < 2; i++)
            {
                var s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                s.priority = 0;
                s.volume = 0f;
                s.bypassReverbZones = true;
                _src[i] = s;
            }
            SceneManager.sceneLoaded += OnLoaded;
        }

        private void OnDestroy() => SceneManager.sceneLoaded -= OnLoaded;

        private void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            _rig = null; _hut = null; _clock = null; _look = 0f;
            _driving = false; _moving = 0f; _stopped = 999f;
            if (!DemoEnding.Running) _creditsPlayed = false;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            Find(dt);
            _want = Choose(Time.deltaTime);

            // A new wanted track starts on the back source and becomes the front; no track lets the front fade away.
            if (_want != _on[_front])
            {
                if (_want == Track.None) _on[_front] = Track.None;
                else if (_has[_front] == _want && _src[_front].isPlaying) _on[_front] = _want;   // back before it faded away: carry on
                else Play(_want);
            }

            for (int i = 0; i < 2; i++)
            {
                bool front = i == _front && _on[i] != Track.None;
                float target = front ? 1f : 0f;
                float rate = front ? 1f / FadeIn : 1f / FadeOut;
                _gain[i] = Mathf.MoveTowards(_gain[i], target, rate * dt);
                AudioSource s = _src[i];
                s.volume = Level * _gain[i] * _gain[i];
                if (!front && _gain[i] <= 0f && s.isPlaying) { s.Stop(); s.clip = null; _on[i] = _has[i] = Track.None; }
            }
        }

        private void Play(Track t)
        {
            int back = 1 - _front;
            AudioClip clip = Resources.Load<AudioClip>(Paths[(int)t]);
            if (clip == null) { _on[_front] = Track.None; return; }
            AudioSource s = _src[back];
            s.Stop();
            s.clip = clip;
            s.loop = t != Track.Credits;
            s.ignoreListenerPause = t == Track.Credits;
            s.time = 0f;
            s.Play();
            _gain[back] = 0f;
            _on[back] = _has[back] = t;
            _front = back;
            if (t == Track.Credits) _creditsPlayed = true;
        }

        private void Find(float dt)
        {
            _look -= dt;
            if (_look > 0f) return;
            _look = 1f;
            _menu = FindFirstObjectByType<MainMenu>() != null;
            if (_rig == null) _rig = Local();
            if (_hut == null) { HutComforts h = FindFirstObjectByType<HutComforts>(); _hut = h != null ? h.transform : null; }
            if (_clock == null) _clock = FindFirstObjectByType<TimeOfDay>();
        }

        private Track Choose(float dt)
        {
            if (DemoEnding.Running)
            {
                // Only once the picture is black and the roll has begun (the fade before it turns the listener down).
                if (_creditsPlayed) return Track.Credits;                  // once; when it has finished the source is just silent
                return AudioListener.pause ? Track.Credits : Track.None;
            }
            if (_menu) return Track.Hut;
            if (_rig == null) return Track.None;

            // Driving: on the move for a while; it holds through stops at a junction or in the mud.
            VehicleController v = _rig.Seated ? _rig.Vehicle : null;
            bool moving = v != null && Mathf.Abs(v.SpeedKmh) > MovingKmh;
            _moving = moving ? _moving + dt : 0f;
            _stopped = moving ? 0f : _stopped + dt;
            if (!_driving && _moving >= DriveIn) _driving = true;
            if (_driving && (_stopped >= DriveOut || (!_rig.Seated && _stopped >= 2f))) _driving = false;

            bool day = _clock == null || (_clock.Hours >= DayStarts && _clock.Hours < DayEnds);
            if (!day) return Track.None;
            if (_driving) return Track.Drive;
            if (!_rig.Seated && _hut != null && (Eyes() - _hut.position).sqrMagnitude < HutRadius * HutRadius) return Track.Hut;
            return Track.None;
        }

        private Vector3 Eyes() => _rig.View != null ? _rig.View.transform.position : _rig.transform.position;

        private static PlayerRig Local()
        {
            if (PlayerCondition.Instance != null)
            {
                PlayerRig rig = PlayerCondition.Instance.GetComponentInParent<PlayerRig>();
                if (rig == null) rig = PlayerCondition.Instance.GetComponentInChildren<PlayerRig>();
                if (rig != null) return rig;
            }
            return FindFirstObjectByType<PlayerRig>();
        }
    }
}
