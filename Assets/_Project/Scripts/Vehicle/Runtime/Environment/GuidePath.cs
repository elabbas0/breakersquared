using System.Collections.Generic;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// A faint line of light laid on the road ahead, along the way to the place the story points at
    /// (<see cref="StoryDirector.Goal"/>), so the right turn at a junction can be seen without a map. It is thin,
    /// dim and broken into dashes that drift forward, fades in a few metres ahead of the player and out towards its
    /// far end, and is drawn only on the roads (<see cref="RoadNetwork"/>), never across country. Gone when there is no
    /// goal, when the player is far off the roads, or within <see cref="HideWithin"/> metres of the goal.
    /// </summary>
    public sealed class GuidePath : MonoBehaviour
    {
        [Tooltip("Metres of the way ahead shown.")]
        public float Length = 140f;
        [Tooltip("Width of the line (m).")]
        public float Width = 0.28f;
        [Tooltip("Height above the road (m), so it never sinks into the ground.")]
        public float Lift = 0.06f;
        [Tooltip("The line's colour; its brightness is its strength (it adds light).")]
        public Color Colour = new Color(0.10f, 0.75f, 1.00f) * 0.55f;
        [Tooltip("Metres the dashes drift forward each second.")]
        public float Drift = 3.5f;
        [Tooltip("Metres from the goal at which the line is no longer needed.")]
        public float HideWithin = 45f;
        [Tooltip("Seconds between working out the way again.")]
        public float Every = 0.4f;

        private Mesh _mesh;
        private Material _mat;
        private MeshRenderer _renderer;
        private readonly List<Vector3> _route = new List<Vector3>(128);
        private readonly List<Vector3> _verts = new List<Vector3>(512);
        private readonly List<Vector2> _uvs = new List<Vector2>(512);
        private readonly List<Color> _colours = new List<Color>(512);
        private readonly List<int> _tris = new List<int>(1024);
        private readonly RaycastHit[] _hits = new RaycastHit[6];
        private float _next, _scroll;
        private DeliveryGame _game;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += (s, m) => Add();
            Add();
        }

        private static void Add()
        {
            if (FindFirstObjectByType<RoadNetwork>() == null || FindFirstObjectByType<GuidePath>() != null) return;
            new GameObject("GuidePath").AddComponent<GuidePath>();
        }

        private void Start()
        {
            Material from = Resources.Load<Material>("GuidePath");
            if (from == null) { enabled = false; return; }
            _mat = new Material(from);
            // Its brightness is a share of white on the screen, whatever the camera is exposed for: the unlit colour
            // goes through the exposure (and would vanish at noon), emission with no exposure weight does not.
            Texture dash = _mat.GetTexture("_UnlitColorMap");
            _mat.SetColor("_UnlitColor", Color.black);
            _mat.SetTexture("_EmissiveColorMap", dash);
            _mat.SetColor("_EmissiveColor", Colour);
            _mat.SetFloat("_EmissiveExposureWeight", 0f);
            _mat.EnableKeyword("_EMISSIVE_COLOR_MAP");
            _mesh = new Mesh { name = "GuidePath" };
            _mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = gameObject.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _mat;
            _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
        }

        private void Update()
        {
            _scroll -= Drift * Time.deltaTime;
            if (_mat != null)
            {
                var offset = new Vector2(_scroll / 6f, 0f);
                _mat.SetTextureOffset("_UnlitColorMap", offset);
                _mat.SetTextureOffset("_EmissiveColorMap", offset);
            }
            if (Time.time < _next) return;
            _next = Time.time + Every;
            Rebuild();
        }

        private void Rebuild()
        {
            _mesh.Clear();
            _renderer.enabled = false;
            StoryDirector story = StoryDirector.Instance;
            RoadNetwork roads = RoadNetwork.Instance;
            if (_game == null) _game = FindFirstObjectByType<DeliveryGame>();
            if (story == null || roads == null || _game == null || story.Goal < 0) return;
            Vector3 here = _game.Here(), goal = _game.SiteAt(story.Goal);
            float gx = goal.x - here.x, gz = goal.z - here.z;
            if (gx * gx + gz * gz < HideWithin * HideWithin) return;
            roads.Route(here, goal, Length, _route);
            if (_route.Count < 3) return;

            // Lay each sample on whatever is under it now: the road, or a bridge deck.
            for (int i = 0; i < _route.Count; i++)
            {
                Vector3 p = _route[i];
                int n = Physics.RaycastNonAlloc(p + Vector3.up * 6f, Vector3.down, _hits, 14f, ~0, QueryTriggerInteraction.Ignore);
                float best = float.NegativeInfinity;
                for (int k = 0; k < n; k++)
                    if (_hits[k].rigidbody == null && _hits[k].point.y > best) best = _hits[k].point.y;     // not a vehicle
                if (!float.IsNegativeInfinity(best)) p.y = best;
                _route[i] = p + Vector3.up * Lift;
            }

            _verts.Clear(); _uvs.Clear(); _colours.Clear(); _tris.Clear();
            float along = 0f, total = 0f;
            for (int i = 1; i < _route.Count; i++) total += Vector3.Distance(_route[i - 1], _route[i]);
            for (int i = 0; i < _route.Count; i++)
            {
                Vector3 p = _route[i];
                Vector3 dir = (i + 1 < _route.Count ? _route[i + 1] - p : p - _route[i - 1]);
                dir.y = 0f;
                if (dir.sqrMagnitude < 1e-6f) dir = Vector3.forward;
                if (i > 0) along += Vector3.Distance(_route[i - 1], p);
                // In over the first few metres, out over the last third: the line narrows to nothing at both ends (unlit HDRP has no vertex colour to fade with).
                float fade = Mathf.Clamp01((along - 4f) / 10f) * Mathf.Clamp01((total - along) / (total * 0.35f));
                Vector3 side = Vector3.Cross(Vector3.up, dir.normalized) * (Width * 0.5f * fade);
                var c = new Color(1f, 1f, 1f, fade);
                _verts.Add(p - side); _verts.Add(p + side);
                _uvs.Add(new Vector2(along / 6f, 0f)); _uvs.Add(new Vector2(along / 6f, 1f));
                _colours.Add(c); _colours.Add(c);
                if (i > 0)
                {
                    int b = _verts.Count - 4;
                    _tris.Add(b); _tris.Add(b + 2); _tris.Add(b + 1);
                    _tris.Add(b + 1); _tris.Add(b + 2); _tris.Add(b + 3);
                }
            }
            _mesh.SetVertices(_verts);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetColors(_colours);
            _mesh.SetTriangles(_tris, 0);
            _mesh.RecalculateBounds();
            _renderer.enabled = true;
        }
    }
}
