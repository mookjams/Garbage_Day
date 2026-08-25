using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using GarbageDay.Bins;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only scaffolding: gives every bin a hinged lid and a load of rubbish.
    ///
    /// Upgrades bins already in the scene rather than requiring a rebuild.
    /// </summary>
    public static class GarbageDayTrashSetup
    {
        private const string MaterialFolder = "Assets/Materials/Prototype";

        [MenuItem("Garbage Day/Setup/16. Add Bin Lids + Trash", false, 16)]
        public static void AddLidsAndTrash()
        {
            GarbageBin[] bins = Object.FindObjectsByType<GarbageBin>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            if (bins.Length == 0)
            {
                Debug.LogError("[Garbage Day] No bins in this scene. Run step 6 first.");
                return;
            }

            Material trashMat = GetOrCreateMaterial("Proto_Trash", new Color(0.46f, 0.38f, 0.24f));

            int lids = 0, contents = 0;

            foreach (GarbageBin bin in bins)
            {
                if (SetUpLid(bin)) lids++;
                if (SetUpContents(bin, trashMat)) contents++;
            }

            EditorSceneManager.MarkSceneDirty(bins[0].gameObject.scene);
            Debug.Log($"[Garbage Day] {bins.Length} bins configured " +
                      $"({lids} new lids, {contents} new loads of rubbish; the rest were " +
                      "updated in place).\n" +
                      "Spill on knock-over: ON. Spill at the truck: OFF - the lid opens " +
                      "but nothing tumbles out.\n" +
                      "Save the scene, then knock a bin over to see it dump its load.");
        }

        /// <summary>
        /// Re-parents the existing Lid mesh under a pivot at its BACK EDGE.
        ///
        /// A cube's pivot is its centre, so rotating the lid mesh directly spins it about
        /// its middle and drives half of it through the bin. The pivot is what makes it
        /// hinge.
        /// </summary>
        private static bool SetUpLid(GarbageBin bin)
        {
            if (bin.transform.Find("LidPivot") != null) return false;

            // Built by step 6 at local (0, 0.53, -0.02).
            Transform lid = FindDeep(bin.transform, "Lid");
            if (lid == null)
            {
                Debug.LogWarning($"[Garbage Day] '{bin.name}' has no Lid mesh - skipping its lid.", bin);
                return false;
            }

            var pivotGo = new GameObject("LidPivot");
            pivotGo.transform.SetParent(bin.transform, false);

            // Back edge of the bin mouth: half the bin's 0.68 depth, at lid height.
            pivotGo.transform.localPosition = new Vector3(0f, 0.53f, -0.34f);

            // Keep the lid exactly where it was on screen, now expressed relative to the
            // hinge - worldPositionStays: true does that arithmetic.
            lid.SetParent(pivotGo.transform, true);

            var lidComponent = pivotGo.AddComponent<BinLid>();
            var so = new SerializedObject(lidComponent);
            so.FindProperty("bin").objectReferenceValue = bin;
            so.FindProperty("pivot").objectReferenceValue = pivotGo.transform;
            so.ApplyModifiedPropertiesWithoutUndo();

            return true;
        }

        private static bool SetUpContents(GarbageBin bin, Material trashMat)
        {
            Transform existing = bin.transform.Find("RubbishSpawner");
            bool isNew = existing == null;

            Transform holder;

            if (isNew)
            {
                var holderGo = new GameObject("RubbishSpawner");
                holderGo.transform.SetParent(bin.transform, false);

                // Interior of the bin, a little below the rim so nothing pokes out the top.
                holderGo.transform.localPosition = new Vector3(0f, 0.12f, 0f);
                holder = holderGo.transform;
            }
            else
            {
                holder = existing;
            }

            var contents = holder.GetComponent<RubbishSpawner>();
            if (contents == null) contents = holder.gameObject.AddComponent<RubbishSpawner>();

            var so = new SerializedObject(contents);
            so.FindProperty("bin").objectReferenceValue = bin;
            so.FindProperty("spawnRoot").objectReferenceValue = holder;
            so.FindProperty("pieceMaterial").objectReferenceValue = trashMat;

            // Pushed explicitly rather than relying on the C# default. A component
            // already in the scene keeps whatever value was serialised when the field
            // first existed, so changing the default alone would never reach these bins.
            so.FindProperty("spillOnKnockOver").boolValue = true;
            so.FindProperty("spillOnEmptied").boolValue = false;

            so.ApplyModifiedPropertiesWithoutUndo();

            return isNew;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeep(root.GetChild(i), name);
                if (found != null) return found;
            }

            return null;
        }

        private static Material GetOrCreateMaterial(string name, Color color)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) return null;

            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                AssetDatabase.CreateFolder("Assets", "Materials");
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Materials", "Prototype");

            var material = new Material(shader) { color = color };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
