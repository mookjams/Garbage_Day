using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using GarbageDay.Bins;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only scaffolding: builds a starter set of rubbish prefabs and points every
    /// bin and bag at them.
    ///
    /// WHY PREFABS RATHER THAN MORE GENERATOR CODE
    /// Rubbish shape was hardcoded as CreatePrimitive(Cube), so "add a different shape"
    /// meant editing C#. These are ordinary prefabs: to add a shape you duplicate one, to
    /// replace a shape with a real model you drop the mesh in and delete the primitive,
    /// and to change the mix you edit an array in the Inspector. None of that needs me.
    ///
    /// Each is deliberately built from a primitive so there's something to look at now,
    /// and deliberately shallow - one mesh, one collider - so swapping the mesh for a
    /// modelled one is a two-minute job rather than an excavation.
    /// </summary>
    public static class GarbageDayTrashPrefabSetup
    {
        private const string TrashFolder = "Assets/Prefabs/Trash";
        private const string MaterialFolder = "Assets/Materials/Prototype";

        /// <summary>
        /// The starter set. Name, primitive, local scale, and which material family it
        /// belongs to - enough variety that a spill reads as rubbish rather than as a
        /// bag of identical blocks.
        /// </summary>
        private static readonly (string Name, PrimitiveType Shape, Vector3 Scale, string Material)[] Starters =
        {
            ("Trash_Box",     PrimitiveType.Cube,     new Vector3(0.13f, 0.10f, 0.11f), "Card"),
            ("Trash_Carton",  PrimitiveType.Cube,     new Vector3(0.08f, 0.17f, 0.08f), "Card"),
            ("Trash_Flat",    PrimitiveType.Cube,     new Vector3(0.16f, 0.03f, 0.13f), "Card"),
            ("Trash_Bottle",  PrimitiveType.Capsule,  new Vector3(0.07f, 0.09f, 0.07f), "Plastic"),
            ("Trash_Can",     PrimitiveType.Cylinder, new Vector3(0.08f, 0.06f, 0.08f), "Metal"),
            ("Trash_Ball",    PrimitiveType.Sphere,   new Vector3(0.11f, 0.10f, 0.11f), "Plastic"),
        };

        [MenuItem("Garbage Day/Setup/21. Create Trash Piece Prefabs", false, 21)]
        public static void CreateTrashPrefabs()
        {
            EnsureFolder("Assets/Prefabs");
            EnsureFolder(TrashFolder);

            var materials = new Dictionary<string, Material>
            {
                ["Card"]    = GetOrCreateMaterial("Proto_TrashCard",    new Color(0.46f, 0.38f, 0.24f)),
                ["Plastic"] = GetOrCreateMaterial("Proto_TrashPlastic", new Color(0.62f, 0.68f, 0.66f)),
                ["Metal"]   = GetOrCreateMaterial("Proto_TrashMetal",   new Color(0.55f, 0.57f, 0.60f)),
            };

            var prefabs = new List<GameObject>();
            int made = 0;

            foreach ((string name, PrimitiveType shape, Vector3 scale, string mat) in Starters)
            {
                string path = $"{TrashFolder}/{name}.prefab";

                var existing = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (existing != null)
                {
                    // Never overwrite. If you've replaced Trash_Bottle's cube with a real
                    // modelled bottle, re-running this step must not undo that.
                    prefabs.Add(existing);
                    continue;
                }

                prefabs.Add(BuildPrefab(name, shape, scale, materials[mat], path));
                made++;
            }

            int wired = AssignToContents(prefabs);

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(
                UnityEngine.SceneManagement.SceneManager.GetActiveScene());

            Debug.Log($"[Garbage Day] {made} new trash prefabs in {TrashFolder} " +
                      $"({Starters.Length} total), assigned to {wired} bins and bags.\n" +
                      "TO ADD A SHAPE: duplicate one of these, change it, and drag it into " +
                      "Piece Prefabs on a bin's TrashHolder.\n" +
                      "TO USE A REAL MODEL: open a prefab, swap the mesh, keep a convex " +
                      "collider on it. Nothing else needs to change.\n" +
                      "Existing prefabs are never overwritten by re-running this.\n" +
                      "SAVE THE SCENE.");
        }

        private static GameObject BuildPrefab(string name, PrimitiveType shape, Vector3 scale,
                                              Material material, string path)
        {
            // Built under a plain root so the mesh is a CHILD. That's what lets you delete
            // the placeholder and drop a modelled mesh in without disturbing the root's
            // collider, scale or the components RubbishSpawner adds at runtime.
            var root = new GameObject(name);

            GameObject mesh = GameObject.CreatePrimitive(shape);
            mesh.name = "Mesh";
            mesh.transform.SetParent(root.transform, false);
            mesh.transform.localScale = scale;

            // The collider belongs on the ROOT, sized to match, so the rigidbody and the
            // collider share a transform. A collider on a scaled child of a scaled parent
            // is how you get physics that behaves differently to how it looks.
            Object.DestroyImmediate(mesh.GetComponent<Collider>());

            var box = root.AddComponent<BoxCollider>();
            box.size = ColliderSizeFor(shape, scale);

            var renderer = mesh.GetComponent<Renderer>();
            if (renderer != null)
            {
                if (material != null) renderer.sharedMaterial = material;

                // Loose rubbish casting shadows is a lot of draw calls for something the
                // player looks at for two seconds.
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);

            return prefab;
        }

        /// <summary>
        /// A box collider sized to the model, whatever the model is.
        ///
        /// Every shape gets a box rather than a matching primitive collider on purpose.
        /// Sphere and capsule colliders take their radius from the LARGEST scale axis, so
        /// a squashed one collides as though it were never squashed - a flattened tin
        /// that rolls like a ball. A box always matches what you can see.
        /// </summary>
        private static Vector3 ColliderSizeFor(PrimitiveType shape, Vector3 scale)
        {
            // Unity's capsule and cylinder primitives are 2 units tall against 1 wide.
            bool tall = shape == PrimitiveType.Capsule || shape == PrimitiveType.Cylinder;

            return new Vector3(scale.x, tall ? scale.y * 2f : scale.y, scale.z);
        }

        /// <summary>
        /// Points every RubbishSpawner in the scene at the starter set.
        ///
        /// Pushed through SerializedObject rather than left to a C# default, because the
        /// bins and bags already exist in the scene and a changed default would never
        /// reach them.
        /// </summary>
        private static int AssignToContents(List<GameObject> prefabs)
        {
            RubbishSpawner[] all = Object.FindObjectsByType<RubbishSpawner>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            int wired = 0;

            foreach (RubbishSpawner contents in all)
            {
                var so = new SerializedObject(contents);
                SerializedProperty list = so.FindProperty("piecePrefabs");
                if (list == null) continue;

                list.arraySize = prefabs.Count;
                for (int i = 0; i < prefabs.Count; i++)
                    list.GetArrayElementAtIndex(i).objectReferenceValue = prefabs[i];

                so.ApplyModifiedPropertiesWithoutUndo();

                // Prefab instances need the change pushed to the asset, or it lives as an
                // override on one instance and the other seven keep the old list.
                if (PrefabUtility.IsPartOfPrefabInstance(contents))
                    PrefabUtility.ApplyPrefabInstance(
                        contents.transform.root.gameObject, InteractionMode.AutomatedAction);

                wired++;
            }

            return wired;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;

            int slash = path.LastIndexOf('/');
            AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
        }

        private static Material GetOrCreateMaterial(string name, Color color)
        {
            string path = $"{MaterialFolder}/{name}.mat";

            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) return null;

            EnsureFolder("Assets/Materials");
            EnsureFolder(MaterialFolder);

            var material = new Material(shader) { color = color };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
