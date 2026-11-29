using System;
using System.IO;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// An engine played through FMOD from the bank sound banks: the mod's own events, mixed by its author, driven
    /// by engine speed and load (parameters <c>rpm</c> 0..100, <c>load</c> 0..1, <c>loadswitch</c> −1..1, <c>speed</c>,
    /// <c>climb</c>). Each engine is a folder under <c>event:/ground/engines</c> (kamaz, scania_v8, fiat_8144 …) with
    /// an outside and an inside loop and start and stop one-shots for both.
    /// <para>Needs the FMOD for Unity package (the code is compiled out without it) and the banks in
    /// <c>StreamingAssets/bank</c>: masterbank, masterbank.strings, masterbank.assets, tanks_engines and
    /// tanks_engines.assets. With either missing <see cref="Open"/> returns false and the caller keeps its own loops.</para>
    /// This runs its own FMOD Studio system, apart from the package's RuntimeManager: nothing has to be set up in the
    /// FMOD settings, and no FMOD Studio project is needed.
    /// </summary>
    public sealed class FmodEngineVoice
    {
        public bool Active { get; private set; }

#if BREAKER_FMOD
        private FMOD.Studio.EventInstance _outside, _inside;
        private string _set = "";
        private bool _playing;

        public bool Open(string set)
        {
            Close();
            if (string.IsNullOrEmpty(set) || !FmodHost.Ready) return false;
            _set = set;
            if (!FmodHost.TryCreate($"event:/ground/engines/{set}/engine", out _outside))
            {
                Debug.LogWarning($"[breaker²] FMOD: no engine events for '{set}' in the bank bank; using the loop clips.");
                return false;
            }
            FmodHost.TryCreate($"event:/ground/engines/{set}/engine_interior", out _inside);
            Active = true;
            return true;
        }

        /// <summary>The engine has caught (true) or stopped (false).</summary>
        public void Running(bool running, Vector3 at, float inside, float volume)
        {
            if (!Active) return;
            Shot(running ? "engine_start" : "engine_stop", at, volume * (1f - inside));
            Shot(running ? "engine_start_interior" : "engine_stop_interior", at, volume * inside);
            if (running == _playing) return;
            _playing = running;
            if (running)
            {
                _outside.start();
                if (_inside.isValid()) _inside.start();
            }
            else
            {
                _outside.stop(FMOD.Studio.STOP_MODE.ALLOWFADEOUT);
                if (_inside.isValid()) _inside.stop(FMOD.Studio.STOP_MODE.ALLOWFADEOUT);
            }
        }

        private void Shot(string name, Vector3 at, float volume)
        {
            if (volume < 0.05f || !FmodHost.TryCreate($"event:/ground/engines/{_set}/{name}", out FMOD.Studio.EventInstance one)) return;
            one.set3DAttributes(FmodHost.At(at, Vector3.zero, Vector3.forward, Vector3.up));
            one.setVolume(volume);
            one.start();
            one.release();                      // plays out, then frees itself
        }

        /// <summary>Once a frame while the engine runs.</summary>
        public void Set(Transform truck, Vector3 at, Vector3 velocity, float rpmPercent, float load, float loadSwitch, float speedKmh, float climb, float inside, float volume)
        {
            if (!Active) return;
            if (!_playing) Running(true, at, inside, 0f);         // already running when the scene started: no start sound
            FMOD.ATTRIBUTES_3D where = FmodHost.At(at, velocity, truck.forward, truck.up);
            Apply(_outside, where, rpmPercent, load, loadSwitch, speedKmh, climb, volume * (_inside.isValid() ? 1f - inside : 1f));
            if (_inside.isValid()) Apply(_inside, where, rpmPercent, load, loadSwitch, speedKmh, climb, volume * inside);
        }

        private static void Apply(FMOD.Studio.EventInstance e, FMOD.ATTRIBUTES_3D where, float rpm, float load, float loadSwitch, float speed, float climb, float volume)
        {
            e.set3DAttributes(where);
            e.setVolume(Mathf.Max(0f, volume));
            // Parameters an event does not have are refused and ignored.
            e.setParameterByName("rpm", rpm);
            e.setParameterByName("rpm_result", rpm);
            e.setParameterByName("rpm_result_kamaz", rpm);
            e.setParameterByName("load", load);
            e.setParameterByName("loadswitch", loadSwitch);
            e.setParameterByName("speed", speed);
            e.setParameterByName("climb", climb);
        }

        public void Close()
        {
            if (Active)
            {
                _outside.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
                _outside.release();
                if (_inside.isValid()) { _inside.stop(FMOD.Studio.STOP_MODE.IMMEDIATE); _inside.release(); }
            }
            Active = false;
            _playing = false;
        }
#else
        public bool Open(string set) => false;
        public void Running(bool running, Vector3 at, float inside, float volume) { }
        public void Set(Transform truck, Vector3 at, Vector3 velocity, float rpmPercent, float load, float loadSwitch, float speedKmh, float climb, float inside, float volume) { }
        public void Close() { }
#endif
    }

