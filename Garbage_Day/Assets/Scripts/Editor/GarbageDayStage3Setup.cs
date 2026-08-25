using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using GarbageDay.Bins;
using GarbageDay.Interaction;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only scaffolding for Stage 3: adds the carry component to the Player and
    /// puts a wheelie bin at the curb outside each house.
    ///
    /// Throwaway. Once bins are a prefab this whole file goes.
    /// </summary>
    public static class GarbageDayStage3Setup
    {
        private const string MaterialFolder = "Assets/Materials/Prototype";
        /// <summary>Houses on the test street, and therefore bins. Read by Verify Scene.</summary>
        public const int HouseCount = 8;

        [MenuItem("Garbage Day/Setup/6. Create Garbage Bins", false, 6)]
        public static void CreateBins()
        {
            GameObject player = GameObject.Find("Player");
            if (player == null)
            {
                Debug.LogError("[Garbage Day] No 'Player' in this scene. Run setup steps 1-5 first.");
                return;
            }

            if (player.GetComponent<PlayerCarry>() == null)
            {
                Undo.AddComponent<PlayerCarry>(player);
                Debug.Log("[Garbage Day] Added PlayerCarry to Player.");
            }

            if (GameObject.Find("GarbageBins") != null)
            {
                Debug.Log("[Garbage Day] 'GarbageBins' already exists - leaving it alone. " +
                          "Delete it first if you want a fresh set.");
                return;
            }

            Material binMat = GetOrCreateMaterial("Proto_Bin", new Color(0.24f, 0.30f, 0.26f));
            Material lidMat = GetOrCreateMaterial("Proto_BinLid", new Color(0.16f, 0.20f, 0.18f));
            Material wheelMat = GetOrCreateMaterial("Proto_BinWheel", new Color(0.08f, 0.08f, 0.09f));

            var root = new GameObject("GarbageBins");
            Undo.RegisterCreatedObjectUndo(root, "Create Garbage Bins");

            for (int i = 0; i < HouseCount; i++)
            {
                // Houses sit at x = -28 + i*8, z = 13. Put each bin at the kerb edge of
                // the north sidewalk, which is where a real collection round would find them.
                float x = -28f + i * 8f;
                BuildBin(root.transform, $"Bin_{i + 1:00}", new Vector3(x, 0.7f, 6.6f),
                         binMat, lidMat, wheelMat);
            }

            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(root.scene);
            Debug.Log($"[Garbage Day] Built {HouseCount} bins. Save the scene, press Play, " +
                      "walk up to one and press E.");
        }

        private static void BuildBin(Transform parent, string name, Vector3 position,
                                     Material bodyMat, Material lidMat, Material wheelMat)
        {
            var bin = new GameObject(name);
            bin.transform.SetParent(parent, false);
            bin.transform.position = position;

            // --- Physics body ------------------------------------------------
            // One collider for the whole bin. Individual wheel colliders would be
            // simulation for its own sake at this stage.
            var box = bin.AddComponent<BoxCollider>();
            box.size = new Vector3(0.58f, 1.05f, 0.68f);
            box.center = new Vector3(0f, 0.05f, 0f);

            bin.AddComponent<Rigidbody>();

            // --- Visuals (no colliders - the box above does the work) ---------
            var visual = new GameObject("Visual");
            visual.transform.SetParent(bin.transform, false);

            MakePart(visual.transform, "Body", PrimitiveType.Cube,
                     new Vector3(0f, 0.02f, 0f), new Vector3(0.56f, 0.95f, 0.66f), bodyMat);

            MakePart(visual.transform, "Lid", PrimitiveType.Cube,
                     new Vector3(0f, 0.53f, -0.02f), new Vector3(0.60f, 0.08f, 0.70f), lidMat);

            // Wheels are cosmetic, but they sell which way the bin tilts.
            MakePart(visual.transform, "Wheel_L", PrimitiveType.Cylinder,
                     new Vector3(-0.24f, -0.48f, -0.24f), new Vector3(0.16f, 0.04f, 0.16f), wheelMat,
                     new Vector3(0f, 0f, 90f));

            MakePart(visual.transform, "Wheel_R", PrimitiveType.Cylinder,
                     new Vector3(0.24f, -0.48f, -0.24f), new Vector3(0.16f, 0.04f, 0.16f), wheelMat,
                     new Vector3(0f, 0f, 90f));

            // --- Grip point ----------------------------------------------------
            // Top rim on the wheel side. Hanging the joint here is what makes the bin
            // tilt back onto its wheels when you pull, instead of dragging flat.
            var grip = new GameObject("GripPoint");
            grip.transform.SetParent(bin.transform, false);
            grip.transform.localPosition = new Vector3(0f, 0.50f, -0.30f);

            var binComponent = bin.AddComponent<GarbageBin>();
            var so = new SerializedObject(binComponent);
            so.FindProperty("gripPoint").objectReferenceValue = grip.transform;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void MakePart(Transform parent, string name, PrimitiveType type,
                                     Vector3 localPosition, Vector3 localScale, Material material,
                                     Vector3? localEuler = null)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;

            if (localEuler.HasValue)
                part.transform.localRotation = Quaternion.Euler(localEuler.Value);

            // Visual only - the bin has a single BoxCollider on its root.
            Object.DestroyImmediate(part.GetComponent<Collider>());

            var renderer = part.GetComponent<Renderer>();
            if (renderer != null && material != null) renderer.sharedMaterial = material;
        }

        private static Material GetOrCreateMaterial(string name, Color color)
        {
            string path = $"{MaterialFolder}/{name}.mat";

            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                AssetDatabase.CreateFolder("Assets", "Materials");
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Materials", "Prototype");

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) return null;

            var material = new Material(shader) { color = color };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
