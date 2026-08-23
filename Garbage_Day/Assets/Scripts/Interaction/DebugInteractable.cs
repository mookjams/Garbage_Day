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
        [SerializeField] private string prompt = "Interact";

        [Tooltip("Uncheck to test that CanInteract = false hides the prompt entirely.")]
        [SerializeField] private bool available = true;

        [Header("Feedback")]
        [SerializeField] private bool logToConsole = true;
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
