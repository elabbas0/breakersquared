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
    /// <para>It is one continuous stream, not puffs. Several hundred ragged, nearly transparent sprites a second
    /// leave the pipe a few millimetres apart, each far too faint to be seen alone; together they are a jet that
    /// slows, billows to a dozen times its width, leans with the wind, rises and thins away. How opaque each sprite
    /// is follows from how many overlap, so the stream looks as dense as the engine says and no denser.
    /// <see cref="SmokeMode.Both"/> adds HDRP fog volumes under the heavy smoke; they are off by default.</para>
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
        [Tooltip("Tailpipe mouth, vehicle space.")]
        public Vector3 Outlet = new Vector3(1.02f, 0.70f, 0.76f);
        [Tooltip("Direction the gas leaves, vehicle space.")]
        public Vector3 Direction = new Vector3(0.9f, -0.35f, -0.2f);

        [Header("Look")]
        public Color CleanSmoke = new Color(0.62f, 0.63f, 0.66f);
        public Color ColdSmoke = new Color(0.80f, 0.83f, 0.90f);
        public Color Soot = new Color(0.035f, 0.035f, 0.04f);
        [Range(0f, 2f)] public float Density = 1f;
        [Tooltip("Seconds for a cold engine to stop hazing.")]
        public float WarmUpTime = 22f;
        [Tooltip("Opacity of the exhaust of a warm engine at full work with nothing wrong (0 = invisible).")]
        [Range(0f, 0.1f)] public float CleanHaze = 0.014f;
        [Tooltip("Smoke thinner than this is left to the particles; above it the fog volumes join in.")]
        [Range(0f, 0.3f)] public float VolumeThreshold = 0.05f;

        [Header("Stream")]
        [Tooltip("Sprites per second at tick-over and at full speed. Fewer than about 200 and the stream breaks into puffs.")]
        public Vector2 SpritesPerSecond = new Vector2(260f, 420f);
        [Tooltip("Width of the stream at the pipe (m).")]
        public float NozzleSize = 0.09f;
        [Tooltip("How many times wider the smoke is by the time it fades.")]
        public float Spread = 13f;
        public Vector2 SpriteLife = new Vector2(2.2f, 3.6f);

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
            if (!Billboards) return;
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
            main.maxParticles = 2600;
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
            noise.strength = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.12f), new Keyframe(0.3f, 0.55f), new Keyframe(1f, 0.9f)));
            noise.frequency = 0.5f;
            noise.octaveCount = 2;
            noise.scrollSpeed = 0.4f;
            noise.damping = true;

            ParticleSystem.RotationOverLifetimeModule rot = _ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);

            // Four different ragged sprites on one sheet; each particle keeps the one it was born with.
            ParticleSystem.TextureSheetAnimationModule sheet = _ps.textureSheetAnimation;
            sheet.enabled = true;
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
            if (SmokeMaterial != null) rend.sharedMaterial = SmokeMaterial;
            else Debug.LogWarning($"{name}: VehicleExhaust has no smoke material; the plume will not draw.", this);
            _ps.Play();
        }

        private void LateUpdate()
        {
            VehicleSim sim = Vehicle != null ? Vehicle.Sim : null;
            if (sim == null || (_ps == null && _puffs == null)) return;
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

            float rate = 0f, gas = 0f, alpha = 0f, soot = _soot, cold = _cold;
            if (running)
            {
                rate = Mathf.Lerp(SpritesPerSecond.x, SpritesPerSecond.y, rpmNorm);
                gas = 1.4f + 9f * rpmNorm * (0.35f + 0.65f * throttle);
                alpha = CleanHaze * (0.35f + 0.65f * throttle * rpmNorm) + 0.45f * soot + 0.11f * cold;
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
            c.a = Mathf.Min(0.5f, one * Mathf.Pow(Spread, 0.55f));
            if (c.a < 1f / 255f) return;                 // a clean, warm engine: nothing to draw
            float girth = 1f + 0.35f * soot + 0.25f * cold;
            for (int i = 0; i < Mathf.Min(count, 40); i++)
            {
                var p = new ParticleSystem.EmitParams
                {
                    position = pos + Random.insideUnitSphere * (NozzleSize * 0.25f) + dir * (gas * dt * Random.value),
                    velocity = carried + (dir + Random.insideUnitSphere * 0.12f) * (gas * Random.Range(0.8f, 1.15f)),
                    startSize = NozzleSize * Spread * girth * Random.Range(0.8f, 1.3f),
                    startLifetime = Random.Range(SpriteLife.x, SpriteLife.y) * (1f + 0.3f * soot + 0.3f * cold),
                    startColor = c,
                    rotation = Random.Range(0f, 360f),
                };
                _ps.Emit(p, 1);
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
            c.a = Mathf.Clamp(alpha * Density * 0.12f * Mathf.Pow(Spread, 0.55f), 0f, 0.5f);
            for (int i = 0; i < count * 6; i++)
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
