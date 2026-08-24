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

        private void Start()
        {
            if (lockOnStart) SetLocked(true);
        }

        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
            {
                SetLocked(false);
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
