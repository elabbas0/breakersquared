using System.Collections.Generic;
using Breaker.Net;
using Breaker.Vehicle.Sim;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The driver's own arms and hands on the steering wheel, seen from the driver's seat. There is no art for them:
    /// arms, palms, fingers and thumbs are small meshes made here and posed every frame.
    ///
    /// The hands hold the rim, not a point in the cab: a gripping hand is kept as an angle on the wheel bone itself,
    /// so it goes exactly where the drawn wheel goes, cab mounts and all. When the wheel has carried a hand too far
    /// from where it likes to be, the hand lets go, swings back off the rim to a fresh hold ahead of the turn and
    /// takes hold again; the two hands never let go together and never cross. When the wheel spins faster than hands
    /// can follow (let go of to centre itself), they slacken and let the rim run through. Each arm is a two-bone
    /// chain from a shoulder below the driver's eye; the hand rolls round the rim to face its forearm.
    ///
    /// Angles on the rim are in degrees from twelve o'clock, clockwise as the driver sees it. Nothing needs setting
    /// up in a scene: every truck with a <see cref="VehicleCabin"/> gets one of these when a scene loads.
    /// </summary>
    [DefaultExecutionOrder(75)]         // after VehicleRig (60) and VehicleCabin (70) have posed the wheel for the frame
    public sealed class WheelHands : MonoBehaviour
    {
        [Header("Look")]
        public Color Skin = new Color(0.70f, 0.50f, 0.40f);
        public Color Sleeve = new Color(0.13f, 0.15f, 0.14f);

        [Header("Arms")]
        [Tooltip("Shoulder from the driver's eye (m): x to each side, y up, z forward.")]
        public Vector3 Shoulder = new Vector3(0.19f, -0.22f, -0.05f);
        public float UpperArm = 0.30f;
        [Tooltip("Elbow to wrist (m).")]
        public float Forearm = 0.27f;
        [Tooltip("How far the elbow hangs out from straight down (deg).")]
        public float ElbowOutDeg = 35f;

        [Header("Grip (degrees on the rim from twelve o'clock, clockwise as the driver sees it)")]
        public float HomeLeftDeg = -60f;
        public float HomeRightDeg = 60f;
        [Tooltip("A hand carried further than this from its home lets go and takes a fresh hold.")]
        public float ComfortDeg = 120f;
        [Tooltip("A hand that cannot let go yet is carried no further than this: the rim slides through it.")]
        public float SlipDeg = 150f;
        [Tooltip("Seconds a hand takes to move to a new hold (less when the wheel is turning fast).")]
        public float MoveTime = 0.42f;
        [Tooltip("How far ahead of the turn a fresh hold is taken, at most (deg).")]
        public float MaxLeadDeg = 75f;
        [Tooltip("The hands stay at least this far apart on the rim (deg).")]
        public float MinGapDeg = 40f;
        [Tooltip("Wheel speed (deg/s) above which the hands slacken and let the rim run through them.")]
        public float SpinSpeedDeg = 1250f;
        [Tooltip("Radius of the rim's own tube (m). The hands close round its centre line.")]
        public float RimTubeRadius = 0.0135f;
        [Tooltip("How far the palm may lie askew on the rim to spare the wrist (deg).")]
        public float PalmSlackDeg = 25f;
        [Tooltip("The hand nearer the gear lever goes to it for a moment when the gear changes.")]
        public bool ReachForGears = true;

        /// <summary>A whole body is being drawn and holds the wheel with its own arms: these arms stay unseen and only say where the hands are.</summary>
        [System.NonSerialized] public bool Unseen;
        private bool _hidden;
        /// <summary>The frame in which a drawn body last said it is holding this wheel.</summary>
        [System.NonSerialized] public int HeldFrame = -10;

        /// <summary>Where a hand is now (side −1 left, +1 right): the wrist, which way the hand lies (+Z along the fingers, +Y out of the back of it) and how closed it is. False while the driver is not at the wheel.</summary>
        public bool HandPose(int side, out Vector3 wrist, out Quaternion rot, out float curl)
        {
            wrist = Vector3.zero; rot = Quaternion.identity; curl = 1f;
            if (!_built || !_shown) return false;
            Arm arm = side < 0 ? _left : _right;
            wrist = arm.Hand.TransformPoint(_wristAt);
            rot = arm.Hand.rotation;
            curl = arm.Curl;
            return true;
        }

        /// <summary>
        /// Where the rim runs through a hand (side −1 left, +1 right): the centre line of the tube at the grip, turned as
        /// <see cref="HandPose"/> (+X along the tube, +Z the way the fingers go, +Y out of the back of the hand), and
        /// whether the hand is round the rim now (not off it on a move or on the gear lever).
        /// </summary>
        public bool RimGrip(int side, out Vector3 at, out Quaternion rot, out bool holding)
        {
            at = Vector3.zero; rot = Quaternion.identity; holding = false;
            if (!_built || !_shown) return false;
            Arm arm = side < 0 ? _left : _right;
            at = arm.Hand.position;
            rot = arm.Hand.rotation;
            holding = arm.Mode == Mode.Grip && arm.Blend < 0.05f;
            return true;
        }

        private enum Mode { Grip, Move, Lever }

        private sealed class Arm
        {
            public float Side;                  // +1 right, −1 left
            public float Home;
            public Mode Mode;
            public float Theta;                 // where the hand is, in the cab (deg on the rim)
            public float Phi;                   // the same on the wheel itself: fixed while the hand holds
            public bool Loose;                  // the rim is sliding through it
            public float From, To, T, Duration, Lift, Dip;      // a move in flight
            public float Raise, Inset;          // off the rim: towards the driver (m), towards the hub (share of the radius)
            public float Blend;                 // 0 on the rim .. 1 on the gear lever
            public bool Reaching;
            public float Roll, RollVel, Yaw, YawVel, Swing, SwingVel;
            public bool Snap;
            public float Curl = 1f, CurlSet = -1f;
            public Vector3 ShoulderAt;
            public Transform Upper, Fore, Hand, Palm;
            public Transform[] Flex;
            public Transform[] Thumb;
            public Quaternion[] ThumbOpen, ThumbClosed;
        }

        // Fingers, index to little: across the palm, the three bones, half thickness (m).
        private static readonly float[] FingerX = { -0.0305f, -0.0102f, 0.0098f, 0.0292f };
        private static readonly float[] Bone1 = { 0.040f, 0.044f, 0.041f, 0.033f };
        private static readonly float[] Bone2 = { 0.024f, 0.028f, 0.026f, 0.019f };
        private static readonly float[] Bone3 = { 0.021f, 0.022f, 0.022f, 0.020f };
        private static readonly float[] Thick = { 0.0086f, 0.0090f, 0.0084f, 0.0074f };
        private static readonly float[] Splay = { -6f, -2f, 2f, 6f };
        private static readonly float[] ElbowTry = { 0f, 20f, 40f, 60f, 80f, -15f };

        private static PlayerRig _player;
        private static float _nextSearch;

        private VehicleCabin _cabin;
        private VehicleRig _rig;
        private VehicleController _vehicle;
        private Transform _seat, _wheel, _lever, _root;
        private Vector3 _axisL, _topL, _rightL;         // column axis, twelve o'clock and the driver's right, in the wheel bone's own space
        private Vector3 _knobL, _wristAt;
        private float _rimRadius, _rimOuter, _rimPlane;
        private Arm _left, _right, _leverArm;
        private readonly float[] _open = new float[12], _closed = new float[12];
        private readonly List<Object> _made = new List<Object>(48);
        private bool _built, _shown;

        private float _angle, _speed, _calm;
        private Vector3 _lastVel, _accel;
        private int _gear;
        private bool _shifting;
        private float _call, _onLever, _leverTime;

        // This frame, world space.
        private Vector3 _centre, _axis, _top, _across, _seatUp;
        private Quaternion _seatRot;

        // ------------------------------------------------------------------ installing

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            _player = null;
            _nextSearch = 0f;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AddToTrucks();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AddToTrucks();

        private static void AddToTrucks()
        {
            foreach (VehicleCabin cabin in FindObjectsByType<VehicleCabin>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (cabin.GetComponent<WheelHands>() == null) cabin.gameObject.AddComponent<WheelHands>();
        }

        private static PlayerRig Player()
        {
            if (_player == null && Time.unscaledTime >= _nextSearch)
            {
                _nextSearch = Time.unscaledTime + 1f;       // looking through the scene is not free: once a second is plenty
                _player = FindFirstObjectByType<PlayerRig>();
            }
            return _player;
        }

        private bool Visible()
        {
            PlayerRig p = Player();
            if (Time.frameCount - HeldFrame <= 1) return true;         // a body (this player seen from outside, or the other player) has the wheel
            return p != null && p.Driving && !p.Orbit && p.Current != null && p.Current.Vehicle == _vehicle;
        }

        // ------------------------------------------------------------------ building

        /// <summary>False until the rig has bound its bones. A truck with no steering wheel, rig or driver's seat switches this off for good.</summary>
        private bool Build()
        {
            _cabin = GetComponent<VehicleCabin>();
            if (_cabin == null) { BreakerLog.Dev("[hands] no cabin on " + name); enabled = false; return false; }
            _rig = _cabin.Rig != null ? _cabin.Rig : GetComponent<VehicleRig>();
            _vehicle = _cabin.Vehicle != null ? _cabin.Vehicle : GetComponent<VehicleController>();
            NetVehicle net = GetComponent<NetVehicle>();
            _seat = net != null ? net.DriverSeat : null;
            if (_rig == null || _vehicle == null || _seat == null || !_rig.enabled) { BreakerLog.Dev($"[hands] {name}: off (rig {_rig != null}, vehicle {_vehicle != null}, seat {_seat != null}, rig on {_rig != null && _rig.enabled})"); enabled = false; return false; }
            if (!_rig.Ready || _vehicle.Sim == null) return false;
            _wheel = _rig.Find("steering_wheel");
            Shader shader = Shader.Find("HDRP/Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (_wheel == null || shader == null) { BreakerLog.Dev($"[hands] {name}: off (wheel bone {_wheel != null}, shader {shader != null})"); enabled = false; return false; }

            // The wheel's own directions, kept in the bone's space so they turn and ride with it. The bone is drawn at
            // cab · turn about the column · rest, so what is fixed in the bone is the cab's direction turned with the wheel.
            float tilt = _cabin.ColumnTiltDeg * Mathf.Deg2Rad;
            Vector3 axis = new Vector3(0f, Mathf.Cos(tilt), -Mathf.Sin(tilt));      // VehicleCabin's ColumnAxis: up the column, towards the driver
            Vector3 top = new Vector3(0f, Mathf.Sin(tilt), Mathf.Cos(tilt));        // in the wheel's plane, away from the driver; axis × top = right
            Quaternion cab = transform.rotation * _rig.CabPose.Rot;
            Quaternion turned = cab * Quaternion.AngleAxis(_cabin.SteeringWheelAngle, axis);
            Quaternion inv = Quaternion.Inverse(_wheel.rotation);
            _axisL = inv * (cab * axis);
            _topL = inv * (turned * top);
            _rightL = inv * (turned * Vector3.right);
            MeasureRim();

            _root = new GameObject("WheelHands") { layer = gameObject.layer }.transform;
            _root.SetParent(transform, false);
            Vector3 ls = transform.lossyScale;      // the parts are built in metres
            _root.localScale = new Vector3(1f / Mathf.Max(1e-4f, Mathf.Abs(ls.x)), 1f / Mathf.Max(1e-4f, Mathf.Abs(ls.y)), 1f / Mathf.Max(1e-4f, Mathf.Abs(ls.z)));

            Material skin = MakeMaterial(shader, "DriverSkin", Skin, 0.35f);
            Material sleeve = MakeMaterial(shader, "DriverSleeve", Sleeve, 0.12f);
            float rt = RimTubeRadius, a = UpperArm, b = Forearm;
            _wristAt = new Vector3(0f, rt + 0.017f, -0.100f);

            // All parts run along +Z from their joint; rings are (z, half width, half thickness, y).
            Mesh upper = Loft("UpperArm", 12, 0f, new[]
            {
                -0.035f, 0.025f, 0.025f, 0f,  -0.015f, 0.048f, 0.048f, 0f,  0.03f, 0.055f, 0.055f, 0f,  a * 0.5f, 0.052f, 0.052f, 0f,
                a - 0.02f, 0.047f, 0.047f, 0f,  a + 0.012f, 0.040f, 0.040f, 0f,  a + 0.03f, 0.020f, 0.020f, 0f,
            });
            Mesh fore = Loft("Forearm", 12, 0f, new[]
            {
                -0.030f, 0.020f, 0.020f, 0f,  -0.012f, 0.040f, 0.040f, 0f,  0.02f, 0.046f, 0.046f, 0f,  0.10f, 0.045f, 0.043f, 0f,
                b - 0.06f, 0.034f, 0.029f, 0f,  b - 0.022f, 0.033f, 0.027f, 0f,  b - 0.020f, 0.037f, 0.031f, 0f,      // the cuff
                b - 0.002f, 0.037f, 0.031f, 0f,  b, 0.030f, 0.024f, 0f,
            });
            // The palm lies on top of the rim's tube (the tube runs along the hand's X through its origin), wrist behind.
            Mesh palm = Loft("Palm", 10, 0.35f, new[]
            {
                -0.112f, 0.016f, 0.012f, rt + 0.017f,  -0.106f, 0.026f, 0.019f, rt + 0.017f,  -0.088f, 0.028f, 0.019f, rt + 0.017f,
                -0.064f, 0.037f, 0.0165f, rt + 0.0155f,  -0.030f, 0.043f, 0.0145f, rt + 0.0145f,  0.006f, 0.043f, 0.0125f, rt + 0.0125f,
                0.022f, 0.041f, 0.0105f, rt + 0.0115f,  0.028f, 0.036f, 0.006f, rt + 0.011f,
            });
            var fingers = new Mesh[12];
            for (int i = 0; i < 4; i++)
            {
                float r = Thick[i];
                fingers[i * 3] = Digit("Finger", Bone1[i], r, r * 0.94f, false);
                fingers[i * 3 + 1] = Digit("Finger", Bone2[i], r * 0.94f, r * 0.88f, false);
                fingers[i * 3 + 2] = Digit("Finger", Bone3[i], r * 0.88f, r * 0.80f, true);
                // Closed, the three bones lie round the tube like the sides of a polygon drawn round a circle: each joint
                // turns by twice the angle its bone's free end is seen at from the tube's centre.
                float rc = rt + r + 0.002f;
                float knuckle = 2f * Mathf.Atan(Bone1[i] * 0.5f / rc) * Mathf.Rad2Deg;
                _closed[i * 3] = knuckle;
                _closed[i * 3 + 1] = knuckle;
                _closed[i * 3 + 2] = 2f * Mathf.Atan(Mathf.Max(0.003f, Bone2[i] - Bone1[i] * 0.5f) / rc) * Mathf.Rad2Deg + 12f;
                _open[i * 3] = 14f + i * 3f;
                _open[i * 3 + 1] = 20f + i * 3f;
                _open[i * 3 + 2] = 12f;
            }
            // The thumb goes round the tube from behind and under, beside the first finger (right hand; mirrored for the left).
            Vector3 t0 = new Vector3(-0.030f, rt + 0.010f, -0.062f), t1 = new Vector3(-0.052f, rt - 0.012f, -0.030f),
                    t2 = new Vector3(-0.053f, -rt - 0.010f, -0.004f), t3 = new Vector3(-0.050f, -rt - 0.013f, 0.022f);
            float len0 = (t1 - t0).magnitude, len1 = (t2 - t1).magnitude, len2 = (t3 - t2).magnitude;
            Mesh[] thumb = { Digit("Thumb", len0, 0.0125f, 0.0110f, false), Digit("Thumb", len1, 0.0110f, 0.0100f, false), Digit("Thumb", len2, 0.0100f, 0.0090f, true) };

            _left = MakeArm(-1f, HomeLeftDeg, upper, fore, palm, fingers, thumb, skin, sleeve, t0, t1, t2, t3);
            _right = MakeArm(1f, HomeRightDeg, upper, fore, palm, fingers, thumb, skin, sleeve, t0, t1, t2, t3);
            FindLever();

            _gear = _vehicle.Sim.Transmission.Gear;
            _root.gameObject.SetActive(false);
            _shown = false;
            _built = true;
            return true;
        }

        /// <summary>
        /// Rim radius from the wheel's own meshes: the furthest any of them reaches from the column axis is the outside of
        /// the rim, and the rim's centre line is one tube radius inside that. Also how far along the column the rim sits
        /// from the bone's pivot.
        /// </summary>
        private void MeasureRim()
        {
            Vector3 c = _wheel.position, n = _wheel.rotation * _axisL, across = _wheel.rotation * _rightL, up = _wheel.rotation * _topL;
            var verts = new List<Vector3>(2048);
            MeshFilter[] parts = _wheel.GetComponentsInChildren<MeshFilter>(true);
            float outer = 0f;
            foreach (MeshFilter mf in parts)
            {
                Mesh mesh = mf.sharedMesh;
                if (mesh == null) continue;
                Transform tf = mf.transform;
                if (mesh.isReadable)
                {
                    mesh.GetVertices(verts);
                    foreach (Vector3 v in verts) outer = Mathf.Max(outer, Off(tf.TransformPoint(v) - c, n));
                }
                else
                {
                    // No vertices to read: the box round the mesh, measured across the wheel both ways (the smaller is nearer the truth).
                    Bounds bb = mesh.bounds;
                    float wide = 0f, tall = 0f;
                    for (int k = 0; k < 8; k++)
                    {
                        Vector3 p = tf.TransformPoint(Corner(bb, k)) - c;
                        wide = Mathf.Max(wide, Mathf.Abs(Vector3.Dot(p, across)));
                        tall = Mathf.Max(tall, Mathf.Abs(Vector3.Dot(p, up)));
                    }
                    outer = Mathf.Max(outer, Mathf.Min(wide, tall));
                }
            }
            float plane = 0f;
            int count = 0;
            foreach (MeshFilter mf in parts)
            {
                Mesh mesh = mf.sharedMesh;
                if (mesh == null || !mesh.isReadable) continue;
                mesh.GetVertices(verts);
                foreach (Vector3 v in verts)
                {
                    Vector3 p = mf.transform.TransformPoint(v) - c;
                    if (Off(p, n) > outer * 0.97f) { plane += Vector3.Dot(p, n); count++; }
                }
            }
            if (outer < 0.12f || outer > 0.45f) { outer = 0.24f; count = 0; }       // nothing sensible to measure: an ordinary truck wheel
            _rimOuter = outer;
            _rimRadius = outer - RimTubeRadius;
            _rimPlane = count > 0 ? plane / count : 0f;
        }

        /// <summary>The gear lever's knob is the part of the lever furthest from its pivot. The hand on that side of the driver works it.</summary>
        private void FindLever()
        {
            _lever = ReachForGears ? _rig.Find("gear_lever") : null;
            if (_lever == null) return;
            Vector3 pivot = _lever.position, far = pivot;
            float best = 0f;
            var verts = new List<Vector3>(1024);
            foreach (MeshFilter mf in _lever.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = mf.sharedMesh;
                if (mesh == null) continue;
                if (mesh.isReadable)
                {
                    mesh.GetVertices(verts);
                    foreach (Vector3 v in verts)
                    {
                        Vector3 p = mf.transform.TransformPoint(v);
                        if ((p - pivot).sqrMagnitude > best) { best = (p - pivot).sqrMagnitude; far = p; }
                    }
                }
                else
                {
                    // Only the box: the middle of its far end is near enough.
                    Vector3 mid = mf.transform.TransformPoint(mesh.bounds.center);
                    Vector3 end = pivot + (mid - pivot) * 2f;
                    if ((end - pivot).sqrMagnitude > best) { best = (end - pivot).sqrMagnitude; far = end; }
                }
            }
            Quaternion seatRot = _seat.rotation;
            float side = Vector3.Dot(far - _seat.position, seatRot * Vector3.right) >= 0f ? 1f : -1f;
            Arm arm = side > 0f ? _right : _left;
            float reach = (far - (_seat.position + seatRot * arm.ShoulderAt)).magnitude;
            if (best < 0.08f * 0.08f || reach > UpperArm + Forearm + 0.12f) { _lever = null; return; }      // no knob to speak of, or out of reach
            _knobL = _lever.InverseTransformPoint(far);
            _leverArm = arm;
        }

        private Arm MakeArm(float side, float home, Mesh upper, Mesh fore, Mesh palm, Mesh[] fingers, Mesh[] thumb, Material skin, Material sleeve,
                            Vector3 t0, Vector3 t1, Vector3 t2, Vector3 t3)
        {
            string tag = side > 0f ? "R" : "L";
            var arm = new Arm
            {
                Side = side, Home = home, Theta = home, Snap = true,
                ShoulderAt = new Vector3(side * Shoulder.x, Shoulder.y, Shoulder.z),
                Flex = new Transform[12], Thumb = new Transform[3],
            };
            arm.Upper = Part("UpperArm_" + tag, _root, upper, sleeve);
            arm.Fore = Part("Forearm_" + tag, _root, fore, sleeve);
            // The fingers hang from the hold itself, square to the rim; the palm (with the wrist and thumb) may lie a little askew on it.
            arm.Hand = new GameObject("Hand_" + tag) { layer = gameObject.layer }.transform;
            arm.Hand.SetParent(_root, false);
            arm.Palm = Part("Palm", arm.Hand, palm, skin);
            for (int i = 0; i < 4; i++)
            {
                Transform parent = arm.Hand;
                for (int k = 0; k < 3; k++)
                {
                    Transform seg = Part("Finger" + i + k, parent, fingers[i * 3 + k], skin);
                    // First joint: on the palm's lower face, half a bone ahead of the tube. The fingers of the right hand run
                    // from the first on −X to the little one on +X; the left hand is its mirror image.
                    seg.localPosition = k == 0 ? new Vector3(side * FingerX[i], RimTubeRadius + Thick[i] + 0.002f, Bone1[i] * 0.5f)
                                               : new Vector3(0f, 0f, k == 1 ? Bone1[i] : Bone2[i]);
                    arm.Flex[i * 3 + k] = seg;
                    parent = seg;
                }
            }
            Vector3 m = new Vector3(side, 1f, 1f);
            Vector3 b0 = Vector3.Scale(t0, m), b1 = Vector3.Scale(t1, m), b2 = Vector3.Scale(t2, m), b3 = Vector3.Scale(t3, m);
            Quaternion c0 = Quaternion.LookRotation(b1 - b0, Vector3.up), c1 = Quaternion.LookRotation(b2 - b1, Vector3.up), c2 = Quaternion.LookRotation(b3 - b2, Vector3.up);
            Quaternion o0 = Quaternion.LookRotation(new Vector3(-side * 0.62f, -0.25f, 0.74f), Vector3.up),
                       o1 = Quaternion.LookRotation(new Vector3(-side * 0.45f, -0.20f, 0.87f), Vector3.up),
                       o2 = Quaternion.LookRotation(new Vector3(-side * 0.30f, -0.22f, 0.93f), Vector3.up);
            arm.ThumbClosed = new[] { c0, Quaternion.Inverse(c0) * c1, Quaternion.Inverse(c1) * c2 };
            arm.ThumbOpen = new[] { o0, Quaternion.Inverse(o0) * o1, Quaternion.Inverse(o1) * o2 };
            arm.Thumb[0] = Part("Thumb0", arm.Palm, thumb[0], skin);
            arm.Thumb[0].localPosition = b0;
            arm.Thumb[1] = Part("Thumb1", arm.Thumb[0], thumb[1], skin);
            arm.Thumb[1].localPosition = new Vector3(0f, 0f, (b1 - b0).magnitude);
            arm.Thumb[2] = Part("Thumb2", arm.Thumb[1], thumb[2], skin);
            arm.Thumb[2].localPosition = new Vector3(0f, 0f, (b2 - b1).magnitude);
            return arm;
        }

        private Transform Part(string partName, Transform parent, Mesh mesh, Material mat)
        {
            var go = new GameObject(partName) { layer = gameObject.layer };
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.On;
            mr.receiveShadows = true;
            return go.transform;
        }

        private Material MakeMaterial(Shader sh, string matName, Color c, float smoothness)
        {
            var m = new Material(sh) { name = matName };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            _made.Add(m);
            return m;
        }

        /// <summary>One bone of a finger: a knuckle at the joint, tapering; the last one ends in a rounded tip.</summary>
        private Mesh Digit(string meshName, float len, float r0, float r1, bool tip)
        {
            float mid = (r0 + r1) * 0.5f;
            return Loft(meshName, 6, 0f, tip
                ? new[]
                {
                    -r0 * 0.9f, r0 * 0.45f, r0 * 0.45f, 0f,  -r0 * 0.35f, r0 * 0.95f, r0 * 0.9f, 0f,  r0 * 0.3f, r0 * 1.03f, r0 * 0.95f, 0f,
                    len * 0.55f, mid, mid * 0.9f, 0f,  len - r1 * 0.9f, r1, r1 * 0.85f, 0f,  len - r1 * 0.25f, r1 * 0.8f, r1 * 0.65f, 0f,  len, r1 * 0.4f, r1 * 0.3f, 0f,
                }
                : new[]
                {
                    -r0 * 0.9f, r0 * 0.45f, r0 * 0.45f, 0f,  -r0 * 0.35f, r0 * 0.95f, r0 * 0.9f, 0f,  r0 * 0.3f, r0 * 1.03f, r0 * 0.95f, 0f,
                    len * 0.55f, mid, mid * 0.9f, 0f,  len, r1, r1 * 0.9f, 0f,  len + r1 * 0.5f, r1 * 0.6f, r1 * 0.55f, 0f,
                });
        }

        /// <summary>A skin over rings set along +Z. Each ring is four numbers: z, half width (x), half thickness (y), y of its centre. <paramref name="square"/> 0 = oval .. 1 = box.</summary>
        private Mesh Loft(string meshName, int sides, float square, float[] rings)
        {
            int n = rings.Length / 4;
            var v = new Vector3[n * sides + 2];
            var tris = new int[(n - 1) * sides * 6 + sides * 6];
            for (int j = 0; j < n; j++)
            {
                float z = rings[j * 4], hw = rings[j * 4 + 1], ht = rings[j * 4 + 2], y = rings[j * 4 + 3];
                for (int k = 0; k < sides; k++)
                {
                    float a = (k + 0.5f) * 2f * Mathf.PI / sides, cx = Mathf.Cos(a), sy = Mathf.Sin(a);
                    float box = 1f / Mathf.Max(Mathf.Abs(cx), Mathf.Abs(sy));
                    v[j * sides + k] = new Vector3(Mathf.Lerp(cx, cx * box, square) * hw, y + Mathf.Lerp(sy, sy * box, square) * ht, z);
                }
            }
            int first = n * sides, last = first + 1;
            v[first] = new Vector3(0f, rings[3], rings[0]);
            v[last] = new Vector3(0f, rings[(n - 1) * 4 + 3], rings[(n - 1) * 4]);
            int t = 0;
            for (int j = 0; j < n - 1; j++)
                for (int k = 0; k < sides; k++)
                {
                    int a0 = j * sides + k, a1 = j * sides + (k + 1) % sides, b0 = a0 + sides, b1 = a1 + sides;
                    tris[t++] = a0; tris[t++] = a1; tris[t++] = b0;
                    tris[t++] = a1; tris[t++] = b1; tris[t++] = b0;
                }
            for (int k = 0; k < sides; k++)
            {
                int k1 = (k + 1) % sides, e = (n - 1) * sides;
                tris[t++] = first; tris[t++] = k1; tris[t++] = k;
                tris[t++] = last; tris[t++] = e + k; tris[t++] = e + k1;
            }
            var mesh = new Mesh { name = meshName };
            mesh.vertices = v;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            _made.Add(mesh);
            return mesh;
        }

        private static Vector3 Corner(Bounds b, int k)
        {
            Vector3 e = b.extents;
            return b.center + new Vector3((k & 1) == 0 ? -e.x : e.x, (k & 2) == 0 ? -e.y : e.y, (k & 4) == 0 ? -e.z : e.z);
        }

        /// <summary>Distance of a point from an axis through the origin.</summary>
        private static float Off(Vector3 p, Vector3 axis) => (p - axis * Vector3.Dot(p, axis)).magnitude;

        private static float Ease(float t) => t * t * (3f - 2f * t);

        // ------------------------------------------------------------------ every frame

        private void LateUpdate()
        {
            if (!_built && !Build()) return;
            bool show = Visible();
            if (show != _shown)
            {
                _shown = show;
                _root.gameObject.SetActive(show);
                if (show) TakeHold();
            }
            if (!show) return;
            if (Unseen != _hidden)
            {
                _hidden = Unseen;
                foreach (Renderer r in _root.GetComponentsInChildren<Renderer>(true)) r.enabled = !_hidden;
            }

            float dt = Time.deltaTime;
            float angle = _cabin.SteeringWheelAngle;
            if (dt > 1e-5f) Think(dt, angle);

            Quaternion wq = _wheel.rotation;
            _axis = wq * _axisL;
            _top = wq * _topL;
            _across = wq * _rightL;
            _centre = _wheel.position + _axis * _rimPlane;
            _seatRot = _seat.rotation;
            _seatUp = _seatRot * Vector3.up;
            Pose(_left, dt);
            Pose(_right, dt);
        }

        /// <summary>Both hands on the wheel at their homes, nothing in motion (getting in, coming back from the outside view).</summary>
        private void TakeHold()
        {
            _angle = _cabin.SteeringWheelAngle;
            _speed = 0f;
            _calm = 0f;
            _accel = Vector3.zero;
            _lastVel = _vehicle.Body != null ? _vehicle.Body.linearVelocity : Vector3.zero;
            _gear = _vehicle.Sim.Transmission.Gear;
            _shifting = false;
            _call = 0f;
            for (int i = 0; i < 2; i++)
            {
                Arm arm = i == 0 ? _left : _right;
                arm.Mode = Mode.Grip;
                arm.Theta = arm.Home;
                arm.Phi = arm.Theta - _angle;
                arm.Loose = false;
                arm.Raise = arm.Inset = arm.Blend = 0f;
                arm.Reaching = false;
                arm.Curl = 1f;
                arm.Swing = ElbowOutDeg;
                arm.Snap = true;
            }
        }

        private void Think(float dt, float angle)
        {
            float turned = angle - _angle;
            _angle = angle;
            _speed = Mathf.Lerp(_speed, turned / dt, 1f - Mathf.Exp(-dt / 0.07f));
            float fast = Mathf.Abs(_speed);
            // Let go of to straighten itself, the wheel is not fed back hand over hand: the hands ease off and it runs
            // through them until it is nearly straight, then they close on it again.
            bool easing = fast > 50f && _angle * _speed < 0f && Mathf.Abs(_vehicle.SteerInput) < 0.06f && Mathf.Abs(_angle) > 25f;
            bool spinning = fast > SpinSpeedDeg || easing;
            float dir = fast > 12f ? Mathf.Sign(_speed) : 0f;
            _calm = fast < 20f ? _calm + dt : 0f;

            // What the cab is doing to the driver (for the elbows). The body's speed only changes on physics steps, so this is smoothed hard.
            if (_vehicle.Body != null)
            {
                Vector3 vel = _vehicle.Body.linearVelocity;
                Vector3 acc = Vector3.ClampMagnitude(transform.InverseTransformDirection((vel - _lastVel) / dt), 20f);
                _lastVel = vel;
                _accel = Vector3.Lerp(_accel, acc, 1f - Mathf.Exp(-dt * 6f));
            }

            Ride(_left, spinning, dt);
            Ride(_right, spinning, dt);
            Fly(_left, dt);
            Fly(_right, dt);
            KeepApart();
            WorkLever(dt, dir);
            if (!spinning && _left.Mode == Mode.Grip && _right.Mode == Mode.Grip) Decide(dir);     // one hand always stays on

            for (int i = 0; i < 2; i++)
            {
                Arm arm = i == 0 ? _left : _right;
                float want = arm.Mode == Mode.Move ? (arm.T < 0.18f || arm.T > 0.8f ? 1f : 0.1f)
                           : arm.Mode == Mode.Lever ? (arm.Blend > 0.85f ? 0.55f : arm.Blend < 0.12f ? 1f : 0.2f)
                           : arm.Loose ? 0.72f : 1f;
                arm.Curl = Mathf.MoveTowards(arm.Curl, want, dt * 9f);
            }
        }

        /// <summary>A hand that holds goes round with the rim. Carried to its limit, or with the wheel spinning free, the rim slides through it.</summary>
        private void Ride(Arm arm, bool spinning, float dt)
        {
            if (arm.Mode != Mode.Grip) return;
            if (spinning)
            {
                arm.Theta = Mathf.MoveTowards(arm.Theta, arm.Home, 150f * dt);
                arm.Phi = arm.Theta - _angle;
                arm.Loose = true;
                return;
            }
            float t = arm.Phi + _angle;
            arm.Theta = Mathf.Clamp(t, arm.Home - SlipDeg, arm.Home + SlipDeg);
            arm.Loose = arm.Theta != t;
            if (arm.Loose) arm.Phi = arm.Theta - _angle;
        }

        /// <summary>A hand on its way to a new hold: round inside the rim and lifted off it, easing out and in. Its ends are fixed in the cab; the wheel turns on underneath.</summary>
        private void Fly(Arm arm, float dt)
        {
            if (arm.Mode != Mode.Move) return;
            arm.T += dt / arm.Duration;
            if (arm.T >= 1f)
            {
                arm.Mode = Mode.Grip;
                arm.Theta = arm.To;
                arm.Phi = arm.Theta - _angle;
                arm.Raise = arm.Inset = 0f;
                arm.Loose = false;
                return;
            }
            float s = Ease(arm.T), arc = Mathf.Sin(s * Mathf.PI);
            arm.Theta = Mathf.Lerp(arm.From, arm.To, s);
            arm.Phi = arm.Theta - _angle;
            arm.Raise = arm.Lift * arc;
            arm.Inset = arm.Dip * arc;
        }

        /// <summary>Two holding hands pushed together (one of them sliding) give way to each other.</summary>
        private void KeepApart()
        {
            if (_left.Mode != Mode.Grip || _right.Mode != Mode.Grip) return;
            float gap = _right.Theta - _left.Theta;
            float push = gap < MinGapDeg ? (MinGapDeg - gap) * 0.5f : gap > 360f - MinGapDeg ? (360f - MinGapDeg - gap) * 0.5f : 0f;
            if (push == 0f) return;
            _left.Theta -= push;
            _right.Theta += push;
            _left.Phi = _left.Theta - _angle;
            _right.Phi = _right.Theta - _angle;
        }

        /// <summary>How much of the rim a hand has left before the turn has carried it as far as is comfortable (deg).</summary>
        private float Left(Arm arm, float dir) => ComfortDeg - (arm.Theta - arm.Home) * dir;

        /// <summary>A place for one hand that keeps the two in order round the rim, a hand's width apart: the left never passes the right.</summary>
        private float Apart(Arm arm, float to, float other)
        {
            return arm.Side > 0f ? Mathf.Clamp(to, other + MinGapDeg, other + 360f - MinGapDeg)
                                 : Mathf.Clamp(to, other - 360f + MinGapDeg, other - MinGapDeg);
        }

        private void Decide(float dir)
        {
            Arm l = _left, r = _right;
            if (dir != 0f)
            {
                // The hand with less rim left goes first; level, the one being carried over the top towards the other.
                float leftL = Left(l, dir), leftR = Left(r, dir);
                Arm x = Mathf.Abs(leftL - leftR) < 2f ? (dir > 0f ? l : r) : leftL < leftR ? l : r;
                Arm y = x == l ? r : l;
                float leftX = x == l ? leftL : leftR, leftY = x == l ? leftR : leftL;
                float fast = Mathf.Abs(_speed);
                float quick = Mathf.Clamp(450f / fast, 0.55f, 1f);       // hands hurry when the wheel does
                float ahead = fast * MoveTime * quick;                    // how far the rim turns while a hand is off it
                // Go when run out, or early if the other hand would run out too while this one is away.
                if (leftX <= 0f || (leftY <= ahead && leftX <= ComfortDeg * 0.65f))
                {
                    float lead = Mathf.Clamp(fast * 0.22f, 20f, MaxLeadDeg);      // a fresh hold is taken well ahead, so it lasts
                    float other = Mathf.Clamp(y.Theta + dir * ahead, y.Home - SlipDeg, y.Home + SlipDeg);
                    float to = Apart(x, x.Home - dir * lead, other);
                    if ((x.Theta - to) * dir > 20f) Launch(x, to, quick);          // not worth letting go for less
                }
            }
            else if (_calm > 0.45f && (Mathf.Abs(_angle) < 35f || _calm > 1.6f))
            {
                // Wheel steady: back to the usual hold, the hand that is further out first.
                Arm x = Mathf.Abs(l.Theta - l.Home) > Mathf.Abs(r.Theta - r.Home) ? l : r;
                for (int i = 0; i < 2; i++)
                {
                    Arm y = x == l ? r : l;
                    float to = Apart(x, x.Home, y.Theta);
                    if (Mathf.Abs(x.Theta - to) > 12f) { Launch(x, to, 1.5f); return; }       // unhurried: nothing is asking for it
                    x = y;
                }
            }
        }

        private void Launch(Arm arm, float to, float quick)
        {
            float far = Mathf.Clamp01(Mathf.Abs(to - arm.Theta) / 150f);
            arm.Mode = Mode.Move;
            arm.Loose = false;
            arm.From = arm.Theta;
            arm.To = to;
            arm.T = 0f;
            arm.Duration = Mathf.Max(0.06f, MoveTime * quick * Mathf.Lerp(0.8f, 1.15f, far));
            arm.Lift = Mathf.Lerp(0.035f, 0.07f, far);
            arm.Dip = 0.3f * far;
        }

        /// <summary>A gear change takes one hand to the lever and back, if the wheel can spare it.</summary>
        private void WorkLever(float dt, float dir)
        {
            Arm x = _leverArm;
            if (x == null) return;
            Arm y = x == _left ? _right : _left;
            TransmissionSim box = _vehicle.Sim.Transmission;
            bool shifting = box.Shifting;
            if (box.Gear != _gear || (shifting && !_shifting)) _call = 0.6f;
            _gear = box.Gear;
            _shifting = shifting;
            _call -= dt;
            float fast = Mathf.Abs(_speed);
            if (x.Mode == Mode.Grip)
            {
                if (_call > 0f && y.Mode == Mode.Grip && fast < 320f && Left(y, dir) > 30f)
                {
                    x.Mode = Mode.Lever;
                    x.Reaching = true;
                    x.Loose = false;
                    _onLever = 0f;
                    _leverTime = 0f;
                }
                return;
            }
            if (x.Mode != Mode.Lever) return;
            _leverTime += dt;
            if (x.Reaching)
            {
                x.Blend = Mathf.Min(1f, x.Blend + dt / 0.24f);
                if (shifting) _onLever = 0f;
                else if (x.Blend >= 1f) _onLever += dt;         // the lever goes home after the shift; the hand sees it in
                bool needed = Left(y, dir) < 8f || fast > 520f;  // the wheel wants both hands
                if (needed || _onLever > 0.2f || _leverTime > 1.8f)
                {
                    x.Reaching = false;
                    x.Theta = Apart(x, x.Blend >= 1f ? x.Home : x.Theta, y.Theta);
                }
            }
            else
            {
                x.Blend -= dt / 0.22f;
                if (x.Blend <= 0f) { x.Blend = 0f; x.Mode = Mode.Grip; }
            }
            x.Phi = x.Theta - _angle;       // its place on the rim waits in the cab, not on the turning wheel
        }

        // ------------------------------------------------------------------ posing

        private void Pose(Arm arm, float dt)
        {
            // The hold: a point on the rim's centre line, worked out in the wheel bone's own frame.
            float a = arm.Phi * Mathf.Deg2Rad, cos = Mathf.Cos(a), sin = Mathf.Sin(a);
            Vector3 rho = _top * cos + _across * sin;           // out from the hub
            Vector3 tau = _across * cos - _top * sin;           // along the rim, clockwise
            Vector3 grip = _centre + rho * (_rimRadius * (1f - arm.Inset)) + _axis * arm.Raise;
            Vector3 shoulder = _seat.position + _seatRot * arm.ShoulderAt;

            // The hand lies round the tube whichever way faces its forearm best: on top of the rim on the far side of a flat
            // wheel, round the outside at the sides, from underneath at the near edge. It turns about the tube's centre, so the hold stays put.
            Vector3 fore = grip - Elbow(shoulder, grip, arm.Side, arm.Swing);
            fore = fore.sqrMagnitude > 1e-8f ? fore.normalized : _seatRot * Vector3.forward;
            float roll = Mathf.Atan2(-Vector3.Dot(fore, _axis), Vector3.Dot(fore, rho)) * Mathf.Rad2Deg;
            roll = 70f + Mathf.Clamp(Mathf.DeltaAngle(70f, roll), -80f, 80f);     // never with the wrist down among the spokes
            arm.Roll = arm.Snap ? roll : Mathf.SmoothDamp(arm.Roll, roll, ref arm.RollVel, 0.08f, Mathf.Infinity, dt);
            float rr = arm.Roll * Mathf.Deg2Rad, rc = Mathf.Cos(rr), rs = Mathf.Sin(rr);
            Vector3 back = _axis * rc + rho * rs;               // out through the back of the hand
            Vector3 reach = rho * rc - _axis * rs;              // wrist towards knuckles; back × reach = tau
            // What is left the palm takes up by lying askew on the rim, as a real hand does; the rest is the wrist's.
            Vector3 flat = fore - back * Vector3.Dot(fore, back);
            float yaw = Mathf.Clamp(Mathf.Atan2(Vector3.Dot(flat, tau), Vector3.Dot(flat, reach)) * Mathf.Rad2Deg, -PalmSlackDeg, PalmSlackDeg);
            arm.Yaw = arm.Snap ? yaw : Mathf.SmoothDamp(arm.Yaw, yaw, ref arm.YawVel, 0.10f, Mathf.Infinity, dt);
            Quaternion rot = Quaternion.LookRotation(reach, back);
            float askew = arm.Yaw;

            if (arm.Blend > 0f && _lever != null)
            {
                // Palm on top of the knob, fingers over its front, in line with the arm.
                float e = Ease(arm.Blend);
                Vector3 knob = _lever.TransformPoint(_knobL);
                Vector3 up = knob - _lever.position;
                up = up.sqrMagnitude > 1e-8f ? up.normalized : _seatUp;
                Vector3 ahead = knob - shoulder;
                ahead -= up * Vector3.Dot(ahead, up);
                ahead = ahead.sqrMagnitude > 1e-8f ? ahead.normalized : _seatRot * Vector3.forward;
                Vector3 onKnob = knob - up * (RimTubeRadius - 0.002f) + ahead * 0.012f;
                grip = Vector3.Lerp(grip, onKnob, e) + _seatUp * (0.05f * Mathf.Sin(e * Mathf.PI));
                rot = Quaternion.Slerp(rot, Quaternion.LookRotation(ahead, up), e);
                askew *= 1f - e;
            }

            Quaternion palmTurn = Quaternion.AngleAxis(askew, Vector3.up);
            arm.Hand.SetPositionAndRotation(grip, rot);
            arm.Palm.localRotation = palmTurn;
            Curl(arm);

            // Arm: shoulder, elbow, wrist. A hold further off than the arm is long draws the shoulder after it (the driver
            // leans into the wheel) rather than pulling the hand off the rim.
            Vector3 wrist = grip + rot * (palmTurn * _wristAt);
            Vector3 span = wrist - shoulder;
            float d = span.magnitude, max = (UpperArm + Forearm) * 0.985f, min = Mathf.Abs(UpperArm - Forearm) + 0.05f;
            if (d > max) shoulder = wrist - span * (max / d);
            else if (d < min) shoulder = d > 1e-4f ? wrist - span * (min / d) : wrist - _seatRot * Vector3.forward * min;

            // Elbow out and down; further out and up if the forearm would otherwise lie through the wheel.
            float swing = ElbowOutDeg, least = float.MaxValue;
            for (int k = 0; k < ElbowTry.Length; k++)
            {
                float tryAt = ElbowOutDeg + ElbowTry[k];
                float cut = Intrusion(Elbow(shoulder, wrist, arm.Side, tryAt), wrist);
                if (cut < least - 1e-4f) { least = cut; swing = tryAt; }
                if (cut <= 0f) break;
            }
            // Thrown about by the cab, the elbows lag: outwards on the outside of a bend, down over a bump.
            swing += Mathf.Clamp(-arm.Side * _accel.x * 1.2f - _accel.y * 0.6f, -10f, 10f);
            arm.Swing = arm.Snap ? swing : Mathf.SmoothDamp(arm.Swing, swing, ref arm.SwingVel, 0.12f, Mathf.Infinity, dt);
            arm.Swing = Mathf.Clamp(arm.Swing, 5f, 130f);           // never inwards, through the driver
            arm.Snap = false;
            Vector3 elbow = Elbow(shoulder, wrist, arm.Side, arm.Swing);
            arm.Upper.SetPositionAndRotation(shoulder, Quaternion.LookRotation(elbow - shoulder, wrist - elbow));
            arm.Fore.SetPositionAndRotation(elbow, Quaternion.LookRotation(wrist - elbow, rot * (palmTurn * Vector3.up)));
        }

        /// <summary>Where the elbow is for a shoulder and a wrist. <paramref name="swing"/>: 0 = hanging straight down, 90 = straight out to the side.</summary>
        private Vector3 Elbow(Vector3 shoulder, Vector3 wrist, float side, float swing)
        {
            float a = UpperArm, b = Forearm;
            Vector3 to = wrist - shoulder;
            float d = to.magnitude;
            if (d < 1e-4f) return shoulder - _seatUp * a;
            Vector3 dir = to / d;
            d = Mathf.Clamp(d, Mathf.Abs(a - b) + 0.02f, (a + b) * 0.999f);
            float along = (a * a - b * b + d * d) / (2f * d);
            float h = Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));
            float sw = swing * Mathf.Deg2Rad;
            Vector3 pole = _seatRot * new Vector3(side * Mathf.Sin(sw), -Mathf.Cos(sw), -0.2f);
            Vector3 perp = pole - dir * Vector3.Dot(pole, dir);
            if (perp.sqrMagnitude < 1e-6f) perp = Vector3.Cross(dir, _seatRot * Vector3.right);
            return shoulder + dir * along + perp.normalized * h;
        }

        /// <summary>How deep the forearm lies in the wheel (m, 0 = clear). The wheel is taken as solid from the rim's top face down.</summary>
        private float Intrusion(Vector3 elbow, Vector3 wrist)
        {
            float worst = 0f, reach = _rimOuter + 0.04f, need = RimTubeRadius + 0.035f;
            for (int k = 1; k <= 3; k++)
            {
                Vector3 p = Vector3.Lerp(wrist, elbow, k / 3f) - _centre;
                float h = Vector3.Dot(p, _axis);
                if ((p - _axis * h).sqrMagnitude < reach * reach) worst = Mathf.Max(worst, need + 0.005f * k - h);
            }
            return worst;
        }

        /// <summary>Close the fingers and thumb by <see cref="Arm.Curl"/> (0 open .. 1 round the rim). Only touched when it changes.</summary>
        private void Curl(Arm arm)
        {
            float g = arm.Curl;
            if (Mathf.Abs(g - arm.CurlSet) < 0.004f) return;
            arm.CurlSet = g;
            for (int i = 0; i < 12; i++)
            {
                float flex = Mathf.Lerp(_open[i], _closed[i], g);       // about the hand's X: towards the palm
                arm.Flex[i].localRotation = i % 3 == 0 ? Quaternion.Euler(flex, arm.Side * Splay[i / 3] * (1f - g), 0f) : Quaternion.Euler(flex, 0f, 0f);
            }
            for (int k = 0; k < 3; k++) arm.Thumb[k].localRotation = Quaternion.Slerp(arm.ThumbOpen[k], arm.ThumbClosed[k], g);
        }

        private void OnDisable()
        {
            if (_root != null) _root.gameObject.SetActive(false);
            _shown = false;
        }

        private void OnDestroy()
        {
            foreach (Object o in _made) if (o != null) Destroy(o);
            if (_root != null) Destroy(_root.gameObject);
        }
    }
}
