using Breaker.Vehicle.Sim;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Diesel exhaust plume. A warm diesel that is running properly shows almost nothing: a faint shimmer of haze
    /// at the pipe. Smoke you can see means something: blue-white while the engine is cold or being cranked, black
    /// for a second when the pedal goes down faster than the turbo can follow, black for as long as it is lugged
    /// at low revs. A stall or a shut-down leaves one last breath.
    /// <para>It is one continuous stream, not puffs. Several hundred soft, nearly transparent sprites a second
    /// leave the pipe a few millimetres apart, each far too faint to be seen alone; together they are a jet that
    /// slows, billows to a dozen times its width, leans with the wind, rises and thins away. How opaque each sprite
    /// is follows from how many overlap, so the stream looks as dense as the engine says and no denser.
    /// <see cref="SmokeMode.Both"/> adds HDRP fog volumes under the heavy smoke; they are off by default.</para>
    /// <para>The smoke meets the world: it cannot pass through the ground, this truck or another one (<see cref="Obstacles"/>);
    /// it gathers against a surface and creeps along it. It is kept thin enough to see through.</para>
    /// <para>The plume is volumetric: each puff is an HDRP Local Volumetric Fog volume, so the smoke is lit by the
    /// sun and by the truck's own lamps, casts and receives volumetric shadow, and has no billboard edges. It needs
    /// Volumetric Fog switched on in the scene's Fog override (the scene builder does that) and Volumetrics enabled
    /// in the HDRP asset. <see cref="SmokeMode.Billboards"/> is the fallback where that is not available.</para>
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    [DefaultExecutionOrder(85)]
    public sealed class VehicleExhaust : MonoBehaviour
    {
        public enum SmokeMode { Volumetric, Billboards, Both }

        public VehicleController Vehicle;
        public SmokeMode Mode = SmokeMode.Billboards;
        [Tooltip("Transparent, lit, soft-blob material (made by the scene builder).")]
        public Material SmokeMaterial;
        [Tooltip("Heat-shimmer material (Breaker/HeatShimmer, made by the scene builder). None = found by name at start.")]
        public Material ShimmerMaterial;
        [Tooltip("How strongly the hot gas bends the view behind it at full load (0 = no shimmer).")]
        [Range(0f, 2f)] public float Shimmer = 0.6f;
        [Tooltip("Shimmer of a warm engine ticking over, as a share of full load.")]
        [Range(0f, 1f)] public float IdleShimmer = 0.15f;
        [Tooltip("Tailpipe mouth, vehicle space.")]
        public Vector3 Outlet = new Vector3(1.02f, 0.70f, 0.76f);
        [Tooltip("Direction the gas leaves, vehicle space.")]
        public Vector3 Direction = new Vector3(0.9f, -0.35f, -0.2f);

        [Header("Look")]
        public Color CleanSmoke = new Color(0.36f, 0.37f, 0.39f);
        public Color ColdSmoke = new Color(0.50f, 0.52f, 0.56f);
        public Color Soot = new Color(0.035f, 0.035f, 0.04f);
        [Range(0f, 2f)] public float Density = 0.45f;
        [Tooltip("Brightness of the smoke against what is around it (1 = a pale haze about as bright as its surroundings).")]
        [Range(0f, 3f)] public float SmokeBrightness = 1f;
        [Tooltip("Most opaque a single sprite may be. Low, so the truck and the ground stay visible through the plume.")]
        [Range(0.02f, 0.6f)] public float MaxSpriteAlpha = 0.11f;
        [Tooltip("Seconds for a cold engine to stop hazing.")]
        public float WarmUpTime = 22f;
        [Tooltip("Opacity of the exhaust of a warm engine at full work with nothing wrong (0 = invisible).")]
        [Range(0f, 0.1f)] public float CleanHaze = 0.014f;
        [Tooltip("Opacity of the wisp a warm engine shows at tick-over: slow gas hangs at the pipe, so it is seen there and gone once the engine is working.")]
        [Range(0f, 0.3f)] public float IdleHaze = 0.12f;
        [Tooltip("Smoke thinner than this is left to the particles; above it the fog volumes join in.")]
        [Range(0f, 0.3f)] public float VolumeThreshold = 0.05f;

        [Header("Stream")]
        [Tooltip("Sprites per second at tick-over and at full speed. Every sprite is tested against the world each frame, so this is the cost of the plume: keep it low.")]
        public Vector2 SpritesPerSecond = new Vector2(40f, 85f);
        [Tooltip("Width of the stream at the pipe (m).")]
        public float NozzleSize = 0.09f;
        [Tooltip("How many times wider the smoke is by the time it fades.")]
        public float Spread = 20f;
        public Vector2 SpriteLife = new Vector2(2.6f, 4.2f);
        [Tooltip("How much the air tears at the plume (0 = a smooth vapour, 1 = ragged).")]
        [Range(0f, 1f)] public float Turbulence = 0.3f;
        [Tooltip("Draw each sprite as one soft round puff instead of the ragged sprite sheet.")]
        public bool SoftSprite = true;

        [Header("Obstacles")]
        [Tooltip("What the smoke cannot pass through: ground, trucks, walls. It piles against them and slides along.")]
        public LayerMask Obstacles = ~(1 << 2);
        [Tooltip("How close a puff's centre comes to a surface, as a share of its radius.")]
        [Range(0.05f, 1f)] public float ContactRadius = 0.35f;
        [Tooltip("Speed kept along a surface after touching it (0 = sticks, 1 = slides freely).")]
        [Range(0f, 1f)] public float Slide = 0.6f;

        [Header("Volumetric plume")]
        [Tooltip("Fog volumes in the pool. Each puff uses one for its whole life.")]
        [Range(8, 64)] public int MaxPuffs = 56;
        [Tooltip("Puff diameter as it leaves the pipe and when it has spread (m). Smaller than about 0.3 m aliases in the fog grid.")]
        public Vector2 PuffSize = new Vector2(0.32f, 2.4f);
        public Vector2 PuffLife = new Vector2(2.4f, 4.2f);
        [Tooltip("How much longer than wide each volume is, along the flow.")]
        public float Stretch = 1.7f;
        [Tooltip("Air movement (world, m/s). The plume drifts and leans with it.")]
        public Vector3 Wind = new Vector3(0.5f, 0f, 0.25f);
        [Tooltip("How fast hot gas climbs once it has slowed (m/s).")]
        public float Rise = 0.55f;
        [Tooltip("Lumpy density texture inside every puff. Off = plain soft boxes.")]
        public bool NoiseMask = true;

        private sealed class Puff
        {
            public LocalVolumetricFog Fog;
            public Transform T;
            public Vector3 Vel;
            public float Age, Life, Size0, Size1, Depth;      // Depth = optical depth through the middle when new
            public Color Albedo;
            public Quaternion Spin;
        }

        private Puff[] _puffs;
        private int _nextPuff;
        private float _puffDebt;
        private static Texture3D _mask;
        private Material _softMaterial, _smoke, _shimmerMat;
        private Texture2D _softTexture, _shimmerNoise;
        private ParticleSystem _heatPs;
        private float _heat, _heatEmit;
        private static readonly int BrightnessId = Shader.PropertyToID("_Brightness");

        private ParticleSystem _ps;
        private float _emit, _soot, _cold = 1f, _lastThrottle;
        private bool _wasRunning;
        private float _ranFor;

        private void Awake() { if (Vehicle == null) Vehicle = GetComponent<VehicleController>(); }

        private bool Billboards => Mode != SmokeMode.Volumetric;
        private bool Volumes => Mode != SmokeMode.Billboards;

        /// <summary>A lumpy ball of density: alpha is density, RGB white. Tiles nowhere; each puff shows it once.</summary>
        private static Texture3D Mask()
        {
            if (_mask != null) return _mask;
            const int n = 24;
            var tex = new Texture3D(n, n, n, TextureFormat.RGBA32, false) { name = "SmokePuffMask", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[n * n * n];
            var rnd = new System.Random(4310);
            const int g = 5;
            var lattice = new float[g * g * g];
            for (int i = 0; i < lattice.Length; i++) lattice[i] = (float)rnd.NextDouble();
            for (int z = 0; z < n; z++)
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        Vector3 p = new Vector3((x + 0.5f) / n, (y + 0.5f) / n, (z + 0.5f) / n);
                        Vector3 q = p * (g - 1);
                        int x0 = Mathf.Min(g - 2, (int)q.x), y0 = Mathf.Min(g - 2, (int)q.y), z0 = Mathf.Min(g - 2, (int)q.z);
                        float fx = Mathf.SmoothStep(0f, 1f, q.x - x0), fy = Mathf.SmoothStep(0f, 1f, q.y - y0), fz = Mathf.SmoothStep(0f, 1f, q.z - z0);
                        float L(int a, int b, int c) => lattice[(z0 + c) * g * g + (y0 + b) * g + x0 + a];
                        float lump = Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(L(0, 0, 0), L(1, 0, 0), fx), Mathf.Lerp(L(0, 1, 0), L(1, 1, 0), fx), fy),
                                                Mathf.Lerp(Mathf.Lerp(L(0, 0, 1), L(1, 0, 1), fx), Mathf.Lerp(L(0, 1, 1), L(1, 1, 1), fx), fy), fz);
                        float r = (p - Vector3.one * 0.5f).magnitude * 2f;                    // 0 centre .. 1 face
                        float ball = Mathf.Clamp01(1f - r / (0.62f + 0.38f * lump));
                        byte a8 = (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(Mathf.Pow(ball, 0.8f) * (0.45f + 0.9f * lump)));
                        px[(z * n + y) * n + x] = new Color32(255, 255, 255, a8);
                    }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _mask = tex;
            return tex;
        }

        /// <summary>The smoke material with one soft round puff as its sprite: dense in the middle, fading to nothing well before the edge, faintly uneven.</summary>
        private Material SoftMaterial()
        {
            if (_softMaterial != null) return _softMaterial;
            const int n = 128;
            _softTexture = new Texture2D(n, n, TextureFormat.RGBA32, true) { name = "SmokeSoftPuff", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float u = (x + 0.5f) / n * 2f - 1f, v = (y + 0.5f) / n * 2f - 1f;
                    float lobes = 0.86f + 0.14f * Mathf.PerlinNoise(u * 1.6f + 9.3f, v * 1.6f + 4.1f) * 2f;      // a round puff, not a perfect disc
                    float r = Mathf.Sqrt(u * u + v * v) / lobes;
                    float a = Mathf.Clamp01(1f - r * r);
                    a = a * a * (0.85f + 0.3f * Mathf.PerlinNoise(u * 2.7f + 1.7f, v * 2.7f + 6.2f));
                    px[y * n + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(a)));
                }
            _softTexture.SetPixels32(px);
            _softTexture.Apply(true, true);
            _softMaterial = new Material(_smoke) { name = _smoke.name + " (soft)" };
            foreach (string prop in new[] { "_BaseColorMap", "_BaseMap", "_MainTex" })
                if (_softMaterial.HasProperty(prop)) _softMaterial.SetTexture(prop, _softTexture);
            return _softMaterial;
        }

        private void BuildPuffs()
        {
            var holder = new GameObject("ExhaustPlume");               // not parented: puffs live in the world, not on the truck
            holder.hideFlags = HideFlags.DontSave;
            _plumeRoot = holder;
            _puffs = new Puff[Mathf.Clamp(MaxPuffs, 8, 64)];
            for (int i = 0; i < _puffs.Length; i++)
            {
                var go = new GameObject("puff_" + i);
                go.transform.SetParent(holder.transform, false);
                go.SetActive(false);
                LocalVolumetricFog fog = go.AddComponent<LocalVolumetricFog>();
                LocalVolumetricFogArtistParameters p = fog.parameters;
                p.scaleMode = LocalVolumetricFogScaleMode.ScaleInvariant;
                p.blendingMode = LocalVolumetricFogBlendingMode.Additive;
                p.falloffMode = LocalVolumetricFogFalloffMode.Exponential;
                p.maskMode = LocalVolumetricFogMaskMode.Texture;
                p.volumeMask = NoiseMask ? Mask() : null;
                p.textureTiling = Vector3.one;
                p.textureScrollingSpeed = Vector3.zero;
                p.positiveFade = p.negativeFade = Vector3.one * (NoiseMask ? 0.25f : 0.5f);
                p.invertFade = false;
                p.distanceFadeStart = 350f;
                p.distanceFadeEnd = 450f;
                p.size = Vector3.one * PuffSize.x;
                p.meanFreePath = 100f;
                fog.parameters = p;
                _puffs[i] = new Puff { Fog = fog, T = go.transform, Life = -1f };
            }
        }

        private GameObject _plumeRoot;

        private void OnDestroy()
        {
            if (_plumeRoot != null) Destroy(_plumeRoot);
            if (_softMaterial != null) Destroy(_softMaterial);
            if (_softTexture != null) Destroy(_softTexture);
            if (_smoke != null && _smoke != SmokeMaterial) Destroy(_smoke);
            if (_shimmerMat != null && _shimmerMat != ShimmerMaterial) Destroy(_shimmerMat);
            if (_shimmerNoise != null) Destroy(_shimmerNoise);
        }

        private void SpawnPuff(Vector3 pos, Vector3 vel, float depth, Color albedo, float sizeScale, float lifeScale)
        {
            if (_puffs == null) return;
            Puff p = _puffs[_nextPuff];
            _nextPuff = (_nextPuff + 1) % _puffs.Length;      // the oldest goes first: it is the faintest
            p.Age = 0f;
            p.Life = Random.Range(PuffLife.x, PuffLife.y) * lifeScale;
            p.Size0 = PuffSize.x * Random.Range(0.85f, 1.2f);
            p.Size1 = PuffSize.y * Random.Range(0.75f, 1.3f) * sizeScale;
            p.Depth = depth;
            p.Albedo = albedo;
            p.Vel = vel;
            // Laid along the flow with a random roll about it: a stream, not a tumbling ball.
            Vector3 along = vel.sqrMagnitude > 1e-4f ? vel.normalized : Vector3.forward;
            p.Spin = Quaternion.LookRotation(along, Random.onUnitSphere) ;
            p.T.SetPositionAndRotation(pos, p.Spin);
            if (!p.T.gameObject.activeSelf) p.T.gameObject.SetActive(true);
        }

        private void StepPuffs(float dt)
        {
            if (_puffs == null) return;
            for (int i = 0; i < _puffs.Length; i++)
            {
                Puff p = _puffs[i];
                if (p.Life <= 0f) continue;
                p.Age += dt;
                float u = p.Age / p.Life;
                if (u >= 1f)
                {
                    p.Life = -1f;
                    p.T.gameObject.SetActive(false);
                    continue;
                }
                // The jet stalls against still air in a metre or two, then the puff is carried by the wind and its own heat.
                Vector3 drift = Wind + Vector3.up * (Rise * Mathf.Clamp01(p.Age / 0.8f));
                p.Vel = Vector3.Lerp(p.Vel, drift, 1f - Mathf.Exp(-dt * 2.4f));
                // Something in the way: the puff does not pass through, it loses what was carrying it into the surface and spreads along it.
                float reach = p.Vel.magnitude * dt;
                float ball = 0.5f * ContactRadius * Mathf.Lerp(p.Size0, p.Size1, Mathf.Clamp01(u * 2f));
                if (reach > 1e-5f && Physics.SphereCast(p.T.position, Mathf.Max(0.03f, ball), p.Vel / (reach / dt), out RaycastHit wall, reach + 0.02f, Obstacles, QueryTriggerInteraction.Ignore))
                    p.Vel = (p.Vel - wall.normal * Mathf.Min(0f, Vector3.Dot(p.Vel, wall.normal))) * Slide;
                p.T.position += p.Vel * dt;
                p.T.rotation = p.Spin;

                float grow = 1f - Mathf.Exp(-u * 3.2f);                                       // fast at first, then it just hangs
                float size = Mathf.Lerp(p.Size0, p.Size1, grow / (1f - Mathf.Exp(-3.2f)));
                // The same soot spread through a bigger ball, and mixing away: thin in, thick, then gone.
                float depth = p.Depth * Mathf.Clamp01(p.Age / 0.12f) * Mathf.Pow(p.Size0 / size, 0.9f) * Mathf.Pow(1f - u, 1.4f) * Density;
                LocalVolumetricFogArtistParameters fp = p.Fog.parameters;
                // Stretched along the flow while the jet still has speed, rounding off as it stalls and spreads.
                fp.size = new Vector3(size, size, size * Mathf.Lerp(Stretch, 1.15f, grow));
                fp.albedo = p.Albedo;
                fp.meanFreePath = Mathf.Clamp(size / Mathf.Max(1e-4f, depth), 0.05f, 2000f);
                p.Fog.parameters = fp;
            }
        }

        private void Start()
        {
            VehicleSim sim0 = Vehicle.Sim;
            _wasRunning = sim0 != null && sim0.Engine.Running;
            _cold = _wasRunning ? 0.2f : 0.6f;
            if (Volumes) BuildPuffs();
            BuildShimmer();
            if (!Billboards) return;
            // The sprites need a shader that honours each particle's own colour and fade; HDRP's stock ones do not.
            _smoke = SmokeMaterial;
            Shader own = Shader.Find("Breaker/ParticleSmoke");
            if (own != null && !own.isSupported)
            {
                Debug.LogWarning($"{name}: shader Breaker/ParticleSmoke did not compile (see the Console); no exhaust smoke.", this);
                _smoke = null;
            }
            else if (own != null && (_smoke == null || _smoke.shader != own))
            {
                Texture sprite = _smoke == null ? null : _smoke.HasProperty("_MainTex") ? _smoke.GetTexture("_MainTex") : _smoke.HasProperty("_BaseColorMap") ? _smoke.GetTexture("_BaseColorMap") : null;
                _smoke = new Material(own) { name = "ExhaustSmoke (runtime)" };
                if (sprite != null) _smoke.SetTexture("_MainTex", sprite);
            }
            var go = new GameObject("ExhaustSmoke");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Outlet;
            _ps = go.AddComponent<ParticleSystem>();
            _ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = _ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.startLifetime = 3f;
            main.startSize = NozzleSize * Spread;
            main.gravityModifier = -0.045f;              // hot gas rises
            main.maxParticles = 450;
            main.flipRotation = 0.5f;
            ParticleSystem.EmissionModule em = _ps.emission;
            em.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = _ps.shape;
            shape.enabled = false;

            // Size: fast at first as the jet entrains air, then it just hangs and drifts.
            float Grow(float u) => (1f + (Spread - 1f) * (1f - Mathf.Exp(-3f * u)) / (1f - Mathf.Exp(-3f))) / Spread;
            var sizeCurve = new AnimationCurve();
            for (int k = 0; k <= 8; k++) sizeCurve.AddKey(k / 8f, Grow(k / 8f));
            ParticleSystem.SizeOverLifetimeModule size = _ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            // Opacity: the same smoke spread over a growing disc, and mixing away. Never a hard start or end.
            ParticleSystem.ColorOverLifetimeModule col = _ps.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            float[] at = { 0f, 0.02f, 0.08f, 0.2f, 0.4f, 0.65f, 0.85f, 1f };
            var alphaKeys = new GradientAlphaKey[at.Length];
            for (int k = 0; k < at.Length; k++)
            {
                float u = at[k];
                float a = Mathf.Clamp01(u / 0.02f) * Mathf.Pow(Grow(u) * Spread, -1.2f) * Mathf.Pow(1f - u, 1.2f);
                alphaKeys[k] = new GradientAlphaKey(Mathf.Clamp01(a), u);
            }
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, alphaKeys);
            col.color = grad;

            ParticleSystem.LimitVelocityOverLifetimeModule lim = _ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.limit = 0.3f;                            // the jet stalls in still air within a metre or two
            lim.dampen = 0.07f;

            ParticleSystem.VelocityOverLifetimeModule drift = _ps.velocityOverLifetime;
            drift.enabled = true;
            drift.space = ParticleSystemSimulationSpace.World;
            drift.x = Wind.x;
            drift.y = Wind.y;
            drift.z = Wind.z;

            ParticleSystem.NoiseModule noise = _ps.noise;
            noise.enabled = true;
            noise.separateAxes = false;
            // Slow, wide eddies only: diesel vapour billows and thins, it does not crumple.
            noise.strength = new ParticleSystem.MinMaxCurve(Mathf.Max(0.01f, Turbulence), new AnimationCurve(new Keyframe(0f, 0.1f), new Keyframe(0.3f, 0.6f), new Keyframe(1f, 1f)));
            noise.frequency = Mathf.Lerp(0.12f, 0.5f, Turbulence);
            noise.octaveCount = Turbulence > 0.6f ? 2 : 1;
            noise.scrollSpeed = 0.15f + 0.3f * Turbulence;
            noise.damping = true;

            ParticleSystem.RotationOverLifetimeModule rot = _ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.15f - 0.4f * Turbulence, 0.15f + 0.4f * Turbulence);

            // The plume meets the world: ground, this truck, other trucks. Every particle is tested (the cheaper modes only
            // see static colliders, and trucks move); it keeps no bounce, so it gathers against a surface and creeps along it.
            ParticleSystem.CollisionModule hit = _ps.collision;
            hit.enabled = true;
            hit.type = ParticleSystemCollisionType.World;
            hit.mode = ParticleSystemCollisionMode.Collision3D;
            hit.quality = ParticleSystemCollisionQuality.High;
            hit.collidesWith = Obstacles;
            hit.enableDynamicColliders = true;
            hit.bounce = 0f;
            hit.dampen = 1f - Slide;
            hit.lifetimeLoss = 0f;
            hit.minKillSpeed = 0f;
            hit.radiusScale = ContactRadius;
            hit.maxCollisionShapes = 64;
            hit.sendCollisionMessages = false;

            // Four different ragged sprites on one sheet; each particle keeps the one it was born with.
            ParticleSystem.TextureSheetAnimationModule sheet = _ps.textureSheetAnimation;
            sheet.enabled = !SoftSprite;
            sheet.mode = ParticleSystemAnimationMode.Grid;
            sheet.numTilesX = 2;
            sheet.numTilesY = 2;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
            sheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 3.999f);
            sheet.cycleCount = 1;

            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.sortMode = ParticleSystemSortMode.Distance;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.receiveShadows = true;
            if (_smoke != null) rend.sharedMaterial = SoftSprite ? SoftMaterial() : _smoke;
            else Debug.LogWarning($"{name}: VehicleExhaust has no smoke material; the plume will not draw.", this);
            _ps.Play();
        }

        private void LateUpdate()
        {
            VehicleSim sim = Vehicle != null ? Vehicle.Sim : null;
            if (sim == null || (_ps == null && _puffs == null && _heatPs == null)) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            StepPuffs(dt);
            EngineSim eng = sim.Engine;
            bool running = eng.Running;
            bool cranking = !running && Vehicle.Ignition && Vehicle.LastControls.Starter;
            float rpm = Mathf.Max(0f, sim.EngineRpm);
            float rpmNorm = Mathf.Clamp01(rpm / 2400f);
            float throttle = running ? Mathf.Clamp01(eng.EffectiveThrottle) : 0f;

            // Soot: fuel the air cannot burn. Only a real stab of the pedal counts (a foot easing down makes none), it
            // is worst before the turbo has spooled, and it clears within a second or two. Lugging keeps it coming.
            float stab = Mathf.Max(0f, (throttle - _lastThrottle) / dt - 1.5f);
            _lastThrottle = throttle;
            float lug = throttle * Mathf.Clamp01((1000f - rpm) / 350f);
            _soot = Mathf.Clamp01(_soot + stab * 0.7f * (1f - 0.6f * rpmNorm) * dt + lug * dt * 1.2f);
            _soot = Mathf.MoveTowards(_soot, 0f, dt * (0.35f + 0.9f * _soot));

            if (running) { _ranFor += dt; _cold = Mathf.MoveTowards(_cold, 0f, dt / Mathf.Max(1f, WarmUpTime)); }
            else _cold = Mathf.MoveTowards(_cold, 1f, dt / 600f);            // it takes a long while to go cold again

            Transform root = transform;
            Vector3 pos = root.TransformPoint(Outlet);
            Vector3 dir = root.TransformDirection(Direction.normalized);
            Vector3 carried = Vehicle.Body != null ? Vehicle.Body.GetPointVelocity(pos) : Vector3.zero;

            if (running && !_wasRunning) { Burst(pos, dir, carried, 14, 0.35f, 0.45f, 3.5f); _ranFor = 0f; }   // first fires: unburnt fuel
            if (!running && _wasRunning) Burst(pos, dir, carried, 8, 0.22f, 0.3f, 1.6f);
            _wasRunning = running;
            StepLight();
            StepShimmer(dt, pos, dir, carried, running, throttle, rpmNorm);

            float rate = 0f, gas = 0f, alpha = 0f, soot = _soot, cold = _cold;
            if (running)
            {
                rate = Mathf.Lerp(SpritesPerSecond.x, SpritesPerSecond.y, rpmNorm);
                gas = 1.4f + 9f * rpmNorm * (0.35f + 0.65f * throttle);
                alpha = CleanHaze * (0.35f + 0.65f * throttle * rpmNorm) + IdleHaze * Mathf.Clamp01(1f - (rpm - 600f) / 700f) + 0.45f * soot + 0.11f * cold;
            }
            else if (cranking)
            {
                rate = SpritesPerSecond.x * 0.6f;
                gas = 1.0f;
                alpha = 0.09f;
                cold = 1f;
                soot = 0.1f;
            }
            if (rate <= 0f || alpha <= 0.002f) return;

            if (_puffs != null && alpha >= VolumeThreshold)
            {
                // A new volume each time the gas has moved less than half a volume's width, so they overlap into one
                // stream; capped so the pool never runs dry mid-plume.
                float spacing = 0.45f * PuffSize.x;
                float perSecond = Mathf.Min((gas + carried.magnitude) / spacing, 0.9f * _puffs.Length / (0.5f * (PuffLife.x + PuffLife.y)));
                _puffDebt = Mathf.Min(_puffDebt + perSecond * dt, 3f);
                Color albedo = Color.Lerp(Color.Lerp(CleanSmoke, ColdSmoke, cold), Soot, Mathf.Clamp01(soot * 1.3f));
                float visible = Mathf.InverseLerp(VolumeThreshold, VolumeThreshold * 2.5f, alpha);     // ease in: no pop when it starts
                while (_puffDebt >= 1f)
                {
                    _puffDebt -= 1f;
                    Vector3 v = carried + (dir + Random.insideUnitSphere * 0.10f) * (gas * Random.Range(0.85f, 1.1f));
                    SpawnPuff(pos + dir * (0.12f + gas * dt * Random.value), v, 2.6f * alpha * visible, albedo, 0.7f + 0.3f * rpmNorm + 0.5f * soot, 1f + 0.3f * soot + 0.3f * cold);
                }
            }
            if (_ps == null) return;

            _emit += rate * dt;
            int count = Mathf.FloorToInt(_emit);
            _emit -= count;
            Color c = Color.Lerp(Color.Lerp(CleanSmoke, ColdSmoke, cold), Soot, Mathf.Clamp01(soot * 1.3f));
            // So many sprites overlap at the pipe that each must be almost clear for the stream to come out right:
            // opacity of one = what gives the wanted opacity when `layers` of them are stacked.
            float layers = Mathf.Clamp(NozzleSize * rate / (gas + 0.5f), 1f, 40f);
            float one = 1f - Mathf.Pow(1f - Mathf.Clamp(alpha * Density, 0f, 0.95f), 1f / layers);
            c.a = Mathf.Min(MaxSpriteAlpha, one * Mathf.Pow(Spread, 0.55f));
            if (c.a < 1f / 255f) return;                 // a clean, warm engine: nothing to draw
            float girth = 1f + 0.35f * soot + 0.25f * cold;
            for (int i = 0; i < Mathf.Min(count, 6); i++)
            {
                var p = new ParticleSystem.EmitParams
                {
                    position = pos + Random.insideUnitSphere * (NozzleSize * 0.25f) + dir * (gas * dt * Random.value),
                    velocity = carried + (dir + Random.insideUnitSphere * 0.2f) * (gas * Random.Range(0.8f, 1.15f)),
                    startSize = NozzleSize * Spread * girth * Random.Range(0.8f, 1.3f),
                    startLifetime = Random.Range(SpriteLife.x, SpriteLife.y) * (1f + 0.3f * soot + 0.3f * cold),
                    startColor = c,
                    rotation = Random.Range(0f, 360f),
                };
                _ps.Emit(p, 1);
            }
        }

        /// <summary>The sprite shader lights the smoke from the scene around it; this only sets how bright against that.</summary>
        private void StepLight()
        {
            if (_ps == null) return;
            Material m = _ps.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            if (m != null && m.HasProperty(BrightnessId)) m.SetFloat(BrightnessId, 1.5f * SmokeBrightness);
        }

        private void BuildShimmer()
        {
            if (Shimmer <= 0f) return;
            _shimmerMat = ShimmerMaterial;
            if (_shimmerMat != null && !_shimmerMat.shader.isSupported) return;
            if (_shimmerMat == null)
            {
                Shader sh = Shader.Find("Breaker/HeatShimmer");
                if (sh == null) return;
                _shimmerMat = new Material(sh) { name = "HeatShimmer (runtime)" };
            }
            const int n = 64;
            _shimmerNoise = new Texture2D(n, n, TextureFormat.RGBA32, true, true) { name = "ShimmerNoise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    // Tiles: the noise is sampled round a torus.
                    float a = x / (float)n * Mathf.PI * 2f, b = y / (float)n * Mathf.PI * 2f;
                    float r = Mathf.PerlinNoise(3f + Mathf.Cos(a) * 0.9f + Mathf.Cos(b) * 0.6f, 5f + Mathf.Sin(a) * 0.9f + Mathf.Sin(b) * 0.6f);
                    float g = Mathf.PerlinNoise(11f + Mathf.Cos(b) * 0.9f + Mathf.Sin(a) * 0.6f, 17f + Mathf.Sin(b) * 0.9f + Mathf.Cos(a) * 0.6f);
                    px[y * n + x] = new Color32((byte)Mathf.RoundToInt(255f * Mathf.Clamp01(r)), (byte)Mathf.RoundToInt(255f * Mathf.Clamp01(g)), 128, 255);
                }
            _shimmerNoise.SetPixels32(px);
            _shimmerNoise.Apply(true, true);
            _shimmerMat.SetTexture("_MainTex", _shimmerNoise);
            _shimmerMat.renderQueue = 2990;            // under the smoke: the shimmer redraws the scene without it, so drawn over the plume it would cut a clear, glassy hole in it

            var go = new GameObject("ExhaustHeat");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Outlet;
            _heatPs = go.AddComponent<ParticleSystem>();
            _heatPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = _heatPs.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.startLifetime = 1.2f;
            main.startSize = 0.3f;
            main.gravityModifier = -0.12f;             // hot air climbs
            main.maxParticles = 64;
            ParticleSystem.EmissionModule em = _heatPs.emission;
            em.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = _heatPs.shape;
            shape.enabled = false;
            ParticleSystem.SizeOverLifetimeModule size = _heatPs.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(0.4f, 0.8f), new Keyframe(1f, 1f)));
            ParticleSystem.ColorOverLifetimeModule col = _heatPs.colorOverLifetime;
            col.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.5f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = grad;
            ParticleSystem.LimitVelocityOverLifetimeModule lim = _heatPs.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.limit = 0.4f;
            lim.dampen = 0.08f;
            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.renderMode = ParticleSystemRenderMode.Billboard;
            rend.sharedMaterial = _shimmerMat;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.receiveShadows = false;
            _heatPs.Play();
        }

        /// <summary>Hot gas bends the view behind the pipe: a little at tick-over, a lot when the engine is working. A cold engine has less to give.</summary>
        private void StepShimmer(float dt, Vector3 pos, Vector3 dir, Vector3 carried, bool running, float throttle, float rpmNorm)
        {
            if (_heatPs == null) return;
            float target = running ? Mathf.Lerp(IdleShimmer, 1f, Mathf.Clamp01(throttle * (0.35f + 0.65f * rpmNorm) * 1.4f)) * (1f - 0.6f * _cold) : 0f;
            _heat = Mathf.Lerp(_heat, target, 1f - Mathf.Exp(-dt * (target > _heat ? 5f : 0.8f)));      // heat comes with the pedal and lingers after it
            if (_heat < 0.02f) return;
            _heatEmit += (10f + 14f * _heat) * dt;
            int whole = Mathf.FloorToInt(_heatEmit);
            _heatEmit -= whole;
            float gas = 0.8f + 2.2f * _heat;
            for (int i = 0; i < Mathf.Min(4, whole); i++)
            {
                var p = new ParticleSystem.EmitParams
                {
                    position = pos + dir * (0.1f + 0.15f * Random.value) + Random.insideUnitSphere * 0.04f,
                    velocity = carried * 0.6f + (dir + Random.insideUnitSphere * 0.25f) * gas + Vector3.up * 0.4f,
                    startSize = Random.Range(0.45f, 0.8f) * (0.8f + 0.6f * _heat),
                    startLifetime = Random.Range(0.9f, 1.5f),
                    startColor = new Color(1f, 1f, 1f, Mathf.Clamp01(_heat * Shimmer)),
                    rotation = Random.Range(0f, 360f),
                };
                _heatPs.Emit(p, 1);
            }
        }

        private void Burst(Vector3 pos, Vector3 dir, Vector3 carried, int count, float alpha, float soot, float gas)
        {
            if (_puffs != null)
                for (int i = 0; i < Mathf.Max(3, count / 3); i++)
                    SpawnPuff(pos + dir * (0.12f + 0.12f * i), carried + (dir + Random.insideUnitSphere * 0.25f) * (gas * Random.Range(0.5f, 1.1f)),
                              2.6f * alpha, Color.Lerp(ColdSmoke, Soot, soot), 1.1f, 1.2f);
            if (_ps == null) return;
            Color c = Color.Lerp(ColdSmoke, Soot, soot);
            c.a = Mathf.Clamp(alpha * Density * 0.12f * Mathf.Pow(Spread, 0.55f), 0f, MaxSpriteAlpha * 1.5f);
            for (int i = 0; i < count * 2; i++)
            {
                var p = new ParticleSystem.EmitParams
                {
                    position = pos + Random.insideUnitSphere * 0.05f + dir * (0.25f * Random.value),
                    velocity = carried + (dir + Random.insideUnitSphere * 0.35f) * (gas * Random.Range(0.3f, 1.1f)),
                    startSize = NozzleSize * Spread * Random.Range(1.0f, 1.6f),
                    startLifetime = Random.Range(SpriteLife.x, SpriteLife.y) * 1.3f,
                    startColor = c,
                    rotation = Random.Range(0f, 360f),
                };
                _ps.Emit(p, 1);
            }
        }
    }
}
