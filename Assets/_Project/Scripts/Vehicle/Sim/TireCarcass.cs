using System;
using Breaker.Core;

namespace Breaker.Vehicle.Sim
{
    /// <summary>
    /// Tuning for the visual soft-tyre carcass. The tyre mesh is skinned to a ring of <see cref="Sectors"/> bones
    /// (children of the spinning wheel bone); <see cref="TireCarcass"/> turns the contact sampler's penetrations
    /// into one small pose per ring bone. Keep in step with tools/blender/kamaz_43114/tire_solver.py.
    /// </summary>
    [Serializable]
    public struct TireCarcassParams
    {
        /// <summary>Ring bones per tyre (must match the rig, see rig_hierarchy.json).</summary>
        public int Sectors;
        /// <summary>How much a deflected sector drags its neighbours in (0..1): the belt cannot kink.</summary>
        public float BeltCoupling;
        /// <summary>Sidewall lateral scale per unit of (deflection / sidewall height).</summary>
        public float BulgeGain;
        /// <summary>Carcass lateral stiffness at nominal pressure (N/m).</summary>
        public float LateralStiffness;
        /// <summary>Carcass circumferential (wind-up) stiffness at nominal pressure (N/m).</summary>
        public float WindStiffness;
        /// <summary>Clamp for the contact patch tilt (rad).</summary>
        public float MaxRoll;
        /// <summary>The tread never gets closer than this to the rim flange (m).</summary>
        public float RimGuard;

        /// <summary>425/85 R21 off-road tyre of the hauler truck (KamAZ-43114).</summary>
        public static TireCarcassParams HaulerOffroad => new TireCarcassParams
        {
            Sectors = 32,
            BeltCoupling = 0.40f,
            BulgeGain = 0.42f,
            LateralStiffness = 320000f,
            WindStiffness = 550000f,
            MaxRoll = 0.30f,
            RimGuard = 0.015f,
        };
    }

    /// <summary>Pose of one ring bone, in the wheel's own frame, relative to the bone's rest radial/tangent directions.</summary>
    public struct CarcassSector
    {
        /// <summary>Inward travel of the tread (m).</summary>
        public float Radial;
        /// <summary>Tilt about the tangent (rad). Positive lifts the left (+axle) edge of the tread.</summary>
        public float Roll;
        /// <summary>Lateral scale of the sector (1 = none): the sidewall bulge.</summary>
        public float Bulge;
        /// <summary>Lateral shift of the tread along the axle (m).</summary>
        public float Lat;
        /// <summary>Circumferential shift of the tread along the tangent (m).</summary>
        public float Wind;
    }

    /// <summary>
    /// Visual carcass solver for one tyre. Works in the hub frame (which does not spin): direction k points
    /// 2π·k/Sectors from straight down, positive towards forward. Allocation-free after construction.
    /// The physics does not depend on it: <see cref="WheelSim"/> owns the forces, this only shows them.
    /// </summary>
    public sealed class TireCarcass
    {
        public readonly TireCarcassParams Params;
        public readonly float Radius;
        public readonly float Sidewall;
        public readonly int Columns;
        /// <summary>Hub-frame result of the last <see cref="Solve"/>, one entry per direction.</summary>
        public readonly CarcassSector[] Hub;
        /// <summary>Largest radial deflection of the last solve (m).</summary>
        public float MaxDeflection { get; private set; }

        private readonly float[] _d0;
        private readonly float[] _d;
        private readonly float[] _roll;
        private readonly float[] _table;

        public TireCarcass(in TireParams tire, in TireCarcassParams p, int columns)
        {
            if (p.Sectors < 8) throw new ArgumentException("A tyre needs at least 8 ring sectors.");
            if (columns < 1) throw new ArgumentException("At least one lateral column is required.");
            Params = p;
            Radius = tire.Radius;
            Sidewall = tire.SidewallHeight;
            Columns = columns;
            Hub = new CarcassSector[p.Sectors];
            _d0 = new float[p.Sectors];
            _d = new float[p.Sectors];
            _roll = new float[p.Sectors];
            _table = new float[p.Sectors * columns];
            for (int k = 0; k < p.Sectors; k++) Hub[k].Bulge = 1f;
        }

