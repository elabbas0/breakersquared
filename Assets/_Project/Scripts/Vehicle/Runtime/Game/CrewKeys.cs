using System;
using System.Collections;
using System.Collections.Generic;
using Breaker.Net;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Something in the world that can be used by looking at it from close by and pressing the use key: a key on
    /// its hook, a mug, a stake to pull up. <see cref="Label"/> is what the prompt says it does; <see cref="Use"/>
    /// does it. (Notes are read the same way but keep their own reader, <see cref="NoteReader"/>.)
    /// </summary>
    public sealed class WorldUse : MonoBehaviour
    {
        public float Range = 2.6f;
        public Func<string> Label;
        public Action Use;
        public Func<bool> Available;

        internal static readonly List<WorldUse> All = new List<WorldUse>();

        private void OnEnable()
        {
            All.Add(this);
            UsePrompt.Ensure();
        }

        private void OnDisable() => All.Remove(this);
    }

    /// <summary>Shows what the thing being looked at does, and does it on the use key. Makes itself with the first <see cref="WorldUse"/>.</summary>
    public sealed class UsePrompt : MonoBehaviour
    {
        private static UsePrompt _instance;
        private BreakerHud _hud;
        private VisualElement _layer, _box;
        private WorldUse _shown;
        private string _text = "";
        private Camera _camera;

        internal static void Ensure()
        {
            if (_instance != null || !Application.isPlaying) return;
            _instance = new GameObject("UsePrompt").AddComponent<UsePrompt>();
        }

        private void Update()
        {
            if (_hud == null) _hud = FindFirstObjectByType<BreakerHud>();
            UIDocument doc = _hud != null ? _hud.GetComponent<UIDocument>() : null;
            VisualElement root = doc != null ? doc.rootVisualElement : null;
            if (root == null) return;
            if (_layer == null)
            {
                _layer = MenuUi.Fill(new VisualElement { pickingMode = PickingMode.Ignore });
                _box = new VisualElement { pickingMode = PickingMode.Ignore };
                _box.style.position = Position.Absolute;
                _box.style.left = 0f; _box.style.right = 0f; _box.style.bottom = 120f;
                _box.style.alignItems = Align.Center;
                _layer.Add(_box);
            }
            if (_layer.parent != root) root.Add(_layer);
            if (_camera == null) _camera = Camera.main;

            NetSession net = NetSession.Instance;
            bool hidden = _camera == null || !_hud.enabled || (net != null && net.MenuOpen) || NoteReader.Reading;
            WorldUse best = null;
            if (!hidden)
            {
                Vector3 eye = _camera.transform.position, look = _camera.transform.forward;
                float bestDot = 0.86f;
                foreach (WorldUse u in WorldUse.All)
                {
                    if (u.Use == null || (u.Available != null && !u.Available())) continue;
                    Vector3 to = u.transform.position - eye;
                    float d = to.magnitude;
                    if (d > u.Range || d < 0.05f) continue;
                    float dot = Vector3.Dot(to / d, look);
                    if (dot > bestDot) { bestDot = dot; best = u; }
                }
            }
            string text = best != null && best.Label != null ? best.Label() : "";
            if (best != _shown || text != _text)
            {
                _shown = best;
                _text = text;
                _box.Clear();
                if (best != null) _box.Add(JobHud.KeyWord(Controls.Read.Key, text));
            }
            _layer.style.display = best != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (best != null && Controls.Read.Pressed) best.Use();
        }

        private void OnDestroy()
        {
            _layer?.RemoveFromHierarchy();
            if (_instance == this) _instance = null;
        }
    }

    /// <summary>
    /// Whose vehicle is whose. In the demo nobody is handed a truck in a menu: the keys hang on the board in the
    /// hut, and the ring you take is your job for the day (the scout car's makes you the scout). Taking a ring
    /// wakes that vehicle out in the yard: its indicators and main beam flash three times, and a tag stands over
    /// it for a while. Only its key holder can drive it; anyone can ride.
    /// <para>Where there is no key board (the test grounds, the older maps) every vehicle is anyone's.</para>
    /// </summary>
    public static class CrewKeys
    {
        /// <summary>A key board is in this scene: vehicles need their keys.</summary>
        public static bool Required { get; internal set; }
        /// <summary>The vehicle this player holds the keys of, or null.</summary>
        public static NetVehicle Mine { get; private set; }
        /// <summary>Until when the tag over <see cref="Mine"/> is shown.</summary>
        public static float TagUntil { get; private set; }
        public static event Action Changed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Required = false;
            Mine = null;
            TagUntil = 0f;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Required = false;
            Mine = null;
            TagUntil = 0f;
        }

        /// <summary>May this player drive it?</summary>
        public static bool CanDrive(NetVehicle v) => !Required || Mine == v;

        public static bool IsScout(NetVehicle v) => v != null && v.DisplayName.ToUpperInvariant().Contains("BANZ");
        /// <summary>This player has taken the scout car's keys.</summary>
        public static bool Scout => IsScout(Mine);

        /// <summary>Take a vehicle's keys (null puts them back).</summary>
        public static void Take(NetVehicle v)
        {
            Mine = v;
            Changed?.Invoke();
            if (v != null) Find();
        }

        /// <summary>The fob: the vehicle flashes, and its tag comes up again.</summary>
        public static void Find()
        {
            if (Mine == null) return;
            TagUntil = Time.time + 20f;
            var electrics = Mine.GetComponent<VehicleElectrics>();
            if (electrics != null) electrics.StartCoroutine(Flash(electrics));
        }

        private static IEnumerator Flash(VehicleElectrics e)
        {
            // Hazards and main beam, three times: what a remote fob does on anything built since.
            bool hazard = e.Hazard, beam = e.HighBeam;
            LightSwitch lights = e.Lights;
            for (int i = 0; i < 3; i++)
            {
                e.Hazard = true; e.Lights = LightSwitch.Low; e.HighBeam = true;
                yield return new WaitForSeconds(0.32f);
                e.HighBeam = false; e.Lights = lights;
                yield return new WaitForSeconds(0.32f);
            }
            e.Hazard = hazard; e.HighBeam = beam; e.Lights = lights;
        }
    }

    /// <summary>
    /// The key board by the hut door: a hook for each vehicle in the yard, each with its ring. Take one and that
    /// vehicle is yours; take another and the first goes back on its hook.
    /// </summary>
    public sealed class KeyBoard : MonoBehaviour
    {
        [Tooltip("The key rings, one for each name.")]
        public Transform[] Rings = new Transform[0];
        [Tooltip("The vehicle each ring belongs to, by the name on it (FORILLA, GROG, BANZ).")]
        public string[] Names = new string[0];

        private NetVehicle[] _vehicles;

        private void Awake()
        {
            CrewKeys.Required = true;
        }

        private void Start()
        {
            NetVehicle[] all = FindObjectsByType<NetVehicle>(FindObjectsSortMode.None);
            _vehicles = new NetVehicle[Rings.Length];
            for (int i = 0; i < Rings.Length && i < Names.Length; i++)
            {
                if (Rings[i] == null) continue;
                foreach (NetVehicle v in all)
                    if (v.DisplayName.ToUpperInvariant().Contains(Names[i].ToUpperInvariant())) _vehicles[i] = v;
                if (_vehicles[i] == null) { Rings[i].gameObject.SetActive(false); continue; }
                int index = i;
                WorldUse use = Rings[i].gameObject.AddComponent<WorldUse>();
                use.Range = 2.2f;
                use.Label = () => $"TAKE THE KEYS  ·  {Names[index]}";
                use.Use = () => Take(index);
            }
            CrewKeys.Changed += Show;
        }

        private void OnDestroy()
        {
            CrewKeys.Changed -= Show;
        }

        private void Take(int index)
        {
            CrewKeys.Take(_vehicles[index]);
            bool scout = CrewKeys.Scout;
            Subtitle.Say(scout ? "The scout car. I find the way, then." : $"{Names[index]}. Right.", 3f);
        }

        /// <summary>A ring that has been taken is not on its hook.</summary>
        private void Show()
        {
            for (int i = 0; i < Rings.Length; i++)
                if (Rings[i] != null && _vehicles[i] != null) Rings[i].gameObject.SetActive(CrewKeys.Mine != _vehicles[i]);
        }

        private void Update()
        {
            if (Controls.Fob.Pressed && CrewKeys.Mine != null) CrewKeys.Find();
        }
    }
}
