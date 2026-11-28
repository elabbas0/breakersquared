using System;
using Unity.Collections;
using UnityEngine;

namespace Breaker.Vehicle
{
    /// <summary>Where and how one wheel is sampled this tick (world space).</summary>
    public struct WheelSampleSetup
    {
        public Vector3 Hub;
        /// <summary>Axle direction (unit, vehicle right after steering).</summary>
        public Vector3 Axle;
        /// <summary>"Down" inside the wheel plane (unit).</summary>
        public Vector3 Down;
        /// <summary>Forward inside the wheel plane (unit) = cross(Down, Axle).</summary>
        public Vector3 Forward;
        public float Radius;
        public float Width;
        public float ShoulderDrop;
    }

    /// <summary>The fused contact for one wheel: an effective road plane under the tire.</summary>
    public struct ContactPatch
    {
        public bool Grounded;
        /// <summary>Effective radial deflection (m).</summary>
        public float Penetration;
        public Vector3 Point;
        public Vector3 Normal;
        public Vector3 Forward;
        public Vector3 Lateral;
        /// <summary>Collider of the deepest sample (surface lookup).</summary>
        public Collider Collider;
        /// <summary>Rigidbody under the deepest sample, if any (moving ground / reaction forces).</summary>
        public Rigidbody Body;
        public int HitCount;
    }

    /// <summary>
    /// Full-wheel contact: for every wheel, <c>columns × radialSamples</c> sphere casts fan out from the hub over the
    /// lower arc of the tire, all executed in ONE <see cref="SpherecastCommand"/> batch per vehicle (multi-threaded,
    /// zero GC). Hits are converted to planar radial penetrations and fused into an effective contact plane — the
    /// cast-based equivalent of MF-Swift's enveloping cams — so curbs, rocks and rut edges push the wheel up and back.
    /// </summary>
    public sealed class WheelContactSampler : IDisposable
    {
        public readonly int WheelCount;
        public readonly int[] Radial;
        public readonly int[] Columns;
        public readonly float[] ArcRad;
        public readonly float[] SphereRadius;

        private readonly int[] _offset;
        private readonly int _total;
        private NativeArray<SpherecastCommand> _commands;
        private NativeArray<RaycastHit> _hits;

        // Per-sample scratch (also read by the debug overlay).
        public readonly Vector3[] SampleOrigin;
        public readonly Vector3[] SampleDir;
        public readonly Vector3[] SamplePoint;
        public readonly float[] SampleDepth;   // > 0 = penetrating
        public readonly float[] SampleRadius;  // tire radius of that column
        public readonly bool[] SampleHit;

        private readonly float[] _cosHalfStep;  // cos(half the angle between neighbouring rays)
        private bool _disposed;

        public WheelContactSampler(int[] radialSamples, int[] columns, float[] arcDegrees, float[] sphereRadius)
        {
            WheelCount = radialSamples.Length;
            Radial = (int[])radialSamples.Clone();
            Columns = (int[])columns.Clone();
            ArcRad = new float[WheelCount];
            SphereRadius = (float[])sphereRadius.Clone();
            _offset = new int[WheelCount];
            _cosHalfStep = new float[WheelCount];

            int total = 0;
            for (int w = 0; w < WheelCount; w++)
            {
                Radial[w] = Mathf.Max(1, Radial[w]);
                Columns[w] = Mathf.Max(1, Columns[w]);
                ArcRad[w] = Mathf.Clamp(arcDegrees[w], 1f, 170f) * Mathf.Deg2Rad;
                _offset[w] = total;
                total += Radial[w] * Columns[w];
            }
            _total = total;

            _commands = new NativeArray<SpherecastCommand>(Mathf.Max(1, total), Allocator.Persistent);
            _hits = new NativeArray<RaycastHit>(Mathf.Max(1, total), Allocator.Persistent);
            SampleOrigin = new Vector3[total];
            SampleDir = new Vector3[total];
            SamplePoint = new Vector3[total];
            SampleDepth = new float[total];
            SampleRadius = new float[total];
            SampleHit = new bool[total];
        }

        public int SampleOffset(int wheel) => _offset[wheel];
        public int SampleCount(int wheel) => Radial[wheel] * Columns[wheel];

