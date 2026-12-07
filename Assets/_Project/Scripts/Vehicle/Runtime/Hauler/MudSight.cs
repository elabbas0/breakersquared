using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Breaker.Vehicle
{
    /// <summary>
    /// Lines of sight against a vehicle's own shape, for working out at start where mud can get to
    /// (<see cref="VehicleMudDeposits"/>). The vehicle's meshes are copied as colliders into a physics scene of their
    /// own, so nothing else in the world is hit and the vehicle's real colliders are left alone; both faces of every
    /// triangle count. Dispose it when done: the scene goes. Spec: design/quick-specs/mud-skin-2026-12-07.md.
    /// </summary>
    internal sealed class MudSight : IDisposable
    {
        private readonly Scene _scene;
        private readonly PhysicsScene _physics;
        private readonly bool _backfaces;

        /// <summary>A sight scene holding a collider for each of <paramref name="blockers"/>, where it stands now.</summary>
        public MudSight(string name, IEnumerable<MeshFilter> blockers)
        {
            _scene = SceneManager.CreateScene(name, new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            _physics = _scene.GetPhysicsScene();
            foreach (MeshFilter mf in blockers)
            {
                Mesh mesh = mf.sharedMesh;
                if (mesh == null || !mesh.isReadable) continue;
                var go = new GameObject("sight");
                SceneManager.MoveGameObjectToScene(go, _scene);
                Transform tf = mf.transform;
                go.transform.SetPositionAndRotation(tf.position, tf.rotation);
                go.transform.localScale = tf.lossyScale;
                go.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
            _backfaces = Physics.queriesHitBackfaces;
            Physics.queriesHitBackfaces = true;
        }

        /// <summary>True if nothing stands between <paramref name="from"/> and <paramref name="to"/> (the last 12 mm before it not looked at).</summary>
        public bool Clear(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            float length = d.magnitude;
            if (length < 0.02f) return true;
            return !_physics.Raycast(from, d / length, length - 0.012f);
        }

        /// <summary>True if a line out from <paramref name="point"/> along <paramref name="normal"/> leaves the vehicle within <paramref name="reach"/>.</summary>
        public bool Open(Vector3 point, Vector3 normal, float reach) => !_physics.Raycast(point + normal * 0.005f, normal, reach);

        public void Dispose()
        {
            Physics.queriesHitBackfaces = _backfaces;
            if (_scene.IsValid()) SceneManager.UnloadSceneAsync(_scene);
        }
    }
}
