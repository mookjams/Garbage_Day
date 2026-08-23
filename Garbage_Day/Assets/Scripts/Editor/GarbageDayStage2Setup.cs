using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using GarbageDay.Interaction;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only scaffolding for Stage 2. Adds the interactor to the Player, builds a
    /// placeholder prompt UI, and drops test cubes on the sidewalk.
    ///
    /// Throwaway. Delete once bins exist and the UI is real.
    /// </summary>
    public static class GarbageDayStage2Setup
    {
        [MenuItem("Garbage Day/Setup/4. Create Interaction UI + Test Cubes", false, 4)]
        public static void CreateInteractionSetup()
        {
            GameObject player = GameObject.Find("Player");
            if (player == null)
            {
                Debug.LogError("[Garbage Day] No 'Player' in this scene. Run setup steps 1-3 first.");
                return;
            }

            int playerLayer = LayerMask.NameToLayer("Player");

            // --- Interactor on the player ------------------------------------
            var interactor = player.GetComponent<PlayerInteractor>();
            if (interactor == null)
            {
                interactor = Undo.AddComponent<PlayerInteractor>(player);
                Debug.Log("[Garbage Day] Added PlayerInteractor to Player.");
            }

            if (playerLayer >= 0)
            {
                var so = new SerializedObject(interactor);
                so.FindProperty("interactableLayers").intValue = ~(1 << playerLayer);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // --- Prompt UI -----------------------------------------------------
            BuildPromptUI(interactor);

            // --- Test cubes ----------------------------------------------------
            BuildTestCubes();

            EditorSceneManager.MarkSceneDirty(player.scene);
            Debug.Log("[Garbage Day] Stage 2 setup complete. Save the scene and press Play. " +
                      "Walk up to a cube and press E.");
        }

        private static void BuildPromptUI(PlayerInteractor interactor)
        {
            if (GameObject.Find("UI_Canvas") != null)
            {
                Debug.Log("[Garbage Day] UI_Canvas already exists - leaving it alone.");
                return;
            }

            var canvasGo = new GameObject("UI_Canvas",
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Undo.RegisterCreatedObjectUndo(canvasGo, "Create Interaction UI");

            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // No EventSystem is created on purpose. Nothing here is clickable, and an
            // EventSystem with the wrong input module is a classic source of confusing
            // "UI doesn't respond" problems later.

            // Crosshair - a small dot so you can see where the interaction ray points.
            var crosshair = new GameObject("Crosshair", typeof(Image));
            crosshair.transform.SetParent(canvasGo.transform, false);
            var crosshairImage = crosshair.GetComponent<Image>();
            crosshairImage.color = new Color(1f, 1f, 1f, 0.55f);
            crosshairImage.raycastTarget = false;
            var crosshairRect = crosshair.GetComponent<RectTransform>();
            crosshairRect.anchorMin = crosshairRect.anchorMax = new Vector2(0.5f, 0.5f);
            crosshairRect.anchoredPosition = Vector2.zero;
            crosshairRect.sizeDelta = new Vector2(7f, 7f);

            // Prompt text, sat just below the crosshair.
            var promptGo = new GameObject("InteractionPrompt", typeof(Text), typeof(Outline));
            promptGo.transform.SetParent(canvasGo.transform, false);

            var text = promptGo.GetComponent<Text>();
            text.font = GetBuiltinFont();
            text.fontSize = 30;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = Color.white;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.text = "E — Interact";

            // Outline keeps it readable against both the road and the sky.
            var outline = promptGo.GetComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(1.6f, -1.6f);

            var promptRect = promptGo.GetComponent<RectTransform>();
            promptRect.anchorMin = promptRect.anchorMax = new Vector2(0.5f, 0.5f);
            promptRect.anchoredPosition = new Vector2(0f, -70f);
            promptRect.sizeDelta = new Vector2(600f, 50f);

            var promptUI = canvasGo.AddComponent<InteractionPromptUI>();
            var so = new SerializedObject(promptUI);
            so.FindProperty("interactor").objectReferenceValue = interactor;
            so.FindProperty("promptRoot").objectReferenceValue = promptGo;
            so.FindProperty("promptText").objectReferenceValue = text;
            so.ApplyModifiedPropertiesWithoutUndo();

            Debug.Log("[Garbage Day] Built prompt UI.");
        }

        private static void BuildTestCubes()
        {
            if (GameObject.Find("InteractionTestCubes") != null)
            {
                Debug.Log("[Garbage Day] Test cubes already exist - leaving them alone.");
                return;
            }

            var root = new GameObject("InteractionTestCubes");
            Undo.RegisterCreatedObjectUndo(root, "Create Test Cubes");

            // Near PlayerSpawn (-32, ~1.2, 0) so they're reachable the moment you press Play.
            MakeCube(root.transform, "TestCube_Interact", new Vector3(-28f, 0.6f, 4f), "Interact", true);
            MakeCube(root.transform, "TestCube_Grab", new Vector3(-25f, 0.6f, 4f), "Grab", true);

            // Deliberately unavailable, to prove CanInteract = false hides the prompt.
            MakeCube(root.transform, "TestCube_Unavailable", new Vector3(-22f, 0.6f, 4f), "Should Not Appear", false);

            Debug.Log("[Garbage Day] Built 3 test cubes (one deliberately unavailable).");
        }

        private static void MakeCube(Transform parent, string name, Vector3 position, string prompt, bool available)
        {
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = name;
            cube.transform.SetParent(parent, false);
            cube.transform.position = position;
            cube.transform.localScale = Vector3.one * 1.1f;

            var interactable = cube.AddComponent<DebugInteractable>();
            var so = new SerializedObject(interactable);
            so.FindProperty("prompt").stringValue = prompt;
            so.FindProperty("available").boolValue = available;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Unity renamed the built-in font resource from Arial.ttf to LegacyRuntime.ttf
        /// in 2022.2. Try the modern name first, fall back for safety.
        /// </summary>
        private static Font GetBuiltinFont()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            if (font == null) Debug.LogWarning("[Garbage Day] No built-in font found; assign one on the Text component.");
            return font;
        }
    }
}