        /// <summary>Build, run and fuse all casts. <paramref name="patches"/> receives one entry per wheel.</summary>
        public void Sample(WheelSampleSetup[] wheels, int layerMask, ContactPatch[] patches)
        {
            if (_disposed) return;
            var query = new QueryParameters(layerMask, false, QueryTriggerInteraction.Ignore, false);

            for (int w = 0; w < WheelCount; w++)
            {
                ref WheelSampleSetup s = ref wheels[w];
                int nr = Radial[w], nc = Columns[w];
                float rs = Mathf.Min(SphereRadius[w], s.Radius * 0.45f);
                float halfSpan = Mathf.Max(0f, s.Width * 0.5f - rs);
                float step = nr > 1 ? 2f * ArcRad[w] / (nr - 1) : 0f;
                _cosHalfStep[w] = Mathf.Cos(Mathf.Min(step * 0.5f, 1.2f)) - 1e-4f;

                int k = _offset[w];
                for (int c = 0; c < nc; c++)
                {
                    float u = nc > 1 ? (float)c / (nc - 1) * 2f - 1f : 0f; // -1..1 across the tread
                    float r = s.Radius - s.ShoulderDrop * Mathf.Abs(u);
                    Vector3 origin = s.Hub + s.Axle * (u * halfSpan);
                    float dist = Mathf.Max(0.001f, r - rs);
                    for (int i = 0; i < nr; i++, k++)
                    {
                        float theta = nr > 1 ? -ArcRad[w] + step * i : 0f;
                        Vector3 dir = s.Down * Mathf.Cos(theta) + s.Forward * Mathf.Sin(theta);
                        SampleOrigin[k] = origin;
                        SampleDir[k] = dir;
                        SampleRadius[k] = r;
                        _commands[k] = new SpherecastCommand(origin, rs, dir, query, dist);
                    }
                }
            }

            SpherecastCommand.ScheduleBatch(_commands, _hits, 8, 1).Complete();

            for (int w = 0; w < WheelCount; w++)
                Fuse(w, ref wheels[w], ref patches[w]);
        }

        private void Fuse(int w, ref WheelSampleSetup s, ref ContactPatch patch)
        {
            int start = _offset[w], count = SampleCount(w);
            float rs = Mathf.Min(SphereRadius[w], s.Radius * 0.45f);
            float cosHalf = _cosHalfStep[w];

            float maxDepth = 0f, wsum = 0f;
            Vector3 nsum = Vector3.zero, psum = Vector3.zero;
            int deepest = -1, hits = 0;

            for (int k = start; k < start + count; k++)
            {
                RaycastHit hit = _hits[k];
                SampleHit[k] = false;
                SampleDepth[k] = 0f;
                if (hit.collider == null) { SamplePoint[k] = SampleOrigin[k] + SampleDir[k] * SampleRadius[k]; continue; }

                Vector3 origin = SampleOrigin[k];
                Vector3 dir = SampleDir[k];
                float r = SampleRadius[k];
                Vector3 n, p;
                float depth;

                if (hit.distance <= 0f)
                {
                    // Sphere started inside geometry: treat as maximal penetration along this ray.
                    n = -dir;
                    p = origin + dir * (r * 0.5f);
                    depth = r - rs;
                }
                else
                {
                    n = hit.normal;
                    p = hit.point;
                    // Planar: exact penetration of the tire circle into the plane of the hit, independent of sample
                    // spacing. Right for smooth ground, but a finite feature (curb face, rock side) would push with
                    // its whole infinite plane.
                    float na = Vector3.Dot(n, s.Axle);
                    float rPerp = r * Mathf.Sqrt(Mathf.Max(0f, 1f - na * na));
                    Vector3 toOrigin = origin - p;
                    float planar = rPerp - Vector3.Dot(toOrigin, n);
                    // Point: how far the hit point itself is inside the tire circle (in the wheel plane). Exact for
                    // edges and corners, a lower bound elsewhere.
                    Vector3 inPlane = toOrigin - s.Axle * Vector3.Dot(toOrigin, s.Axle);
                    float point = r - inPlane.magnitude;
                    // On smooth ground at least one ray is within half a step of the normal: trust planar there.
                    depth = -Vector3.Dot(dir, n) >= cosHalf ? planar : Mathf.Min(planar, point);
                }

                SamplePoint[k] = p;
                if (depth <= 0f) continue;

                SampleHit[k] = true;
                SampleDepth[k] = depth;
                hits++;
                float wgt = depth * depth;
                wsum += wgt;
                nsum += n * wgt;
                psum += p * wgt;
                if (depth > maxDepth) { maxDepth = depth; deepest = k; }
            }

            patch.HitCount = hits;
            if (hits == 0 || wsum <= 0f)
            {
                patch.Grounded = false;
                patch.Penetration = 0f;
                patch.Collider = null;
                patch.Body = null;
                patch.Normal = -s.Down;
                patch.Point = s.Hub + s.Down * s.Radius;
                patch.Forward = s.Forward;
                patch.Lateral = s.Axle;
                return;
            }

            Vector3 normal = nsum.sqrMagnitude > 1e-12f ? nsum.normalized : -s.Down;
            Vector3 lat = s.Axle - normal * Vector3.Dot(s.Axle, normal);
            if (lat.sqrMagnitude < 1e-6f) lat = Vector3.Cross(normal, s.Forward); // wall against the sidewall
            lat.Normalize();
            Vector3 fwd = Vector3.Cross(lat, normal);

            RaycastHit deep = _hits[deepest];
            patch.Grounded = true;
            patch.Penetration = maxDepth;
            patch.Normal = normal;
            patch.Point = psum / wsum;
            patch.Forward = fwd;
            patch.Lateral = lat;
            patch.Collider = deep.collider;
            patch.Body = deep.rigidbody;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_commands.IsCreated) _commands.Dispose();
            if (_hits.IsCreated) _hits.Dispose();
        }
    }
}
