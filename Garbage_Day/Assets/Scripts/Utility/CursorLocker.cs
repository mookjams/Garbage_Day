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
