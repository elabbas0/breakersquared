using System.Collections.Generic;
using Breaker.Net;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The player's own body: seen when looking down, walking with planted feet, climbing into a cab and out of it,
    /// holding the wheel, and going limp when something knocks it over.
    /// <para><b>How it moves.</b> Nothing is played back. Every frame a plan of the pose is worked out on an unseen
    /// copy of the skeleton: where the hips are, where each foot stands or swings to (a foot on the ground stays where
    /// it was put), the legs and arms solved to reach them, the spine leaning into the walk. The skeleton that is
    /// drawn then follows that plan in two ways. Hips and legs take it exactly, so feet never slide. The spine, head
    /// and arms are bodies on joints with muscles that pull them toward the plan: they overshoot, settle, hang, and
    /// are pushed aside by a door or a truck. Hit hard enough, every muscle lets go and the whole body is a ragdoll
    /// (the eyes go with the head); when it has come to rest it gathers itself and stands.</para>
    /// <para><b>The model.</b> Resources/Characters/driver: a skinned figure in a T pose (arms out along ±X, palms
    /// down, feet pointing +Z), bones named hips, spine, chest, neck, head, clavicle_L/R, upper_arm_L/R,
    /// forearm_L/R, hand_L/R, thigh_L/R, shin_L/R, foot_L/R, toe_L/R, and fingers finger_&lt;thumb|index|middle|ring|
    /// pinky&gt;_&lt;1..3&gt;_L/R. Without the model this does nothing and the game is as it was.</para>
    /// One of these puts itself on the player when a scene loads.
    /// </summary>
    [DefaultExecutionOrder(90)]         // after the wheel hands (75) have placed themselves, before the interface (200)
    public sealed class PlayerBody : MonoBehaviour
    {
        [Tooltip("Spine, head and arms are simulated and pulled toward the pose. Off: they take the pose exactly.")]
        public bool Physical = true;
        [Tooltip("How hard the muscles pull (N·m per radian, for a part of 1 kg·m²) and how much they resist motion.")]
        public Vector2 Muscle = new Vector2(3200f, 140f);
        [Tooltip("Speed of a blow (m/s) that knocks the player down.")]
        public float KnockSpeed = 4.5f;
        [Tooltip("Seconds to climb in or out.")]
        public float ClimbTime = 3.3f;
        [Tooltip("How far behind the eyes the body stands, so that the chest is not in the lens (m).")]
        public float SetBack = 0.10f;

        /// <summary>Getting in or out, or knocked down: the player is not walking or looking about freely.</summary>
        public bool Busy => _climb > 0f || _down;
        public bool Down => _down;
        /// <summary>Lying where it fell and not to get up by itself (unconscious).</summary>
        [System.NonSerialized] public bool HoldDown;

        /// <summary>Go down where standing, and stay down.</summary>
        public void Collapse()
        {
            if (!_built || Remote) return;
            HoldDown = true;
            _climb = 0f;            // whatever it was doing, it is not doing it now
            if (!_down) Fall(Vector3.zero);
        }

        /// <summary>Come round: get up from where the body lies.</summary>
        public void StandUp()
        {
            HoldDown = false;
            if (_built && _down) GetUp();
        }

        /// <summary>A foot came down: where, and how hard (0..1).</summary>
        public event System.Action<Vector3, float> Stepped;

        private static readonly string[] Names =
        {
            "hips", "spine", "chest", "neck", "head", "clavicle_L", "upper_arm_L", "forearm_L", "hand_L", "clavicle_R", "upper_arm_R", "forearm_R", "hand_R",
            "thigh_L", "shin_L", "foot_L", "toe_L", "thigh_R", "shin_R", "foot_R", "toe_R",
        };
        private const int Hips = 0, Spine = 1, Chest = 2, Neck = 3, Head = 4, ClavL = 5, UpArmL = 6, ForeL = 7, HandL = 8, ClavR = 9, UpArmR = 10, ForeR = 11, HandR = 12,
                          ThighL = 13, ShinL = 14, FootL = 15, ToeL = 16, ThighR = 17, ShinR = 18, FootR = 19, ToeR = 20, Count = 21;
        // The parts that are bodies on joints, and what each hangs from.
        private static readonly int[] Soft = { Spine, Chest, Head, UpArmL, ForeL, UpArmR, ForeR }, SoftFrom = { Hips, Spine, Chest, Chest, UpArmL, Chest, UpArmR };
        private static readonly float[] SoftMass = { 9f, 18f, 5f, 2.4f, 1.9f, 2.4f, 1.9f };
        private static readonly int[] Limp = { ThighL, ShinL, ThighR, ShinR }, LimpFrom = { Hips, ThighL, Hips, ThighR };

        /// <summary>This is the body of the other player: it goes where the session says they are, and is always seen whole.</summary>
        /// <summary>The right hand has something in it (the phone): the arm reaches for <see cref="HoldWrist"/>, elbow towards <see cref="HoldElbow"/>, instead of the wheel or hanging.</summary>
        [System.NonSerialized] public bool Holding;
        [System.NonSerialized] public Vector3 HoldWrist, HoldElbow;
        /// <summary>How the hand that holds is turned: forward along the fingers, up out of the back of the hand.</summary>
        [System.NonSerialized] public Quaternion HoldTurn = Quaternion.identity;

        /// <summary>What is held, as a box: its frame and half its size in that frame. The fingers close until they touch it.</summary>
        [System.NonSerialized] public Transform HoldThing;
        [System.NonSerialized] public Vector3 HoldHalf;
        /// <summary>0..1: how much of a walk there is. And where in the stride it is (0..1, two steps).</summary>
        public float Gait => Mathf.Clamp01(_speed / 1.5f);
        public float StepPhase => _phase;
        /// <summary>How far the right shoulder is from where it would be standing still (the walk's bob and sway, the hips' drop): what a hand holding something up rides on.</summary>
        /// <summary>Which way the hips and chest face (degrees): the seat's way when seated, trailing the eyes on foot.</summary>
        public float BodyYaw => _rootYaw;
        public Vector3 ShoulderSway => _show[UpArmR] != null ? _show[UpArmR].position - (_rootPos + Quaternion.Euler(0f, _rootYaw, 0f) * _restAt[UpArmR]) : Vector3.zero;

        /// <summary>
        /// Put the holding arm onto the held thing now. Whoever holds something up calls this after moving it for
        /// the frame: solved any earlier, the hand is a frame behind the thing and they come apart on the move.
        /// </summary>
        public void SolveHold()
        {
            if (!Holding || _down || _show[UpArmR] == null || _show[ForeR] == null || _show[HandR] == null) return;
            HoldArm();
        }

        private void HoldArm()
        {
            Reach(_show[UpArmR], _show[ForeR], _show[HandR], HoldWrist, HoldElbow);
            Quaternion want = HoldTurn * Quaternion.Inverse(Quaternion.LookRotation(Vector3.right, Vector3.up)) * _restWorld[HandR];
            // As at the wheel: the forearm does the turning over, the wrist what is left.
            Vector3 along = (_show[HandR].position - _show[ForeR].position).normalized;
            Quaternion off = want * Quaternion.Inverse(_show[HandR].rotation);
            float roll = Mathf.Clamp(Mathf.DeltaAngle(0f, 2f * Mathf.Atan2(Vector3.Dot(new Vector3(off.x, off.y, off.z), along), off.w) * Mathf.Rad2Deg), -110f, 110f);
            _show[ForeR].rotation = Quaternion.AngleAxis(roll * 0.8f, along) * _show[ForeR].rotation;
            _show[HandR].rotation = Quaternion.RotateTowards(_show[HandR].rotation, want, 90f);
            // The reach was to where the wrist was before the forearm turned: put the wrist back on its mark.
            Reach(_show[UpArmR], _show[ForeR], _show[HandR], HoldWrist, HoldElbow);
            _show[HandR].rotation = Quaternion.RotateTowards(_show[HandR].rotation, want, 90f);
            _lastHold = _show[HandR].position;
            Wrap(1, HoldThing, HoldHalf);
        }

        private static readonly float[] FingerMost = { 30f, 100f, 80f }, ThumbMost = { 34f, 46f, 55f };

        /// <summary>Close a hand (0 left, 1 right) on a box: each finger from the knuckle out, each joint until what is beyond it touches.</summary>
        private void Wrap(int side, Transform thing, Vector3 halfSize, float knuckleMost = 30f)
        {
            Transform[] bones = _fingersShow[side];
            if (bones == null || bones.Length < 15) return;
            bool box = thing != null;
            float thick = box ? 0.0085f / Mathf.Max(0.01f, thing.lossyScale.x) : 0f;
            for (int f = 0; f < 5; f++)
            {
                float[] most = f == 0 ? ThumbMost : FingerMost;
                float first = f == 0 ? most[0] : knuckleMost;
                for (int j = 0; j < 3; j++) bones[f * 3 + j].localRotation = _fingersRest[side][f * 3 + j];
                for (int j = 0; j < 3; j++)
                {
                    int i = f * 3 + j;
                    float kept = 0f;
                    if (!box) kept = most[j] * 0.6f;
                    else
                        for (float angle = 5f; angle <= (j == 0 ? first : most[j]); angle += 5f)
                        {
                            bones[i].localRotation = _fingersRest[side][i] * Quaternion.AngleAxis(angle, _fingerAxis[side][i]);
                            if (Touches(bones, f, j, thick, thing, halfSize)) break;
                            kept = angle;
                        }
                    bones[i].localRotation = _fingersRest[side][i] * Quaternion.AngleAxis(kept, _fingerAxis[side][i]);
                }
            }
        }

        /// <summary>Is any part of finger <paramref name="f"/> beyond joint <paramref name="from"/> inside the held box (grown by the finger's own thickness)?</summary>
        private bool Touches(Transform[] bones, int f, int from, float thick, Transform thing, Vector3 halfSize)
        {
            Vector3 half = halfSize + Vector3.one * thick;
            for (int j = from; j < 3; j++)
            {
                Vector3 a = bones[f * 3 + j].position;
                Vector3 b = j < 2 ? bones[f * 3 + j + 1].position : a + (a - bones[f * 3 + 1].position).normalized * (0.022f * _scale);
                for (int s = 1; s <= 4; s++)
                {
                    Vector3 p = thing.InverseTransformPoint(Vector3.Lerp(a, b, s / 4f));
                    if (Mathf.Abs(p.x) < half.x && Mathf.Abs(p.y) < half.y && Mathf.Abs(p.z) < half.z) return true;
                }
            }
            return false;
        }

        [System.NonSerialized] public bool Remote;
        [System.NonSerialized] public Vector3 RemoteFeet;
        [System.NonSerialized] public float RemoteYaw;
        [System.NonSerialized] public NetVehicle RemoteVehicle;
        [System.NonSerialized] public int RemoteSeat;
        private NetVehicle _remoteWas;
        private int _remoteSeatWas;

        private float Facing => Remote ? RemoteYaw : _rig.Yaw;
        private bool Sitting => Remote ? RemoteVehicle != null && RemoteVehicle.Seat(RemoteSeat) != null : _rig.Seated || _rig.Perched;
        /// <summary>Sitting somewhere that is not a vehicle (a bench).</summary>
        private bool OnBench => !Remote && _rig.Perched;
        private Transform SeatNow => OnBench ? _rig.Perch : Who.Seat(WhichSeat);
        /// <summary>How the look is turned from the way the hips face (the head and chest take it up).</summary>
        private float _look;
        private NetVehicle Who => Remote ? RemoteVehicle : _rig.Current;
        private int WhichSeat => Remote ? RemoteSeat : _rig.CurrentSeat;
        private bool AtWheel => Sitting && !OnBench && WhichSeat == 0;
        private bool SeenFromOutside => Remote || _rig.Orbit || _rig.DevCamOn;
        private float EyeUp => Remote ? 1.68f : _rig.EyeHeight;
        private Vector3 Feet => Remote ? RemoteFeet : transform.position;

        private PlayerRig _rig;
        private CharacterController _capsule;
        private Transform _showRoot, _planRoot;
        private readonly Transform[] _show = new Transform[Count], _plan = new Transform[Count];
        private readonly Quaternion[] _restLocal = new Quaternion[Count], _restWorld = new Quaternion[Count];
        private readonly Vector3[] _restAt = new Vector3[Count];
        private Vector3 _hipsRestLocal;
        private readonly Rigidbody[] _rb = new Rigidbody[Count];
        private readonly ConfigurableJoint[] _joint = new ConfigurableJoint[Count];
        private readonly Quaternion[] _jointStart = new Quaternion[Count];
        private readonly List<Collider> _own = new List<Collider>();
        private Transform[][] _fingersShow = new Transform[2][];
        private readonly float[] _palmLen = { 0.09f, 0.09f };
        private readonly Transform[] _rimBox = new Transform[2];
        private Quaternion[][] _fingersRest = new Quaternion[2][];
        private Vector3[][] _fingerAxis = new Vector3[2][];
        private float _hipHeight, _legUp, _legLow, _ankle, _eyeAboveHips, _scale = 1f;
        private bool _built, _soft, _down, _headGone, _solid = true, _solidSoft = true;
        // The head is taken out of the player\x27s own view by skinning it to a speck; a second, unseen copy of the mesh keeps its shadow.
        private readonly List<SkinnedMeshRenderer> _skins = new List<SkinnedMeshRenderer>(), _shadows = new List<SkinnedMeshRenderer>();
        private readonly List<Transform[]> _bonesWhole = new List<Transform[]>(), _bonesHeadless = new List<Transform[]>();
        private Transform _speck;
        private static readonly Collider[] Near = new Collider[12];

        // Walking.
        private readonly Vector3[] _footAt = new Vector3[2], _footFrom = new Vector3[2], _footTo = new Vector3[2];
        private readonly float[] _swing = { -1f, -1f }, _footYaw = new float[2], _footYawFrom = new float[2];
        private float _phase, _idleStep, _speed, _lean, _breath;
        private Vector3 _lastRoot, _vel, _rootPos;
        private float _rootYaw;

        // Life: the lean on a spring, the weight moving now and then, the hand coming off what it held, fingers drumming.
        private Lively.Spring _leanSpring;
        private Lively.Spring3 _shift;
        private Vector3 _shiftTo, _lastHold;
        private float _shiftIn = 3f, _letGo, _drumIn = 8f, _drum = -1f;
        private const float LetGo = 0.38f;
        private float _benchFloor;
        private bool _flatGround;
        private static readonly Lively.Feel LeanFeel = new Lively.Feel(2.2f, 0.45f, -0.4f), ShiftFeel = new Lively.Feel(0.7f, 0.6f, 0f);
        private static readonly RaycastHit[] Hits = new RaycastHit[8];

        // Climbing in and out.
        private float _climb;               // seconds left
        private bool _climbIn;
        private NetVehicle _truck;
        private int _seat;
        private Vector3 _climbFoot;         // where the player stood, or will stand
        private float _climbYaw;
        private bool _doorOpened, _doorShut;

        // Down.
        private float _downFor, _stillFor, _rise;
        private readonly Quaternion[] _fallen = new Quaternion[Count];
        private Vector3 _fallenHips;
        private Quaternion _fallenHipsRot;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            AddToPlayers();
        }

        private static void OnSceneLoaded(Scene scene, LoadSceneMode mode) => AddToPlayers();

        private static void AddToPlayers()
        {
            foreach (PlayerRig p in FindObjectsByType<PlayerRig>(FindObjectsSortMode.None))
                if (p.GetComponent<PlayerBody>() == null) p.gameObject.AddComponent<PlayerBody>();
        }

        // ------------------------------------------------------------------ building

        private static Transform Named(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        private bool Build()
        {
            _rig = GetComponent<PlayerRig>();
            _capsule = GetComponent<CharacterController>();
            GameObject model = Resources.Load<GameObject>("Characters/driver");
            if ((_rig == null && !Remote) || model == null) { enabled = false; return false; }

            _showRoot = Instantiate(model).transform;
            _showRoot.name = "PlayerBody";
            _planRoot = Instantiate(model).transform;
            _planRoot.name = "PlayerBodyPlan";
            _planRoot.gameObject.hideFlags = HideFlags.HideInHierarchy;
            foreach (Renderer r in _planRoot.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            foreach (Animator a in _showRoot.GetComponentsInChildren<Animator>(true)) a.enabled = false;
            foreach (Animator a in _planRoot.GetComponentsInChildren<Animator>(true)) a.enabled = false;
            foreach (SkinnedMeshRenderer smr in _showRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true)) { smr.updateWhenOffscreen = true; _skins.Add(smr); Weather(smr); }
            _showRoot.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _planRoot.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            _scale = _planRoot.lossyScale.y;

            for (int i = 0; i < Count; i++)
            {
                _show[i] = Named(_showRoot, Names[i]);
                _plan[i] = Named(_planRoot, Names[i]);
                bool optional = i == Neck || i == ClavL || i == ClavR || i == ToeL || i == ToeR;
                if (_plan[i] == null && !optional)
                {
                    Debug.LogWarning($"[body] the player model has no bone called '{Names[i]}': no body is drawn.");
                    Destroy(_showRoot.gameObject); Destroy(_planRoot.gameObject);
                    enabled = false;
                    return false;
                }
                if (_plan[i] == null) continue;
                _restLocal[i] = _plan[i].localRotation;
                _restWorld[i] = _plan[i].rotation;
                _restAt[i] = _plan[i].position;
            }
            _hipsRestLocal = _plan[Hips].localPosition;
            _legUp = Vector3.Distance(_restAt[ThighL], _restAt[ShinL]);
            _legLow = Vector3.Distance(_restAt[ShinL], _restAt[FootL]);
            _ankle = _restAt[FootL].y;
            _hipHeight = _restAt[Hips].y;
            _eyeAboveHips = _restAt[Head].y + 0.09f * _scale - _restAt[Hips].y;

            // Fingers: each bone curls about the line across the hand (T pose: fingers along ±X, back of the hand up).
            string[] digits = { "thumb", "index", "middle", "ring", "pinky" };
            for (int side = 0; side < 2; side++)
            {
                var bones = new List<Transform>();
                var axes = new List<Vector3>();
                Vector3 along = side == 0 ? Vector3.left : Vector3.right;
                foreach (string d in digits)
                    for (int k = 1; k <= 3; k++)
                    {
                        Transform b = Named(_showRoot, $"finger_{d}_{k}_{(side == 0 ? "L" : "R")}");
                        if (b == null) continue;
                        bones.Add(b);
                        Vector3 curl = d == "thumb" ? Vector3.Cross(Vector3.forward, along) * 0.6f + Vector3.Cross(Vector3.up, along) * 0.4f : Vector3.Cross(Vector3.up, along);
                        axes.Add(b.InverseTransformDirection(curl.normalized));
                    }
                _fingersShow[side] = bones.ToArray();
                _fingerAxis[side] = axes.ToArray();
                _fingersRest[side] = new Quaternion[bones.Count];
                for (int i = 0; i < bones.Count; i++) _fingersRest[side][i] = bones[i].localRotation;
                if (bones.Count >= 9) _palmLen[side] = Vector3.Distance(_show[side == 0 ? HandL : HandR].position, bones[6].position);
            }

            // For the player\x27s own eyes: the same mesh with the head bone swapped for a speck beside it, and the whole
            // mesh again drawing nothing but its shadow.
            _speck = new GameObject("head_speck").transform;
            _speck.SetParent(_show[Head].parent, false);
            _speck.localScale = Vector3.one * 0.0005f;
            foreach (SkinnedMeshRenderer smr in _skins)
            {
                Transform[] whole = smr.bones, headless = (Transform[])whole.Clone();
                for (int b = 0; b < headless.Length; b++) if (headless[b] == _show[Head]) headless[b] = _speck;
                _bonesWhole.Add(whole);
                _bonesHeadless.Add(headless);
                var go = new GameObject(smr.name + "_shadow");
                go.transform.SetParent(smr.transform.parent, false);
                go.transform.localPosition = smr.transform.localPosition;
                go.transform.localRotation = smr.transform.localRotation;
                go.transform.localScale = smr.transform.localScale;
                var shadow = go.AddComponent<SkinnedMeshRenderer>();
                shadow.sharedMesh = smr.sharedMesh;
                shadow.sharedMaterials = smr.sharedMaterials;
                shadow.bones = whole;
                shadow.rootBone = smr.rootBone;
                shadow.localBounds = smr.localBounds;
                shadow.updateWhenOffscreen = true;
                shadow.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                shadow.enabled = false;
                _shadows.Add(shadow);
            }
            BuildBodies();
            gameObject.AddComponent<PlayerFootsteps>().Bind(this);
            _rootPos = Feet;
            _rootYaw = Facing;
            _lastRoot = _rootPos;
            for (int f = 0; f < 2; f++) { _footAt[f] = Home(f); _footYaw[f] = _rootYaw; }
            _built = true;
            return true;
        }

        /// <summary>A body and a joint for each simulated part. Legs get them too but sleep as followers until the player is knocked down.</summary>
        private void BuildBodies()
        {
            void Body(int bone, int from, float mass, float radius, int toward)
            {
                Transform t = _show[bone];
                Rigidbody rb = t.gameObject.AddComponent<Rigidbody>();
                rb.mass = mass;
                rb.useGravity = false;          // held up by the plan while standing; gravity takes it only when it is knocked down
                rb.linearDamping = 0.3f;
                rb.angularDamping = 2.5f;
                rb.solverIterations = 14;
                rb.maxAngularVelocity = 30f;
                rb.isKinematic = true;
                _rb[bone] = rb;
                // A capsule from this joint to the next.
                Vector3 end = toward >= 0 && _show[toward] != null ? t.InverseTransformPoint(_show[toward].position) : t.InverseTransformDirection(Vector3.up) * (0.16f * _scale / Mathf.Max(1e-4f, t.lossyScale.y));
                var cap = t.gameObject.AddComponent<CapsuleCollider>();
                float len = end.magnitude, s = Mathf.Max(1e-4f, t.lossyScale.y);
                cap.direction = Mathf.Abs(end.x) > Mathf.Abs(end.y) ? (Mathf.Abs(end.x) > Mathf.Abs(end.z) ? 0 : 2) : (Mathf.Abs(end.y) > Mathf.Abs(end.z) ? 1 : 2);
                cap.center = end * 0.5f;
                cap.radius = radius * _scale / s;
                cap.height = len + cap.radius * 1.2f;
                _own.Add(cap);
                if (from < 0) return;
                ConfigurableJoint j = t.gameObject.AddComponent<ConfigurableJoint>();
                j.connectedBody = _rb[from];
                j.anchor = Vector3.zero;
                j.axis = Vector3.right;
                j.secondaryAxis = Vector3.up;
                j.xMotion = j.yMotion = j.zMotion = ConfigurableJointMotion.Locked;
                j.angularXMotion = j.angularYMotion = j.angularZMotion = ConfigurableJointMotion.Free;
                j.rotationDriveMode = RotationDriveMode.Slerp;
                j.enableCollision = false;
                j.enablePreprocessing = false;
                _joint[bone] = j;
                _jointStart[bone] = Quaternion.Inverse(_show[from].rotation) * t.rotation;
            }
            Body(Hips, -1, 14f, 0.13f, Spine);
            Body(Spine, Hips, SoftMass[0], 0.13f, Chest);
            Body(Chest, Spine, SoftMass[1], 0.15f, _show[Neck] != null ? Neck : Head);
            Body(Head, Chest, SoftMass[2], 0.10f, -1);
            Body(UpArmL, Chest, SoftMass[3], 0.05f, ForeL);
            Body(ForeL, UpArmL, SoftMass[4], 0.042f, HandL);
            Body(UpArmR, Chest, SoftMass[5], 0.05f, ForeR);
            Body(ForeR, UpArmR, SoftMass[6], 0.042f, HandR);
            Body(ThighL, Hips, 8f, 0.075f, ShinL);
            Body(ShinL, ThighL, 4.5f, 0.055f, FootL);
            Body(ThighR, Hips, 8f, 0.075f, ShinR);
            Body(ShinR, ThighR, 4.5f, 0.055f, FootR);
            // The body does not fight itself, or the capsule the player is moved about in.
            for (int a = 0; a < _own.Count; a++)
            {
                for (int b = a + 1; b < _own.Count; b++) Physics.IgnoreCollision(_own[a], _own[b], true);
                if (_capsule != null) Physics.IgnoreCollision(_own[a], _capsule, true);
            }
            var knock = _show[Chest].gameObject.AddComponent<KnockSensor>();
            knock.Body = this;
        }

        private sealed class KnockSensor : MonoBehaviour
        {
            public PlayerBody Body;
            private void OnCollisionEnter(Collision c)
            {
                if (Body != null && c.rigidbody != null && c.rigidbody.mass > 300f) Body.Hit(c.relativeVelocity);
            }
        }

        private void Hit(Vector3 relative)
        {
            if (Remote || _down || _climb > 0f || Sitting || relative.magnitude < KnockSpeed) return;
            Fall(-relative * 0.6f);
        }

        // ------------------------------------------------------------------ small tools

        private bool Mine(Collider c) => c != null && (c.transform.IsChildOf(_showRoot) || c.transform == transform);

        /// <summary>The ground under a point (not the player's own body, not a trigger).</summary>
        private Vector3 Ground(Vector3 p)
        {
            // Getting up from a bench the feet are on the hut floor, never on the bench or the table they are next to.
            if (_flatGround) return new Vector3(p.x, _benchFloor, p.z);
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 0.7f, Vector3.down, Hits, 2.2f, ~(1 << 2), QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            Vector3 at = new Vector3(p.x, _rootPos.y, p.z);
            for (int i = 0; i < n; i++)
            {
                if (Mine(Hits[i].collider) || Hits[i].distance >= best) continue;
                best = Hits[i].distance;
                at = Hits[i].point;
            }
            return at;
        }

        private Vector3 Home(int foot)
        {
            Quaternion yaw = Quaternion.Euler(0f, _rootYaw, 0f);
            return Ground(_rootPos + yaw * new Vector3((foot == 0 ? -1f : 1f) * 0.105f * _scale, 0f, 0f));
        }

        /// <summary>Turn a bone so that what pointed along <paramref name="restAim"/> and <paramref name="restUp"/> in the T pose points along aim and up now.</summary>
        private void Aim(int bone, Vector3 restAim, Vector3 restUp, Vector3 aim, Vector3 up)
        {
            if (_plan[bone] == null || aim.sqrMagnitude < 1e-8f) return;
            _plan[bone].rotation = Quaternion.LookRotation(aim, up) * Quaternion.Inverse(Quaternion.LookRotation(restAim, restUp)) * _restWorld[bone];
        }

        /// <summary>Bend a two-bone limb so its end reaches the target, the middle joint going toward the hint.</summary>
        private static void Reach(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 hint)
        {
            Vector3 root = upper.position;
            float la = Vector3.Distance(root, lower.position), lb = Vector3.Distance(lower.position, end.position);
            Vector3 to = target - root;
            float dist = Mathf.Clamp(to.magnitude, Mathf.Abs(la - lb) + 0.01f, la + lb - 0.005f);
            Vector3 dir = to.sqrMagnitude > 1e-8f ? to.normalized : Vector3.down;
            float cos = Mathf.Clamp((la * la + dist * dist - lb * lb) / (2f * la * dist), -1f, 1f), sin = Mathf.Sqrt(1f - cos * cos);
            Vector3 side = hint - dir * Vector3.Dot(hint, dir);
            side = side.sqrMagnitude > 1e-6f ? side.normalized : Vector3.Cross(dir, Vector3.right).normalized;
            Vector3 mid = root + dir * (la * cos) + side * (la * sin);
            upper.rotation = Quaternion.FromToRotation(lower.position - root, mid - root) * upper.rotation;
            lower.rotation = Quaternion.FromToRotation(end.position - lower.position, root + dir * dist - lower.position) * lower.rotation;
        }

        /// <summary>
        /// Skin as it comes with the model is pale and has a sheen: under a lamp or a cold sky the hands in front of
        /// the eyes went white, like gloves. A driver who works outdoors: darker, redder, and matt.
        /// </summary>
        private static void Weather(SkinnedMeshRenderer smr)
        {
            Material[] mats = smr.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                string n = mats[i].name.ToLowerInvariant();
                bool skin = n.Contains("skin"), nail = n.Contains("nail");
                if (!skin && !nail) continue;
                var m = new Material(mats[i]) { name = mats[i].name, hideFlags = HideFlags.HideAndDontSave };
                Color c = (skin ? new Color(0.36f, 0.195f, 0.125f) : new Color(0.44f, 0.27f, 0.21f)).gamma;
                m.SetColor("_BaseColor", c);
                m.SetColor("_Color", c);
                m.SetFloat("_Smoothness", skin ? 0.22f : 0.4f);
                m.SetFloat("_Glossiness", skin ? 0.22f : 0.4f);
                mats[i] = m;
            }
            smr.sharedMaterials = mats;
        }

        private static float Ease(float t) => Lively.MinJerk(t);
        private static float Span(float a, float b, float t) => Ease(Mathf.InverseLerp(a, b, t));

        // ------------------------------------------------------------------ getting in and out

        private static Vector3 DoorStand(NetVehicle v, int seat)
        {
            Transform s = v.Seat(seat);
            return s.position + v.transform.right * ((seat == 0 ? -1f : 1f) * 1.25f);
        }

        /// <summary>The seat has changed hands: climb in from where the player stands, or out to where they will stand.</summary>
        public void SeatChanged(NetVehicle truck, int seat, bool enter, Vector3 footOutside, float yawOutside)
        {
            if (!_built || _down) return;
            _truck = truck;
            _seat = seat;
            _climbIn = enter;
            _climb = ClimbTime;
            _climbFoot = footOutside;
            _climbYaw = yawOutside;
            _doorOpened = _doorShut = false;
            SetSoft(false);
        }

        /// <summary>Where the body's own eyes are now, in its head (standing, seated or lying), or false before it is built.</summary>
        public bool HeadEye(out Vector3 at)
        {
            at = Vector3.zero;
            if (!_built) return false;
            Transform head = _show[Head];
            at = head.position + head.rotation * Quaternion.Inverse(_restWorld[Head]) * new Vector3(0f, 0.09f * _scale, 0.08f * _scale);
            return true;
        }

        /// <summary>Where the eyes are while climbing or lying on the ground. False when the player's own eyes (on foot, or in the seat) are the ones to use.</summary>
        public bool Eye(float eyeHeight, out Vector3 at, out Quaternion facing)
        {
            at = Vector3.zero; facing = Quaternion.identity;
            if (!_built) return false;
            if (_down || _rise > 0f)
            {
                Transform head = _show[Head];
                Vector3 eye = head.position + head.rotation * Quaternion.Inverse(_restWorld[Head]) * new Vector3(0f, 0.09f * _scale, 0.08f * _scale);
                Quaternion look = head.rotation * Quaternion.Inverse(_restWorld[Head]);
                float back = _down ? 0f : 1f - _rise / 1.1f;        // coming back to the player's own eyes as they stand
                at = Vector3.Lerp(eye, transform.position + Vector3.up * eyeHeight, Ease(back));
                facing = Quaternion.Slerp(look, Quaternion.Euler(0f, Facing, 0f), Ease(back));
                return true;
            }
            if (_climb <= 0f || _truck == null) return false;
            ClimbPath(eyeHeight, out at, out facing, out _);
            return true;
        }

        /// <summary>The climb as a path for the eyes: across the yard to the door, up, and round into the seat (or the same backwards).</summary>
        private void ClimbPath(float eyeHeight, out Vector3 eye, out Quaternion facing, out float seated)
        {
            float t = 1f - _climb / Mathf.Max(0.1f, ClimbTime);
            float s = _climbIn ? t : 1f - t;                 // 0 standing outside .. 1 in the seat
            Transform seat = _truck.Seat(_seat);
            Vector3 stand = DoorStand(_truck, _seat), outside = _climbFoot;
            int mask = _truck.Vehicle != null ? (int)_truck.Vehicle.GroundMask : ~(1 << 2);
            stand = Physics.Raycast(stand + Vector3.up * 1f, Vector3.down, out RaycastHit under, 8f, mask, QueryTriggerInteraction.Ignore) ? under.point : new Vector3(stand.x, outside.y, stand.z);
            float walk = Mathf.Clamp(Vector3.Distance(new Vector3(outside.x, 0f, outside.z), new Vector3(stand.x, 0f, stand.z)) / 4f, 0.12f, 0.45f);
            float a = Span(0f, walk, s), b = Span(walk, 1f, s);
            Vector3 low = Vector3.Lerp(outside, stand, a) + Vector3.up * eyeHeight;
            // Up first, then in: the head clears the door frame before it goes through it.
            // One unbroken movement: rising all the way, and going in from a little after it starts, so the head neither
            // shoots up beside the door nor ducks through it.
            float rise = Span(0f, 0.85f, b), goIn = Span(0.2f, 1f, b);
            eye = new Vector3(Mathf.Lerp(low.x, seat.position.x, goIn), Mathf.Lerp(low.y, seat.position.y, rise), Mathf.Lerp(low.z, seat.position.z, goIn));
            // Facing the way they stood (or will stand) out in the yard, turning to face the cab as they reach the door.
            Vector3 intoCab = _truck.transform.right * (_seat == 0 ? 1f : -1f);
            intoCab.y = 0f;
            Quaternion atDoor = Quaternion.LookRotation(intoCab.normalized, Vector3.up);
            Quaternion ground = Quaternion.Slerp(Quaternion.Euler(0f, _climbYaw, 0f), atDoor, Span(0.2f, 1f, a));
            facing = Quaternion.Slerp(ground, seat.rotation, Span(0.25f, 0.95f, b));
            seated = b;

            // The door is worked on the way: open before going up, shut once in (or once out).
            var parts = _truck.GetComponent<VehicleParts>();
            VehicleParts.Part door = parts != null ? parts.DoorOfSeat(_seat) : null;
            if (door == null) return;
            if (!_doorOpened && t > (_climbIn ? walk * 0.7f : 0.02f)) { _doorOpened = true; parts.Set(door, true); }
            if (!_doorShut && t > 0.86f) { _doorShut = true; parts.Set(door, false); }
        }

        // ------------------------------------------------------------------ knocked down

        /// <summary>
        /// Which of the body\x27s shapes can touch the world. Hips and legs are moved by the plan, not by forces: a shape
        /// like that shoves anything it meets with no limit (it will throw a truck), so they are solid only for a body
        /// that has been knocked down. The simulated upper body is solid while it is simulated: on foot, never in a cab.
        /// </summary>
        private void Solid(bool upper, bool all)
        {
            if (upper == _solidSoft && all == _solid) return;
            _solidSoft = upper;
            _solid = all;
            foreach (Collider c in _own)
            {
                bool soft = false;
                for (int k = 0; k < Soft.Length; k++) if (c.transform == _show[Soft[k]]) soft = true;
                c.enabled = all || (soft && upper);
            }
        }

        private void SetSoft(bool soft)
        {
            Solid(soft, false);
            if (_soft == soft) return;
            _soft = soft;
            for (int k = 0; k < Soft.Length; k++)
            {
                Rigidbody rb = _rb[Soft[k]];
                rb.isKinematic = !soft;
                if (soft) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
            }
        }

        private void Fall(Vector3 push)
        {
            _down = true;
            Solid(true, true);
            _downFor = 0f;
            _stillFor = 0f;
            _soft = true;
            if (_capsule != null) _capsule.enabled = false;
            for (int i = 0; i < Count; i++)
            {
                if (_rb[i] == null) continue;
                _rb[i].isKinematic = false;
                _rb[i].useGravity = true;
                _rb[i].linearVelocity = _vel + push * (i == Hips || i == Chest ? 1f : 0.6f);
                if (_joint[i] != null) _joint[i].slerpDrive = new JointDrive { positionSpring = 12f, positionDamper = 3f, maximumForce = float.MaxValue };
            }
        }

        private void GetUp()
        {
            _down = false;
            _rise = 1.1f;
            for (int i = 0; i < Count; i++)
            {
                if (_show[i] != null) _fallen[i] = _show[i].localRotation;
                if (_rb[i] != null) { _rb[i].isKinematic = true; _rb[i].useGravity = false; }
            }
            Solid(false, false);
            _fallenHips = _show[Hips].position;
            _fallenHipsRot = _show[Hips].rotation;
            _soft = false;
            Vector3 feet = Ground(_show[Hips].position);
            _rig.Teleport(feet + Vector3.up * 0.05f, Facing);
            if (_capsule != null) _capsule.enabled = true;
            _rootPos = feet;
            _lastRoot = feet;
            for (int f = 0; f < 2; f++) { _footAt[f] = Home(f); _swing[f] = -1f; }
        }

        // ------------------------------------------------------------------ every frame

        private void FixedUpdate()
        {
            if (!_built || _down) return;
            // Something heavy coming at the player fast enough takes them off their feet. (The capsule the player walks
            // about in stops a truck dead, so this is looked for a little way out from it.)
            if (!Remote && !Sitting && _climb <= 0f && _rise <= 0f)
            {
                Vector3 chest = _show[Chest].position;
                int n = Physics.OverlapSphereNonAlloc(chest, 0.75f * _scale, Near, ~(1 << 2), QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    Rigidbody other = Near[i].attachedRigidbody;
                    if (other == null || other.isKinematic || other.mass < 300f || Mine(Near[i])) continue;
                    Vector3 v = other.GetPointVelocity(chest) - _vel;
                    Vector3 from = chest - Near[i].ClosestPoint(chest);
                    if (v.magnitude < KnockSpeed || Vector3.Dot(v, from) <= 0f) continue;
                    Fall(v * 0.8f + Vector3.up * 1.2f);
                    if (PlayerCondition.Instance != null) PlayerCondition.Instance.Struck(v.magnitude);
                    return;
                }
            }
            if (!_soft) return;
            // The muscles: each simulated part is pulled toward where the plan has it, relative to the part it hangs from.
            for (int k = 0; k < Soft.Length; k++)
            {
                int bone = Soft[k], from = SoftFrom[k];
                ConfigurableJoint j = _joint[bone];
                Quaternion want = Quaternion.Inverse(_plan[from].rotation) * _plan[bone].rotation;
                j.targetRotation = Quaternion.Inverse(want) * _jointStart[bone];
                float strength = SoftMass[k] * 0.06f;
                j.slerpDrive = new JointDrive { positionSpring = Muscle.x * strength, positionDamper = Muscle.y * strength, maximumForce = float.MaxValue };
            }
        }

        private void LateUpdate()
        {
            if (!_built && !Build()) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            _breath += dt;

            if (_down)
            {
                _downFor += dt;
                _stillFor = _rb[Hips].linearVelocity.magnitude < 0.35f ? _stillFor + dt : 0f;
                transform.position = _show[Hips].position;         // the player is where the body has been thrown
                if (!HoldDown && (_stillFor > 1.3f || _downFor > 7f)) GetUp();
                ShowHead();
                return;
            }

            if (Remote && (RemoteVehicle != _remoteWas || RemoteSeat != _remoteSeatWas))
            {
                // The other player has got in or out: their body climbs, as this one does.
                NetVehicle through = RemoteVehicle != null ? RemoteVehicle : _remoteWas;
                int seatUsed = RemoteVehicle != null ? RemoteSeat : _remoteSeatWas;
                if (through != null && through.Seat(seatUsed) != null) SeatChanged(through, seatUsed, RemoteVehicle != null, RemoteFeet, RemoteYaw);
                _remoteWas = RemoteVehicle;
                _remoteSeatWas = RemoteSeat;
            }
            bool seated = Sitting, climbing = _climb > 0f && _truck != null;
            if (climbing) _climb -= dt;
            Plan(dt, seated, climbing);

            // Whoever is at the wheel holds it with these arms.
            WheelHands hands = seated && AtWheel && Who != null ? Who.GetComponent<WheelHands>() : null;
            if (hands != null) { hands.Unseen = true; hands.HeldFrame = Time.frameCount; }

            bool soft = Physical && !seated && !climbing && _rise <= 0f;
            SetSoft(soft);
            Show(dt, hands, seated && !climbing);
            ShowHead();
        }

        /// <summary>In the player's own eyes there is no head in the way (its shadow stays); from outside there is.</summary>
        private void ShowHead()
        {
            _speck.localPosition = _show[Head].localPosition;
            bool own = !SeenFromOutside;
            if (own == _headGone) return;
            _headGone = own;
            for (int i = 0; i < _skins.Count; i++)
            {
                _skins[i].bones = own ? _bonesHeadless[i] : _bonesWhole[i];
                _skins[i].shadowCastingMode = own ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
                _shadows[i].enabled = own;
            }
        }

        /// <summary>Work out the pose on the unseen skeleton.</summary>
        private void Plan(float dt, bool seated, bool climbing)
        {
            for (int i = 0; i < Count; i++) if (_plan[i] != null) _plan[i].localRotation = _restLocal[i];
            _plan[Hips].localPosition = _hipsRestLocal;
            _letGo = Holding ? LetGo : Mathf.Max(0f, _letGo - dt);

            float sit = seated ? 1f : 0f;
            Vector3 eye = Feet + Vector3.up * EyeUp;
            Quaternion facing = Quaternion.Euler(0f, Facing, 0f);
            if (climbing) ClimbPath(EyeUp, out eye, out facing, out sit);
            else if (seated) { Transform seat = SeatNow; eye = seat.position; facing = seat.rotation; }
            // On the bench the seat stays where it is while the eyes may be on their way up out of it (getting up).
            Vector3 seatEye = eye;
            float riseLean = 0f, push = 0f;
            if (OnBench) { eye = _rig.BenchEye; sit = _rig.BenchSit; riseLean = _rig.RiseLean; push = _rig.RisePush; }
            _flatGround = OnBench;
            if (OnBench) _benchFloor = seatEye.y - _rig.PerchHeight;

            Vector3 flatFwd = facing * Vector3.forward;
            flatFwd.y = 0f;
            float yaw = flatFwd.sqrMagnitude > 1e-4f ? Mathf.Atan2(flatFwd.x, flatFwd.z) * Mathf.Rad2Deg : _rootYaw;
            // The eyes lead and the hips follow: at their own pace standing still, quicker on the move, and pulled
            // along once the twist is more than a body takes. In a seat there is nothing to follow with.
            if (seated || climbing || _down) { _rootYaw = yaw; _look = 0f; }
            else
            {
                float behind = Mathf.DeltaAngle(_rootYaw, yaw), pace = Mathf.Lerp(150f, 460f, Mathf.Clamp01(_speed / 1.5f)) + Mathf.Max(0f, Mathf.Abs(behind) - 25f) * 9f;
                _rootYaw = Mathf.MoveTowardsAngle(_rootYaw, yaw, pace * dt);
                behind = Mathf.DeltaAngle(_rootYaw, yaw);
                if (Mathf.Abs(behind) > 62f) { _rootYaw = yaw - Mathf.Sign(behind) * 62f; behind = Mathf.Sign(behind) * 62f; }
                _look = behind;
            }
            Quaternion turn = Quaternion.Euler(0f, _rootYaw, 0f);
            // On foot the body stands a little behind the eyes; the feet are on the ground under it.
            Vector3 under = eye - Vector3.up * EyeUp - turn * Vector3.forward * (SetBack * (1f - sit));
            _rootPos = sit >= 1f ? eye - Vector3.up * EyeUp : Ground(under);
            if (climbing && sit > 0f) _rootPos = Vector3.Lerp(Ground(under), under, sit);
            _vel = Vector3.Lerp(_vel, (_rootPos - _lastRoot) / dt, 1f - Mathf.Exp(-dt * 12f));
            _lastRoot = _rootPos;
            Vector3 flat = new Vector3(_vel.x, 0f, _vel.z);
            _speed = flat.magnitude;
            float go = Mathf.Clamp01(_speed / 4.2f);
            float gait = Mathf.Clamp01(_speed / 1.5f);          // how much of a walk there is: full at a walking pace, not only at a run

            _planRoot.SetPositionAndRotation(_rootPos, turn);
            Vector3 right = turn * Vector3.right, fwd = turn * Vector3.forward, up = Vector3.up;

            // ---- feet: planted until it is their turn, then swung to where the body will be standing
            Step(dt, go, flat, sit);

            // ---- hips
            float cadence = _speed > 0.15f ? _speed / (0.62f + 0.22f * _speed) * 0.5f : 0f;
            float bob = (0.026f * gait + 0.02f * go) * _scale * Mathf.Cos(_phase * 4f * Mathf.PI);
            // The lean follows the pace on a spring that starts the wrong way: setting off the chest is left behind a
            // moment before it tips into the walk; stopping, it pitches on and comes back past upright.
            _lean = _leanSpring.Step(Mathf.Clamp(Vector3.Dot(flat, fwd) * 1.6f, -4f, 9f), dt, LeanFeel);

            // Life in stillness: now and then the weight moves (hips over, spine and head after), settled by a spring.
            float calm = (1f - gait) * (climbing || _down ? 0f : 1f) * (1f - riseLean);
            _shiftIn -= dt;
            if (_shiftIn <= 0f) { _shiftIn = Random.Range(4f, 9f); _shiftTo = new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), Random.Range(-1f, 1f)); }
            Vector3 shift = _shift.Step(_shiftTo * calm, dt, ShiftFeel);

            Vector3 standHips = _rootPos + up * (_hipHeight - (0.035f + 0.04f * gait + 0.035f * go) * _scale + bob) + right * (0.018f * _scale * Mathf.Sin(_phase * 2f * Mathf.PI) * (0.4f + go));
            Vector3 seatHips = (OnBench ? seatEye : eye) - up * (_eyeAboveHips - 0.04f * _scale) - (seated || climbing ? facing * Vector3.forward : fwd) * (0.10f * _scale);
            Vector3 hips = Vector3.Lerp(standHips, seatHips, sit) + right * (shift.x * 0.016f * _scale);
            float twist = (5f * gait + 5f * go) * Mathf.Sin(_phase * 2f * Mathf.PI);
            // The hip drops on the side of the swinging leg; the shoulders roll against it and the head stays level.
            float roll = 4f * gait * (1f - sit) * Mathf.Sin(_phase * 2f * Mathf.PI) + 2.5f * shift.x;
            Quaternion body = turn * Quaternion.Euler(Mathf.Lerp(_lean, -8f, sit) + 20f * riseLean, twist * (1f - sit), roll);
            _plan[Hips].SetPositionAndRotation(hips, body * _restWorld[Hips]);

            // ---- spine: leaning into the walk, the chest turning against the hips, breathing (slower and deeper sitting)
            float breathe = Mathf.Lerp(0.7f, 1.5f, sit) * Mathf.Sin(_breath * Mathf.Lerp(1.7f, 1.45f, sit));
            _plan[Spine].rotation = body * Quaternion.Euler(2f + breathe * 0.4f + 3f * sit + 16f * riseLean, -twist * 0.6f + _look * 0.18f, -roll * 0.5f + 2f * shift.y) * _restWorld[Spine];
            _plan[Chest].rotation = body * Quaternion.Euler(3f + breathe + 4f * sit + 14f * riseLean, -twist * 1.3f + _look * 0.45f, -roll * 0.7f + 1.5f * shift.y) * _restWorld[Chest];
            if (_plan[Neck] != null) _plan[Neck].rotation = body * Quaternion.Euler(2f - 10f * riseLean, _look * 0.72f, -roll * 0.6f) * _restWorld[Neck];
            _plan[Head].rotation = body * Quaternion.Euler(-breathe * 0.3f - 14f * riseLean, _look, -roll * 0.9f - 3.5f * shift.y + 4f * shift.z * calm) * _restWorld[Head];

            // ---- legs
            Vector3 legFwd = seated || climbing ? Vector3.Slerp(fwd, facing * Vector3.forward, sit) : fwd;
            for (int f = 0; f < 2; f++)
            {
                int thigh = f == 0 ? ThighL : ThighR, shin = f == 0 ? ShinL : ShinR, foot = f == 0 ? FootL : FootR;
                float side = f == 0 ? -1f : 1f;
                // In the seat: feet on the floor ahead, knees up.
                Vector3 floor = seatEye + facing * new Vector3(side * 0.15f * _scale, OnBench ? -_rig.PerchHeight + 0.02f : -1.12f * _scale, (OnBench ? 0.40f : 0.52f) * _scale);
                // The near foot goes up first, then the far one: one is always carrying the weight.
                float mine = climbing ? Span(f == (_seat == 0 ? 1 : 0) ? 0.05f : 0.45f, f == (_seat == 0 ? 1 : 0) ? 0.5f : 0.95f, sit) : sit;
                Vector3 at = Vector3.Lerp(_footAt[f], floor, mine) + up * (0.16f * _scale * Mathf.Sin(mine * Mathf.PI));
                if (OnBench && sit < 1f)
                {
                    // Up from the bench: the feet push from under the table, then step back over the bench one at a time.
                    Vector3 exit = _rig.PerchExit - fwd * SetBack + right * (side * 0.105f * _scale);
                    exit.y = _benchFloor;
                    float from = f == 1 ? 0.0f : 0.3f, k = Lively.Span(from, from + 0.5f, 1f - sit);
                    at = Vector3.Lerp(floor, exit, k) + up * (0.62f * _scale * Mathf.Sin(Mathf.Pow(k, 0.8f) * Mathf.PI));
                    mine = 1f - k;
                }
                Reach(_plan[thigh], _plan[shin], _plan[foot], at + up * _ankle, legFwd + up * 0.25f * sit);
                // A foot on the ground points the way it was put down: the body turns over it, and it is lifted round when the turn has gone far enough.
                Vector3 toe = Vector3.Slerp(Quaternion.Euler(0f, _footYaw[f], 0f) * Vector3.forward, facing * Vector3.forward, mine);
                float tip = _swing[f] >= 0f ? -(16f * gait + 14f * go) * Mathf.Sin(_swing[f] * Mathf.PI) + 12f * gait * Mathf.Clamp01((_swing[f] - 0.7f) / 0.3f) : 0f;       // heel leads, toe follows
                Aim(foot, Vector3.forward, Vector3.up, Quaternion.AngleAxis(tip, Vector3.Cross(up, toe)) * toe, up);
            }

            // ---- arms: swinging against the legs on foot; reaching for the cab on the way in
            for (int a = 0; a < 2; a++)
            {
                int upper = a == 0 ? UpArmL : UpArmR, fore = a == 0 ? ForeL : ForeR, hand = a == 0 ? HandL : HandR;
                float side = a == 0 ? -1f : 1f;
                Vector3 shoulder = _plan[upper].position;
                float swing = Mathf.Sin(_phase * 2f * Mathf.PI + (a == 0 ? 0f : Mathf.PI)) * (5f + 20f * gait + 16f * go);
                float len = Vector3.Distance(_restAt[upper], _restAt[fore]) + Vector3.Distance(_restAt[fore], _restAt[hand]);
                Vector3 hang = Quaternion.AngleAxis(-swing, right) * (-up * 0.94f + right * (side * 0.12f) + fwd * (0.10f + 0.06f * gait + 0.10f * go));
                Vector3 wrist = shoulder + hang.normalized * (len * (0.93f - 0.05f * gait - 0.09f * go));
                if (climbing || seated)
                {
                    // The hand nearer the truck takes the door frame as the body goes up; both come to rest ahead of the driver.
                    Vector3 frame = eye + facing * new Vector3(side * 0.30f * _scale, -0.05f * _scale, 0.42f * _scale);
                    Vector3 lap = (OnBench ? seatEye : eye) + facing * new Vector3(side * 0.20f * _scale, -0.42f * _scale, 0.38f * _scale);
                    if (OnBench && !climbing)
                    {
                        // At the table the hands lie on it and breathe with the body; getting up, they go to its edge and push.
                        lap += up * (0.004f * breathe) + facing * new Vector3(0f, 0f, 0.01f * shift.z);
                        Vector3 edge = seatEye + facing * new Vector3(side * 0.24f * _scale, -(_rig.PerchHeight - 0.7675f) + 0.035f, 0.30f * _scale);
                        wrist = Vector3.Lerp(Vector3.Lerp(wrist, lap, Span(0.25f, 1f, sit)), edge, push);
                    }
                    else wrist = Vector3.Lerp(Vector3.Lerp(wrist, frame, Span(0.05f, 0.5f, sit)), lap, Span(0.7f, 1f, sit));
                }
                // The hand that has just let go of something (the mug set down, the phone put away) goes from there, not from nowhere.
                if (a == 1 && !Holding && _letGo > 0f) wrist = Vector3.Lerp(wrist, _lastHold, Lively.MinJerk(_letGo / LetGo));
                Reach(_plan[upper], _plan[fore], _plan[hand], wrist, -fwd * 0.75f + right * side * (0.16f + 0.3f * sit) - up * 0.65f);          // elbows hang back and in, not out like wings
                Vector3 fingers = (_plan[hand].position - _plan[fore].position).normalized;
                Aim(hand, new Vector3(side, 0f, 0f), Vector3.up, fingers, right * side + fwd * 0.2f);          // the back of a hanging hand faces outward
            }
        }

        /// <summary>The walk: which foot is in the air and where it is coming down. A foot on the ground does not move.</summary>
        private void Step(float dt, float go, Vector3 flat, float sit)
        {
            if (sit >= 1f || OnBench) { for (int f = 0; f < 2; f++) { _footAt[f] = Home(f); _footYaw[f] = _rootYaw; _swing[f] = -1f; } return; }
            float stride = (0.47f + 0.15f * _speed) * _scale, cadence = _speed > 0.15f ? _speed / stride * 0.5f : 0f;       // strides (two steps) a second
            float swingTime = cadence > 0f ? 0.4f / cadence : 0.32f;
            _phase += cadence * dt;
            _phase -= Mathf.Floor(_phase);
            for (int f = 0; f < 2; f++)
            {
                float mine = (_phase + f * 0.5f) % 1f;
                bool otherDown = _swing[1 - f] < 0f;
                if (_swing[f] < 0f)
                {
                    Vector3 home = Home(f);
                    float off = Vector3.Distance(new Vector3(home.x, 0f, home.z), new Vector3(_footAt[f].x, 0f, _footAt[f].z));
                    bool walkTurn = cadence > 0f && mine >= 0.6f && mine < 0.72f;
                    float turned = Mathf.Abs(Mathf.DeltaAngle(_footYaw[f], _rootYaw));
                    // Standing: a foot left behind, or left pointing the old way, is picked up and set down under the body again.
                    // The foot that has been left furthest round goes first.
                    bool shuffle = cadence <= 0f && (off > 0.16f * _scale || turned > 20f) && otherDown && _idleStep <= 0f
                                   && (turned <= 20f || turned >= Mathf.Abs(Mathf.DeltaAngle(_footYaw[1 - f], _rootYaw)) - 1f);
                    bool lost = off > stride * 1.1f;          // left far behind (a jump, a teleport)
                    if ((walkTurn && otherDown) || shuffle || lost)
                    {
                        _swing[f] = 0f;
                        _footFrom[f] = _footAt[f];
                        _footYawFrom[f] = _footYaw[f];
                        // Where the body will be when the other foot has had its turn on the ground.
                        _footTo[f] = Ground(home + flat * (swingTime + (cadence > 0f ? 0.3f / cadence : 0f)));
                        if (shuffle) _idleStep = 0.12f;
                    }
                    continue;
                }
                _swing[f] += dt / Mathf.Max(0.12f, swingTime);
                float t = Mathf.Min(1f, _swing[f]);
                _footYaw[f] = Mathf.LerpAngle(_footYawFrom[f], _rootYaw, Ease(t));
                _footAt[f] = Vector3.Lerp(_footFrom[f], _footTo[f], Ease(t)) + Vector3.up * ((0.085f + 0.035f * Mathf.Clamp01(_speed / 1.5f) + 0.06f * go) * _scale * Mathf.Sin(Mathf.Pow(t, 0.75f) * Mathf.PI));          // lifted early, the toe clearing first, and let down softly
                if (_swing[f] < 1f) continue;
                _swing[f] = -1f;
                _footAt[f] = _footTo[f];
                _footYaw[f] = _rootYaw;
                Stepped?.Invoke(_footAt[f], Mathf.Clamp01(0.35f + 0.65f * go));
            }
            _idleStep -= dt;
        }

        /// <summary>Bring the drawn skeleton to the plan: exactly where it is not simulated, and the hands onto the wheel.</summary>
        private void Show(float dt, WheelHands hands, bool atWheel)
        {
            float back = 1f;
            if (_rise > 0f) { _rise -= dt; back = Ease(1f - Mathf.Max(0f, _rise) / 1.1f); }
            _showRoot.SetPositionAndRotation(_planRoot.position, _planRoot.rotation);
            if (_rise > 0f) _show[Hips].SetPositionAndRotation(Vector3.Lerp(_fallenHips, _plan[Hips].position, back), Quaternion.Slerp(_fallenHipsRot, _plan[Hips].rotation, back));
            else _show[Hips].SetPositionAndRotation(_plan[Hips].position, _plan[Hips].rotation);
            for (int i = 1; i < Count; i++)
            {
                if (_show[i] == null) continue;
                if (_soft && _rb[i] != null && !_rb[i].isKinematic) continue;           // physics has it
                _show[i].localRotation = _rise > 0f ? Quaternion.Slerp(_fallen[i], _plan[i].localRotation, back) : _plan[i].localRotation;
            }

            // At the table the free hand drums on it now and then: four fingers, little to thumb side, twice over.
            bool drumming = false;
            if (OnBench && !_rig.Rising && !UiTheme.ReducedMotion)
            {
                if (_drum < 0f) { _drumIn -= dt; if (_drumIn <= 0f) { _drum = 0f; _drumIn = Random.Range(7f, 15f); } }
                else { _drum += dt; drumming = true; if (_drum > 1.3f) _drum = -1f; }
            }
            else _drum = -1f;

            for (int a = 0; a < 2; a++)
            {
                float curl = 0.25f;
                bool round = false;          // fingers laid flat behind a thing and bent round its edge, not made into a fist
                if (a == 1 && Holding && !_down && _show[UpArmR] != null && _show[ForeR] != null && _show[HandR] != null)
                {
                    HoldArm();
                    round = true;
                }
                else if (atWheel && hands != null && hands.HandPose(a == 0 ? -1 : 1, out Vector3 wrist, out Quaternion rot, out float grip))
                {
                    int upper = a == 0 ? UpArmL : UpArmR, fore = a == 0 ? ForeL : ForeR, hand = a == 0 ? HandL : HandR;
                    float side = a == 0 ? -1f : 1f;
                    Transform seat = Who.Seat(WhichSeat);
                    // Round the rim, the rim lies across the palm just short of the knuckles and the fingers close round
                    // it, measured on this model's own hand (the wheel's hands are built to other proportions): it is not
                    // the wrist that rests on the rim.
                    bool onRim = hands.RimGrip(a == 0 ? -1 : 1, out Vector3 rimAt, out Quaternion rimRot, out bool holdingRim) && holdingRim && grip > 0.5f;
                    if (onRim) wrist = rimAt - rimRot * Vector3.forward * (_palmLen[a] * 0.84f) + rimRot * Vector3.up * (hands.RimTubeRadius + 0.017f * _scale);
                    Reach(_show[upper], _show[fore], _show[hand], wrist, seat.rotation * new Vector3(side * 0.7f, -0.7f, -0.2f));
                    Quaternion want = rot * Quaternion.Inverse(Quaternion.LookRotation(new Vector3(side, 0f, 0f), Vector3.up)) * _restWorld[hand];
                    // Turning the hand over is done by the forearm, not the wrist: take the part of the turn that is
                    // about the length of the forearm and give most of it to the forearm.
                    Vector3 along = (_show[hand].position - _show[fore].position).normalized;
                    Quaternion off = want * Quaternion.Inverse(_show[hand].rotation);
                    float roll = 2f * Mathf.Atan2(Vector3.Dot(new Vector3(off.x, off.y, off.z), along), off.w) * Mathf.Rad2Deg;
                    roll = Mathf.Clamp(Mathf.DeltaAngle(0f, roll), -95f, 95f);
                    _show[fore].rotation = Quaternion.AngleAxis(roll * 0.75f, along) * _show[fore].rotation;
                    // What is left is for the wrist, as far as a wrist goes.
                    _show[hand].rotation = Quaternion.RotateTowards(_show[hand].rotation, want, 55f);
                    // The wrist only goes so far: put it back on its mark after the forearm has turned.
                    Reach(_show[upper], _show[fore], _show[hand], wrist, seat.rotation * new Vector3(side * 0.7f, -0.7f, -0.2f));
                    _show[hand].rotation = Quaternion.RotateTowards(_show[hand].rotation, want, 55f);
                    curl = grip;
                    if (onRim)
                    {
                        // The fingers and thumb close on the rim's tube until they touch it.
                        if (_rimBox[a] == null) { _rimBox[a] = new GameObject("rim_grip") { hideFlags = HideFlags.HideAndDontSave }.transform; }
                        _rimBox[a].SetPositionAndRotation(rimAt, rimRot);
                        Wrap(a, _rimBox[a], new Vector3(0.07f, hands.RimTubeRadius, hands.RimTubeRadius), 80f);
                        round = true;
                    }
                }
                Transform[] bones = _fingersShow[a];
                if (bones == null || round) continue;          // a holding hand has closed its own fingers
                for (int i = 0; i < bones.Length; i++)
                {
                    float c = curl;
                    int digit = i / 3;
                    // A drum: each finger lifts and comes down in turn, the little finger first.
                    if (drumming && a == 0 && digit > 0) c = Mathf.Max(0f, curl - 0.55f * Mathf.Max(0f, Mathf.Sin(_drum * 15f - (5 - digit) * 0.9f)) * Lively.Bump(0f, 1.3f, _drum) * (i % 3 == 0 ? 1f : 0.3f));
                    bones[i].localRotation = _fingersRest[a][i] * Quaternion.AngleAxis((i % 3 == 0 ? 62f : 74f) * c, _fingerAxis[a][i]);
                }
            }
        }

        private void OnDisable()
        {
            if (_showRoot != null) _showRoot.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (_showRoot != null) _showRoot.gameObject.SetActive(true);
        }

        private void OnDestroy()
        {
            foreach (Transform t in _rimBox) if (t != null) Destroy(t.gameObject);
            if (_showRoot != null) Destroy(_showRoot.gameObject);
            if (_planRoot != null) Destroy(_planRoot.gameObject);
        }
    }
}
