using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>
    /// The air is never empty in a forest: midges, seed fluff, dust in the light. A few dozen soft specks drift round
    /// the camera, each too faint to notice alone; together they are the difference between a still picture and a
    /// place. They ride on the camera, so there are the same few everywhere, and they take their light from the
    /// scene behind them (the smoke's shader), so they are dim in shade and catch the sun in the open.
    /// </summary>
    public sealed class AirMotes : MonoBehaviour
    {
        public int Count = 70;
        [Tooltip("How far round the camera they fill (m).")]
        public float Reach = 14f;
        [Range(0f, 1f)] public float Opacity = 0.35f;

        private Material _material;
        private Texture2D _dot;

        private void Start()
        {
            Shader shader = Shader.Find("Breaker/ParticleSmoke");
            if (shader == null || !shader.isSupported) { enabled = false; return; }
            const int n = 32;
            _dot = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "Mote", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f, a = Mathf.Clamp01(1f - (u * u + v * v));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(255f * a * a));
                }
            _dot.SetPixels32(px);
            _dot.Apply(true, true);
            _material = new Material(shader) { name = "AirMotes" };
            _material.SetTexture("_MainTex", _dot);
            _material.SetFloat("_Brightness", 2.4f);
            _material.SetFloat("_Soft", 0.3f);

            var go = new GameObject("AirMotes");
            go.transform.SetParent(transform, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.35f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.045f);
            main.startColor = new Color(0.95f, 0.93f, 0.85f, Opacity);
            main.maxParticles = Count * 2;
            main.gravityModifier = -0.005f;
            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = Count / 7f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = Reach;
            ParticleSystem.NoiseModule noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.35f;
            noise.frequency = 0.4f;
            noise.scrollSpeed = 0.2f;
            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            col.color = fade;
            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.sharedMaterial = _material;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.receiveShadows = false;
            ps.Play();
        }

        private void OnDestroy()
        {
            if (_material != null) Destroy(_material);
            if (_dot != null) Destroy(_dot);
        }
    }
}
