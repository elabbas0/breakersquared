using System.Collections.Generic;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// What the truck is carrying, where you can see it: on the bed. The load is real weight on the chassis (a full
    /// truck sinks deeper and climbs worse) and it is stacked on the truck's own load floor, piece by piece as it is
    /// put on and taken off.
    /// <para>The load floor is found from the model: the mesh called <c>bed_floor</c> if it has one, else the bed's
    /// collision box, else (a closed body with no bed) the space behind the seats.</para>
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    public sealed class VehicleCargo : MonoBehaviour
    {
        [Tooltip("Most it can carry (kg). 0 = sized from the truck's weight at start.")]
        public float Capacity;
        public float Load { get; private set; }
        public string What => Type != null ? Type.Name : "";
        public CargoType Type { get; private set; }
        /// <summary>The site this load is for, and what it pays there. The load knows; whoever drives the truck delivers it.</summary>
        [System.NonSerialized] public int To = -1;
        [System.NonSerialized] public int Worth;

        private VehicleController _vehicle;
        private float _empty;
        private Transform _stack;
        private Vector3 _bed;                 // width (x), headroom (y), length (z) of the space on the floor
        private bool _hasBed;
        private readonly List<GameObject> _pieces = new List<GameObject>(64);
        private static readonly Dictionary<int, Material> Paint = new Dictionary<int, Material>();

        private void Start()
        {
            _vehicle = GetComponent<VehicleController>();
            _empty = _vehicle.Body != null ? _vehicle.Body.mass : 5000f;
            if (Capacity <= 0f) Capacity = Mathf.Round(_empty * 1.1f / 50f) * 50f;
            FindBed();
        }

        /// <summary>Measure a box given in some transform's space in the truck's own: its bounds there.</summary>
        private Bounds InTruck(Transform t, Vector3 centre, Vector3 size)
        {
            var b = new Bounds(transform.InverseTransformPoint(t.TransformPoint(centre)), Vector3.zero);
            for (int k = 1; k < 8; k++)
                b.Encapsulate(transform.InverseTransformPoint(t.TransformPoint(centre + Vector3.Scale(size * 0.5f, new Vector3((k & 1) == 0 ? -1f : 1f, (k & 2) == 0 ? -1f : 1f, (k & 4) == 0 ? -1f : 1f)))));
            b.Encapsulate(transform.InverseTransformPoint(t.TransformPoint(centre - size * 0.5f)));
            return b;
        }

        private void FindBed()
        {
            Vector3 centre = Vector3.zero;
            // The floor of the bed, as modelled.
            foreach (MeshFilter mf in GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || (mf.name != "bed_floor" && mf.name != "p_bed_floor")) continue;
                Bounds b = InTruck(mf.transform, mf.sharedMesh.bounds.center, mf.sharedMesh.bounds.size);
                centre = new Vector3(b.center.x, b.max.y, b.center.z);
                _bed = new Vector3(b.size.x - 0.14f, 1.5f, b.size.z - 0.16f);
                _hasBed = true;
                break;
            }
            if (!_hasBed)
                foreach (BoxCollider box in GetComponentsInChildren<BoxCollider>(true))
                {
                    if (box.name != "Col_Bed") continue;
                    Bounds b = InTruck(box.transform, box.center, box.size);
                    centre = new Vector3(b.center.x, b.min.y + 0.05f, b.center.z);
                    _bed = new Vector3(b.size.x - 0.2f, 1.5f, b.size.z - 0.2f);
                    _hasBed = true;
                    break;
                }
            if (!_hasBed)
                foreach (BoxCollider box in GetComponentsInChildren<BoxCollider>(true))
                {
                    // A closed body: the load goes in the back, through the rear doors, where it shows through the glass.
                    if (box.name != "Col_Body") continue;
                    Bounds b = InTruck(box.transform, box.center, box.size);
                    float length = Mathf.Min(1.6f, b.size.z * 0.34f);
                    centre = new Vector3(b.center.x, b.min.y + 0.24f, b.min.z + 0.22f + length * 0.5f);
                    _bed = new Vector3(b.size.x - 0.5f, 0.8f, length);
                    _hasBed = true;
                    break;
                }
            if (!_hasBed) return;
            _stack = new GameObject("Cargo").transform;
            _stack.SetParent(transform, false);
            _stack.localPosition = centre;
        }

        /// <summary>Take a load on. It is on the truck (and weighs on it) at once; <see cref="Show"/> stacks it up.</summary>
        public void Put(CargoType type)
        {
            Clear();
            if (type == null) return;
            Type = type;
            Load = Mathf.Min(type.Kg, Capacity);
            if (_vehicle != null && _vehicle.Body != null) _vehicle.Body.mass = _empty + Load;
            if (_hasBed) Stack(type);
            Show(0f);
        }

        public void Clear()
        {
            foreach (GameObject p in _pieces) if (p != null) Destroy(p);
            _pieces.Clear();
            Type = null;
            Load = 0f;
            To = -1;
            Worth = 0;
            if (_vehicle != null && _vehicle.Body != null) _vehicle.Body.mass = _empty;
        }

        /// <summary>How much of the load is on the bed to be seen, 0..1: it goes on from the floor up and comes off from the top down.</summary>
        public void Show(float share)
        {
            int n = Mathf.RoundToInt(Mathf.Clamp01(share) * _pieces.Count);
            for (int i = 0; i < _pieces.Count; i++)
                if (_pieces[i] != null && _pieces[i].activeSelf != i < n) _pieces[i].SetActive(i < n);
        }

        // ------------------------------------------------------------------ stacking

        private static Material Colour(Color c, float smoothness)
        {
            int key = ((int)(c.r * 255f) << 16) ^ ((int)(c.g * 255f) << 8) ^ (int)(c.b * 255f) ^ ((int)(smoothness * 15f) << 24);
            if (Paint.TryGetValue(key, out Material m) && m != null) return m;
            Shader sh = Shader.Find("HDRP/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            m = new Material(sh) { name = "Cargo" };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            Paint[key] = m;
            return m;
        }

        private void Piece(PrimitiveType shape, Vector3 at, Vector3 euler, Vector3 scale, Color colour, float smoothness = 0.2f)
        {
            GameObject go = GameObject.CreatePrimitive(shape);
            go.name = "Piece";
            Destroy(go.GetComponent<Collider>());
            go.layer = gameObject.layer;
            go.transform.SetParent(_stack, false);
            go.transform.localPosition = at;
            go.transform.localEulerAngles = euler;
            go.transform.localScale = scale;
            go.GetComponent<MeshRenderer>().sharedMaterial = Colour(colour, smoothness);
            _pieces.Add(go);
        }

        private void Box(float x, float y, float z, float sx, float sy, float sz, Color c, float turn = 0f) => Piece(PrimitiveType.Cube, new Vector3(x, y + sy * 0.5f, z), new Vector3(0f, turn, 0f), new Vector3(sx, sy, sz), c);

        /// <summary>A cylinder lying along the bed.</summary>
        private void Lying(float x, float y, float z, float radius, float length, Color c, float smoothness = 0.2f) =>
            Piece(PrimitiveType.Cylinder, new Vector3(x, y + radius, z), new Vector3(90f, 0f, 0f), new Vector3(radius * 2f, length * 0.5f, radius * 2f), c, smoothness);

        private void Stack(CargoType type)
        {
            var rng = new System.Random(type.Name.GetHashCode());
            float R() => (float)rng.NextDouble();
            float w = _bed.x, l = _bed.z;
            Color c = type.Colour, timber = new Color(0.48f, 0.37f, 0.22f), steel = new Color(0.22f, 0.23f, 0.25f);
            Color Shade(float by) => new Color(c.r * by, c.g * by, c.b * by);
            // Bearers under anything that is lifted on and off with a crane or a fork.
            void Bearers(float length, int count)
            {
                for (int k = 0; k < count; k++) Box(0f, 0f, Mathf.Lerp(-length * 0.4f, length * 0.4f, count == 1 ? 0.5f : k / (float)(count - 1)), w * 0.94f, 0.08f, 0.1f, timber);
            }
            switch (type.Shape)
            {
                case CargoShape.Planks:
                {
                    int stacks = w > 1.8f ? 2 : 1;
                    float sw = (w - 0.08f * (stacks + 1)) / stacks, len = Mathf.Min(l * 0.93f, 4.4f);
                    Bearers(len, 3);
                    for (int layer = 0; layer < 8; layer++)
                        for (int s = 0; s < stacks; s++)
                            Box((s - (stacks - 1) * 0.5f) * (sw + 0.08f), 0.08f + layer * 0.082f, (R() - 0.5f) * 0.06f, sw, 0.07f, len, Shade(0.88f + 0.24f * R()));
                    break;
                }
                case CargoShape.Drums:
                {
                    int nx = Mathf.Max(1, (int)(w / 0.62f)), nz = Mathf.Max(1, (int)(l / 0.62f)), count = Mathf.Min(nx * nz, Mathf.RoundToInt(type.Kg / 200f));
                    Color[] paint = { c, new Color(0.45f, 0.10f, 0.08f), new Color(0.20f, 0.24f, 0.14f) };
                    for (int i = 0; i < count; i++)
                    {
                        int ix = i % nx, iz = i / nx;
                        Piece(PrimitiveType.Cylinder, new Vector3((ix - (nx - 1) * 0.5f) * 0.62f, 0.44f, l * 0.5f - 0.36f - iz * 0.62f), new Vector3(0f, R() * 360f, 0f), new Vector3(0.58f, 0.44f, 0.58f), paint[(ix + iz * 2 + (R() < 0.2f ? 1 : 0)) % 3], 0.45f);
                    }
                    break;
                }
                case CargoShape.Bags:
                {
                    int nx = Mathf.Max(1, (int)(w / 1.16f)), nz = Mathf.Max(1, (int)(l / 1.2f));
                    for (int iz = 0; iz < nz; iz++)
                        for (int ix = 0; ix < nx; ix++)
                        {
                            float x = (ix - (nx - 1) * 0.5f) * 1.16f, z = (iz - (nz - 1) * 0.5f) * 1.2f;
                            Box(x, 0f, z, 1.08f, 0.13f, 1.08f, timber);
                            Box(x, 0.13f, z, 1.0f, 0.34f, 1.0f, Shade(0.95f + 0.1f * R()), (R() - 0.5f) * 4f);
                            Box(x, 0.47f, z, 0.98f, 0.30f, 0.98f, Shade(0.9f + 0.12f * R()), (R() - 0.5f) * 5f);
                        }
                    break;
                }
                case CargoShape.Crates:
                {
                    int nx = Mathf.Max(1, (int)(w / 1.1f)), nz = Mathf.Max(1, (int)(l / 1.15f));
                    for (int iz = 0; iz < nz; iz++)
                        for (int ix = 0; ix < nx; ix++)
                        {
                            float sx = 0.78f + 0.24f * R(), sz = 0.8f + 0.26f * R(), sy = 0.55f + 0.6f * R();
                            Box((ix - (nx - 1) * 0.5f) * 1.1f, 0f, (iz - (nz - 1) * 0.5f) * 1.15f, sx, sy, sz, Shade(0.85f + 0.3f * R()), (R() - 0.5f) * 6f);
                        }
                    break;
                }
                case CargoShape.Logs:
                {
                    float r = Mathf.Clamp(w / 8.6f, 0.2f, 0.32f), len = l * 0.96f;
                    int across = Mathf.Max(2, (int)(w / (2f * r)));
                    for (int layer = 0; layer < 3 && across - layer > 0; layer++)
                        for (int k = 0; k < across - layer; k++)
                            Lying((k - (across - layer - 1) * 0.5f) * 2f * r, layer * r * 1.74f, (R() - 0.5f) * 0.25f, r * (0.9f + 0.15f * R()), len * (0.93f + 0.07f * R()), Shade(0.85f + 0.3f * R()));
                    // Stakes hold the load in.
                    foreach (float z in new[] { -len * 0.36f, len * 0.36f })
                        foreach (float x in new[] { -w * 0.5f + 0.04f, w * 0.5f - 0.04f })
                            Box(x, 0f, z, 0.07f, r * 5.6f, 0.07f, steel);
                    break;
                }
                case CargoShape.Pipes:
                {
                    const float r = 0.085f;
                    int across = Mathf.Clamp((int)(w * 0.8f / (2f * r)), 3, 9);
                    Bearers(l * 0.9f, 3);
                    for (int layer = 0; layer < 3; layer++)
                        for (int k = 0; k < across - layer; k++)
                            Lying((k - (across - layer - 1) * 0.5f) * 2f * r, 0.08f + layer * r * 1.74f, 0f, r, l * 0.97f, Shade(0.9f + 0.25f * R()), 0.5f);
                    break;
                }
                case CargoShape.Beams:
                {
                    float len = l * 0.97f;
                    Bearers(len, 3);
                    for (int k = -1; k <= 1; k++)
                    {
                        float x = k * Mathf.Min(0.62f, w * 0.3f);
                        Box(x, 0.08f, 0f, 0.30f, 0.04f, len, c);
                        Box(x, 0.12f, 0f, 0.045f, 0.50f, len, Shade(0.9f));
                        Box(x, 0.62f, 0f, 0.30f, 0.04f, len, c);
                    }
                    for (int k = 0; k < 4; k++) Box(0f, 0.30f, Mathf.Lerp(-len * 0.42f, len * 0.42f, k / 3f), Mathf.Min(1.5f, w * 0.72f), 0.22f, 0.05f, Shade(0.85f));
                    break;
                }
                case CargoShape.Generator:
                {
                    float bw = Mathf.Min(w * 0.76f, 1.7f), bl = Mathf.Min(l * 0.62f, 2.8f);
                    Box(-bw * 0.36f, 0f, 0f, 0.16f, 0.16f, bl + 0.4f, steel);
                    Box(bw * 0.36f, 0f, 0f, 0.16f, 0.16f, bl + 0.4f, steel);
                    Box(0f, 0.16f, 0f, bw, 1.2f, bl, c);
                    Box(0f, 0.3f, bl * 0.5f + 0.06f, bw * 0.8f, 0.85f, 0.1f, steel);              // radiator
                    Box(bw * 0.5f + 0.03f, 0.55f, -bl * 0.25f, 0.06f, 0.5f, 0.6f, new Color(0.7f, 0.7f, 0.68f));    // control panel
                    Piece(PrimitiveType.Cylinder, new Vector3(-bw * 0.25f, 1.55f, bl * 0.3f), Vector3.zero, new Vector3(0.12f, 0.2f, 0.12f), steel, 0.4f);     // exhaust
                    Piece(PrimitiveType.Cylinder, new Vector3(0f, 0.36f, -bl * 0.5f - 0.45f), new Vector3(0f, 0f, 90f), new Vector3(0.6f, bw * 0.42f, 0.6f), new Color(0.5f, 0.5f, 0.47f), 0.4f);     // fuel tank
                    break;
                }
                case CargoShape.SmallCrates:
                {
                    for (int i = 0; i < 6; i++)
                    {
                        float s = 0.34f + 0.14f * R();
                        Box((i % 2 - 0.5f) * w * 0.48f + (R() - 0.5f) * 0.06f, i >= 4 ? 0.36f : 0f, (i / 2 % 2 - 0.5f) * l * 0.5f, s, i >= 4 ? 0.26f : 0.34f, s * 1.2f, i == 1 || i == 4 ? new Color(0.7f, 0.1f, 0.1f) : c, (R() - 0.5f) * 10f);
                    }
                    break;
                }
                case CargoShape.Sacks:
                {
                    for (int i = 0; i < 9; i++)
                        Piece(PrimitiveType.Sphere, new Vector3((i % 3 - 1f) * w * 0.3f, 0.12f + (i / 6) * 0.2f, (i / 3 % 2 - 0.5f) * l * 0.5f + (R() - 0.5f) * 0.1f), new Vector3(0f, R() * 40f - 20f, 0f), new Vector3(0.42f, 0.24f, 0.62f), Shade(0.85f + 0.3f * R()));
                    break;
                }
                case CargoShape.Cases:
                {
                    for (int i = 0; i < 5; i++)
                        Box((i % 3 - 1f) * w * 0.3f, i >= 3 ? 0.26f : 0f, (R() - 0.5f) * 0.1f, 0.3f, 0.25f, Mathf.Min(1.15f, l * 0.8f), Shade(0.85f + 0.3f * R()), (R() - 0.5f) * 4f);
                    Piece(PrimitiveType.Cylinder, new Vector3(w * 0.34f, 0.5f, -l * 0.3f), new Vector3(8f, 0f, 6f), new Vector3(0.07f, 0.5f, 0.07f), new Color(0.75f, 0.6f, 0.1f), 0.3f);       // a tripod, folded
                    break;
                }
                case CargoShape.Tools:
                {
                    Box(-w * 0.26f, 0f, l * 0.2f, 0.5f, 0.3f, 0.9f, c);
                    Box(w * 0.24f, 0f, l * 0.22f, 0.45f, 0.4f, 0.6f, new Color(0.10f, 0.20f, 0.42f));
                    Box(-w * 0.26f, 0.3f, l * 0.2f, 0.42f, 0.2f, 0.6f, steel);
                    Piece(PrimitiveType.Cylinder, new Vector3(0.05f, 0.14f, -l * 0.24f), Vector3.zero, new Vector3(0.74f, 0.13f, 0.74f), new Color(0.03f, 0.03f, 0.032f), 0.25f);       // a spare wheel, flat
                    Piece(PrimitiveType.Cylinder, new Vector3(w * 0.3f, 0.2f, -l * 0.3f), Vector3.zero, new Vector3(0.24f, 0.2f, 0.24f), new Color(0.6f, 0.1f, 0.08f), 0.4f);            // a jerrycan's worth of oil
                    break;
                }
            }
        }
    }
}
