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
        public const int Wide = 84, High = 112;
        private const float Size = 1.25f;                   // a brick of a phone
        private const int Columns = 13, LineStep = 9;

        private static readonly Color32 Ground = new Color32(118, 153, 92, 255), Dot = new Color32(18, 31, 15, 255), Faint = new Color32(98, 130, 78, 255), Road = new Color32(62, 88, 50, 255);

        private Texture2D _picture;
        private Color32[] _dots, _grain;
        /// <summary>Pixels a dot of the screen is drawn in, each way. The last row and column of each are the faint gap between dots.</summary>
        private const int Grain = 4;
        /// <summary>The faint grid between the dots, as a share of the way from the dot to the back-lit ground.</summary>
        private const float GapLight = 0.3f;
        private static readonly Color32 GapGround = new Color32(134, 170, 108, 255);
        [Tooltip("Taken out to be read, how near the eyes it is held, as a share of the chest-height distance (it stays in the same place in view). Nearer is bigger on screen: at 1 a dot of the screen is about a pixel at 1080p, too small to read.")]
        public float ReadReach = 0.55f;
        [Tooltip("Looking down at it while it is out, the view narrows to this share of its width (1 = not at all). It was 0.52 when the phone was held at chest height; held nearer it needs little.")]
        public float ReadZoom = 0.85f;
        private string _shown;
        private Renderer _screen;
        private Transform _model;
        private Vector3 _at = new Vector3(0.14f, -0.5f, 0.12f);
        private Quaternion _turn = Quaternion.Euler(60f, 0f, 0f);
        private PlayerBody _body;
        private float _lookForBody;

        // Where it is held, in the camera's own space: put away, glanced at, read, lighting the way.
        private static readonly Vector3 Pocket = new Vector3(0.20f, -0.46f, 0.16f), Glance = new Vector3(0.09f, -0.21f, 0.25f), Read = new Vector3(0.030f, -0.215f, 0.245f), Low = new Vector3(0.055f, -0.300f, 0.215f), Lamp = new Vector3(0.19f, -0.19f, 0.33f);
        private static readonly Quaternion PocketTurn = Quaternion.Euler(70f, 20f, 0f), GlanceTurn = Quaternion.Euler(44f, 12f, -4f), ReadTurn = Quaternion.Euler(44f, 6f, -2f), LowTurn = Quaternion.Euler(52f, 8f, -2f), LampTurn = Quaternion.Euler(74f, -6f, 0f);
        private Vector3 _bob;
        private float _zoom, _fov = 60f;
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
            ['*'] = "00000101010111011111011101010100000", ['#'] = "01010010101111101010111110101001010",
            ['['] = "01110010000100001000010000100001110", [']'] = "01110000100001000010000100001001110", ['>'] = "01000001000001000001000100010001000",
        };

        /// <summary>
        /// The face of the handset, painted: brushed steel with a rounded black glass panel over the top (earpiece,
        /// screen opening, a square rocker, two soft keys, a call key and an end key with their coloured marks) and a
        /// rounded block of flush number keys under it, printed in blue. Shapes are drawn by their distance to a
        /// rounded rectangle, so every corner is round and every edge is smooth. 8 dots to the millimetre.
        /// </summary>
        private static Texture2D FrontPicture()
        {
            const float per = 8f, halfW = 21.8f, halfH = 53.2f;
            int w = Mathf.RoundToInt(halfW * 2f * per), h = Mathf.RoundToInt(halfH * 2f * per);
            var px = new Color[w * h];
            float Round(float x, float y, float cx, float cy, float hx, float hy, float r)
            {
                float qx = Mathf.Abs(x - cx) - (hx - r), qy = Mathf.Abs(y - cy) - (hy - r), ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
                return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
            }
            float In(float d) => Mathf.Clamp01(0.5f - d * per);
            Color Grey(float v) => new Color(v, v, v + 0.012f, 1f);
            const float padY = -33.2f, rockY = -5.2f;
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    float x = (i + 0.5f) / per - halfW, y = (j + 0.5f) / per - halfH;
                    // Steel, brushed across, with a lighter lip just inside the edge.
                    float brushed = 0.06f * Mathf.PerlinNoise(x * 0.12f + 40f, y * 7f + 40f);
                    float body = Round(x, y, 0f, 0f, halfW, halfH, 6.5f);
                    Color c = Grey(0.50f + brushed + 0.10f * Mathf.Clamp01(1f - Mathf.Abs(body + 1.1f) / 0.8f) - 0.16f * Mathf.Clamp01(1f + body / 0.5f));

                    // The glass panel, in a shallow groove.
                    float glass = Round(x, y, 0f, 17.6f, 18.9f, 31.6f, 5.6f);
                    c = Color.Lerp(c, Grey(0.26f), In(glass - 0.45f) * 0.8f);
                    c = Color.Lerp(c, Grey(0.016f + 0.035f * Mathf.Clamp01((y - 34f) / 16f)), In(glass));
                    float ear = Round(x, y, 0f, 45.4f, 6.4f, 1.05f, 1.05f);
                    c = Color.Lerp(c, Grey(((int)(x * 2.5f + 100f) + (int)(y * 2.5f + 100f)) % 2 == 0 ? 0.20f : 0.11f), In(ear));

                    // The rocker: a rounded steel ring, black inside, a key in the middle.
                    float ring = Round(x, y, 0f, rockY, 7.5f, 7.5f, 2.7f);
                    c = Color.Lerp(c, Grey(0.60f + 0.16f * (y - rockY) / 7.5f + 0.5f * brushed), In(ring));
                    c = Color.Lerp(c, Grey(0.025f), In(Round(x, y, 0f, rockY, 5.7f, 5.7f, 2.0f)));
                    c = Color.Lerp(c, Grey(0.13f + 0.09f * (y - rockY) / 3.6f), In(Round(x, y, 0f, rockY, 3.6f, 3.6f, 1.2f)));

                    // Four small keys, each with its mark.
                    for (int s = -1; s <= 1; s += 2)
                        for (int row = 0; row < 2; row++)
                        {
                            float cx = s * 13.3f, cy = row == 0 ? rockY + 3.9f : rockY - 3.9f;
                            float key = Round(x, y, cx, cy, 4.5f, 2.6f, 1.8f);
                            c = Color.Lerp(c, Grey(0.20f), In(key));
                            c = Color.Lerp(c, Grey(0.055f + 0.03f * (y - cy) / 2.6f), In(key + 0.45f));
                            Color mark = row == 0 ? new Color(0.25f, 0.56f, 1f) : s < 0 ? new Color(0.30f, 0.86f, 0.62f) : new Color(0.96f, 0.30f, 0.12f);
                            c = Color.Lerp(c, mark, In(Round(x, y, cx, cy, 1.15f, 0.48f, 0.48f)));
                        }

                    // The number keys: one rounded block, parted by fine lines.
                    float pad = Round(x, y, 0f, padY, 19.0f, 14.8f, 3.3f);
                    Color keys = Grey(0.60f + brushed);
                    float line = Mathf.Min(Mathf.Abs(Mathf.Abs(x) - 6.35f), Mathf.Min(Mathf.Abs(y - padY), Mathf.Abs(Mathf.Abs(y - padY) - 7.4f)));
                    keys = Color.Lerp(keys, Grey(0.30f), Mathf.Clamp01(1.2f - line / 0.16f));
                    keys = Color.Lerp(keys, Grey(0.74f), 0.6f * Mathf.Clamp01(1f - Mathf.Abs(line - 0.5f) / 0.3f));
                    keys = Color.Lerp(keys, Grey(0.30f), Mathf.Clamp01(1f + pad / 0.3f));
                    c = Color.Lerp(c, Grey(0.34f), In(pad - 0.35f) * 0.7f);
                    c = Color.Lerp(c, keys, In(pad));
                    px[j * w + i] = c;
                }

            // The print on the keys, in blue.
            var ink = new Color(0.16f, 0.36f, 0.80f, 1f);
            void Word(float xmm, float ymm, string text, int scale)
            {
                int x0 = Mathf.RoundToInt((xmm + halfW) * per), top = Mathf.RoundToInt((ymm + halfH) * per) + 7 * scale / 2;
                foreach (char ch in text)
                {
                    if (Glyphs.TryGetValue(ch, out string g))
                        for (int row = 0; row < 7; row++)
                            for (int col = 0; col < 5; col++)
                            {
                                if (g[row * 5 + col] != '1') continue;
                                for (int a = 0; a < scale; a++)
                                    for (int b = 0; b < scale; b++)
                                    {
                                        int qx = x0 + col * scale + a, qy = top - row * scale - b;
                                        if (qx >= 0 && qy >= 0 && qx < w && qy < h) px[qy * w + qx] = Color.Lerp(px[qy * w + qx], ink, 0.92f);
                                    }
                            }
                    x0 += 6 * scale;
                }
            }
            string[] figures = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "*", "0", "#" }, letters = { "", "ABC", "DEF", "GHI", "JKL", "MNO", "PQRS", "TUV", "WXYZ", "+", "", "" };
            for (int k = 0; k < 12; k++)
            {
                float cx = (k % 3 - 1) * 12.7f, cy = padY + (1.5f - k / 3) * 7.4f;
                Word(cx - 4.6f, cy, figures[k], 4);
                Word(cx - 0.9f, cy - 0.4f, letters[k], letters[k].Length > 3 ? 1 : 2);
            }

            var t = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = "PhoneFront", filterMode = FilterMode.Trilinear, anisoLevel = 4, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            t.SetPixels(px);
            t.Apply(true);
            return t;
        }

        /// <summary>The body: a slab with round corners. Its face (at −Z) carries the painted front; the rest is steel.</summary>
        private void Body(Material face, Material steel)
        {
            const float hx = 0.0218f, hy = 0.0532f, r = 0.0065f, zf = -0.00585f, zb = 0.00585f;
            var ring = new List<Vector2>();
            for (int corner = 0; corner < 4; corner++)
            {
                float cx = (corner == 0 || corner == 3 ? 1f : -1f) * (hx - r), cy = (corner < 2 ? 1f : -1f) * (hy - r);
                for (int s = 0; s <= 8; s++)
                {
                    float a = (corner * 90f + s * 90f / 8f) * Mathf.Deg2Rad;
                    ring.Add(new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r));
                }
            }
            int count = ring.Count;
            // The face.
            var v = new List<Vector3> { new Vector3(0f, 0f, zf) };
            var n = new List<Vector3> { Vector3.back };
            var uv = new List<Vector2> { new Vector2(0.5f, 0.5f) };
            var t = new List<int>();
            foreach (Vector2 p in ring) { v.Add(new Vector3(p.x, p.y, zf)); n.Add(Vector3.back); uv.Add(new Vector2(p.x / (2f * hx) + 0.5f, p.y / (2f * hy) + 0.5f)); }
            for (int i = 0; i < count; i++) { t.Add(0); t.Add(1 + (i + 1) % count); t.Add(1 + i); }
            Part("Face", v, n, t, face, uv);
            // The back and the edge, the edge rounded over towards both.
            v = new List<Vector3> { new Vector3(0f, 0f, zb) }; n = new List<Vector3> { Vector3.forward }; t = new List<int>();
            foreach (Vector2 p in ring) { v.Add(new Vector3(p.x, p.y, zb)); n.Add(Vector3.forward); }
            for (int i = 0; i < count; i++) { t.Add(0); t.Add(1 + i); t.Add(1 + (i + 1) % count); }
            int first = v.Count;
            for (int i = 0; i < count; i++)
            {
                Vector2 p = ring[i], before = ring[(i + count - 1) % count], after = ring[(i + 1) % count];
                Vector2 along = (after - before).normalized;
                var outward = new Vector3(along.y, -along.x, 0f);
                v.Add(new Vector3(p.x, p.y, zf)); n.Add((outward + Vector3.back * 0.45f).normalized);
                v.Add(new Vector3(p.x, p.y, zb)); n.Add((outward + Vector3.forward * 0.45f).normalized);
            }
            for (int i = 0; i < count; i++)
            {
                int a = first + i * 2, d = a + 1, b = first + (i + 1) % count * 2, c = b + 1;
                t.Add(a); t.Add(c); t.Add(d); t.Add(a); t.Add(b); t.Add(c);
            }
            Part("Shell", v, n, t, steel);
        }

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
                Box(36, 2, 11, 7, Dot); Box(37, 3, 9, 5, Ground);
                for (int k = 0; k < 5; k++) { Put(37 + k, 3 + k * 4 / 5, Dot); Put(45 - k, 3 + k * 4 / 5, Dot); }
            }
            if (bars <= 0) Write(Wide - 32, 2, "NO NET");
            else
                for (int b = 0; b < 4; b++)
                {
                    int tall = 2 + b * 2;
                    Box(Wide - 24 + b * 5, 9 - tall, 3, tall, b < bars ? Dot : Faint);
                }
            Box(2, 11, Wide - 4, 1, Dot);

            if (Phone.Ringing && bars > 0)
            {
                Centre(30, Phone.Caller, 2);
                if (blink) Centre(54, "CALLING");
                Foot($"{Controls.PhoneKey.Key} ANSWER", "");
                return;
            }
            if (Phone.Dialling)
            {
                Centre(30, Phone.Caller, 2);
                if (blink) Centre(54, "RINGING...");
                return;
            }
            if (Phone.InCall)
            {
                Centre(30, Phone.Caller, 2);
                Centre(54, "ON THE LINE");
                int s = Mathf.FloorToInt(Phone.CallSeconds);
                Centre(68, $"{s / 60:00}:{s % 60:00}");
                return;
            }
            if (Phone.Flash.Length > 0)
            {
                Box(3, 40, Wide - 6, 30, Dot);
                Box(5, 42, Wide - 10, 26, Ground);
                Centre(51, Phone.Flash);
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
                        if (i == 0 && Phone.Unread > 0) line += $" {Phone.Unread}";
                        if (i == 4) line += Phone.Torch ? " ON" : " OFF";
                        Bar(y + i * 13, (i == Phone.Cursor ? "> " : "  ") + line, i == Phone.Cursor);
                    }
                    Foot("OPEN", "AWAY");
                    break;
                case Phone.Page.Inbox:
                    int first = Mathf.Clamp(Phone.Cursor - 3, 0, Mathf.Max(0, Phone.Inbox.Count - 7));
                    for (int i = first; i < Phone.Inbox.Count && i < first + 7; i++)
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
                    const int fit = 9;
                    int from = Phone.Out ? Mathf.Clamp(Phone.Cursor, 0, Mathf.Max(0, lines.Count - fit)) : 0;
                    for (int i = from; i < lines.Count && i < from + fit; i++) Write(3, y + (i - from) * LineStep, lines[i]);
                    if (Phone.Out) Foot(from + fit < lines.Count ? "DOWN" : "", "BACK");
                    break;
                case Phone.Page.Map:
                    DrawMap(blink);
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

        private DeliveryGame _game;

        /// <summary>
        /// The MAP page: a bar naming where you are going and how far along the roads, the map itself
        /// (<see cref="PhoneMap"/>, all from the scene's roads and yards), and the zoom along the bottom.
        /// </summary>
        private void DrawMap(bool blink)
        {
            if (_game == null) _game = Phone.GetComponent<DeliveryGame>();
            int goal = -1;
            if (_game != null)
            {
                goal = _game.To >= 0 ? _game.To : StoryDirector.Instance != null ? StoryDirector.Instance.Goal : -1;
                if (goal >= _game.SiteCount) goal = -1;
            }
            float[] spans = Phone.MapSpans;
            float span = spans != null && spans.Length > 0 ? spans[Mathf.Clamp(Phone.MapZoom, 0, spans.Length - 1)] : 600f;
            float heading = _game != null ? _game.Heading() * Mathf.Deg2Rad : 0f;
            var view = new PhoneMap.View
            {
                Here = _game != null ? _game.Here() : Vector3.zero,
                Facing = new Vector3(Mathf.Sin(heading), 0f, Mathf.Cos(heading)),
                Span = span,
                Goal = goal,
                GoalAt = goal >= 0 ? _game.SiteAt(goal) : Vector3.zero,
                Blink = blink,
            };
            const int top = 22;
            float metres = PhoneMap.Draw(_dots, Wide, High, new RectInt(0, top, Wide, High - 11 - top), view,
                new PhoneMap.Inks { Ground = Ground, Road = Road, Ink = Dot }, _game);

            // North, in a clear corner of its own.
            Box(Wide - 9, top + 1, 7, 9, Ground);
            Write(Wide - 8, top + 2, "N");

            // The bar: where to, and how far.
            string far = metres < 0f ? "" : metres >= 1000f ? $"{metres / 1000f:0.0}KM" : $"{Mathf.Max(10, Mathf.RoundToInt(metres / 10f) * 10)}M";
            string name = goal >= 0 ? _game.SiteName(goal).ToUpperInvariant() : "MAP";
            int room = Columns - (far.Length > 0 ? far.Length + 1 : 0);
            if (name.Length > room) name = name.Substring(0, Mathf.Max(0, room));
            Box(0, 12, Wide, 10, Dot);
            Write(3, 13, name, 1, true);
            if (far.Length > 0) Write(Wide - 3 - (far.Length * 6 - 1), 13, far, 1, true);

            string zoom = span <= 0f ? "ALL" : span >= 1000f ? $"{span / 1000f:0.#}KM" : $"{Mathf.RoundToInt(span)}M";
            Foot(zoom, "BACK");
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

            // A slim steel candybar of the mid-2000s: 44 by 106 by 12 mm with round corners. Its face is painted
            // (FrontPicture); only what must stand proud of it is built. The screen is on the face at −Z, the top at +Y.
            const float front = -0.00585f;
            Material steel = Plain("PhoneSteel", new Color(0.42f, 0.43f, 0.45f), 0.5f, 0.85f);
            Material face = Plain("PhoneFace", Color.white, 0.58f, 0.25f);
            Texture2D painted = FrontPicture();
            face.SetTexture("_BaseColorMap", painted);
            face.SetTexture("_MainTex", painted);
            Body(face, steel);
            var v = new List<Vector3>(); var n = new List<Vector3>(); var t = new List<int>();
            AddBox(v, n, t, new Vector3(0.0219f, 0.0200f, 0f), new Vector3(0.0008f, 0.0170f, 0.0030f));      // volume, on the right edge
            AddBox(v, n, t, new Vector3(0.008f, 0.040f, 0.00595f), new Vector3(0.0090f, 0.0090f, 0.0006f));  // the camera, on the back
            Part("Fittings", v, n, t, Plain("PhoneFittings", new Color(0.05f, 0.05f, 0.06f), 0.6f, 0.5f));

            // The screen: a picture of dots, lit from behind.
            _dots = new Color32[Wide * High];
            _grain = new Color32[Wide * Grain * High * Grain];
            // Drawn large and mip-mapped: up close each dot is a sharp square, and small the dots blend steadily instead of shimmering.
            _picture = new Texture2D(Wide * Grain, High * Grain, TextureFormat.RGBA32, true) { name = "PhoneScreen", filterMode = FilterMode.Trilinear, anisoLevel = 8, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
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
            const float sw = 0.0155f, sh = 0.02067f, sy = 0.0220f, sz = front - 0.0002f;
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
            // Held at the chest and tilted up to the eyes, as people do, not at arm's length in front of the face. Where
            // the eyes are: the camera, or, with the camera stood off (developing), the head of the body it is looking at.
            bool outside = _rig != null && _rig.Orbit;
            Vector3 eyeAt = cam.transform.position;
            if (outside)     // the body's head where it has one (seated it is far below the standing eye height), else standing eyes
            {
                PlayerBody body = _body != null ? _body : _rig.GetComponent<PlayerBody>();
                if (body == null || !body.enabled || !body.HeadEye(out eyeAt)) eyeAt = _rig.transform.position + Vector3.up * _rig.EyeHeight;
            }
            Quaternion eyeTurn = outside ? _rig.transform.rotation : cam.transform.rotation;
            Quaternion bodyTurn = Quaternion.Euler(0f, eyeTurn.eulerAngles.y, 0f);

            // Which way it is held. On a call it is at the ear, which in one's own eyes is nowhere.
            float reading = 0f;
            Vector3 want = Pocket;
            Quaternion wantTurn = PocketTurn;
            bool call = Phone.InCall || Phone.Dialling, up = !call;
            if (!up) { }
            else if (Phone.Out)
            {
                // Standing, it is brought up to be read. Walking, nobody reads: it drops to the chest, where it is carried.
                float carried = Mathf.SmoothStep(0f, 1f, _body != null ? _body.Gait : 0f);
                want = Vector3.Lerp(Read * Mathf.Clamp(ReadReach, 0.3f, 1f), Low, carried);
                wantTurn = Quaternion.Slerp(ReadTurn, LowTurn, carried);
                reading = 1f - carried;
            }
            else if (Phone.Glancing) { want = Glance; wantTurn = GlanceTurn; }
            else if (Phone.Torch) { want = Lamp; wantTurn = LampTurn; }
            else up = false;
            float k = 1f - Mathf.Exp(-dt * (up ? 9f : 7f));
            _at = Vector3.Lerp(_at, want, k);
            _turn = Quaternion.Slerp(_turn, wantTurn, k);
            bool show = up || (_at - Pocket).sqrMagnitude > 0.03f * 0.03f;
            if (_model.gameObject.activeSelf != show) _model.gameObject.SetActive(show);
            _sharp.weight = Mathf.MoveTowards(_sharp.weight, show && !outside ? 1f : 0f, dt * 4f);
            // It is held at the chest and stays there: the player looks down at it when they want to, nothing turns
            // their head for them. When their eyes are on it, the view narrows onto it so that it can be read.
            float off = Vector3.Angle(cam.transform.forward, transform.position - cam.transform.position);
            float eyesOn = up && !outside && Phone.Out ? reading * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(9f, 27f, off)) : 0f;
            if (_zoom <= 0.001f) _fov = cam.fieldOfView;
            _zoom = Mathf.MoveTowards(_zoom, eyesOn, dt * 3f);
            if (_zoom > 0.001f) cam.fieldOfView = _fov * Mathf.Lerp(1f, Mathf.Clamp(ReadZoom, 0.3f, 1f), Mathf.SmoothStep(0f, 1f, _zoom));
            _torch.enabled = Phone.Torch && show;

            // A hand that is walking does not hold still: the handset dips twice a stride and sways once, with the body's own step.
            float sway = Mathf.Sin(Time.time * 1.7f) * 0.0012f;
            // It rides on the shoulder that carries it: when the body dips and sways in its walk the handset goes with
            // most of that, so the arm keeps its shape instead of pumping at the elbow against a phone hung in the air.
            Vector3 ride = _body != null ? Vector3.ClampMagnitude(Quaternion.Inverse(bodyTurn) * _body.ShoulderSway, 0.08f) * 0.8f : Vector3.zero;
            ride.z *= 0.3f;
            _bob = Vector3.Lerp(_bob, ride, 1f - Mathf.Exp(-dt * 18f));
            transform.SetPositionAndRotation(eyeAt + bodyTurn * (_at + _bob + new Vector3(sway, sway * 0.6f, 0f)), bodyTurn * _turn);

            // The torch lights what is looked at, however the handset is turned to be read.
            _torch.transform.rotation = eyeTurn * Quaternion.Euler(10f, 0f, 0f);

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
                // A mug in that hand: while the phone is neither out nor wanted, the mug has the arm.
                bool mug = HeldCup.Instance != null && HeldCup.Instance.InHand;
                if (mug && !show && !call) return;
                _body.Holding = show || call;
                if (call)
                {
                    // At the ear, which is behind the eyes and below them, not at the cheek: there the forearm stays
                    // behind one's own eyes and out of view, instead of crossing the picture inside-out.
                    _body.HoldWrist = eyeAt + eyeTurn * new Vector3(0.105f, -0.13f, -0.075f);
                    _body.HoldTurn = Quaternion.LookRotation(eyeTurn * new Vector3(-0.2f, 1f, 0.1f).normalized, eyeTurn * Vector3.right);
                }
                else
                {
                    Vector3 fingers = (transform.up * 0.50f - transform.right * 0.86f).normalized, back = transform.forward;
                    _body.HoldTurn = Quaternion.LookRotation(fingers, back);
                    _body.HoldWrist = transform.TransformPoint(new Vector3(0.008f, -0.030f, 0.0185f) * Size) - fingers * 0.085f;
                }
                // The elbow hangs from the body, down and a little out: steered from the eyes it swung about with every look up or down.
                // From the chest, not the eyes: seated, the head turns and the shoulders do not, and an elbow aimed from the
                // eyes then pointed into the chest when the driver looked aside on a call.
                _body.HoldElbow = Quaternion.Euler(0f, _body.BodyYaw, 0f) * new Vector3(0.38f, -0.88f, -0.28f);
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
            string now = $"{time}|{Coverage.Bars}|{Phone.Ringing}|{blink && Phone.Ringing}|{Phone.InCall}|{(Phone.InCall ? Mathf.FloorToInt(Phone.CallSeconds) : 0)}|{Phone.Dialling}|{Phone.Stamp}|{Phone.Out}|{(Phone.Out && Phone.Showing == Phone.Page.Map ? Mathf.FloorToInt(Time.unscaledTime * Mathf.Max(0.5f, Phone.MapRedraw)) : 0)}";
            if (now == _shown) return;
            _shown = now;
            Draw(time, Coverage.Bars, blink);
            Enlarge();
            _picture.SetPixels32(_grain);
            _picture.Apply(true);
        }

        /// <summary>The dots, each as a <see cref="Grain"/>-pixel square with a faint gap on two sides, as an LCD shows them.</summary>
        private void Enlarge()
        {
            int wide = Wide * Grain;
            for (int y = 0; y < High; y++)
                for (int x = 0; x < Wide; x++)
                {
                    Color32 c = _dots[y * Wide + x], gap = Color32.Lerp(c, GapGround, GapLight);
                    int at = y * Grain * wide + x * Grain;
                    for (int j = 0; j < Grain; j++)
                        for (int i = 0; i < Grain; i++)
                            _grain[at + j * wide + i] = i == Grain - 1 || j == Grain - 1 ? gap : c;
                }
        }
    }
}
