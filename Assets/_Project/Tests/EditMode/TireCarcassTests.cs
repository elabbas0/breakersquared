using System;
using Breaker.Core;
using Breaker.Vehicle.Sim;
using NUnit.Framework;

namespace Breaker.Tests
{
    /// <summary>Visual soft-tyre solver for the hauler's 425/85 R21 (see tools/blender/kamaz_43114/tire_solver.py).</summary>
    public class TireCarcassTests
    {
        private static readonly float[] Columns = { -0.15f, 0f, 0.15f };

        private static TireCarcass Carcass() =>
            new TireCarcass(TireParams.HaulerOffroad, TireCarcassParams.HaulerOffroad, Columns.Length);

        /// <summary>Penetrations for a wheel standing on a plane; lateralSlope raises the ground towards +y.</summary>
        private static void FillPlane(TireCarcass c, float hubHeight, float lateralSlope = 0f)
        {
            int n = c.Params.Sectors;
            for (int k = 0; k < n; k++)
            {
                float ca = MathF.Cos(c.HubAngle(k));
                for (int j = 0; j < Columns.Length; j++)
                {
                    float h = hubHeight - Columns[j] * lateralSlope;
                    c.Table[k * Columns.Length + j] = ca > 1e-3f ? c.Radius - h / ca : -1f;
                }
            }
        }

        [Test]
        public void StaticRadius_MatchesTheManufacturerDrawing()
        {
            var t = TireParams.HaulerOffroad;
            float staticRadius = t.Radius - t.NominalLoad / t.RadialStiffness;
            Assert.That(staticRadius, Is.EqualTo(0.590f).Within(0.003f));   // "Rст ≈ 590" on the 43114 sheet
        }

        [Test]
        public void FlatGround_FlattensTheTreadOntoTheChord()
        {
            var c = Carcass();
            FillPlane(c, 0.590f);
            c.Solve(Columns, 0f, 0f, 1f);
            Assert.That(c.Hub[0].Radial, Is.EqualTo(0.040f).Within(1e-4f));
            float step = MathX.TwoPi / 32f;
            Assert.That(c.Hub[1].Radial, Is.EqualTo(0.630f - 0.590f / MathF.Cos(step)).Within(1e-4f));
            Assert.That(c.Hub[8].Radial, Is.EqualTo(0f));     // 90° from the patch
            Assert.That(c.Hub[16].Radial, Is.EqualTo(0f));    // top of the wheel
            Assert.That(c.MaxDeflection, Is.EqualTo(0.040f).Within(1e-4f));
            Assert.That(c.Hub[0].Roll, Is.EqualTo(0f).Within(1e-5f));
        }

        [Test]
        public void FlatGround_IsSymmetricFrontToBack()
        {
            var c = Carcass();
            FillPlane(c, 0.560f);
            c.Solve(Columns, 0f, 0f, 1f);
            for (int k = 1; k < 16; k++)
            {
                Assert.That(c.Hub[k].Radial, Is.EqualTo(c.Hub[32 - k].Radial).Within(1e-5f), "sector " + k);
                Assert.That(c.Hub[k].Bulge, Is.EqualTo(c.Hub[32 - k].Bulge).Within(1e-5f), "sector " + k);
            }
        }

        [Test]
        public void Airborne_LeavesTheTyreRound()
        {
            var c = Carcass();
            FillPlane(c, 0.80f);
            c.Solve(Columns, 5000f, 5000f, 1f);
            for (int k = 0; k < 32; k++)
            {
                Assert.That(c.Hub[k].Radial, Is.EqualTo(0f));
                Assert.That(c.Hub[k].Bulge, Is.EqualTo(1f));
                Assert.That(c.Hub[k].Lat, Is.EqualTo(0f));
                Assert.That(c.Hub[k].Wind, Is.EqualTo(0f));
            }
        }

        [Test]
        public void Sidewall_BulgesAtThePatchAndMoreWhenSoft()
        {
            var c = Carcass();
            FillPlane(c, 0.590f);
            c.Solve(Columns, 0f, 0f, 1f);
            float nominal = c.Hub[0].Bulge;
            Assert.Greater(nominal, 1.01f);
            Assert.That(c.Hub[16].Bulge, Is.EqualTo(1f));
            Assert.Greater(c.Hub[0].Bulge, c.Hub[3].Bulge);
            c.Solve(Columns, 0f, 0f, 0.3f);
            Assert.Greater(c.Hub[0].Bulge, nominal);
        }

        [Test]
        public void Deflection_NeverReachesTheRim()
        {
            var c = Carcass();
            FillPlane(c, 0.20f);       // hub far below where the rim would already be on the ground
            c.Solve(Columns, 0f, 0f, 0.25f);
            float limit = TireParams.HaulerOffroad.SidewallHeight - TireCarcassParams.HaulerOffroad.RimGuard;
            Assert.That(c.MaxDeflection, Is.EqualTo(limit).Within(1e-5f));
        }

