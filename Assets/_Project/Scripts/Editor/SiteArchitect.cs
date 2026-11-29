using System.Collections.Generic;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// What stands in the yard of each site of a generated world: a workshop at the depot, a saw shed and stacked
    /// timber at the sawmill, houses in the village, a lattice mast, a headframe, and so on.
    /// <para>There are no modelled buildings, so they are built here from boxes, slabs, cylinders and walls with
    /// openings cut in them, clad in Poly Haven photographs (CC0; tools/assets/fetch_polyhaven.pl). A site is first
    /// worked out as plain lists of vertices and collision boxes (<see cref="SiteKit"/>, which touches no Unity
    /// object and so can be run and measured outside the editor), then turned into one mesh and one GameObject a
    /// building.</para>
    /// Every face goes through one routine (<c>Part.Quad4</c>), which is where the winding is decided.
    /// </summary>
    public static partial class HaulerTestSceneBuilder
    {
        private static Material[] SiteMats;

        /// <summary>
        /// Build a site's buildings under <paramref name="yard"/> (the centre of a level pad, +Z north).
        /// <paramref name="gateYaw"/> is the compass bearing at which the track arrives: that side and the middle are left clear.
        /// </summary>
        private static void BuildSiteBuildings(Transform yard, Surfaces s, string siteName, bool pump, float gateYaw, int seed, System.Action<Mesh> keep)
        {
            Material[] mats = SiteMaterials(s);
            List<SiteKit.Part> parts = SiteKit.Plan(siteName, pump, seed);
            // A site is planned with its gate at −Z; turn the plan so that side meets the track.
            float turn = gateYaw + 180f;
            Quaternion round = Quaternion.Euler(0f, turn, 0f);
            string tag = (siteName ?? "Yard").Replace(' ', '_');
            for (int i = 0; i < parts.Count; i++)
            {
                SiteKit.Part p = parts[i];
                var mesh = new Mesh { name = $"Site_{tag}_{seed}_{i}_{p.Name}" };
                if (p.V.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.SetVertices(p.V);
                mesh.SetNormals(p.N);
                mesh.SetUVs(0, p.Uv);
                var used = new List<Material>();
                for (int m = 0; m < p.Tris.Length; m++)
                    if (p.Tris[m] != null && p.Tris[m].Count > 0) used.Add(mats[m]);
                mesh.subMeshCount = used.Count;
                int sub = 0;
                for (int m = 0; m < p.Tris.Length; m++)
                    if (p.Tris[m] != null && p.Tris[m].Count > 0) mesh.SetTriangles(p.Tris[m], sub++);
                mesh.RecalculateTangents();
                mesh.RecalculateBounds();
                keep?.Invoke(mesh);

                var go = new GameObject(p.Name);
                go.transform.SetParent(yard, false);
                go.transform.localPosition = round * p.At;
                go.transform.localRotation = Quaternion.Euler(0f, turn + p.Yaw, 0f);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = used.ToArray();
                renderer.shadowCastingMode = p.Shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                for (int k = 0; k < p.SolidAt.Count; k++)
                {
                    var box = go.AddComponent<BoxCollider>();
                    box.center = p.SolidAt[k];
                    box.size = p.SolidSize[k];
                    box.sharedMaterial = s.Hard;
                }
                go.isStatic = true;
            }
        }

        /// <summary>The materials, in <see cref="SiteKit.SM"/> order. A photograph that has not been fetched becomes a flat colour.</summary>
        private static Material[] SiteMaterials(Surfaces s)
        {
            if (SiteMats != null)
            {
                bool whole = true;
                foreach (Material m in SiteMats) if (m == null) whole = false;        // the Generated folder may have been deleted since
                if (whole) return SiteMats;
            }
            EnsureNatureFolders();
            EnsureFolder(GenDir + "/Materials");
            // metres: how much wall one copy of the photograph covers (the meshes' texture coordinates are in metres).
            Material Clad(string name, string id, float metres, Color tint, Color flat, float smoothness, Material instead = null)
            {
                Texture2D colour = PhColour(id);
                if (colour != null) return NatureMaterial(name, colour, PhNormal(id), MaskFromArm(id), tint, smoothness, false, 1f / metres);
                return instead != null ? instead : Mat("M_" + name, flat, smoothness);
            }
            var mats = new Material[(int)SiteKit.SM.Count];
            void Set(SiteKit.SM m, Material mat) => mats[(int)m] = mat;
            Set(SiteKit.SM.Boards, Clad("Site_Boards", "weathered_planks", 2f, Color.white, new Color(0.26f, 0.21f, 0.17f), 0.15f));
            Set(SiteKit.SM.SidingRed, Clad("Site_SidingRed", "weathered_brown_planks", 1.8f, new Color(1f, 0.66f, 0.55f), new Color(0.36f, 0.16f, 0.12f), 0.15f));
            Set(SiteKit.SM.SidingOchre, Clad("Site_SidingOchre", "weathered_brown_planks", 1.8f, new Color(1f, 0.90f, 0.58f), new Color(0.45f, 0.36f, 0.18f), 0.15f));
            Set(SiteKit.SM.SidingGreen, Clad("Site_SidingGreen", "green_rough_planks", 1.5f, Color.white, new Color(0.22f, 0.32f, 0.26f), 0.2f));
            Set(SiteKit.SM.RawWood, Clad("Site_RawWood", "raw_plank_wall", 2.2f, Color.white, new Color(0.66f, 0.50f, 0.30f), 0.15f));
            Set(SiteKit.SM.Tin, Clad("Site_Tin", "corrugated_iron_02", 2.7f, Color.white, new Color(0.36f, 0.37f, 0.36f), 0.4f));
            Set(SiteKit.SM.TinRust, Clad("Site_TinRust", "rusty_corrugated_iron", 2f, Color.white, new Color(0.34f, 0.14f, 0.08f), 0.2f));
            Set(SiteKit.SM.TinRed, Clad("Site_TinRed", "corrugated_iron_02", 2.7f, new Color(0.95f, 0.40f, 0.32f), new Color(0.36f, 0.13f, 0.10f), 0.35f));
            Set(SiteKit.SM.TinGreen, Clad("Site_TinGreen", "corrugated_iron_02", 2.7f, new Color(0.50f, 0.72f, 0.52f), new Color(0.17f, 0.26f, 0.19f), 0.35f));
            Set(SiteKit.SM.Steel, Clad("Site_Steel", "rusty_metal_02", 2f, new Color(0.62f, 0.64f, 0.66f), new Color(0.42f, 0.43f, 0.44f), 0.4f));
            Set(SiteKit.SM.SteelGreen, Clad("Site_SteelGreen", "rusty_metal_02", 2f, new Color(0.30f, 0.46f, 0.30f), new Color(0.20f, 0.30f, 0.20f), 0.4f));
            Set(SiteKit.SM.SteelYellow, Clad("Site_SteelYellow", "rusty_metal_02", 2f, new Color(0.95f, 0.72f, 0.18f), new Color(0.70f, 0.50f, 0.10f), 0.4f));
            Set(SiteKit.SM.SteelRed, Clad("Site_SteelRed", "rusty_metal_02", 2f, new Color(0.80f, 0.20f, 0.15f), new Color(0.55f, 0.13f, 0.10f), 0.4f));
            Set(SiteKit.SM.SteelWhite, Clad("Site_SteelWhite", "rusty_metal_02", 2f, new Color(0.95f, 0.95f, 0.92f), new Color(0.72f, 0.72f, 0.70f), 0.4f));
            Set(SiteKit.SM.SteelRust, Clad("Site_SteelRust", "rusty_metal_02", 2f, new Color(0.62f, 0.36f, 0.24f), new Color(0.36f, 0.19f, 0.11f), 0.2f));
            Set(SiteKit.SM.Concrete, Clad("Site_Concrete", "concrete_wall_006", 2.5f, Color.white, new Color(0.45f, 0.44f, 0.42f), 0.2f, s.Concrete));
            Set(SiteKit.SM.Brick, Clad("Site_Brick", "red_brick_03", 1.1f, Color.white, new Color(0.40f, 0.20f, 0.16f), 0.15f));
            Set(SiteKit.SM.Canvas, Clad("Site_Canvas", "hessian_380", 0.9f, new Color(0.72f, 0.85f, 0.75f), new Color(0.42f, 0.42f, 0.26f), 0.1f));
            Set(SiteKit.SM.Hay, Clad("Site_Hay", "hessian_380", 0.5f, new Color(1f, 0.95f, 0.70f), new Color(0.68f, 0.55f, 0.25f), 0.1f));
            Set(SiteKit.SM.Bark, Clad("Site_Bark", "pine_bark", 1.5f, Color.white, new Color(0.33f, 0.22f, 0.12f), 0.15f, s.Log));
            Set(SiteKit.SM.Spoil, Clad("Site_Spoil", "gravelly_sand", 3f, new Color(0.62f, 0.62f, 0.64f), new Color(0.38f, 0.37f, 0.36f), 0.1f));
            Set(SiteKit.SM.Sawdust, Clad("Site_Sawdust", "gravelly_sand", 3f, new Color(1f, 0.82f, 0.50f), new Color(0.62f, 0.48f, 0.26f), 0.1f));
            Set(SiteKit.SM.Glass, Mat("M_SiteGlass", new Color(0.03f, 0.04f, 0.05f), 0.9f));
            Set(SiteKit.SM.Dark, Mat("M_SiteDark", new Color(0.03f, 0.03f, 0.03f), 0.1f));          // an open doorway, a tyre
            Set(SiteKit.SM.Trim, Mat("M_SiteTrim", new Color(0.74f, 0.72f, 0.66f), 0.25f));        // painted joinery
            Set(SiteKit.SM.Wire, Mat("M_SiteWire", new Color(0.10f, 0.10f, 0.11f), 0.4f));
            SiteMats = mats;
            return mats;
        }

        // ------------------------------------------------------------------ the sites, as plain geometry

        /// <summary>
        /// The sites worked out as vertices, triangles and collision boxes. Nothing here makes a Unity object (only
        /// vectors and arithmetic), so it can be compiled into a console program and its winding and clearances measured.
        /// <para>Conventions: a site is planned with the centre of the yard at the origin and its gate at −Z, in
        /// metres. A face is always described as seen from outside, bottom-left corner first, then the corners to its
        /// right and above; texture coordinates are metres along those two directions.</para>
        /// </summary>
        private static class SiteKit
        {
            public enum SM
            {
                Boards, SidingRed, SidingOchre, SidingGreen, RawWood, Tin, TinRust, TinRed, TinGreen, Steel, SteelGreen, SteelYellow, SteelRed, SteelWhite, SteelRust,
                Concrete, Brick, Canvas, Hay, Bark, Spoil, Sawdust, Glass, Dark, Trim, Wire, Count
            }

            // Faces of a box to leave out (S = −Z, N = +Z, E = +X, W = −X, T = top, B = bottom), and which way boards or ribs run on it.
            public const int HS = 1, HN = 2, HE = 4, HW = 8, HT = 16, HB = 32, Ends = HS | HN, AsShot = -1, AlongX = 0, AlongY = 1, AlongZ = 2;
            public const int FTrim = 1, FBars = 2, FBrace = 4;                 // an opening: boards round it, glazing bars, braced leaves
            public const int FenceRail = 0, FenceBoard = 1, FenceSheet = 2;
            public const float ClearRadius = 15f, PadRadius = 33f, LaneHalf = 6f;

            private static readonly Vector3 Up = new Vector3(0f, 1f, 0f);
            public static Vector3 V3(float x, float y, float z) => new Vector3(x, y, z);
            public static float Rnd(System.Random g, float a, float b) => a + (float)g.NextDouble() * (b - a);

            /// <summary>The photographs whose boards run across the picture; in the others (boards, corrugated iron) they run up it.</summary>
            private static bool Across(SM m) => m == SM.SidingRed || m == SM.SidingOchre || m == SM.SidingGreen || m == SM.RawWood;

            /// <summary>A placement: an origin and three axes. Always a rotation, never a mirror, or faces would turn inside out.</summary>
            public struct Fr
            {
                public Vector3 O, X, Y, Z;
                public Fr(Vector3 o, Vector3 x, Vector3 y, Vector3 z) { O = o; X = x; Y = y; Z = z; }
                public static Fr Identity => new Fr(new Vector3(0f, 0f, 0f), new Vector3(1f, 0f, 0f), new Vector3(0f, 1f, 0f), new Vector3(0f, 0f, 1f));
                /// <summary>Turned about the vertical, clockwise seen from above (as a compass bearing, and as Unity's Y rotation).</summary>
                public static Fr Yaw(Vector3 o, float degrees)
                {
                    float a = degrees * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
                    return new Fr(o, new Vector3(c, 0f, -s), new Vector3(0f, 1f, 0f), new Vector3(s, 0f, c));
                }
                /// <summary>Upside down (half a turn about X).</summary>
                public static Fr Flipped(Vector3 o) => new Fr(o, new Vector3(1f, 0f, 0f), new Vector3(0f, -1f, 0f), new Vector3(0f, 0f, -1f));
                public Vector3 P(Vector3 p) => O + X * p.x + Y * p.y + Z * p.z;
                public Vector3 D(Vector3 d) => X * d.x + Y * d.y + Z * d.z;
                public Fr Then(Fr f) => new Fr(P(f.O), D(f.X), D(f.Y), D(f.Z));
            }

            /// <summary>An opening in a wall: a window, a door, a truck door. X is from the wall's left end seen from outside, Y from its foot.</summary>
            public struct Hole
            {
                public float X, Y, W, H, Depth, Open;       // Open: the share of the height, from the ground, that stands open (dark)
                public SM Back, Frame;
                public int Flags;
            }

            public static Hole Window(float x, float y, float w, float h, SM frame = SM.Trim, int flags = FTrim | FBars) =>
                new Hole { X = x, Y = y, W = w, H = h, Depth = 0.09f, Back = SM.Glass, Frame = frame, Flags = flags };
            public static Hole Door(float x, SM leaf, SM frame = SM.Trim, int flags = FTrim, float w = 0.9f, float h = 2f) =>
                new Hole { X = x, Y = 0f, W = w, H = h, Depth = 0.07f, Back = leaf, Frame = frame, Flags = flags };
            public static Hole Gate(float x, float w, float h, SM leaf, SM frame, float open = 0f, int flags = 0) =>
                new Hole { X = x, Y = 0f, W = w, H = h, Depth = 0.22f, Back = leaf, Frame = frame, Open = open, Flags = flags };

            /// <summary>One building, or one lot of things that turn together: a mesh in several materials and its collision boxes.</summary>
            public sealed class Part
            {
                public readonly string Name;
                public readonly Vector3 At;
                public readonly float Yaw;
                public bool Shadows = true;
                public readonly List<Vector3> V = new List<Vector3>(1024), N = new List<Vector3>(1024);
                public readonly List<Vector2> Uv = new List<Vector2>(1024);
                public readonly List<int>[] Tris = new List<int>[(int)SM.Count];
                public readonly List<Vector3> SolidAt = new List<Vector3>(), SolidSize = new List<Vector3>();
                public Fr F = Fr.Identity;          // where what is being built stands within the part

                public Part(string name, Vector3 at, float yaw) { Name = name; At = at; Yaw = yaw; }

                private List<int> T(SM m) { int i = (int)m; return Tris[i] ?? (Tris[i] = new List<int>(256)); }
                private void Vtx(Vector3 p, Vector3 n, Vector2 uv) { V.Add(p); N.Add(n); Uv.Add(uv); }
                private void Flat(Vector3 p, Vector3 n, Vector3 r, Vector3 u, bool turn)
                {
                    float a = Vector3.Dot(p, r), b = Vector3.Dot(p, u);
                    Vtx(p, n, turn ? new Vector2(b, a) : new Vector2(a, b));
                }

                /// <summary>Build something somewhere else in the part: <paramref name="build"/> works in the frame <paramref name="f"/>.</summary>
                public void In(Fr f, System.Action build) { Fr was = F; F = was.Then(f); build(); F = was; }
                public void In(Vector3 at, float yaw, System.Action build) => In(Fr.Yaw(at, yaw), build);

                /// <summary>
                /// A flat face, its corners as seen from in front of it: bottom-left, bottom-right, top-right, top-left.
                /// Unity draws the side on which a triangle's corners go clockwise, which for (p0, p1, p2) is the side
                /// cross(p1 − p0, p2 − p0) points to; with "up" × "right" pointing at the viewer that makes the
                /// triangles (bl, tl, tr) and (bl, tr, br). The picture is laid on in metres, the right way up
                /// (<paramref name="turn"/>: on its side), and runs on unbroken across faces in one plane.
                /// </summary>
                public void Quad4(SM m, Vector3 bl, Vector3 br, Vector3 tr, Vector3 tl, bool turn = false)
                {
                    bl = F.P(bl); br = F.P(br); tr = F.P(tr); tl = F.P(tl);
                    Vector3 n = (Vector3.Cross(tl - bl, tr - bl) + Vector3.Cross(tr - bl, br - bl)).normalized;
                    Vector3 r = br - bl;
                    if (r.sqrMagnitude < 1e-8f) r = tr - tl;
                    r = (r - n * Vector3.Dot(r, n)).normalized;
                    Vector3 u = Vector3.Cross(r, n);
                    int i = V.Count;
                    Flat(bl, n, r, u, turn); Flat(br, n, r, u, turn); Flat(tr, n, r, u, turn); Flat(tl, n, r, u, turn);
                    List<int> t = T(m);
                    t.Add(i); t.Add(i + 3); t.Add(i + 2);
                    t.Add(i); t.Add(i + 2); t.Add(i + 1);
                }

                /// <summary>A rectangle from its bottom-left corner, the way to its right and the way up, as seen from in front.</summary>
                public void Quad(SM m, Vector3 o, Vector3 right, Vector3 up, bool turn = false) => Quad4(m, o, o + right, o + right + up, o + up, turn);

                /// <summary>A triangle seen from in front: <paramref name="b"/> to the right of <paramref name="a"/>, <paramref name="c"/> above them.</summary>
                public void Tri(SM m, Vector3 a, Vector3 b, Vector3 c, bool turn = false)
                {
                    a = F.P(a); b = F.P(b); c = F.P(c);
                    Vector3 n = Vector3.Cross(c - a, b - a).normalized, r = (b - a).normalized, u = Vector3.Cross(r, n);
                    int i = V.Count;
                    Flat(a, n, r, u, turn); Flat(b, n, r, u, turn); Flat(c, n, r, u, turn);
                    List<int> t = T(m);
                    t.Add(i); t.Add(i + 2); t.Add(i + 1);
                }

                private static bool Turned(SM m, int run, int rightAxis, int upAxis) => run == upAxis ? Across(m) : run == rightAxis && !Across(m);

                /// <summary>A box by its centre and size. <paramref name="hide"/>: faces nobody will see. <paramref name="run"/>: the axis its boards or ribs lie along.</summary>
                public void Box(SM m, Vector3 c, Vector3 size, int hide = 0, int run = AsShot)
                {
                    Vector3 x = new Vector3(size.x, 0f, 0f), y = new Vector3(0f, size.y, 0f), z = new Vector3(0f, 0f, size.z), lo = c - size * 0.5f;
                    if ((hide & HS) == 0) Quad(m, lo, x, y, Turned(m, run, 0, 1));
                    if ((hide & HN) == 0) Quad(m, lo + x + z, -x, y, Turned(m, run, 0, 1));
                    if ((hide & HE) == 0) Quad(m, lo + x, z, y, Turned(m, run, 2, 1));
                    if ((hide & HW) == 0) Quad(m, lo + z, -z, y, Turned(m, run, 2, 1));
                    if ((hide & HT) == 0) Quad(m, lo + y, x, z, Turned(m, run, 0, 2));
                    if ((hide & HB) == 0) Quad(m, lo + x, -x, z, Turned(m, run, 0, 2));
                }

                /// <summary>A straight length of timber or steel from <paramref name="a"/> to <paramref name="b"/>, w wide and h deep; HS and HN are its two ends.</summary>
                public void Beam(SM m, Vector3 a, Vector3 b, float w, float h, int hide = 0)
                {
                    Vector3 d = b - a;
                    float len = d.magnitude;
                    if (len < 1e-4f) return;
                    Vector3 z = d / len;
                    Vector3 x = Mathf.Abs(z.y) > 0.999f ? new Vector3(1f, 0f, 0f) : Vector3.Cross(Up, z).normalized;
                    Vector3 y = Vector3.Cross(z, x);
                    Fr was = F;
                    F = was.Then(new Fr(a + d * 0.5f, x, y, z));
                    Box(m, new Vector3(0f, 0f, 0f), new Vector3(w, h, len), hide, AlongZ);
                    F = was;
                }

                /// <summary>
                /// A sheet with thickness (a roof slope, a canopy): its upper face as <see cref="Quad4"/>, the rest
                /// <paramref name="thick"/> below it in the edge material. <paramref name="top"/> false leaves out the
                /// edge along the top, where two slopes meet.
                /// </summary>
                public void Slab(SM face, SM edge, Vector3 bl, Vector3 br, Vector3 tr, Vector3 tl, float thick, bool top = true)
                {
                    Vector3 n = Vector3.Cross(tl - bl, br - bl).normalized * thick;
                    Quad4(face, bl, br, tr, tl);
                    Quad4(edge, br - n, bl - n, tl - n, tr - n);
                    Quad4(edge, bl - n, br - n, br, bl);
                    if (top) Quad4(edge, tr - n, tl - n, tl, tr);
                    Quad4(edge, br - n, tr - n, tr, br);
                    Quad4(edge, tl - n, bl - n, bl, tl);
                }

                /// <summary>
                /// A round bar, drum or cone from <paramref name="a"/> to <paramref name="b"/>, smooth-shaded.
                /// <paramref name="caps"/>: 1 closes the <paramref name="a"/> end, 2 the <paramref name="b"/> end.
                /// The picture goes round it, its top towards <paramref name="b"/> (<paramref name="turn"/>: along it instead, so ribs become hoops).
                /// </summary>
                public void Cyl(SM m, Vector3 a, Vector3 b, float ra, float rb, int sides, int caps = 0, SM cap = SM.Count, bool turn = false)
                {
                    Vector3 t = b - a;
                    float len = t.magnitude;
                    if (len < 1e-4f) return;
                    t /= len;
                    Vector3 x = Mathf.Abs(t.y) > 0.999f ? new Vector3(1f, 0f, 0f) : Vector3.Cross(Up, t).normalized;
                    Vector3 z = Vector3.Cross(x, t);             // so that going round is to the right, seen from outside with b up
                    float slope = (ra - rb) / len, girth = 2f * Mathf.PI * Mathf.Max(ra, rb);
                    int first = V.Count;
                    for (int k = 0; k <= sides; k++)
                    {
                        float ang = k / (float)sides * 2f * Mathf.PI, u = k / (float)sides * girth;
                        Vector3 p = x * Mathf.Cos(ang) + z * Mathf.Sin(ang), n = F.D((p + t * slope).normalized);
                        Vtx(F.P(a + p * ra), n, turn ? new Vector2(0f, u) : new Vector2(u, 0f));
                        Vtx(F.P(b + p * rb), n, turn ? new Vector2(len, u) : new Vector2(u, len));
                    }
                    List<int> tris = T(m);
                    for (int k = 0; k < sides; k++)
                    {
                        int i = first + k * 2;               // bl = i, tl = i + 1, br = i + 2, tr = i + 3
                        if (rb > 1e-4f) { tris.Add(i); tris.Add(i + 1); tris.Add(i + 3); }
                        if (ra > 1e-4f) { tris.Add(i); tris.Add(i + 3); tris.Add(i + 2); }
                    }
                    SM lid = cap == SM.Count ? m : cap;
                    for (int k = 0; k < sides; k++)
                    {
                        float a0 = k / (float)sides * 2f * Mathf.PI, a1 = (k + 1) / (float)sides * 2f * Mathf.PI;
                        Vector3 p0 = x * Mathf.Cos(a0) + z * Mathf.Sin(a0), p1 = x * Mathf.Cos(a1) + z * Mathf.Sin(a1);
                        if ((caps & 2) != 0 && rb > 1e-4f) Tri(lid, b, b + p0 * rb, b + p1 * rb);
                        if ((caps & 1) != 0 && ra > 1e-4f) Tri(lid, a, a + p1 * ra, a + p0 * ra);
                    }
                }

                /// <summary>A heap of something loose: a lumpy cone, no two alike.</summary>
                public void Heap(SM m, Vector3 c, float r, float h, int sides, System.Random g, bool solid = true)
                {
                    var rim = new float[sides];
                    for (int k = 0; k < sides; k++) rim[k] = r * Rnd(g, 0.86f, 1.06f);
                    Vector3 top = c + new Vector3(Rnd(g, -0.12f, 0.12f) * r, h, Rnd(g, -0.12f, 0.12f) * r);
                    float run = Mathf.Sqrt(r * r + h * h);
                    int first = V.Count;
                    for (int k = 0; k <= sides; k++)
                    {
                        float ang = k / (float)sides * 2f * Mathf.PI, u = k / (float)sides * 2f * Mathf.PI * r * 0.7f;
                        var d = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                        Vector3 n = F.D((d * h + Up * r).normalized);
                        float rk = rim[k % sides];
                        Vtx(F.P(c + d * rk), n, new Vector2(u, 0f));
                        Vtx(F.P(c + d * (rk * 0.5f) + Up * (h * 0.58f)), n, new Vector2(u, run * 0.55f));
                        Vtx(F.P(top), F.D((d * h * 0.4f + Up * r).normalized), new Vector2(u, run));
                    }
                    List<int> tris = T(m);
                    for (int k = 0; k < sides; k++)
                    {
                        int i = first + k * 3;               // foot = i, waist = i + 1, top = i + 2; the next round the heap is 3 on
                        tris.Add(i); tris.Add(i + 1); tris.Add(i + 4);
                        tris.Add(i); tris.Add(i + 4); tris.Add(i + 3);
                        tris.Add(i + 1); tris.Add(i + 2); tris.Add(i + 4);
                    }
                    if (!solid) return;
                    // A cone cannot be a box: three steps of boxes stand in for it.
                    Solid(c + Up * (h * 0.15f), new Vector3(r * 1.5f, h * 0.3f, r * 1.5f));
                    Solid(c + Up * (h * 0.40f), new Vector3(r * 1.0f, h * 0.5f, r * 1.0f));
                    Solid(c + Up * (h * 0.62f), new Vector3(r * 0.5f, h * 0.6f, r * 0.5f));
                }

                /// <summary>
                /// A wall face with openings let into it. <paramref name="o"/> is its bottom-left corner seen from outside and
                /// <paramref name="right"/> (level, length one) the way along it; the openings must not overlap along it.
                /// </summary>
                public void Wall(SM m, Vector3 o, Vector3 right, float len, float h, Hole[] holes)
                {
                    Fr was = F;
                    F = was.Then(new Fr(o, right, Up, Vector3.Cross(right, Up)));        // x along the wall, y up, z into the building
                    float x = 0f;
                    if (holes != null && holes.Length > 0)
                    {
                        var hs = (Hole[])holes.Clone();
                        System.Array.Sort(hs, (a, b) => a.X.CompareTo(b.X));
                        foreach (Hole k in hs)
                        {
                            float x0 = k.X, x1 = k.X + k.W, y0 = k.Y, y1 = k.Y + k.H, d = k.Depth, xm = (x0 + x1) * 0.5f;
                            if (x0 > x + 0.001f) Quad(m, V3(x, 0f, 0f), V3(x0 - x, 0f, 0f), V3(0f, h, 0f));
                            if (y0 > 0.001f) Quad(m, V3(x0, 0f, 0f), V3(k.W, 0f, 0f), V3(0f, y0, 0f));
                            if (y1 < h - 0.001f) Quad(m, V3(x0, y1, 0f), V3(k.W, 0f, 0f), V3(0f, h - y1, 0f));
                            // The reveals: left, right, sill, head.
                            Quad4(k.Frame, V3(x0, y0, 0f), V3(x0, y0, d), V3(x0, y1, d), V3(x0, y1, 0f));
                            Quad4(k.Frame, V3(x1, y0, d), V3(x1, y0, 0f), V3(x1, y1, 0f), V3(x1, y1, d));
                            if (y0 > 0.001f) Quad4(k.Frame, V3(x0, y0, 0f), V3(x1, y0, 0f), V3(x1, y0, d), V3(x0, y0, d));
                            Quad4(k.Frame, V3(x0, y1, d), V3(x1, y1, d), V3(x1, y1, 0f), V3(x0, y1, 0f));
                            // What fills it: glass, a leaf, or a leaf run part of the way up over a dark inside.
                            float open = k.H * Mathf.Clamp01(k.Open);
                            if (open > 0.01f) Quad(SM.Dark, V3(x0, y0, d), V3(k.W, 0f, 0f), V3(0f, open, 0f));
                            if (open < k.H - 0.01f) Quad(k.Back, V3(x0, y0 + open, d), V3(k.W, 0f, 0f), V3(0f, k.H - open, 0f));
                            if ((k.Flags & FTrim) != 0)
                            {
                                const float tw = 0.09f, proud = 0.035f;
                                float yb = y0 > 0.001f ? y0 - tw : y0, yt = y1 + tw;
                                Box(k.Frame, V3(x0 - tw * 0.5f, (yb + yt) * 0.5f, -proud * 0.5f), V3(tw, yt - yb, proud), HN);
                                Box(k.Frame, V3(x1 + tw * 0.5f, (yb + yt) * 0.5f, -proud * 0.5f), V3(tw, yt - yb, proud), HN);
                                Box(k.Frame, V3(xm, y1 + tw * 0.5f, -proud * 0.5f), V3(k.W, tw, proud), HN | HE | HW);
                                if (y0 > 0.001f) Box(k.Frame, V3(xm, y0 - tw * 0.5f, -proud * 0.5f - 0.015f), V3(k.W + tw * 2f + 0.05f, tw, proud + 0.03f), HN);
                            }
                            if ((k.Flags & FBars) != 0)
                            {
                                Box(k.Frame, V3(xm, (y0 + y1) * 0.5f, d - 0.012f), V3(0.045f, k.H, 0.024f), HN | HT | HB);
                                Box(k.Frame, V3(xm, y0 + k.H * 0.55f, d - 0.013f), V3(k.W, 0.045f, 0.026f), HN | HE | HW);
                            }
                            if ((k.Flags & FBrace) != 0)
                            {
                                // Two leaves, each braced corner to corner.
                                float zb = d - 0.02f, half = k.W * 0.5f;
                                Box(k.Frame, V3(xm, (y0 + y1) * 0.5f, zb), V3(0.16f, k.H, 0.04f), HN | HT | HB);
                                for (int s = 0; s < 2; s++)
                                {
                                    float l = x0 + s * half + 0.1f, r = l + half - 0.2f;
                                    Beam(k.Frame, V3(l, y0 + 0.1f, zb), V3(r, y1 - 0.1f, zb), 0.04f, 0.14f, Ends);
                                    Beam(k.Frame, V3(l, y1 - 0.1f, zb), V3(r, y0 + 0.1f, zb), 0.04f, 0.14f, Ends);
                                }
                            }
                            x = x1;
                        }
                    }
                    if (x < len - 0.001f) Quad(m, V3(x, 0f, 0f), V3(len - x, 0f, 0f), V3(0f, h, 0f));
                    F = was;
                }

                /// <summary>Something a truck cannot drive through: a box collider. Square to the part, so only build these in frames turned by quarter turns.</summary>
                public void Solid(Vector3 centre, Vector3 size)
                {
                    SolidAt.Add(F.P(centre));
                    SolidSize.Add(new Vector3(
                        Mathf.Abs(F.X.x) * size.x + Mathf.Abs(F.Y.x) * size.y + Mathf.Abs(F.Z.x) * size.z,
                        Mathf.Abs(F.X.y) * size.x + Mathf.Abs(F.Y.y) * size.y + Mathf.Abs(F.Z.y) * size.z,
                        Mathf.Abs(F.X.z) * size.x + Mathf.Abs(F.Y.z) * size.y + Mathf.Abs(F.Z.z) * size.z));
                }
            }

            /// <summary>A site being planned: its buildings, and two lots every site has, the things lying about the yard and the wires.</summary>
            public sealed class Site
            {
                public readonly List<Part> Parts = new List<Part>();
                public readonly System.Random Rng;
                public readonly Part Yard, Lines;
                public Site(int seed)
                {
                    Rng = new System.Random(seed);
                    Yard = Add("Yard", 0f, 0f, 0f);
                    Lines = Add("Lines", 0f, 0f, 0f);
                    Lines.Shadows = false;
                }
                public Part Add(string name, float x, float z, float yaw)
                {
                    var p = new Part(name, new Vector3(x, 0f, z), yaw);
                    Parts.Add(p);
                    return p;
                }
            }

            /// <summary>The bearing a building at (x, z) must be turned to for its front (its −Z side) to look at the middle of the yard.</summary>
            public static float Facing(float x, float z) => Mathf.Atan2(x, z) * Mathf.Rad2Deg;

            public static List<Part> Plan(string siteName, bool pump, int seed)
            {
                var l = new Site(seed);
                switch (siteName)
                {
                    case "DEPOT": Depot(l); break;
                    case "SAWMILL": Sawmill(l); break;
                    case "QUARRY": Quarry(l); break;
                    case "VILLAGE": Village(l); break;
                    case "LOGGING CAMP": LoggingCamp(l); break;
                    case "FARM": Farm(l); break;
                    case "LAKE DOCK": LakeDock(l); break;
                    case "RADIO MAST": RadioMast(l); break;
                    case "FIELD CAMP": FieldCamp(l); break;
                    case "OLD MINE": OldMine(l); break;
                    default: GenericYard(l); break;
                }
                if (pump) PumpIsland(l);
                l.Parts.RemoveAll(p => p.V.Count == 0);
                return l.Parts;
            }

            // ------------------------------------------------------------------ pieces of buildings

            /// <summary>
            /// A pitched roof over a plan L (along X, the ridge) by D: two slopes of sheet with thickness, overhanging
            /// the eaves and the gables, and a cap along the ridge. The eaves' and gables' edges are the fascia.
            /// </summary>
            public static void GableRoof(Part p, float L, float D, float eave, float pitch, SM roof, SM edge, float over, float thick = 0.1f)
            {
                float tan = Mathf.Tan(pitch * Mathf.Deg2Rad), hx = L * 0.5f + over * 0.85f, ze = D * 0.5f + over;
                const float lift = 0.06f;               // the sheet lies on the walls, not in them
                float ye = eave - over * tan + lift, yr = eave + D * 0.5f * tan + lift;
                p.Slab(roof, edge, V3(-hx, ye, -ze), V3(hx, ye, -ze), V3(hx, yr, 0f), V3(-hx, yr, 0f), thick, false);
                p.Slab(roof, edge, V3(hx, ye, ze), V3(-hx, ye, ze), V3(-hx, yr, 0f), V3(hx, yr, 0f), thick, false);
                p.Box(roof, V3(0f, yr + 0.02f, 0f), V3(hx * 2f + 0.06f, 0.07f, 0.34f), HB);
            }

            /// <summary>
            /// A building with a pitched roof standing on y = 0: L along X (the ridge) by D, its walls with their
            /// openings (south is −Z), gables at the X ends, a plinth, corner boards, and its collision.
            /// </summary>
            public static void Gabled(Part p, float L, float D, float eave, float pitch, float plinth, SM wall, SM gable, SM roof, SM trim, SM foot,
                Hole[] south, Hole[] north, Hole[] east, Hole[] west, float over = 0.4f, bool corners = true)
            {
                float hx = L * 0.5f, hz = D * 0.5f, ridge = eave + hz * Mathf.Tan(pitch * Mathf.Deg2Rad), wh = eave - plinth;
                if (plinth > 0.01f) p.Box(foot, V3(0f, plinth * 0.5f, 0f), V3(L + 0.12f, plinth, D + 0.12f), HB);
                p.Wall(wall, V3(-hx, plinth, -hz), V3(1f, 0f, 0f), L, wh, south);
                p.Wall(wall, V3(hx, plinth, hz), V3(-1f, 0f, 0f), L, wh, north);
                p.Wall(wall, V3(hx, plinth, -hz), V3(0f, 0f, 1f), D, wh, east);
                p.Wall(wall, V3(-hx, plinth, hz), V3(0f, 0f, -1f), D, wh, west);
                p.Tri(gable, V3(hx, eave, -hz), V3(hx, eave, hz), V3(hx, ridge, 0f));
                p.Tri(gable, V3(-hx, eave, hz), V3(-hx, eave, -hz), V3(-hx, ridge, 0f));
                if (corners)
                    for (int k = 0; k < 4; k++)
                        p.Box(trim, V3((k % 2 == 0 ? -hx : hx), plinth + wh * 0.5f, (k < 2 ? -hz : hz)), V3(0.16f, wh, 0.16f), HT | HB);
                GableRoof(p, L, D, eave, pitch, roof, trim, over);
                p.Solid(V3(0f, eave * 0.5f, 0f), V3(L, eave, D));
                p.Solid(V3(0f, (eave + ridge) * 0.5f, 0f), V3(L, ridge - eave, D * 0.5f));
            }

            /// <summary>A porch on the south wall (at z = <paramref name="front"/>): a deck, a step, two posts and a lean-to roof tucked under the eave.</summary>
            public static void Porch(Part p, float cx, float w, float depth, float floor, float front, float roofY, SM deck, SM roof, SM trim)
            {
                float z0 = front - depth, drop = depth * 0.26f;
                p.Box(deck, V3(cx, floor * 0.5f, front - depth * 0.5f), V3(w, floor, depth), HB | HN, AlongX);
                p.Box(deck, V3(cx, floor * 0.25f, z0 - 0.16f), V3(1.2f, floor * 0.5f, 0.32f), HB | HN, AlongX);
                for (int k = -1; k <= 1; k += 2)
                    p.Box(trim, V3(cx + k * (w * 0.5f - 0.08f), (floor + roofY - drop) * 0.5f, z0 + 0.08f), V3(0.11f, roofY - drop - floor, 0.11f), HT | HB);
                p.Box(trim, V3(cx, roofY - drop - 0.06f, z0 + 0.08f), V3(w, 0.12f, 0.08f), HE | HW);
                p.Slab(roof, trim, V3(cx - w * 0.5f - 0.2f, roofY - drop * 1.15f, z0 - 0.22f), V3(cx + w * 0.5f + 0.2f, roofY - drop * 1.15f, z0 - 0.22f),
                    V3(cx + w * 0.5f + 0.2f, roofY, front), V3(cx - w * 0.5f - 0.2f, roofY, front), 0.07f);
            }

            /// <summary>A small timber house: door and windows with painted joinery, a porch, a brick chimney.</summary>
            public static void House(Part p, float L, float D, SM wall, SM roof, System.Random g, bool porch, bool chimney)
            {
                const float plinth = 0.4f, eave = 3.1f, pitch = 36f;
                float door = L * Rnd(g, 0.36f, 0.5f), hz = D * 0.5f, ridge = eave + hz * Mathf.Tan(pitch * Mathf.Deg2Rad);
                SM leaf = wall == SM.SidingGreen ? SM.Boards : SM.SidingGreen;
                var south = new[] { Window(door * 0.5f - 0.5f, 0.9f, 1f, 1.15f), Door(door, leaf), Window((door + 0.9f + L) * 0.5f - 0.5f, 0.9f, 1f, 1.15f) };
                var north = new[] { Window(L * 0.25f - 0.5f, 0.9f, 1f, 1.15f), Window(L * 0.75f - 0.5f, 0.9f, 1f, 1.15f) };
                var east = new[] { Window(D * 0.5f - 0.5f, 0.9f, 1f, 1.15f) };
                Gabled(p, L, D, eave, pitch, plinth, wall, wall, roof, SM.Trim, SM.Concrete, south, north, east, g.Next(2) == 0 ? east : null, 0.45f);
                // A little window in each gable, standing proud of the boards.
                for (int k = -1; k <= 1; k += 2)
                {
                    p.Box(SM.Trim, V3(k * (L * 0.5f + 0.02f), eave + 0.75f, 0f), V3(0.05f, 0.74f, 0.64f), k > 0 ? HW : HE);
                    p.Box(SM.Glass, V3(k * (L * 0.5f + 0.035f), eave + 0.75f, 0f), V3(0.05f, 0.58f, 0.48f), k > 0 ? HW : HE);
                }
                float cx = -L * 0.5f + door + 0.45f;
                if (porch) Porch(p, cx, Mathf.Min(3f, L * 0.42f), 1.5f, plinth, -hz, eave - 0.38f, SM.Boards, roof, SM.Trim);
                else p.Box(SM.Concrete, V3(cx, plinth * 0.5f, -hz - 0.3f), V3(1.3f, plinth, 0.6f), HB | HN);
                if (chimney)
                {
                    float x = L * (g.Next(2) == 0 ? -0.24f : 0.24f), z = D * 0.1f, y0 = eave + 0.3f, y1 = ridge + 0.75f;
                    p.Box(SM.Brick, V3(x, (y0 + y1) * 0.5f, z), V3(0.6f, y1 - y0, 0.6f), HB);
                    p.Box(SM.Concrete, V3(x, y1 + 0.04f, z), V3(0.74f, 0.08f, 0.74f));
                }
            }

            /// <summary>A stove pipe through a roof, with a cap.</summary>
            public static void StovePipe(Part p, Vector3 foot, float h, float r = 0.09f)
            {
                p.Cyl(SM.SteelRust, foot, foot + Up * h, r, r, 7);
                p.Cyl(SM.SteelRust, foot + Up * (h + 0.05f), foot + Up * (h + 0.22f), r * 2.2f, 0.01f, 7, 1);
            }

            /// <summary>
            /// A run of fence from <paramref name="a"/> to <paramref name="b"/>: posts and rails, boards on rails, or iron
            /// sheet on steel posts. No post is quite upright and no two are the same height. Fences stop nobody.
            /// </summary>
            public static void Fence(Part p, Vector3 a, Vector3 b, int kind, System.Random g)
            {
                Vector3 d = b - a;
                float len = d.magnitude;
                if (len < 0.5f) return;
                d /= len;
                int spans = Mathf.Max(1, Mathf.RoundToInt(len / 2.5f));
                float h = kind == FenceSheet ? 2.05f : kind == FenceBoard ? 1.2f : 1.25f, wobble = kind == FenceSheet ? 0.02f : 0.07f;
                SM post = kind == FenceSheet ? SM.Steel : SM.Boards;
                p.In(new Fr(a, d, Up, Vector3.Cross(d, Up)), () =>
                {
                    for (int i = 0; i <= spans; i++)
                    {
                        Vector3 foot = V3(len * i / spans, 0f, 0.07f);
                        p.Beam(post, foot, foot + V3(Rnd(g, -wobble, wobble), h + Rnd(g, -0.05f, 0.09f), Rnd(g, -wobble, wobble)), 0.11f, 0.11f, HS);
                    }
                    if (kind == FenceRail)
                        for (int k = 0; k < 3; k++) p.Beam(SM.Boards, V3(0f, 0.35f + k * 0.38f, 0f), V3(len, 0.38f + k * 0.38f + Rnd(g, -0.03f, 0.03f), 0f), 0.035f, 0.11f, Ends);
                    else if (kind == FenceBoard)
                    {
                        p.Box(SM.Boards, V3(len * 0.5f, 0.62f, -0.015f), V3(len, 1.05f, 0.03f), HB);
                        p.Beam(SM.Boards, V3(0f, 0.95f, 0.03f), V3(len, 0.95f, 0.03f), 0.04f, 0.09f, Ends);
                    }
                    else
                    {
                        p.Box(SM.Tin, V3(len * 0.5f, 1.02f, -0.02f), V3(len, 1.9f, 0.04f), HB);
                        p.Beam(SM.Steel, V3(0f, 1.75f, 0.03f), V3(len, 1.75f, 0.03f), 0.05f, 0.06f, Ends);
                    }
                });
            }

            /// <summary>A fence along a ring round the yard, post to post between two bearings (0 = the back of the yard, clockwise).</summary>
            public static void RingFence(Part p, float radius, float from, float to, int chords, int kind, System.Random g)
            {
                for (int k = 0; k < chords; k++)
                {
                    float a = (from + (to - from) * k / chords) * Mathf.Deg2Rad, b = (from + (to - from) * (k + 1) / chords) * Mathf.Deg2Rad;
                    Fence(p, V3(Mathf.Sin(a) * radius, 0f, Mathf.Cos(a) * radius), V3(Mathf.Sin(b) * radius, 0f, Mathf.Cos(b) * radius), kind, g);
                }
            }

            /// <summary>A pile of logs lying along X: rows one fewer each time, ends not quite level, stakes to hold it.</summary>
            public static void LogPile(Part p, Vector3 c, float len, float r, int across, int rows, System.Random g, bool stakes = true)
            {
                float top = 0f;
                for (int j = 0; j < rows && across - j > 0; j++)
                {
                    int n = across - j;
                    for (int i = 0; i < n; i++)
                    {
                        float z = (i - (n - 1) * 0.5f) * 2f * r, y = r + j * r * 1.72f, off = Rnd(g, -0.22f, 0.22f), l = len * Rnd(g, 0.9f, 1f), rr = r * Rnd(g, 0.84f, 1f);
                        p.Cyl(SM.Bark, c + V3(off - l * 0.5f, y, z), c + V3(off + l * 0.5f, y, z), rr, rr * 0.88f, 7, 3, SM.RawWood);
                        top = y + r;
                    }
                }
                float w = across * 2f * r;
                if (stakes)
                    for (int k = 0; k < 4; k++)
                    {
                        Vector3 foot = c + V3((k % 2 == 0 ? -1f : 1f) * len * 0.3f, 0f, (k < 2 ? -1f : 1f) * (w * 0.5f + 0.09f));
                        p.Beam(SM.Boards, foot, foot + V3(0f, top + Rnd(g, 0.2f, 0.6f), (k < 2 ? -1f : 1f) * Rnd(g, 0f, 0.12f)), 0.13f, 0.13f, HS);
                    }
                p.Solid(c + Up * (top * 0.5f), V3(len, top, w));
            }

            /// <summary>Sawn timber stacked to dry: layers of boards along X on bearers, with sticks between the layers.</summary>
            public static void TimberStack(Part p, Vector3 c, float len, float w, int layers, System.Random g, bool lid = false)
            {
                float y = 0.14f;
                for (int k = -1; k <= 1; k++)
                {
                    p.Box(SM.Boards, c + V3(k * len * 0.36f, 0.07f, 0f), V3(0.14f, 0.14f, w + 0.1f), HB, AlongZ);
                    p.Box(SM.RawWood, c + V3(k * len * 0.36f, 0.14f + layers * 0.07f, 0f), V3(0.07f, layers * 0.14f, w - 0.04f), HT | HB, AlongZ);
                }
                for (int i = 0; i < layers; i++)
                {
                    float l = len * (i == layers - 1 ? Rnd(g, 0.6f, 1f) : Rnd(g, 0.95f, 1f)), off = Rnd(g, -0.07f, 0.07f) - (len - l) * 0.5f;
                    p.Box(SM.RawWood, c + V3(off, y + 0.045f, 0f), V3(l, 0.09f, w), HB, AlongX);
                    y += 0.14f;
                }
                if (lid) p.Slab(SM.Tin, SM.Tin, c + V3(-len * 0.52f, y + 0.02f, -w * 0.6f), c + V3(len * 0.52f, y + 0.02f, -w * 0.6f), c + V3(len * 0.52f, y + 0.16f, w * 0.6f), c + V3(-len * 0.52f, y + 0.16f, w * 0.6f), 0.03f);
                p.Solid(c + Up * (y * 0.5f), V3(len, y, w));
            }

            public static void Drum(Part p, Vector3 at, SM m) => p.Cyl(m, at, at + Up * 0.88f, 0.29f, 0.29f, 8, 2);

            /// <summary>A few drums standing together, one perhaps on its side.</summary>
            public static void Drums(Part p, Vector3 at, int n, System.Random g)
            {
                SM[] paint = { SM.SteelRed, SM.SteelGreen, SM.SteelRust, SM.Steel, SM.SteelYellow };
                for (int i = 0; i < n; i++)
                {
                    Vector3 c = at + V3((i % 3) * 0.64f + Rnd(g, -0.05f, 0.05f), 0f, (i / 3) * 0.66f + Rnd(g, -0.05f, 0.05f));
                    Drum(p, c, paint[g.Next(paint.Length)]);
                }
                if (g.Next(2) == 0) p.Cyl(SM.SteelRust, at + V3(-1.3f, 0.29f, 0.2f), at + V3(-0.5f, 0.29f, 0.5f), 0.29f, 0.29f, 8, 3);
            }

            /// <summary>Crates and a stack of pallets.</summary>
            public static void Crates(Part p, Vector3 at, int n, System.Random g)
            {
                for (int i = 0; i < n; i++)
                {
                    float s = Rnd(g, 0.7f, 1.15f), h = Rnd(g, 0.6f, 1f);
                    Vector3 c = at + V3((i % 2) * 1.3f, 0f, (i / 2) * 1.35f);
                    p.In(c, Rnd(g, -18f, 18f), () =>
                    {
                        p.Box(SM.RawWood, V3(0f, h * 0.5f, 0f), V3(s, h, s), HB);
                        if (g.Next(3) == 0) p.Box(SM.RawWood, V3(0.08f, h + 0.3f, -0.05f), V3(s * 0.7f, 0.6f, s * 0.7f), HB, AlongX);
                    });
                }
                p.In(at + V3(-1.6f, 0f, 0.4f), Rnd(g, -10f, 10f), () =>
                {
                    int pallets = 3 + g.Next(5);
                    for (int k = 0; k < pallets; k++) p.Box(SM.RawWood, V3(Rnd(g, -0.03f, 0.03f), 0.07f + k * 0.15f, Rnd(g, -0.03f, 0.03f)), V3(1.2f, 0.11f, 1f), HB, AlongX);
                });
            }

            /// <summary>A pole: for a lamp over the yard, or to carry wires. Returns where a wire hangs from it.</summary>
            public static Vector3 Pole(Part p, Vector3 at, float h, float bearing, bool lamp, System.Random g)
            {
                Vector3 top = at + V3(Rnd(g, -0.12f, 0.12f), h, Rnd(g, -0.12f, 0.12f));
                float a = bearing * Mathf.Deg2Rad;
                Vector3 look = V3(Mathf.Sin(a), 0f, Mathf.Cos(a)), side = V3(look.z, 0f, -look.x);
                p.Cyl(SM.Boards, at, top, 0.13f, 0.09f, 6, 2);
                p.Beam(SM.Boards, top - Up * 0.35f - side * 0.8f, top - Up * 0.35f + side * 0.8f, 0.09f, 0.11f);
                if (lamp)
                {
                    p.Beam(SM.Steel, top - Up * 1.1f, top - Up * 0.75f + look * 1.2f, 0.05f, 0.05f, HS);
                    p.Beam(SM.Dark, top - Up * 0.74f + look * 1.05f, top - Up * 0.74f + look * 1.6f, 0.26f, 0.1f);
                    p.Beam(SM.Trim, top - Up * 0.80f + look * 1.12f, top - Up * 0.80f + look * 1.53f, 0.18f, 0.03f, HT);
                }
                return top - Up * 0.28f;
            }

            /// <summary>A wire from <paramref name="a"/> to <paramref name="b"/>, hanging a little.</summary>
            public static void Wire(Part lines, Vector3 a, Vector3 b, float sag = 0.5f, float thick = 0.03f)
            {
                Vector3 mid = (a + b) * 0.5f - Up * sag;
                if (sag < 0.01f) { lines.Beam(SM.Wire, a, b, thick, thick, Ends); return; }
                lines.Beam(SM.Wire, a, mid, thick, thick, Ends);
                lines.Beam(SM.Wire, mid, b, thick, thick, Ends);
            }

            /// <summary>A ladder from <paramref name="a"/> up to <paramref name="b"/>; <paramref name="side"/> is the way across its rungs.</summary>
            public static void Ladder(Part p, SM m, Vector3 a, Vector3 b, Vector3 side, float w = 0.45f)
            {
                Vector3 s = side.normalized * (w * 0.5f);
                p.Beam(m, a - s, b - s, 0.05f, 0.07f, HS);
                p.Beam(m, a + s, b + s, 0.05f, 0.07f, HS);
                int rungs = Mathf.Max(2, Mathf.RoundToInt((b - a).magnitude / 0.36f));
                for (int i = 1; i < rungs; i++)
                {
                    Vector3 c = a + (b - a) * (i / (float)rungs);
                    p.Beam(m, c - s, c + s, 0.035f, 0.035f, Ends);
                }
            }

            /// <summary>A tank on its side along Z, on two cradles, with a filler and a breather on top.</summary>
            public static void Tank(Part p, Vector3 c, float len, float r, SM m)
            {
                float y = r + 0.55f;
                p.Cyl(m, c + V3(0f, y, -len * 0.5f), c + V3(0f, y, len * 0.5f), r, r, 14, 3);
                for (int k = -1; k <= 1; k += 2)
                {
                    p.Box(SM.Concrete, c + V3(0f, (0.55f + r * 0.45f) * 0.5f, k * len * 0.3f), V3(r * 1.8f, 0.55f + r * 0.45f, 0.4f), HB);
                    p.Cyl(m, c + V3(0f, y, k * (len * 0.5f)), c + V3(0f, y, k * (len * 0.5f + 0.16f)), r * 0.98f, r * 0.55f, 14, 2);
                }
                p.Cyl(SM.Steel, c + V3(0f, y + r - 0.05f, len * 0.2f), c + V3(0f, y + r + 0.25f, len * 0.2f), 0.2f, 0.2f, 8, 2);
                p.Cyl(SM.Steel, c + V3(0f, y + r - 0.05f, -len * 0.3f), c + V3(0f, y + r + 1.1f, -len * 0.3f), 0.04f, 0.04f, 5, 2);
                p.Solid(c + Up * ((y + r) * 0.5f), V3(r * 2f, y + r, len + 0.3f));
            }

            /// <summary>A funnel of four sloping sheets, square at the top (half-width <paramref name="top"/>) and at the bottom, seen from outside and below.</summary>
            public static void Funnel(Part p, SM m, Vector3 c, float bottom, float top, float y0, float y1)
            {
                for (int k = 0; k < 4; k++)
                    p.In(c, k * 90f, () => p.Quad4(m, V3(-bottom, y0, -bottom), V3(bottom, y0, -bottom), V3(top, y1, -top), V3(-top, y1, -top)));
            }

            /// <summary>
            /// A belt conveyor from <paramref name="a"/> up to <paramref name="b"/>: two stringers, the belt between them,
            /// a drum at the head, and trestles under it at the given places along it (each solid to a truck).
            /// </summary>
            public static void Conveyor(Part p, Vector3 a, Vector3 b, float w, SM steel, float[] trestles)
            {
                Vector3 d = b - a, flat = V3(d.x, 0f, d.z).normalized, side = V3(flat.z, 0f, -flat.x) * (w * 0.5f);
                p.Beam(steel, a - side, b - side, 0.1f, 0.36f);
                p.Beam(steel, a + side, b + side, 0.1f, 0.36f);
                p.Beam(SM.Dark, a + Up * 0.1f, b + Up * 0.1f, w, 0.06f);
                p.Cyl(steel, b - side * 1.1f, b + side * 1.1f, 0.26f, 0.26f, 8, 3);
                foreach (float t in trestles)
                {
                    Vector3 c = a + d * t;
                    Vector3 l = V3(c.x, 0f, c.z) - side * 1.9f, r = V3(c.x, 0f, c.z) + side * 1.9f;
                    p.Beam(steel, l, c - side - Up * 0.18f, 0.14f, 0.14f, HS);
                    p.Beam(steel, r, c + side - Up * 0.18f, 0.14f, 0.14f, HS);
                    p.Beam(steel, l + Up * (c.y * 0.45f) + side * 0.4f, r + Up * (c.y * 0.45f) - side * 0.4f, 0.08f, 0.08f, Ends);
                    p.Solid(V3(c.x, c.y * 0.5f, c.z), V3(w + 0.6f, c.y, w + 0.6f));
                }
            }

            /// <summary>A ridge tent, its door end towards +X: canvas walls and slopes, a pole at each end.</summary>
            public static void Tent(Part p, float L, float W, float wall, float ridge)
            {
                float hx = L * 0.5f, hz = W * 0.5f, o = 0.16f, drop = o * (ridge - wall) / hz;
                p.Quad(SM.Canvas, V3(-hx, 0f, -hz), V3(L, 0f, 0f), V3(0f, wall, 0f));
                p.Quad(SM.Canvas, V3(hx, 0f, hz), V3(-L, 0f, 0f), V3(0f, wall, 0f));
                p.Quad4(SM.Canvas, V3(-hx - o, wall - drop, -hz - o), V3(hx + o, wall - drop, -hz - o), V3(hx + o, ridge, 0f), V3(-hx - o, ridge, 0f));
                p.Quad4(SM.Canvas, V3(hx + o, wall - drop, hz + o), V3(-hx - o, wall - drop, hz + o), V3(-hx - o, ridge, 0f), V3(hx + o, ridge, 0f));
                p.Quad(SM.Canvas, V3(hx, 0f, -hz), V3(0f, 0f, W), V3(0f, wall, 0f));
                p.Tri(SM.Canvas, V3(hx, wall, -hz), V3(hx, wall, hz), V3(hx, ridge, 0f));
                p.Quad(SM.Canvas, V3(-hx, 0f, hz), V3(0f, 0f, -W), V3(0f, wall, 0f));
                p.Tri(SM.Canvas, V3(-hx, wall, hz), V3(-hx, wall, -hz), V3(-hx, ridge, 0f));
                // The flaps tied back: a dark way in.
                p.Tri(SM.Dark, V3(hx + 0.02f, 0f, -0.55f), V3(hx + 0.02f, 0f, 0.55f), V3(hx + 0.02f, Mathf.Min(ridge - 0.25f, 1.95f), 0f));
                for (int k = -1; k <= 1; k += 2) p.Beam(SM.Boards, V3(k * (hx + 0.03f), 0f, 0f), V3(k * (hx + 0.03f), ridge + 0.28f, 0f), 0.07f, 0.07f, HS);
                p.Solid(V3(0f, wall * 0.5f, 0f), V3(L, wall, W));
                p.Solid(V3(0f, (wall + ridge) * 0.5f, 0f), V3(L, ridge - wall, W * 0.5f));
            }

            /// <summary>A clinker rowing boat, stem towards +X, keel on y = 0: planked outside, and inside too if it lies the right way up.</summary>
            public static void Boat(Part p, float L, float beam, float depth, bool inside, SM hull)
            {
                float[] sx = { -0.5f, -0.2f, 0.15f, 0.38f, 0.5f }, sb = { 0.36f, 0.5f, 0.44f, 0.22f, 0f }, sk = { 0.14f, 0f, 0.02f, 0.2f, 0.8f };
                bool turn = !Across(hull);
                Vector3 K(int i) => V3(sx[i] * L, sk[i] * depth, 0f);
                Vector3 G(int i, float side) => V3(sx[i] * L, depth * (1f + 0.5f * sx[i] * sx[i]), side * sb[i] * beam);
                for (int i = 0; i < 4; i++)
                {
                    p.Quad4(hull, K(i), K(i + 1), G(i + 1, -1f), G(i, -1f), turn);
                    p.Quad4(hull, K(i + 1), K(i), G(i, 1f), G(i + 1, 1f), turn);
                    if (!inside) continue;
                    p.Quad4(SM.RawWood, K(i + 1), K(i), G(i, -1f), G(i + 1, -1f));
                    p.Quad4(SM.RawWood, K(i), K(i + 1), G(i + 1, 1f), G(i, 1f));
                }
                p.Tri(hull, G(0, -1f), G(0, 1f), K(0));
                if (!inside) return;
                p.Tri(SM.RawWood, G(0, 1f), G(0, -1f), K(0));
                p.Box(SM.RawWood, V3(-0.18f * L, depth * 0.72f, 0f), V3(0.24f, 0.04f, beam * 0.9f));
                p.Box(SM.RawWood, V3(0.16f * L, depth * 0.72f, 0f), V3(0.24f, 0.04f, beam * 0.78f));
            }

            /// <summary>A shipping container.</summary>
            public static void Container(Part p, SM m)
            {
                p.Box(m, V3(0f, 1.4f, 0f), V3(6.06f, 2.6f, 2.44f));
                for (int k = 0; k < 4; k++) p.Box(SM.Steel, V3((k % 2 == 0 ? -1f : 1f) * 3.0f, 1.4f, (k < 2 ? -1f : 1f) * 1.19f), V3(0.14f, 2.72f, 0.14f), HB);
                for (int k = 0; k < 4; k++) p.Beam(SM.Steel, V3(3.06f, 0.25f, -0.9f + k * 0.6f), V3(3.06f, 2.55f, -0.9f + k * 0.6f), 0.04f, 0.04f, Ends);
                p.Solid(V3(0f, 1.35f, 0f), V3(6.06f, 2.7f, 2.44f));
            }

            // ------------------------------------------------------------------ the fuel pump

            /// <summary>
            /// The pump: an island with two pumps under a canopy, to the right of the way in, and the tank behind it in a
            /// bund. Every site keeps that corner (x 16 to 30, z −14 to −3) free for it.
            /// </summary>
            private static void PumpIsland(Site l)
            {
                Part p = l.Add("Pump", 20f, -9f, 0f);
                p.Box(SM.Concrete, V3(0f, 0.1f, 0f), V3(1.3f, 0.2f, 6.4f), HB);
                for (int k = -1; k <= 1; k += 2)
                {
                    p.Box(SM.SteelRed, V3(0f, 0.95f, k * 1.1f), V3(0.55f, 1.5f, 0.85f), HB);
                    p.Box(SM.Glass, V3(0f, 1.36f, k * 1.1f), V3(0.57f, 0.38f, 0.55f), HT | HB | HS | HN);
                    p.Box(SM.Trim, V3(0f, 1.77f, k * 1.1f), V3(0.6f, 0.14f, 0.9f), HB);
                    p.Beam(SM.Dark, V3(0.3f, 1.5f, k * 1.1f + 0.3f), V3(0.33f, 0.45f, k * 1.1f + 0.36f), 0.04f, 0.04f);
                    p.Solid(V3(0f, 0.95f, k * 1.1f), V3(0.55f, 1.9f, 0.85f));
                    p.Box(SM.SteelWhite, V3(0f, 2.55f, k * 2.6f), V3(0.22f, 4.7f, 0.22f), HT | HB);
                    p.Solid(V3(0f, 2.4f, k * 2.6f), V3(0.3f, 4.8f, 0.3f));
                    p.Cyl(SM.SteelYellow, V3(0f, 0.2f, k * 3.05f), V3(0f, 1.1f, k * 3.05f), 0.08f, 0.08f, 6, 2);
                }
                // The canopy: flat, deep-edged, high enough for the tallest load.
                p.Slab(SM.Tin, SM.SteelWhite, V3(-3f, 5.4f, -4f), V3(3f, 5.4f, -4f), V3(3f, 5.4f, 4f), V3(-3f, 5.4f, 4f), 0.5f);
                p.Box(SM.SteelRed, V3(0f, 5.0f, 0f), V3(6.04f, 0.16f, 8.04f), HT | HB);
                // The tank, lying along the island, behind a low wall that would hold what it spilt.
                SM paint = l.Rng.Next(2) == 0 ? SM.SteelWhite : SM.SteelGreen;
                Tank(p, V3(7f, 0f, 0f), 5f, 1.1f, paint);
                p.Box(SM.Concrete, V3(7f, 0.25f, -3.3f), V3(3.5f, 0.5f, 0.16f), HB);
                p.Box(SM.Concrete, V3(7f, 0.25f, 3.3f), V3(3.5f, 0.5f, 0.16f), HB);
                p.Box(SM.Concrete, V3(5.33f, 0.25f, 0f), V3(0.16f, 0.5f, 6.44f), HB | HS | HN);
                p.Box(SM.Concrete, V3(8.67f, 0.25f, 0f), V3(0.16f, 0.5f, 6.44f), HB | HS | HN);
                p.Solid(V3(7f, 0.25f, 0f), V3(3.5f, 0.5f, 6.76f));
                p.Cyl(SM.Steel, V3(5.9f, 0.9f, 0.6f), V3(0.2f, 0.12f, 0.6f), 0.04f, 0.04f, 5);
            }

            // ------------------------------------------------------------------ the sites

            /// <summary>The depot: a brick workshop with two truck doors and a lean-to store, an office hut, containers, a compound fence and a gate.</summary>
            private static void Depot(Site l)
            {
                System.Random g = l.Rng;
                Part w = l.Add("Workshop", -3.5f, 24.2f, 0f);
                bool first = g.Next(2) == 0;
                Gabled(w, 15f, 8.5f, 5.2f, 25f, 0.3f, SM.Brick, SM.Tin, SM.Tin, SM.SteelGreen, SM.Concrete,
                    new[]
                    {
                        Gate(1f, 4f, 4.2f, SM.SteelGreen, SM.Concrete, first ? 0.6f : 0f), Gate(6f, 4f, 4.2f, SM.SteelGreen, SM.Concrete, first ? 0f : 0.75f),
                        Door(11.4f, SM.SteelGreen, SM.Concrete, 0), Window(12.9f, 1.1f, 1.2f, 1.1f, SM.Trim, FBars),
                    },
                    new[] { Window(2f, 2.5f, 1.8f, 1.1f, SM.Trim, FBars), Window(6.6f, 2.5f, 1.8f, 1.1f, SM.Trim, FBars), Window(11.2f, 2.5f, 1.8f, 1.1f, SM.Trim, FBars) },
                    null,
                    new[] { Window(1.6f, 2.5f, 1.8f, 1.1f, SM.Trim, FBars), Window(5.1f, 2.5f, 1.8f, 1.1f, SM.Trim, FBars) }, 0.4f, false);
                for (int k = -1; k <= 1; k += 2)
                {
                    w.Box(SM.Tin, V3(k * 3.6f, 7.5f, 0f), V3(1.2f, 0.5f, 0.9f), HB);
                    w.Box(SM.Tin, V3(k * 3.6f, 7.8f, 0f), V3(1.5f, 0.08f, 1.3f));
                }
                // The store leaning on its east end.
                w.Wall(SM.Brick, V3(7.5f, 0f, -3.75f), V3(1f, 0f, 0f), 3.8f, 3f, new[] { Door(1.4f, SM.SteelGreen, SM.Concrete, 0) });
                w.Wall(SM.Brick, V3(11.3f, 0f, -3.75f), V3(0f, 0f, 1f), 6f, 3f, new[] { Window(2.4f, 1.2f, 1.2f, 1f, SM.Trim, FBars) });
                w.Wall(SM.Brick, V3(11.3f, 0f, 2.25f), V3(-1f, 0f, 0f), 3.8f, 3f, null);
                w.Tri(SM.Brick, V3(7.5f, 3f, -3.75f), V3(11.3f, 3f, -3.75f), V3(7.5f, 3.9f, -3.75f));
                w.Tri(SM.Brick, V3(11.3f, 3f, 2.25f), V3(7.5f, 3f, 2.25f), V3(7.5f, 3.9f, 2.25f));
                w.Slab(SM.Tin, SM.SteelGreen, V3(11.7f, 2.96f, -4.05f), V3(11.7f, 2.96f, 2.55f), V3(7.5f, 3.96f, 2.55f), V3(7.5f, 3.96f, -4.05f), 0.08f);
                StovePipe(w, V3(10.3f, 3.2f, 1.2f), 2.2f, 0.12f);
                w.Solid(V3(9.4f, 1.7f, -0.75f), V3(3.8f, 3.4f, 6f));

                float hx = 13.5f, hz = 20.5f;
                Part o = l.Add("Office", hx, hz, Facing(hx, hz) + Rnd(g, -8f, 8f));
                Gabled(o, 7f, 3.2f, 2.95f, 26f, 0.35f, SM.SidingGreen, SM.SidingGreen, SM.Tin, SM.Trim, SM.Boards,
                    new[] { Door(1.2f, SM.Boards), Window(2.9f, 0.9f, 1.1f, 1.05f), Window(4.9f, 0.9f, 1.1f, 1.05f) }, new[] { Window(3f, 0.9f, 1.1f, 1.05f) }, null, new[] { Window(1.05f, 0.9f, 1.1f, 1.05f) });
                o.Box(SM.RawWood, V3(-3.5f + 1.65f, 0.17f, -1.95f), V3(1.3f, 0.34f, 0.7f), HB | HN, AlongX);
                StovePipe(o, V3(2.4f, 3.4f, 0.5f), 1.3f);

                SM[] paint = { SM.TinRed, SM.TinGreen, SM.TinRust };
                Container(l.Add("Container", -25f, 2.5f, 82f + Rnd(g, -6f, 6f)), paint[g.Next(3)]);
                Container(l.Add("Container", -23.5f, -7.5f, 96f + Rnd(g, -6f, 6f)), paint[g.Next(3)]);

                // The compound: iron sheet along the back, and a gate standing open.
                Part y = l.Yard;
                RingFence(y, 32.2f, -54f, 54f, 3, FenceSheet, g);
                for (int k = -1; k <= 1; k += 2)
                {
                    Vector3 post = V3(k * 7.2f, 0f, -31.2f), end = post + V3(k * 1.5f, 0f, 4.8f);
                    y.Box(SM.Steel, post + Up * 1.3f, V3(0.22f, 2.6f, 0.22f), HB);
                    y.Beam(SM.SteelYellow, post + Up * 0.35f, end + Up * 0.35f, 0.06f, 0.08f);
                    y.Beam(SM.SteelYellow, post + Up * 1.9f, end + Up * 1.9f, 0.06f, 0.08f);
                    y.Beam(SM.SteelYellow, post + Up * 0.35f, end + Up * 1.9f, 0.05f, 0.06f, Ends);
                    y.Beam(SM.SteelYellow, end + Up * 0.3f, end + Up * 1.95f, 0.06f, 0.06f);
                    Fence(y, post + V3(k * 0.2f, 0f, 0f), V3(k * 16f, 0f, -27.7f), FenceSheet, g);
                }
                Pole(y, V3(9.3f, 0f, 18.6f), 7f, Facing(9.3f, 18.6f) + 180f, true, g);
                Pole(y, V3(-13.6f, 0f, 19.2f), 7f, Facing(-13.6f, 19.2f) + 180f, true, g);
                Pole(y, V3(-8.6f, 0f, -27f), 7f, 20f, true, g);
                Drums(y, V3(-17.6f, 0f, 15.4f), 6, g);
                Crates(y, V3(-20.4f, 0f, 10f), 4, g);
                for (int k = 0; k < 3; k++) y.Cyl(SM.Dark, V3(-16.4f - k * 1.25f, 0f, 12.6f + (k % 2) * 0.5f), V3(-16.4f - k * 1.25f, 0.5f + Rnd(g, 0f, 1f), 12.6f + (k % 2) * 0.5f), 0.55f, 0.55f, 10, 2);
                // A gantry for lifting engines out.
                for (int k = -1; k <= 1; k += 2)
                {
                    y.Beam(SM.SteelYellow, V3(11f + k * 2f, 0f, 15.2f), V3(11f + k * 2f, 4.2f, 16.1f), 0.14f, 0.14f, HS);
                    y.Beam(SM.SteelYellow, V3(11f + k * 2f, 0f, 17f), V3(11f + k * 2f, 4.2f, 16.1f), 0.14f, 0.14f, HS);
                }
                y.Beam(SM.SteelYellow, V3(8.7f, 4.25f, 16.1f), V3(13.3f, 4.25f, 16.1f), 0.16f, 0.3f);
                y.Beam(SM.Wire, V3(11.4f, 4.1f, 16.1f), V3(11.4f, 2.3f, 16.1f), 0.04f, 0.04f, Ends);
                y.Box(SM.Steel, V3(11.4f, 2.2f, 16.1f), V3(0.2f, 0.3f, 0.2f));
            }

            /// <summary>The sawmill: an open saw shed with the saw in it, a boiler house and its stack, a deck of logs, piles of logs, stacked boards, sawdust.</summary>
            private static void Sawmill(Site l)
            {
                System.Random g = l.Rng;
                Part s = l.Add("SawShed", 0f, 24f, 0f);
                const float L = 18f, D = 8f, eave = 4.2f, pitch = 27f;
                float ridge = eave + D * 0.5f * Mathf.Tan(pitch * Mathf.Deg2Rad);
                for (int i = 0; i < 5; i++)
                    for (int k = -1; k <= 1; k += 2)
                    {
                        float x = -8.85f + i * 4.425f, z = k * 3.85f;
                        s.Box(SM.Boards, V3(x, eave * 0.5f, z), V3(0.24f, eave, 0.24f), HT | HB);
                        s.Solid(V3(x, eave * 0.5f, z), V3(0.3f, eave, 0.3f));
                        if (k < 0) s.Beam(SM.Boards, V3(x, eave - 0.14f, -3.85f), V3(x, eave - 0.14f, 3.85f), 0.16f, 0.26f, Ends);
                        if (i < 4) s.Beam(SM.Boards, V3(x, eave - 1f, z), V3(x + 1f, eave - 0.1f, z), 0.1f, 0.12f, Ends);
                        if (i > 0) s.Beam(SM.Boards, V3(x, eave - 1f, z), V3(x - 1f, eave - 0.1f, z), 0.1f, 0.12f, Ends);
                    }
                for (int k = -1; k <= 1; k += 2) s.Beam(SM.Boards, V3(-9f, eave - 0.02f, k * 3.85f), V3(9f, eave - 0.02f, k * 3.85f), 0.2f, 0.24f);
                // The east end is an open truss; the west end and the back are boarded against the weather.
                s.Beam(SM.Boards, V3(8.9f, eave, -3.9f), V3(8.9f, ridge - 0.05f, 0f), 0.14f, 0.2f, Ends);
                s.Beam(SM.Boards, V3(8.9f, eave, 3.9f), V3(8.9f, ridge - 0.05f, 0f), 0.14f, 0.2f, Ends);
                s.Beam(SM.Boards, V3(8.9f, eave, 0f), V3(8.9f, ridge - 0.1f, 0f), 0.14f, 0.14f, Ends);
                s.Box(SM.Boards, V3(0f, eave * 0.5f, 3.97f), V3(L, eave, 0.06f), HB | HT);
                s.Box(SM.Boards, V3(-8.97f, eave * 0.5f, 0f), V3(0.06f, eave, D), HB | HT);
                s.Tri(SM.Boards, V3(-9f, eave, 4f), V3(-9f, eave, -4f), V3(-9f, ridge, 0f));
                s.Tri(SM.Boards, V3(-8.94f, eave, -4f), V3(-8.94f, eave, 4f), V3(-8.94f, ridge, 0f));
                s.Solid(V3(0f, eave * 0.5f, 3.95f), V3(L, eave, 0.3f));
                s.Solid(V3(-8.95f, eave * 0.5f, 0f), V3(0.3f, eave, D));
                GableRoof(s, L, D, eave, pitch, SM.Tin, SM.Boards, 0.5f);
                // The saw line: rails, the carriage with a log dogged to it, the saw, and boards coming off it.
                s.Box(SM.Concrete, V3(0f, 0.09f, -0.6f), V3(15.5f, 0.18f, 2.8f), HB);
                for (int k = -1; k <= 1; k += 2) s.Beam(SM.Steel, V3(-7.4f, 0.24f, -0.6f + k * 0.5f), V3(3.2f, 0.24f, -0.6f + k * 0.5f), 0.07f, 0.1f);
                s.Box(SM.SteelGreen, V3(-2.6f, 0.52f, -0.6f), V3(4.4f, 0.3f, 1.3f));
                s.Cyl(SM.Bark, V3(-4.7f, 1f, -0.55f), V3(-0.4f, 1f, -0.55f), 0.32f, 0.28f, 8, 3, SM.RawWood);
                s.Box(SM.SteelGreen, V3(1.7f, 0.7f, 0.45f), V3(1.7f, 1.05f, 1f), HB);
                s.Cyl(SM.Steel, V3(1.7f, 1.3f, -0.08f), V3(1.7f, 1.3f, -0.04f), 0.75f, 0.75f, 16, 3);
                s.Box(SM.Steel, V3(5.4f, 0.62f, -0.6f), V3(4.6f, 0.1f, 1f));
                for (int k = 0; k < 4; k++) s.Box(SM.Steel, V3(3.4f + (k % 2) * 4f, 0.38f, -1f + (k / 2) * 0.8f), V3(0.08f, 0.4f, 0.08f), HT | HB);
                s.Box(SM.RawWood, V3(5.3f, 0.74f, -0.6f), V3(4.2f, 0.14f, 0.55f), HB, AlongX);
                s.Solid(V3(-0.4f, 0.9f, -0.5f), V3(14f, 1.8f, 2.2f));
                s.Heap(SM.Sawdust, V3(2.6f, 0f, 2.2f), 1.4f, 0.9f, 8, g, false);
                // The boiler house at the west end, and the stack behind it.
                s.In(V3(-12.7f, 0f, 1.2f), 0f, () => Gabled(s, 4.4f, 3.6f, 3f, 28f, 0.25f, SM.Brick, SM.Brick, SM.TinRust, SM.Boards, SM.Concrete,
                    new[] { Door(1.7f, SM.Boards, SM.Boards, 0) }, null, null, new[] { Window(1.2f, 1f, 1.1f, 1f, SM.Trim, FBars) }, 0.3f, false));
                s.Box(SM.Brick, V3(-12.7f, 0.9f, 3.75f), V3(1.1f, 1.8f, 1.1f), HB);
                s.Cyl(SM.SteelRust, V3(-12.7f, 1.8f, 3.75f), V3(-12.7f, 12f, 3.75f), 0.34f, 0.27f, 10);
                s.Solid(V3(-12.7f, 2f, 3.75f), V3(1.1f, 4f, 1.1f));
                Vector3 collar = V3(-12.7f, 9f, 27.75f);
                Wire(l.Lines, collar, V3(-17.5f, 0f, 26.5f), 0f, 0.04f);
                Wire(l.Lines, collar, V3(-9.4f, 0f, 30.6f), 0f, 0.04f);
                Wire(l.Lines, collar, V3(-11f, 0f, 21.6f), 0f, 0.04f);

                // Logs waiting on the skids at the east end.
                Part d = l.Add("LogDeck", 13.5f, 22f, 0f);
                for (int k = -1; k <= 1; k++)
                {
                    d.Beam(SM.Boards, V3(k * 1.8f, 0.95f, -2.7f), V3(k * 1.8f, 0.8f, 3f), 0.2f, 0.26f);
                    for (int e = -1; e <= 1; e += 2) d.Box(SM.Boards, V3(k * 1.8f, 0.4f, e * 2.3f), V3(0.24f, 0.8f, 0.24f), HB | HT);
                }
                for (int i = 0; i < 8; i++)
                {
                    float z = -2.4f + i * 0.64f, r = Rnd(g, 0.24f, 0.31f), off = Rnd(g, -0.2f, 0.2f), lie = 1.08f - (z + 2.7f) * 0.026f + r;
                    d.Cyl(SM.Bark, V3(-2.3f + off, lie, z), V3(2.3f + off, lie, z), r, r * 0.88f, 7, 3, SM.RawWood);
                }
                d.Cyl(SM.Bark, V3(-2.2f, 1.86f, -1.1f), V3(2.4f, 1.86f, -1.1f), 0.27f, 0.24f, 7, 3, SM.RawWood);
                d.Solid(V3(0f, 0.95f, 0.15f), V3(4.9f, 1.9f, 5.9f));

                Part p1 = l.Add("LogPile", 24f, 8f, 90f + Rnd(g, -5f, 5f));
                LogPile(p1, V3(0f, 0f, 0f), 5f, 0.3f, 6, 3, g);
                Part p2 = l.Add("LogPile", 24.4f, 14.4f, 84f + Rnd(g, -5f, 5f));
                LogPile(p2, V3(0f, 0f, 0f), 5f, 0.29f, 5, 4, g);

                // The timber yard: boards stacked on sticks, two rows of them, one under a sheet of iron.
                Part t = l.Add("Timber", -22f, 2f, 0f);
                float[] tx = { 3f, 3f, 3f, -0.6f, -0.6f, -4.2f }, tz = { 6f, 0.6f, -4.8f, 6f, 0.6f, 3.3f };
                int covered = g.Next(6);
                for (int i = 0; i < 6; i++)
                {
                    int layers = 4 + g.Next(7);
                    bool lid = i == covered;
                    t.In(V3(tx[i], 0f, tz[i]), 90f, () => TimberStack(t, V3(0f, 0f, 0f), 4.2f, 1.25f, layers, g, lid));
                }

                float ox = 15f, oz = -22f;
                Part o = l.Add("Office", ox, oz, Facing(ox, oz) + Rnd(g, -10f, 10f));
                Gabled(o, 4.6f, 3.2f, 2.8f, 30f, 0.3f, SM.Boards, SM.Boards, SM.TinRust, SM.Boards, SM.Concrete,
                    new[] { Door(0.7f, SM.SidingGreen), Window(2.6f, 0.9f, 1.1f, 1f) }, null, new[] { Window(1.1f, 0.9f, 1f, 1f) }, null, 0.35f);
                StovePipe(o, V3(1.3f, 3.2f, 0.4f), 1.2f);

                Part y = l.Yard;
                y.Heap(SM.Sawdust, V3(-17f, 0f, 18.4f), 3f, 2f, 10, g);
                Pole(y, V3(-10f, 0f, 18.6f), 7f, Facing(-10f, 18.6f) + 180f, true, g);
                Pole(y, V3(10.6f, 0f, 17.6f), 7f, Facing(10.6f, 17.6f) + 180f, true, g);
                Crates(y, V3(-27.5f, 0f, -6.5f), 3, g);
                Drums(y, V3(18.6f, 0f, 16.6f), 4, g);
                Fence(y, V3(-12.5f, 0f, -27.8f), V3(-22.5f, 0f, -20.2f), FenceRail, g);
                Fence(y, V3(-22.5f, 0f, -20.2f), V3(-28.6f, 0f, -10.6f), FenceRail, g);
            }

            /// <summary>The quarry: a feed hopper, a conveyor up to a screen house on legs, another out over a stockpile, more heaps of stone, block walls, a cabin on stilts.</summary>
            private static void Quarry(Site l)
            {
                System.Random g = l.Rng;
                Part p = l.Add("Plant", 0f, 0f, 0f);
                // The feed hopper, where the loaders tip.
                Vector3 h = V3(-15.5f, 0f, 22f);
                Funnel(p, SM.SteelYellow, h, 0.6f, 2.3f, 2.2f, 5f);
                p.Box(SM.SteelYellow, h + Up * 5.45f, V3(4.6f, 0.9f, 4.6f), HT | HB);
                p.Quad(SM.Dark, h + V3(-2.3f, 5.8f, -2.3f), V3(4.6f, 0f, 0f), V3(0f, 0f, 4.6f));
                for (int k = 0; k < 4; k++)
                {
                    Vector3 c = h + V3((k % 2 == 0 ? -1f : 1f) * 2.2f, 0f, (k < 2 ? -1f : 1f) * 2.2f);
                    p.Box(SM.Steel, c + Up * 2.5f, V3(0.24f, 5f, 0.24f), HB | HT);
                    Vector3 n = h + V3((k == 0 || k == 3 ? -1f : 1f) * 2.2f, 0f, (k < 2 ? 1f : -1f) * 2.2f);        // the next leg round
                    if (k != 1) p.Beam(SM.Steel, c + Up * 0.3f, n + Up * 3.2f, 0.09f, 0.09f, Ends);
                }
                p.Solid(h + Up * 3f, V3(4.7f, 6f, 4.7f));
                // The screen house: iron on a steel frame, the stone dropping out under it.
                Vector3 sc = V3(0.4f, 0f, 23.6f);
                for (int k = 0; k < 4; k++)
                {
                    Vector3 c = sc + V3((k % 2 == 0 ? -1f : 1f) * 2.4f, 0f, (k < 2 ? -1f : 1f) * 2.1f);
                    p.Box(SM.Steel, c + Up * 1.65f, V3(0.28f, 3.3f, 0.28f), HB | HT);
                }
                for (int k = -1; k <= 1; k += 2)
                {
                    p.Beam(SM.Steel, sc + V3(-2.4f, 0.3f, k * 2.1f), sc + V3(2.4f, 3.1f, k * 2.1f), 0.09f, 0.09f, Ends);
                    p.Beam(SM.Steel, sc + V3(2.4f, 0.3f, k * 2.1f), sc + V3(-2.4f, 3.1f, k * 2.1f), 0.09f, 0.09f, Ends);
                }
                p.Box(SM.Tin, sc + Up * 5.9f, V3(5.2f, 5.2f, 4.6f));
                p.In(sc, 0f, () =>
                {
                    float ridge = 8.5f + 2.3f * Mathf.Tan(25f * Mathf.Deg2Rad);
                    p.Tri(SM.Tin, V3(2.6f, 8.5f, -2.3f), V3(2.6f, 8.5f, 2.3f), V3(2.6f, ridge, 0f));
                    p.Tri(SM.Tin, V3(-2.6f, 8.5f, 2.3f), V3(-2.6f, 8.5f, -2.3f), V3(-2.6f, ridge, 0f));
                    GableRoof(p, 5.2f, 4.6f, 8.5f, 25f, SM.TinRust, SM.Steel, 0.35f);
                    p.Box(SM.Glass, V3(-1.2f, 6.6f, -2.31f), V3(1.1f, 0.8f, 0.04f), HN);
                    p.Box(SM.Glass, V3(1.2f, 6.6f, -2.31f), V3(1.1f, 0.8f, 0.04f), HN);
                    Funnel(p, SM.Steel, V3(0f, 0f, 0f), 0.4f, 1.6f, 2.1f, 3.3f);
                });
                p.Heap(SM.Spoil, sc + V3(0f, 0f, 0f), 2.1f, 1.7f, 8, g, false);
                p.Solid(sc + Up * 4.3f, V3(5.3f, 8.6f, 4.7f));
                Conveyor(p, V3(-14.3f, 1.5f, 22.1f), V3(-2.2f, 6.3f, 23.4f), 1f, SM.SteelYellow, new[] { 0.45f });
                Conveyor(p, V3(3f, 3.7f, 23.2f), V3(14f, 8.4f, 20.8f), 1f, SM.SteelYellow, new[] { 0.42f });

                Part y = l.Yard;
                y.Heap(SM.Spoil, V3(16.5f, 0f, 20f), 5.4f, 4.3f, 12, g);
                y.Heap(SM.Spoil, V3(-22f, 0f, 6f), 4.9f, 3.6f, 12, g);
                y.Heap(SM.Sawdust, V3(-21f, 0f, -8.2f), 3.8f, 2.7f, 11, g);
                // Bays of concrete blocks behind the heaps.
                for (int k = 0; k < 6; k++)
                {
                    y.Box(SM.Concrete, V3(-28f, 0.4f, 0.4f + k * 1.85f), V3(0.8f, 0.8f, 1.8f), HB);
                    if (k % 5 != 0 || g.Next(2) == 0) y.Box(SM.Concrete, V3(-28f, 1.2f, 0.4f + k * 1.85f + 0.3f), V3(0.8f, 0.8f, 1.8f), HB);
                }
                y.Solid(V3(-28f, 0.8f, 5.2f), V3(0.8f, 1.6f, 11.6f));
                for (int k = 0; k < 4; k++) y.Box(SM.Concrete, V3(-26.6f + k * 1.85f, 0.4f, -0.9f), V3(1.8f, 0.8f, 0.8f), HB);
                y.Solid(V3(-23.8f, 0.4f, -0.9f), V3(7.4f, 0.8f, 0.8f));
                // Stone too big for the crusher, left where it was dropped.
                for (int k = 0; k < 4; k++) y.Heap(SM.Spoil, V3(22.5f + (k % 2) * 2.6f + Rnd(g, -0.4f, 0.4f), 0f, 12.4f + (k / 2) * 2.4f), Rnd(g, 0.8f, 1.4f), Rnd(g, 0.7f, 1.2f), 6, g, false);
                Drums(y, V3(8f, 0f, 17.3f), 3, g);
                Pole(y, V3(-8.4f, 0f, 18.2f), 8f, Facing(-8.4f, 18.2f) + 180f, true, g);

                // The weighman's cabin, up where he can see into the trucks.
                float cx = 22f, cz = 4.2f;
                Part c2 = l.Add("Cabin", cx, cz, Facing(cx, cz));
                for (int k = 0; k < 4; k++) c2.Box(SM.Steel, V3((k % 2 == 0 ? -1f : 1f) * 1.45f, 1.2f, (k < 2 ? -1f : 1f) * 1.15f), V3(0.16f, 2.4f, 0.16f), HB | HT);
                c2.Beam(SM.Steel, V3(-1.45f, 0.2f, -1.15f), V3(1.45f, 2.2f, -1.15f), 0.07f, 0.07f, Ends);
                c2.Beam(SM.Steel, V3(1.45f, 0.2f, 1.15f), V3(-1.45f, 2.2f, 1.15f), 0.07f, 0.07f, Ends);
                c2.In(V3(0f, 2.4f, 0f), 0f, () => Gabled(c2, 3.2f, 2.6f, 2.5f, 25f, 0.14f, SM.SidingGreen, SM.SidingGreen, SM.Tin, SM.Trim, SM.Steel,
                    new[] { Window(0.5f, 0.85f, 2.2f, 0.95f) }, null, new[] { Door(0.85f, SM.Boards) }, new[] { Window(0.7f, 0.85f, 1.2f, 0.95f) }, 0.3f));
                c2.Box(SM.Steel, V3(2.2f, 2.46f, 0f), V3(1.2f, 0.08f, 1.3f));
                Ladder(c2, SM.Steel, V3(2.6f, 0f, -2.6f), V3(2.6f, 2.5f, -0.6f), V3(1f, 0f, 0f), 0.8f);
                c2.Solid(V3(0f, 1.2f, 0f), V3(3.2f, 2.4f, 2.6f));
            }

            /// <summary>The village: four timber houses, each its own colour, with porches and chimneys, board fences between them, a well, wood stacked for the winter, poles and wires.</summary>
            private static void Village(Site l)
            {
                System.Random g = l.Rng;
                float[] hx = { -14f, 5f, -25f, 23.5f }, hz = { 21f, 25.5f, -1f, 9f };
                SM[] walls = { SM.SidingRed, SM.SidingOchre, SM.SidingGreen, SM.Boards }, roofs = { SM.Tin, SM.TinRust, SM.TinRed, SM.TinGreen };
                int shift = g.Next(4), turn = g.Next(4);
                for (int i = 0; i < 4; i++)
                {
                    Part h = l.Add("House", hx[i], hz[i], Facing(hx[i], hz[i]) + Rnd(g, -9f, 9f));
                    House(h, Rnd(g, 6.2f, 7.6f), Rnd(g, 4.8f, 5.6f), walls[(i + shift) % 4], roofs[(i + turn) % 4], g, i != 3 || g.Next(2) == 0, true);
                    // Firewood against the back wall, and a privy behind.
                    h.Box(SM.Bark, V3(-1.6f, 0.55f, 3.1f), V3(2.4f, 1.1f, 0.45f), HB, AlongZ);
                }
                Part y = l.Yard;
                RingFence(y, 30.6f, -75f, -51f, 1, FenceBoard, g);
                RingFence(y, 30.6f, -20f, -4f, 1, FenceBoard, g);
                RingFence(y, 30.6f, 30f, 52f, 1, FenceBoard, g);
                RingFence(y, 30.6f, -155f, -110f, 2, FenceRail, g);
                RingFence(y, 30.6f, 132f, 155f, 1, FenceRail, g);
                // The well: a ring of masonry, a little roof over the windlass.
                Vector3 w = V3(-19.6f, 0f, 9.6f);
                y.Cyl(SM.Brick, w, w + Up * 0.85f, 0.95f, 0.95f, 12, 2, SM.Dark);
                for (int k = -1; k <= 1; k += 2) y.Box(SM.Boards, w + V3(k * 1.05f, 1.1f, 0f), V3(0.12f, 2.2f, 0.12f), HB);
                y.Cyl(SM.Boards, w + V3(-1.05f, 1.5f, 0f), w + V3(1.05f, 1.5f, 0f), 0.09f, 0.09f, 6);
                y.In(w, 0f, () => GableRoof(y, 2.3f, 1.5f, 2.15f, 35f, SM.Boards, SM.Boards, 0.15f, 0.05f));
                y.Solid(w + Up * 0.5f, V3(1.9f, 1f, 1.9f));
                // The privy.
                y.In(V3(-28.2f, 0f, 9.6f), 80f, () =>
                {
                    y.Box(SM.Boards, V3(0f, 1.05f, 0f), V3(1.2f, 2.1f, 1.2f), HB);
                    y.Box(SM.SidingGreen, V3(0f, 0.95f, -0.62f), V3(0.7f, 1.8f, 0.04f), HN | HB);
                    y.Slab(SM.TinRust, SM.Boards, V3(-0.8f, 2.05f, -0.85f), V3(0.8f, 2.05f, -0.85f), V3(0.8f, 2.4f, 0.8f), V3(-0.8f, 2.4f, 0.8f), 0.05f);
                });
                Vector3 a = Pole(y, V3(-22.6f, 0f, 13.6f), 7.2f, 40f, false, g), b = Pole(y, V3(-4.6f, 0f, 30.9f), 7.2f, 70f, false, g), c = Pole(y, V3(17.6f, 0f, 25.9f), 7.2f, 110f, true, g);
                Wire(l.Lines, a, b, 0.6f);
                Wire(l.Lines, b, c, 0.6f);
                Drums(y, V3(-17.6f, 0f, -12.6f), 2, g);
                Crates(y, V3(14.2f, 0f, 16.4f), 2, g);
                // A bench by the well.
                y.Box(SM.Boards, V3(-17.4f, 0.45f, 11.6f), V3(1.6f, 0.06f, 0.4f), 0, AlongX);
                for (int k = -1; k <= 1; k += 2) y.Box(SM.Boards, V3(-17.4f + k * 0.65f, 0.21f, 11.6f), V3(0.08f, 0.42f, 0.36f), HB | HT);
            }

            /// <summary>The logging camp: two long bunkhouses with stove pipes, a cookhouse, a tool shed, a spar pole with its guys, and the landing: decks of logs between stakes.</summary>
            private static void LoggingCamp(Site l)
            {
                System.Random g = l.Rng;
                for (int i = 0; i < 2; i++)
                {
                    Part b = l.Add("Bunkhouse", i == 0 ? -8f : 7.6f, i == 0 ? 24.4f : 24.8f, Rnd(g, -5f, 5f));
                    var row = new[] { Window(1.2f, 1f, 0.8f, 0.9f), Window(3.4f, 1f, 0.8f, 0.9f), Window(7.2f, 1f, 0.8f, 0.9f), Window(9.2f, 1f, 0.8f, 0.9f) };
                    Gabled(b, 11f, 5f, 2.8f, 30f, 0.3f, SM.SidingRed, SM.Boards, SM.TinRust, SM.Boards, SM.Boards,
                        new[] { Window(1.2f, 1f, 0.8f, 0.9f), Window(3.2f, 1f, 0.8f, 0.9f), Door(5.1f, SM.Boards, SM.Boards), Window(7.2f, 1f, 0.8f, 0.9f), Window(9.2f, 1f, 0.8f, 0.9f) },
                        row, null, null, 0.4f);
                    b.Box(SM.Boards, V3(0.05f, 0.15f, -2.9f), V3(1.4f, 0.3f, 0.8f), HB | HN, AlongX);
                    StovePipe(b, V3(i == 0 ? 3.2f : -3.2f, 3.4f, 0.6f), 1.5f);
                    LogPile(b, V3(-4.4f, 0f, -3f), 1.6f, 0.14f, 4, 3, g, false);          // firewood by the door
                }
                float cx = -24f, cz = 6f;
                Part c = l.Add("Cookhouse", cx, cz, Facing(cx, cz) + Rnd(g, -6f, 6f));
                House(c, 8f, 5.5f, SM.Boards, SM.TinRust, g, true, true);

                float tx = -17f, tz = 18.4f;
                Part t = l.Add("ToolShed", tx, tz, Facing(tx, tz) + 10f);
                Gabled(t, 3f, 2.5f, 2.3f, 30f, 0.15f, SM.Boards, SM.Boards, SM.TinRust, SM.Boards, SM.Boards, new[] { Door(1.05f, SM.Boards, SM.Boards, 0) }, null, null, null, 0.3f);

                // The landing.
                Part d1 = l.Add("LogDeck", 24f, 12f, 90f + Rnd(g, -4f, 4f));
                LogPile(d1, V3(0f, 0f, 0f), 6f, 0.3f, 7, 4, g);
                Part d2 = l.Add("LogDeck", 23f, 3f, 90f + Rnd(g, -4f, 4f));
                LogPile(d2, V3(0f, 0f, 0f), 6f, 0.32f, 6, 3, g);
                Part d3 = l.Add("LogDeck", -21f, -14f, 62f + Rnd(g, -6f, 6f));
                LogPile(d3, V3(0f, 0f, 0f), 5.5f, 0.3f, 6, 3, g);

                Part y = l.Yard;
                // The spar: a tall pole stayed with wire, a block hanging from it.
                Vector3 spar = V3(15.6f, 0f, 18.4f), head = spar + V3(0.2f, 14f, -0.1f);
                y.Cyl(SM.Bark, spar, head, 0.3f, 0.17f, 8, 2, SM.RawWood);
                y.Solid(spar + Up * 2f, V3(0.6f, 4f, 0.6f));
                y.Box(SM.SteelRust, head - Up * 1.6f + V3(-0.4f, 0f, -0.3f), V3(0.3f, 0.5f, 0.3f));
                Wire(l.Lines, head - Up * 0.6f, V3(26.6f, 0f, 17.4f), 0f, 0.04f);
                Wire(l.Lines, head - Up * 0.6f, V3(10.4f, 0f, 29.4f), 0f, 0.04f);
                Wire(l.Lines, head - Up * 0.6f, V3(9.6f, 0f, 13.4f), 0f, 0.04f);
                Wire(l.Lines, head - Up * 1.4f + V3(-0.4f, 0f, -0.3f), V3(13.2f, 1.2f, 16.6f), 0f, 0.035f);
                // A saw-horse with a log on it, drums of fuel, a grindstone's worth of clutter.
                Vector3 sh = V3(-14.6f, 0f, 12.6f);
                for (int k = -1; k <= 1; k += 2)
                {
                    y.Beam(SM.Boards, sh + V3(k * 0.7f, 0f, -0.4f), sh + V3(k * 0.7f, 1f, 0.3f), 0.08f, 0.08f, HS);
                    y.Beam(SM.Boards, sh + V3(k * 0.7f, 0f, 0.4f), sh + V3(k * 0.7f, 1f, -0.3f), 0.08f, 0.08f, HS);
                }
                y.Cyl(SM.Bark, sh + V3(-1.3f, 0.8f, 0f), sh + V3(1.5f, 0.8f, 0f), 0.16f, 0.14f, 7, 3, SM.RawWood);
                Drums(y, V3(-20.5f, 0f, 14.6f), 5, g);
                Crates(y, V3(17.4f, 0f, -17.6f), 2, g);
                Pole(y, V3(-0.4f, 0f, 18.8f), 6.5f, 180f, true, g);
                Fence(y, V3(12.6f, 0f, -27.8f), V3(22.6f, 0f, -20.4f), FenceRail, g);
            }

            /// <summary>The farm: a red barn end-on to the yard with braced doors and a hay hatch, two silos, a farmhouse, an open implement shed, a paddock, round bales.</summary>
            private static void Farm(Site l)
            {
                System.Random g = l.Rng;
                // The barn, its ridge running back from the yard: the plan's X is the barn's length, so it is turned a quarter.
                Part b = l.Add("Barn", -7f, 23.5f, -90f);
                const float bl = 12f, bd = 9.5f, eave = 4.4f, pitch = 38f;
                float ridge = eave + bd * 0.5f * Mathf.Tan(pitch * Mathf.Deg2Rad);
                Gabled(b, bl, bd, eave, pitch, 0.35f, SM.SidingRed, SM.SidingRed, SM.Tin, SM.Trim, SM.Concrete,
                    new[] { Window(2.5f, 1.6f, 0.9f, 0.9f), Window(8.6f, 1.6f, 0.9f, 0.9f) }, new[] { Window(2.5f, 1.6f, 0.9f, 0.9f), Door(5.6f, SM.Boards), Window(8.6f, 1.6f, 0.9f, 0.9f) },
                    null, new[] { Gate(2.95f, 3.6f, 3.7f, SM.Boards, SM.Trim, 0f, FBrace | FTrim) }, 0.45f);
                // The hay hatch in the gable over the doors, and the beam the hay was hoisted on.
                b.Box(SM.Trim, V3(-bl * 0.5f - 0.02f, eave + 1.25f, 0f), V3(0.05f, 1.5f, 1.3f), HE);
                b.Box(SM.Boards, V3(-bl * 0.5f - 0.035f, eave + 1.25f, 0f), V3(0.05f, 1.32f, 1.12f), HE);
                b.Beam(SM.Boards, V3(-bl * 0.5f + 0.5f, ridge - 0.25f, 0f), V3(-bl * 0.5f - 1.3f, ridge - 0.25f, 0f), 0.16f, 0.2f, HS);
                // A ventilator astride the ridge.
                b.In(V3(1f, ridge - 0.25f, 0f), 0f, () =>
                {
                    b.Box(SM.SidingRed, V3(0f, 0.45f, 0f), V3(1.2f, 0.9f, 1.2f), HB | HT);
                    GableRoof(b, 1.2f, 1.2f, 0.9f, 38f, SM.Tin, SM.Trim, 0.2f, 0.06f);
                    b.Tri(SM.SidingRed, V3(0.6f, 0.9f, -0.6f), V3(0.6f, 0.9f, 0.6f), V3(0.6f, 0.9f + 0.6f * Mathf.Tan(38f * Mathf.Deg2Rad), 0f));
                    b.Tri(SM.SidingRed, V3(-0.6f, 0.9f, 0.6f), V3(-0.6f, 0.9f, -0.6f), V3(-0.6f, 0.9f + 0.6f * Mathf.Tan(38f * Mathf.Deg2Rad), 0f));
                });

                Part s = l.Add("Silos", 0f, 0f, 0f);
                Vector3 s1 = V3(3.4f, 0f, 26f), s2 = V3(9.2f, 0f, 24.6f);
                s.Cyl(SM.Tin, s1, s1 + Up * 11.5f, 2.5f, 2.5f, 18, 0, SM.Count, true);
                s.Cyl(SM.Tin, s1 + Up * 11.5f, s1 + Up * 13.1f, 2.62f, 0.3f, 18, 2);
                s.Box(SM.Concrete, s1 + Up * 0.15f, V3(5.4f, 0.3f, 5.4f), HB);
                Ladder(s, SM.Steel, s1 + V3(0f, 0.3f, -2.56f), s1 + V3(0f, 11.6f, -2.56f), V3(1f, 0f, 0f));
                s.Solid(s1 + Up * 5.5f, V3(4.4f, 11f, 4.4f));
                s.Cyl(SM.SteelGreen, s2, s2 + Up * 8.4f, 1.9f, 1.9f, 16);
                s.Cyl(SM.SteelGreen, s2 + Up * 8.4f, s2 + Up * 9.5f, 2f, 0.25f, 16, 2);
                s.Solid(s2 + Up * 4.2f, V3(3.4f, 8.4f, 3.4f));
                s.Beam(SM.Steel, s1 + V3(0.8f, 12.7f, -0.3f), s2 + V3(-0.3f, 9.4f, 0.1f), 0.25f, 0.25f, Ends);

                float fx = 20.6f, fz = 11.2f;
                Part f = l.Add("Farmhouse", fx, fz, Facing(fx, fz) + Rnd(g, -8f, 8f));
                House(f, 7.8f, 5.6f, g.Next(2) == 0 ? SM.SidingOchre : SM.SidingGreen, SM.TinRed, g, true, true);

                // The implement shed: open to the yard, a lean-to roof on posts, boarded behind.
                Part m = l.Add("ImplementShed", -25f, 3f, -90f);
                for (int i = 0; i < 4; i++)
                {
                    float x = -4.8f + i * 3.2f;
                    m.Box(SM.Boards, V3(x, 1.9f, -2.3f), V3(0.2f, 3.8f, 0.2f), HB | HT);
                    m.Solid(V3(x, 1.9f, -2.3f), V3(0.26f, 3.8f, 0.26f));
                }
                m.Beam(SM.Boards, V3(-5f, 3.75f, -2.3f), V3(5f, 3.75f, -2.3f), 0.16f, 0.24f);
                m.Box(SM.Boards, V3(0f, 1.4f, 2.37f), V3(10f, 2.8f, 0.06f), HB);
                m.Box(SM.Boards, V3(-4.97f, 1.4f, 0f), V3(0.06f, 2.8f, 4.8f), HB | HS | HN);
                m.Box(SM.Boards, V3(4.97f, 1.4f, 0f), V3(0.06f, 2.8f, 4.8f), HB | HS | HN);
                m.Tri(SM.Boards, V3(5f, 2.8f, -2.4f), V3(5f, 2.8f, 2.4f), V3(5f, 3.85f, -2.4f));
                m.Tri(SM.Boards, V3(-5f, 2.8f, 2.4f), V3(-5f, 2.8f, -2.4f), V3(-5f, 3.85f, -2.4f));
                m.Slab(SM.TinRust, SM.Boards, V3(5.3f, 2.78f, 2.8f), V3(-5.3f, 2.78f, 2.8f), V3(-5.3f, 3.98f, -2.8f), V3(5.3f, 3.98f, -2.8f), 0.08f);
                m.Solid(V3(0f, 1.4f, 2.3f), V3(10f, 2.8f, 0.3f));
                m.Solid(V3(-4.95f, 1.4f, 0f), V3(0.3f, 2.8f, 4.8f));
                m.Solid(V3(4.95f, 1.4f, 0f), V3(0.3f, 2.8f, 4.8f));
                for (int k = 0; k < 5; k++)
                {
                    float x = 1.2f + (k % 3) * 1.25f, yb = 0.62f + (k / 3) * 1.2f + (k / 3) * 0.02f;
                    m.Cyl(SM.Hay, V3(x + (k / 3) * 0.6f, yb, 0.4f), V3(x + (k / 3) * 0.6f, yb, 1.7f), 0.62f, 0.62f, 10, 3);
                }
                m.Solid(V3(2.6f, 0.9f, 1.05f), V3(4f, 1.8f, 1.4f));

                Part y = l.Yard;
                // The paddock.
                Fence(y, V3(-30f, 0f, -8.6f), V3(-17.6f, 0f, -8.6f), FenceRail, g);
                Fence(y, V3(-17.6f, 0f, -8.6f), V3(-17.6f, 0f, -22f), FenceRail, g);
                Fence(y, V3(-17.6f, 0f, -22f), V3(-23.6f, 0f, -22f), FenceRail, g);
                y.Box(SM.Boards, V3(-24f, 0.3f, -10.2f), V3(2.4f, 0.5f, 0.6f), HB, AlongX);
                for (int k = 0; k < 4; k++)
                {
                    Vector3 c = V3(13.4f + (k % 2) * 1.6f + Rnd(g, -0.2f, 0.2f), 0.64f, 17.4f + (k / 2) * 1.5f);
                    y.In(c, Rnd(g, 0f, 180f), () => y.Cyl(SM.Hay, V3(-0.62f, 0f, 0f), V3(0.62f, 0f, 0f), 0.64f, 0.64f, 10, 3));
                }
                y.Heap(SM.Spoil, V3(-15.2f, 0f, 16.4f), 1.7f, 1f, 8, g, false);
                Pole(y, V3(-0.6f, 0f, 17.4f), 7f, 180f, true, g);
                Vector3 a = Pole(y, V3(14.6f, 0f, 27.4f), 7f, 100f, false, g), b2 = Pole(y, V3(26.6f, 0f, 15.6f), 7f, 140f, false, g);
                Wire(l.Lines, a, b2, 0.6f);
                Drums(y, V3(-14.6f, 0f, 20.5f), 3, g);
                Crates(y, V3(8f, 0f, 18.4f), 2, g);
            }

            /// <summary>The lake dock: a boathouse with a slip, a long jetty of planks on piles with a landing at its end, boats drawn up, nets drying, a smokehouse.</summary>
            private static void LakeDock(Site l)
            {
                System.Random g = l.Rng;
                Part b = l.Add("Boathouse", 12f, 23f, -90f);
                Gabled(b, 9f, 6.5f, 3.2f, 35f, 0.2f, SM.Boards, SM.Boards, SM.TinRust, SM.Trim, SM.Concrete,
                    new[] { Window(3.8f, 1.1f, 1f, 0.9f) }, new[] { Door(1.2f, SM.SidingGreen), Window(5.6f, 1.1f, 1f, 0.9f) }, null,
                    new[] { Gate(1.35f, 3.8f, 2.8f, SM.SidingGreen, SM.Trim, g.Next(3) == 0 ? 1f : 0f, FBrace | FTrim) }, 0.45f);
                // The slip: two rails down from the doors, a cradle on them.
                for (int k = -1; k <= 1; k += 2) b.Beam(SM.Boards, V3(-4.4f, 0.12f, k * 0.9f), V3(-7.6f, 0.08f, k * 0.9f), 0.16f, 0.16f);
                for (int k = 0; k < 4; k++) b.Beam(SM.Boards, V3(-5f - k * 0.8f, 0.04f, -1.3f), V3(-5f - k * 0.8f, 0.04f, 1.3f), 0.16f, 0.08f, HB);

                // The jetty: a deck of planks across bearers on piles, every other pile carried up for a mooring.
                Part j = l.Add("Jetty", 0f, 24f, 0f);
                j.Box(SM.RawWood, V3(-4.5f, 1.02f, 0f), V3(19f, 0.07f, 2.2f), 0, AlongZ);
                j.Box(SM.RawWood, V3(-16.5f, 1.02f, 0f), V3(5f, 0.07f, 5.6f), 0, AlongZ);
                for (int k = -1; k <= 1; k += 2) j.Beam(SM.Boards, V3(-14f, 0.88f, k * 0.95f), V3(5f, 0.88f, k * 0.95f), 0.14f, 0.2f);
                for (int k = -1; k <= 1; k += 2) j.Beam(SM.Boards, V3(-19f, 0.88f, k * 2.6f), V3(-14f, 0.88f, k * 2.6f), 0.14f, 0.2f);
                for (int i = 0; i < 7; i++)
                    for (int k = -1; k <= 1; k += 2)
                    {
                        float x = -13f + i * 3f, top = i % 2 == 0 ? 1.9f + Rnd(g, 0f, 0.3f) : 0.98f;
                        j.Cyl(SM.Boards, V3(x, 0f, k * 1.12f), V3(x + Rnd(g, -0.05f, 0.05f), top, k * 1.12f), 0.13f, 0.11f, 6, 2);
                    }
                for (int k = 0; k < 4; k++)
                {
                    Vector3 c = V3(k % 2 == 0 ? -18.9f : -14.2f, 0f, k < 2 ? -2.72f : 2.72f);
                    j.Cyl(SM.Boards, c, c + Up * (1.9f + Rnd(g, 0f, 0.35f)), 0.14f, 0.12f, 6, 2);
                }
                // A rail down one side, and steps at the shore end.
                for (int i = 0; i < 6; i++) j.Box(SM.Boards, V3(-12.6f + i * 3.4f, 1.55f, 1.02f), V3(0.08f, 1f, 0.08f), HB);
                j.Beam(SM.Boards, V3(-13f, 2.03f, 1.02f), V3(4.9f, 2.03f, 1.02f), 0.07f, 0.09f);
                for (int k = 0; k < 3; k++) j.Box(SM.RawWood, V3(5.2f + k * 0.34f, 0.72f - k * 0.3f, 0f), V3(0.34f, 0.06f, 1.6f), 0, AlongZ);
                j.Solid(V3(-4.5f, 0.53f, 0f), V3(19f, 1.06f, 2.2f));
                j.Solid(V3(-16.5f, 0.53f, 0f), V3(5f, 1.06f, 5.6f));
                Crates(j, V3(-17.6f, 1.06f, -1.4f), 2, g);
                j.Cyl(SM.Hay, V3(-15.4f, 1.06f, 1.6f), V3(-15.4f, 1.3f, 1.6f), 0.42f, 0.36f, 9, 2);          // a coil of rope

                // Boats: one on the slip, one turned over on trestles for the winter.
                Part b1 = l.Add("Boat", 11.6f, 16.9f, -84f + Rnd(g, -8f, 8f));
                b1.In(V3(0f, 0.3f, 0f), 0f, () => Boat(b1, 4.6f, 1.6f, 0.62f, true, SM.SidingGreen));
                b1.Box(SM.Boards, V3(-0.9f, 0.16f, 0f), V3(0.16f, 0.32f, 1.3f), HB);
                b1.Box(SM.Boards, V3(0.9f, 0.18f, 0f), V3(0.16f, 0.36f, 1.1f), HB);
                b1.Solid(V3(0f, 0.5f, 0f), V3(4.6f, 1f, 1.5f));
                Part b2 = l.Add("Boat", -21.5f, 9f, 28f + Rnd(g, -12f, 12f));
                b2.In(Fr.Flipped(V3(0f, 1.42f, 0f)), () => Boat(b2, 4.2f, 1.5f, 0.6f, false, SM.Boards));
                for (int k = -1; k <= 1; k += 2)
                {
                    b2.Beam(SM.Boards, V3(k * 1.1f, 0.72f, -0.85f), V3(k * 1.1f, 0.72f, 0.85f), 0.1f, 0.1f);
                    for (int e = -1; e <= 1; e += 2) b2.Beam(SM.Boards, V3(k * 1.1f + 0.25f * k, 0f, e * 0.8f), V3(k * 1.1f, 0.7f, e * 0.7f), 0.08f, 0.08f, HS);
                }
                b2.Solid(V3(0f, 0.7f, 0f), V3(4.2f, 1.4f, 1.5f));

                // The smokehouse: tall, narrow, black with tar.
                float sx = 22.6f, sz = 6.4f;
                Part s = l.Add("Smokehouse", sx, sz, Facing(sx, sz) + Rnd(g, -8f, 8f));
                Gabled(s, 2.6f, 2.6f, 3.4f, 40f, 0.2f, SM.Boards, SM.Boards, SM.TinRust, SM.Boards, SM.Concrete, new[] { Door(0.85f, SM.Boards, SM.Boards, 0) }, null, null, null, 0.3f);
                StovePipe(s, V3(0.5f, 4f, 0f), 1.5f);

                Part y = l.Yard;
                // Nets on their racks.
                for (int i = 0; i < 3; i++)
                {
                    Vector3 a = V3(-27f + i * 2.6f, 0f, -4f - i * 1.4f), c = a + V3(1f, 0f, 5.2f);
                    y.Beam(SM.Boards, a, a + Up * 2.2f, 0.09f, 0.09f, HS);
                    y.Beam(SM.Boards, c, c + Up * 2.2f, 0.09f, 0.09f, HS);
                    y.Beam(SM.Boards, a + Up * 2.15f, c + Up * 2.15f, 0.06f, 0.06f);
                    y.Quad4(SM.Canvas, a + V3(0.05f, 0.5f, 0.3f), c + V3(0.05f, 0.4f, -0.3f), c + V3(0f, 2.1f, -0.3f), a + V3(0f, 2.1f, 0.3f));
                    y.Quad4(SM.Canvas, c + V3(0.05f, 0.4f, -0.3f), a + V3(0.05f, 0.5f, 0.3f), a + V3(0f, 2.1f, 0.3f), c + V3(0f, 2.1f, -0.3f));
                }
                // A winch at the head of the slip, fish boxes, drums.
                Vector3 wn = V3(8.4f, 0f, 16.6f);
                y.Box(SM.Steel, wn + Up * 0.3f, V3(0.9f, 0.6f, 0.7f), HB);
                y.Cyl(SM.SteelRust, wn + V3(-0.5f, 0.75f, 0f), wn + V3(0.5f, 0.75f, 0f), 0.24f, 0.24f, 8, 3);
                Crates(y, V3(17.4f, 0f, 17.4f), 4, g);
                Drums(y, V3(-12.4f, 0f, 18.6f), 3, g);
                Pole(y, V3(6.6f, 0f, 19.6f), 6.5f, 180f, true, g);
                Pole(y, V3(-20.6f, 0f, 19.6f), 6.5f, 150f, true, g);
                Fence(y, V3(-12.5f, 0f, -27.8f), V3(-22.5f, 0f, -20.2f), FenceRail, g);
            }

            /// <summary>The radio mast: a red and white lattice mast 36 m high on a concrete foot, stayed by guys at two heights, with dishes on it; an equipment hut, a generator shed and its tank, a fence round the lot.</summary>
            private static void RadioMast(Site l)
            {
                System.Random g = l.Rng;
                const float mz = 20f, height = 36f, hw = 0.6f;
                Part m = l.Add("Mast", 0f, mz, 0f);
                m.Box(SM.Concrete, V3(0f, 0.25f, 0f), V3(2.4f, 0.5f, 2.4f), HB);
                int bays = 18;
                float bay = height / bays;
                Vector3 Corner(int k) => V3((k % 4 == 0 || k % 4 == 3 ? -hw : hw), 0f, (k % 4 < 2 ? -hw : hw));
                for (int i = 0; i < bays; i++)
                {
                    SM paint = (i / 3) % 2 == 0 ? SM.SteelRed : SM.SteelWhite;
                    float y0 = 0.5f + i * bay, y1 = y0 + bay;
                    for (int k = 0; k < 4; k++)
                    {
                        Vector3 a = Corner(k), b = Corner(k + 1);
                        m.Beam(paint, a + Up * y0, a + Up * y1, 0.09f, 0.09f, Ends);
                        m.Beam(paint, a + Up * y1, b + Up * y1, 0.05f, 0.05f, Ends);
                        m.Beam(paint, (i % 2 == 0 ? a : b) + Up * y0, (i % 2 == 0 ? b : a) + Up * y1, 0.05f, 0.05f, Ends);
                    }
                }
                float top = 0.5f + height;
                m.Beam(SM.Steel, V3(0f, top, 0f), V3(0f, top + 3.5f, 0f), 0.05f, 0.05f, HS);
                m.Box(SM.SteelRed, V3(0f, top + 0.1f, 0f), V3(0.3f, 0.3f, 0.3f));
                // Dishes: drums looking out over the forest.
                float[] dy = { 24f, 29.5f, 31f }, dir = { 200f + Rnd(g, -30f, 30f), 80f + Rnd(g, -30f, 30f), 300f + Rnd(g, -30f, 30f) };
                for (int i = 0; i < 3; i++)
                {
                    float a = dir[i] * Mathf.Deg2Rad;
                    Vector3 look = V3(Mathf.Sin(a), 0f, Mathf.Cos(a)), c = V3(0f, dy[i], 0f) + look * 0.95f;
                    m.Cyl(SM.SteelWhite, c, c + look * 0.5f, 0.3f, 0.85f, 12, 2);
                    m.Beam(SM.Steel, V3(0f, dy[i], 0f), c, 0.08f, 0.08f, Ends);
                }
                Ladder(m, SM.Steel, V3(0f, 0.5f, -hw - 0.08f), V3(0f, top - 0.2f, -hw - 0.08f), V3(1f, 0f, 0f), 0.4f);
                m.Solid(V3(0f, 3f, 0f), V3(1.4f, 6f, 1.4f));
                m.Solid(V3(0f, 0.25f, 0f), V3(2.4f, 0.5f, 2.4f));
                // The guys: three ways, from two heights, each to a block of concrete.
                Vector3[] anchors = { V3(0f, 0f, 31.2f), V3(21.5f, 0f, 7.5f), V3(-21.5f, 0f, 7.5f) };
                Part y = l.Yard;
                for (int i = 0; i < 3; i++)
                {
                    Vector3 an = anchors[i], to = (V3(0f, 0f, mz) - an).normalized;
                    y.Box(SM.Concrete, an + Up * 0.35f, V3(1.3f, 0.7f, 1.3f), HB);
                    y.Solid(an + Up * 0.35f, V3(1.3f, 0.7f, 1.3f));
                    Wire(l.Lines, an + Up * 0.7f, V3(0f, 34.5f, mz) - to * hw, 0f, 0.04f);
                    Wire(l.Lines, an + Up * 0.7f + to * 0.3f, V3(0f, 19f, mz) - to * hw, 0f, 0.04f);
                }

                // The equipment hut: blockwork under a concrete lid, a steel door, a louvre, the cables to the mast on a bridge.
                Part h = l.Add("Hut", -10.5f, 23f, 0f);
                h.Wall(SM.Concrete, V3(-2.6f, 0f, -1.8f), V3(1f, 0f, 0f), 5.2f, 2.8f, new[] { Door(0.8f, SM.SteelGreen, SM.Steel, 0, 1f, 2.1f), Window(3.2f, 1.9f, 1.2f, 0.5f, SM.Steel, 0) });
                h.Wall(SM.Concrete, V3(2.6f, 0f, 1.8f), V3(-1f, 0f, 0f), 5.2f, 2.8f, null);
                h.Wall(SM.Concrete, V3(2.6f, 0f, -1.8f), V3(0f, 0f, 1f), 3.6f, 2.8f, null);
                h.Wall(SM.Concrete, V3(-2.6f, 0f, 1.8f), V3(0f, 0f, -1f), 3.6f, 2.8f, null);
                h.Slab(SM.Concrete, SM.Concrete, V3(-2.95f, 2.92f, -2.15f), V3(2.95f, 2.92f, -2.15f), V3(2.95f, 3.06f, 2.15f), V3(-2.95f, 3.06f, 2.15f), 0.2f);
                h.Box(SM.Dark, V3(2.62f, 2.1f, 0f), V3(0.05f, 0.6f, 0.9f), HW);
                h.Box(SM.Steel, V3(1.2f, 3.3f, 0.6f), V3(0.9f, 0.5f, 0.9f), HB);
                h.Solid(V3(0f, 1.5f, 0f), V3(5.2f, 3f, 3.6f));
                h.Beam(SM.Steel, V3(2.6f, 2.5f, -0.9f), V3(10.3f, 2.5f, -2.6f), 0.35f, 0.08f);
                h.Box(SM.Steel, V3(6.4f, 1.22f, -1.75f), V3(0.1f, 2.44f, 0.1f), HB | HT);

                // The generator: an iron shed and a tank of diesel on a stand.
                Part gen = l.Add("Generator", 10f, 23.4f, 0f);
                Gabled(gen, 3.4f, 2.8f, 2.4f, 25f, 0.15f, SM.Tin, SM.Tin, SM.TinRust, SM.Steel, SM.Concrete, new[] { Door(1.2f, SM.SteelGreen, SM.Steel, 0) }, null, new[] { Window(0.9f, 1.2f, 1f, 0.6f, SM.Steel, 0) }, null, 0.3f, false);
                StovePipe(gen, V3(-1f, 2.8f, 0.6f), 1.6f, 0.07f);
                gen.In(V3(3.1f, 0f, 0f), 0f, () => Tank(gen, V3(0f, 0f, 0f), 2.6f, 0.6f, SM.SteelRust));

                // The compound.
                Fence(y, V3(-15f, 0f, 17f), V3(-3f, 0f, 17f), FenceSheet, g);
                Fence(y, V3(3f, 0f, 17f), V3(14f, 0f, 17f), FenceSheet, g);
                Fence(y, V3(-15f, 0f, 28.4f), V3(-15f, 0f, 17f), FenceSheet, g);
                Fence(y, V3(14f, 0f, 17f), V3(14f, 0f, 28.4f), FenceSheet, g);
                // A cable drum left by the riggers, and their drums.
                y.In(V3(-19f, 0f, 14f), Rnd(g, 0f, 180f), () =>
                {
                    y.Cyl(SM.RawWood, V3(-0.5f, 0.95f, 0f), V3(-0.42f, 0.95f, 0f), 0.95f, 0.95f, 12, 3);
                    y.Cyl(SM.RawWood, V3(0.42f, 0.95f, 0f), V3(0.5f, 0.95f, 0f), 0.95f, 0.95f, 12, 3);
                    y.Cyl(SM.Dark, V3(-0.42f, 0.95f, 0f), V3(0.42f, 0.95f, 0f), 0.6f, 0.6f, 10);
                });
                Drums(y, V3(17f, 0f, 18.6f), 3, g);
                Crates(y, V3(-20f, 0f, -12f), 2, g);
                Pole(y, V3(-5.4f, 0f, 16.4f), 6.5f, 180f, true, g);
            }

            /// <summary>The field camp: canvas ridge tents round the yard and a long mess tent, a timber watch tower with a ladder, a barrier at the gate, sandbags, stores under canvas.</summary>
            private static void FieldCamp(Site l)
            {
                System.Random g = l.Rng;
                float[] tx = { -18f, -7.5f, 4.5f, 15.5f }, tz = { 19f, 24.5f, 25.5f, 21f };
                for (int i = 0; i < 4; i++)
                {
                    // A tent's door end is its +X: turned a quarter so that it looks at the yard.
                    Part t = l.Add("Tent", tx[i], tz[i], Facing(tx[i], tz[i]) + 90f + Rnd(g, -7f, 7f));
                    Tent(t, 5f, 4f, 1.1f, 2.7f);
                }
                Part mess = l.Add("MessTent", -25f, 2f, Facing(-25f, 2f) + Rnd(g, -5f, 5f));
                Tent(mess, 8.5f, 5f, 1.7f, 3.4f);
                StovePipe(mess, V3(-2.6f, 2.4f, 0.9f), 1.7f);

                // The watch tower.
                float wx = 22.5f, wz = 8f;
                Part w = l.Add("WatchTower", wx, wz, Facing(wx, wz));
                const float deck = 6.6f, foot = 1.7f, head = 1.3f;
                Vector3 Leg(int k, float up) { float s = Mathf.Lerp(foot, head, up / deck); return V3((k % 4 == 0 || k % 4 == 3 ? -s : s), up, (k % 4 < 2 ? -s : s)); }
                for (int k = 0; k < 4; k++)
                {
                    w.Beam(SM.Boards, Leg(k, 0f), Leg(k, deck), 0.2f, 0.2f, HS);
                    w.Beam(SM.Boards, Leg(k, 3.2f), Leg(k + 1, 3.2f), 0.1f, 0.14f, Ends);
                    w.Beam(SM.Boards, Leg(k, 0.2f), Leg(k + 1, 3.1f), 0.08f, 0.12f, Ends);
                    w.Beam(SM.Boards, Leg(k + 1, 3.3f), Leg(k, 6.3f), 0.08f, 0.12f, Ends);
                }
                w.Box(SM.Boards, V3(0f, deck + 0.07f, 0f), V3(3.3f, 0.14f, 3.3f), 0, AlongX);
                for (int k = 0; k < 4; k++)
                {
                    Vector3 c = V3((k % 2 == 0 ? -1f : 1f) * 1.5f, 0f, (k < 2 ? -1f : 1f) * 1.5f);
                    w.Box(SM.Boards, c + Up * (deck + 1.25f), V3(0.12f, 2.3f, 0.12f), HB | HT);
                }
                // Boarded to the waist on three sides, a rail across the front where the ladder comes up.
                w.Box(SM.Boards, V3(0f, deck + 0.6f, 1.5f), V3(3f, 0.95f, 0.04f), HB);
                w.Box(SM.Boards, V3(1.5f, deck + 0.6f, 0f), V3(0.04f, 0.95f, 3f), HB);
                w.Box(SM.Boards, V3(-1.5f, deck + 0.6f, 0f), V3(0.04f, 0.95f, 3f), HB);
                w.Beam(SM.Boards, V3(-1.5f, deck + 1.05f, -1.5f), V3(-0.4f, deck + 1.05f, -1.5f), 0.06f, 0.09f);
                w.Beam(SM.Boards, V3(0.4f, deck + 1.05f, -1.5f), V3(1.5f, deck + 1.05f, -1.5f), 0.06f, 0.09f);
                w.In(V3(0f, 0f, 0f), 0f, () => GableRoof(w, 3.2f, 3.2f, deck + 2.4f, 28f, SM.Canvas, SM.Boards, 0.45f, 0.06f));
                Ladder(w, SM.Boards, V3(0f, 0f, -2.7f), V3(0f, deck + 0.9f, -1.62f), V3(1f, 0f, 0f), 0.5f);
                w.Cyl(SM.Steel, V3(1.1f, deck + 1.3f, -1.2f), V3(1.1f, deck + 1.3f, -1.6f), 0.2f, 0.26f, 8, 3, SM.Trim);       // a searchlight
                w.Solid(V3(0f, deck * 0.5f, 0f), V3(3.4f, deck, 3.4f));

                Part y = l.Yard;
                // The barrier, up.
                Vector3 pivot = V3(7.4f, 0f, -30.4f);
                y.Box(SM.SteelWhite, pivot + Up * 0.55f, V3(0.25f, 1.1f, 0.25f), HB);
                y.Beam(SM.SteelRed, pivot + V3(0.5f, 0.6f, 0f), pivot + V3(-0.6f, 2.6f, 0f), 0.1f, 0.1f);
                y.Beam(SM.SteelWhite, pivot + V3(-0.6f, 2.6f, 0f), pivot + V3(-1.8f, 4.78f, 0f), 0.1f, 0.1f);
                y.Box(SM.Steel, pivot + V3(0.62f, 0.45f, 0f), V3(0.4f, 0.4f, 0.3f));
                // Sandbags by the gate, a sentry box.
                for (int k = 0; k < 3; k++) y.Box(SM.Hay, V3(10.5f, 0.15f + k * 0.3f, -25.6f), V3(3.6f - k * 0.3f, 0.3f, 0.7f - k * 0.08f), HB);
                y.Solid(V3(10.5f, 0.45f, -25.6f), V3(3.6f, 0.9f, 0.7f));
                y.In(V3(-8.6f, 0f, -29f), 15f, () =>
                {
                    y.Box(SM.Boards, V3(0f, 1.1f, 0.4f), V3(1.1f, 2.2f, 0.04f), HB);
                    y.Box(SM.Boards, V3(-0.55f, 1.1f, 0f), V3(0.04f, 2.2f, 0.84f), HB);
                    y.Box(SM.Boards, V3(0.55f, 1.1f, 0f), V3(0.04f, 2.2f, 0.84f), HB);
                    y.Slab(SM.Canvas, SM.Boards, V3(-0.7f, 2.15f, -0.6f), V3(0.7f, 2.15f, -0.6f), V3(0.7f, 2.45f, 0.55f), V3(-0.7f, 2.45f, 0.55f), 0.05f);
                });
                // Stores: crates under a sheet, drums, cans.
                y.In(V3(-18.6f, 0f, -12.4f), 24f, () =>
                {
                    y.Box(SM.Canvas, V3(0f, 0.75f, 0f), V3(4.2f, 1.5f, 2.2f), HB);
                    y.Box(SM.Canvas, V3(0.3f, 1.75f, 0f), V3(2.6f, 0.5f, 1.6f), HB);
                    for (int k = 0; k < 6; k++) y.Box(SM.SteelGreen, V3(-1.6f + k * 0.42f, 0.24f, -1.5f), V3(0.34f, 0.48f, 0.16f), HB);
                });
                Drums(y, V3(-12.4f, 0f, 17f), 6, g);
                Crates(y, V3(10f, 0f, 17f), 4, g);
                // The fire: stones, logs to sit on.
                Vector3 fire = V3(-16.5f, 0f, 9f);
                y.Cyl(SM.Spoil, fire, fire + Up * 0.25f, 0.7f, 0.55f, 9, 2, SM.Dark);
                for (int k = 0; k < 3; k++)
                {
                    float a = (k * 110f + 30f) * Mathf.Deg2Rad;
                    Vector3 c = fire + V3(Mathf.Sin(a) * 1.9f, 0.2f, Mathf.Cos(a) * 1.9f), t = V3(Mathf.Cos(a), 0f, -Mathf.Sin(a)) * 0.9f;
                    y.Cyl(SM.Bark, c - t, c + t, 0.2f, 0.18f, 7, 3, SM.RawWood);
                }
                // An aerial on a pole, stayed.
                Vector3 mast = V3(-1.5f, 0f, 30f);
                y.Cyl(SM.Steel, mast, mast + Up * 9f, 0.05f, 0.03f, 5);
                for (int k = 0; k < 3; k++)
                {
                    float a = (k * 120f + 60f) * Mathf.Deg2Rad;
                    Wire(l.Lines, mast + Up * 7f, mast + V3(Mathf.Sin(a) * 2.6f, 0f, Mathf.Cos(a) * 2.6f), 0f, 0.025f);
                }
                Pole(y, V3(-3f, 0f, 17.6f), 6f, 180f, true, g);
            }

            /// <summary>The old mine: a timber headframe with its sheaves over the shaft, the stays running back to a rusted hoist house, a trestle out to a tipple on legs, a tub on rails, spoil.</summary>
            private static void OldMine(Site l)
            {
                System.Random g = l.Rng;
                const float hx = -3f, hz = 23f, top = 14f;
                Part h = l.Add("Headframe", hx, hz, 0f);
                Vector3 Leg(int k, float up) { float s = Mathf.Lerp(1.9f, 1.4f, up / top); return V3((k % 4 == 0 || k % 4 == 3 ? -s : s), up, (k % 4 < 2 ? -s : s)); }
                for (int k = 0; k < 4; k++)
                {
                    h.Beam(SM.Boards, Leg(k, 0f), Leg(k, top), 0.3f, 0.3f, HS);
                    for (int i = 0; i < 4; i++)
                    {
                        float y0 = i * 3.5f, y1 = y0 + 3.5f;
                        h.Beam(SM.Boards, Leg(k, y1), Leg(k + 1, y1), 0.16f, 0.22f, Ends);
                        h.Beam(SM.Boards, i % 2 == 0 ? Leg(k, y0 + 0.2f) : Leg(k + 1, y0 + 0.2f), i % 2 == 0 ? Leg(k + 1, y1 - 0.2f) : Leg(k, y1 - 0.2f), 0.1f, 0.16f, Ends);
                    }
                }
                h.Box(SM.Boards, V3(0f, top + 0.1f, 0f), V3(3.4f, 0.2f, 3.4f), 0, AlongX);
                // The sheaves, in their bearings, under a scrap of roof.
                for (int k = -1; k <= 1; k += 2)
                {
                    h.Cyl(SM.SteelRust, V3(k * 0.1f, top + 1.5f, k * 0.5f - 0.06f), V3(k * 0.1f, top + 1.5f, k * 0.5f + 0.06f), 1.15f, 1.15f, 14, 3);
                    h.Box(SM.Boards, V3(0f, top + 0.85f, k * 1.2f), V3(2.6f, 0.26f, 0.26f), 0, AlongX);
                    h.Beam(SM.Boards, V3(-1.2f, top + 0.2f, k * 1.2f), V3(0f, top + 1.55f, k * 1.2f), 0.16f, 0.16f, Ends);
                    h.Beam(SM.Boards, V3(1.2f, top + 0.2f, k * 1.2f), V3(0f, top + 1.55f, k * 1.2f), 0.16f, 0.16f, Ends);
                }
                h.Cyl(SM.Steel, V3(0f, top + 1.5f, -1.3f), V3(0f, top + 1.5f, 1.3f), 0.08f, 0.08f, 6, 3);
                for (int k = 0; k < 4; k++) h.Box(SM.Boards, V3((k % 2 == 0 ? -1f : 1f) * 1.55f, top + 1.6f, (k < 2 ? -1f : 1f) * 1.55f), V3(0.14f, 3f, 0.14f), HB | HT);
                h.In(V3(0f, 0f, 0f), 90f, () => GableRoof(h, 3.3f, 3.3f, top + 3.1f, 30f, SM.TinRust, SM.Boards, 0.4f, 0.06f));
                // The stays: two great baulks leaning back towards the hoist.
                for (int k = -1; k <= 1; k += 2)
                {
                    h.Beam(SM.Boards, V3(9.4f, 0f, k * 1.7f), V3(1.3f, top - 0.2f, k * 1.25f), 0.3f, 0.3f, HS);
                    h.Solid(V3(9.2f, 1f, k * 1.7f), V3(0.9f, 2f, 0.6f));
                }
                h.Beam(SM.Boards, V3(5.4f, 6.9f, -1.5f), V3(5.4f, 6.9f, 1.5f), 0.16f, 0.2f, Ends);
                // The shaft's collar.
                h.Box(SM.Concrete, V3(0f, 0.3f, 0f), V3(2.6f, 0.6f, 2.6f), HB | HT);
                h.Quad(SM.Dark, V3(-1.3f, 0.5f, -1.3f), V3(2.6f, 0f, 0f), V3(0f, 0f, 2.6f));
                Ladder(h, SM.Boards, V3(-1.95f, 0f, -2.2f), V3(-1.5f, top + 0.2f, -1.6f), V3(1f, 0f, 0f).normalized, 0.5f);
                h.Solid(V3(0f, top * 0.5f, 0f), V3(3.8f, top, 3.8f));

                // The hoist house: rust from ridge to ground, a flue, the rope going out through the wall to the sheaves.
                Part e = l.Add("HoistHouse", 12f, 23.4f, 0f);
                Gabled(e, 6.4f, 5f, 3.5f, 28f, 0.3f, SM.TinRust, SM.TinRust, SM.TinRust, SM.SteelRust, SM.Brick,
                    new[] { Door(0.9f, SM.SteelRust, SM.Boards, 0), Window(3.6f, 1.1f, 1.4f, 1.1f, SM.Boards, FBars) }, null, new[] { Window(1.8f, 1.1f, 1.4f, 1.1f, SM.Boards, FBars) }, null, 0.35f, false);
                e.Cyl(SM.SteelRust, V3(2f, 3.6f, -0.9f), V3(2f, 7.6f, -0.9f), 0.2f, 0.17f, 8);
                Wire(l.Lines, V3(9f, 4.1f, 22.9f), V3(hx + 1.2f, top + 1.9f, hz - 0.4f), 0f, 0.035f);
                Wire(l.Lines, V3(9f, 3.9f, 23.9f), V3(hx + 1.2f, top + 1.7f, hz + 0.6f), 0f, 0.035f);

                // The tipple: a bin on legs with a chute, fed along a trestle from the headframe.
                Part t = l.Add("Tipple", 0f, 0f, 0f);
                Vector3 bin = V3(-21f, 0f, 9f);
                for (int i = 0; i < 6; i++)
                {
                    Vector3 c = bin + V3(i % 2 == 0 ? -2f : 2f, 0f, (i / 2 - 1) * 2.3f);
                    t.Box(SM.Boards, c + Up * 2.5f, V3(0.3f, 5f, 0.3f), HB | HT);
                    t.Solid(c + Up * 2.5f, V3(0.4f, 5f, 0.4f));
                    if (i < 4) t.Beam(SM.Boards, c + Up * (i % 4 < 2 ? 2.2f : 4.7f), c + V3(0f, i % 4 < 2 ? 4.7f : 2.2f, 2.3f), 0.1f, 0.16f, Ends);
                }
                for (int k = -1; k <= 1; k += 2) t.Beam(SM.Boards, bin + V3(-2f, 2.4f, k * 2.3f), bin + V3(2f, 4.7f, k * 2.3f), 0.1f, 0.16f, Ends);
                t.Box(SM.Boards, bin + Up * 6.6f, V3(4.4f, 3.2f, 5.2f));
                for (int k = 0; k < 2; k++) t.Box(SM.SteelRust, bin + Up * (5.6f + k * 1.9f), V3(4.48f, 0.14f, 5.28f), HT | HB);
                t.Slab(SM.TinRust, SM.Boards, bin + V3(2.5f, 8.3f, -2.9f), bin + V3(2.5f, 8.3f, 2.9f), bin + V3(-2.5f, 9.3f, 2.9f), bin + V3(-2.5f, 9.3f, -2.9f), 0.08f);
                t.Beam(SM.SteelRust, bin + V3(2.1f, 5.2f, 0f), bin + V3(4.6f, 3.9f, 0f), 1.2f, 0.1f);
                Vector3 from = V3(hx - 1.7f, 9.2f, hz - 0.9f), to = bin + V3(0.4f, 9.1f, 2.7f), run = to - from, flat = V3(run.x, 0f, run.z).normalized, side = V3(flat.z, 0f, -flat.x) * 0.7f;
                t.Beam(SM.Boards, from - side, to - side, 0.22f, 0.36f);
                t.Beam(SM.Boards, from + side, to + side, 0.22f, 0.36f);
                t.Beam(SM.Boards, from + Up * 0.22f, to + Up * 0.22f, 1.9f, 0.07f);
                for (int k = -1; k <= 1; k += 2) t.Beam(SM.SteelRust, from + Up * 0.3f + side * (k * 0.55f), to + Up * 0.3f + side * (k * 0.55f), 0.05f, 0.08f, HB);
                for (int i = 1; i <= 3; i++)
                {
                    Vector3 c = from + run * (i / 4f), ground = V3(c.x, 0f, c.z);
                    t.Beam(SM.Boards, ground - side * 2.3f, c - side - Up * 0.18f, 0.22f, 0.22f, HS);
                    t.Beam(SM.Boards, ground + side * 2.3f, c + side - Up * 0.18f, 0.22f, 0.22f, HS);
                    t.Beam(SM.Boards, ground - side * 1.9f + Up * 2.6f, ground + side * 1.9f + Up * 2.6f, 0.12f, 0.18f, Ends);
                    t.Beam(SM.Boards, ground - side * 1.9f + Up * 2.8f, ground + side * 1.25f + Up * 6.6f, 0.1f, 0.14f, Ends);
                    t.Solid(V3(c.x, 4.5f, c.z), V3(2.4f, 9f, 2.4f));
                }
                Vector3 tubAt = from + run * 0.62f + Up * 0.34f;
                t.In(new Fr(tubAt, flat, Up, Vector3.Cross(flat, Up)), () =>
                {
                    t.Box(SM.SteelRust, V3(0f, 0.62f, 0f), V3(1.5f, 0.8f, 0.95f), HT);
                    t.Quad(SM.Spoil, V3(-0.72f, 0.98f, -0.45f), V3(1.44f, 0f, 0f), V3(0f, 0f, 0.9f));
                    for (int k = 0; k < 4; k++) t.Cyl(SM.Dark, V3((k % 2 == 0 ? -0.45f : 0.45f), 0.2f, (k < 2 ? -0.6f : 0.5f)), V3((k % 2 == 0 ? -0.45f : 0.45f), 0.2f, (k < 2 ? -0.5f : 0.6f)), 0.2f, 0.2f, 8, 3);
                });

                Part y = l.Yard;
                y.Heap(SM.Spoil, V3(21f, 0f, 10.5f), 5.8f, 4.4f, 12, g);
                y.Heap(SM.Spoil, V3(-11.5f, 0f, 26.6f), 2.6f, 1.8f, 9, g);
                // Rails from the shaft to the spoil, a tub left on them.
                Vector3 r0 = V3(-0.6f, 0f, 20.4f), r1 = V3(15.4f, 0f, 14.2f), rd = (r1 - r0).normalized, rs = V3(rd.z, 0f, -rd.x) * 0.38f;
                for (int k = -1; k <= 1; k += 2) y.Beam(SM.SteelRust, r0 + rs * k + Up * 0.14f, r1 + rs * k + Up * 0.14f, 0.05f, 0.09f, HB);
                for (int i = 0; i < 12; i++)
                {
                    Vector3 c = r0 + (r1 - r0) * ((i + 0.5f) / 12f) + Up * 0.05f;
                    y.Beam(SM.Boards, c - rs * 2.4f, c + rs * 2.4f, 0.2f, 0.1f, HB);
                }
                y.In(new Fr(r0 + (r1 - r0) * 0.7f + Up * 0.18f, rd, Up, Vector3.Cross(rd, Up)), () =>
                {
                    y.Box(SM.SteelRust, V3(0f, 0.62f, 0f), V3(1.5f, 0.8f, 0.95f), HT);
                    for (int k = 0; k < 4; k++) y.Cyl(SM.Dark, V3((k % 2 == 0 ? -0.45f : 0.45f), 0.2f, (k < 2 ? -0.48f : 0.38f)), V3((k % 2 == 0 ? -0.45f : 0.45f), 0.2f, (k < 2 ? -0.38f : 0.48f)), 0.2f, 0.2f, 8, 3);
                });
                // A boiler nobody came back for, pit props, drums gone to rust.
                y.In(V3(-16.4f, 0f, -17.4f), 40f + Rnd(g, -15f, 15f), () =>
                {
                    y.Cyl(SM.SteelRust, V3(-2.2f, 0.95f, 0f), V3(2.2f, 0.95f, 0f), 0.9f, 0.9f, 12, 3);
                    y.Cyl(SM.SteelRust, V3(1.4f, 1.7f, 0f), V3(1.4f, 2.6f, 0f), 0.22f, 0.22f, 7);
                    y.Box(SM.Brick, V3(-1.3f, 0.2f, 0f), V3(0.5f, 0.4f, 1.5f), HB);
                    y.Box(SM.Brick, V3(1.3f, 0.2f, 0f), V3(0.5f, 0.4f, 1.5f), HB);
                });
                y.Solid(V3(-16.4f, 0.9f, -17.4f), V3(3.6f, 1.8f, 3.2f));
                Part props = l.Add("PitProps", -26f, -3.4f, 78f + Rnd(g, -8f, 8f));
                LogPile(props, V3(0f, 0f, 0f), 3f, 0.14f, 9, 4, g);
                for (int k = 0; k < 4; k++) y.Cyl(SM.SteelRust, V3(8.6f + (k % 2) * 0.66f, 0f, 17.2f + (k / 2) * 0.66f), V3(8.6f + (k % 2) * 0.66f, 0.88f, 17.2f + (k / 2) * 0.66f), 0.29f, 0.29f, 8, 2);
                Fence(y, V3(-12.5f, 0f, -27.8f), V3(-22.5f, 0f, -20.2f), FenceRail, g);
                Fence(y, V3(12.6f, 0f, -27.8f), V3(22.6f, 0f, -20.4f), FenceRail, g);
            }

            /// <summary>Anywhere else: a store shed, a hut, a pile of logs, a fence.</summary>
            private static void GenericYard(Site l)
            {
                System.Random g = l.Rng;
                Part s = l.Add("Store", -9f, 23.6f, Rnd(g, -6f, 6f));
                Gabled(s, 9f, 6f, 3.4f, 30f, 0.3f, SM.Boards, SM.Boards, SM.Tin, SM.Boards, SM.Concrete,
                    new[] { Gate(1f, 3.2f, 2.9f, SM.Boards, SM.Boards, g.Next(2) == 0 ? 1f : 0f, FBrace), Window(6.2f, 1.1f, 1.2f, 1f) }, null, new[] { Window(2.4f, 1.1f, 1.2f, 1f) }, null, 0.45f);
                float hx = 9.5f, hz = 23f;
                Part h = l.Add("Hut", hx, hz, Facing(hx, hz) + Rnd(g, -8f, 8f));
                Gabled(h, 5f, 3.4f, 2.9f, 30f, 0.35f, SM.SidingGreen, SM.SidingGreen, SM.TinRust, SM.Trim, SM.Concrete,
                    new[] { Door(0.9f, SM.Boards), Window(2.9f, 0.9f, 1.1f, 1.05f) }, new[] { Window(2f, 0.9f, 1.1f, 1.05f) }, null, null, 0.4f);
                StovePipe(h, V3(1.5f, 3.3f, 0.4f), 1.3f);
                Part p = l.Add("LogPile", -24f, 4f, 85f + Rnd(g, -6f, 6f));
                LogPile(p, V3(0f, 0f, 0f), 5f, 0.3f, 5, 3, g);
                Part y = l.Yard;
                RingFence(y, 31.5f, -60f, -30f, 1, FenceRail, g);
                RingFence(y, 31.5f, 40f, 75f, 1, FenceRail, g);
                Drums(y, V3(-17f, 0f, 16f), 4, g);
                Crates(y, V3(20f, 0f, 9f), 3, g);
                Pole(y, V3(1f, 0f, 18f), 7f, 180f, true, g);
            }
        }
    }
}
