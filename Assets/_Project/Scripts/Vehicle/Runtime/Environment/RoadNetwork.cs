using System.Collections.Generic;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The map's roads and tracks as the world builder laid them, kept in the scene (written by the editor's
    /// <c>bake-roads</c>): centre lines sampled every two metres. It answers one question, the way along the roads from
    /// a place to a goal (<see cref="Route"/>), for the phone's map (<see cref="PhoneMap"/>). The whole network is searched once per goal
    /// (shortest way from every sample to the goal), after which any start costs only a walk down the answer.
    /// </summary>
    public sealed class RoadNetwork : MonoBehaviour
    {
        public static RoadNetwork Instance { get; private set; }

        [HideInInspector] public float[] X = new float[0], Y = new float[0], Z = new float[0];
        [Tooltip("Index of the first sample of each road or track; it runs to the next start.")]
        [HideInInspector] public int[] Starts = new int[0];
        [Tooltip("For each road, whether it is metalled (true) or a track; empty when not known.")]
        [HideInInspector] public bool[] Paved = new bool[0];
        [Tooltip("Metres within which the end of a track counts as meeting another road.")]
        public float JoinReach = 9f;
        [Tooltip("Metres within which two roads passing each other count as crossing.")]
        public float CrossReach = 2.5f;
        [Tooltip("Metres within which a road that meets no other is joined to the nearest one by its nearer end.")]
        public float LonelyReach = 60f;

        [Header("Wild ground (spec: design/quick-specs/handling-and-wild-ground-2026-12-04.md)")]
        [Tooltip("Metres from the nearest road beyond which natural ground starts to be hard going.")]
        public float WildFrom = 8f;
        [Tooltip("Metres from the nearest road at which the hard going is at full strength.")]
        public float WildFull = 16f;
        [Tooltip("Rolling resistance multiplier on wild ground at full strength.")]
        public float WildResistance = 2.8f;
        [Tooltip("Extra rolling resistance on wild ground that grows with the square of speed (per (m/s)²): rough ground is slow because of the bumps. 0.12 roughly doubles it at 11 km/h and caps it at about 25 km/h.")]
        public float WildSpeedDrag = 0.12f;
        [Tooltip("The most the speed term may multiply the rolling resistance by, so running off a road at speed slows the vehicle hard but not like a wall.")]
        public float WildDragCap = 5f;
        [Tooltip("Grip multiplier on wild ground at full strength.")]
        public float WildGrip = 0.8f;
        [Tooltip("Added looseness on wild ground at full strength.")]
        public float WildLoose = 0.35f;

        [Tooltip("Metres from a site's centre (depot, quarry, sawmill...) within which its yard is never wild ground; yards are levelled and gravelled to about 37 m.")]
        public float YardReach = 45f;

        [Tooltip("Metres round a story bridge's missing span within which the way along the roads does not go while it is out.")]
        public float GapMargin = 3f;
        [Tooltip("Metres from a missing bridge span within which a way that cannot reach its goal by road is never made to end (it ends at the next nearest point of its roads instead).")]
        public float DeadEndClear = 60f;
        [Tooltip("Metres across beyond which a bridge's measured gap is taken for a mismeasure and ignored.")]
        public float GapMaxSize = 150f;
        [Tooltip("Metres from the player within which the way joins the nearest road.")]
        public float JoinFrom = 600f;

        private Vector3[] _yards;
        private int _bridges = -1;

        /// <summary>How wild a place is, 0 (by a road or in a yard) to 1 (at least <see cref="WildFull"/> from every road).</summary>
        public float Wildness(Vector3 p)
        {
            if (Count == 0 || WildFull <= WildFrom) return 0f;
            if (_yards == null)
            {
                DeliveryGame game = FindFirstObjectByType<DeliveryGame>();
                _yards = new Vector3[game != null ? game.SiteCount : 0];
                for (int k = 0; k < _yards.Length; k++) _yards[k] = game.SiteAt(k);
            }
            foreach (Vector3 y in _yards)
                if ((y.x - p.x) * (y.x - p.x) + (y.z - p.z) * (y.z - p.z) < YardReach * YardReach) return 0f;
            int i = Nearest(p, WildFull);
            if (i < 0) return 1f;
            float d = Mathf.Sqrt((X[i] - p.x) * (X[i] - p.x) + (Z[i] - p.z) * (Z[i] - p.z));
            return Mathf.Clamp01((d - WildFrom) / (WildFull - WildFrom));
        }

        /// <summary>How many road samples have a way to the current goal (for checking the network is joined up).</summary>
        /// <summary>For checking: each road, how much of it has a way to the goal, and where its ends are.</summary>
        public string Roads()
        {
            var sb = new System.Text.StringBuilder();
            for (int p = 0; p < Starts.Length; p++)
            {
                int from = Starts[p], to = p + 1 < Starts.Length ? Starts[p + 1] : X.Length, ok = 0;
                for (int i = from; i < to; i++) if (_toGoal != null && !float.IsInfinity(_toGoal[i])) ok++;
                sb.Append($" [road{p} n{to - from} ok{ok} {X[from]:0},{Z[from]:0} -> {X[to - 1]:0},{Z[to - 1]:0}]");
            }
            return sb.ToString();
        }

        public int Reachable { get { int n = 0; if (_toGoal != null) foreach (float d in _toGoal) if (!float.IsInfinity(d)) n++; return n; } }

        private List<int>[] _links;
        private float[] _toGoal;
        private int[] _next;
        private int[] _part;
        private Vector3 _goal = new Vector3(float.NaN, 0f, 0f);
        private readonly Dictionary<long, List<int>> _cells = new Dictionary<long, List<int>>();
        private const float CellSize = 20f;

        public int Count => X.Length;
        /// <summary>How many roads and tracks there are.</summary>
        public int RoadCount => Starts.Length;
        /// <summary>The first sample of road <paramref name="r"/> and one past its last.</summary>
        public int RoadFrom(int r) => Starts[r];
        public int RoadTo(int r) => r + 1 < Starts.Length ? Starts[r + 1] : X.Length;
        /// <summary>Whether road <paramref name="r"/> is metalled; true when the network does not know.</summary>
        public bool IsPaved(int r) => Paved == null || Paved.Length != Starts.Length || Paved[r];

        private Rect _extent;
        private bool _measured;
        /// <summary>The ground the roads cover, as x and z.</summary>
        public Rect Extent
        {
            get
            {
                if (_measured) return _extent;
                _measured = true;
                if (X.Length == 0) return _extent = new Rect(0f, 0f, 1f, 1f);
                float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
                for (int i = 0; i < X.Length; i++) { x0 = Mathf.Min(x0, X[i]); x1 = Mathf.Max(x1, X[i]); z0 = Mathf.Min(z0, Z[i]); z1 = Mathf.Max(z1, Z[i]); }
                return _extent = Rect.MinMaxRect(x0, z0, x1, z1);
            }
        }

        /// <summary>
        /// Put a new set of roads in: centre lines sampled about every two metres, where each road starts, and (optionally)
        /// which are metalled. Everything worked out from the old ones is forgotten. For the map baker now, and for a map
        /// made from a seed at run time later.
        /// </summary>
        public void Load(float[] x, float[] y, float[] z, int[] starts, bool[] paved = null)
        {
            X = x ?? new float[0]; Y = y ?? new float[0]; Z = z ?? new float[0]; Starts = starts ?? new int[0];
            Paved = paved ?? new bool[0];
            _links = null; _toGoal = null; _next = null; _part = null; _cells.Clear(); _yards = null; _measured = false;
            _goal = new Vector3(float.NaN, 0f, 0f);
        }
        public Vector3 At(int i) => new Vector3(X[i], Y[i], Z[i]);

        private void Awake() => Instance = this;
        private void OnDestroy() { if (Instance == this) Instance = null; }

        private static long Key(int cx, int cz) => ((long)cx << 32) ^ (uint)cz;

        private void Link()
        {
            int n = X.Length;
            _links = new List<int>[n];
            for (int i = 0; i < n; i++) _links[i] = new List<int>(2);
            _cells.Clear();
            for (int i = 0; i < n; i++)
            {
                long k = Key(Mathf.FloorToInt(X[i] / CellSize), Mathf.FloorToInt(Z[i] / CellSize));
                if (!_cells.TryGetValue(k, out List<int> list)) _cells[k] = list = new List<int>();
                list.Add(i);
            }
            for (int p = 0; p < Starts.Length; p++)
            {
                int from = Starts[p], to = p + 1 < Starts.Length ? Starts[p + 1] : n;
                for (int i = from; i < to - 1; i++) { _links[i].Add(i + 1); _links[i + 1].Add(i); }
                // Where two roads cross or touch along their length, they join there.
                for (int i = from; i < to; i++) CrossAt(i, from, to);
                // Each end of a road joins whatever other road comes nearest it.
                foreach (int end in new[] { from, to - 1 })
                {
                    int best = Nearest(At(end), JoinReach, from, to);
                    if (best >= 0) { _links[end].Add(best); _links[best].Add(end); }
                }
            }
            // A road that still meets nothing (a spur that stops short of the road it leaves) joins by whichever of
            // its ends lies nearer another road, within LonelyReach.
            for (int p = 0; p < Starts.Length; p++)
            {
                int from = Starts[p], to = p + 1 < Starts.Length ? Starts[p + 1] : n;
                bool joined = false;
                for (int i = from; i < to && !joined; i++)
                    foreach (int j in _links[i]) if (j < from || j >= to) { joined = true; break; }
                if (joined) continue;
                int a = Nearest(At(from), LonelyReach, from, to), b = Nearest(At(to - 1), LonelyReach, from, to);
                float da = a >= 0 ? (At(a) - At(from)).sqrMagnitude : float.MaxValue, db = b >= 0 ? (At(b) - At(to - 1)).sqrMagnitude : float.MaxValue;
                if (a >= 0 && da <= db) { _links[from].Add(a); _links[a].Add(from); }
                else if (b >= 0) { _links[to - 1].Add(b); _links[b].Add(to - 1); }
            }
        }

        /// <summary>Joins sample <paramref name="i"/> (of the road <paramref name="from"/>..<paramref name="to"/>) to the nearest sample of each other road within <see cref="CrossReach"/>.</summary>
        private void CrossAt(int i, int from, int to)
        {
            int cx = Mathf.FloorToInt(X[i] / CellSize), cz = Mathf.FloorToInt(Z[i] / CellSize);
            int best = -1;
            float bestSq = CrossReach * CrossReach;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (!_cells.TryGetValue(Key(cx + dx, cz + dz), out List<int> list)) continue;
                    foreach (int j in list)
                    {
                        if (j >= from && j < to) continue;
                        float ex = X[j] - X[i], ez = Z[j] - Z[i], d = ex * ex + ez * ez;
                        if (d < bestSq) { bestSq = d; best = j; }
                    }
                }
            if (best >= 0 && !_links[i].Contains(best)) { _links[i].Add(best); _links[best].Add(i); }
        }

        /// <summary>The sample nearest a place within <paramref name="reach"/> metres (−1 if none), leaving out samples <paramref name="skipFrom"/>..<paramref name="skipTo"/>.</summary>
        public int Nearest(Vector3 p, float reach, int skipFrom = -1, int skipTo = -1, bool onWay = false)
        {
            if (_links == null) Link();
            int r = Mathf.CeilToInt(reach / CellSize), cx = Mathf.FloorToInt(p.x / CellSize), cz = Mathf.FloorToInt(p.z / CellSize);
            int best = -1;
            float bestSq = reach * reach;
            for (int dz = -r; dz <= r; dz++)
                for (int dx = -r; dx <= r; dx++)
                {
                    if (!_cells.TryGetValue(Key(cx + dx, cz + dz), out List<int> list)) continue;
                    foreach (int i in list)
                    {
                        if (i >= skipFrom && i < skipTo) continue;
                        if (onWay && float.IsInfinity(_toGoal[i])) continue;
                        float ex = X[i] - p.x, ez = Z[i] - p.z, d = ex * ex + ez * ez;
                        if (d < bestSq) { bestSq = d; best = i; }
                    }
                }
            return best;
        }

        /// <summary>
        /// The way along the roads from <paramref name="from"/> towards <paramref name="goal"/>, up to
        /// <paramref name="metres"/> of it, as road samples in order: from the road sample nearest the start (within
        /// <see cref="JoinFrom"/>) to the goal, or, where the roads do not reach it, to the point of those roads nearest it
        /// (the rest is across country). Empty when no road is near the start.
        /// </summary>
        public void Route(Vector3 from, Vector3 goal, float metres, List<Vector3> into)
        {
            into.Clear();
            if (X.Length == 0) return;
            if (_links == null) Link();
            if (_toGoal == null || !((goal - _goal).sqrMagnitude <= 1f) || _bridges != StoryBridge.Version) Search(goal);
            int i = Nearest(from, JoinFrom, -1, -1, true);
            if (i < 0 || float.IsInfinity(_toGoal[i])) return;
            float run = 0f;
            Vector3 last = At(i);
            into.Add(last);
            while (_next[i] >= 0 && run < metres)
            {
                i = _next[i];
                Vector3 p = At(i);
                run += Vector3.Distance(last, p);
                into.Add(p);
                last = p;
            }
        }

        /// <summary>
        /// Shortest way from every sample towards the goal (Dijkstra over the samples). The roads fall into pieces that
        /// do not meet (a missing span cuts one in two; a valley's tracks may join nothing): each piece's way ends at its
        /// own sample nearest the goal, so wherever the player is on the roads there is a way, to the goal itself when
        /// their piece reaches it and otherwise as near as their roads go. A way never ends at the edge of a missing span
        /// (<see cref="DeadEndClear"/>): that was the dead end players could not make sense of.
        /// </summary>
        private void Search(Vector3 goal)
        {
            _goal = goal;
            _bridges = StoryBridge.Version;
            int n = X.Length;
            _toGoal ??= new float[n];
            _next ??= new int[n];
            _part ??= new int[n];
            for (int i = 0; i < n; i++) { _toGoal[i] = float.PositiveInfinity; _next[i] = -1; _part[i] = -1; }
            // A bridge with its span out is no way across: the samples over the gap are left out.
            var gaps = new List<Bounds>();
            foreach (StoryBridge b in FindObjectsByType<StoryBridge>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (b.Repaired) continue;
                Bounds g = b.Gap;
                // A span is a few tens of metres. A box far bigger than that is a mismeasure, and would cut the player off every road.
                if (g.size.x > GapMaxSize || g.size.z > GapMaxSize) { Debug.LogWarning($"[RoadNetwork] {b.name}'s missing span measures {g.size.x:0} × {g.size.z:0} m; left out of the way."); continue; }
                g.Expand(new Vector3(GapMargin * 2f, 0f, GapMargin * 2f));
                gaps.Add(g);
            }
            bool Within(int i, float margin)
            {
                foreach (Bounds g in gaps)
                    if (X[i] >= g.min.x - margin && X[i] <= g.max.x + margin && Z[i] >= g.min.z - margin && Z[i] <= g.max.z + margin) return true;
                return false;
            }
            bool Over(int i) => gaps.Count > 0 && Within(i, 0f);

            // The pieces.
            int parts = 0;
            var stack = new Stack<int>();
            for (int s = 0; s < n; s++)
            {
                if (_part[s] >= 0 || Over(s)) continue;
                _part[s] = parts;
                stack.Push(s);
                while (stack.Count > 0)
                {
                    int i = stack.Pop();
                    foreach (int j in _links[i])
                        if (_part[j] < 0 && !Over(j)) { _part[j] = parts; stack.Push(j); }
                }
                parts++;
            }
            // Each piece's end: its sample nearest the goal, away from a missing span if it can be.
            var end = new int[parts];
            var endSq = new float[parts];
            for (int p = 0; p < parts; p++) { end[p] = -1; endSq[p] = float.MaxValue; }
            var settled = new bool[parts];
            for (int pass = 0; pass < 2; pass++)
            {
                // First pass: away from the missing spans. Second: a piece that lies wholly by one takes its nearest anyway.
                for (int i = 0; i < n; i++)
                {
                    int p = _part[i];
                    if (p < 0 || settled[p]) continue;
                    if (pass == 0 && gaps.Count > 0 && Within(i, DeadEndClear)) continue;
                    float ex = X[i] - goal.x, ez = Z[i] - goal.z, d = ex * ex + ez * ez;
                    if (d < endSq[p]) { end[p] = i; endSq[p] = d; }
                }
                for (int p = 0; p < parts; p++) settled[p] = end[p] >= 0;
            }

            var open = new SortedSet<(float, int)>();
            foreach (int e in end)
                if (e >= 0) { _toGoal[e] = 0f; open.Add((0f, e)); }
            while (open.Count > 0)
            {
                (float d, int i) = open.Min;
                open.Remove(open.Min);
                if (d > _toGoal[i]) continue;
                foreach (int j in _links[i])
                {
                    float ex = X[j] - X[i], ez = Z[j] - Z[i], nd = d + Mathf.Sqrt(ex * ex + ez * ez);
                    if (nd >= _toGoal[j]) continue;
                    if (gaps.Count > 0 && Over(j)) continue;
                    if (!float.IsInfinity(_toGoal[j])) open.Remove((_toGoal[j], j));
                    _toGoal[j] = nd;
                    _next[j] = i;
                    open.Add((nd, j));
                }
            }
        }
    }
}
