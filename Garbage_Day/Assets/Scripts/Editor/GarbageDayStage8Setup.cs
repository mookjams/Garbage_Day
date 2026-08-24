using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using GarbageDay.Route;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only scaffolding for Stage 8: creates the RouteManager and adds the
    /// progress counter and ROUTE COMPLETE banner to the existing UI canvas.
    /// </summary>
    public static class GarbageDayStage8Setup
    {
        [MenuItem("Garbage Day/Setup/12. Create Route Manager + HUD", false, 12)]
        public static void SetupRoute()
        {
            GameObject canvas = GameObject.Find("UI_Canvas");
            if (canvas == null)
            {
                Debug.LogError("[Garbage Day] No 'UI_Canvas' in this scene. Run step 4 first.");
                return;
            }

            // --- Route manager ---------------------------------------------------
            var manager = Object.FindFirstObjectByType<RouteManager>();
            if (manager == null)
            {
                var managerGo = new GameObject("RouteManager");
                Undo.RegisterCreatedObjectUndo(managerGo, "Create Route Manager");
                manager = managerGo.AddComponent<RouteManager>();
                Debug.Log("[Garbage Day] Created RouteManager.");
            }

            // --- HUD ---------------------------------------------------------------
            // Upgrades in place rather than bailing if any part already exists. Bailing
            // early meant a HUD built before the awaiting-return line was added silently
            // never gained it, and the only fix was deleting objects by hand.
            Font font = GetBuiltinFont();

            // Progress counter, top centre. Away from the crosshair and the interaction
            // prompt, which both live in the middle of the screen.
            GameObject progress = GetOrMakeLabel(canvas.transform, "RouteProgress", font,
                anchor: new Vector2(0.5f, 1f),
                anchoredPosition: new Vector2(0f, -46f),
                size: new Vector2(640f, 56f),
                fontSize: 30,
                text: "Bins Collected: 0 / 8");

            // Reminder line, directly under the counter. Hidden unless bins are waiting.
            GameObject awaiting = GetOrMakeLabel(canvas.transform, "RouteAwaitingReturn", font,
                anchor: new Vector2(0.5f, 1f),
                anchoredPosition: new Vector2(0f, -84f),
                size: new Vector2(640f, 40f),
                fontSize: 21,
                text: "1 bin still to put back");

            awaiting.GetComponent<Text>().color = new Color(1f, 0.72f, 0.28f);
            awaiting.SetActive(false);

            // ROUTE COMPLETE banner, centre screen, hidden until it fires.
            GameObject complete = GetOrMakeLabel(canvas.transform, "RouteComplete", font,
                anchor: new Vector2(0.5f, 0.5f),
                anchoredPosition: new Vector2(0f, 90f),
                size: new Vector2(900f, 110f),
                fontSize: 64,
                text: "ROUTE COMPLETE");

            complete.GetComponent<Text>().color = new Color(0.35f, 1f, 0.5f);
            complete.SetActive(false);

            var hud = canvas.GetComponent<RouteHUD>();
            if (hud == null) hud = canvas.AddComponent<RouteHUD>();
            var so = new SerializedObject(hud);
            so.FindProperty("routeManager").objectReferenceValue = manager;
            so.FindProperty("progressText").objectReferenceValue = progress.GetComponent<Text>();
            so.FindProperty("awaitingText").objectReferenceValue = awaiting.GetComponent<Text>();
            so.FindProperty("completeRoot").objectReferenceValue = complete;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(canvas.scene);
            Debug.Log("[Garbage Day] Route HUD built. Save the scene and empty every bin " +
                      "on the street.");
        }

        /// <summary>
        /// Returns the existing label if it's already there, otherwise builds it.
        /// Lets the menu be re-run to pick up HUD elements added after the first run,
        /// without wiping labels the user may have repositioned.
        /// </summary>
        private static GameObject GetOrMakeLabel(Transform parent, string name, Font font,
                                                 Vector2 anchor, Vector2 anchoredPosition,
                                                 Vector2 size, int fontSize, string text)
        {
            Transform existing = parent.Find(name);
            if (existing != null) return existing.gameObject;

            return MakeLabel(parent, name, font, anchor, anchoredPosition, size, fontSize, text);
        }

        private static GameObject MakeLabel(Transform parent, string name, Font font,
                                            Vector2 anchor, Vector2 anchoredPosition,
                                            Vector2 size, int fontSize, string text)
        {
            var go = new GameObject(name, typeof(Text), typeof(Outline));
            go.transform.SetParent(parent, false);

            var label = go.GetComponent<Text>();
            label.font = font;
            label.fontSize = fontSize;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.text = text;

            // Outline keeps it readable against both the road and the sky.
            var outline = go.GetComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(1.8f, -1.8f);

            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = anchor;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;

            return go;
        }

        /// <summary>
        /// Unity renamed the built-in font from Arial.ttf to LegacyRuntime.ttf in 2022.2.
        /// </summary>
        private static Font GetBuiltinFont()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            if (font == null) Debug.LogWarning("[Garbage Day] No built-in font found.");
            return font;
        }
    }
}
