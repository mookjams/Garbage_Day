using UnityEngine;
using UnityEngine.InputSystem;

namespace GarbageDay.Utility
{
    /// <summary>
    /// Locks and hides the cursor so mouse-look works, and releases it on Escape
    /// so you can actually get back to the Editor. Without this, testing in the
    /// Editor is miserable.
    ///
    /// Temporary prototype scaffolding - this belongs in a proper game state
    /// manager eventually, not on the player.
    /// </summary>
    public class CursorLocker : MonoBehaviour
    {
        [Tooltip("Lock and hide the cursor as soon as the game starts. Default ON.\n\n" +
                 "Needed for mouse-look to work at all. Press Escape while playing to " +
                 "release the cursor and get back to the Editor; left-click the Game view " +
                 "to re-capture it.\n\n" +
                 "Turn OFF only if you're debugging something that needs the cursor free " +
                 "from the first frame.")]
        [SerializeField] private bool lockOnStart = true;

        [Tooltip("Escape releases the cursor. Default ON.\n\n" +
                 "Turn OFF when a pause menu owns Escape - setup step 18 does this for you. " +
                 "Left ON alongside a pause menu, both components answer the same key on the " +
                 "same frame and the cursor ends up in whichever state ran last.\n\n" +
                 "You lose nothing by turning it off once a pause menu exists: pausing frees " +
                 "the cursor, resuming takes it back, and that's a better gesture anyway " +
                 "because it stops the world at the same time.")]
        [SerializeField] private bool releaseOnEscape = true;

        private void Start()
        {
            if (lockOnStart) SetLocked(true);
        }

        private void Update()
        {
            if (releaseOnEscape)
            {
                Keyboard keyboard = Keyboard.current;
                if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
                {
                    SetLocked(false);
                }
            }

            Mouse mouse = Mouse.current;
            if (mouse != null
                && mouse.leftButton.wasPressedThisFrame
                && Cursor.lockState != CursorLockMode.Locked)
            {
                SetLocked(true);
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (!hasFocus) SetLocked(false);
        }

        private static void SetLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
