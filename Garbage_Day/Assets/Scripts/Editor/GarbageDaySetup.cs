using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using GarbageDay.Player;
using GarbageDay.Utility;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only prototype scaffolding. Builds the Stage 1 test street and a
    /// correctly configured Player so you don't have to wire a dozen inspector
    /// fields by hand.
    ///
    /// This is throwaway tooling. Delete the whole file once the real level and
    /// a Player prefab exist. It lives under an Editor/ folder so it is stripped
    /// from builds automatically.
    /// </summary>
    public static class GarbageDaySetup
    {
        private const string PlayerLayerName = "Player";
        private const string InputAssetPath = "Assets/InputSystem_Actions.inputactions";
        private const string MaterialFolder = "Assets/Materials/Prototype";

        // ---------------------------------------------------------------------
        // Menu items
        // ---------------------------------------------------------------------

        [MenuItem("Garbage Day/Setup/1. Build Test Street", false, 1)]
        public static void BuildTestStreet()
        {
            if (GameObject.Find("TestStreet") != null
                && !EditorUtility.DisplayDialog("Test Street already exists",
                    "A GameObject called 'TestStreet' is already in this scene. Build another one?",
                    "Build anyway", "Cancel"))
            {
                return;
            }

            Material grass = GetOrCreateMaterial("Proto_Grass", new Color(0.36f, 0.52f, 0.28f));
            Material road = GetOrCreateMaterial("Proto_Road", new Color(0.20f, 0.20f, 0.22f));
            Material concrete = GetOrCreateMaterial("Proto_Concrete", new Color(0.68f, 0.67f, 0.63f));
            Material houseA = GetOrCreateMaterial("Proto_HouseA", new Color(0.78f, 0.62f, 0.48f));
            Material houseB = GetOrCreateMaterial("Proto_HouseB", new Color(0.55f, 0.63f, 0.72f));
            Material accent = GetOrCreateMaterial("Proto_Accent", new Color(0.85f, 0.45f, 0.25f));

            var root = new GameObject("TestStreet");
            Undo.RegisterCreatedObjectUndo(root, "Build Test Street");

            // Ground, road and sidewalks. The sidewalk is raised 0.15 so it doubles
            // as the curb that bins will sit on from Stage 3 onwards.
            MakeBox(root.transform, "Ground", new Vector3(0f, -0.5f, 0f), new Vector3(100f, 1f, 48f), grass);
            MakeBox(root.transform, "Road", new Vector3(0f, 0.011f, 0f), new Vector3(84f, 0.02f, 9f), road);
            MakeBox(root.transform, "Sidewalk_North", new Vector3(0f, 0.075f, 5.9f), new Vector3(84f, 0.15f, 2.8f), concrete);
            MakeBox(root.transform, "Sidewalk_South", new Vector3(0f, 0.075f, -5.9f), new Vector3(84f, 0.15f, 2.8f), concrete);

            // Eight houses, one per bin for the eventual route.
            var houses = new GameObject("Houses");
            houses.transform.SetParent(root.transform, false);
            for (int i = 0; i < 8; i++)
            {
                float x = -28f + i * 8f;
                Material mat = (i % 2 == 0) ? houseA : houseB;
                MakeBox(houses.transform, $"House_{i + 1:00}", new Vector3(x, 2.3f, 13f), new Vector3(6f, 4.6f, 7f), mat);
            }

            // Movement test obstacles. Stage 1's success condition is "the player can
            // comfortably navigate the street", which means slopes and steps need testing.
            var obstacles = new GameObject("MovementTests");
            obstacles.transform.SetParent(root.transform, false);

            GameObject ramp = MakeBox(obstacles.transform, "Ramp_12deg",
                new Vector3(32f, 0.62f, -10f), new Vector3(9f, 0.4f, 5f), accent);
            ramp.transform.rotation = Quaternion.Euler(0f, 0f, -12f);

            GameObject steepRamp = MakeBox(obstacles.transform, "Ramp_35deg",
                new Vector3(32f, 1.3f, -17f), new Vector3(7f, 0.4f, 5f), accent);
            steepRamp.transform.rotation = Quaternion.Euler(0f, 0f, -35f);

            var steps = new GameObject("Steps");
            steps.transform.SetParent(obstacles.transform, false);
            for (int i = 0; i < 4; i++)
            {
                float h = 0.25f * (i + 1);
                MakeBox(steps.transform, $"Step_{i + 1}",
                    new Vector3(20f - i * 1.2f, h * 0.5f, -12f), new Vector3(1.2f, h, 4f), concrete);
            }

            MakeBox(obstacles.transform, "Wall_SlideTest",
                new Vector3(8f, 1.5f, -12f), new Vector3(0.5f, 3f, 8f), concrete);

            var spawn = new GameObject("PlayerSpawn");
            spawn.transform.SetParent(root.transform, false);
            spawn.transform.position = new Vector3(-32f, 1.2f, 0f);

            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(root.scene);
            Debug.Log("[Garbage Day] Test street built. Now run 'Garbage Day/Setup/2. Create Player'.");
        }

        [MenuItem("Garbage Day/Setup/2. Create Player", false, 2)]
        public static void CreatePlayer()
        {
            int playerLayer = EnsureLayer(PlayerLayerName);

            var player = new GameObject("Player");
            Undo.RegisterCreatedObjectUndo(player, "Create Player");

            GameObject spawn = GameObject.Find("PlayerSpawn");
            player.transform.position = spawn != null ? spawn.transform.position : new Vector3(0f, 1.2f, 0f);

            if (playerLayer >= 0) player.layer = playerLayer;

            // --- Physics body -------------------------------------------------
            var capsule = player.AddComponent<CapsuleCollider>();
            capsule.height = 1.8f;
            capsule.radius = 0.32f;
            capsule.center = new Vector3(0f, 0.9f, 0f);

            var rb = player.AddComponent<Rigidbody>();
            rb.mass = 70f;
            rb.linearDamping = 0f;   // deceleration is handled by the motor, not by damping
            rb.angularDamping = 0.05f;
            rb.freezeRotation = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            // --- Placeholder visuals -----------------------------------------
            var visual = new GameObject("Visual");
            visual.transform.SetParent(player.transform, false);

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(visual.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.9f, 0f);
            body.transform.localScale = new Vector3(0.64f, 0.9f, 0.64f);
            Object.DestroyImmediate(body.GetComponent<Collider>()); // visual only
            SetMaterial(body, GetOrCreateMaterial("Proto_Player", new Color(0.9f, 0.78f, 0.3f)));

            // A nose so you can actually tell which way the player is facing.
            GameObject nose = GameObject.CreatePrimitive(PrimitiveType.Cube);
            nose.name = "FacingMarker";
            nose.transform.SetParent(visual.transform, false);
            nose.transform.localPosition = new Vector3(0f, 1.35f, 0.32f);
            nose.transform.localScale = new Vector3(0.16f, 0.16f, 0.3f);
            Object.DestroyImmediate(nose.GetComponent<Collider>());
            SetMaterial(nose, GetOrCreateMaterial("Proto_Accent", new Color(0.85f, 0.45f, 0.25f)));

            // --- Camera target -------------------------------------------------
            // Cinemachine tracks this, not the player root. Keeping them separate
            // means the camera never inherits the body's turn-to-face rotation.
            var cameraTarget = new GameObject("CameraTarget");
            cameraTarget.transform.SetParent(player.transform, false);
            cameraTarget.transform.localPosition = new Vector3(0f, 1.5f, 0f);

            // --- Scripts --------------------------------------------------------
            var inputHandler = player.AddComponent<PlayerInputHandler>();
            var motor = player.AddComponent<PlayerMotor>();
            player.AddComponent<CursorLocker>();

            // Assign the input asset into the private serialized field.
            var inputAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputAssetPath);
            if (inputAsset != null)
            {
                var so = new SerializedObject(inputHandler);
                so.FindProperty("inputActions").objectReferenceValue = inputAsset;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                Debug.LogWarning($"[Garbage Day] Could not find {InputAssetPath}. " +
                                 "Assign the Input Actions field on PlayerInputHandler manually.");
            }

            // Ground layers = everything except the player, so the capsule never
            // detects itself and reports permanently grounded.
            if (playerLayer >= 0)
            {
                var motorSo = new SerializedObject(motor);
                motorSo.FindProperty("groundLayers").intValue = ~(1 << playerLayer);
                motorSo.ApplyModifiedPropertiesWithoutUndo();
            }

            Selection.activeGameObject = player;
            EditorSceneManager.MarkSceneDirty(player.scene);
            Debug.Log("[Garbage Day] Player created. Next: install Cinemachine and create a FreeLook camera " +
                      "targeting Player/CameraTarget.");
        }

        // ---------------------------------------------------------------------
        // Helpers
        // ---------------------------------------------------------------------

        private static GameObject MakeBox(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.position = position;
            box.transform.localScale = scale;
            box.isStatic = true;
            SetMaterial(box, material);
            return box;
        }

        private static void SetMaterial(GameObject go, Material material)
        {
            if (material == null) return;
            var renderer = go.GetComponent<Renderer>();
            if (renderer != null) renderer.sharedMaterial = material;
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
            if (shader == null)
            {
                Debug.LogWarning("[Garbage Day] No usable shader found; using default materials.");
                return null;
            }

            var material = new Material(shader) { color = color };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>
        /// Returns the index of a layer, creating it in the first free user slot if needed.
        /// Returns -1 if all 32 slots are taken.
        /// </summary>
        private static int EnsureLayer(string layerName)
        {
            int existing = LayerMask.NameToLayer(layerName);
            if (existing >= 0) return existing;

            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0)
            {
                Debug.LogWarning("[Garbage Day] Could not open TagManager.asset to create the Player layer.");
                return -1;
            }

            var tagManager = new SerializedObject(assets[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");

            // User layers start at index 8; 0-7 are reserved by Unity.
            for (int i = 8; i < layers.arraySize; i++)
            {
                SerializedProperty slot = layers.GetArrayElementAtIndex(i);
                if (string.IsNullOrEmpty(slot.stringValue))
                {
                    slot.stringValue = layerName;
                    tagManager.ApplyModifiedProperties();
                    AssetDatabase.SaveAssets();
                    Debug.Log($"[Garbage Day] Created layer '{layerName}' at index {i}.");
                    return i;
                }
            }

            Debug.LogWarning($"[Garbage Day] No free layer slots to create '{layerName}'.");
            return -1;
        }
    }
}
