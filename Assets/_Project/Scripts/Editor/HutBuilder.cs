using Breaker.Vehicle;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// The truckers' hut at the depot: one timber room you can walk into, where the day starts. A stove in the
    /// corner, a table and two benches, a window on the yard, and by the door the key board with a ring for each
    /// vehicle (<see cref="KeyBoard"/>). Everyone spawns at a place by the table.
    /// <para>Built from boxes in the hut's own frame: the floor's middle at the origin, the door in the wall at −Z,
    /// 5.2 m wide (X) by 4.2 m deep (Z).</para>
    /// </summary>
    public static partial class HaulerTestSceneBuilder
    {
        private static Vector3[] _hutPlaces;
        private static Quaternion[] _hutFacing;

        private static void BuildHut(Transform yard, Vector3 at, Quaternion facing, Surfaces s)
        {
            const float w = 5.2f, d = 4.2f, h = 2.35f, t = 0.14f, doorAt = -1.35f, doorW = 0.95f, doorH = 2.02f;
            Material planks = Photo("M_HutWall", "weathered_planks", new Color(0.78f, 0.72f, 0.64f), new Color(0.36f, 0.29f, 0.22f), 0.12f);
            Material boards = Photo("M_HutFloor", "raw_plank_wall", new Color(0.62f, 0.55f, 0.46f), new Color(0.40f, 0.33f, 0.25f), 0.15f);
            Material tin = Photo("M_HutRoof", "corrugated_iron_02", new Color(0.55f, 0.50f, 0.46f), new Color(0.30f, 0.28f, 0.27f), 0.3f);
            Material iron = Mat("M_HutStove", new Color(0.06f, 0.06f, 0.065f), 0.35f);
            Material brass = Mat("M_HutBrass", new Color(0.62f, 0.50f, 0.22f), 0.6f);
            Material enamel = Mat("M_HutMug", new Color(0.78f, 0.76f, 0.70f), 0.55f);

            Transform hut = new GameObject("Hut").transform;
            hut.SetParent(yard, false);
            hut.SetPositionAndRotation(at + Vector3.up * 0.12f, facing);          // on a low plinth: the step up at the door
            Quaternion id = Quaternion.identity;

            var wood = new BoxMesh();
            // Walls: the back and the left whole, the right with a window, the front with the doorway.
            wood.Box(new Vector3(0f, h * 0.5f, d * 0.5f), id, new Vector3(w, h, t));
            wood.Box(new Vector3(-w * 0.5f, h * 0.5f, 0f), id, new Vector3(t, h, d));
            float winLo = 1.0f, winHi = 1.85f, winHalf = 0.6f;
            wood.Box(new Vector3(w * 0.5f, winLo * 0.5f, 0f), id, new Vector3(t, winLo, d));
            wood.Box(new Vector3(w * 0.5f, (winHi + h) * 0.5f, 0f), id, new Vector3(t, h - winHi, d));
            wood.Box(new Vector3(w * 0.5f, (winLo + winHi) * 0.5f, (winHalf + d * 0.5f) * 0.5f), id, new Vector3(t, winHi - winLo, d * 0.5f - winHalf));
            wood.Box(new Vector3(w * 0.5f, (winLo + winHi) * 0.5f, -(winHalf + d * 0.5f) * 0.5f), id, new Vector3(t, winHi - winLo, d * 0.5f - winHalf));
            float doorL = doorAt - doorW * 0.5f, doorR = doorAt + doorW * 0.5f;
            wood.Box(new Vector3((-w * 0.5f + doorL) * 0.5f, h * 0.5f, -d * 0.5f), id, new Vector3(doorL + w * 0.5f, h, t));
            wood.Box(new Vector3((doorR + w * 0.5f) * 0.5f, h * 0.5f, -d * 0.5f), id, new Vector3(w * 0.5f - doorR, h, t));
            wood.Box(new Vector3(doorAt, (doorH + h) * 0.5f, -d * 0.5f), id, new Vector3(doorW, h - doorH, t));
            // The door, standing open against the outside wall.
            wood.Box(new Vector3(doorL - 0.04f, doorH * 0.5f, -d * 0.5f - doorW * 0.5f), Quaternion.Euler(0f, 8f, 0f), new Vector3(0.05f, doorH, doorW));
            // Gables under the roof.
            for (int k = 0; k < 5; k++)
            {
                float y = h + 0.09f + k * 0.18f, span = w * (1f - (k + 0.5f) / 5f);
                wood.Box(new Vector3(0f, y, d * 0.5f), id, new Vector3(span, 0.18f, t));
                wood.Box(new Vector3(0f, y, -d * 0.5f), id, new Vector3(span, 0.18f, t));
            }
            // Table and two benches.
            Vector3 table = new Vector3(0.75f, 0f, 0.45f);
            wood.Box(table + new Vector3(0f, 0.74f, 0f), id, new Vector3(1.7f, 0.05f, 0.8f));
            for (int a = -1; a <= 1; a += 2)
                for (int b = -1; b <= 1; b += 2) wood.Box(table + new Vector3(a * 0.75f, 0.36f, b * 0.32f), id, new Vector3(0.07f, 0.72f, 0.07f));
            for (int b = -1; b <= 1; b += 2)
            {
                wood.Box(table + new Vector3(0f, 0.44f, b * 0.72f), id, new Vector3(1.7f, 0.045f, 0.3f));
                for (int a = -1; a <= 1; a += 2) wood.Box(table + new Vector3(a * 0.7f, 0.22f, b * 0.72f), id, new Vector3(0.06f, 0.44f, 0.26f));
            }
            // The key board, inside, to the right of the door as you leave.
            Vector3 keys = new Vector3(doorR + 0.75f, 1.45f, -d * 0.5f + t * 0.5f + 0.02f);
            wood.Box(keys, id, new Vector3(0.95f, 0.42f, 0.03f));
            MeshObject(hut, "Timber", wood, planks);

            var floor = new BoxMesh();
            floor.Box(new Vector3(0f, -0.06f, 0f), id, new Vector3(w + 0.3f, 0.12f, d + 0.3f));
            floor.Box(new Vector3(doorAt, -0.1f, -d * 0.5f - 0.45f), id, new Vector3(1.3f, 0.06f, 0.7f));          // the step
            MeshObject(hut, "Floor", floor, boards);

            var roof = new BoxMesh();
            float pitch = Mathf.Atan2(0.9f, w * 0.5f) * Mathf.Rad2Deg, run = Mathf.Sqrt(0.9f * 0.9f + w * w * 0.25f) + 0.35f;
            for (int side = -1; side <= 1; side += 2)
                roof.Box(new Vector3(side * w * 0.25f, h + 0.48f, 0f), Quaternion.Euler(0f, 0f, -side * pitch), new Vector3(run, 0.04f, d + 0.6f));
            MeshObject(hut, "Roof", roof, tin);

            var black = new BoxMesh();
            Vector3 stove = new Vector3(-w * 0.5f + 0.6f, 0f, d * 0.5f - 0.6f);
            black.Box(stove + new Vector3(0f, 0.42f, 0f), id, new Vector3(0.55f, 0.6f, 0.5f));
            for (int a = -1; a <= 1; a += 2)
                for (int b = -1; b <= 1; b += 2) black.Box(stove + new Vector3(a * 0.22f, 0.06f, b * 0.2f), id, new Vector3(0.05f, 0.12f, 0.05f));
            black.Box(stove + new Vector3(0f, 1.75f, 0.1f), id, new Vector3(0.13f, 2.1f, 0.13f));                    // the flue, up through the roof
            black.Box(stove + new Vector3(0.05f, 0.82f, -0.02f), id, new Vector3(0.24f, 0.2f, 0.2f));                // the kettle
            MeshObject(hut, "Stove", black, iron);

            // A mug at each place.
            var mugs = new BoxMesh();
            Vector3[] seats =
            {
                table + new Vector3(-0.45f, 0f, -0.72f), table + new Vector3(0.45f, 0f, -0.72f), table + new Vector3(-0.45f, 0f, 0.72f), table + new Vector3(0.45f, 0f, 0.72f),
            };
            foreach (Vector3 seat in seats) mugs.Box(new Vector3(seat.x, 0.81f, seat.z * 0.3f + table.z * 0.7f), id, new Vector3(0.075f, 0.09f, 0.075f));
            MeshObject(hut, "Mugs", mugs, enamel, false);

            // What the hut has for the crew, as places to reach for (HutComforts makes them usable).
            void Marker(string name, Vector3 local)
            {
                var m = new GameObject(name);
                m.transform.SetParent(hut, false);
                m.transform.localPosition = local;
            }
            Marker("Tea", table + new Vector3(0f, 0.86f, 0f));
            Marker("Stove", stove + new Vector3(0f, 0.5f, 0f));
            Marker("Stew", stove + new Vector3(-0.12f, 0.86f, 0.02f));
            var shelf = new BoxMesh();
            Vector3 shelfAt = new Vector3(w * 0.5f - t * 0.5f - 0.13f, 1.25f, -1.35f);
            shelf.Box(shelfAt, id, new Vector3(0.24f, 0.03f, 0.9f));
            MeshObject(hut, "Shelf", shelf, planks);
            var things = new BoxMesh();
            things.Box(shelfAt + new Vector3(0f, 0.15f, -0.22f), id, new Vector3(0.085f, 0.27f, 0.085f));             // the flask
            things.Box(shelfAt + new Vector3(0f, 0.05f, 0.2f), id, new Vector3(0.14f, 0.07f, 0.2f));                   // sandwiches in paper
            MeshObject(hut, "Provisions", things, enamel, false);
            Marker("Flask", shelfAt + new Vector3(0f, 0.15f, -0.22f));
            Marker("Sandwiches", shelfAt + new Vector3(0f, 0.06f, 0.2f));
            hut.gameObject.AddComponent<HutComforts>();

            // Solid: walls and furniture (the doorway is open).
            void Solid(Vector3 centre, Vector3 size)
            {
                var c = hut.gameObject.AddComponent<BoxCollider>();
                c.center = centre;
                c.size = size;
                c.sharedMaterial = s.Hard;
            }
            Solid(new Vector3(0f, -0.06f, 0f), new Vector3(w + 0.3f, 0.12f, d + 0.3f));
            Solid(new Vector3(doorAt, -0.1f, -d * 0.5f - 0.45f), new Vector3(1.3f, 0.06f, 0.7f));
            Solid(new Vector3(0f, h * 0.5f, d * 0.5f), new Vector3(w, h, t));
            Solid(new Vector3(-w * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d));
            Solid(new Vector3(w * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d));
            Solid(new Vector3((-w * 0.5f + doorL) * 0.5f, h * 0.5f, -d * 0.5f), new Vector3(doorL + w * 0.5f, h, t));
            Solid(new Vector3((doorR + w * 0.5f) * 0.5f, h * 0.5f, -d * 0.5f), new Vector3(w * 0.5f - doorR, h, t));
            Solid(table + new Vector3(0f, 0.38f, 0f), new Vector3(1.7f, 0.76f, 0.8f));
            Solid(stove + new Vector3(0f, 0.42f, 0f), new Vector3(0.6f, 0.84f, 0.55f));
            Solid(new Vector3(0f, h + 0.5f, 0f), new Vector3(w, 0.2f, d));

            // The key rings: a brass ring and tag on each hook, the vehicle's name stencilled above.
            string[] names = { "BANZ", "FORILLA", "GROG" };
            var board = hut.gameObject.AddComponent<KeyBoard>();
            board.Rings = new Transform[names.Length];
            board.Names = names;
            Texture2D lettering = BoardPicture("KeyBoard", new[] { "BANZ   FORILLA   GROG" }, new Color(0.80f, 0.77f, 0.68f), new Color(0.10f, 0.10f, 0.11f), out int dotsWide, out int dotsHigh);
            var label = new BoxMesh();
            label.Face(keys + new Vector3(0f, 0.13f, 0.017f), Vector3.right, Vector3.up, Vector3.forward, 0.86f, 0.86f * dotsHigh / dotsWide);
            MeshObject(hut, "KeyNames", label, PictureMaterial("M_KeyBoard_" + MapName, lettering, 0.1f), false);
            for (int i = 0; i < names.Length; i++)
            {
                var ring = new GameObject("Keys_" + names[i]);
                ring.transform.SetParent(hut, false);
                ring.transform.localPosition = keys + new Vector3((i - 1) * 0.30f, -0.06f, 0.03f);
                var metal = new BoxMesh();
                metal.Box(new Vector3(0f, 0f, 0f), id, new Vector3(0.05f, 0.05f, 0.012f));
                metal.Box(new Vector3(0.012f, -0.06f, 0f), Quaternion.Euler(0f, 0f, 12f), new Vector3(0.016f, 0.07f, 0.006f));
                metal.Box(new Vector3(-0.014f, -0.055f, 0.004f), Quaternion.Euler(0f, 0f, -9f), new Vector3(0.03f, 0.05f, 0.006f));
                MeshObject(ring.transform, "Ring", metal, brass, false);
                board.Rings[i] = ring.transform;
            }

            // Where the crew stands when the day starts: by the table, turned to it.
            _hutPlaces = new Vector3[seats.Length];
            _hutFacing = new Quaternion[seats.Length];
            for (int i = 0; i < seats.Length; i++)
            {
                Vector3 stand = new Vector3(seats[i].x, 0.02f, seats[i].z > table.z ? table.z + 1.15f : table.z - 1.15f);
                _hutPlaces[i] = hut.TransformPoint(stand);
                Vector3 look = hut.TransformPoint(new Vector3(table.x, 0f, table.z)) - _hutPlaces[i];
                look.y = 0f;
                _hutFacing[i] = Quaternion.LookRotation(look.normalized, Vector3.up);
            }
        }
    }
}