        public float HubAngle(int k) => MathX.TwoPi * k / Params.Sectors;

        /// <summary>
        /// Scratch table for <see cref="Solve"/>: Sectors × Columns, row-major, penetration in metres (≤ 0 = clear).
        /// </summary>
        public float[] Table => _table;

        /// <summary>
        /// Fills <see cref="Table"/> from the contact sampler's fan of casts: <paramref name="rays"/> directions per
        /// column spread evenly over ±<paramref name="halfArc"/> around straight down (ray 0 = rearmost).
        /// <paramref name="casts"/> is Columns × rays, row-major by column. Directions outside the fan are clear.
        /// </summary>
        public void SetFromFan(float[] casts, int rays, float halfArc)
        {
            int n = Params.Sectors;
            for (int k = 0; k < n; k++)
            {
                float a = HubAngle(k);
                if (a > MathX.Pi) a -= MathX.TwoPi;           // −π..π, 0 = down, + = forward
                float f = rays > 1 ? (a + halfArc) / (2f * halfArc) * (rays - 1) : 0f;
                for (int c = 0; c < Columns; c++)
                {
                    float v = -1f;
                    if (f >= 0f && f <= rays - 1)
                    {
                        int i = Math.Min(rays - 2 < 0 ? 0 : rays - 2, (int)f);
                        float t = f - i;
                        float v0 = casts[c * rays + i];
                        float v1 = rays > 1 ? casts[c * rays + i + 1] : v0;
                        v = v0 + (v1 - v0) * t;
                    }
                    _table[k * Columns + c] = v;
                }
            }
        }

