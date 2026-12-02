using UnityEngine;
using UnityEngine.UIElements;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Getting a truck back when it cannot be driven out: on its side, in the lake, bellied in a bog with nothing to
    /// winch to. It is in the pause menu (<i>Recover vehicle</i>), not on a key, and it is not free: the screen goes
    /// black, the truck is stood up at the last place it was safely on its wheels, the recovery crew is paid for and
    /// the day has moved on by the time the picture comes back. So it is a choice, not a way of driving.
    /// <para>While a truck is being driven this remembers where it last stood right: upright, all wheels down,
    /// moving, not in mud and not in water. Every truck gets one from <see cref="DeliveryGame"/>.</para>
    /// </summary>
    public sealed class VehicleRecovery : MonoBehaviour
    {
        [Tooltip("What a recovery costs.")]
        public int Cost = 180;
        [Tooltip("Hours of the day it takes.")]
        public float Hours = 0.75f;
        [Tooltip("Seconds for the screen to go dark, and to come back.")]
        public float Fade = 0.9f;

        /// <summary>A recovery is under way (the screen is dark or darkening).</summary>
        public static bool Busy { get; private set; }
        /// <summary>How many recoveries have been paid for since the game started.</summary>
        public static int Count { get; private set; }

        private VehicleController _vehicle;
        private Vector3 _safeAt;
        private Quaternion _safeFacing;
        private bool _hasSafe;
        private float _next;

        private void Awake()
        {
            _vehicle = GetComponent<VehicleController>();
        }

        private void Start()
        {
            // Where it was parked is safe until somewhere better is found.
            _safeAt = transform.position;
            _safeFacing = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            _hasSafe = true;
        }

        private void FixedUpdate()
        {
            if (_vehicle == null || _vehicle.Sim == null || Time.time < _next) return;
            _next = Time.time + 1.5f;
            if (transform.up.y < 0.92f || Mathf.Abs(_vehicle.ForwardSpeed) < 1.5f || transform.position.y < 0.3f) return;      // water stands at 0
            WheelRuntime[] wheels = _vehicle.Wheels;
            for (int i = 0; i < _vehicle.Sim.Wheels.Length && i < wheels.Length; i++)
            {
                if (!_vehicle.Sim.Wheels[i].Grounded) return;
                if (wheels[i].Surface != null && wheels[i].Surface.Mud > 0.4f) return;
            }
            _safeAt = transform.position;
            _safeFacing = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            _hasSafe = true;
        }

        /// <summary>Recover this truck. False if one is already being recovered.</summary>
        public bool Recover(DeliveryGame game)
        {
            if (Busy || _vehicle == null || !_hasSafe) return false;
            Busy = true;
            StartCoroutine(Run(game));
            return true;
        }

        private System.Collections.IEnumerator Run(DeliveryGame game)
        {
            // A black sheet over everything the game draws.
            BreakerHud hud = FindFirstObjectByType<BreakerHud>();
            UIDocument doc = hud != null ? hud.GetComponent<UIDocument>() : null;
            VisualElement black = null;
            if (doc != null && doc.rootVisualElement != null)
            {
                black = MenuUi.Fill(new VisualElement { pickingMode = PickingMode.Ignore });
                black.style.backgroundColor = Color.black;
                black.style.opacity = 0f;
                doc.rootVisualElement.Add(black);
            }
            float volume = AudioListener.volume;
            for (float t = 0f; t < Fade; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / Fade);
                if (black != null) { black.style.opacity = k; black.BringToFront(); }
                AudioListener.volume = volume * (1f - k);
                yield return null;
            }
            if (black != null) black.style.opacity = 1f;

            // In the dark: the truck is back on its wheels where it last stood right, the bill is paid, time has passed.
            Rigidbody body = _vehicle.Body;
            Vector3 at = _safeAt + Vector3.up * 0.35f;
            body.position = at;
            body.rotation = _safeFacing;
            transform.SetPositionAndRotation(at, _safeFacing);
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            _vehicle.Sim.Reset(_vehicle.Sim.Engine.Running);
            for (int i = 0; i < _vehicle.Wheels.Length; i++) _vehicle.Wheels[i].PrevStrutTopVelocity = Vector3.zero;
            if (game != null) game.Charge(Cost, "RECOVERY");
            Count++;
            TimeOfDay clock = FindFirstObjectByType<TimeOfDay>();
            if (clock != null) { clock.Hours = Mathf.Repeat(clock.Hours + Hours, 24f); clock.Apply(); }
            yield return new WaitForSecondsRealtime(0.7f);

            for (float t = 0f; t < Fade; t += Time.unscaledDeltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / Fade);
                if (black != null) { black.style.opacity = 1f - k; black.BringToFront(); }
                AudioListener.volume = volume * k;
                yield return null;
            }
            AudioListener.volume = volume;
            black?.RemoveFromHierarchy();
            Busy = false;
        }

        private void OnDisable()
        {
            Busy = false;
        }
    }
}