#if BREAKER_FMOD
    /// <summary>One FMOD Studio system for the game, with the bank banks loaded, kept in step with the listener.</summary>
    internal static class FmodHost
    {
        private static FMOD.Studio.System _system;
        private static bool _tried, _ready;
        private static readonly string[] Banks = { "masterbank.bank", "masterbank.strings.bank", "masterbank.assets.bank", "tanks_engines.assets.bank", "tanks_engines.bank" };

        public static bool Ready
        {
            get
            {
                if (!_tried) Start();
                return _ready;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset() { _tried = false; _ready = false; }

        private static void Start()
        {
            _tried = true;
            string dir = Path.Combine(Application.streamingAssetsPath, "bank");
            foreach (string bank in Banks)
                if (!File.Exists(Path.Combine(dir, bank)))
                {
                    Debug.Log($"[breaker²] FMOD: {bank} is not in {dir}; engines play from the loop clips.");
                    return;
                }
            try
            {
                if (FMOD.Studio.System.create(out _system) != FMOD.RESULT.OK) return;
                FMOD.RESULT r = _system.initialize(128, FMOD.Studio.INITFLAGS.NORMAL, FMOD.INITFLAGS.NORMAL, IntPtr.Zero);
                if (r != FMOD.RESULT.OK) { Debug.LogWarning("[breaker²] FMOD would not start: " + r); _system.release(); return; }
                foreach (string bank in Banks)
                {
                    r = _system.loadBankFile(Path.Combine(dir, bank), FMOD.Studio.LOAD_BANK_FLAGS.NORMAL, out _);
                    if (r != FMOD.RESULT.OK) { Debug.LogWarning($"[breaker²] FMOD could not load {bank}: {r}"); _system.release(); return; }
                }
            }
            catch (DllNotFoundException e)
            {
                Debug.LogWarning("[breaker²] FMOD's library was not found: " + e.Message);
                return;
            }
            var go = new GameObject("FMOD (breaker²)") { hideFlags = HideFlags.HideInHierarchy };       // goes with the game, and takes FMOD down with it
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<FmodPump>();
            _ready = true;
        }

        public static bool TryCreate(string path, out FMOD.Studio.EventInstance instance)
        {
            instance = default;
            if (!Ready || _system.getEvent(path, out FMOD.Studio.EventDescription description) != FMOD.RESULT.OK) return false;
            return description.createInstance(out instance) == FMOD.RESULT.OK;
        }

        private static FMOD.VECTOR V(Vector3 v) => new FMOD.VECTOR { x = v.x, y = v.y, z = v.z };

        public static FMOD.ATTRIBUTES_3D At(Vector3 position, Vector3 velocity, Vector3 forward, Vector3 up) =>
            new FMOD.ATTRIBUTES_3D { position = V(position), velocity = V(velocity), forward = V(forward.normalized), up = V(up.normalized) };

        internal static void Pump(Transform listener)
        {
            if (!_ready) return;
            if (listener != null) _system.setListenerAttributes(0, At(listener.position, Vector3.zero, listener.forward, listener.up));
            _system.update();
        }

        internal static void Stop()
        {
            if (_ready) _system.release();
            _ready = false;
            _tried = false;
        }
    }

    /// <summary>Keeps FMOD turning over each frame, and shuts it down with the game.</summary>
    internal sealed class FmodPump : MonoBehaviour
    {
        private Transform _listener;

        private void LateUpdate()
        {
            if (_listener == null)
            {
                AudioListener l = FindFirstObjectByType<AudioListener>();
                if (l != null) _listener = l.transform;
            }
            FmodHost.Pump(_listener);
        }

        private void OnDestroy() => FmodHost.Stop();
        private void OnApplicationQuit() => FmodHost.Stop();
    }
#endif
}
