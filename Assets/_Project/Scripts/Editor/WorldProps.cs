using System.Text;
using UnityEditor;
using UnityEngine;

namespace Breaker.EditorTools
{
    /// <summary>
    /// A far level of detail for the scanned props the terrain plants among its trees (rocks, a stump, branches, ferns,
    /// shrubs). They came with one level of 6 000 to 63 000 triangles each, and a few hundred in view cost more than the
    /// whole forest on a small graphics chip. <c>tools/blender/common/prop_lod.py</c> writes each one reduced to one or
    /// two thousand triangles (<c>Generated/Nature/Lod</c>); this puts it into the prop's prefab as the level used once
    /// the prop is smaller than <see cref="NearHeight"/> of the screen, with the same material, place and size.
    /// Editor remote <c>prop-lods</c>; it can be run again.
    /// </summary>
    public static class WorldProps
    {
        private const string Prefabs = "Assets/_Project/Generated/Nature/Prefabs", Lods = "Assets/_Project/Generated/Nature/Lod";
        private static readonly string[] Ids = { "rock_07", "rock_09", "rock_moss_set_01", "tree_stump_01", "dry_branches_medium_01", "fern_02", "shrub_03" };

        /// <summary>Share of the screen's height below which a prop is drawn from its far model.</summary>
        public const float NearHeight = 0.12f;

        public static string AddLods()
        {
            var sb = new StringBuilder("ok");
            foreach (string id in Ids)
            {
                string lodPath = $"{Lods}/{id}_lod1.fbx", prefabPath = $"{Prefabs}/{id}.prefab";
                if (AssetImporter.GetAtPath(lodPath) is ModelImporter mi && (mi.materialImportMode != ModelImporterMaterialImportMode.None || mi.importAnimation))
                {
                    mi.materialImportMode = ModelImporterMaterialImportMode.None;
                    mi.importAnimation = false;
                    mi.SaveAndReimport();
                }
                var far = AssetDatabase.LoadAssetAtPath<GameObject>(lodPath);
                if (far == null || !System.IO.File.Exists(prefabPath)) { sb.Append($" | {id}: missing"); continue; }

                GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
                Transform model = root.transform.Find("Model");
                Transform old = root.transform.Find("Far");
                if (old != null) Object.DestroyImmediate(old.gameObject);
                LODGroup group = root.GetComponent<LODGroup>();
                LOD[] lods = group.GetLODs();
                float cull = lods[lods.Length - 1].screenRelativeTransitionHeight;
                MeshRenderer[] near = model.GetComponentsInChildren<MeshRenderer>();

                var copy = (GameObject)PrefabUtility.InstantiatePrefab(far, root.transform);
                PrefabUtility.UnpackPrefabInstance(copy, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                copy.name = "Far";
                copy.transform.localPosition = model.localPosition;
                copy.transform.localRotation = model.localRotation;
                copy.transform.localScale = model.localScale;
                MeshRenderer[] farRends = copy.GetComponentsInChildren<MeshRenderer>();
                Material mat = near[0].sharedMaterial;
                foreach (MeshRenderer r in farRends)
                {
                    var mats = new Material[r.sharedMaterials.Length];
                    for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                    r.sharedMaterials = mats;
                    r.shadowCastingMode = near[0].shadowCastingMode;
                }

                // The far model must stand where the near one does: compare their bounds.
                Bounds a = Encapsulated(near), b = Encapsulated(farRends);
                float sizeOff = (a.size - b.size).magnitude / Mathf.Max(0.001f, a.size.magnitude), centreOff = (a.center - b.center).magnitude / Mathf.Max(0.001f, a.size.magnitude);

                int tn = 0, tf = 0;
                foreach (MeshRenderer r in near) tn += Tris(r);
                foreach (MeshRenderer r in farRends) tf += Tris(r);
                group.SetLODs(new[] { new LOD(Mathf.Max(NearHeight, cull + 0.01f), near), new LOD(cull, farRends) });
                group.RecalculateBounds();
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                PrefabUtility.UnloadPrefabContents(root);
                sb.Append($" | {id} {tn}->{tf} tris, size off {sizeOff:P0}, centre off {centreOff:P0}");
            }
            foreach (Terrain t in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None)) t.terrainData.RefreshPrototypes();
            AssetDatabase.SaveAssets();
            return sb.ToString();
        }

        private static Bounds Encapsulated(MeshRenderer[] rends)
        {
            Bounds b = rends[0].bounds;
            foreach (MeshRenderer r in rends) b.Encapsulate(r.bounds);
            return b;
        }

        private static int Tris(MeshRenderer r)
        {
            MeshFilter f = r.GetComponent<MeshFilter>();
            if (f == null || f.sharedMesh == null) return 0;
            int n = 0;
            for (int s = 0; s < f.sharedMesh.subMeshCount; s++) n += (int)f.sharedMesh.GetIndexCount(s) / 3;
            return n;
        }
    }
}
