using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using GarbageDay.Interaction;
using GarbageDay.Route;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only scaffolding: builds the throw charge meter on the existing UI canvas.
    /// </summary>
    public static class GarbageDayThrowSetup
    {
        [MenuItem("Garbage Day/Setup/14. Create Throw Charge Meter", false, 14)]
        public static void CreateChargeMeter()
        {
            GameObject canvas = GameObject.Find("UI_Canvas");
            if (canvas == null)
            {
                Debug.LogError("[Garbage Day] No 'UI_Canvas' in this scene. Run step 4 first.");
                return;
            }

            var carry = Object.FindFirstObjectByType<PlayerCarry>();
            if (carry == null)
                Debug.LogWarning("[Garbage Day] No PlayerCarry found - the meter will look " +
                                 "for one at runtime instead.");

            Transform existing = canvas.transform.Find("ThrowCharge");
            GameObject root = existing != null ? existing.gameObject : null;
            Image fill = null;

            if (root == null)
            {
                // Container sits just below the crosshair, above the interaction prompt.
                root = new GameObject("ThrowCharge", typeof(RectTransform));
                root.transform.SetParent(canvas.transform, false);

                var rootRect = root.GetComponent<RectTransform>();
                rootRect.anchorMin = rootRect.anchorMax = new Vector2(0.5f, 0.5f);
                rootRect.anchoredPosition = new Vector2(0f, -120f);
                rootRect.sizeDelta = new Vector2(220f, 16f);

                // Dark backing so the bar reads against sky, road and grass alike.
                var background = new GameObject("Background", typeof(Image));
                background.transform.SetParent(root.transform, false);
                var bgImage = background.GetComponent<Image>();
                bgImage.color = new Color(0f, 0f, 0f, 0.55f);
                bgImage.raycastTarget = false;
                StretchToParent(background.GetComponent<RectTransform>());

                var fillGo = new GameObject("Fill", typeof(Image));
                fillGo.transform.SetParent(root.transform, false);
                fill = fillGo.GetComponent<Image>();
                fill.color = new Color(1f, 0.78f, 0.35f);
                fill.raycastTarget = false;

                // Filled/Horizontal from the left is what makes fillAmount behave as a
                // power bar rather than just tinting a rectangle.
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Horizontal;
                fill.fillOrigin = (int)Image.OriginHorizontal.Left;
                fill.fillAmount = 0f;

                RectTransform fillRect = fillGo.GetComponent<RectTransform>();
                StretchToParent(fillRect);
                fillRect.offsetMin = new Vector2(2f, 2f);
                fillRect.offsetMax = new Vector2(-2f, -2f);

                root.SetActive(false);
                Debug.Log("[Garbage Day] Built throw charge meter.");
            }
            else
            {
                Transform fillTransform = root.transform.Find("Fill");
                if (fillTransform != null) fill = fillTransform.GetComponent<Image>();
                Debug.Log("[Garbage Day] Throw charge meter already exists - rewiring it.");
            }

            var ui = canvas.GetComponent<ThrowChargeUI>();
            if (ui == null) ui = canvas.AddComponent<ThrowChargeUI>();

            var so = new SerializedObject(ui);
            so.FindProperty("carry").objectReferenceValue = carry;
            so.FindProperty("meterRoot").objectReferenceValue = root;
            so.FindProperty("fillImage").objectReferenceValue = fill;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(canvas.scene);
            Debug.Log("[Garbage Day] Save the scene, then hold left mouse while carrying a " +
                      "bin to charge a throw.");
        }

        private static void StretchToParent(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
