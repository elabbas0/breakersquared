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
    /// The driver's mobile: an old candybar handset with a small green screen, a real thing in the hand
    /// (<see cref="PhoneHandset"/>), never a panel on the HUD. It rings when someone calls and comes up to be
    /// looked at (the phone key answers, and it goes to the ear; the call is heard as subtitles until voices are
    /// recorded), it beeps twice for a text, and taken out (the phone key) it shows the time, the signal, the last
    /// text and the list of what there is to do today, ticked off as it gets done. A call or a text can only
    /// arrive with at least one bar.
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

        /// <summary>Who is ringing or on the line.</summary>
        public string Caller => _caller;
        /// <summary>The last text to come in, or a missed call.</summary>
        public string LastText => _lastText;
        public float CallSeconds { get; private set; }
        /// <summary>It has come up by itself to be looked at: it is ringing, or a text has just arrived.</summary>
        public bool Glancing => (Ringing && Coverage.Bars > 0) || _glance > 0f;
        /// <summary>Changes whenever the notes do.</summary>
        public int NotesStamp { get; private set; }
        public TimeOfDay Clock { get; private set; }

        private DeliveryGame _game;
        private PhoneHandset _handset;
        private float _glance, _lookForClock;
        private string _lastText = "", _caller = "";
        private readonly Queue<string> _waitingTexts = new Queue<string>();
        private string _ringing;
        private Action _afterCall;
        private float _ringFor, _measureIn;
        private AudioSource _sound;
        private AudioClip _ring, _beep;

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
            NotesStamp++;
        }

        public void Tick(int index)
        {
            if (index >= 0 && index < Notes.Count) Notes[index].Done = true;
            NotesStamp++;
        }

        private IEnumerator Speak(string id)
        {
            InCall = true;
            CallSeconds = 0f;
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

        private void Update()
        {
            if (_handset == null)
            {
                _handset = new GameObject("Phone handset").AddComponent<PhoneHandset>();
                _handset.Phone = this;
            }
            _lookForClock -= Time.deltaTime;
            if (Clock == null && _lookForClock <= 0f) { _lookForClock = 2f; Clock = FindFirstObjectByType<TimeOfDay>(); }
            if (InCall) CallSeconds += Time.deltaTime;
            _glance -= Time.deltaTime;

            _measureIn -= Time.deltaTime;
            if (_measureIn <= 0f && _game != null) { _measureIn = 0.5f; Coverage.Measure(_game.Here()); }

            // Texts come through as soon as there is a bar.
            if (_waitingTexts.Count > 0 && Coverage.Bars > 0)
            {
                _lastText = _waitingTexts.Dequeue();
                Unread++;
                _glance = 7f;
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
                    _glance = 4f;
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
        }
    }
}
