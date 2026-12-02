using System;
using System.Collections;
using System.Collections.Generic;
using Breaker.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Mobile coverage. There is one transmitter in the country, on the radio mast: how many bars a phone has
    /// depends on how far it is from the mast and whether the land stands between them. Calls cannot reach a
    /// phone with no bars, and texts wait until it has one. While the mast's generator is down (the story's
    /// problem) the transmitter runs weak and coverage is patchy; with it mended, the whole map is covered.
    /// </summary>
    public static class Coverage
    {
        /// <summary>0..4.</summary>
        public static int Bars { get; private set; } = 4;
        /// <summary>The mast is on full power.</summary>
        public static bool FullPower;
        public static Vector3 Mast;
        public static bool HasMast;

        public static void Measure(Vector3 phone)
        {
            if (!HasMast) { Bars = 4; return; }
            Vector3 top = Mast + Vector3.up * 34f, from = phone + Vector3.up * 1.6f;
            float reach = FullPower ? 4200f : 1900f;
            // Land in the way takes most of it: the ray stops at terrain and buildings, not at trees.
            bool blocked = Physics.Linecast(from, top, out RaycastHit hit, ~(1 << 2), QueryTriggerInteraction.Ignore) && (hit.point - top).sqrMagnitude > 30f * 30f;
            Bars = Breaker.Core.SignalModel.Bars(Breaker.Core.SignalModel.Strength(Vector3.Distance(from, top), reach, blocked, FullPower ? 0.7f : 0.4f));
        }
    }

    /// <summary>Everything said or written by someone in the story, in one table: calls (spoken, shown as subtitles) and texts.</summary>
    public static class DialogueLines
    {
        public struct Line
        {
            public string Speaker, Text;
            public Line(string speaker, string text) { Speaker = speaker; Text = text; }
        }

        private static readonly Dictionary<string, Line[]> Calls = new Dictionary<string, Line[]>
        {
            ["day1.brief"] = new[]
            {
                new Line("MARTA", "Still on your tea? Finish it. I've got a job and it won't wait."),
                new Line("MARTA", "Storm took the long bridge out last night. The village has been on generators for two days."),
                new Line("MARTA", "Diesel's nearly gone, and the clinic needs its supplies."),
                new Line("MARTA", "Take the BANZ up to the old radio mast, east past the river. From up there you'll see what's left of the bridge and which tracks are still standing."),
                new Line("MARTA", "Stake the ones that'll hold a truck. Then the bridge section comes from the sawmill to the washout, and the drums go over."),
                new Line("MARTA", "Low range and the diff lock where it's soup. Let some air out of the tyres if you're sinking."),
                new Line("MARTA", "Get it there before dark. Signal's rubbish down by the river, so get up high if you need me. I'll text you the list."),
            },
            ["day1.mast"] = new[]
            {
                new Line("MARTA", "You're at the mast? Good. Then you've seen it for yourself."),
                new Line("MARTA", "The section is on the deck at the sawmill. Mind the soft ground on the way back."),
            },
            ["day1.bridge"] = new[]
            {
                new Line("MARTA", "They tell me the bridge is holding. Well done."),
                new Line("MARTA", "Drums and the clinic box are waiting at the depot. Straight over to the village with them."),
            },
            ["anomaly.names"] = new[]
            {
                new Line("0000", "…"),
                new Line("0000", "Halvorsen. Lindqvist. Aro. Petrov. Halvorsen. Niemi."),
                new Line("0000", "…and you."),
            },
            ["day1.end"] = new[]
            {
                new Line("MARTA", "That's the lot. The village has its diesel and the clinic has its box."),
                new Line("MARTA", "Go and get warm. There's tea. Tomorrow it's the power line."),
            },
        };

        private static readonly Dictionary<string, string> Texts = new Dictionary<string, string>
        {
            ["day1.list"] = "BRIDGE OUT. VILLAGE CUT OFF\n1 BANZ UP TO MAST E OF RIVER\n  STAKE TRACKS THAT HOLD\n2 SECTION FROM SAWMILL\n  TO WASHOUT\n3 DRUMS+CLINIC BOX TO VILLAGE\nBEFORE DARK. M",
            ["day1.section"] = "SECTION IS ON THE DECK AT THE SAWMILL. M",
            ["day1.supply"] = "DRUMS AND CLINIC BOX AT THE DEPOT. TO THE VILLAGE. M",
            ["day1.done"] = "GOOD DAY'S WORK. TEA'S ON. M",
            ["help.stuck"] = "SINKING? DROP YOUR PRESSURE. LOCK IT. LOW RANGE",
            ["help.dusk"] = "GETTING DARK. LAMPS ON",
        };

        public static Line[] Call(string id) => Calls.TryGetValue(id, out Line[] lines) ? lines : new Line[0];
        public static string Text(string id) => Texts.TryGetValue(id, out string text) ? text : id;
    }

    /// <summary>
    /// The driver's mobile: an old candybar handset with a small green screen. It rings when someone calls (the
    /// phone key answers; the call is heard as subtitles until voices are recorded), it beeps twice for a text,
    /// and taken out (the phone key) it shows the time, the signal, the last text and the notes: the list of what
    /// there is to do today, ticked off as it gets done. A call or a text can only arrive with at least one bar.
    /// <para>One per scene, made by <see cref="DeliveryGame"/>. The story (<see cref="StoryDirector"/>) is the
    /// only caller so far.</para>
    /// </summary>
    public sealed class Phone : MonoBehaviour
    {
        public static Phone Instance { get; private set; }

        public sealed class Note { public string Text; public bool Done; }

        public readonly List<Note> Notes = new List<Note>();
        /// <summary>The phone is in the hand.</summary>
        public bool Out { get; private set; }
        public bool Ringing => _ringing != null;
        public bool InCall { get; private set; }
        public int Unread { get; private set; }

        private DeliveryGame _game;
        private BreakerHud _hud;
        private VisualElement _layer, _handset, _edge;
        private Label _status, _body, _notes, _edgeText;
        private string _lastText = "", _caller = "";
        private readonly Queue<string> _waitingTexts = new Queue<string>();
        private string _ringing;
        private Action _afterCall;
        private float _ringFor, _measureIn;
        private AudioSource _sound;
        private AudioClip _ring, _beep;
        private static readonly Color Screen = new Color(0.46f, 0.60f, 0.36f), Pixel = new Color(0.07f, 0.12f, 0.06f), Case = new Color(0.09f, 0.10f, 0.12f);

        private void Awake()
        {
            Instance = this;
            _game = GetComponent<DeliveryGame>();
            _sound = gameObject.AddComponent<AudioSource>();
            _sound.playOnAwake = false;
            _sound.spatialBlend = 0f;
            _ring = Tone("ring", new[] { 1319f, 1568f, 1319f, 1568f, 0f, 1319f, 1568f, 1319f, 1568f, 0f, 0f, 0f }, 0.09f);
            _beep = Tone("beep", new[] { 1760f, 0f, 1760f }, 0.07f);
        }

        private void OnDestroy()
        {
            _layer?.RemoveFromHierarchy();
            if (Instance == this) Instance = null;
        }

        /// <summary>A handset's own voice: square notes, one after another (0 = a rest).</summary>
        private static AudioClip Tone(string name, float[] notes, float each)
        {
            const int rate = 22050;
            int per = (int)(rate * each);
            var data = new float[per * notes.Length];
            for (int n = 0; n < notes.Length; n++)
                for (int i = 0; i < per; i++)
                {
                    if (notes[n] <= 0f) continue;
                    float edge = Mathf.Min(1f, Mathf.Min(i, per - 1 - i) / 60f);
                    data[n * per + i] = (Mathf.Sin(2f * Mathf.PI * notes[n] * i / rate) > 0f ? 0.16f : -0.16f) * edge;
                }
            AudioClip clip = AudioClip.Create(name, data.Length, 1, rate, false);
            clip.SetData(data, 0);
            clip.hideFlags = HideFlags.HideAndDontSave;
            return clip;
        }

        // ------------------------------------------------------------------ what the story asks of it

        /// <summary>Someone rings. If it is answered the lines are spoken, then <paramref name="after"/> runs; if it rings out, <paramref name="after"/> runs anyway (nothing in the story waits on the player picking up).</summary>
        public void Call(string id, string caller, Action after)
        {
            if (Ringing || InCall) { after?.Invoke(); return; }
            _ringing = id;
            _caller = caller;
            _afterCall = after;
            _ringFor = 0f;
        }

        /// <summary>A text message. It arrives when the phone next has a bar.</summary>
        public void Text(string text) => _waitingTexts.Enqueue(text);

        public void SetNotes(params string[] lines)
        {
            Notes.Clear();
            foreach (string line in lines) Notes.Add(new Note { Text = line });
        }

        public void Tick(int index)
        {
            if (index >= 0 && index < Notes.Count) Notes[index].Done = true;
        }

        private IEnumerator Speak(string id)
        {
            InCall = true;
            _sound.Stop();
            foreach (DialogueLines.Line line in DialogueLines.Call(id))
            {
                // A bad line drops words. The subtitle keeps them all: it is there so nothing is missed.
                float seconds = 1.1f + line.Text.Length * 0.058f;
                Subtitle.Say($"{line.Speaker}:  {line.Text}", seconds + 0.3f);
                yield return new WaitForSeconds(seconds);
                if (Coverage.Bars == 0) { Subtitle.Say("CALL LOST", 2.5f); break; }
            }
            InCall = false;
            Action after = _afterCall;
            _afterCall = null;
            after?.Invoke();
        }

        // ------------------------------------------------------------------ the handset on screen

        private void Build()
        {
            _layer = MenuUi.Fill(new VisualElement { pickingMode = PickingMode.Ignore });

            _handset = new VisualElement { pickingMode = PickingMode.Ignore };
            _handset.style.position = Position.Absolute;
            _handset.style.left = 44f; _handset.style.bottom = 150f;
            _handset.style.width = 250f;
            _handset.style.backgroundColor = Case;
            _handset.style.paddingLeft = 12f; _handset.style.paddingRight = 12f; _handset.style.paddingTop = 14f; _handset.style.paddingBottom = 26f;
            _handset.style.borderTopLeftRadius = 18f; _handset.style.borderTopRightRadius = 18f; _handset.style.borderBottomLeftRadius = 26f; _handset.style.borderBottomRightRadius = 26f;
            var screen = new VisualElement { pickingMode = PickingMode.Ignore };
            screen.style.backgroundColor = Screen;
            screen.style.paddingLeft = 8f; screen.style.paddingRight = 8f; screen.style.paddingTop = 6f; screen.style.paddingBottom = 8f;
            _status = MenuUi.Text("", 11f, Pixel, true);
            _status.style.letterSpacing = 1f;
            screen.Add(_status);
            _body = MenuUi.Text("", 11f, Pixel, true);
            _body.style.whiteSpace = WhiteSpace.Normal;
            _body.style.marginTop = 6f;
            _body.style.letterSpacing = 0.5f;
            screen.Add(_body);
            _notes = MenuUi.Text("", 11f, Pixel, true);
            _notes.style.whiteSpace = WhiteSpace.Normal;
            _notes.style.marginTop = 8f;
            _notes.style.letterSpacing = 0.5f;
            screen.Add(_notes);
            _handset.Add(screen);
            Label maker = MenuUi.Text("KESTREL 33", 9f, new Color(1f, 1f, 1f, 0.35f), true);
            maker.style.letterSpacing = 3f;
            maker.style.marginTop = 8f;
            maker.style.unityTextAlign = TextAnchor.UpperCenter;
            _handset.Add(maker);
            _layer.Add(_handset);

            // With the phone in the pocket: a mark at the edge of the screen when it wants attention.
            _edge = new VisualElement { pickingMode = PickingMode.Ignore };
            _edge.style.position = Position.Absolute;
            _edge.style.left = 44f; _edge.style.bottom = 150f;
            _edge.style.backgroundColor = UiTheme.Panel;
            _edge.style.paddingLeft = 10f; _edge.style.paddingRight = 10f; _edge.style.paddingTop = 6f; _edge.style.paddingBottom = 6f;
            _edgeText = MenuUi.Text("", 12f, UiTheme.Ink, true);
            _edgeText.style.letterSpacing = 1.5f;
            _edge.Add(_edgeText);
            _layer.Add(_edge);
        }

        private static string BarsText(int bars) => bars <= 0 ? "NO SIGNAL" : new string('|', bars) + new string('.', 4 - bars);

        private void Update()
        {
            if (_layer == null) Build();
            if (_hud == null) _hud = FindFirstObjectByType<BreakerHud>();
            UIDocument doc = _hud != null ? _hud.GetComponent<UIDocument>() : null;
            VisualElement root = doc != null ? doc.rootVisualElement : null;
            if (root == null) return;
            if (_layer.parent != root) root.Add(_layer);

            _measureIn -= Time.deltaTime;
            if (_measureIn <= 0f && _game != null) { _measureIn = 0.5f; Coverage.Measure(_game.Here()); }

            // Texts come through as soon as there is a bar.
            if (_waitingTexts.Count > 0 && Coverage.Bars > 0)
            {
                _lastText = _waitingTexts.Dequeue();
                Unread++;
                _sound.PlayOneShot(_beep);
            }

            // Ringing: only with a bar; twenty seconds, then it rings out.
            if (_ringing != null && Coverage.Bars > 0)
            {
                if (!_sound.isPlaying) { _sound.clip = _ring; _sound.loop = true; _sound.Play(); }
                _ringFor += Time.deltaTime;
                if (Controls.PhoneKey.Pressed)
                {
                    string id = _ringing;
                    _ringing = null;
                    _sound.loop = false;
                    StartCoroutine(Speak(id));
                }
                else if (_ringFor > 20f)
                {
                    _ringing = null;
                    _sound.Stop();
                    _sound.loop = false;
                    _lastText = $"1 MISSED CALL: {_caller}";
                    Unread++;
                    Action after = _afterCall;
                    _afterCall = null;
                    after?.Invoke();
                }
            }
            else if (Controls.PhoneKey.Pressed && !InCall)
            {
                Out = !Out;
                if (Out) Unread = 0;
            }

            NetSession net = NetSession.Instance;
            bool hidden = !_hud.enabled || (net != null && net.MenuOpen);
            _layer.style.display = hidden ? DisplayStyle.None : DisplayStyle.Flex;
            if (hidden) return;

            _handset.style.display = Out ? DisplayStyle.Flex : DisplayStyle.None;
            bool edge = !Out && (Ringing && Coverage.Bars > 0 || InCall || Unread > 0);
            _edge.style.display = edge ? DisplayStyle.Flex : DisplayStyle.None;
            if (edge) _edgeText.text = Ringing ? $"{_caller} CALLING     {Controls.PhoneKey.Key}  ANSWER" : InCall ? $"ON THE PHONE  ·  {_caller}" : $"{Unread} NEW     {Controls.PhoneKey.Key}  PHONE";
            if (!Out) return;

            TimeOfDay clock = FindFirstObjectByType<TimeOfDay>();
            int hh = clock != null ? Mathf.FloorToInt(clock.Hours) : 0, mm = clock != null ? Mathf.FloorToInt((clock.Hours - hh) * 60f) : 0;
            _status.text = $"{hh:00}:{mm:00}      {BarsText(Coverage.Bars)}";
            _body.text = Ringing ? $"{_caller}\nCALLING" : InCall ? $"{_caller}\nON THE LINE" : _lastText.Length > 0 ? _lastText : "NO MESSAGES";
            var sb = new System.Text.StringBuilder();
            foreach (Note n in Notes) sb.Append(n.Done ? "[X] " : "[ ] ").Append(n.Text).Append('\n');
            _notes.text = sb.Length > 0 ? "NOTES\n" + sb.ToString().TrimEnd() : "";
        }
    }
}
