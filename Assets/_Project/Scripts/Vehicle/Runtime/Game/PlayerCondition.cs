using System.Collections;
using Breaker.Core;
using UnityEngine;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The player can faint, and can die. Nothing warns of it: the screen cuts to black with one line,
    /// <c>YOU'RE NOT CONSCIOUS</c>, and the world goes on, heard faintly.
    /// <para><b>Why:</b> hunger, thirst or warmth left at empty for a few minutes; being knocked down hard by a
    /// vehicle; lying in water.</para>
    /// <para><b>What then</b> (<see cref="Condition"/>): the body lies where it fell and gets better or worse with
    /// where that is. Here, with nobody to come and find it, the hours simply pass: the player comes to where
    /// they fell (<c>YOU COME TO. 14:20</c>), weak and cold; or does not, and wakes the next morning in the hut as
    /// the driver Marta sent in their place, with the bill for it. Being found, carried and treated by the other
    /// player is not written yet.</para>
    /// Put on the player with <see cref="PlayerNeeds"/>. Settings ▸ Consequences: forgiving (nobody dies), normal, harsh.
    /// </summary>
    public sealed class PlayerCondition : MonoBehaviour
    {
        public static PlayerCondition Instance { get; private set; }

        public readonly Condition Body = new Condition(System.Environment.TickCount);
        /// <summary>Down: not walking, not driving, not seeing.</summary>
        public bool Out => !Body.Conscious || _resolving;
        public int Deaths { get; private set; }

        private PlayerRig _rig;
        private PlayerNeeds _needs;
        private PlayerBody _shape;
        private DeliveryGame _game;
        private BreakerHud _hud;
        private VisualElement _black;
        private Label _line;
        private AudioLowPassFilter _muffle;
        private float _spentFor, _spentLimit = 150f, _inWater;
        private bool _resolving;

        private void Awake()
        {
            Instance = this;
            _rig = GetComponent<PlayerRig>();
        }

        private void Start()
        {
            _needs = GetComponent<PlayerNeeds>();
            _shape = GetComponent<PlayerBody>();
            _game = FindFirstObjectByType<DeliveryGame>();
        }

        private void OnDestroy()
        {
            _black?.RemoveFromHierarchy();
            if (Instance == this) Instance = null;
        }

        /// <summary>Knocked down hard: by how fast whatever hit was going (m/s).</summary>
        public void Struck(float speed)
        {
            if (!Body.Conscious || _resolving) return;
            if (speed > 13f) Go(Condition.Severity.Critical);
            else if (speed > 7.5f) Go(Condition.Severity.Serious);
        }

        private void Update()
        {
            if (_rig == null || _resolving) return;
            Body.Rules = (Condition.Mercy)Mathf.Clamp(PlayerPrefs.GetInt("settings.consequences", 1), 0, 2);
            if (!Body.Conscious) return;

            // A need at empty: not at once, and not at a time anyone could count down to.
            if (_needs != null && _needs.Body.Spent)
            {
                _spentFor += Time.deltaTime;
                if (_spentFor > _spentLimit) Go(Condition.Severity.Light);
            }
            else { _spentFor = 0f; _spentLimit = Random.Range(70f, 240f); }

            // Water over the head (it stands at 0; the eyes are 1.7 m up).
            bool under = !_rig.Seated && transform.position.y < -1.5f;
            _inWater = under ? _inWater + Time.deltaTime : 0f;
            if (_inWater > 9f) Go(Condition.Severity.Serious);
        }

        private void Go(Condition.Severity severity)
        {
            Body.Faint(severity);
            _spentFor = 0f;
            _inWater = 0f;
            StartCoroutine(Unconscious());
        }

        private void Black(string words)
        {
            if (_hud == null) _hud = FindFirstObjectByType<BreakerHud>();
            UIDocument doc = _hud != null ? _hud.GetComponent<UIDocument>() : null;
            if (doc == null || doc.rootVisualElement == null) return;
            if (_black == null)
            {
                _black = MenuUi.Fill(new VisualElement { pickingMode = PickingMode.Ignore });
                _black.style.backgroundColor = Color.black;
                _black.style.alignItems = Align.Center;
                _black.style.justifyContent = Justify.Center;
                _line = MenuUi.Text("", 18f, UiTheme.Ink, true);
                _line.style.letterSpacing = 5f;
                _black.Add(_line);
            }
            if (_black.parent != doc.rootVisualElement) doc.rootVisualElement.Add(_black);
            _black.BringToFront();
            _black.style.opacity = 1f;
            _line.text = words;
        }

        private void Muffle(bool on)
        {
            AudioListener ears = FindFirstObjectByType<AudioListener>();
            if (ears == null) return;
            if (_muffle == null) _muffle = ears.GetComponent<AudioLowPassFilter>();
            if (_muffle == null) _muffle = ears.gameObject.AddComponent<AudioLowPassFilter>();
            _muffle.enabled = on;
            _muffle.cutoffFrequency = 420f;
        }

        private IEnumerator Unconscious()
        {
            _resolving = true;
            // A hard cut. No reason, no timer.
            Black("YOU'RE NOT CONSCIOUS");
            Muffle(true);
            if (_rig.Seated) _rig.Leave();
            yield return null;
            if (_shape != null && _shape.enabled) _shape.Collapse();
            yield return new WaitForSecondsRealtime(6f);

            // Nobody is coming: let the time pass as it would have. Where the body lies decides how it goes.
            TimeOfDay clock = FindFirstObjectByType<TimeOfDay>();
            float hours = clock != null ? clock.Hours : 12f;
            bool night = hours < 6.5f || hours > 18.5f;
            bool water = transform.position.y < -0.6f;
            bool warm = _needs != null && _needs.AirCelsius() > 9f;
            Condition.Place place = water ? Condition.Place.Water : warm ? Condition.Place.Warm : Condition.Place.Cold;
            float harsh = Mathf.Clamp01(Weather.Rain + (night ? 0.5f : 0f));
            // A light faint in the cold is a body that wakes shivering before the cold has done its worst: give it
            // the chance a person has. Anything worse runs its course.
            float passed = 0f;
            bool wokeCold = Body.How == Condition.Severity.Light && place == Condition.Place.Cold && Random.value < (night ? 0.45f : 0.75f);
            while (!Body.Conscious && Body.Now != Condition.State.Dead && passed < 3600f)
            {
                Body.Step(5f, place, harsh);
                passed += 5f;
                if (wokeCold && passed >= 170f) Body.Wake();
                if (Body.Rules == Condition.Mercy.Forgiving && passed >= 600f) Body.Wake();
            }
            if (!Body.Conscious && Body.Now != Condition.State.Dead) Body.Wake();

            if (Body.Now == Condition.State.Dead)
            {
                Black("YOU DID NOT WAKE UP.");
                yield return new WaitForSecondsRealtime(5f);
                Deaths++;
                Body.Replace();
                // The next morning, in the hut: the driver Marta sent.
                if (clock != null) { clock.Hours = 6.85f; clock.Apply(); }
                Transform spawn = null;
                GameObject spawns = GameObject.Find("SpawnPoints");
                if (spawns != null && spawns.transform.childCount > 0) spawn = spawns.transform.GetChild(0);
                if (_shape != null && _shape.enabled) _shape.StandUp();
                if (spawn != null) _rig.Teleport(spawn.position, spawn.eulerAngles.y);
                if (_needs != null) { _needs.Body.Thirst = 0.8f; _needs.Body.Hunger = 0.8f; _needs.Body.Warmth = 1f; }
                if (_game != null) _game.Charge(Body.Rules == Condition.Mercy.Harsh ? 1500 : 650, "A NEW DRIVER");
                Black("THE NEXT MORNING");
            }
            else
            {
                // Hours later, where they fell.
                float later = Mathf.Repeat(hours + Random.Range(1.5f, 3.5f), 24f);
                if (clock != null) { clock.Hours = later; clock.Apply(); }
                if (_shape != null && _shape.enabled) _shape.StandUp();
                if (_needs != null)
                {
                    _needs.Body.Thirst = Mathf.Max(_needs.Body.Thirst, 0.3f);
                    _needs.Body.Hunger = Mathf.Max(_needs.Body.Hunger, 0.25f);
                    _needs.Body.Warmth = Mathf.Max(_needs.Body.Warmth, 0.3f);
                }
                Black($"YOU COME TO.   {Mathf.FloorToInt(later):00}:{Mathf.FloorToInt((later % 1f) * 60f):00}");
            }
            yield return new WaitForSecondsRealtime(2.6f);
            Muffle(false);
            // The black lifts slowly: swimming back.
            for (float t = 0f; t < 2.6f; t += Time.unscaledDeltaTime)
            {
                if (_black != null) _black.style.opacity = 1f - Mathf.SmoothStep(0f, 1f, t / 2.6f);
                yield return null;
            }
            _black?.RemoveFromHierarchy();
            _resolving = false;
        }
    }
}
