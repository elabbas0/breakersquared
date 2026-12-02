using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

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
        public const int Wide = 108, High = 144;
        private const float Size = 1.2f;                   // a brick of a phone
        private const int Columns = 17, LineStep = 9;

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

        // Where it is held, in the camera's own space: put away, glanced at, read, lighting the way.
        private static readonly Vector3 Pocket = new Vector3(0.20f, -0.46f, 0.16f), Glance = new Vector3(0.125f, -0.095f, 0.27f), Read = new Vector3(0.030f, -0.040f, 0.155f), Lamp = new Vector3(0.19f, -0.19f, 0.33f);
        private static readonly Quaternion PocketTurn = Quaternion.Euler(70f, 20f, 0f), GlanceTurn = Quaternion.Euler(14f, 16f, -6f), ReadTurn = Quaternion.Euler(8f, 7f, -2f), LampTurn = Quaternion.Euler(74f, -6f, 0f);
        private Vector3 _bob;
        private Volume _sharp;
        private Light _torch;
        private PlayerRig _rig;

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

        private void Bar(int y, string text, bool inverse)
        {
            if (inverse) Box(0, y - 1, Wide, 9, Dot);
            Write(3, y, text, 1, inverse);
        }

        private void Foot(string left, string right)
        {
            Box(0, High - 11, Wide, 11, Dot);
            Write(3, High - 9, left, 1, true);
            Write(Wide - 3 - (right.Length * 6 - 1), High - 9, right, 1, true);
        }

        private void Draw(string clock, int bars, bool blink)
        {
            for (int i = 0; i < _dots.Length; i++) _dots[i] = Ground;
            // The top line: the time, an envelope for something unread, the bars.
            Write(3, 2, clock);
            if (Phone.Unread > 0)
            {
                Box(40, 2, 11, 7, Dot); Box(41, 3, 9, 5, Ground);
                for (int k = 0; k < 5; k++) { Put(41 + k, 3 + k * 4 / 5, Dot); Put(49 - k, 3 + k * 4 / 5, Dot); }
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
                Centre(40, Phone.Caller, 3);
                if (blink) Centre(76, "CALLING");
                Foot($"{Controls.PhoneKey.Key} ANSWER", "");
                return;
            }
            if (Phone.Dialling)
            {
                Centre(40, Phone.Caller, 3);
                if (blink) Centre(76, "RINGING...");
                return;
            }
            if (Phone.InCall)
            {
                Centre(40, Phone.Caller, 3);
                Centre(76, "ON THE LINE");
                int s = Mathf.FloorToInt(Phone.CallSeconds);
                Centre(92, $"{s / 60:00}:{s % 60:00}");
                return;
            }
            if (Phone.Flash.Length > 0)
            {
                Box(6, 56, Wide - 12, 30, Dot);
                Box(8, 58, Wide - 16, 26, Ground);
                Centre(67, Phone.Flash);
                return;
            }
            // Not taken out, only glanced at: the newest message, whole.
            Phone.Page page = Phone.Out ? Phone.Showing : Phone.Page.Message;
            int open = Phone.Out ? Phone.Open : 0;
            int y = 16;
            switch (page)
            {
                case Phone.Page.Home:
                    for (int i = 0; i < Phone.HomeLines.Length; i++)
                    {
                        string line = Phone.HomeLines[i];
                        if (i == 0 && Phone.Unread > 0) line += $"  {Phone.Unread} NEW";
                        if (i == 3) line += Phone.Torch ? "  ON" : "  OFF";
                        Bar(y + i * 13, (i == Phone.Cursor ? "> " : "  ") + line, i == Phone.Cursor);
                    }
                    Foot("OPEN", "AWAY");
                    break;
                case Phone.Page.Inbox:
                    int first = Mathf.Clamp(Phone.Cursor - 4, 0, Mathf.Max(0, Phone.Inbox.Count - 10));
                    for (int i = first; i < Phone.Inbox.Count && i < first + 10; i++)
                    {
                        string head = Phone.Inbox[i].Text.Replace('\n', ' ');
                        if (head.Length > Columns - 4) head = head.Substring(0, Columns - 4);
                        Bar(y + (i - first) * 11, (Phone.Inbox[i].Read ? "  " : "+ ") + head, i == Phone.Cursor);
                    }
                    Foot("OPEN", "BACK");
                    break;
                case Phone.Page.Message:
                    if (open < 0 || open >= Phone.Inbox.Count) { Write(3, y, "NO MESSAGES"); break; }
                    List<string> lines = Wrap(Phone.Inbox[open].Text, Columns);
                    const int fit = 13;
                    int from = Phone.Out ? Mathf.Clamp(Phone.Cursor, 0, Mathf.Max(0, lines.Count - fit)) : 0;
                    for (int i = from; i < lines.Count && i < from + fit; i++) Write(3, y + (i - from) * LineStep, lines[i]);
                    if (Phone.Out) Foot(from + fit < lines.Count ? "DOWN" : "", "BACK");
                    break;
                default:
                    Bar(y, "TODAY", true);
                    y += 12;
                    if (Phone.Notes.Count == 0) Write(3, y, "NOTHING YET");
                    foreach (Phone.Note note in Phone.Notes)
                        foreach (string line in Wrap((note.Done ? "[X] " : "[ ] ") + note.Text, Columns))
                        {
                            if (y > High - 21) break;
                            Write(3, y, line);
                            y += LineStep;
                        }
                    Foot("", "BACK");
                    break;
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

        private static Material Plain(string name, Color colour, float smoothness, float metallic = 0f)
        {
            Shader sh = Shader.Find("HDRP/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            var m = new Material(sh) { name = name, hideFlags = HideFlags.HideAndDontSave };
            m.SetColor("_BaseColor", colour);
            m.SetColor("_Color", colour);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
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

            // A slim steel candybar of the mid-2000s: 44 by 106 by 12 mm, a black glass panel over the top half with
            // the screen in it, a square rocker and four keys under that, and the number keys in one flush block.
            // The screen is on the face at −Z, the top of the phone at +Y.
            const float front = -0.00585f;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            AddBox(v, n, t, Vector3.zero, new Vector3(0.0436f, 0.1020f, 0.0117f));
            AddBox(v, n, t, new Vector3(0f, 0.0520f, 0f), new Vector3(0.0400f, 0.0024f, 0.0105f));       // the ends are rounded off
            AddBox(v, n, t, new Vector3(0f, -0.0520f, 0f), new Vector3(0.0400f, 0.0024f, 0.0105f));
            AddBox(v, n, t, new Vector3(0f, -0.0105f, front - 0.0004f), new Vector3(0.0170f, 0.0150f, 0.0010f));   // the rocker's ring
            for (int row = 0; row < 4; row++)
                for (int col = -1; col <= 1; col++)
                    AddBox(v, n, t, new Vector3(col * 0.0136f, -0.0235f - row * 0.0076f, front - 0.0003f), new Vector3(0.0130f, 0.0070f, 0.0008f));
            for (int e = -1; e <= 1; e += 2) AddBox(v, n, t, new Vector3(e * 0.0158f, -0.0068f, front - 0.0003f), new Vector3(0.0100f, 0.0052f, 0.0008f));   // the two soft keys
            AddBox(v, n, t, new Vector3(0.0221f, 0.0200f, 0f), new Vector3(0.0010f, 0.0170f, 0.0030f));      // volume, on the right edge
            Part("Steel", v, n, t, Plain("PhoneSteel", new Color(0.66f, 0.67f, 0.68f), 0.62f, 0.9f));

            v = new List<Vector3>(); n = new List<Vector3>(); t = new List<int>();
            AddBox(v, n, t, new Vector3(0f, 0.0245f, front - 0.0002f), new Vector3(0.0400f, 0.0520f, 0.0006f));    // the glass panel
            AddBox(v, n, t, new Vector3(0f, -0.0105f, front - 0.0010f), new Vector3(0.0100f, 0.0085f, 0.0008f));   // the middle of the rocker
            AddBox(v, n, t, new Vector3(0f, -0.0375f, front - 0.0001f), new Vector3(0.0416f, 0.0004f, 0.0004f));   // a shadow line under the keys
            AddBox(v, n, t, new Vector3(0.008f, 0.040f, 0.00595f), new Vector3(0.0090f, 0.0090f, 0.0006f));        // the camera, on the back
            Part("Glass", v, n, t, Plain("PhoneGlass", new Color(0.015f, 0.016f, 0.018f), 0.88f));

            v = new List<Vector3>(); n = new List<Vector3>(); t = new List<int>();
            AddBox(v, n, t, new Vector3(0f, 0.0470f, front - 0.0006f), new Vector3(0.0100f, 0.0014f, 0.0004f));    // the earpiece
            Part("Earpiece", v, n, t, Plain("PhoneGrille", new Color(0.30f, 0.31f, 0.32f), 0.4f, 0.8f));
            v = new List<Vector3>(); n = new List<Vector3>(); t = new List<int>();
            AddBox(v, n, t, new Vector3(-0.0158f, -0.0138f, front - 0.0003f), new Vector3(0.0100f, 0.0052f, 0.0008f));
            Part("CallKey", v, n, t, Plain("PhoneCall", new Color(0.16f, 0.50f, 0.22f), 0.5f));
            v = new List<Vector3>(); n = new List<Vector3>(); t = new List<int>();
            AddBox(v, n, t, new Vector3(0.0158f, -0.0138f, front - 0.0003f), new Vector3(0.0100f, 0.0052f, 0.0008f));
            Part("EndKey", v, n, t, Plain("PhoneEnd", new Color(0.62f, 0.12f, 0.10f), 0.5f));

            // The screen: a picture of dots, lit from behind.
            _dots = new Color32[Wide * High];
            _picture = new Texture2D(Wide, High, TextureFormat.RGBA32, false) { name = "PhoneScreen", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            Material lit = Resources.Load<Material>("Phone/PhoneScreen");
            Material screen = lit != null ? new Material(lit) { hideFlags = HideFlags.HideAndDontSave } : Plain("PhoneScreen", Color.white, 0.6f);
            screen.SetTexture("_BaseColorMap", _picture);
            screen.SetTexture("_MainTex", _picture);
            // The dots are read by the light that falls on them. In the dark that is the screen's own lamp (below):
            // a glow added to the picture would be as bright as day at noon and blinding at midnight.
            // Lit from behind by its own picture, as bright on the screen at midnight as at noon (the camera's
            // exposure is not applied to it); what daylight falls on it adds to that.
            screen.SetTexture("_EmissiveColorMap", _picture);
            screen.EnableKeyword("_EMISSIVE_COLOR_MAP");
            screen.SetColor("_BaseColor", new Color(0.8f, 0.8f, 0.8f));
            screen.SetColor("_EmissiveColor", new Color(0.34f, 0.34f, 0.34f));
            screen.SetFloat("_EmissiveExposureWeight", 0f);
            screen.SetFloat("_Smoothness", 0.2f);
            const float sw = 0.0155f, sh = 0.02067f, sy = 0.0215f, sz = front - 0.0007f;
            v = new List<Vector3> { new Vector3(-sw, sy - sh, sz), new Vector3(-sw, sy + sh, sz), new Vector3(sw, sy + sh, sz), new Vector3(sw, sy - sh, sz) };
            n = new List<Vector3> { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            t = new List<int> { 0, 1, 2, 0, 2, 3 };
            _screen = Part("Screen", v, n, t, screen, new List<Vector2> { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) });
            _model.gameObject.SetActive(false);

            // While it is held up nothing smears it: no motion blur, no depth of field.
            var sharp = new GameObject("Phone in focus");
            sharp.transform.SetParent(transform, false);
            _sharp = sharp.AddComponent<Volume>();
            _sharp.isGlobal = true;
            _sharp.priority = 100f;
            _sharp.weight = 0f;
            VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.hideFlags = HideFlags.HideAndDontSave;
            profile.Add<MotionBlur>(true).intensity.Override(0f);
            profile.Add<DepthOfField>(true).focusMode.Override(DepthOfFieldMode.Off);
            _sharp.sharedProfile = profile;

            var back = new GameObject("Screen lamp");
            back.transform.SetParent(_model, false);
            back.transform.localPosition = new Vector3(0f, 0.0215f, -0.05f);
            Light glow = back.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.range = 0.16f;
            glow.color = new Color(0.80f, 1f, 0.62f);
            glow.shadows = LightShadows.None;
            if (back.GetComponent<HDAdditionalLightData>() == null) back.AddComponent<HDAdditionalLightData>();
            glow.lightUnit = LightUnit.Candela;
            glow.intensity = 0.02f;          // only enough to touch the fingers with green in the dark

            // The torch: a small lamp at the top end.
            var lamp = new GameObject("Torch");
            lamp.transform.SetParent(_model, false);
            lamp.transform.localPosition = new Vector3(0f, 0.0545f, 0f);
            lamp.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            _torch = lamp.AddComponent<Light>();
            _torch.type = LightType.Spot;
            _torch.spotAngle = 62f;
            _torch.innerSpotAngle = 30f;
            _torch.range = 16f;
            _torch.color = new Color(0.86f, 0.93f, 1f);
            _torch.shadows = LightShadows.Soft;
            if (lamp.GetComponent<HDAdditionalLightData>() == null) lamp.AddComponent<HDAdditionalLightData>();
            _torch.lightUnit = LightUnit.Candela;
            _torch.intensity = 800f;
            _torch.enabled = false;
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

            if (_rig == null) _rig = FindFirstObjectByType<PlayerRig>();
            bool outside = _rig != null && _rig.Orbit;          // the camera is not in the head: there is no hand to hold it up to

            // Which way it is held. On a call it is at the ear, which in one's own eyes is nowhere.
            Vector3 want = Pocket;
            Quaternion wantTurn = PocketTurn;
            bool call = Phone.InCall || Phone.Dialling, up = !outside && !call;
            if (!up) { }
            else if (Phone.Out) { want = Read; wantTurn = ReadTurn; }
            else if (Phone.Glancing) { want = Glance; wantTurn = GlanceTurn; }
            else if (Phone.Torch) { want = Lamp; wantTurn = LampTurn; }
            else up = false;
            float k = 1f - Mathf.Exp(-dt * (up ? 9f : 7f));
            _at = Vector3.Lerp(_at, want, k);
            _turn = Quaternion.Slerp(_turn, wantTurn, k);
            bool show = !outside && (up || (_at - Pocket).sqrMagnitude > 0.03f * 0.03f);
            if (_model.gameObject.activeSelf != show) _model.gameObject.SetActive(show);
            _sharp.weight = Mathf.MoveTowards(_sharp.weight, show ? 1f : 0f, dt * 4f);
            _torch.enabled = Phone.Torch && show;

            // A hand that is walking does not hold still: the handset dips twice a stride and sways once, with the body's own step.
            float sway = Mathf.Sin(Time.time * 1.7f) * 0.0012f;
            float gait = _body != null ? _body.Gait : 0f, stride = _body != null ? _body.StepPhase * 2f * Mathf.PI : 0f;
            _bob = Vector3.Lerp(_bob, new Vector3(0.006f * Mathf.Sin(stride), -0.009f * Mathf.Abs(Mathf.Sin(stride)) + 0.003f, 0f) * gait, 1f - Mathf.Exp(-dt * 14f));
            transform.SetPositionAndRotation(cam.transform.TransformPoint(_at + _bob + new Vector3(sway, sway * 0.6f, 0f)),
                                             cam.transform.rotation * _turn * Quaternion.Euler(-180f * _bob.y, 0f, -240f * _bob.x));

            // The torch lights what is looked at, however the handset is turned to be read.
            _torch.transform.rotation = cam.transform.rotation * Quaternion.Euler(10f, 0f, 0f);

            // The arm that holds it: the palm behind it, the fingers up its left side, the thumb on its right edge.
            _lookForBody -= dt;
            if (_body == null && _lookForBody <= 0f)
            {
                _lookForBody = 1f;
                foreach (PlayerBody b in FindObjectsByType<PlayerBody>(FindObjectsSortMode.None))
                    if (!b.Remote) { _body = b; break; }
            }
            if (_body != null)
            {
                _body.Holding = !outside && (show || call);
                if (call)
                {
                    // At the ear.
                    _body.HoldWrist = cam.transform.TransformPoint(new Vector3(0.115f, -0.10f, 0.02f));
                    _body.HoldTurn = Quaternion.LookRotation(cam.transform.rotation * new Vector3(-0.2f, 1f, 0.1f).normalized, cam.transform.right);
                }
                else
                {
                    Vector3 fingers = (transform.up * 0.50f - transform.right * 0.86f).normalized, back = transform.forward;
                    _body.HoldTurn = Quaternion.LookRotation(fingers, back);
                    _body.HoldWrist = transform.TransformPoint(new Vector3(0.008f, -0.030f, 0.0185f) * Size) - fingers * 0.085f;
                }
                _body.HoldElbow = cam.transform.rotation * new Vector3(0.55f, -0.8f, -0.25f);
                // The handset as a box for the fingers to close on, and the arm put onto it now that it has moved.
                _body.HoldThing = call ? null : _model;
                _body.HoldHalf = new Vector3(0.0218f, 0.0532f, 0.00585f);
                _body.SolveHold();
            }
            if (!show) return;

            TimeOfDay clock = Phone.Clock;
            int hh = clock != null ? Mathf.FloorToInt(clock.Hours) : 0, mm = clock != null ? Mathf.FloorToInt((clock.Hours - hh) * 60f) : 0;
            bool blink = Mathf.Repeat(Time.unscaledTime, 0.9f) < 0.55f;
            string time = $"{hh:00}:{mm:00}";
            // Only draw when something on it has changed.
            string now = $"{time}|{Coverage.Bars}|{Phone.Ringing}|{blink && Phone.Ringing}|{Phone.InCall}|{(Phone.InCall ? Mathf.FloorToInt(Phone.CallSeconds) : 0)}|{Phone.Dialling}|{Phone.Stamp}|{Phone.Out}";
            if (now == _shown) return;
            _shown = now;
            Draw(time, Coverage.Bars, blink);
            _picture.SetPixels32(_dots);
            _picture.Apply(false);
        }
    }
}
