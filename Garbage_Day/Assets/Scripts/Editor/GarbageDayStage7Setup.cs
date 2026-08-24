using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using GarbageDay.Bins;
using GarbageDay.Vehicle;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only scaffolding for Stage 7: makes the truck's rear hopper an interactable
    /// collection point, and retires the Stage 4 test zone it replaces.
    /// </summary>
    public static class GarbageDayStage7Setup
    {
        private const string MaterialFolder = "Assets/Materials/Prototype";

        [MenuItem("Garbage Day/Setup/11. Make Rear Hopper Collect Bins", false, 11)]
        public static void SetupCollectionPoint()
        {
            GameObject truckGo = GameObject.Find("GarbageTruck");
            if (truckGo == null)
            {
                Debug.LogError("[Garbage Day] No 'GarbageTruck' in this scene. Run step 9 first.");
                return;
            }

            Transform point = truckGo.transform.Find("RearCollectionPoint");
            if (point == null)
            {
                Debug.LogError("[Garbage Day] Truck has no RearCollectionPoint. Delete " +
                               "GarbageTruck and re-run step 9.");
                return;
            }

            // --- Targetable collider -------------------------------------------
            // Trigger, so the interaction cast finds it (it uses
            // QueryTriggerInteraction.Collide) without physically blocking bins or
            // players from getting close to the hopper.
            var box = point.GetComponent<BoxCollider>();
            if (box == null) box = Undo.AddComponent<BoxCollider>(point.gameObject);
            box.isTrigger = true;
            box.size = new Vector3(2.2f, 1.6f, 1.2f);
            box.center = Vector3.zero;

            var collection = point.GetComponent<RearCollectionPoint>();
            if (collection == null) collection = Undo.AddComponent<RearCollectionPoint>(point.gameObject);

            // --- Visible hopper marker -------------------------------------------
            if (point.Find("Visual") == null)
                BuildHopperMarker(point);

            // --- Retire the Stage 4 test zone -------------------------------------
            GameObject debugZone = GameObject.Find("DebugEmptyZone");
            if (debugZone != null && debugZone.activeSelf)
            {
                Undo.RecordObject(debugZone, "Disable Debug Empty Zone");
                debugZone.SetActive(false);
                Debug.Log("[Garbage Day] Disabled DebugEmptyZone - the truck replaces it. " +
                          "Deactivated rather than deleted, so you can switch it back on " +
                          "if you want to test bin state without driving.");
            }

            EditorSceneManager.MarkSceneDirty(truckGo.scene);
            Debug.Log("[Garbage Day] Rear hopper collects bins. Save the scene, then carry " +
                      "a full bin to the back of the truck and press E.");
        }

        /// <summary>
        /// A lit frame around the hopper mouth. Real geometry, not Gizmos - the player
        /// has to find the back of the truck while carrying a bin that partly blocks
        /// their view.
        /// </summary>
        private static void BuildHopperMarker(Transform point)
        {
            Material mat = GetOrCreateEmissiveMaterial("Proto_HopperMouth", new Color(0.85f, 0.55f, 0.15f));

            var visual = new GameObject("Visual");
            visual.transform.SetParent(point, false);

            const float width = 2.1f;
            const float height = 1.3f;
            const float bar = 0.09f;

            float halfW = width * 0.5f;
            float halfH = height * 0.5f;

            MakeBar(visual.transform, "Frame_Top", new Vector3(0f, halfH, 0f),
                    new Vector3(width, bar, bar), mat);
            MakeBar(visual.transform, "Frame_Bottom", new Vector3(0f, -halfH, 0f),
                    new Vector3(width, bar, bar), mat);
            MakeBar(visual.transform, "Frame_Left", new Vector3(-halfW, 0f, 0f),
                    new Vector3(bar, height, bar), mat);
            MakeBar(visual.transform, "Frame_Right", new Vector3(halfW, 0f, 0f),
                    new Vector3(bar, height, bar), mat);
        }

        private static void MakeBar(Transform parent, string name, Vector3 localPosition,
                                    Vector3 localScale, Material material)
        {
            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = name;
            bar.transform.SetParent(parent, false);
            bar.transform.localPosition = localPosition;
            bar.transform.localScale = localScale;

            // Visual only. A solid collider on the hopper mouth would knock bins away
            // as you tried to bring them in.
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
            if (shader == null) return null;

            var material = new Material(shader);
            material.SetColor("_BaseColor", color);
            material.color = color;

            // Without the keyword, _EmissionColor is ignored however bright it's set -
            // and the marker drives emission at runtime to flash.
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
