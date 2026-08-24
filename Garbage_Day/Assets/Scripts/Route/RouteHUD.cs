using UnityEngine;
using UnityEngine.UI;

namespace GarbageDay.Route
{
    /// <summary>
    /// Shows "Bins Collected: X / Y", a reminder line for bins still to be put back, and
    /// the ROUTE COMPLETE banner.
    ///
    /// Display only - it holds no route state. RouteManager owns the numbers and raises
    /// events; this reacts. Keeping them apart means the count stays correct with the HUD
    /// switched off, which matters at Stage 13 when the server owns the count and each
    /// client only renders it.
    ///
    /// The awaiting-return line exists because a bin counts only after it's emptied AND
    /// returned. Without it, emptying a bin and seeing no change reads as a bug.
    /// </summary>
    public class RouteHUD : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Leave EMPTY to find the RouteManager in the scene automatically.")]
        [SerializeField] private RouteManager routeManager;

        [Tooltip("Text showing the running count. Auto-assigned.")]
        [SerializeField] private Text progressText;

        [Tooltip("Text reminding you to put emptied bins back. Auto-assigned.\n\n" +
                 "Shown only while at least one bin is emptied but not yet returned, so " +
                 "it isn't clutter for most of the route.")]
        [SerializeField] private Text awaitingText;

        [Tooltip("Object shown only when the route finishes. Auto-assigned.\n\n" +
                 "Hidden at startup rather than left visible, or it flashes on the first " +
                 "frame before the route reports in.")]
        [SerializeField] private GameObject completeRoot;

        [Header("Format")]
        [Tooltip("Label before the numbers. Renders as 'Bins Collected: 3 / 8'.")]
        [SerializeField] private string progressLabel = "Bins Collected: ";

        [Tooltip("Separator between collected and required. Default ' / '.")]
        [SerializeField] private string separator = " / ";

        [Tooltip("Reminder shown when exactly one bin is waiting. {0} is the count.")]
        [SerializeField] private string awaitingSingular = "{0} bin still to put back";

        [Tooltip("Reminder shown when more than one bin is waiting. {0} is the count.")]
        [SerializeField] private string awaitingPlural = "{0} bins still to put back";

        private void Awake()
        {
            if (completeRoot != null) completeRoot.SetActive(false);
            if (awaitingText != null) awaitingText.gameObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (routeManager == null)
                routeManager = FindFirstObjectByType<RouteManager>();

            if (routeManager == null)
            {
                Debug.LogWarning($"[{nameof(RouteHUD)}] No RouteManager in the scene - " +
                                 "the counter won't update.", this);
                return;
            }

            routeManager.ProgressChanged += HandleProgressChanged;
            routeManager.RouteCompleted += HandleRouteCompleted;

            // Draw immediately rather than waiting for the first change - RouteManager
            // may already have run its Start by now.
            HandleProgressChanged(routeManager.Collected, routeManager.Required,
                                  routeManager.AwaitingReturn);

            if (routeManager.IsComplete) HandleRouteCompleted();
        }

        private void OnDisable()
        {
            if (routeManager == null) return;

            routeManager.ProgressChanged -= HandleProgressChanged;
            routeManager.RouteCompleted -= HandleRouteCompleted;
        }

        private void HandleProgressChanged(int collected, int required, int awaitingReturn)
        {
            if (progressText != null)
                progressText.text = $"{progressLabel}{collected}{separator}{required}";

            if (awaitingText != null)
            {
                bool show = awaitingReturn > 0;

                if (show)
                {
                    string format = awaitingReturn == 1 ? awaitingSingular : awaitingPlural;
                    awaitingText.text = string.Format(format, awaitingReturn);
                }

                if (awaitingText.gameObject.activeSelf != show)
                    awaitingText.gameObject.SetActive(show);
            }

            // Reset hides the banner again, so the route can be replayed without a
            // scene reload.
            if (completeRoot != null && collected < required && completeRoot.activeSelf)
                completeRoot.SetActive(false);
        }

        private void HandleRouteCompleted()
        {
            if (completeRoot != null) completeRoot.SetActive(true);
        }
    }
}
