using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using GarbageDay.Bins;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only scaffolding: builds the throw trajectory arc under the Player.
    /// </summary>
    public static class GarbageDayThrowArcSetup
    {
        private const string MaterialFolder = "Assets/Materials/Prototype";
        private const string ArcName = "ThrowArc";

        [MenuItem("Garbage Day/Setup/15. Create Throw Arc Preview", false, 15)]
        public static void CreateThrowArc()
        {
            GameObject player = GameObject.Find("Player");
            if (player == null)
            {
                Debug.LogError("[Garbage Day] No 'Player' in this scene. Run step 2 first.");
                return;
            }

            Transform existing = player.transform.Find(ArcName);
            if (existing != null)
            {
                Debug.Log($"[Garbage Day] '{ArcName}' already exists - delete it to rebuild.");
                Selection.activeGameObject = existing.gameObject;
                return;
            }

            Material lineMat = GetOrCreateUnlitMaterial("Proto_ThrowArc", new Color(1f, 0.6f, 0.15f));
            Material markerMat = GetOrCreateUnlitMaterial("Proto_ThrowImpact", new Color(1f, 0.45f, 0.1f));

            var arc = new GameObject(ArcName);
            Undo.RegisterCreatedObjectUndo(arc, "Create Throw Arc");
            arc.transform.SetParent(player.transform, false);

            var line = arc.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 0;
            line.widthMultiplier = 0.06f;
            line.numCapVertices = 4;
            line.numCornerVertices = 4;
            line.alignment = LineAlignment.View;   // always faces the camera, never edge-on
            line.textureMode = LineTextureMode.Stretch;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sharedMaterial = lineMat;
            line.enabled = false;

            // --- Impact marker ---------------------------------------------------
            // A flattened cylinder reads as a ring painted on the ground, which is
            // clearer than a floating sphere about exactly where the bin lands.
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            marker.name = "ImpactMarker";
            marker.transform.SetParent(arc.transform, false);
            marker.transform.localScale = new Vector3(0.55f, 0.012f, 0.55f);

            Object.DestroyImmediate(marker.GetComponent<Collider>());

            var markerRenderer = marker.GetComponent<Renderer>();
            if (markerRenderer != null)
            {
                markerRenderer.sharedMaterial = markerMat;
                markerRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                markerRenderer.receiveShadows = false;
            }

            marker.SetActive(false);

            // --- Component --------------------------------------------------------
            var preview = arc.AddComponent<ThrowArcPreview>();

            // Exclude the Player layer, or the arc stops dead on your own capsule
            // whenever you aim downward.
            int playerLayer = LayerMask.NameToLayer("Player");
            int mask = playerLayer >= 0 ? ~(1 << playerLayer) : ~0;

            var so = new SerializedObject(preview);
            so.FindProperty("line").objectReferenceValue = line;
            so.FindProperty("impactMarker").objectReferenceValue = marker.transform;
            so.FindProperty("collisionLayers").intValue = mask;
            so.ApplyModifiedPropertiesWithoutUndo();

            Selection.activeGameObject = arc;
            EditorSceneManager.MarkSceneDirty(player.scene);

            Debug.Log("[Garbage Day] Throw arc built. Save the scene, pick up a bin and " +
                      "hold the throw button - the arc shows where it lands.");
        }

        /// <summary>
        /// Unlit so the arc reads the same in shadow as in sunlight. A Lit line goes dark
        /// under the truck and beside houses, exactly where you most need to see it.
        /// </summary>
        private static Material GetOrCreateUnlitMaterial(string name, Color color)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                Debug.LogWarning("[Garbage Day] No unlit shader found for the throw arc.");
                return null;
            }

            var material = new Material(shader);
            material.SetColor("_BaseColor", color);
            material.color = color;

            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                AssetDatabase.CreateFolder("Assets", "Materials");
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Materials", "Prototype");

            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
