using System;
using System.Collections.Generic;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The enamel mug in the driver's hand: resting on the table or at the belt, and raised to the mouth for a sip.
    /// Held the way the phone is held: the mug has a size, the palm is laid against its side and the fingers close
    /// until they touch it (<see cref="PlayerBody.SolveHold"/>). The phone wins the hand: taken out, ringing or on
    /// a call, the hand leaves the mug where it stands. See <c>design/ux/morning-at-the-table.md</c>.
    /// </summary>
    [DefaultExecutionOrder(290)]
    public sealed class HeldCup : MonoBehaviour
    {
        public static HeldCup Instance { get; private set; }

        /// <summary>The mug is out (on the table by the hand, or in it).</summary>
        public bool Out { get; private set; }
        /// <summary>It has the right hand now.</summary>
        public bool InHand { get; private set; }
        public bool Sipping => _sip >= 0f;

        private const float Radius = 0.040f, Tall = 0.088f, SipTime = 3.1f, BlowTime = 4.3f, PlaceTime = 0.62f;
        private Transform _model;
        private PlayerRig _rig;
        private PlayerBody _body;
        private float _sip = -1f, _seen, _lookFor, _putAway, _sipLength = SipTime, _place = -1f, _fidgetIn = 3f;
        private bool _drunk, _blow, _hot = true;
        private Action _onDrunk;
        private Vector3 _at;
        private Quaternion _turn = Quaternion.identity;
        private Lively.Spring3 _follow;
        private Lively.Spring _fidget;
        private float _fidgetTo;
        private static readonly Lively.Feel CupFeel = new Lively.Feel(3.2f, 0.62f, 0f), FidgetFeel = new Lively.Feel(1.1f, 0.55f, 0f);
        /// <summary>The mug as it was left on the table when the hand let go of it.</summary>
        private GameObject _left;

        /// <summary>Being set down on the table (for getting up): the hand has not let go of it yet.</summary>
        public bool Placing => _place >= 0f;

        public static HeldCup Ensure()
        {
            if (Instance == null) Instance = new GameObject("Mug in hand").AddComponent<HeldCup>();
            return Instance;
        }

        /// <summary>Have it out (seated at the table) or not.</summary>
        public void Hold(bool on)
        {
            Out = on;
            if (!on) _putAway = 0f;
            if (on) _hot = true;
        }

        /// <summary>Set it down on the table and let go of it: a sip under way comes down first. It stays on the table as a thing.</summary>
        public void PutDown()
        {
            if (!Out || _rig == null || !_rig.Perched) { Out = false; return; }
            if (Sipping && _sip < 0.72f)
            {
                if (!_drunk) { _drunk = true; Action done = _onDrunk; _onDrunk = null; done?.Invoke(); }
                _sip = Mathf.Max(_sip, 0.72f);
            }
            _place = 0f;
        }

        /// <summary>Raise it and drink. <paramref name="drunk"/> runs when it is at the mouth. Standing with empty hands, the mug is taken up for the sip and put away after.</summary>
        public void Sip(Action drunk = null)
        {
            if (Sipping || Placing) { drunk?.Invoke(); return; }
            _blow = _hot;           // the first sip of a fresh mug is blown on first
            _hot = false;
            _sipLength = _blow ? BlowTime : SipTime;
            if (!Out) { Out = true; _putAway = _sipLength + 0.6f; }
            _sip = 0f;
            _drunk = false;
            _onDrunk = drunk;
        }

        /// <summary>Let go of it where it stands: a copy is left in the world, and the hand is empty.</summary>
        private void Leave()
        {
            if (_left != null) Destroy(_left);
            _left = Instantiate(_model.gameObject, _model.position, _model.rotation);
            _left.name = "Mug on the table";
            _left.transform.localScale = _model.lossyScale;
            _left.SetActive(true);
            _place = -1f;
            Out = false;
            _seen = 0f;
            _model.gameObject.SetActive(false);
            if (_body != null) _body.Holding = false;
        }

        private void Awake()
        {
            Instance = this;
            _model = new GameObject("Model").transform;
            _model.SetParent(transform, false);

            // An enamel mug: a can with a rolled rim, tea in it, a strap handle.
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            const int sides = 20;
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides, c = Mathf.Cos(a), s = Mathf.Sin(a);
                v.Add(new Vector3(c * Radius, -Tall * 0.5f, s * Radius)); n.Add(new Vector3(c, 0f, s));
                v.Add(new Vector3(c * Radius, Tall * 0.5f, s * Radius)); n.Add(new Vector3(c, 0f, s));
            }
            for (int i = 0; i < sides; i++) { int b = i * 2; t.Add(b); t.Add(b + 1); t.Add(b + 3); t.Add(b); t.Add(b + 3); t.Add(b + 2); }
            int inside = v.Count;          // the inside wall, seen from above
            for (int i = 0; i <= sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides, c = Mathf.Cos(a), s = Mathf.Sin(a);
                v.Add(new Vector3(c * (Radius - 0.002f), Tall * 0.5f - 0.03f, s * (Radius - 0.002f))); n.Add(new Vector3(-c, 0f, -s));
                v.Add(new Vector3(c * (Radius - 0.002f), Tall * 0.5f, s * (Radius - 0.002f))); n.Add(new Vector3(-c, 0f, -s));
            }
            for (int i = 0; i < sides; i++) { int b = inside + i * 2; t.Add(b); t.Add(b + 3); t.Add(b + 1); t.Add(b); t.Add(b + 2); t.Add(b + 3); }
            int under = v.Count;
            v.Add(new Vector3(0f, -Tall * 0.5f, 0f)); n.Add(Vector3.down);
            for (int i = 0; i <= sides; i++) { float a = i * Mathf.PI * 2f / sides; v.Add(new Vector3(Mathf.Cos(a) * Radius, -Tall * 0.5f, Mathf.Sin(a) * Radius)); n.Add(Vector3.down); }
            for (int i = 0; i < sides; i++) { t.Add(under); t.Add(under + 1 + i); t.Add(under + 2 + i); }
            Part("Mug", v, n, t, Plain("MugEnamel", new Color(0.80f, 0.78f, 0.70f), 0.72f));

            v = new List<Vector3>(); n = new List<Vector3>(); t = new List<int>();
            v.Add(new Vector3(0f, Tall * 0.5f - 0.016f, 0f)); n.Add(Vector3.up);
            for (int i = 0; i <= sides; i++) { float a = i * Mathf.PI * 2f / sides; v.Add(new Vector3(Mathf.Cos(a) * (Radius - 0.002f), Tall * 0.5f - 0.016f, Mathf.Sin(a) * (Radius - 0.002f))); n.Add(Vector3.up); }
            for (int i = 0; i < sides; i++) { t.Add(0); t.Add(2 + i); t.Add(1 + i); }
            Part("Tea", v, n, t, Plain("MugTea", new Color(0.20f, 0.09f, 0.03f), 0.9f));

            // Rim and handle in dark blue enamel. The handle is on the side away from the palm.
            v = new List<Vector3>(); n = new List<Vector3>(); t = new List<int>();
            for (int i = 0; i < sides; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / sides;
                Box(v, n, t, new Vector3(Mathf.Cos(a) * Radius, Tall * 0.5f, Mathf.Sin(a) * Radius), Quaternion.Euler(0f, -a * Mathf.Rad2Deg, 0f), new Vector3(0.004f, 0.004f, 0.0135f));
            }
            Box(v, n, t, new Vector3(-Radius - 0.012f, 0.022f, 0f), Quaternion.identity, new Vector3(0.026f, 0.006f, 0.014f));
            Box(v, n, t, new Vector3(-Radius - 0.012f, -0.022f, 0f), Quaternion.identity, new Vector3(0.026f, 0.006f, 0.014f));
            Box(v, n, t, new Vector3(-Radius - 0.024f, 0f, 0f), Quaternion.identity, new Vector3(0.006f, 0.050f, 0.014f));
            Part("Trim", v, n, t, Plain("MugTrim", new Color(0.07f, 0.11f, 0.24f), 0.7f));
            _model.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_left != null) Destroy(_left);
            if (Instance == this) Instance = null;
        }

        private static readonly Vector3[] Faces =
        {
            Vector3.right, Vector3.up, Vector3.forward, Vector3.left, Vector3.forward, Vector3.up,
            Vector3.up, Vector3.forward, Vector3.right, Vector3.down, Vector3.right, Vector3.forward,
            Vector3.forward, Vector3.right, Vector3.up, Vector3.back, Vector3.up, Vector3.right,
        };

        private static void Box(List<Vector3> v, List<Vector3> n, List<int> t, Vector3 centre, Quaternion turn, Vector3 size)
        {
            for (int f = 0; f < 6; f++)
            {
                Vector3 nn = Faces[f * 3], u = Faces[f * 3 + 1], w = Faces[f * 3 + 2];
                float hn = Mathf.Abs(Vector3.Dot(nn, size)) * 0.5f, hu = Mathf.Abs(Vector3.Dot(u, size)) * 0.5f, hw = Mathf.Abs(Vector3.Dot(w, size)) * 0.5f;
                int first = v.Count;
                for (int c = 0; c < 4; c++)
                {
                    float su = c == 1 || c == 2 ? 1f : -1f, sw = c >= 2 ? 1f : -1f;
                    v.Add(centre + turn * (nn * hn + u * (su * hu) + w * (sw * hw)));
                    n.Add(turn * nn);
                }
                t.Add(first); t.Add(first + 1); t.Add(first + 2); t.Add(first); t.Add(first + 2); t.Add(first + 3);
            }
        }

        private static Material Plain(string name, Color colour, float smoothness)
        {
            Shader sh = Shader.Find("HDRP/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            var m = new Material(sh) { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.SetColor("_BaseColor", colour);
            m.SetColor("_Color", colour);
            m.SetFloat("_Smoothness", smoothness);
            return m;
        }

        private void Part(string name, List<Vector3> v, List<Vector3> n, List<int> t, Material m)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_model, false);
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            Camera cam = Camera.main;
            if (cam == null) return;
            if (_rig == null) _rig = FindFirstObjectByType<PlayerRig>();
            if (_rig == null) return;
            _lookFor -= dt;
            if (_body == null && _lookFor <= 0f)
            {
                _lookFor = 1f;
                foreach (PlayerBody b in FindObjectsByType<PlayerBody>(FindObjectsSortMode.None))
                    if (!b.Remote) { _body = b; break; }
            }
            if (_putAway > 0f) { _putAway -= dt; if (_putAway <= 0f && !_rig.Perched) Out = false; }
            // Getting into a cab leaves it behind; getting up from the table sets it down first (PutDown).
            if (Out && !_rig.Perched && !Sipping && _putAway <= 0f) Out = false;
            if (_rig.Seated) { Out = false; _sip = -1f; _place = -1f; }

            // Seated, it is always the mug on the table the hand goes back to.
            Vector3 eyes = _rig.Orbit || _rig.Perched ? (_rig.Perched ? _rig.Perch.position : _rig.transform.position + Vector3.up * _rig.EyeHeight) : cam.transform.position;
            Quaternion body = Quaternion.Euler(0f, _rig.Perched ? _rig.Perch.eulerAngles.y : _rig.Orbit ? _rig.transform.eulerAngles.y : cam.transform.eulerAngles.y, 0f);
            if (Out && _left != null)
            {
                // Taken up again from where it was left: it starts there, not in the hand.
                _follow.Snap(Quaternion.Inverse(body) * (_left.transform.position - eyes));
                _seen = 1f;
                Destroy(_left);
                _left = null;
            }

            _seen = Mathf.MoveTowards(_seen, Out ? 1f : 0f, dt * 5f);
            bool show = _seen > 0.01f;
            if (_model.gameObject.activeSelf != show) _model.gameObject.SetActive(show);
            _model.localScale = Vector3.one * (1f - 0.4f * (1f - Lively.MinJerk(_seen)));

            // The sip: a small dip, up on an arc, (blown on, if it is fresh and hot), tipped more and more, held, down.
            float up = 0f, tip = 0f, blow = 0f, dip = 0f;
            if (Sipping)
            {
                _sip += dt / _sipLength;
                float s = _sip;
                float rise = _blow ? 0.2f : 0.3f, tipFrom = _blow ? 0.46f : 0.22f, tipTo = _blow ? 0.68f : 0.55f, tipEnd = _blow ? 0.78f : 0.82f, down = _blow ? 0.8f : 0.72f;
                dip = Lively.Bump(0f, rise * 0.45f, s);
                up = Lively.Span(rise * 0.2f, rise, s) * (1f - Lively.Span(down, 1f, s));
                if (_blow) blow = Lively.Span(rise * 0.9f, rise + 0.04f, s) * (1f - Lively.Span(0.40f, 0.47f, s));
                tip = Lively.Span(tipFrom, tipTo, s) * (1f - Lively.Span(tipTo + 0.08f, tipEnd, s));
                if (!_drunk && s >= (_blow ? 0.6f : 0.5f)) { _drunk = true; Action done = _onDrunk; _onDrunk = null; done?.Invoke(); }
                if (_sip >= 1f) _sip = -1f;
            }

            // The phone has first call on the hand.
            Phone phone = Phone.Instance;
            bool phoneBusy = phone != null && (phone.Out || phone.Glancing || phone.InCall || phone.Dialling || phone.Torch);
            if (phoneBusy && Sipping) { _sip = -1f; up = 0f; tip = 0f; _onDrunk = null; }

            // Where it rests (on the table by the right hand when seated, at the belt when standing) and where the mouth is.
            Vector3 rest = _rig.Perched ? new Vector3(0.17f, -(_rig.PerchHeight - 0.7675f - Tall * 0.5f), 0.47f) : new Vector3(0.17f, -0.36f, 0.30f);
            // Between sips at the table the hand turns it a little on the table, now this way, now that.
            bool idle = _rig.Perched && !Sipping && !Placing && !phoneBusy && !_rig.Rising;
            _fidgetIn -= dt;
            if (_fidgetIn <= 0f) { _fidgetIn = UnityEngine.Random.Range(2.5f, 6.5f); _fidgetTo = idle ? UnityEngine.Random.Range(-16f, 16f) : 0f; }
            if (!idle) _fidgetTo = 0f;
            float fidget = _fidget.Step(_fidgetTo, dt, FidgetFeel);

            // Set down for getting up: slid a little forward and out on a small arc, touched down, let go.
            Vector3 place = Vector3.zero;
            if (Placing && !Sipping)
            {
                _place += dt / PlaceTime;
                place = new Vector3(0.035f, 0f, 0.05f) * Lively.MinJerk(_place / 0.8f) + Vector3.up * (0.03f * Lively.Bump(0f, 0.85f, _place));
                if (phoneBusy || _place >= 1f) { Leave(); show = false; }
            }

            Vector3 mouth = new Vector3(0.025f, -0.105f, 0.125f) + new Vector3(0f, -0.01f, 0.045f) * blow;
            Vector3 want = Vector3.Lerp(rest + place, mouth, up) + Vector3.up * (0.05f * Mathf.Sin(up * Mathf.PI) - 0.012f * dip)
                           + new Vector3(0.002f, 0.0015f, 0f) * (blow * Mathf.Sin(Time.time * 17f));
            Quaternion wantTurn = Quaternion.Euler(-62f * tip - 8f * up + 4f * blow, -25f * up + fidget, 0f);
            float k = 1f - Mathf.Exp(-dt * 20f);
            _at = show ? _follow.Step(want, dt, CupFeel) : rest;
            if (!show) _follow.Snap(rest);
            _turn = show ? Quaternion.Slerp(_turn, wantTurn, k) : Quaternion.identity;
            transform.SetPositionAndRotation(eyes + body * _at, body * _turn);

            InHand = show && !phoneBusy;
            if (_body == null || phoneBusy) return;          // the handset is steering the arm, or there is no body to steer
            _body.Holding = InHand;
            if (!InHand) return;
            // The palm against the right side of the mug, the fingers going round the far side of it.
            Vector3 fingers = (transform.forward * 0.93f - transform.right * 0.30f + transform.up * 0.08f).normalized, back = (transform.right + transform.forward * 0.25f).normalized;
            _body.HoldTurn = Quaternion.LookRotation(fingers, back);
            _body.HoldWrist = transform.position + transform.right * (Radius + 0.016f) - transform.up * 0.004f - fingers * 0.082f;
            _body.HoldElbow = body * new Vector3(0.55f, -0.8f, -0.2f);
            _body.HoldThing = _model;
            _body.HoldHalf = new Vector3(Radius, Tall * 0.5f, Radius);
            _body.SolveHold();
        }
    }
}