        [Test]
        public void SingleRock_DragsItsNeighboursIn()
        {
            var c = Carcass();
            for (int i = 0; i < c.Table.Length; i++) c.Table[i] = -1f;
            for (int j = 0; j < 3; j++) c.Table[2 * 3 + j] = 0.10f;      // one sector, ahead of the patch
            c.Solve(Columns, 0f, 0f, 1f);
            Assert.That(c.Hub[2].Radial, Is.EqualTo(0.10f).Within(1e-6f));
            Assert.That(c.Hub[1].Radial, Is.EqualTo(0.04f).Within(1e-6f));
            Assert.That(c.Hub[3].Radial, Is.EqualTo(0.04f).Within(1e-6f));
            Assert.That(c.Hub[4].Radial, Is.EqualTo(0.016f).Within(1e-6f));
            Assert.That(c.Hub[5].Radial, Is.EqualTo(0f));
        }

        [Test]
        public void CrossSlope_TiltsThePatchTowardsTheHighSide()
        {
            var c = Carcass();
            FillPlane(c, 0.590f, 0.12f);       // ground rises towards +y: the left shoulder sinks deeper
            c.Solve(Columns, 0f, 0f, 1f);
            Assert.Greater(c.Hub[0].Roll, 0.05f);
            FillPlane(c, 0.590f, -0.12f);
            c.Solve(Columns, 0f, 0f, 1f);
            Assert.Less(c.Hub[0].Roll, -0.05f);
        }

        [Test]
        public void Forces_ShearOnlyTheLoadedPartAndAreBounded()
        {
            var c = Carcass();
            FillPlane(c, 0.590f);
            c.Solve(Columns, 16000f, 11000f, 1f);
            Assert.That(c.Hub[0].Lat, Is.EqualTo(16000f / 320000f).Within(1e-5f));
            Assert.That(c.Hub[0].Wind, Is.EqualTo(-11000f / 550000f).Within(1e-5f));   // drive force winds the tread backwards
            Assert.That(c.Hub[16].Lat, Is.EqualTo(0f));
            c.Solve(Columns, 1e7f, -1e7f, 1f);
            float sidewall = TireParams.HaulerOffroad.SidewallHeight;
            Assert.That(c.Hub[0].Lat, Is.EqualTo(0.5f * sidewall).Within(1e-5f));
            Assert.That(c.Hub[0].Wind, Is.EqualTo(0.25f * sidewall).Within(1e-5f));
        }

        [Test]
        public void SpinningWheel_KeepsThePatchUnderTheHub()
        {
            var c = Carcass();
            FillPlane(c, 0.590f);
            c.Solve(Columns, 0f, 0f, 1f);
            float step = MathX.TwoPi / 32f;
            // After rolling forward by five sectors, bone 5 has arrived at the bottom.
            Assert.That(c.SampleBone(5, 5f * step).Radial, Is.EqualTo(c.Hub[0].Radial).Within(1e-5f));
            Assert.That(c.SampleBone(0, 5f * step).Radial, Is.EqualTo(c.Hub[27].Radial).Within(1e-5f));
            // Half a sector: linear blend between the two neighbours.
            float mid = c.SampleBone(0, -0.5f * step).Radial;
            Assert.That(mid, Is.EqualTo(0.5f * (c.Hub[0].Radial + c.Hub[1].Radial)).Within(1e-5f));
            // Total squash is conserved through a full turn (no popping).
            float min = float.MaxValue, max = 0f;
            for (int s = 0; s < 64; s++)
            {
                float sum = 0f;
                for (int b = 0; b < 32; b++) sum += c.SampleBone(b, s * step / 8f + 0.37f).Radial;
                min = Math.Min(min, sum); max = Math.Max(max, sum);
            }
            Assert.That(max - min, Is.LessThan(1e-4f));
        }

        [Test]
        public void SamplerFan_ResamplesOntoTheRing()
        {
            var c = Carcass();
            const int rays = 17;                    // ±90° in 11.25° steps: lands exactly on the ring directions
            var casts = new float[Columns.Length * rays];
            for (int j = 0; j < Columns.Length; j++)
                for (int i = 0; i < rays; i++)
                {
                    float a = -MathX.Pi / 2f + MathX.Pi * i / (rays - 1);
                    float ca = MathF.Cos(a);
                    casts[j * rays + i] = ca > 1e-3f ? 0.630f - 0.590f / ca : -1f;
                }
            c.SetFromFan(casts, rays, MathX.Pi / 2f);
            c.Solve(Columns, 0f, 0f, 1f);
            Assert.That(c.Hub[0].Radial, Is.EqualTo(0.040f).Within(1e-4f));
            Assert.That(c.Hub[31].Radial, Is.EqualTo(c.Hub[1].Radial).Within(1e-4f));
            Assert.That(c.Hub[16].Radial, Is.EqualTo(0f));
        }

        [Test]
        public void RestDirections_AreUnitAndOrthogonal()
        {
            var c = Carcass();
            c.RestDirections(0, out float rx, out float rz, out float tx, out float tz);
            Assert.That(rx, Is.EqualTo(0f).Within(1e-6f)); Assert.That(rz, Is.EqualTo(-1f).Within(1e-6f));   // bone 0 is at the bottom
            Assert.That(tx, Is.EqualTo(1f).Within(1e-6f));
            for (int b = 0; b < 32; b++)
            {
                c.RestDirections(b, out rx, out rz, out tx, out tz);
                Assert.That(rx * rx + rz * rz, Is.EqualTo(1f).Within(1e-5f));
                Assert.That(rx * tx + rz * tz, Is.EqualTo(0f).Within(1e-5f));
            }
        }
    }
}
