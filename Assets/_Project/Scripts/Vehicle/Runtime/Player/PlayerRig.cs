using UnityEngine;
using UnityEngine.InputSystem;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Stand-in player: a walking capsule with a camera for eyes, able to climb into the truck and out again.
    /// No body model. Three views of one camera: on foot, in the driver's seat (<see cref="FirstPersonCamera"/>),
    /// and a third-person orbit for testing (Tab) that follows whichever of the two is current.
    /// Getting out does not touch the truck's controls: if the engine is running it stays running.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    [DefaultExecutionOrder(90)]
    public sealed class PlayerRig : MonoBehaviour
    {
        public Camera View;
        public FirstPersonCamera SeatCamera;
        public VehicleController Vehicle;
        public HaulerDriverInput Driver;

        [Header("Walking")]
        public float WalkSpeed = 1.8f;
        public float RunSpeed = 4.2f;
        public float Acceleration = 14f;
        public float JumpHeight = 0.5f;
        public float EyeHeight = 1.68f;
        public float MouseSensitivity = 0.12f;
        public float StickSensitivity = 160f;

        [Header("Getting in and out")]
        [Tooltip("How close to the driver's door you must stand (m).")]
        public float EnterRange = 2.6f;
        [Tooltip("Where you stand after getting out, relative to the seat: metres to the left of the truck.")]
        public float ExitSide = 1.9f;

        [Header("Third-person test camera (Tab)")]
        public float OrbitDistance = 9f;
        public float OrbitYaw = 35f;
        public float OrbitPitch = 16f;

        public bool Seated { get; private set; }
        public bool Orbit { get; private set; }
        /// <summary>True when standing close enough to the driver's door to get in.</summary>
        public bool CanEnter { get; private set; }

        private CharacterController _body;
        private float _yaw, _pitch, _vertical;
        private Vector3 _planar;

        private void Awake()
        {
            _body = GetComponent<CharacterController>();
            _yaw = transform.eulerAngles.y;
            if (View == null) View = Camera.main;
            if (SeatCamera != null) SeatCamera.enabled = false;
            if (Driver != null) Driver.Occupied = false;
        }

        /// <summary>Point on the ground beside the driver's door.</summary>
        private Vector3 DoorPoint()
        {
            Transform seat = Vehicle.Seat != null ? Vehicle.Seat : Vehicle.transform;
            return seat.position - Vehicle.transform.right * ExitSide;
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            Gamepad gp = Gamepad.current;
            float dt = Time.deltaTime;

            if (mouse != null && mouse.leftButton.wasPressedThisFrame) Cursor.lockState = CursorLockMode.Locked;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;
            Cursor.visible = Cursor.lockState != CursorLockMode.Locked;

            if (kb != null && kb.tabKey.wasPressedThisFrame)
            {
                Orbit = !Orbit;
                if (SeatCamera != null) SeatCamera.enabled = Seated && !Orbit;
            }

            if (Vehicle != null)
            {
                Vector3 door = DoorPoint();
                Vector3 flat = transform.position - door;
                flat.y = 0f;
                CanEnter = !Seated && flat.magnitude < EnterRange;
                bool use = (kb != null && kb.fKey.wasPressedThisFrame) || (gp != null && gp.buttonNorth.wasPressedThisFrame && !Seated);
                if (use)
                {
                    if (Seated) GetOut();
                    else if (CanEnter) GetIn();
                }
            }

            Vector2 look = Vector2.zero;
            if (mouse != null && Cursor.lockState == CursorLockMode.Locked) look += mouse.delta.ReadValue() * MouseSensitivity;
            if (gp != null) look += gp.rightStick.ReadValue() * (StickSensitivity * dt);

            if (Orbit)
            {
                OrbitYaw += look.x;
                OrbitPitch = Mathf.Clamp(OrbitPitch - look.y, -8f, 80f);
                if (mouse != null)
                {
                    float scroll = mouse.scroll.ReadValue().y;
                    if (Mathf.Abs(scroll) > 0.01f) OrbitDistance = Mathf.Clamp(OrbitDistance * (scroll > 0f ? 0.9f : 1.1f), 2.5f, 40f);
                }
            }
            else if (!Seated)
            {
                _yaw += look.x;
                _pitch = Mathf.Clamp(_pitch - look.y, -85f, 85f);
            }

            if (!Seated) Walk(kb, gp, dt);
        }

        private void Walk(Keyboard kb, Gamepad gp, float dt)
        {
            Vector2 move = Vector2.zero;
            bool run = false, jump = false;
            if (kb != null)
            {
                move.x = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
                move.y = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
                run = kb.leftShiftKey.isPressed;
                jump = kb.spaceKey.wasPressedThisFrame;
            }
            if (gp != null)
            {
                Vector2 s = gp.leftStick.ReadValue();
                if (s.sqrMagnitude > move.sqrMagnitude) move = s;
                run |= gp.leftStickButton.isPressed;
                jump |= gp.buttonSouth.wasPressedThisFrame;
            }
            move = Vector2.ClampMagnitude(move, 1f);
            float heading = Orbit ? OrbitYaw + (Vehicle != null && Seated ? Vehicle.transform.eulerAngles.y : 0f) : _yaw;
            Quaternion yaw = Quaternion.Euler(0f, heading, 0f);
            Vector3 wish = yaw * new Vector3(move.x, 0f, move.y) * (run ? RunSpeed : WalkSpeed);
            _planar = Vector3.MoveTowards(_planar, wish, Acceleration * dt);

            if (_body.isGrounded)
            {
                _vertical = -2f;
                if (jump) _vertical = Mathf.Sqrt(2f * JumpHeight * -Physics.gravity.y);
            }
            else _vertical += Physics.gravity.y * dt;

            _body.Move((_planar + Vector3.up * _vertical) * dt);
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
        }

        private void GetIn()
        {
            Seated = true;
            _body.enabled = false;
            _planar = Vector3.zero;
            if (Driver != null) Driver.Occupied = true;
            if (SeatCamera != null) SeatCamera.enabled = !Orbit;
        }

        private void GetOut()
        {
            Seated = false;
            if (Driver != null) Driver.Occupied = false;
            if (SeatCamera != null) SeatCamera.enabled = false;
            Vector3 door = DoorPoint();
            Vector3 from = door + Vector3.up * 3f;
            int mask = Vehicle != null ? (int)Vehicle.GroundMask : ~0;
            Vector3 ground = Physics.Raycast(from, Vector3.down, out RaycastHit hit, 12f, mask, QueryTriggerInteraction.Ignore) ? hit.point : door + Vector3.down * 2f;
            transform.position = ground + Vector3.up * 0.05f;
            _yaw = Vehicle != null ? Vehicle.transform.eulerAngles.y - 90f : _yaw;      // facing away from the door
            _pitch = 0f;
            _vertical = 0f;
            _body.enabled = true;
        }

        private void LateUpdate()
        {
            if (View == null) return;
            if (Orbit)
            {
                Vector3 pivot;
                float baseYaw = 0f;
                if (Seated && Vehicle != null)
                {
                    pivot = Vehicle.transform.TransformPoint(new Vector3(0f, 1.6f, -2.2f));
                    baseYaw = Vehicle.transform.eulerAngles.y;
                }
                else pivot = transform.position + Vector3.up * 1.2f;
                Quaternion rot = Quaternion.Euler(OrbitPitch, baseYaw + OrbitYaw, 0f);
                View.transform.SetPositionAndRotation(pivot - rot * Vector3.forward * OrbitDistance, rot);
            }
            else if (!Seated)
            {
                View.transform.SetPositionAndRotation(transform.position + Vector3.up * EyeHeight, Quaternion.Euler(_pitch, _yaw, 0f));
            }
            // Seated and not orbiting: FirstPersonCamera places the view.
        }
    }
}
