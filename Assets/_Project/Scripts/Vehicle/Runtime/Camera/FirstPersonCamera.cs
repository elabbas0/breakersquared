using UnityEngine;
using UnityEngine.InputSystem;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The only player camera: driver's eyes at the vehicle seat, free mouse/right-stick look, and a small
    /// spring-damped head offset driven by chassis acceleration so bumps and braking are felt.
    /// The camera is NOT parented to the vehicle (keeps prefabs camera-free for networking).
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class FirstPersonCamera : MonoBehaviour
    {
        public VehicleController Target;
        [Header("Look")]
        public float MouseSensitivity = 0.12f;
        public float StickSensitivity = 160f;
        public float MaxYaw = 150f;
        public float MinPitch = -60f;
        public float MaxPitch = 70f;
        [Header("Head motion")]
        [Tooltip("Head displacement per m/s² of chassis acceleration (m).")]
        public float HeadSway = 0.004f;
        public float HeadMaxOffset = 0.06f;
        public float HeadStiffness = 120f;
        public float HeadDamping = 18f;

        private float _yaw, _pitch;
        private Vector3 _headOffset, _headVel, _lastVel;
        private bool _hasLastVel;

        private void LateUpdate()
        {
            if (Target == null || Target.Seat == null) return;

            Mouse mouse = Mouse.current;
            Gamepad gp = Gamepad.current;
            Keyboard kb = Keyboard.current;

            if (mouse != null && mouse.leftButton.wasPressedThisFrame) Cursor.lockState = CursorLockMode.Locked;
            if (kb != null && kb.escapeKey.wasPressedThisFrame) Cursor.lockState = CursorLockMode.None;
            Cursor.visible = Cursor.lockState != CursorLockMode.Locked;

            if (mouse != null && Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 d = mouse.delta.ReadValue();
                _yaw += d.x * MouseSensitivity;
                _pitch -= d.y * MouseSensitivity;
            }
            if (gp != null)
            {
                Vector2 r = gp.rightStick.ReadValue();
                if (r.sqrMagnitude > 0.01f)
                {
                    _yaw += r.x * StickSensitivity * Time.deltaTime;
                    _pitch -= r.y * StickSensitivity * Time.deltaTime;
                }
                if (gp.rightStickButton.wasPressedThisFrame) _yaw = _pitch = 0f;
            }
            if (mouse != null && mouse.middleButton.wasPressedThisFrame) _yaw = _pitch = 0f;
            _yaw = Mathf.Clamp(_yaw, -MaxYaw, MaxYaw);
            _pitch = Mathf.Clamp(_pitch, MinPitch, MaxPitch);

            // Head sway: spring towards -acceleration (inertia), in seat space.
            Transform seat = Target.Seat;
            Rigidbody body = Target.Body;
            float dt = Mathf.Max(1e-4f, Time.deltaTime);
            if (body != null)
            {
                Vector3 v = body.linearVelocity;
                Vector3 accel = _hasLastVel ? (v - _lastVel) / dt : Vector3.zero;
                _lastVel = v;
                _hasLastVel = true;
                accel = Vector3.ClampMagnitude(accel, 40f);
                Vector3 target = Vector3.ClampMagnitude(-seat.InverseTransformDirection(accel) * HeadSway, HeadMaxOffset);
                Vector3 force = (target - _headOffset) * HeadStiffness - _headVel * HeadDamping;
                _headVel += force * dt;
                _headOffset += _headVel * dt;
                _headOffset = Vector3.ClampMagnitude(_headOffset, HeadMaxOffset);
            }

            transform.SetPositionAndRotation(
                seat.TransformPoint(_headOffset),
                seat.rotation * Quaternion.Euler(_pitch, _yaw, 0f));
        }
    }
}
