using UnityEngine;
using UnityEngine.UI;
using GarbageDay.Interaction;

namespace GarbageDay.Route
{
    /// <summary>
    /// Power meter for a charging throw.
    ///
    /// A charge mechanic without a visible meter isn't a skill, it's a guess - the player
    /// has no way to learn what 60% feels like. This is the difference between "throwing
    /// is fun" and "throwing is random".
    ///
    /// Hidden entirely when not charging, so it isn't permanent clutter under the crosshair.
    /// </summary>
    public class ThrowChargeUI : MonoBehaviour
    {
        [Header("References")]
        [Tooltip("Leave EMPTY to find the player's PlayerCarry automatically.")]
        [SerializeField] private PlayerCarry carry;

        [Tooltip("Object shown only while charging. Auto-assigned to the meter root.")]
        [SerializeField] private GameObject meterRoot;

        [Tooltip("Image with Image Type set to Filled - its fillAmount is driven by charge. " +
                 "Auto-assigned.")]
        [SerializeField] private Image fillImage;

        [Header("Appearance")]
        [Tooltip("Fill colour at zero charge. Default pale amber.")]
        [SerializeField] private Color lowColour = new Color(1f, 0.78f, 0.35f);

        [Tooltip("Fill colour at full charge. Default hot orange.\n\n" +
                 "The colour shift is a second channel telling you you're near max - " +
                 "useful in first person where the bar sits low in your vision.")]
        [SerializeField] private Color fullColour = new Color(1f, 0.42f, 0.12f);

        private void Awake()
        {
            if (meterRoot != null) meterRoot.SetActive(false);
        }

        private void Update()
        {
            if (carry == null)
            {
                carry = FindFirstObjectByType<PlayerCarry>();
                if (carry == null) return;
            }

            float charge = carry.ChargeNormalized;
            bool show = charge > 0f && carry.Held != null;

            if (meterRoot != null && meterRoot.activeSelf != show)
                meterRoot.SetActive(show);

            if (!show || fillImage == null) return;

            fillImage.fillAmount = charge;
            fillImage.color = Color.Lerp(lowColour, fullColour, charge);
        }
    }
}
