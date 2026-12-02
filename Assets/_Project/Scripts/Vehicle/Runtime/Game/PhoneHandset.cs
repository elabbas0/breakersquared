using System.Collections.Generic;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The phone as a thing in the hand: a candybar handset with a green dot screen, held up in front of the eyes
    /// to be read, glanced at when it rings or a text comes in, and at the ear during a call. What is on the screen
    /// is drawn dot by dot from what <see cref="Phone"/> knows; nothing of it is on the HUD.
    /// <para>Made by <see cref="Phone"/> at run time. It follows the camera; the body's right arm reaches for it
    /// (<see cref="PlayerBody.Holding"/>).</para>
    /// </summary>
    [DefaultExecutionOrder(300)]
    public sealed class PhoneHandset : MonoBehaviour
    {
        public Phone Phone;

        /// <summary>Dots across and down the screen.</summary>
        public const int Wide = 168, High = 126;
        private const float Size = 1.15f;                   // a brick of a phone
        private const int Columns = 27, LineStep = 9;

        private static readonly Color32 Ground = new Color32(118, 153, 92, 255), Dot = new Color32(18, 31, 15, 255), Faint = new Color32(98, 130, 78, 255);

        private Texture2D _picture;
        private Color32[] _dots;
        private string _shown;
        private Renderer _screen;
        private Transform _model;
        private Vector3 _at = new Vector3(0.14f, -0.5f, 0.12f);
        private Quaternion _turn = Quaternion.Euler(60f, 0f, 0f);
        private PlayerBody _body;
        private float _lookForBody;

        // Where it is held, in the camera's own space: put away, glanced at, read, at the ear.
        private static readonly Vector3 Pocket = new Vector3(0.16f, -0.50f, 0.10f), Glance = new Vector3(0.115f, -0.085f, 0.25f), Read = new Vector3(0.032f, -0.03f, 0.165f), Ear = new Vector3(0.135f, -0.015f, 0.105f);
        private static readonly Quaternion PocketTurn = Quaternion.Euler(70f, 20f, 0f), GlanceTurn = Quaternion.Euler(14f, 16f, -6f), ReadTurn = Quaternion.Euler(9f, 6f, -2f), EarTurn = Quaternion.Euler(6f, 78f, 12f);

        // ------------------------------------------------------------------ dot letters

        private static readonly Dictionary<char, string> Glyphs = new Dictionary<char, string>
        {
            ['A'] = "01110100011000111111100011000110001", ['B'] = "11110100011000111110100011000111110", ['C'] = "01110100011000010000100001000101110",
            ['D'] = "11110100011000110001100011000111110", ['E'] = "11111100001000011110100001000011111", ['F'] = "11111100001000011110100001000010000",
            ['G'] = "01110100011000010111100011000101111", ['H'] = "10001100011000111111100011000110001", ['I'] = "01110001000010000100001000010001110",
            ['J'] = "00111000100001000010000101001001100", ['K'] = "10001100101010011000101001001010001", ['L'] = "10000100001000010000100001000011111",
            ['M'] = "10001110111010110101100011000110001", ['N'] = "10001110011010110011100011000110001", ['O'] = "01110100011000110001100011000101110",
            ['P'] = "11110100011000111110100001000010000", ['Q'] = "01110100011000110001101011001001101", ['R'] = "11110100011000111110101001001010001",
            ['S'] = "01111100001000001110000010000111110", ['T'] = "11111001000010000100001000010000100", ['U'] = "10001100011000110001100011000101110",
            ['V'] = "10001100011000110001100010101000100", ['W'] = "10001100011000110101101011101110001", ['X'] = "10001100010101000100010101000110001",
            ['Y'] = "10001100010101000100001000010000100", ['Z'] = "11111000010001000100010001000011111",
            ['0'] = "01110100011001110101110011000101110", ['1'] = "00100011000010000100001000010001110", ['2'] = "01110100010000100010001000100011111",
            ['3'] = "11110000010000101110000010000111110", ['4'] = "00010001100101010010111110001000010", ['5'] = "11111100001111000001000011000101110",
            ['6'] = "00110010001000011110100011000101110", ['7'] = "11111000010001000100010000100001000", ['8'] = "01110100011000101110100011000101110",
            ['9'] = "01110100011000101111000010001001100",
            ['.'] = "00000000000000000000000000011000110", [','] = "00000000000000000000001100010001000", [':'] = "00000001100011000000001100011000000",
            ['-'] = "00000000000000011111000000000000000", ['\''] = "00100001000100000000000000000000000", ['!'] = "00100001000010000100001000000000100",
            ['?'] = "01110100010000100010001000000000100", ['/'] = "00001000010001000100010001000010000", ['+'] = "00000001000010011111001000010000000",
            ['['] = "01110010000100001000010000100001110", [']'] = "01110000100001000010000100001001110", ['>'] = "01000001000001000001000100010001000",
        };

        private void Put(int x, int y, Color32 c)
        {
            // y counted down from the top of the screen.
            if (x < 0 || y < 0 || x >= Wide || y >= High) return;
            _dots[(High - 1 - y) * Wide + x] = c;
        }

        private void Box(int x, int y, int w, int h, Color32 c)
        {
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++) Put(x + i, y + j, c);
        }

        private void Write(int x, int y, string text, int scale = 1, bool inverse = false)
        {
            Color32 ink = inverse ? Ground : Dot;
            foreach (char raw in text)
            {
                char c = char.ToUpperInvariant(raw);
                if (c == '…' || c == '·') c = '.';
                if (Glyphs.TryGetValue(c, out string g))
                    for (int row = 0; row < 7; row++)
                        for (int col = 0; col < 5; col++)
                            if (g[row * 5 + col] == '1') Box(x + col * scale, y + row * scale, scale, scale, ink);
                x += 6 * scale;
            }
        }

        private void Centre(int y, string text, int scale = 1) => Write((Wide - (text.Length * 6 - 1) * scale) / 2, y, text, scale);

        private static List<string> Wrap(string text, int width)
        {
            var lines = new List<string>();
            foreach (string paragraph in text.Split('\n'))
            {
                string indent = paragraph.StartsWith("  ") ? "  " : "", line = "";
                foreach (string word in paragraph.Trim().Split(' '))
                {
                    if (word.Length == 0) continue;
                    if (line.Length > 0 && indent.Length + line.Length + 1 + word.Length > width) { lines.Add(indent + line); line = ""; }
                    line = line.Length == 0 ? word : line + " " + word;
                }
                lines.Add(indent + line);
            }
            return lines;
        }

        // ------------------------------------------------------------------ what the screen shows

        private void Draw(string clock, int bars, bool blink)
        {
            for (int i = 0; i < _dots.Length; i++) _dots[i] = Ground;
            // The top line: the time, an envelope for something unread, the bars.
            Write(3, 2, clock);
            if (Phone.Unread > 0)
            {
                Box(70, 2, 11, 7, Dot); Box(71, 3, 9, 5, Ground);
                for (int k = 0; k < 5; k++) { Put(71 + k, 3 + k * 4 / 5, Dot); Put(79 - k, 3 + k * 4 / 5, Dot); }
            }
            if (bars <= 0) Write(Wide - 57, 2, "NO SIGNAL");
            else
                for (int b = 0; b < 4; b++)
                {
                    int tall = 2 + b * 2;
                    Box(Wide - 24 + b * 5, 9 - tall, 3, tall, b < bars ? Dot : Faint);
                }
            Box(2, 11, Wide - 4, 1, Dot);

            if (Phone.Ringing && bars > 0)
            {
                Centre(26, Phone.Caller, 3);
                if (blink) Centre(60, "CALLING");
                Box(0, High - 14, Wide, 14, Dot);
                Write(4, High - 11, $"[{Controls.PhoneKey.Key}] ANSWER", 1, true);
                return;
            }
            if (Phone.InCall)
            {
                Centre(26, Phone.Caller, 3);
                Centre(60, "ON THE LINE");
                int s = Mathf.FloorToInt(Phone.CallSeconds);
                Centre(74, $"{s / 60:00}:{s % 60:00}");
                return;
            }

            int y = 15;
            string message = Phone.LastText;
            if (message.Length == 0) { Write(3, y, "NO MESSAGES"); y += LineStep; }
            else
                foreach (string line in Wrap(message, Columns))
                {
                    if (y > High - 46) { Write(3, y, "..."); y += LineStep; break; }
                    Write(3, y, line);
                    y += LineStep;
                }
            if (Phone.Notes.Count == 0) return;
            y += 2;
            Box(0, y, Wide, 9, Dot);
            Write(3, y + 1, "TODAY", 1, true);
            y += 12;
            foreach (Phone.Note note in Phone.Notes)
                foreach (string line in Wrap((note.Done ? "[X] " : "[ ] ") + note.Text, Columns))
                {
                    if (y > High - 8) return;
                    Write(3, y, line);
                    y += LineStep;
                }
        }

        // ------------------------------------------------------------------ the thing itself

        private static readonly Vector3[] Faces =
        {
            Vector3.right, Vector3.up, Vector3.forward, Vector3.left, Vector3.forward, Vector3.up,
            Vector3.up, Vector3.forward, Vector3.right, Vector3.down, Vector3.right, Vector3.forward,
            Vector3.forward, Vector3.right, Vector3.up, Vector3.back, Vector3.up, Vector3.right,
        };

        private static void AddBox(List<Vector3> v, List<Vector3> n, List<int> t, Vector3 centre, Vector3 size)
        {
            for (int f = 0; f < 6; f++)
            {
                Vector3 nn = Faces[f * 3], u = Faces[f * 3 + 1], w = Faces[f * 3 + 2];
                float hn = Mathf.Abs(Vector3.Dot(nn, size)) * 0.5f, hu = Mathf.Abs(Vector3.Dot(u, size)) * 0.5f, hw = Mathf.Abs(Vector3.Dot(w, size)) * 0.5f;
                int first = v.Count;
                for (int c = 0; c < 4; c++)
                {
                    float su = c == 1 || c == 2 ? 1f : -1f, sw = c >= 2 ? 1f : -1f;
                    v.Add(centre + nn * hn + u * (su * hu) + w * (sw * hw));
                    n.Add(nn);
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

        private Renderer Part(string name, List<Vector3> v, List<Vector3> n, List<int> t, Material m, List<Vector2> uv = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(_model, false);
            var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            if (uv != null) mesh.SetUVs(0, uv);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        private void Awake()
        {
            _model = new GameObject("Model").transform;
            _model.SetParent(transform, false);
            _model.localScale = Vector3.one * Size;

            // The case: the screen is on the face at −Z, the top of the phone at +Y.
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            AddBox(v, n, t, Vector3.zero, new Vector3(0.056f, 0.120f, 0.018f));
            AddBox(v, n, t, new Vector3(0f, 0.0625f, 0f), new Vector3(0.050f, 0.005f, 0.016f));          // shoulders, top and bottom
            AddBox(v, n, t, new Vector3(0f, -0.0625f, 0f), new Vector3(0.048f, 0.005f, 0.015f));
            AddBox(v, n, t, new Vector3(0.019f, 0.074f, 0.003f), new Vector3(0.009f, 0.020f, 0.009f));   // the aerial stub
            AddBox(v, n, t, new Vector3(0f, 0.028f, -0.0092f), new Vector3(0.052f, 0.042f, 0.001f));     // the screen's surround
            Part("Case", v, n, t, Plain("PhoneCase", new Color(0.085f, 0.095f, 0.115f), 0.5f));

            v = new List<Vector3>(); n = new List<Vector3>(); t = new List<int>();
            AddBox(v, n, t, new Vector3(0f, 0.0535f, -0.0092f), new Vector3(0.014f, 0.002f, 0.001f));    // the earpiece
            AddBox(v, n, t, new Vector3(0f, -0.004f, -0.0098f), new Vector3(0.022f, 0.009f, 0.002f));    // the wide key under the screen
            for (int e = -1; e <= 1; e += 2) AddBox(v, n, t, new Vector3(e * 0.019f, -0.004f, -0.0098f), new Vector3(0.009f, 0.007f, 0.002f));
            for (int row = 0; row < 4; row++)
                for (int col = -1; col <= 1; col++)
                    AddBox(v, n, t, new Vector3(col * 0.0165f, -0.0175f - row * 0.0115f, -0.0098f), new Vector3(0.0125f, 0.0075f, 0.002f));
            Part("Keys", v, n, t, Plain("PhoneKeys", new Color(0.50f, 0.52f, 0.50f), 0.35f));

            // The screen: a picture of dots, lit from behind.
            _dots = new Color32[Wide * High];
            _picture = new Texture2D(Wide, High, TextureFormat.RGBA32, false) { name = "PhoneScreen", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            Material lit = Resources.Load<Material>("Phone/PhoneScreen");
            Material screen = lit != null ? new Material(lit) { hideFlags = HideFlags.HideAndDontSave } : Plain("PhoneScreen", Color.white, 0.6f);
            screen.SetTexture("_BaseColorMap", _picture);
            screen.SetTexture("_MainTex", _picture);
            screen.SetTexture("_EmissiveColorMap", _picture);
            const float sw = 0.023f, sh = 0.01725f, sy = 0.028f, sz = -0.0099f;
            v = new List<Vector3> { new Vector3(-sw, sy - sh, sz), new Vector3(-sw, sy + sh, sz), new Vector3(sw, sy + sh, sz), new Vector3(sw, sy - sh, sz) };
            n = new List<Vector3> { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            t = new List<int> { 0, 1, 2, 0, 2, 3 };
            _screen = Part("Screen", v, n, t, screen, new List<Vector2> { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) });
            _model.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_picture != null) Destroy(_picture);
            if (_body != null) _body.Holding = false;
        }

        private void LateUpdate()
        {
            if (Phone == null) return;
            Camera cam = Camera.main;
            if (cam == null) return;
            float dt = Time.deltaTime;

            // Which way it is held.
            Vector3 want = Pocket;
            Quaternion wantTurn = PocketTurn;
            bool up = true;
            if (Phone.InCall) { want = Ear; wantTurn = EarTurn; }
            else if (Phone.Out) { want = Read; wantTurn = ReadTurn; }
            else if (Phone.Glancing) { want = Glance; wantTurn = GlanceTurn; }
            else up = false;
            float k = 1f - Mathf.Exp(-dt * (up ? 9f : 7f));
            _at = Vector3.Lerp(_at, want, k);
            _turn = Quaternion.Slerp(_turn, wantTurn, k);
            bool show = up || (_at - Pocket).sqrMagnitude > 0.02f * 0.02f;
            if (_model.gameObject.activeSelf != show) _model.gameObject.SetActive(show);

            // A hand that is walking does not hold still.
            float sway = Mathf.Sin(Time.time * 1.7f) * 0.0015f;
            transform.SetPositionAndRotation(cam.transform.TransformPoint(_at + new Vector3(sway, sway * 0.6f, 0f)), cam.transform.rotation * _turn);

            // The arm that holds it.
            _lookForBody -= dt;
            if (_body == null && _lookForBody <= 0f)
            {
                _lookForBody = 1f;
                foreach (PlayerBody b in FindObjectsByType<PlayerBody>(FindObjectsSortMode.None))
                    if (!b.Remote) { _body = b; break; }
            }
            if (_body != null)
            {
                _body.Holding = show;
                _body.HoldWrist = transform.TransformPoint(new Vector3(0.012f, -0.095f, 0.03f) * Size);
                _body.HoldElbow = cam.transform.rotation * new Vector3(0.6f, -0.75f, -0.25f);
            }
            if (!show) return;

            TimeOfDay clock = Phone.Clock;
            int hh = clock != null ? Mathf.FloorToInt(clock.Hours) : 0, mm = clock != null ? Mathf.FloorToInt((clock.Hours - hh) * 60f) : 0;
            bool blink = Mathf.Repeat(Time.unscaledTime, 0.9f) < 0.55f;
            string time = $"{hh:00}:{mm:00}";
            // Only draw when something on it has changed.
            string now = $"{time}|{Coverage.Bars}|{Phone.Ringing}|{blink && Phone.Ringing}|{Phone.InCall}|{(Phone.InCall ? Mathf.FloorToInt(Phone.CallSeconds) : 0)}|{Phone.Unread}|{Phone.LastText}|{Phone.NotesStamp}";
            if (now == _shown) return;
            _shown = now;
            Draw(time, Coverage.Bars, blink);
            _picture.SetPixels32(_dots);
            _picture.Apply(false);
        }
    }
}
