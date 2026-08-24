using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using GarbageDay.Vehicle;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only scaffolding for Stage 5: builds a placeholder garbage truck.
    ///
    /// Dimensions are real (8.0 x 2.5 x 3.2m) so that handling tuned now still holds when
    /// the Meshy model replaces the box. Getting the size right matters more than getting
    /// the look right - a truck that drives well at the wrong scale drives badly at the
    /// right one.
    /// </summary>
    public static class GarbageDayStage5Setup
    {
        private const string MaterialFolder = "Assets/Materials/Prototype";
        private const string InputAssetPath = "Assets/InputSystem_Actions.inputactions";
        private const string TruckName = "GarbageTruck";

        // Real garbage truck proportions, in metres.
        private const float Length = 8.0f;
        private const float Width = 2.5f;
        private const float Height = 3.2f;

        [MenuItem("Garbage Day/Setup/9. Create Garbage Truck", false, 9)]
        public static void CreateTruck()
        {
            if (GameObject.Find(TruckName) != null)
            {
                Debug.Log($"[Garbage Day] '{TruckName}' already exists - delete it first to rebuild.");
                return;
            }

            Material bodyMat = GetOrCreateMaterial("Proto_TruckBody", new Color(0.30f, 0.45f, 0.35f));
            Material cabMat = GetOrCreateMaterial("Proto_TruckCab", new Color(0.80f, 0.78f, 0.72f));
            Material glassMat = GetOrCreateMaterial("Proto_TruckGlass", new Color(0.35f, 0.48f, 0.55f));
            Material hopperMat = GetOrCreateMaterial("Proto_TruckHopper", new Color(0.22f, 0.26f, 0.24f));
            Material wheelMat = GetOrCreateMaterial("Proto_BinWheel", new Color(0.08f, 0.08f, 0.09f));

            var truck = new GameObject(TruckName);
            Undo.RegisterCreatedObjectUndo(truck, "Create Garbage Truck");

            // The street runs along X, so the truck is yawed 90 degrees to face down it.
            // Parked on the bin side so a test drive doesn't start with a U-turn.
            truck.transform.position = new Vector3(-30f, 0f, 1.6f);
            truck.transform.rotation = Quaternion.Euler(0f, 90f, 0f);

            // --- Physics -------------------------------------------------------
            var box = truck.AddComponent<BoxCollider>();
            box.size = new Vector3(Width, Height, Length);
            box.center = new Vector3(0f, Height * 0.5f, 0f);

            truck.AddComponent<Rigidbody>();

            // --- Visuals (colliders stripped - the box above is the only one) ----
            var visual = new GameObject("Visual");
            visual.transform.SetParent(truck.transform, false);

            float halfLength = Length * 0.5f;

            // Hopper body: the back two-thirds, where rubbish goes.
            MakePart(visual.transform, "Body",
                new Vector3(0f, 1.75f, -0.9f),
                new Vector3(Width, 2.5f, Length - 2.6f), bodyMat);

            // Cab at the front.
            MakePart(visual.transform, "Cab",
                new Vector3(0f, 1.15f, halfLength - 1.3f),
                new Vector3(Width, 2.3f, 2.6f), cabMat);

            MakePart(visual.transform, "Windscreen",
                new Vector3(0f, 1.85f, halfLength - 0.15f),
                new Vector3(Width - 0.25f, 0.9f, 0.12f), glassMat);

            // Rear loading area. Stage 7 attaches the collection trigger here, so it's
            // marked out now to make that position obvious.
            MakePart(visual.transform, "RearHopper",
                new Vector3(0f, 1.1f, -halfLength + 0.35f),
                new Vector3(Width - 0.2f, 1.6f, 0.7f), hopperMat);

            MakePart(visual.transform, "RearStep",
                new Vector3(0f, 0.35f, -halfLength - 0.15f),
                new Vector3(Width - 0.6f, 0.14f, 0.6f), hopperMat);

            // Wheels - cosmetic. Rotated so their axis runs across the truck.
            float wheelZFront = halfLength - 1.5f;
            float wheelInset = Width * 0.5f;
            BuildWheel(visual.transform, "Wheel_FL", new Vector3(-wheelInset, 0.55f, wheelZFront), wheelMat);
            BuildWheel(visual.transform, "Wheel_FR", new Vector3(wheelInset, 0.55f, wheelZFront), wheelMat);
            BuildWheel(visual.transform, "Wheel_RL", new Vector3(-wheelInset, 0.55f, -halfLength + 1.6f), wheelMat);
            BuildWheel(visual.transform, "Wheel_RR", new Vector3(wheelInset, 0.55f, -halfLength + 1.6f), wheelMat);

            // --- Anchor points for later stages ---------------------------------
            // Created now so Stage 6 and 7 have somewhere to attach rather than needing
            // the truck rebuilt.
            var driverSeat = new GameObject("DriverSeat");
            driverSeat.transform.SetParent(truck.transform, false);
            driverSeat.transform.localPosition = new Vector3(-0.6f, 1.35f, halfLength - 1.6f);

            var exitPoint = new GameObject("DriverExitPoint");
            exitPoint.transform.SetParent(truck.transform, false);
            exitPoint.transform.localPosition = new Vector3(-(Width * 0.5f + 1.1f), 0.1f, halfLength - 1.6f);

            var collectionPoint = new GameObject("RearCollectionPoint");
            collectionPoint.transform.SetParent(truck.transform, false);
            collectionPoint.transform.localPosition = new Vector3(0f, 1.0f, -halfLength - 1.0f);

            // --- Controller ------------------------------------------------------
            var controller = truck.AddComponent<TruckController>();

            var inputAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputAssetPath);
            if (inputAsset != null)
            {
                var so = new SerializedObject(controller);
                so.FindProperty("inputActions").objectReferenceValue = inputAsset;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                Debug.LogWarning($"[Garbage Day] Couldn't find {InputAssetPath}. Assign the " +
                                 "Input Actions field on TruckController by hand.");
            }

            Selection.activeGameObject = truck;
            EditorSceneManager.MarkSceneDirty(truck.scene);
            Debug.Log("[Garbage Day] Garbage truck built at the west end of the street. " +
                      "Save the scene and press Play - WASD drives it directly for now.");
        }

        private static void BuildWheel(Transform parent, string name, Vector3 localPosition, Material material)
        {
            GameObject wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wheel.name = name;
            wheel.transform.SetParent(parent, false);
            wheel.transform.localPosition = localPosition;

            // Unity's cylinder stands on Y and is 2 units tall; rotating 90 on Z lays it
            // on its side so the axis runs across the truck.
            wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            wheel.transform.localScale = new Vector3(1.1f, 0.22f, 1.1f);

            Object.DestroyImmediate(wheel.GetComponent<Collider>());

            var renderer = wheel.GetComponent<Renderer>();
            if (renderer != null && material != null) renderer.sharedMaterial = material;
        }

        private static void MakePart(Transform parent, string name, Vector3 localPosition,
                                     Vector3 localScale, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;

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
