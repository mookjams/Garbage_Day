using UnityEngine;
using UnityEngine.UI;

namespace GarbageDay.Interaction
{
    /// <summary>
    /// Shows "E — Grab" style prompts when the player is aiming at something interactable.
    ///
    /// Polls the interactor rather than subscribing to events - one string comparison per
    /// frame is nothing, and it means no wiring to forget and no stale UI if the player
    /// object is swapped out (which multiplayer will do).
    ///
    /// Uses legacy uGUI Text deliberately: it needs no font asset import, so the prototype
    /// has zero setup steps. Swap for TextMeshPro when the UI stops being placeholder.
    /// </summary>
    public class InteractionPromptUI : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Leave empty to find the PlayerInteractor in the scene automatically.")]
        [SerializeField] private PlayerInteractor interactor;

        [Tooltip("The object to show/hide. Usually the prompt's parent.")]
        [SerializeField] private GameObject promptRoot;

        [SerializeField] private Text promptText;

        [Header("Format")]
        [Tooltip("Key shown before the verb. Becomes device-aware later.")]
        [SerializeField] private string keyLabel = "E";

        [SerializeField] private string separator = " — ";

        private string _lastPrompt;

        private void Awake()
        {
            if (interactor == null)
                interactor = FindFirstObjectByType<PlayerInteractor>();

            if (promptRoot == null && promptText != null)
                promptRoot = promptText.gameObject;

            Hide();
        }

        private void LateUpdate()
        {
            // Re-acquire if the player was spawned after this UI existed.
            if (interactor == null)
            {
                interactor = FindFirstObjectByType<PlayerInteractor>();
                if (interactor == null)
                {
                    Hide();
                    return;
                }
            }

            string prompt = interactor.CurrentPrompt;

            if (string.IsNullOrEmpty(prompt))
            {
                Hide();
                return;
            }

            if (prompt != _lastPrompt)
            {
                _lastPrompt = prompt;
                if (promptText != null)
                    promptText.text = $"{keyLabel}{separator}{prompt}";
            }

            if (promptRoot != null && !promptRoot.activeSelf)
                promptRoot.SetActive(true);
        }

        private void Hide()
        {
            _lastPrompt = null;
            if (promptRoot != null && promptRoot.activeSelf)
                promptRoot.SetActive(false);
        }
    }
}
