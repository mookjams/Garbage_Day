using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using GarbageDay.Bins;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Builds a kerbside home marker under each bin's current position.
    ///
    /// Run this with the bins sitting where they belong - it snapshots their positions,
    /// so wherever a bin is when you run it becomes that bin's home.
    /// </summary>
    public static class GarbageDayBinHomeSetup
    {
        private const string MaterialFolder = "Assets/Materials/Prototype";
        private const string RootName = "BinHomes";

        // Bin footprint is 0.58 x 0.68; the slot is drawn a little larger so a bin
        // sitting in place doesn't hide its own marker.
        private const float SlotWidth = 0.78f;
        private const float SlotDepth = 0.88f;
        private const float BarThickness = 0.06f;

        [MenuItem("Garbage Day/Setup/8. Create Bin Home Markers", false, 8)]
        public static void CreateHomeMarkers()
        {
            GarbageBin[] bins = Object.FindObjectsByType<GarbageBin>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            if (bins.Length == 0)
            {
                Debug.LogError("[Garbage Day] No bins in this scene. Run step 6 first.");
                return;
            }

            if (GameObject.Find(RootName) != null)
            {
                Debug.Log($"[Garbage Day] '{RootName}' already exists - delete it first if " +
                          "you want markers re-snapshotted at the bins' current positions.");
                return;
            }

            Material slotMat = GetOrCreateEmissiveMaterial("Proto_BinSlot", new Color(1f, 0.55f, 0.12f));

            var root = new GameObject(RootName);
            Undo.RegisterCreatedObjectUndo(root, "Create Bin Home Markers");

            // Sort by name so Bin_01's marker is Home_01 - makes the hierarchy readable
            // and keeps the pairing obvious when debugging.
            System.Array.Sort(bins, (a, b) => string.CompareOrdinal(a.name, b.name));

            foreach (GarbageBin bin in bins)
            {
                BuildMarker(root.transform, bin, slotMat);
            }

            Selection.activeGameObject = root;
            EditorSceneManager.MarkSceneDirty(root.scene);
            Debug.Log($"[Garbage Day] Built {bins.Length} bin home markers. " +
                      "Save the scene - markers glow amber while their bin is away, green once returned.");
        }

        private static void BuildMarker(Transform parent, GarbageBin bin, Material material)
        {
            var marker = new GameObject($"Home_{bin.name.Replace("Bin_", string.Empty)}");
            marker.transform.SetParent(parent, false);

            // Snapshot the bin's position, dropped to the pavement surface. Sidewalk top
            // is 0.15; 0.02 above that avoids z-fighting with it.
            Vector3 position = bin.transform.position;
            position.y = 0.17f;
            marker.transform.position = position;
            marker.transform.rotation = Quaternion.Euler(0f, bin.transform.eulerAngles.y, 0f);

            var visual = new GameObject("Visual");
            visual.transform.SetParent(marker.transform, false);

            // An open outline rather than a solid pad: a filled rectangle would be
            // completely hidden the moment the bin is standing on it, which is exactly
            // when you want to see that the slot is occupied.
            float halfW = SlotWidth * 0.5f;
            float halfD = SlotDepth * 0.5f;

            MakeBar(visual.transform, "Edge_N", new Vector3(0f, 0f, halfD),
                    new Vector3(SlotWidth, 0.03f, BarThickness), material);
            MakeBar(visual.transform, "Edge_S", new Vector3(0f, 0f, -halfD),
                    new Vector3(SlotWidth, 0.03f, BarThickness), material);
            MakeBar(visual.transform, "Edge_E", new Vector3(halfW, 0f, 0f),
                    new Vector3(BarThickness, 0.03f, SlotDepth), material);
            MakeBar(visual.transform, "Edge_W", new Vector3(-halfW, 0f, 0f),
                    new Vector3(BarThickness, 0.03f, SlotDepth), material);

            // A short post so the slot is findable from down the street. Flat ground
            // markings vanish at a distance and at first-person eye height.
            MakeBar(visual.transform, "Post", new Vector3(-halfW, 0.3f, -halfD),
                    new Vector3(0.05f, 0.6f, 0.05f), material);

            var component = marker.AddComponent<BinHomeMarker>();
            var so = new SerializedObject(component);
            so.FindProperty("bin").objectReferenceValue = bin;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void MakeBar(Transform parent, string name, Vector3 localPosition,
                                    Vector3 localScale, Material material)
        {
            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = name;
            bar.transform.SetParent(parent, false);
            bar.transform.localPosition = localPosition;
            bar.transform.localScale = localScale;

            // Visual only - a collider here would trip players and shove bins off their
            // own slot as they're set down.
            Object.DestroyImmediate(bar.GetComponent<Collider>());

            var renderer = bar.GetComponent<Renderer>();
            if (renderer != null && material != null) renderer.sharedMaterial = material;
        }

        private static Material GetOrCreateEmissiveMaterial(string name, Color color)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null)
            {
                Debug.LogWarning("[Garbage Day] No usable shader for bin home markers.");
                return null;
            }

            var material = new Material(shader);
            material.SetColor("_BaseColor", color);
            material.color = color;

            // Without the keyword, _EmissionColor is ignored however bright it's set -
            // and the marker drives emission at runtime to show its state.
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            material.SetColor("_EmissionColor", color * 2.2f);

            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                AssetDatabase.CreateFolder("Assets", "Materials");
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Materials", "Prototype");

            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
