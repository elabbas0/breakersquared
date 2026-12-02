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

        private const float Radius = 0.040f, Tall = 0.088f, SipTime = 3.1f;
        private Transform _model;
        private PlayerRig _rig;
        private PlayerBody _body;
        private float _sip = -1f, _seen, _lookFor, _putAway;
        private bool _drunk;
        private Action _onDrunk;
        private Vector3 _at;
        private Quaternion _turn = Quaternion.identity;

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
        }

        /// <summary>Raise it and drink. <paramref name="drunk"/> runs when it is at the mouth. Standing with empty hands, the mug is taken up for the sip and put away after.</summary>
        public void Sip(Action drunk = null)
        {
            if (Sipping) { drunk?.Invoke(); return; }
            if (!Out) { Out = true; _putAway = SipTime + 0.6f; }
            _sip = 0f;
            _drunk = false;
            _onDrunk = drunk;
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

        private static float Ease(float t) => t <= 0f ? 0f : t >= 1f ? 1f : t * t * (3f - 2f * t);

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
            // Standing up from the table leaves it there; so does getting into a cab.
            if (Out && !_rig.Perched && !Sipping && _putAway <= 0f) Out = false;
            if (_rig.Seated) { Out = false; _sip = -1f; }

            _seen = Mathf.MoveTowards(_seen, Out ? 1f : 0f, dt * 5f);
            bool show = _seen > 0.01f;
            if (_model.gameObject.activeSelf != show) _model.gameObject.SetActive(show);
            _model.localScale = Vector3.one * Mathf.Lerp(0.6f, 1f, _seen);

            // The sip: up, tipped more and more, held, down.
            float up = 0f, tip = 0f;
            if (Sipping)
            {
                _sip += dt / SipTime;
                up = Ease(Mathf.InverseLerp(0f, 0.30f, _sip)) * (1f - Ease(Mathf.InverseLerp(0.72f, 1f, _sip)));
                tip = Ease(Mathf.InverseLerp(0.22f, 0.55f, _sip)) * (1f - Ease(Mathf.InverseLerp(0.66f, 0.82f, _sip)));
                if (!_drunk && _sip >= 0.5f) { _drunk = true; Action done = _onDrunk; _onDrunk = null; done?.Invoke(); }
                if (_sip >= 1f) _sip = -1f;
            }

            // The phone has first call on the hand.
            Phone phone = Phone.Instance;
            bool phoneBusy = phone != null && (phone.Out || phone.Glancing || phone.InCall || phone.Dialling || phone.Torch);
            if (phoneBusy && Sipping) { _sip = -1f; up = 0f; tip = 0f; _onDrunk = null; }
            bool outside = _rig.Orbit;
            Vector3 eyes = outside || _rig.Perched ? (_rig.Perched ? _rig.Perch.position : _rig.transform.position + Vector3.up * _rig.EyeHeight) : cam.transform.position;
            Quaternion body = Quaternion.Euler(0f, _rig.Perched ? _rig.Perch.eulerAngles.y : outside ? _rig.transform.eulerAngles.y : cam.transform.eulerAngles.y, 0f);

            // Where it rests (on the table by the right hand when seated, at the belt when standing) and where the mouth is.
            Vector3 rest = _rig.Perched ? new Vector3(0.17f, -(_rig.PerchHeight - 0.7675f - Tall * 0.5f), 0.47f) : new Vector3(0.17f, -0.36f, 0.30f);
            Vector3 mouth = new Vector3(0.025f, -0.105f, 0.125f);
            Vector3 want = Vector3.Lerp(rest, mouth, up) + Vector3.up * (0.05f * Mathf.Sin(up * Mathf.PI));
            Quaternion wantTurn = Quaternion.Euler(-62f * tip - 8f * up, -25f * up, 0f);
            float k = 1f - Mathf.Exp(-dt * 16f);
            _at = Vector3.Lerp(_at, want, k);
            _turn = Quaternion.Slerp(_turn, wantTurn, k);
            if (!show) { _at = rest; _turn = Quaternion.identity; }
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
