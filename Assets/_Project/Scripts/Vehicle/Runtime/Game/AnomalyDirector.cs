using System;
using System.Collections;
using System.Collections.Generic;
using Breaker.Core;
using Breaker.Net;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The unexplained things. Under the haulage runs a thread of them: the lamps dip, the wipers start by
    /// themselves, the compass swings, the clock is twelve minutes on, a text comes from 0000, something lands on
    /// the cab roof, there is a light among the trees, someone stands at the edge of the forest and is gone when
    /// looked at. Nothing chases anyone and nothing here hurts anyone.
    /// <para><see cref="AnomalyPacer"/> decides when (rarely, never early, never twice close together); this
    /// decides what suits the moment and plays it through what the game already has. Nothing happens twice in a
    /// session. Settings ▸ Anomalies: off, subtle (whispers only), normal, unsettling.</para>
    /// Made by <see cref="DeliveryGame"/> where the map has the story. In a developer build F9 plays the next
    /// whisper and F10 the next event.
    /// </summary>
    public sealed class AnomalyDirector : MonoBehaviour
    {
        /// <summary>Degrees the compass is being turned off true by something (0 almost always).</summary>
        public static float CompassSpin { get; private set; }

        private DeliveryGame _game;
        private PlayerRig _rig;
        private AnomalyPacer _pacer;
        private TimeOfDay _clock;
        private readonly HashSet<string> _done = new HashSet<string>();
        private readonly List<(string id, Func<bool> can, Func<IEnumerator> play)> _whispers = new List<(string, Func<bool>, Func<IEnumerator>)>();
        private readonly List<(string id, Func<bool> can, Func<IEnumerator> play)> _events = new List<(string, Func<bool>, Func<IEnumerator>)>();
        private bool _busy;

        private VehicleController Truck => _game != null ? _game.Truck : null;
        private VehicleElectrics Electrics => Truck != null ? Truck.GetComponent<VehicleElectrics>() : null;
        private bool Night => _clock != null && (_clock.Hours < 6.5f || _clock.Hours > 18.5f);

        private void Start()
        {
            _game = GetComponent<DeliveryGame>();
            _rig = _game != null ? _game.Player : null;
            _clock = FindFirstObjectByType<TimeOfDay>();
            var level = (AnomalyPacer.Level)Mathf.Clamp(PlayerPrefs.GetInt("settings.anomalies", (int)AnomalyPacer.Level.Normal), 0, 3);
            _pacer = new AnomalyPacer(Environment.TickCount, level);
            CompassSpin = 0f;

            // ---- whispers
            _whispers.Add(("flicker", () => Electrics != null && Electrics.Lights != LightSwitch.Off, Flicker));
            _whispers.Add(("wipers", () => Truck != null && Truck.GetComponent<VehicleCabin>() != null && !Truck.GetComponent<VehicleCabin>().Wipers && Weather.Rain < 0.05f, Wipers));
            _whispers.Add(("compass", () => true, Compass));
            _whispers.Add(("clock", () => _clock != null, Clock));
            _whispers.Add(("text", () => Phone.Instance != null, () => Once(() => Phone.Instance.Text("0000: DON'T STOP ON THE BRIDGE"))));
            _whispers.Add(("dome", () => Electrics != null && !Electrics.Dome && Night, Dome));
            _whispers.Add(("quiet", () => FindFirstObjectByType<AmbientAudio>() != null, Quiet));
            _whispers.Add(("hazard", () => Electrics != null && !Electrics.Hazard && Truck != null && Mathf.Abs(Truck.ForwardSpeed) < 1f, Hazard));
            // ---- events
            _events.Add(("roof", () => Truck != null && Mathf.Abs(Truck.ForwardSpeed) < 1.5f, Roof));
            _events.Add(("call", () => Phone.Instance != null && !Phone.Instance.Ringing && !Phone.Instance.InCall && Coverage.Bars > 0, UnknownCall));
            _events.Add(("lights", () => Night, ForestLights));
            _events.Add(("figure", () => true, Figure));
        }

        private void OnDestroy()
        {
            CompassSpin = 0f;
        }

        /// <summary>How well this moment suits: dark, wet, alone, out of coverage, slow.</summary>
        private float Suits()
        {
            float s = 0.1f;
            if (Night) s += 0.4f;
            s += 0.2f * Weather.Rain;
            if (Coverage.Bars == 0) s += 0.2f;
            NetSession net = NetSession.Instance;
            bool alone = net == null || !net.Online || (_rig != null && Vector3.Distance(_rig.transform.position, net.PeerPosition) > 150f);
            if (alone) s += 0.2f;
            if (Truck == null || Mathf.Abs(Truck.ForwardSpeed) < 3f) s += 0.1f;
            return Mathf.Clamp01(s);
        }

        private void Update()
        {
            if (_pacer == null || _game == null || !_game.enabled) return;
            AnomalyPacer.Kind kind = _pacer.Step(Time.deltaTime, Suits());
            if (BreakerBuild.Dev && Keyboard.current != null)
            {
                if (Keyboard.current.f9Key.wasPressedThisFrame && BreakerBuild.Dev) kind = AnomalyPacer.Kind.Whisper;
                if (Keyboard.current.f10Key.wasPressedThisFrame && BreakerBuild.Dev) kind = AnomalyPacer.Kind.Event;
            }
            if (kind == AnomalyPacer.Kind.None || _busy) return;
            var pool = kind == AnomalyPacer.Kind.Event ? _events : _whispers;
            // One that has not happened yet and that the moment allows; tried from a seeded place so sessions differ.
            int from = _pacer.Pick(pool.Count);
            for (int k = 0; k < pool.Count; k++)
            {
                (string id, Func<bool> can, Func<IEnumerator> play) = pool[(from + k) % pool.Count];
                if (_done.Contains(id) || !can()) continue;
                _done.Add(id);
                StartCoroutine(Run(play()));
                return;
            }
        }

        private IEnumerator Run(IEnumerator what)
        {
            _busy = true;
            yield return what;
            _busy = false;
        }

        private static IEnumerator Once(Action what)
        {
            what();
            yield break;
        }

        // ------------------------------------------------------------------ whispers

        private IEnumerator Flicker()
        {
            VehicleElectrics e = Electrics;
            if (e == null) yield break;
            LightSwitch was = e.Lights;
            float[] beats = { 0.07f, 0.11f, 0.05f, 0.3f, 0.06f, 0.09f };
            for (int i = 0; i < beats.Length; i++)
            {
                e.Lights = i % 2 == 0 ? LightSwitch.Off : was;
                yield return new WaitForSeconds(beats[i]);
            }
            e.Lights = was;
        }

        private IEnumerator Wipers()
        {
            VehicleCabin cab = Truck != null ? Truck.GetComponent<VehicleCabin>() : null;
            if (cab == null) yield break;
            cab.Wipers = true;
            yield return new WaitForSeconds(3.2f);
            cab.Wipers = false;
        }

        private IEnumerator Compass()
        {
            // The strip swings right round, slows, and settles true again.
            for (float t = 0f; t < 7f; t += Time.deltaTime)
            {
                float k = 1f - t / 7f;
                CompassSpin += 420f * k * k * Time.deltaTime;
                yield return null;
            }
            while (Mathf.Abs(Mathf.DeltaAngle(CompassSpin, 0f)) > 0.5f)
            {
                CompassSpin = Mathf.MoveTowardsAngle(CompassSpin, 0f, 90f * Time.deltaTime);
                yield return null;
            }
            CompassSpin = 0f;
        }

        private IEnumerator Clock()
        {
            _clock.Hours = Mathf.Repeat(_clock.Hours + 0.2f, 24f);         // twelve minutes, between one look and the next
            _clock.Apply();
            yield break;
        }

        private IEnumerator Dome()
        {
            VehicleElectrics e = Electrics;
            if (e == null) yield break;
            e.Dome = true;
            yield return new WaitForSeconds(4f);
            e.Dome = false;
        }

        private IEnumerator Quiet()
        {
            AmbientAudio air = FindFirstObjectByType<AmbientAudio>();
            if (air == null || air.Silenced) yield break;
            air.Silenced = true;                // birds and wind, all at once
            yield return new WaitForSeconds(22f);
            air.Silenced = false;
        }

        private IEnumerator Hazard()
        {
            VehicleElectrics e = Electrics;
            if (e == null) yield break;
            e.Hazard = true;
            yield return new WaitForSeconds(2.4f);
            e.Hazard = false;
        }

        // ------------------------------------------------------------------ events

        /// <summary>Something heavy lands on the cab roof: the suspension really takes it, and gives it back when it leaves.</summary>
        private IEnumerator Roof()
        {
            VehicleController truck = Truck;
            if (truck == null || truck.Body == null) yield break;
            Rigidbody body = truck.Body;
            Vector3 roof = truck.transform.TransformPoint(new Vector3(0f, 2.6f, 1.2f));
            body.AddForceAtPosition(Vector3.down * 190f * 6f, roof, ForceMode.Impulse);      // 190 kg, dropped
            for (float t = 0f; t < 9f; t += Time.fixedDeltaTime)
            {
                if (truck == null) yield break;
                body.AddForceAtPosition(Vector3.down * 190f * 9.81f, truck.transform.TransformPoint(new Vector3(0f, 2.6f, 1.2f - t * 0.12f)), ForceMode.Force);
                yield return new WaitForFixedUpdate();
            }
            body.AddForceAtPosition(Vector3.up * 190f * 2.5f, truck.transform.TransformPoint(new Vector3(0f, 2.6f, 0.2f)), ForceMode.Impulse);
        }

        private IEnumerator UnknownCall()
        {
            Phone.Instance.Call("anomaly.names", "0000", null);
            yield break;
        }

        /// <summary>A light deep among the trees, drifting, that is not there once anyone goes to look.</summary>
        private IEnumerator ForestLights()
        {
            Camera cam = Camera.main;
            if (cam == null) yield break;
            Vector3 side = cam.transform.right * (UnityEngine.Random.value < 0.5f ? -1f : 1f);
            Vector3 at = cam.transform.position + (side * 0.8f + cam.transform.forward * 0.6f).normalized * 130f;
            if (Physics.Raycast(at + Vector3.up * 80f, Vector3.down, out RaycastHit hit, 200f, ~(1 << 2), QueryTriggerInteraction.Ignore)) at = hit.point;
            GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(orb.GetComponent<Collider>());
            orb.transform.localScale = Vector3.one * 0.35f;
            Shader unlit = Shader.Find("HDRP/Unlit");
            Renderer r = orb.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (unlit != null) { r.material = new Material(unlit); r.material.SetColor("_UnlitColor", new Color(1f, 0.82f, 0.5f) * 9f); }
            for (float t = 0f; t < 40f; t += Time.deltaTime)
            {
                Vector3 p = at + new Vector3(Mathf.Sin(t * 0.21f) * 9f, 1.7f + Mathf.Sin(t * 0.5f) * 0.5f, Mathf.Cos(t * 0.17f) * 7f);
                orb.transform.position = p;
                if (Vector3.Distance(cam.transform.position, p) < 60f) break;        // gone before anyone gets there
                yield return null;
            }
            Destroy(orb);
        }

        /// <summary>Someone at the edge of the trees, out to one side. Looked at for more than a moment, or approached, there is nobody.</summary>
        private IEnumerator Figure()
        {
            Camera cam = Camera.main;
            GameObject model = Resources.Load<GameObject>("Characters/driver");
            if (cam == null || model == null) yield break;
            // Out of sight to start with: behind and to one side.
            Vector3 dir = (-cam.transform.forward * 0.4f + cam.transform.right * (UnityEngine.Random.value < 0.5f ? -1f : 1f)).normalized;
            Vector3 at = cam.transform.position + dir * 70f;
            if (!Physics.Raycast(at + Vector3.up * 60f, Vector3.down, out RaycastHit hit, 160f, ~(1 << 2), QueryTriggerInteraction.Ignore)) yield break;
            GameObject figure = Instantiate(model, hit.point, Quaternion.LookRotation(new Vector3(-dir.x, 0f, -dir.z)));
            figure.name = "Someone";
            foreach (Animator a in figure.GetComponentsInChildren<Animator>()) a.enabled = false;
            // Arms down from the T pose, as a person stands.
            foreach (Transform b in figure.GetComponentsInChildren<Transform>())
            {
                if (b.name == "upper_arm_L") b.rotation = Quaternion.AngleAxis(-78f, figure.transform.forward) * b.rotation;
                if (b.name == "upper_arm_R") b.rotation = Quaternion.AngleAxis(78f, figure.transform.forward) * b.rotation;
            }
            float seen = 0f;
            for (float t = 0f; t < 90f; t += Time.deltaTime)
            {
                Vector3 to = figure.transform.position + Vector3.up * 1.4f - cam.transform.position;
                float d = to.magnitude;
                if (Vector3.Dot(to / d, cam.transform.forward) > 0.975f) seen += Time.deltaTime;
                if (seen > 0.7f || d < 28f) break;
                yield return null;
            }
            Destroy(figure);
        }
    }
}