        /// <summary>
        /// Solves the carcass shape from <see cref="Table"/>.
        /// </summary>
        /// <param name="columnOffsets">Position of each column along the axle (m, + = left).</param>
        /// <param name="lateralForce">Tyre lateral force (N, + = left), from <see cref="WheelSim.AvgLatForce"/>.</param>
        /// <param name="longForce">Tyre longitudinal force (N, + = forward), from <see cref="WheelSim.AvgLongForce"/>.</param>
        /// <param name="pressureRatio">Pressure / nominal pressure (1 = nominal), e.g. <see cref="WheelSim.StiffnessScale"/>.</param>
        public void Solve(float[] columnOffsets, float lateralForce, float longForce, float pressureRatio)
        {
            int n = Params.Sectors;
            float limit = Sidewall - Params.RimGuard;
            float my = 0f, den = 0f, span = 0f;
            if (Columns > 1)
            {
                float lo = columnOffsets[0], hi = columnOffsets[0];
                for (int c = 0; c < Columns; c++)
                {
                    my += columnOffsets[c];
                    if (columnOffsets[c] < lo) lo = columnOffsets[c];
                    if (columnOffsets[c] > hi) hi = columnOffsets[c];
                }
                my /= Columns;
                for (int c = 0; c < Columns; c++) den += MathX.Sqr(columnOffsets[c] - my);
                span = hi - lo;
            }

            for (int k = 0; k < n; k++)
            {
                float best = _table[k * Columns], mean = 0f;
                for (int c = 0; c < Columns; c++)
                {
                    float v = _table[k * Columns + c];
                    if (v > best) best = v;
                    mean += v;
                }
                mean /= Columns;
                _d0[k] = MathX.Clamp(best, 0f, limit);     // the tread may not be inside the ground anywhere across its width
                _roll[k] = 0f;
                if (span > 1e-6f && _d0[k] > 0f)
                {
                    float num = 0f;
                    for (int c = 0; c < Columns; c++) num += (columnOffsets[c] - my) * (_table[k * Columns + c] - mean);
                    _roll[k] = MathX.Clamp(MathF.Atan2(num, den), -Params.MaxRoll, Params.MaxRoll);
                }
            }

            float g = Params.BeltCoupling, g2 = g * g;
            float dmax = 0f;
            for (int k = 0; k < n; k++)
            {
                float v = _d0[k];
                v = Math.Max(v, g * _d0[(k + n - 1) % n]);
                v = Math.Max(v, g * _d0[(k + 1) % n]);
                v = Math.Max(v, g2 * _d0[(k + n - 2) % n]);
                v = Math.Max(v, g2 * _d0[(k + 2) % n]);
                _d[k] = v;
                if (v > dmax) dmax = v;
            }
            MaxDeflection = dmax;

            float pr = Math.Max(0.25f, pressureRatio);
            float soft = 0.6f + 0.4f / pr;                   // a soft tyre balloons more for the same squash
            float latMax = MathX.Clamp(lateralForce / (Params.LateralStiffness * pr), -0.5f * Sidewall, 0.5f * Sidewall);
            float windMax = MathX.Clamp(-longForce / (Params.WindStiffness * pr), -0.25f * Sidewall, 0.25f * Sidewall);
            for (int k = 0; k < n; k++)
            {
                float s = (_d[(k + n - 2) % n] + 2f * _d[(k + n - 1) % n] + 3f * _d[k] + 2f * _d[(k + 1) % n] + _d[(k + 2) % n]) / 9f;
                float share = dmax > 1e-6f ? _d[k] / dmax : 0f;   // only the loaded part of the carcass shears
                Hub[k].Radial = _d[k];
                Hub[k].Roll = _roll[k] * share;
                Hub[k].Bulge = 1f + Params.BulgeGain * Math.Min(1f, s / Sidewall) * soft;
                Hub[k].Lat = latMax * share;
                Hub[k].Wind = windMax * share;
            }
        }

        /// <summary>
        /// Pose for ring bone <paramref name="bone"/> (rest angle 2π·bone/Sectors) when the wheel has turned by
        /// <paramref name="spinAngle"/> (rad, rolling forward = positive, <see cref="WheelSim.SpinAngle"/>).
        /// Rolling forward carries the bottom of the wheel backwards, so the bone is found at rest − spin.
        /// </summary>
        public CarcassSector SampleBone(int bone, float spinAngle)
        {
            int n = Params.Sectors;
            float f = (HubAngle(bone) - spinAngle) / MathX.TwoPi;
            f = (f - MathF.Floor(f)) * n;
            int i = (int)f % n;
            float t = f - MathF.Floor(f);
            int j = (i + 1) % n;
            CarcassSector a = Hub[i], b = Hub[j];
            return new CarcassSector
            {
                Radial = a.Radial + (b.Radial - a.Radial) * t,
                Roll = a.Roll + (b.Roll - a.Roll) * t,
                Bulge = a.Bulge + (b.Bulge - a.Bulge) * t,
                Lat = a.Lat + (b.Lat - a.Lat) * t,
                Wind = a.Wind + (b.Wind - a.Wind) * t,
            };
        }

        /// <summary>
        /// Rest directions of ring bone <paramref name="bone"/> in the wheel frame (x forward, z up; the axle is y):
        /// radial points outwards, tangent points along the direction of increasing angle.
        /// The bone moves by −radial·Radial + axle·Lat + tangent·Wind, rotates by Roll about the tangent and
        /// scales by Bulge along the axle.
        /// </summary>
        public void RestDirections(int bone, out float radialX, out float radialZ, out float tangentX, out float tangentZ)
        {
            float a = HubAngle(bone);
            float s = MathF.Sin(a), c = MathF.Cos(a);
            radialX = s; radialZ = -c;
            tangentX = c; tangentZ = s;
        }
    }
}
