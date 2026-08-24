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
        [Tooltip("Whose aim drives this prompt. Leave EMPTY and it finds the " +
                 "PlayerInteractor in the scene automatically.\n\n" +
                 "It also re-acquires if the player spawns after the UI exists, which " +
                 "matters once networked players spawn at Stage 10.")]
        [SerializeField] private PlayerInteractor interactor;

        [Tooltip("The object switched on and off as prompts appear. Usually the prompt " +
                 "text's own GameObject.\n\n" +
                 "Point this at a parent instead if you later add a background panel or " +
                 "key icon that should hide along with the text.")]
        [SerializeField] private GameObject promptRoot;

        [Tooltip("The Text component that receives the prompt string. Auto-assigned.\n\n" +
                 "Legacy uGUI Text on purpose - it needs no font import step, so the " +
                 "prototype has zero setup. Swap for TextMeshPro when the UI stops being " +
                 "placeholder.")]
        [SerializeField] private Text promptText;

        [Header("Format")]
        [Tooltip("Key shown before the verb. Default 'E'.\n\n" +
                 "Hardcoded for now. Should become device-aware later so gamepad players " +
                 "see the right button rather than a keyboard key.")]
        [SerializeField] private string keyLabel = "E";

        [Tooltip("Text between the key and the verb. Default ' - ' (an em dash).\n\n" +
                 "Produces 'E - Grab'. Change to ': ' or ' ' to taste.")]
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
