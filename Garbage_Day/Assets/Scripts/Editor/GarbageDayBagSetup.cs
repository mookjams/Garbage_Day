using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using GarbageDay.Bins;
using GarbageDay.Collect;
using GarbageDay.Route;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only scaffolding: puts sacks of rubbish on the kerb beside some of the bins.
    ///
    /// Bags deliberately go NEXT TO bins rather than replacing them, so a single run of
    /// the street exercises both collectables - the slow round trip and the fast throw -
    /// against each other.
    /// </summary>
    public static class GarbageDayBagSetup
    {
        private const string RootName = "TrashBags";

        // Bins are built at x = -28 + i*8, z = 6.6. Bags share that kerb.
        private const float BinZ = 6.6f;
        private const float SidewalkTop = 0.15f;

        // Which houses get bags, and how many. Left deliberately uneven - a street where
        // every house is identical tells you nothing about how a route reads.
        private static readonly int[] HousesWithBags = { 1, 3, 4, 6 };
        private static readonly int[] BagsPerHouse = { 2, 1, 3, 2 };

        /// <summary>
        /// How many bags this step places. Derived from the table above rather than
        /// written down twice, so Verify Scene can't disagree with reality after someone
        /// edits the layout.
        /// </summary>
        public static int TotalBags
        {
            get
            {
                int total = 0;
                foreach (int n in BagsPerHouse) total += n;
                return total;
            }
        }

        [MenuItem("Garbage Day/Setup/19. Add Trash Bags", false, 19)]
        public static void AddTrashBags()
        {
            if (GameObject.Find("GarbageBins") == null)
            {
                Debug.LogError("[Garbage Day] No 'GarbageBins' in this scene. Run step 6 first - " +
                               "bags are placed relative to the bins.");
                return;
            }

            if (GameObject.Find(RootName) != null)
            {
                Debug.Log($"[Garbage Day] '{RootName}' already exists - leaving it alone. " +
                          "Delete it first if you want a fresh set.");
                return;
            }

            Material bagMat = GetOrCreateMaterial("Proto_TrashBag", new Color(0.10f, 0.13f, 0.11f));
            Material bulgeMat = GetOrCreateMaterial("Proto_TrashBagFull", new Color(0.14f, 0.18f, 0.15f));
            Material trashMat = GetOrCreateMaterial("Proto_Trash", new Color(0.46f, 0.38f, 0.24f));

            var root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Add Trash Bags");

            int made = 0;

            for (int h = 0; h < HousesWithBags.Length; h++)
            {
                int house = HousesWithBags[h];
                int count = BagsPerHouse[h];

                float binX = -28f + house * 8f;

                for (int b = 0; b < count; b++)
                {
                    // Fanned out along the kerb beside the bin, staggered off the edge so
                    // they don't spawn intersecting each other and explode apart.
                    float x = binX + 1.15f + b * 0.62f;
                    float z = BinZ - 0.18f + (b % 2) * 0.36f;

                    BuildBag(root.transform, $"Bag_{made + 1:00}",
                             new Vector3(x, SidewalkTop + 0.40f, z), bagMat, bulgeMat, trashMat);
                    made++;
                }
            }

            RelabelRouteHud();

            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(root.scene);

            Debug.Log($"[Garbage Day] {made} trash bags placed beside {HousesWithBags.Length} " +
                      "houses.\n" +
                      "Bags are one-way: throw one into the hopper and it's gone, no " +
                      "emptying and no walk back.\n" +
                      "They burst above 8 m/s of impact, so a full-power throw is a gamble.\n" +
                      "SAVE THE SCENE, then press Play - the route total should now read " +
                      $"{made} higher.");
        }

        private static void BuildBag(Transform parent, string name, Vector3 position,
                                     Material bagMat, Material bulgeMat, Material trashMat)
        {
            var bag = new GameObject(name);
            bag.transform.SetParent(parent, false);
            bag.transform.position = position;

            // Dropped in at a random yaw so a row of bags doesn't read as a shop display.
            bag.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

            // --- Physics -------------------------------------------------------
            // A box, not a sphere. A sphere collider would let bags roll down the camber
            // of the road forever, and a bag that rolls stops reading as a bag.
            var box = bag.AddComponent<BoxCollider>();
            box.size = new Vector3(0.50f, 0.56f, 0.50f);

            bag.AddComponent<Rigidbody>();

            // --- Visuals -------------------------------------------------------
            var model = new GameObject("Model");
            model.transform.SetParent(bag.transform, false);

            // The skin. Small, so a burst bag reads as deflated once the bulge is hidden.
            MakePart(model.transform, "Body", PrimitiveType.Sphere,
                     new Vector3(0f, -0.08f, 0f), new Vector3(0.42f, 0.34f, 0.42f), bagMat);

            // The knot at the neck. Also where the grip sits, which is why it's modelled
            // at all - you want to see what you're holding it by.
            MakePart(model.transform, "Knot", PrimitiveType.Cylinder,
                     new Vector3(0f, 0.24f, 0f), new Vector3(0.11f, 0.08f, 0.11f), bagMat);

            // --- Contents (hidden once burst or collected) ----------------------
            var contents = new GameObject("FullVisual");
            contents.transform.SetParent(bag.transform, false);

            MakePart(contents.transform, "Bulge", PrimitiveType.Sphere,
                     new Vector3(0f, 0f, 0f), new Vector3(0.52f, 0.58f, 0.52f), bulgeMat);

            // --- Rubbish inside --------------------------------------------------
            var holder = new GameObject("RubbishSpawner");
            holder.transform.SetParent(bag.transform, false);
            holder.transform.localPosition = new Vector3(0f, 0.02f, 0f);

            var binContents = holder.AddComponent<RubbishSpawner>();

            // --- Grip ------------------------------------------------------------
            var grip = new GameObject("GripPoint");
            grip.transform.SetParent(bag.transform, false);
            grip.transform.localPosition = new Vector3(0f, 0.24f, 0f);

            // --- Components --------------------------------------------------------
            var bagComponent = bag.AddComponent<TrashBag>();

            var bagSo = new SerializedObject(bagComponent);

            // Base-class fields. FindProperty reaches inherited serialized fields, so
            // Collectable's grip and physics settings are set from here just like a bin's.
            bagSo.FindProperty("gripPoint").objectReferenceValue = grip.transform;

            // Low, so a bag flops and settles rather than balancing on a corner.
            bagSo.FindProperty("centreOfMass").vector3Value = new Vector3(0f, -0.14f, 0f);
            // Low on purpose. 3.5 leaves 0.6% of a throw's spin by the time the bag
            // lands, which is why bags used to fly flat however hard they were spun.
            bagSo.FindProperty("angularDamping").floatValue = 0.4f;

            // A bag is light and floppy, so it whirls. A bin is set lower elsewhere.
            bagSo.FindProperty("tumbleSpin").floatValue = 8f;
            bagSo.FindProperty("grabPrompt").stringValue = "Grab Bag";

            // TrashBag's own. Pushed explicitly rather than left to the C# defaults,
            // because a component already in a scene keeps whatever was serialised when
            // the field first existed - changing a default would never reach these.
            bagSo.FindProperty("fullVisual").objectReferenceValue = contents.transform;
            bagSo.FindProperty("mass").floatValue = 6f;
            bagSo.FindProperty("canBurst").boolValue = true;
            bagSo.FindProperty("burstSpeed").floatValue = 8f;
            bagSo.FindProperty("deliverPrompt").stringValue = "Throw In Bag";

            bagSo.ApplyModifiedPropertiesWithoutUndo();

            var contentsSo = new SerializedObject(binContents);
            contentsSo.FindProperty("bin").objectReferenceValue = bagComponent;
            contentsSo.FindProperty("spawnRoot").objectReferenceValue = holder.transform;
            contentsSo.FindProperty("pieceMaterial").objectReferenceValue = trashMat;

            // Fewer than a bin's 12 - a bag is a fraction of the volume, and a sack that
            // disgorges a bin's worth of rubbish looks like a magic trick.
            contentsSo.FindProperty("pieceCount").intValue = 6;
            contentsSo.FindProperty("minPieceSize").floatValue = 0.07f;
            contentsSo.FindProperty("maxPieceSize").floatValue = 0.13f;

            // Spill on burst, not on collection. A collected bag goes into the truck
            // whole, so there's nothing to see tumbling out.
            contentsSo.FindProperty("spillOnKnockOver").boolValue = true;
            contentsSo.FindProperty("spillOnEmptied").boolValue = false;

            contentsSo.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// The HUD label still says "Bins Collected", which stops being true the moment
        /// bags count toward the same total.
        ///
        /// Pushed through SerializedObject rather than by changing the C# default,
        /// because the HUD already exists in the scene with the old string baked in.
        /// </summary>
        private static void RelabelRouteHud()
        {
            RouteHUD[] huds = Object.FindObjectsByType<RouteHUD>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            foreach (RouteHUD hud in huds)
            {
                var so = new SerializedObject(hud);
                SerializedProperty label = so.FindProperty("progressLabel");

                if (label != null && label.stringValue == "Bins Collected: ")
                {
                    label.stringValue = "Collected: ";
                    so.ApplyModifiedPropertiesWithoutUndo();
                    Debug.Log("[Garbage Day] Route HUD relabelled to 'Collected:' - bags " +
                              "count toward the same total as bins.", hud);
                }
            }
        }

        private static void MakePart(Transform parent, string name, PrimitiveType type,
                                     Vector3 localPosition, Vector3 localScale, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;

            // The bag's own BoxCollider does the work. Primitive colliders left on the
            // visuals would fight it and make the bag jitter on the pavement.
            Object.DestroyImmediate(part.GetComponent<Collider>());

            var renderer = part.GetComponent<Renderer>();
            if (renderer != null && material != null) renderer.sharedMaterial = material;
        }

        private static Material GetOrCreateMaterial(string name, Color color)
        {
            const string folder = "Assets/Materials/Prototype";
            string path = $"{folder}/{name}.mat";

            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) return null;

            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                AssetDatabase.CreateFolder("Assets", "Materials");
            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder("Assets/Materials", "Prototype");

            var material = new Material(shader) { color = color };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
