using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace GarbageDay.Player
{
    /// <summary>
    /// Reads the Player action map and exposes it as plain properties and events.
    /// Nothing else in the game should talk to the Input System directly.
    ///
    /// Note: this deliberately does NOT touch the "Look" action. The camera is
    /// driven by Cinemachine's own Input Axis Controller, which reads Look
    /// straight from the same asset. Enabling/disabling only the actions we
    /// actually use means disabling the player (Stage 6, entering the truck)
    /// will never accidentally kill camera look.
    /// </summary>
    public class PlayerInputHandler : MonoBehaviour
    {
        [Header("Input")]
        [Tooltip("Assign Assets/InputSystem_Actions.inputactions")]
        [SerializeField] private InputActionAsset inputActions;
        [SerializeField] private string actionMapName = "Player";

        /// <summary>Raw stick/WASD vector. x = strafe, y = forward. Magnitude 0..1.</summary>
        public Vector2 Move { get; private set; }

        /// <summary>True while the sprint control is held.</summary>
        public bool SprintHeld { get; private set; }

        /// <summary>
        /// Time.time of the most recent jump press, or NegativeInfinity if it has
        /// already been consumed. Stored as a timestamp rather than a bool so the
        /// motor can implement a jump buffer without dropping presses between
        /// Update and FixedUpdate.
        /// </summary>
        public float LastJumpPressTime { get; private set; } = float.NegativeInfinity;

        /// <summary>
        /// Fires once per Interact press.
        ///
        /// An event rather than a polled bool: interaction is a discrete, one-shot
        /// action, and polling a flag set during the input callback is a classic way
        /// to silently drop presses depending on script execution order.
        /// </summary>
        public event Action InteractPerformed;

        /// <summary>
        /// Fires when the player asks to swap camera perspective (V by default).
        /// Prototype-only: this whole toggle goes away once we settle on a perspective.
        /// </summary>
        public event Action ToggleCameraPerformed;

        private InputAction _moveAction;
        private InputAction _sprintAction;
        private InputAction _jumpAction;
        private InputAction _interactAction;
        private InputAction _toggleCameraAction;
        private bool _resolved;

        private void Awake()
        {
            if (inputActions == null)
            {
                Debug.LogError($"[{nameof(PlayerInputHandler)}] No InputActionAsset assigned on '{name}'. " +
                               "Drag Assets/InputSystem_Actions.inputactions into the Input Actions field.", this);
                enabled = false;
                return;
            }

            // throwIfNotFound: true - fail loudly at Awake rather than silently doing nothing at runtime.
            InputActionMap map = inputActions.FindActionMap(actionMapName, true);
            _moveAction = map.FindAction("Move", true);
            _sprintAction = map.FindAction("Sprint", true);
            _jumpAction = map.FindAction("Jump", true);
            _interactAction = map.FindAction("Interact", true);

            // throwIfNotFound: false - this one is prototype scaffolding, so a project
            // without the action should still run rather than hard-failing at Awake.
            _toggleCameraAction = map.FindAction("ToggleCamera", false);

            _resolved = true;
        }

        private void OnEnable()
        {
            if (!_resolved) return;

            _moveAction.Enable();
            _sprintAction.Enable();
            _jumpAction.Enable();
            _interactAction.Enable();

            _jumpAction.performed += HandleJumpPerformed;
            _interactAction.performed += HandleInteractPerformed;

            if (_toggleCameraAction != null)
            {
                _toggleCameraAction.Enable();
                _toggleCameraAction.performed += HandleToggleCameraPerformed;
            }
        }

        private void OnDisable()
        {
            if (!_resolved) return;

            _jumpAction.performed -= HandleJumpPerformed;
            _interactAction.performed -= HandleInteractPerformed;

            if (_toggleCameraAction != null)
            {
                _toggleCameraAction.performed -= HandleToggleCameraPerformed;
                _toggleCameraAction.Disable();
            }

            _moveAction.Disable();
            _sprintAction.Disable();
            _jumpAction.Disable();
            _interactAction.Disable();

            // Clear state so a disabled player never keeps "moving".
            Move = Vector2.zero;
            SprintHeld = false;
            LastJumpPressTime = float.NegativeInfinity;
        }

        private void Update()
        {
            if (!_resolved) return;

            Move = _moveAction.ReadValue<Vector2>();
            SprintHeld = _sprintAction.IsPressed();
        }

        private void HandleJumpPerformed(InputAction.CallbackContext _)
        {
            LastJumpPressTime = Time.time;
        }

        private void HandleInteractPerformed(InputAction.CallbackContext _)
        {
            InteractPerformed?.Invoke();
        }

        private void HandleToggleCameraPerformed(InputAction.CallbackContext _)
        {
            ToggleCameraPerformed?.Invoke();
        }

        /// <summary>Called by the motor once a buffered jump has actually been used.</summary>
        public void ConsumeJump()
        {
            LastJumpPressTime = float.NegativeInfinity;
        }
    }
}
