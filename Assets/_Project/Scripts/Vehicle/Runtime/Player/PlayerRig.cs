using Breaker.Net;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The player, as a camera on legs: walks, looks, and with <b>F</b> gets into the nearest free seat of any truck
    /// (the driver's door on the left, the passenger's on the right) and out again. Seated, the view sits at the
    /// seat and looks around freely. <b>Tab</b> is a third-person test camera. Who actually holds a seat is the
    /// session's decision (<see cref="NetSession"/>), so the same code works alone and with a second player.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerRig : MonoBehaviour
    {
        public Camera View;
        [Tooltip("Trucks the player can use. Found in the scene if left empty.")]
        public NetVehicle[] Trucks = new NetVehicle[0];

        [Header("On foot")]
        public float WalkSpeed = 1.8f;
        public float RunSpeed = 4.2f;
        public float Acceleration = 14f;
        public float JumpHeight = 0.5f;
        public float EyeHeight = 1.68f;
        public float MouseSensitivity = 0.12f;
        public float StickSensitivity = 160f;

        [Header("Getting in")]
        public float EnterRange = 2.6f;
        [Tooltip("How far out from the seat the door point is (m).")]
        public float ExitSide = 1.9f;

        [Header("Third-person test camera (Tab)")]
        public float OrbitDistance = 9f;
        public float OrbitYaw = 35f;
        public float OrbitPitch = 16f;

        /// <summary>The truck the player sits in, or null.</summary>
        public NetVehicle Current { get; private set; }
        /// <summary>0 = driver, 1 = passenger (meaningful while <see cref="Seated"/>).</summary>
        public int CurrentSeat { get; private set; }
        public bool Seated => Current != null;
        public bool Driving => Current != null && CurrentSeat == 0;
        public bool Orbit { get; private set; }
        public bool CanEnter => _candidate != null;
        public float Yaw => Perched ? Perch.eulerAngles.y : _yaw;

        /// <summary>A seat that is not in a vehicle (the bench in the hut): the eyes are at it, the look is free, a walk key stands up.</summary>
        public Transform Perch { get; private set; }
        public bool Perched => Perch != null;
        /// <summary>How far the floor is under a perch's eyes.</summary>
        public float PerchHeight { get; private set; }
        private Vector3 _perchExit, _riseFrom;
        private float _rise;

        public void SitDown(Transform seat, float eyesAboveFloor, Vector3 standAt)
        {
            if (Seated || seat == null) return;
            Perch = seat;
            PerchHeight = eyesAboveFloor;
            _perchExit = standAt;
            _body.enabled = false;
            _planar = Vector3.zero;
            _seatYaw = 0f; _seatPitch = 8f;
            transform.SetPositionAndRotation(seat.position - Vector3.up * eyesAboveFloor, Quaternion.Euler(0f, seat.eulerAngles.y, 0f));
        }

        /// <summary>
        /// Getting up from the bench: the mug is set down first, then the hands go to the table's edge, the chest
        /// tips over the knees and the body pushes up and steps back out (see
        /// <c>design/quick-specs/demo-polish-stand-up-motion-vitals-2026-12-03.md</c>). It runs by itself once begun.
        /// </summary>
        public void StandUp()
        {
            if (!Perched || Rising) return;
            _rising = 0f;
            _risingWait = 0f;
            _riseEye.Snap(Perch.position);
            if (HeldCup.Instance != null) HeldCup.Instance.PutDown();
        }

        /// <summary>The getting-up sequence is under way (the player is still on the bench until it ends).</summary>
        public bool Rising => _rising >= 0f && Perched;
        /// <summary>While perched: how much the body is sitting (1) or standing (0); how far it has tipped forward over the knees, and how hard the hands are on the table (0..1).</summary>
        public float BenchSit { get; private set; } = 1f;
        public float RiseLean { get; private set; }
        public float RisePush { get; private set; }
        /// <summary>Where the eyes are while perched (the seat, or on the way up out of it).</summary>
        public Vector3 BenchEye => Rising ? _riseEye.Value : Perch != null ? Perch.position : transform.position + Vector3.up * EyeHeight;
        private float _rising = -1f, _risingWait;
        /// <summary>Where the feet will stand once up from the bench.</summary>
        public Vector3 PerchExit => _perchExit;
        private Lively.Spring3 _riseEye;
        private static readonly Lively.Feel RiseFeel = new Lively.Feel(2.6f, 0.7f, 0f);
        /// <summary>Hands to the edge, tip forward, push up: seconds, once the mug is out of the hand.</summary>
        private const float RiseTime = 1.45f;

        private void Rise(float dt)
        {
            // The mug first: nothing else moves until it has left the hand (or a few seconds have gone, whatever it is doing).
            HeldCup cup = HeldCup.Instance;
            if (cup != null && cup.Placing && _risingWait < 3f) { _risingWait += dt; _riseEye.Step(Perch.position, dt, RiseFeel); return; }
            _rising = Mathf.Min(1f, _rising + dt / RiseTime);
            float u = _rising;
            Quaternion facing = Quaternion.Euler(0f, Perch.eulerAngles.y, 0f);
            Vector3 seat = Perch.position, lean = seat + facing * new Vector3(0f, -0.08f, 0.17f), stand = _perchExit + Vector3.up * EyeHeight;
            RisePush = Lively.Span(0f, 0.24f, u) * (1f - Lively.Span(0.82f, 1f, u));
            RiseLean = Lively.Span(0.18f, 0.55f, u) * (1f - Lively.Span(0.66f, 1f, u));
            BenchSit = 1f - Lively.Span(0.48f, 1f, u);
            // Forward over the knees, then up before back: the head goes up out of the seat and only then steps back from the bench.
            Vector3 at = Vector3.Lerp(seat, lean, Lively.Span(0.2f, 0.5f, u));
            float up = Lively.Span(0.48f, 0.94f, u), back = Lively.Span(0.6f, 1f, u);
            at = new Vector3(Mathf.Lerp(at.x, stand.x, back), Mathf.Lerp(at.y, stand.y, up), Mathf.Lerp(at.z, stand.z, back));
            _riseEye.Step(at, dt, RiseFeel);
            if (u < 1f) return;
            // Up: the eyes carry on from where the spring has them, so nothing jumps.
            _riseFrom = _riseEye.Value;
            _rise = 0.3f;
            _riseTime = 0.3f;
            _yaw = Perch.eulerAngles.y + _seatYaw;
            _pitch = _seatPitch;
            Perch = null;
            _rising = -1f;
            BenchSit = 1f; RiseLean = 0f; RisePush = 0f;
            transform.position = _perchExit;
            _vertical = 0f;
            _body.enabled = true;
        }
        private float _riseTime = 0.55f;
        /// <summary>The truck in use, or the one the player is standing next to.</summary>
        public VehicleController Vehicle => Current != null ? Current.Vehicle : _candidate != null ? _candidate.Vehicle : null;
        /// <summary>The controls of the truck being driven, or null when walking or riding.</summary>
        public HaulerDriverInput Driver => Driving ? Current.Driver : null;
        /// <summary>One line for the HUD: what F would do now.</summary>
        public string Prompt { get; private set; } = "";
        /// <summary>Set by the interface while it needs the pointer (ALT held, a panel open): the view stops following the mouse.</summary>
        [System.NonSerialized] public bool FreeCursor;
        private bool _released;

        /// <summary>Ask for a seat (0 = driver, 1 = passenger). Refused if it is taken or the player is already seated.</summary>
        public void Enter(NetVehicle v, int seat)
        {
            if (v == null || Seated || v.Seat(seat) == null || v.PeerIn(seat) >= 0) return;
            if ((transform.position - v.Seat(seat).position).magnitude > EnterRange + 2.5f) return;
            Take(v, seat, true);
        }

        /// <summary>Ask to get out.</summary>
        public void Leave()
        {
            if (Seated) Take(Current, CurrentSeat, false);
        }

        /// <summary>The share of the usual pace the body can manage now (hunger, thirst and cold slow it).</summary>
        [System.NonSerialized] public float PaceScale = 1f;
        /// <summary>How fast the player is going on foot (m/s).</summary>
        public float Moving { get; private set; }

        // For looking at the game from outside it while developing (the editor's remote): walk without keys, look
        // where told, stand the camera off. None of it does anything in a release build.
        public static Vector2 DevMove;
        public static bool DevRun;
        public void DevPlace(Vector3 at) { if (!BreakerBuild.Dev) return; _body.enabled = false; transform.position = at; _body.enabled = true; _planar = Vector3.zero; _vertical = 0f; }
        public void DevAim(float yaw, float pitch) { if (!BreakerBuild.Dev) return; if (Seated || Perched) { _seatYaw = yaw; _seatPitch = pitch; } else { _yaw = yaw; _pitch = pitch; } }
        public void DevOrbit(bool on, float yaw, float pitch, float distance) { if (BreakerBuild.Dev) { Orbit = on; OrbitYaw = yaw; OrbitPitch = pitch; OrbitDistance = distance; } }

        /// <summary>A camera for pictures is in charge of the view (so the body is drawn whole, as from outside).</summary>
        public bool DevCamOn => _devCam != 0;
        private int _devCam;
        private Vector3 _devCamAt, _devCamLook, _devCamRide;
        private float _devCamFov, _devCamFovWas;
        private bool _devCamReady;
        /// <summary>
        /// A camera for pictures (developer builds): 0 off; 1 still in the world at <paramref name="at"/> looking at
        /// <paramref name="look"/>; 2 riding with the vehicle the player is in (both in its own space, with a little lag
        /// like a camera car); 3 standing still at <paramref name="at"/> and turning to follow <paramref name="look"/> on
        /// the vehicle (a drive-by). <paramref name="fov"/> 0 keeps the field of view.
        /// </summary>
        public void DevCamera(int mode, Vector3 at, Vector3 look, float fov)
        {
            if (!BreakerBuild.Dev || View == null) return;
            if (_devCam == 0 && mode != 0) _devCamFovWas = View.fieldOfView;
            if (mode == 0 && _devCam != 0) View.fieldOfView = _devCamFovWas;
            _devCam = mode; _devCamAt = at; _devCamLook = look; _devCamFov = fov; _devCamReady = false;
        }

        private bool DevCameraView()
        {
            if (_devCam == 0 || !BreakerBuild.Dev) return false;
            Transform v = Current != null ? Current.transform : null;
            Vector3 at = _devCamAt, look = _devCamLook;
            if (_devCam == 2 && v != null)
            {
                at = v.TransformPoint(_devCamAt);
                if (!_devCamReady) _devCamRide = at;
                _devCamRide = Vector3.Lerp(_devCamRide, at, 1f - Mathf.Exp(-7f * Time.deltaTime));
                at = _devCamRide;
                look = v.TransformPoint(_devCamLook);
            }
            else if (_devCam == 3 && v != null) look = v.TransformPoint(_devCamLook);
            _devCamReady = true;
            if ((look - at).sqrMagnitude > 1e-4f) View.transform.SetPositionAndRotation(at, Quaternion.LookRotation(look - at));
            if (_devCamFov > 1f) View.fieldOfView = _devCamFov;
            return true;
        }
        private CharacterController _body;
        private Breaker.Vehicle.PlayerBody _shape;
        private bool HasBody { get { if (_shape == null) _shape = GetComponent<Breaker.Vehicle.PlayerBody>(); return _shape != null && _shape.enabled; } }
        /// <summary>Climbing in or out, or knocked off their feet: the player is not in charge of where they go.</summary>
        public bool Busy => (HasBody && _shape.Busy) || (Breaker.Vehicle.PlayerCondition.Instance != null && Breaker.Vehicle.PlayerCondition.Instance.Out);
        private float _yaw, _pitch, _vertical, _seatYaw, _seatPitch;
        [Tooltip("How much the head of the driver is thrown about by the truck (0 = bolted to the seat, 1 = as written).")]
        [Range(0f, 2f)] public float HeadSway = 1f;
        [Tooltip("Walking head bob: height of the rise and fall (m) at a walk and at a run.")]
        public Vector2 BobHeight = new Vector2(0.022f, 0.042f);
        [Tooltip("Walking head bob: side to side sway (m) at a walk and at a run.")]
        public Vector2 BobSway = new Vector2(0.014f, 0.024f);
        [Tooltip("Metres covered per step, at a walk and at a run: sets how fast the head rises and falls.")]
        public Vector2 StepLength = new Vector2(0.72f, 1.25f);
        private Transform _headSeat;
        private Vector3 _headWas, _headVel, _headAcc, _headOff;
        private Vector3 _planar;
        private NetVehicle _candidate;
        private int _candidateSeat;

        private void Awake()
        {
            _body = GetComponent<CharacterController>();
            _yaw = transform.eulerAngles.y;
            if (View == null) View = Camera.main;
            if (Trucks.Length == 0) Trucks = FindObjectsByType<NetVehicle>(FindObjectsSortMode.None);
        }

        public void Teleport(Vector3 position, float yaw)
        {
            bool was = _body.enabled;
            _body.enabled = false;
            transform.position = position;
            _body.enabled = was;
            _yaw = yaw;
            _pitch = 0f;
            _vertical = 0f;
            _planar = Vector3.zero;
        }

        private static Vector3 DoorPoint(NetVehicle v, int seat)
        {
            Transform s = v.Seat(seat);
            return s.position + v.transform.right * (seat == 0 ? -1f : 1f) * 1.9f;
        }

        private int LocalPeer => NetSession.Instance != null ? NetSession.Instance.LocalPeer : 0;

        /// <summary>Getting in or out goes through the seat's own door: it opens and shuts (and is heard doing so), and the seat takes the weight.</summary>
        private void UseDoor(NetVehicle v, int seat, bool enter)
        {
            // With a body to climb in and out, the body works the door as it goes; without one the door swings by itself.
            var parts = v.GetComponent<Breaker.Vehicle.VehicleParts>();
            if (parts != null && !HasBody) parts.PassThrough(parts.DoorOfSeat(seat));
            var audio = v.GetComponent<Breaker.Vehicle.VehicleAudio>();
            if (audio != null) audio.SeatChanged(enter);
        }

        private void Take(NetVehicle v, int seat, bool enter)
        {
            if (enter && seat == 0 && !Breaker.Vehicle.CrewKeys.CanDrive(v))
            {
                if (Breaker.Vehicle.CrewKeys.Mine == null) Breaker.Vehicle.DriverVoice.Say("driver.keys.none", "No keys. They are on the board in the hut.", 3f);
                else Breaker.Vehicle.DriverVoice.Say("driver.keys.not_mine", "Not my keys.", 3f);
                return;
            }
            if (NetSession.Instance != null) NetSession.Instance.RequestSeat(v, seat, enter);
            else v.SetSeat(seat, enter ? 0 : -1);
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            Gamepad gp = Gamepad.current;
            float dt = Time.deltaTime;

            // The pointer is free while the interface asks for it (held ALT, an open panel) or after Escape, until a click.
            if (kb != null && kb.escapeKey.wasPressedThisFrame) _released = true;
            if (_released && !FreeCursor && mouse != null && mouse.leftButton.wasPressedThisFrame) _released = false;
            Cursor.lockState = FreeCursor || _released ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = Cursor.lockState != CursorLockMode.Locked;
            if (Breaker.Vehicle.BreakerBuild.Dev && kb != null && kb.tabKey.wasPressedThisFrame) Orbit = !Orbit;       // the game is first-person; the outside camera is for developing

            // ---- which seat do I hold? (the session's table is the truth; a request may have been refused)
            NetVehicle held = null;
            int heldSeat = 0, me = LocalPeer;
            foreach (NetVehicle v in Trucks)
            {
                if (v == null) continue;
                if (v.DriverPeer == me) { held = v; heldSeat = 0; }
                else if (v.PassengerPeer == me) { held = v; heldSeat = 1; }
            }
            if (held != Current || (held != null && heldSeat != CurrentSeat))
            {
                NetVehicle left = Current;
                int leftSeat = CurrentSeat;
                Current = held;
                CurrentSeat = heldSeat;
                if (held != null)
                {
                    Vector3 stood = transform.position;
                    _body.enabled = false; _planar = Vector3.zero; _seatYaw = 0f; _seatPitch = 0f;
                    UseDoor(held, heldSeat, true);
                    if (HasBody) _shape.SeatChanged(held, heldSeat, true, stood, _yaw);
                }
                else if (left != null)
                {
                    StepOut(left, leftSeat);
                    UseDoor(left, leftSeat, false);
                    if (HasBody) _shape.SeatChanged(left, leftSeat, false, transform.position, _yaw);
                }
            }

            // ---- the nearest free seat within reach
            _candidate = null;
            if (!Seated)
            {
                float best = EnterRange;
                foreach (NetVehicle v in Trucks)
                {
                    if (v == null) continue;
                    for (int s = 0; s < 2; s++)
                    {
                        if (v.Seat(s) == null || v.PeerIn(s) >= 0) continue;
                        Vector3 flat = transform.position - DoorPoint(v, s);
                        flat.y = 0f;
                        if (flat.magnitude < best) { best = flat.magnitude; _candidate = v; _candidateSeat = s; }
                    }
                }
            }
            bool stopped = Seated && Current.Vehicle != null && Mathf.Abs(Current.Vehicle.ForwardSpeed) < 0.5f;
            Prompt = Seated ? (stopped ? $"{Breaker.Vehicle.Controls.Use.Key}  get out" : "") : _candidate != null ? $"{Breaker.Vehicle.Controls.Use.Key}  {(_candidateSeat == 0 ? "drive" : "ride in")} {_candidate.DisplayName}" : "";

            bool use = (kb != null && Breaker.Vehicle.Controls.Use.Pressed) || (gp != null && gp.buttonNorth.wasPressedThisFrame && !Driving);
            if (use && !Busy && !Perched)
            {
                if (Seated) Take(Current, CurrentSeat, false);
                else if (_candidate != null) Take(_candidate, _candidateSeat, true);
            }

            Vector2 look = Vector2.zero;
            if (mouse != null && Cursor.lockState == CursorLockMode.Locked) look += mouse.delta.ReadValue() * MouseSensitivity;
            if (gp != null) look += gp.rightStick.ReadValue() * (StickSensitivity * dt);

            if (Orbit)
            {
                OrbitYaw += look.x;
                OrbitPitch = Mathf.Clamp(OrbitPitch - look.y, -8f, 80f);
                if (mouse != null && (Phone.Instance == null || !Phone.Instance.TakesMouse))   // the wheel scrolls the phone while it is out
                {
                    float scroll = mouse.scroll.ReadValue().y;
                    if (Mathf.Abs(scroll) > 0.01f) OrbitDistance = Mathf.Clamp(OrbitDistance * (scroll > 0f ? 0.9f : 1.1f), 2.5f, 40f);
                }
            }
            else if (Seated || Perched)
            {
                _seatYaw = Mathf.Clamp(_seatYaw + look.x, -150f, 150f);
                _seatPitch = Mathf.Clamp(_seatPitch - look.y, -70f, 60f);
            }
            else
            {
                _yaw += look.x;
                _pitch = Mathf.Clamp(_pitch - look.y, -85f, 85f);
            }

            if (Seated) transform.position = Current.Seat(CurrentSeat).position;
            else if (Perched)
            {
                Moving = 0f;
                if (Rising) { Prompt = ""; Rise(dt); return; }
                Prompt = $"{Breaker.Vehicle.Controls.Forward.Key}  stand up";
                bool rise = Breaker.Vehicle.Controls.Forward.Pressed || Breaker.Vehicle.Controls.Back.Pressed || Breaker.Vehicle.Controls.Left.Pressed || Breaker.Vehicle.Controls.Right.Pressed || Breaker.Vehicle.Controls.Jump.Pressed
                            || (gp != null && gp.leftStick.ReadValue().sqrMagnitude > 0.5f) || (BreakerBuild.Dev && DevMove.sqrMagnitude > 0f);
                if (rise && !Busy) StandUp();
            }
            else if (!Busy) Walk(kb, gp, dt);       // so the other player and the door logic know where we are
        }

        private void Walk(Keyboard kb, Gamepad gp, float dt)
        {
            Vector2 move = Vector2.zero;
            bool run = false, jump = false;
            if (kb != null)
            {
                move.x = (Breaker.Vehicle.Controls.Right.Down ? 1f : 0f) - (Breaker.Vehicle.Controls.Left.Down ? 1f : 0f);
                move.y = (Breaker.Vehicle.Controls.Forward.Down ? 1f : 0f) - (Breaker.Vehicle.Controls.Back.Down ? 1f : 0f);
                run = Breaker.Vehicle.Controls.Run.Down;
                jump = Breaker.Vehicle.Controls.Jump.Pressed;
            }
            if (gp != null)
            {
                Vector2 s = gp.leftStick.ReadValue();
                if (s.sqrMagnitude > move.sqrMagnitude) move = s;
                run |= gp.leftStickButton.isPressed;
                jump |= gp.buttonSouth.wasPressedThisFrame;
            }
            if (BreakerBuild.Dev && DevMove.sqrMagnitude > 0f) { move = DevMove; run = DevRun; }
            move = Vector2.ClampMagnitude(move, 1f);
            Quaternion yaw = Quaternion.Euler(0f, Orbit ? OrbitYaw : _yaw, 0f);
            Vector3 wish = yaw * new Vector3(move.x, 0f, move.y) * ((run ? RunSpeed : WalkSpeed) * PaceScale);
            Moving = _planar.magnitude;
            _planar = Vector3.MoveTowards(_planar, wish, Acceleration * dt);
            // Seen from outside, the player turns to face the way they walk.
            if (Orbit && wish.sqrMagnitude > 0.04f) _yaw = Mathf.MoveTowardsAngle(_yaw, Mathf.Atan2(wish.x, wish.z) * Mathf.Rad2Deg, 420f * dt);

            if (_body.enabled && _body.isGrounded)
            {
                _vertical = -2f;
                if (jump) _vertical = Mathf.Sqrt(2f * JumpHeight * -Physics.gravity.y);
            }
            else _vertical += Physics.gravity.y * dt;

            if (_body.enabled) _body.Move((_planar + Vector3.up * _vertical) * dt);
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
        }

        private void StepOut(NetVehicle v, int seat)
        {
            Vector3 door = DoorPoint(v, seat);
            int mask = v.Vehicle != null ? (int)v.Vehicle.GroundMask : ~0;
            Vector3 ground = Physics.Raycast(door + Vector3.up * 3f, Vector3.down, out RaycastHit hit, 12f, mask, QueryTriggerInteraction.Ignore) ? hit.point : door + Vector3.down * 2f;
            transform.position = ground + Vector3.up * 0.05f;
            _yaw = v.transform.eulerAngles.y + (seat == 0 ? -90f : 90f);          // facing away from the door
            _pitch = 0f;
            _vertical = 0f;
            _body.enabled = true;
        }

        private void LateUpdate()
        {
            if (View == null) return;
            if (DevCameraView()) return;
            // Climbing into a cab, out of one, or lying on the ground, the eyes are wherever the body has them.
            if (!Orbit && HasBody && _shape.Eye(EyeHeight, out Vector3 eyeAt, out Quaternion eyeFacing))
            {
                _headSeat = null;
                View.transform.SetPositionAndRotation(eyeAt, eyeFacing);
                return;
            }
            if (Orbit)
            {
                Vector3 pivot;
                float baseYaw = 0f;
                if (Seated)
                {
                    pivot = Current.transform.TransformPoint(new Vector3(0f, 1.6f, -2.2f));
                    baseYaw = Current.transform.eulerAngles.y;
                }
                else pivot = transform.position + Vector3.up * 1.2f;
                Quaternion rot = Quaternion.Euler(OrbitPitch, baseYaw + OrbitYaw, 0f);
                View.transform.SetPositionAndRotation(pivot - rot * Vector3.forward * OrbitDistance, rot);
            }
            else if (Seated)
            {
                Transform seat = Current.Seat(CurrentSeat);
                // The head is not bolted to the cab: it is thrown forward when the truck brakes, pressed back when it
                // pulls, swung outward in a bend and jolted over bumps. This is most of what makes the truck feel heavy.
                Vector3 seatAt = seat.position;
                float dt = Time.deltaTime;
                if (dt > 1e-4f && _headSeat == seat)
                {
                    Vector3 vel = (seatAt - _headWas) / dt;
                    Vector3 acc = Vector3.ClampMagnitude((vel - _headVel) / dt, 18f);
                    _headVel = vel;
                    _headAcc = Vector3.Lerp(_headAcc, seat.InverseTransformDirection(acc), 1f - Mathf.Exp(-dt * 7f));
                    Vector3 want = new Vector3(Mathf.Clamp(-_headAcc.x * 0.008f, -0.06f, 0.06f), Mathf.Clamp(-_headAcc.y * 0.005f, -0.04f, 0.03f), Mathf.Clamp(-_headAcc.z * 0.011f, -0.07f, 0.09f));
                    _headOff = Vector3.Lerp(_headOff, want * HeadSway, 1f - Mathf.Exp(-dt * 6f));
                }
                else { _headSeat = seat; _headVel = Vector3.zero; _headAcc = Vector3.zero; _headOff = Vector3.zero; }
                _headWas = seatAt;
                Quaternion nod = Quaternion.Euler(Mathf.Clamp(-_headAcc.z * 0.35f, -3f, 3f) * HeadSway, 0f, Mathf.Clamp(_headAcc.x * 0.3f, -2.5f, 2.5f) * HeadSway);
                View.transform.SetPositionAndRotation(seatAt + seat.rotation * _headOff, seat.rotation * nod * Quaternion.Euler(_seatPitch, _seatYaw, 0f));
            }
            else if (Perched) View.transform.SetPositionAndRotation(BenchEye, Perch.rotation * Quaternion.Euler(_seatPitch, _seatYaw, 0f));
            else
            {
                // Getting up from a bench, the eyes rise to standing height; they do not jump there.
                Vector3 eyes = transform.position + Vector3.up * EyeHeight;
                if (_rise > 0f)
                {
                    _rise -= Time.deltaTime;
                    float t = 1f - Mathf.Clamp01(_rise / _riseTime);
                    eyes = Vector3.Lerp(_riseFrom, eyes, Lively.MinJerk(t));
                }
                // The eyes ride the steps a little: a dip at each heel strike, a touch of roll, settled by a spring.
                float dt = Time.deltaTime;
                if (HasBody && !_stepsHeard) { _shape.Stepped += Heel; _stepsHeard = true; }
                _bob.Step(0f, dt, BobFeel);
                _roll.Step(0f, dt, BobFeel);
                bool still = UiTheme.ReducedMotion || Busy;
                if (still) { _bob.Snap(0f); _roll.Snap(0f); }
                Vector3 gait = Gait(dt, still);
                Quaternion look = Quaternion.Euler(_pitch + gait.z, _yaw, _roll.Value);
                View.transform.SetPositionAndRotation(eyes + Vector3.up * (_bob.Value + gait.y) + Quaternion.Euler(0f, _yaw, 0f) * Vector3.right * gait.x, look);
            }
        }

        private Lively.Spring _bob, _roll;
        private float _stridePhase, _strideAmp, _strideRun;

        /// <summary>
        /// The head over a walking body: lowest as each heel lands, highest as the body passes over the standing foot
        /// (twice a stride), swaying toward the foot it stands on (once a stride), with a slight nod at each landing.
        /// Grows with speed and fades out as the walker stops. Returns (sideways, up, nod degrees).
        /// </summary>
        private Vector3 Gait(float dt, bool still)
        {
            Vector3 v = _body != null ? _body.velocity : Vector3.zero;
            float speed = new Vector2(v.x, v.z).magnitude;
            bool grounded = _body == null || _body.isGrounded;
            float run = Mathf.Clamp01((speed - WalkSpeed) / Mathf.Max(0.1f, RunSpeed - WalkSpeed));
            _strideRun = Mathf.MoveTowards(_strideRun, run, dt * 3f);
            float want = still || !grounded ? 0f : Mathf.Clamp01(speed / (WalkSpeed * 0.7f));
            _strideAmp = Mathf.MoveTowards(_strideAmp, want, dt * (want > _strideAmp ? 3f : 5f));
            float step = Mathf.Lerp(StepLength.x, StepLength.y, _strideRun);
            _stridePhase = Mathf.Repeat(_stridePhase + speed / Mathf.Max(0.2f, step) * Mathf.PI * dt, Mathf.PI * 2f);
            float s = Mathf.Sin(_stridePhase);
            float up = (s * s - 0.5f) * Mathf.Lerp(BobHeight.x, BobHeight.y, _strideRun);
            float side = Mathf.Sin(_stridePhase - 0.35f) * Mathf.Lerp(BobSway.x, BobSway.y, _strideRun);
            float nod = Mathf.Cos(2f * _stridePhase) * Mathf.Lerp(0.35f, 0.7f, _strideRun);
            return new Vector3(side, up, nod) * _strideAmp * HeadSway;
        }
        private bool _stepsHeard;
        private int _heelSide = 1;
        private static readonly Lively.Feel BobFeel = new Lively.Feel(3.4f, 0.55f, 0f);

        /// <summary>A foot came down: give the eyes a small push down and to that side.</summary>
        private void Heel(Vector3 at, float hard)
        {
            if (Seated || Perched || Orbit) return;
            _bob.Speed -= 0.11f + 0.12f * hard;
            // Keep the stride in step with the feet: a heel lands where the head is lowest.
            float landing = Mathf.Round(_stridePhase / Mathf.PI) * Mathf.PI;
            _stridePhase += (landing - _stridePhase) * 0.5f;
            _heelSide = -_heelSide;
            _roll.Speed += _heelSide * (1.6f + 2f * hard);
        }
    }
}
