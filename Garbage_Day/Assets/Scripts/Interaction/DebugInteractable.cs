using UnityEngine;

namespace GarbageDay.Interaction
{
    /// <summary>
    /// Stage 2 test object. Logs to the Console and toggles colour so you can see, without
    /// reading the log, that the interaction actually fired.
    ///
    /// This is the reference implementation of IInteractable - GarbageBin in Stage 3 will
    /// look much like it. Delete once real interactables exist.
    /// </summary>
    public class DebugInteractable : MonoBehaviour, IInteractable
    {
        [Header("Prompt")]
        [Tooltip("Verb shown in the prompt. The UI adds the key, so 'Interact' renders " +
                 "as 'E - Interact'.\n\n" +
                 "Per-object, which is why the driver seat will be able to say 'Drive' " +
                 "when empty and 'Exit' when occupied.")]
        [SerializeField] private string prompt = "Interact";

        [Tooltip("Whether this can be interacted with. Default ON.\n\n" +
                 "Uncheck to verify that CanInteract = false hides the prompt ENTIRELY " +
                 "rather than showing a dead one. That's how 'already emptied' and " +
                 "'someone else is driving' will read later.")]
        [SerializeField] private bool available = true;

        [Header("Feedback")]
        [Tooltip("Logs each interaction with a running count. Default ON.\n\n" +
                 "The count is what tells you a single press registered once rather than " +
                 "firing on every frame the key is held.")]
        [SerializeField] private bool logToConsole = true;

        [Tooltip("Colour the cube toggles to when interacted with.\n\n" +
                 "Visual confirmation so you don't have to watch the Console. Applied via " +
                 "a MaterialPropertyBlock, so it doesn't clone the shared material.")]
        [SerializeField] private Color activeColor = new Color(0.3f, 0.9f, 0.4f);

        private Renderer _renderer;
        private MaterialPropertyBlock _block;
        private Color _originalColor = Color.white;
        private bool _toggled;
        private int _interactionCount;

        public string InteractionPrompt => prompt;

        public bool CanInteract(PlayerInteractor interactor) => available;

        public void Interact(PlayerInteractor interactor)
        {
            _interactionCount++;

            if (logToConsole)
            {
                Debug.Log($"[Interaction] '{name}' interacted with by '{interactor.name}' " +
                          $"(count: {_interactionCount})", this);
            }

            _toggled = !_toggled;
            ApplyColour(_toggled ? activeColor : _originalColor);
        }

        private void Awake()
        {
            _renderer = GetComponentInChildren<Renderer>();
            _block = new MaterialPropertyBlock();

            if (_renderer != null && _renderer.sharedMaterial != null)
                _originalColor = _renderer.sharedMaterial.color;
        }

        /// <summary>
        /// MaterialPropertyBlock rather than renderer.material - touching .material clones
        /// the material at runtime, which would leak an instance per cube and detach them
        /// from the shared prototype material.
        /// </summary>
        private void ApplyColour(Color colour)
        {
            if (_renderer == null) return;

            _renderer.GetPropertyBlock(_block);
            _block.SetColor("_BaseColor", colour); // URP Lit
            _block.SetColor("_Color", colour);     // built-in fallback
            _renderer.SetPropertyBlock(_block);
        }
    }
}
