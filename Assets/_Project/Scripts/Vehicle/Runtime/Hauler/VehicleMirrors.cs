using System.Collections.Generic;
using Breaker.Net;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Mirrors that show what is behind. While the local player sits in a vehicle, every piece of its glass in the
    /// model's <c>mirror</c> material gets a planar reflection probe on its plane and becomes polished metal, so it
    /// reflects the world from wherever the player's eye is. Only the vehicle the player is in has them; the others
    /// keep the plain glass. To stay cheap on small graphics chips each reflection is a small picture (see
    /// <see cref="Resolution"/>) drawn without shadows, fog volumes, ambient occlusion or effects, out to
    /// <see cref="Range"/> metres, and the mirrors take turns being redrawn, one every <see cref="EveryFrames"/> frames.
    /// </summary>
    public sealed class VehicleMirrors : MonoBehaviour
    {
        [Tooltip("Side of each mirror's reflection picture, by quality budget (Performant, Balanced, High).")]
        public PlanarReflectionAtlasResolution[] Resolution = { PlanarReflectionAtlasResolution.Resolution256, PlanarReflectionAtlasResolution.Resolution256, PlanarReflectionAtlasResolution.Resolution512 };
        [Tooltip("Redraw one mirror every this many frames, by quality budget (Performant, Balanced, High).")]
        public int[] EveryFrames = { 2, 1, 1 };
        [Tooltip("How far a mirror shows (m).")]
        public float Range = 160f;
        [Tooltip("How dark the glass is: the share of light it gives back.")]
        public float Reflectance = 1f;

        private sealed class Glass
        {
            public PlanarReflectionProbe Probe;
            public Renderer Renderer;
            public Material[] Original;
        }

        private readonly List<Glass> _glass = new List<Glass>();
        private NetVehicle _for;
        private int _turn, _frame, _seen;

        /// <summary>For checking: which vehicle has mirrors now, how many pieces of glass, and how many mirror materials were seen.</summary>
        public string Report => $"{(_for != null ? _for.name : "none")} glass {_glass.Count} seen {_seen}";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            SceneManager.sceneLoaded -= OnLoaded;
            SceneManager.sceneLoaded += OnLoaded;
            OnLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }

        // Always there: the player may be put in the world after the scene has loaded.
        private static void OnLoaded(Scene scene, LoadSceneMode mode)
        {
            if (FindFirstObjectByType<VehicleMirrors>() != null) return;
            new GameObject("VehicleMirrors").AddComponent<VehicleMirrors>();
        }

        private static PlayerRig Local()
        {
            if (PlayerCondition.Instance != null)
            {
                PlayerRig rig = PlayerCondition.Instance.GetComponentInParent<PlayerRig>();
                if (rig == null) rig = PlayerCondition.Instance.GetComponentInChildren<PlayerRig>();
                if (rig != null) return rig;
            }
            return FindFirstObjectByType<PlayerRig>();
        }

        private int Tier
        {
            get
            {
                string n = RenderBudget.Current.Name ?? "";
                return n.StartsWith("Perf") ? 0 : n.StartsWith("Bal") ? 1 : 2;
            }
        }

        private void Update()
        {
            PlayerRig rig = Local();
            NetVehicle now = rig != null && rig.Seated ? rig.Current : null;
            if (now != _for)
            {
                Clear();
                _for = now;
                if (now != null) Build(now.transform);
            }
            if (_glass.Count == 0) return;

            // One mirror at a time, in turn.
            int every = Mathf.Max(1, EveryFrames[Mathf.Clamp(Tier, 0, EveryFrames.Length - 1)]);
            if (++_frame % every != 0) return;
            _turn = (_turn + 1) % _glass.Count;
            Glass g = _glass[_turn];
            if (g.Probe != null) g.Probe.RequestRenderNextUpdate();
        }

        private void OnDisable() => Clear();

        private void Clear()
        {
            foreach (Glass g in _glass)
            {
                if (g.Probe != null) Destroy(g.Probe.gameObject);
                if (g.Renderer != null) g.Renderer.sharedMaterials = g.Original;
            }
            _glass.Clear();
        }

        private void Build(Transform vehicle)
        {
            _seen = 0;
            Vector3 back = -vehicle.forward;
            foreach (MeshRenderer r in vehicle.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                MeshFilter mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || !mf.sharedMesh.isReadable) continue;
                Material[] swapped = null;
                for (int s = 0; s < mats.Length && s < mf.sharedMesh.subMeshCount; s++)
                {
                    if (mats[s] == null || !mats[s].name.StartsWith("mirror", System.StringComparison.OrdinalIgnoreCase)) continue;
                    _seen++;
                    if (!Plane(mf.sharedMesh, s, r.transform, back, out Vector3 centre, out Vector3 normal, out Vector3 up, out Vector2 size)) continue;
                    swapped ??= (Material[])mats.Clone();
                    swapped[s] = Polished(mats[s]);
                    _glass.Add(new Glass { Probe = Probe(r.transform, centre, normal, up, size), Renderer = r, Original = mats });
                }
                if (swapped != null) r.sharedMaterials = swapped;
            }
            foreach (Glass g in _glass) g.Probe.RequestRenderNextUpdate();
        }

        /// <summary>The plane of one piece of glass in world space: its middle, the way it faces, its up, and its size.</summary>
        private static bool Plane(Mesh mesh, int sub, Transform t, Vector3 back, out Vector3 centre, out Vector3 normal, out Vector3 up, out Vector2 size)
        {
            centre = normal = up = Vector3.zero;
            size = Vector2.zero;
            int[] tris = mesh.GetTriangles(sub);
            if (tris.Length < 3) return false;
            Vector3[] v = mesh.vertices;
            float area = 0f, biggest = 0f;
            // Glass may be modelled as a thin slab, with faces all round: the plane is the largest face turned towards
            // the back of the vehicle (where a mirror looks), together with every face lying parallel to it.
            Vector3 face = Vector3.zero;
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector3 a = t.TransformPoint(v[tris[i]]), b = t.TransformPoint(v[tris[i + 1]]), c = t.TransformPoint(v[tris[i + 2]]);
                Vector3 n = Vector3.Cross(b - a, c - a);
                float w = n.magnitude * 0.5f;
                area += w;
                centre += (a + b + c) / 3f * w;
                if (w > biggest && Vector3.Dot(n.normalized, back) > 0.3f) { biggest = w; face = n.normalized; }
            }
            if (area < 1e-6f || biggest <= 0f) return false;
            for (int i = 0; i < tris.Length; i += 3)
            {
                Vector3 a = t.TransformPoint(v[tris[i]]), b = t.TransformPoint(v[tris[i + 1]]), c = t.TransformPoint(v[tris[i + 2]]);
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude > 1e-14f && Vector3.Dot(n.normalized, face) > 0.95f) normal += n;
            }
            if (normal.sqrMagnitude < 1e-12f) return false;
            centre /= area;
            normal.Normalize();
            up = Vector3.ProjectOnPlane(t.root.up, normal);
            if (up.sqrMagnitude < 1e-4f) up = Vector3.ProjectOnPlane(t.root.forward, normal);
            up.Normalize();
            Vector3 right = Vector3.Cross(up, normal);
            float minX = 1e9f, maxX = -1e9f, minY = 1e9f, maxY = -1e9f;
            foreach (int i in tris)
            {
                Vector3 d = t.TransformPoint(v[i]) - centre;
                float x = Vector3.Dot(d, right), y = Vector3.Dot(d, up);
                minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
            }
            size = new Vector2(maxX - minX, maxY - minY);
            return true;
        }

        private static Material Polished(Material from)
        {
            var m = new Material(from) { name = from.name + " (polished)" };
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 1f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 1f);
            if (m.HasProperty("_SmoothnessRemapMax")) m.SetFloat("_SmoothnessRemapMax", 1f);
            if (m.HasProperty("_SmoothnessRemapMin")) m.SetFloat("_SmoothnessRemapMin", 1f);
            if (m.HasProperty("_MaskMap")) m.SetTexture("_MaskMap", null);
            if (m.HasProperty("_BaseColorMap")) m.SetTexture("_BaseColorMap", null);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(0.9f, 0.91f, 0.92f, 1f));
            HDMaterial.ValidateMaterial(m);
            return m;
        }

        private PlanarReflectionProbe Probe(Transform glass, Vector3 centre, Vector3 normal, Vector3 up, Vector2 size)
        {
            var go = new GameObject("MirrorProbe");
            go.transform.SetParent(glass, false);
            go.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(normal, up));
            var p = go.AddComponent<PlanarReflectionProbe>();
            p.mode = UnityEngine.Rendering.HighDefinition.ProbeSettings.Mode.Realtime;
            p.realtimeMode = UnityEngine.Rendering.HighDefinition.ProbeSettings.RealtimeMode.OnDemand;
            // Set up once it is awake: its settings are only made on enable.
            ref var s = ref p.settingsRaw;
            s.influence ??= new InfluenceVolume();
            // The mirror's plane is the probe's own: it faces along the probe's forward.
            s.proxySettings.useInfluenceVolumeAsProxyVolume = true;
            s.proxySettings.mirrorPositionProxySpace = Vector3.zero;
            s.proxySettings.mirrorRotationProxySpace = Quaternion.identity;
            s.influence.shape = InfluenceShape.Box;
            s.influence.boxSize = new Vector3(size.x + 0.04f, size.y + 0.04f, 0.06f);
            s.influence.boxBlendDistancePositive = Vector3.zero;
            s.influence.boxBlendDistanceNegative = Vector3.zero;
            s.lighting.multiplier = Reflectance;
            s.resolutionScalable.useOverride = true;
            s.resolutionScalable.@override = Resolution[Mathf.Clamp(Tier, 0, Resolution.Length - 1)];
            s.cameraSettings.frustum.farClipPlaneRaw = Range;
            s.cameraSettings.frustum.nearClipPlaneRaw = 0.05f;
            // What a mirror is not worth drawing again.
            s.cameraSettings.customRenderingSettings = true;
            foreach (FrameSettingsField f in new[]
                     {
                         FrameSettingsField.ShadowMaps, FrameSettingsField.ContactShadows, FrameSettingsField.ScreenSpaceShadows, FrameSettingsField.Volumetrics,
                         FrameSettingsField.SSAO, FrameSettingsField.SSR, FrameSettingsField.SSGI, FrameSettingsField.Postprocess, FrameSettingsField.Decals,
                         FrameSettingsField.MotionVectors, FrameSettingsField.SubsurfaceScattering, FrameSettingsField.Refraction, FrameSettingsField.Distortion,
                         FrameSettingsField.VolumetricClouds, FrameSettingsField.TransparentPostpass, FrameSettingsField.LowResTransparent,
                     })
            {
                s.cameraSettings.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)f] = true;
                s.cameraSettings.renderingPathCustomFrameSettings.SetEnabled(f, false);
            }
            return p;
        }
    }
}
