using System;
using System.Collections;
using System.Collections.Generic;
using Breaker.Net;
using UnityEngine;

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
            /// <summary>The line's voice key (<see cref="VoiceLines"/>), who says it, and its English (a translation under the key wins).</summary>
            public string Key, Speaker, Text;
            public Line(string key, string speaker, string text) { Key = key; Speaker = speaker; Text = text; }
        }

        private static readonly Dictionary<string, Line[]> Calls = new Dictionary<string, Line[]>
        {
            ["day1.brief"] = new[]
            {
                new Line("marta.day1.brief.1", "MARTA", "Still on your tea? Finish it. I've got a job and it won't wait."),
                new Line("marta.day1.brief.2", "MARTA", "Storm took the long bridge out last night. The village has been on generators for two days."),
                new Line("marta.day1.brief.3", "MARTA", "Diesel's nearly gone, and the clinic needs its supplies."),
                new Line("marta.day1.brief.4", "MARTA", "Take the BANZ up to the old radio mast, east past the river. It's on your compass. From up there you'll see what's left of the bridge and which tracks are still standing."),
                new Line("marta.day1.brief.5", "MARTA", "Stake the ones that'll hold a truck. Then the bridge section comes from the sawmill to the washout, and the drums go over."),
                new Line("marta.day1.brief.6", "MARTA", "Low range and the diff lock where it's soup. Let some air out of the tyres if you're sinking."),
                new Line("marta.day1.brief.7", "MARTA", "Get it there before dark. Signal's rubbish down by the river, so get up high if you need me. I'll text you the list."),
            },
            ["day1.mast"] = new[]
            {
                new Line("marta.day1.mast.1", "MARTA", "You're at the mast? Good. Then you've seen it for yourself."),
                new Line("marta.day1.mast.2", "MARTA", "The section is on the deck at the sawmill. Mind the soft ground on the way back."),
            },
            ["day1.bridge"] = new[]
            {
                new Line("marta.day1.bridge.1", "MARTA", "They tell me the bridge is holding. Well done."),
                new Line("marta.day1.bridge.2", "MARTA", "Drums and the clinic box are waiting at the depot. Straight over to the village with them."),
            },
            ["anomaly.names"] = new[]
            {
                new Line("0000.names.1", "0000", "…"),
                new Line("0000.names.2", "0000", "Halvorsen. Lindqvist. Aro. Petrov. Halvorsen. Niemi."),
                new Line("0000.names.3", "0000", "…and you."),
            },
            ["day1.end"] = new[]
            {
                new Line("marta.day1.end.1", "MARTA", "That's the lot. The village has its diesel and the clinic has its box."),
                new Line("marta.day1.end.2", "MARTA", "Go and get warm. There's tea. Tomorrow it's the power line."),
            },
        };

        /// <summary>Marta's answer when rung, by which of the day's notes is next (<see cref="Phone.SetNotes"/>'s order).</summary>
        private static readonly string[] Next =
        {
            "It's on your list: up to the mast, to see the way. That's next.",
            "It's on your list: the bridge section to the washout. That's next.",
            "It's on your list: the drums and the box to the village. That's next.",
        };

        /// <summary>What Marta says when rung: <paramref name="next"/> is the index of the first note not done, or −1 if all are.</summary>
        public static Line[] Dial(int next)
        {
            var lines = new List<Line> { new Line("marta.dial.open", "MARTA", "What is it? I'm up to my neck here.") };
            if (next >= 0)
            {
                lines.Add(new Line($"marta.dial.next.{next}", "MARTA", next < Next.Length ? Next[next] : "It's on your list. That's next."));
                lines.Add(new Line("marta.dial.stakes", "MARTA", "Follow the stakes where there are any. And mind the soft ground."));
            }
            else lines.Add(new Line("marta.dial.done", "MARTA", "Nothing left for you today. Go and get warm."));
            return lines.ToArray();
        }

        private static readonly Dictionary<string, string> Texts = new Dictionary<string, string>
        {
            ["day1.list"] = "BRIDGE OUT. VILLAGE CUT OFF\n1 BANZ UP TO MAST E OF RIVER\n  STAKE TRACKS THAT HOLD\n2 SECTION FROM SAWMILL\n  TO WASHOUT\n3 DRUMS+CLINIC BOX TO VILLAGE\nBEFORE DARK. M",
            ["day1.section"] = "SECTION IS ON THE DECK AT THE SAWMILL. M",
            ["day1.supply"] = "DRUMS AND CLINIC BOX AT THE DEPOT. TO THE VILLAGE. M",
            ["day1.done"] = "GOOD DAY'S WORK. TEA'S ON. M",
            ["help.stuck"] = "SINKING? DROP YOUR PRESSURE. LOCK IT. LOW RANGE",
            ["help.dusk"] = "GETTING DARK. LAMPS ON",
            ["help.map"] = "LOST? PHONE > MAP SHOWS THE WAY. M",
        };

        public static Line[] Call(string id) => Calls.TryGetValue(id, out Line[] lines) ? lines : new Line[0];
        public static string Text(string id) => Texts.TryGetValue(id, out string text) ? text : id;
    }

    /// <summary>
    /// The driver's mobile: an old candybar handset with a small green screen, a real thing in the hand
    /// (<see cref="PhoneHandset"/>), never a panel on the HUD. It rings when someone calls and comes up to be
    /// looked at (the phone key answers, and it goes to the ear; the call is heard as subtitles until voices are
    /// recorded), it beeps twice for a text, and taken out (the phone key) it has four things on it: the messages
    /// that have come in, the list of what there is to do today, the dispatcher's number, and a torch. A call or
    /// a text can only arrive, and a call only be made, with at least one bar.
    /// <para>One per scene, made by <see cref="DeliveryGame"/>. See <c>design/ux/phone-and-vitals.md</c>.</para>
    /// </summary>
    public sealed class Phone : MonoBehaviour
    {
        public static Phone Instance { get; private set; }

        public sealed class Note { public string Text; public bool Done; }
        public sealed class Message { public string Text; public bool Read; }
        public enum Page { Home, Inbox, Message, Today, Map }

        public readonly List<Note> Notes = new List<Note>();
        /// <summary>Everything that has come in, newest first.</summary>
        public readonly List<Message> Inbox = new List<Message>();
        /// <summary>The phone is in the hand.</summary>
        public bool Out { get; private set; }
        public bool Ringing => _ringing != null;
        public bool InCall { get; private set; }
        /// <summary>Ringing the other end.</summary>
        public bool Dialling { get; private set; }
        public int Unread { get { int n = 0; foreach (Message m in Inbox) if (!m.Read) n++; return n; } }
        public Page Showing { get; private set; }
        /// <summary>Which line the mark is on (home, inbox), or how far down a message has been read.</summary>
        public int Cursor { get; private set; }
        /// <summary>Which message is open.</summary>
        public int Open { get; private set; }
        public bool Torch { get; private set; }
        /// <summary>Something to say across the screen for a moment ("NO SIGNAL").</summary>
        public string Flash => _flashFor > 0f ? _flash : "";
        /// <summary>Who is ringing or on the line.</summary>
        public string Caller => _caller;
        /// <summary>The last text to come in, or a missed call.</summary>
        public string LastText => Inbox.Count > 0 ? Inbox[0].Text : "";
        public float CallSeconds { get; private set; }
        /// <summary>It has come up by itself to be looked at: it is ringing, or a text has just arrived.</summary>
        public bool Glancing => (Ringing && Coverage.Bars > 0) || _glance > 0f;
        /// <summary>Changes whenever what is on the screen might have.</summary>
        public int Stamp { get; private set; }
        public TimeOfDay Clock { get; private set; }

        public static readonly string[] HomeLines = { "MESSAGES", "TODAY", "MAP", "CALL MARTA", "TORCH" };

        /// <summary>The map's zoom levels, metres across; 0 shows the whole road network (<see cref="PhoneMap"/>).</summary>
        [Tooltip("The map's zoom levels in metres across the screen; 0 = the whole road network.")]
        public float[] MapSpans = { 250f, 600f, 1500f, 0f };
        [Tooltip("How many times a second the open map is redrawn.")]
        public float MapRedraw = 4f;
        /// <summary>Which of <see cref="MapSpans"/> the map is at.</summary>
        public int MapZoom { get; private set; } = 1;

        private DeliveryGame _game;
        private PhoneHandset _handset;
        private float _glance, _lookForClock, _flashFor, _wheel;
        private string _caller = "", _flash = "";
        private readonly Queue<string> _waitingTexts = new Queue<string>();
        private string _ringing;
        private Action _afterCall;
        private float _ringFor, _measureIn;
        private AudioSource _sound, _voice;
        private AudioHighPassFilter _bandLow;
        private AudioLowPassFilter _bandHigh;
        [Tooltip("Loudness of the caller's babble in the earpiece (PhoneVoice) when a line has no recording, 0..1. Recorded lines use VoiceLines.PhoneVolume.")]
        public float VoiceVolume = 0.7f;
        private AudioClip _ring, _beep, _key, _tone;

        private void Awake()
        {
            Instance = this;
            _game = GetComponent<DeliveryGame>();
            _sound = gameObject.AddComponent<AudioSource>();
            _sound.playOnAwake = false;
            _sound.spatialBlend = 0f;
            // The voice is on a child of its own: its band filters must not touch the ring and the key beeps.
            var earpiece = new GameObject("Earpiece");
            earpiece.transform.SetParent(transform, false);
            _voice = earpiece.AddComponent<AudioSource>();
            _voice.playOnAwake = false;
            _voice.spatialBlend = 0f;
            _voice.volume = VoiceVolume;
            _bandLow = earpiece.AddComponent<AudioHighPassFilter>();
            _bandHigh = earpiece.AddComponent<AudioLowPassFilter>();
            _bandLow.enabled = _bandHigh.enabled = false;
            _ring = Tone("ring", new[] { 1319f, 1568f, 1319f, 1568f, 0f, 1319f, 1568f, 1319f, 1568f, 0f, 0f, 0f }, 0.09f);
            _beep = Tone("beep", new[] { 1760f, 0f, 1760f }, 0.07f);
            _key = Tone("key", new[] { 1245f }, 0.035f);
            _tone = Tone("ringback", new[] { 425f, 425f, 425f, 425f, 0f, 0f, 0f, 0f, 425f, 425f, 425f, 425f, 0f, 0f }, 0.16f);
        }

        private void OnDestroy()
        {
            if (_handset != null) Destroy(_handset.gameObject);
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
            if (Ringing || InCall || Dialling) { after?.Invoke(); return; }
            _ringing = id;
            _caller = caller;
            _afterCall = after;
            _ringFor = 0f;
            Stamp++;
        }

        /// <summary>A text message. It arrives when the phone next has a bar.</summary>
        public void Text(string text) => _waitingTexts.Enqueue(text);

        /// <summary>Take it out or put it away.</summary>
        public void Show(bool on)
        {
            Out = on;
            Stamp++;
            if (!on) return;
            // Something unread: that is what it was taken out for.
            Showing = Page.Home;
            Cursor = 0;
            for (int i = 0; i < Inbox.Count; i++)
                if (!Inbox[i].Read) { Read(i); break; }
        }

        public void SetNotes(params string[] lines)
        {
            Notes.Clear();
            foreach (string line in lines) Notes.Add(new Note { Text = line });
            Stamp++;
        }

        public void Tick(int index)
        {
            if (index >= 0 && index < Notes.Count) Notes[index].Done = true;
            Stamp++;
        }

        private void Read(int index)
        {
            Open = index;
            Inbox[index].Read = true;
            Showing = Page.Message;
            Cursor = 0;
        }

        private void Arrive(string text)
        {
            Inbox.Insert(0, new Message { Text = text });
            if (Inbox.Count > 12) Inbox.RemoveAt(Inbox.Count - 1);
            if (Showing == Page.Message) Open++;
            _glance = 7f;
            Stamp++;
        }

        private void Say(string words)
        {
            _flash = words;
            _flashFor = 2.2f;
            Stamp++;
        }

        private IEnumerator Speak(DialogueLines.Line[] lines)
        {
            InCall = true;
            CallSeconds = 0f;
            _sound.Stop();
            Stamp++;
            foreach (DialogueLines.Line line in lines)
            {
                // Heard in the earpiece: the recorded line through the phone's band if there is one (VoiceLines),
                // otherwise babble, not words. The subtitle keeps every word either way: it is there so nothing is missed.
                AudioClip recorded = VoiceLines.Clip(line.Key);
                VoiceLines.Log(line.Key, recorded);
                VoiceLines table = VoiceLines.Table;
                float seconds = recorded != null ? recorded.length + table.PhoneGap : 1.1f + line.Text.Length * 0.058f;
                Subtitle.Say(VoiceLines.Words(line.Key, line.Text), seconds + 0.3f, line.Speaker);
                AudioClip voice = recorded != null ? recorded : PhoneVoice.Babble(line.Speaker, line.Text, seconds);
                _bandLow.enabled = _bandHigh.enabled = recorded != null;
                if (recorded != null) { _bandLow.cutoffFrequency = table.PhoneHighPass; _bandHigh.cutoffFrequency = table.PhoneLowPass; }
                _voice.volume = recorded != null ? table.PhoneVolume : VoiceVolume;
                _voice.clip = voice;
                _voice.Play();
                // A lost line cuts the words off where they are.
                for (float t = 0f; t < seconds && Coverage.Bars > 0; t += Time.deltaTime) yield return null;
                _voice.Stop();
                _voice.clip = null;
                if (recorded == null) Destroy(voice);
                if (Coverage.Bars == 0) { Subtitle.Say("CALL LOST", 2.5f); break; }
            }
            InCall = false;
            Stamp++;
            Action after = _afterCall;
            _afterCall = null;
            after?.Invoke();
        }

        /// <summary>Ring the dispatcher: she says what is next.</summary>
        private IEnumerator Dial()
        {
            Dialling = true;
            _caller = "MARTA";
            Stamp++;
            _sound.clip = _tone; _sound.loop = false; _sound.Play();
            yield return new WaitForSeconds(2.6f);
            Dialling = false;
            int next = Notes.FindIndex(n => !n.Done);
            yield return Speak(DialogueLines.Dial(next));
        }

        // ------------------------------------------------------------------ the keys

        private int _devStep;
        private bool _devOpen, _devBack;
        /// <summary>Press its keys from outside the game (the editor's remote, while developing).</summary>
        public void DevPress(int step, bool open, bool back = false)
        {
            if (!BreakerBuild.Dev) return;
            _devStep = step; _devOpen = open; _devBack = back;
        }

        /// <summary>Turn the real mouse's wheel or press its buttons from outside the game (the editor's remote, while
        /// developing), through the input system, so the phone's mouse path is what gets tried.</summary>
        public void DevMouse(string what)
        {
            if (!BreakerBuild.Dev) return;
            StartCoroutine(DevMouseRun(what));
        }

        private System.Collections.IEnumerator DevMouseRun(string what)
        {
            UnityEngine.InputSystem.Mouse mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse == null) yield break;
            UnityEngine.Cursor.lockState = CursorLockMode.Locked;
            var state = new UnityEngine.InputSystem.LowLevel.MouseState();
            if (what == "wheelup") state.scroll = new Vector2(0f, 120f);
            else if (what == "wheeldown") state.scroll = new Vector2(0f, -120f);
            else if (what == "lmb") state = state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Left);
            else if (what == "rmb") state = state.WithButton(UnityEngine.InputSystem.LowLevel.MouseButton.Right);
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, state);
            yield return null;
            yield return null;
            UnityEngine.InputSystem.InputSystem.QueueStateEvent(mouse, new UnityEngine.InputSystem.LowLevel.MouseState());
        }

        private const float WheelGap = 0.08f;

        /// <summary>The phone is out and listening to its keys, so the mouse's wheel and buttons belong to it.</summary>
        private bool _devAnswer;
        /// <summary>Developer builds: answer a ringing phone as the phone key would (editor remote).</summary>
        public void DevAnswer() { if (BreakerBuild.Dev && Ringing) _devAnswer = true; }

        public bool TakesMouse => Out && !Ringing && !InCall && !Dialling;

        private void Keys()
        {
            UnityEngine.InputSystem.Mouse mouse = UnityEngine.InputSystem.Mouse.current;
            bool locked = UnityEngine.Cursor.lockState == CursorLockMode.Locked;
            int step = (Controls.PhoneDown.Pressed ? 1 : 0) - (Controls.PhoneUp.Pressed ? 1 : 0) + _devStep;
            // the wheel: one line per notch, whatever size the platform reports a notch as (1 or 120);
            // a touchpad's stream of small deltas moves a line at most every WheelGap seconds
            _wheel = Mathf.Max(0f, _wheel - Time.unscaledDeltaTime);
            if (mouse != null && locked)
            {
                float notch = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(notch) > 0.01f && _wheel <= 0f) { step -= (int)Mathf.Sign(notch); _wheel = WheelGap; }
            }
            bool open = _devOpen || Controls.PhoneOk.Pressed || (mouse != null && locked && mouse.leftButton.wasPressedThisFrame);
            bool back = _devBack || Controls.PhoneBack.Pressed || (mouse != null && locked && mouse.rightButton.wasPressedThisFrame);
            _devStep = 0; _devOpen = false; _devBack = false;
            if (step == 0 && !open && !back) return;
            _sound.PlayOneShot(_key);
            Stamp++;
            switch (Showing)
            {
                case Page.Home:
                    Cursor = (Cursor + step + HomeLines.Length) % HomeLines.Length;
                    if (back) { Show(false); return; }
                    if (!open) return;
                    if (Cursor == 0) { if (Inbox.Count > 0) { Showing = Page.Inbox; Cursor = 0; } else Say("NO MESSAGES"); }
                    else if (Cursor == 1) { Showing = Page.Today; Cursor = 0; }
                    else if (Cursor == 2) { Showing = Page.Map; Cursor = 0; }
                    else if (Cursor == 3) { if (Coverage.Bars > 0) StartCoroutine(Dial()); else Say("NO SIGNAL"); }
                    else Torch = !Torch;
                    return;
                case Page.Inbox:
                    if (Inbox.Count > 0) Cursor = Mathf.Clamp(Cursor + step, 0, Inbox.Count - 1);
                    if (back) { Showing = Page.Home; Cursor = 0; }
                    else if (open && Inbox.Count > 0) Read(Cursor);
                    return;
                case Page.Message:
                    Cursor = Mathf.Max(0, Cursor + step + (open ? 1 : 0));
                    if (back) { Showing = Page.Inbox; Cursor = Mathf.Clamp(Open, 0, Mathf.Max(0, Inbox.Count - 1)); }
                    return;
                case Page.Map:
                    // up/down or OK step the zoom; back goes home with the mark left on MAP
                    if (MapSpans.Length > 0) MapZoom = ((MapZoom + step + (open ? 1 : 0)) % MapSpans.Length + MapSpans.Length) % MapSpans.Length;
                    if (back) { Showing = Page.Home; Cursor = 2; }
                    return;
                default:
                    if (back || open) { Showing = Page.Home; Cursor = 1; }
                    return;
            }
        }

        private void Update()
        {
            if (_handset == null)
            {
                _handset = new GameObject("Phone handset").AddComponent<PhoneHandset>();
                _handset.Phone = this;
            }
            float dt = Time.deltaTime;
            _lookForClock -= dt;
            if (Clock == null && _lookForClock <= 0f) { _lookForClock = 2f; Clock = FindFirstObjectByType<TimeOfDay>(); }
            if (InCall) CallSeconds += dt;
            _glance -= dt;
            if (_flashFor > 0f) { _flashFor -= dt; if (_flashFor <= 0f) Stamp++; }

            _measureIn -= dt;
            if (_measureIn <= 0f && _game != null) { _measureIn = 0.5f; Coverage.Measure(_game.Here()); }

            // Texts come through as soon as there is a bar.
            if (_waitingTexts.Count > 0 && Coverage.Bars > 0)
            {
                Arrive(_waitingTexts.Dequeue());
                _sound.PlayOneShot(_beep);
            }

            // Ringing: only with a bar; twenty seconds, then it rings out.
            if (_ringing != null && Coverage.Bars > 0)
            {
                if (!_sound.isPlaying) { _sound.clip = _ring; _sound.loop = true; _sound.Play(); }
                _ringFor += dt;
                if (Controls.PhoneKey.Pressed || _devAnswer)
                {
                    _devAnswer = false;
                    string id = _ringing;
                    _ringing = null;
                    _sound.loop = false;
                    StartCoroutine(Speak(DialogueLines.Call(id)));
                }
                else if (_ringFor > 20f)
                {
                    _ringing = null;
                    _sound.Stop();
                    _sound.loop = false;
                    Arrive($"1 MISSED CALL: {_caller}");
                    _glance = 4f;
                    Action after = _afterCall;
                    _afterCall = null;
                    after?.Invoke();
                }
            }
            else if (InCall || Dialling) { }
            else if (Controls.PhoneKey.Pressed) Show(!Out);
            else if (Out) Keys();
        }
    }
}
