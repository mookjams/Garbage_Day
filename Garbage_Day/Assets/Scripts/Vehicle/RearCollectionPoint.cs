using System;
using System.Collections;
using UnityEngine;
using GarbageDay.Bins;
using GarbageDay.Interaction;

namespace GarbageDay.Vehicle
{
    /// <summary>
    /// The hopper at the back of the truck. Carry a FULL bin here and press interact to
    /// tip it in.
    ///
    /// Replaces Stage 4's DebugEmptyZone, which auto-emptied on contact. A deliberate
    /// button press matters once four players are crowding the back of a truck: with
    /// auto-empty, bins would tip themselves as people squeezed past each other.
    ///
    /// Note this does NOT re-check whether the bin was already empty - GarbageBin.TryEmpty
    /// owns that rule, and CanInteract already hides the prompt for an empty bin. Putting
    /// the guard in one place is what stops the Stage 8 route total drifting above the
    /// real number.
    /// </summary>
    public class RearCollectionPoint : MonoBehaviour, IInteractable
    {
        [Header("Acceptance")]
        [Tooltip("How close the BIN must be to this point to be tippable, in metres. " +
                 "Default 1.8.\n\n" +
                 "Measured to the bin, not the player, so leaning in with a bin held out " +
                 "counts even if you're standing further back.\n" +
                 "Higher = empty from across the road, feels loose.\n" +
                 "Lower (1.0) = must be right at the hopper, fiddly with a swinging bin.\n\n" +
                 "Shown as a yellow sphere when this object is selected.")]
        [SerializeField] private float acceptRadius = 1.8f;

        [Tooltip("Release the bin once it's emptied. Default ON.\n\n" +
                 "ON  = the bin drops at the truck, freeing you to fetch the next one " +
                 "while a teammate returns the empties. Better for four-player flow.\n" +
                 "OFF = you keep hold of it and walk it back yourself, which preserves " +
                 "the full round trip but ties up the carrier.")]
        [SerializeField] private bool releaseAfterEmptying = true;

        [Header("Prompt")]
        [Tooltip("Verb shown when a full bin is in position. The UI supplies the key.")]
        [SerializeField] private string emptyPrompt = "Empty Bin";

        [Header("Feedback")]
        [Tooltip("Resting glow of the hopper marker. Default amber.")]
        [SerializeField] private Color idleColour = new Color(0.85f, 0.55f, 0.15f);

        [Tooltip("Flash colour when a bin is successfully tipped in. Default green.")]
        [SerializeField] private Color successColour = new Color(0.25f, 1f, 0.45f);

        [Tooltip("Seconds the flash holds at full brightness. Default 1.0.")]
        [SerializeField] private float flashHoldTime = 1f;

        [Tooltip("Seconds the flash takes to fade back to idle. Default 0.8.\n\n" +
                 "Fading rather than cutting makes the flash read as roughly twice as " +
                 "long without the colour appearing stuck.")]
        [SerializeField] private float flashFadeTime = 0.8f;

        [Tooltip("Brightness multiplier on the glow. Default 2.2.\n\n" +
                 "Needs to carry against the dark green truck body.")]
        [SerializeField] private float glowIntensity = 2.2f;

        [Header("Debug")]
        [Tooltip("Logs each bin tipped in. Default ON.")]
        [SerializeField] private bool logResults = true;

        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;
        private Coroutine _flash;

        /// <summary>
        /// Raised after a bin is successfully emptied here. Stage 8's route manager
        /// listens to this rather than polling every bin.
        /// </summary>
        public event Action<GarbageBin> BinEmptied;

        /// <summary>How many bins have gone in. Reset only on scene reload.</summary>
        public int EmptiedCount { get; private set; }

        private void Awake()
        {
            _renderers = GetComponentsInChildren<Renderer>();
            _block = new MaterialPropertyBlock();
            SetGlow(idleColour);
        }

        // --- IInteractable ----------------------------------------------------

        public string InteractionPrompt => emptyPrompt;

        public bool CanInteract(PlayerInteractor interactor)
        {
            GarbageBin bin = GetTippableBin(interactor);
            return bin != null;
        }

        public void Interact(PlayerInteractor interactor)
        {
            var carry = interactor.GetComponent<PlayerCarry>();
            GarbageBin bin = GetTippableBin(interactor);
            if (bin == null || carry == null) return;

            // TryEmpty owns the can't-empty-twice rule. If it returns false something
            // changed between aiming and pressing, so do nothing rather than release a
            // bin that wasn't actually tipped.
            if (!bin.TryEmpty()) return;

            EmptiedCount++;

            if (releaseAfterEmptying) carry.Release();

            if (logResults)
                Debug.Log($"[Truck] Tipped '{bin.name}' into the hopper. Total: {EmptiedCount}", bin);

            BinEmptied?.Invoke(bin);

            if (_flash != null) StopCoroutine(_flash);
            _flash = StartCoroutine(FlashRoutine());
        }

        /// <summary>
        /// The bin this player could tip in right now, or null.
        /// One place for the rules, so CanInteract and Interact can never disagree -
        /// a prompt that appears but does nothing is worse than no prompt.
        /// </summary>
        private GarbageBin GetTippableBin(PlayerInteractor interactor)
        {
            if (interactor == null) return null;

            var carry = interactor.GetComponent<PlayerCarry>();
            if (carry == null || carry.Held == null) return null;

            GarbageBin bin = carry.Held;
            if (!bin.IsFull) return null;

            // Distance to the BIN, not the player. You reach in with the bin held out,
            // so measuring the player would demand standing closer than feels natural.
            Vector3 offset = bin.transform.position - transform.position;
            return offset.sqrMagnitude <= acceptRadius * acceptRadius ? bin : null;
        }

        private IEnumerator FlashRoutine()
        {
            SetGlow(successColour);

            if (flashHoldTime > 0f)
                yield return new WaitForSeconds(flashHoldTime);

            if (flashFadeTime > 0f)
            {
                float elapsed = 0f;
                while (elapsed < flashFadeTime)
                {
                    elapsed += Time.deltaTime;
                    SetGlow(Color.Lerp(successColour, idleColour, elapsed / flashFadeTime));
                    yield return null;
                }
            }

            SetGlow(idleColour);
            _flash = null;
        }

        private void SetGlow(Color colour)
        {
            if (_renderers == null) return;

            Color emission = colour * glowIntensity;

            foreach (Renderer r in _renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(_block);
                _block.SetColor("_BaseColor", colour);
                _block.SetColor("_EmissionColor", emission);
                r.SetPropertyBlock(_block);
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.7f);
            Gizmos.DrawWireSphere(transform.position, acceptRadius);
        }
    }
}
