using System.Collections.Generic;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The phone's map, drawn dot by dot into the handset's screen (<see cref="PhoneHandset"/>): north up, the roads of
    /// the scene's <see cref="RoadNetwork"/> (metalled solid, tracks dotted), the yards the player knows, the place being
    /// gone to as a blinking flag (or a blinking mark on the edge towards it), the way there along the roads drawn thick,
    /// and the player as an arrow. Nothing in it is written for one map: it draws whatever roads and yards the scene has,
    /// so a map made from a seed shows itself. Spec: design/quick-specs/phone-map-and-low-end-shadows-2026-12-06.md.
    /// </summary>
    public static class PhoneMap
    {
        /// <summary>What the map is asked to show.</summary>
        public struct View
        {
            /// <summary>Where the player is and the way they face (x, z; any length).</summary>
            public Vector3 Here, Facing;
            /// <summary>Metres across the map; 0 or less for the whole road network.</summary>
            public float Span;
            /// <summary>The place being gone to (−1 for none), and where it is.</summary>
            public int Goal;
            public Vector3 GoalAt;
            public bool Blink;
        }

        /// <summary>The colours of the screen: its ground, roads, and ink.</summary>
        public struct Inks { public Color32 Ground, Road, Ink; }

        private static readonly List<Vector3> Way = new List<Vector3>(512);

        /// <summary>Metres off the road beyond which a leg of the way is drawn dashed (across country) rather than solid.</summary>
        public static float OffRoad = 25f;

        /// <summary>
        /// Draw the map into <paramref name="dots"/> (a <paramref name="wide"/> × <paramref name="high"/> screen, rows
        /// counted down from the top) inside <paramref name="area"/>. Returns the metres along the way to the goal, or the
        /// straight distance when there is no way along the roads, or −1 when there is no goal.
        /// </summary>
        public static float Draw(Color32[] dots, int wide, int high, RectInt area, View view, Inks ink, DeliveryGame game)
        {
            RoadNetwork net = RoadNetwork.Instance;
            // Where the map is centred and how many dots to the metre.
            Vector2 centre = new Vector2(view.Here.x, view.Here.z);
            float span = view.Span;
            if (span <= 0f && net != null && net.Count > 0)
            {
                Rect e = net.Extent;
                centre = e.center;
                span = Mathf.Max(e.width, e.height * area.width / Mathf.Max(1f, area.height)) * 1.06f;
            }
            if (span <= 0f) span = 600f;
            float scale = area.width / span;
            float cx = area.x + area.width * 0.5f, cy = area.y + area.height * 0.5f;
            Vector2 P(float x, float z) => new Vector2(cx + (x - centre.x) * scale, cy - (z - centre.y) * scale);

            void Put(int x, int y, Color32 c)
            {
                if (x < area.xMin || y < area.yMin || x >= area.xMax || y >= area.yMax) return;
                dots[(high - 1 - y) * wide + x] = c;
            }
            // A line from a to b: solid, or `dash` dots on and `dash` off (1 for a track, longer for across country); one dot or two thick.
            void Line(Vector2 a, Vector2 b, Color32 c, int dash, bool thick)
            {
                int x0 = Mathf.RoundToInt(a.x), y0 = Mathf.RoundToInt(a.y), x1 = Mathf.RoundToInt(b.x), y1 = Mathf.RoundToInt(b.y);
                int dx = Mathf.Abs(x1 - x0), dy = -Mathf.Abs(y1 - y0), sx = x0 < x1 ? 1 : -1, sy = y0 < y1 ? 1 : -1, err = dx + dy;
                for (int guard = 0; guard < 4096; guard++)
                {
                    if (dash <= 0 || (guard / dash) % 2 == 0)
                    {
                        Put(x0, y0, c);
                        if (thick) { Put(x0 + 1, y0, c); Put(x0, y0 + 1, c); Put(x0 + 1, y0 + 1, c); }
                    }
                    if (x0 == x1 && y0 == y1) break;
                    int e2 = 2 * err;
                    if (e2 >= dy) { err += dy; x0 += sx; }
                    if (e2 <= dx) { err += dx; y0 += sy; }
                }
            }
            bool Off(Vector2 a, Vector2 b) =>
                (a.x < area.xMin && b.x < area.xMin) || (a.x >= area.xMax && b.x >= area.xMax) || (a.y < area.yMin && b.y < area.yMin) || (a.y >= area.yMax && b.y >= area.yMax);

            // The roads. Samples closer together than a dot are skipped.
            if (net != null && net.Count > 0)
            {
                int stride = Mathf.Max(1, Mathf.FloorToInt(1.2f / Mathf.Max(1e-4f, 2f * scale)));
                for (int r = 0; r < net.RoadCount; r++)
                {
                    int from = net.RoadFrom(r), to = net.RoadTo(r);
                    int dash = net.IsPaved(r) ? 0 : 1;
                    Vector2 last = P(net.X[from], net.Z[from]);
                    for (int i = from + stride; ; i += stride)
                    {
                        if (i >= to - 1) i = to - 1;
                        Vector2 next = P(net.X[i], net.Z[i]);
                        if (!Off(last, next)) Line(last, next, ink.Road, dash, false);
                        last = next;
                        if (i >= to - 1) break;
                    }
                }
            }

            // The yards the player knows of: small open squares.
            if (game != null)
                for (int s = 0; s < game.SiteCount; s++)
                {
                    if (!game.Known(s) || s == view.Goal) continue;
                    Vector2 p = P(game.SiteAt(s).x, game.SiteAt(s).z);
                    int x = Mathf.RoundToInt(p.x), y = Mathf.RoundToInt(p.y);
                    for (int k = -1; k <= 1; k++) { Put(x + k, y - 1, ink.Ink); Put(x + k, y + 1, ink.Ink); Put(x - 1, y + k, ink.Ink); Put(x + 1, y + k, ink.Ink); }
                }

            // The way to the goal, from the player's own arrow, redrawn as they go: thick along the roads, dashed where it
            // leaves them (from the arrow to the nearest road, and from the end of the roads to the flag); and how far it is.
            float distance = -1f;
            if (view.Goal >= 0)
            {
                Vector2 Flat(Vector3 v) => new Vector2(v.x, v.z);
                Vector2 from = Flat(view.Here), to = Flat(view.GoalAt);
                // A leg off the roads: dashed when it is more than a road's width, solid when it only closes a small gap.
                void Leg(Vector2 a, Vector2 b)
                {
                    Vector2 pa = P(a.x, a.y), pb = P(b.x, b.y);
                    if (!Off(pa, pb)) Line(pa, pb, ink.Ink, Vector2.Distance(a, b) > OffRoad ? 3 : 0, true);
                }
                Way.Clear();
                if (net != null && net.Count > 0) net.Route(view.Here, view.GoalAt, 50000f, Way);
                if (Way.Count == 0)
                {
                    Leg(from, to);
                    distance = Vector2.Distance(from, to);
                }
                else
                {
                    Leg(from, Flat(Way[0]));
                    float along = Vector2.Distance(from, Flat(Way[0]));
                    Vector2 last = P(Way[0].x, Way[0].z);
                    int step = Mathf.Max(1, Mathf.FloorToInt(1.2f / Mathf.Max(1e-4f, 2f * scale)));
                    for (int i = 1; i < Way.Count; i++)
                    {
                        along += Vector2.Distance(Flat(Way[i - 1]), Flat(Way[i]));
                        if (i % step != 0 && i != Way.Count - 1) continue;
                        Vector2 next = P(Way[i].x, Way[i].z);
                        if (!Off(last, next)) Line(last, next, ink.Ink, 0, true);
                        last = next;
                    }
                    Vector2 end = Flat(Way[Way.Count - 1]);
                    Leg(end, to);
                    distance = along + Vector2.Distance(end, to);
                }

                // The flag: blinking where it is, or a blinking mark on the edge in its direction.
                Vector2 g = P(view.GoalAt.x, view.GoalAt.z);
                bool inside = g.x >= area.xMin + 2 && g.x < area.xMax - 2 && g.y >= area.yMin + 2 && g.y < area.yMax - 2;
                if (!inside)
                {
                    Vector2 c = new Vector2(cx, cy), d = g - c;
                    float tx = d.x != 0f ? ((d.x > 0f ? area.xMax - 3 : area.xMin + 2) - cx) / d.x : float.MaxValue;
                    float ty = d.y != 0f ? ((d.y > 0f ? area.yMax - 3 : area.yMin + 2) - cy) / d.y : float.MaxValue;
                    g = c + d * Mathf.Clamp01(Mathf.Min(tx, ty));
                }
                int gx = Mathf.RoundToInt(g.x), gy = Mathf.RoundToInt(g.y);
                if (view.Blink || !inside)
                    for (int j = -2; j <= 2; j++)
                        for (int i = -2; i <= 2; i++)
                            if (!inside ? view.Blink && Mathf.Abs(i) + Mathf.Abs(j) <= 2 : Mathf.Abs(i) == 2 || Mathf.Abs(j) == 2 || (i == 0 && j == 0))
                                Put(gx + i, gy + j, ink.Ink);
            }

            // The player: an arrow the way they face, a ring of ground round it so it reads over the roads.
            Vector2 me = P(view.Here.x, view.Here.z);
            Vector2 f = new Vector2(view.Facing.x, -view.Facing.z);
            if (f.sqrMagnitude < 1e-6f) f = Vector2.down;
            f.Normalize();
            Vector2 side = new Vector2(-f.y, f.x);
            Vector2 tip = me + f * 4f, left = me - f * 2.5f + side * 2.5f, right = me - f * 2.5f - side * 2.5f, notch = me - f * 0.8f;
            for (int j = -4; j <= 4; j++)
                for (int i = -4; i <= 4; i++)
                    if (i * i + j * j <= 18) Put(Mathf.RoundToInt(me.x) + i, Mathf.RoundToInt(me.y) + j, ink.Ground);
            Line(tip, left, ink.Ink, 0, false);
            Line(tip, right, ink.Ink, 0, false);
            Line(left, notch, ink.Ink, 0, false);
            Line(right, notch, ink.Ink, 0, false);
            Line(tip, notch, ink.Ink, 0, false);
            return distance;
        }
    }
}
