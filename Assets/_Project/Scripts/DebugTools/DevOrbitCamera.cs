using Breaker.Vehicle;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Breaker.DebugTools
{
    /// <summary>
    /// Dev-only orbit camera (F3 toggles). Disables the first-person camera while active.
    /// Right mouse = orbit, wheel = zoom. Not available in shipping builds' gameplay.
    /// </summary>
    [DefaultExecutionOrder(110)]
    public sealed class DevOrbitCamera : MonoBehaviour
    {
        public VehicleController Target;
        public FirstPersonCamera FirstPerson;
        public bool Active;
        public float Distance = 7f;
        public float Yaw = 30f;
        public float Pitch = 18f;
        public float OrbitSpeed = 0.25f;

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.f3Key.wasPressedThisFrame)
            {
                Active = !Active;
                if (FirstPerson != null) FirstPerson.enabled = !Active;
            }
        }

        private void LateUpdate()
        {
            if (!Active || Target == null) return;
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                if (mouse.rightButton.isPressed)
                {
                    Vector2 d = mouse.delta.ReadValue();
                    Yaw += d.x * OrbitSpeed;
                    Pitch = Mathf.Clamp(Pitch - d.y * OrbitSpeed, -10f, 85f);
                }
                float scroll = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) Distance = Mathf.Clamp(Distance * (scroll > 0f ? 0.9f : 1.1f), 2f, 40f);
            }
            Transform t = Target.transform;
            Vector3 pivot = t.position + Vector3.up * 0.6f;
            Quaternion rot = Quaternion.Euler(Pitch, t.eulerAngles.y + Yaw, 0f);
            transform.SetPositionAndRotation(pivot - rot * Vector3.forward * Distance, rot);
        }
    }
}
