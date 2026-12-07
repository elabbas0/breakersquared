using System;
using System.Collections;
using Breaker.Core;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using Random = UnityEngine.Random;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The player can faint, and can die. Nothing warns of it: the screen cuts to black with one line,
    /// <c>YOU'RE NOT CONSCIOUS</c>, and the world goes on, heard faintly.
    /// <para><b>Why:</b> hunger, thirst or warmth left at empty for a few minutes; being knocked down hard by a
    /// vehicle; lying in water.</para>
    /// <para><b>The choice</b> (F7, design/quick-specs/ui-overhaul-2026-12-07.md): then the cause shows in red with the
    /// hour, and two cards. <i>Wait it out</i>: the body lies where it fell and gets better or worse with where that is
    /// (<see cref="Condition"/>); the hours simply pass and the player comes to where they fell (<c>YOU COME TO. 14:20</c>),
    /// weak and cold, or does not, and wakes the next morning in the hut as the driver Marta sent in their place, with
    /// the bill for it. <i>Wake in the hut</i>: somebody found you; <see cref="HutHours"/> later, in the hut, fed and
    /// warm, <see cref="DoctorFee"/> paid. Being found, carried and treated by the other player is not written yet.</para>
    /// Put on the player with <see cref="PlayerNeeds"/>. Settings ▸ Consequences: forgiving (nobody dies), normal, harsh.
    /// </summary>
    public sealed class PlayerCondition : MonoBehaviour
    {
        public static PlayerCondition Instance { get; private set; }

        public readonly Condition Body = new Condition(System.Environment.TickCount);
        /// <summary>Down: not walking, not driving, not seeing.</summary>
        public bool Out => !Body.Conscious || _resolving;
        public int Deaths { get; private set; }

        /// <summary>True while the passed-out cards are up: the HUD frees the pointer for them.</summary>
        public static bool Choosing { get; private set; }

        [Tooltip("Hours that pass before you wake in the hut, when you choose to be found.")]
        public float HutHours = 6f;
        [Tooltip("What being found, carried in and seen to costs.")]
        public int DoctorFee = 120;

        private static readonly Color CardGround = new Color(0x1B / 255f, 0x1B / 255f, 0x16 / 255f), CardEdge = new Color(0x3A / 255f, 0x3A / 255f, 0x30 / 255f);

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
        private string _cause = "out.faint";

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
            Choosing = false;
            if (Instance == this) Instance = null;
        }

        /// <summary>Knocked down hard: by how fast whatever hit was going (m/s).</summary>
        public void Struck(float speed)
        {
            if (!Body.Conscious || _resolving) return;
            if (speed > 13f) Go(Condition.Severity.Critical, "out.hit");
            else if (speed > 7.5f) Go(Condition.Severity.Serious, "out.hit");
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
                if (_spentFor > _spentLimit)
                    Go(Condition.Severity.Light, _needs.Body.Warmth <= 0f ? "out.cold" : _needs.Body.Thirst <= 0f ? "out.thirst" : "out.hunger");
            }
            else { _spentFor = 0f; _spentLimit = Random.Range(70f, 240f); }

            // Water over the head (it stands at 0; the eyes are 1.7 m up).
            bool under = !_rig.Seated && transform.position.y < -1.5f;
            _inWater = under ? _inWater + Time.deltaTime : 0f;
            if (_inWater > 9f) Go(Condition.Severity.Serious, "out.water");
        }

        private void Go(Condition.Severity severity, string cause)
        {
            _cause = cause;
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
                _line = UiKit.Text("", 28f, UiTheme.Paper, UiKit.Face.CondSemi, 0.08f);
                _black.Add(_line);
            }
            if (_black.parent != doc.rootVisualElement) doc.rootVisualElement.Add(_black);
            _black.BringToFront();
            _black.style.opacity = 1f;
            _line.text = words;
            _line.style.display = words.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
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

        private static string Clock(float h) => $"{Mathf.FloorToInt(h):00}:{Mathf.FloorToInt((h % 1f) * 60f):00}";

        /// <summary>One of the two cards: its name, what it means, what it costs.</summary>
        private static VisualElement Card(string name, string how, string cost)
        {
            var card = UiKit.Box(420f, 300f, CardGround);
            card.pickingMode = PickingMode.Position;
            UiKit.Pad(card, 28f, 28f);
            card.style.marginLeft = 16f; card.style.marginRight = 16f;
            card.Add(UiKit.Text(name, 40f, UiTheme.Paper, UiKit.Face.CondBold, 0.02f));
            Label text = UiKit.Text(how, 19f, UiTheme.Soft, UiKit.Face.Body);
            text.style.whiteSpace = WhiteSpace.Normal;
            text.style.marginTop = 12f;
            text.style.flexGrow = 1f;
            card.Add(text);
            card.Add(UiKit.Text(cost, 17f, UiTheme.AmberLight, UiKit.Face.Mono, 0.04f));
            return card;
        }

        /// <summary>The cause in red, the hour, and the two cards: ← → (or pointing) choose, Enter (A, a click) takes it.</summary>
        private IEnumerator Choose(float hours, Action<int> picked)
        {
            if (_black == null) { picked(0); yield break; }
            Black("");
            var page = MenuUi.Fill(new VisualElement { pickingMode = PickingMode.Ignore });
            page.style.alignItems = Align.Center;
            var cause = UiKit.Text($"{MenuUi.T("out.title")}  ·  {MenuUi.T(_cause)}", 56f, UiTheme.Red, UiKit.Face.CondBold, 0.03f);
            cause.style.marginTop = 200f;
            page.Add(cause);
            var when = UiKit.Text(string.Format(MenuUi.T("out.when"), Clock(hours)), 24f, UiTheme.Soft, UiKit.Face.Body);
            when.style.marginTop = 6f;
            page.Add(when);
            VisualElement row = UiKit.Row();
            row.style.marginTop = 56f;
            VisualElement[] cards =
            {
                Card(MenuUi.T("out.wait"), MenuUi.T("out.wait.how"), MenuUi.T("out.wait.cost")),
                Card(MenuUi.T("out.hut"), MenuUi.T("out.hut.how"), string.Format(MenuUi.T("out.hut.cost"), Mathf.RoundToInt(HutHours), DoctorFee.ToString("N0"))),
            };
            int pick = 0;
            bool chosen = false;
            for (int i = 0; i < cards.Length; i++)
            {
                int index = i;
                cards[i].RegisterCallback<PointerEnterEvent>(_ => pick = index);
                cards[i].RegisterCallback<ClickEvent>(_ => { pick = index; chosen = true; });
                row.Add(cards[i]);
            }
            page.Add(row);
            var hints = UiKit.Row();
            hints.style.position = Position.Absolute;
            hints.style.left = 96f; hints.style.bottom = 54f;
            page.Add(hints);
            _black.Add(page);

            bool pad = !UiKit.PadUsed;
            int heldX = 0;
            float started = Time.unscaledTime;
            while (!chosen)
            {
                UiKit.Poll();
                if (pad != UiKit.PadUsed)
                {
                    pad = UiKit.PadUsed;
                    hints.Clear();
                    hints.Add(UiKit.Hint(MenuUi.T("hint.select"), UiTheme.Soft, pad ? "◀ ▶" : "← →"));
                    hints.Add(UiKit.Hint(MenuUi.T("hint.choose"), UiTheme.Soft, pad ? "A" : "ENTER"));
                }
                Keyboard kb = Keyboard.current;
                Gamepad gp = Gamepad.current;
                int x = 0;
                if (kb != null) x = kb.leftArrowKey.isPressed || kb.aKey.isPressed ? -1 : kb.rightArrowKey.isPressed || kb.dKey.isPressed ? 1 : 0;
                if (x == 0 && gp != null)
                {
                    float s = gp.leftStick.ReadValue().x;
                    x = gp.dpad.left.isPressed || s < -0.55f ? -1 : gp.dpad.right.isPressed || s > 0.55f ? 1 : 0;
                }
                if (x != 0 && x != heldX) pick = Mathf.Clamp(pick + x, 0, cards.Length - 1);
                heldX = x;
                if (Time.unscaledTime - started > 0.4f
                    && ((kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                        || (gp != null && gp.buttonSouth.wasPressedThisFrame)))
                    chosen = true;
                for (int i = 0; i < cards.Length; i++)
                    UiKit.Border(cards[i], i == pick ? 3f : 2f, i == pick ? UiTheme.Amber : CardEdge);
                yield return null;
            }
            page.RemoveFromHierarchy();
            picked(pick);
        }

        /// <summary>Somebody found you: <see cref="HutHours"/> later, in the hut, fed and warm, the doctor paid.</summary>
        private IEnumerator Found(TimeOfDay clock, float hours)
        {
            Body.Wake();
            float later = Mathf.Repeat(hours + HutHours, 24f);
            if (clock != null) { clock.Hours = later; clock.Apply(); }
            Transform spawn = null;
            GameObject spawns = GameObject.Find("SpawnPoints");
            if (spawns != null && spawns.transform.childCount > 0) spawn = spawns.transform.GetChild(0);
            if (_shape != null && _shape.enabled) _shape.StandUp();
            if (spawn != null) _rig.Teleport(spawn.position, spawn.eulerAngles.y);
            if (_needs != null) { _needs.Body.Thirst = 0.8f; _needs.Body.Hunger = 0.8f; _needs.Body.Warmth = 1f; }
            if (_game != null) _game.Charge(DoctorFee, "THE DOCTOR");
            Black($"{MenuUi.T("out.found")}   {Clock(later)}");
            yield return Lift();
        }

        /// <summary>The black lifts slowly: swimming back.</summary>
        private IEnumerator Lift()
        {
            yield return new WaitForSecondsRealtime(2.6f);
            Muffle(false);
            for (float t = 0f; t < 2.6f; t += Time.unscaledDeltaTime)
            {
                if (_black != null) _black.style.opacity = 1f - Mathf.SmoothStep(0f, 1f, t / 2.6f);
                yield return null;
            }
            _black?.RemoveFromHierarchy();
            _resolving = false;
        }

        private IEnumerator Unconscious()
        {
            _resolving = true;
            // A hard cut. No reason, no timer.
            Black(MenuUi.T("out.not_conscious"));
            Muffle(true);
            if (_rig.Seated) _rig.Leave();
            yield return null;
            if (_shape != null && _shape.enabled) _shape.Collapse();
            yield return new WaitForSecondsRealtime(6f);

            TimeOfDay clock = FindFirstObjectByType<TimeOfDay>();
            float hours = clock != null ? clock.Hours : 12f;

            // The choice: lie there, or be found.
            Choosing = true;
            int pick = 0;
            yield return Choose(hours, p => pick = p);
            Choosing = false;
            if (pick == 1)
            {
                yield return Found(clock, hours);
                yield break;
            }
            Black(MenuUi.T("out.not_conscious"));

            // Nobody is coming: let the time pass as it would have. Where the body lies decides how it goes.
            if (clock != null) hours = clock.Hours;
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
                Black($"YOU COME TO.   {Clock(later)}");
            }
            yield return Lift();
        }

        /// <summary>Developer builds: faint now with a cause, to see the cards (editor remote, the screenshot run).</summary>
        public void FaintForTest(string cause = "out.cold")
        {
            if (!Body.Conscious || _resolving) return;
            Go(Condition.Severity.Light, cause);
        }
    }
}
