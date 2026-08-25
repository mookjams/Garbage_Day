using System;
using System.Collections;
using UnityEngine;
using GarbageDay.Bins;
using GarbageDay.Collect;
using GarbageDay.Interaction;

namespace GarbageDay.Vehicle
{
    /// <summary>
    /// The hopper at the back of the truck.
    ///
    /// Two ways in. Carry a full BIN here and press interact to tip it. Or simply throw a
    /// BAG at it - bags are caught on contact, no button. Which of those applies is the
    /// item's own AcceptsThrowIn, so this file never asks what it's holding.
    ///
    /// Replaces Stage 4's DebugEmptyZone, which auto-emptied on contact. A deliberate
    /// button press matters once four players are crowding the back of a truck: with
    /// auto-empty, bins would tip themselves as people squeezed past each other.
    ///
    /// Note this does NOT re-check whether something was already collected -
    /// Collectable.TryDeliver owns that rule, and CanInteract already hides the prompt.
    /// Putting the guard in one place is what stops the route total drifting above the
    /// real number, and it matters more now there are two doors into the hopper.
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

        [Header("Catching thrown bags")]
        [Tooltip("Bags landing in the hopper are collected on contact, no button press. " +
                 "Default ON.\n\n" +
                 "Only things whose Accepts Throw In is true are caught - bags yes, bins " +
                 "no. A bin still has to be carried over and tipped deliberately, and " +
                 "that difference is most of what makes the two feel unalike to run a " +
                 "route with.\n\n" +
                 "Note this also means reversing the truck over a loose bag will hoover " +
                 "it up. That's usually a happy accident; turn this off if you'd rather " +
                 "every collection was deliberate.")]
        [SerializeField] private bool catchThrownItems = true;

        [Tooltip("How close a thrown bag has to get to be caught, in metres. " +
                 "Default 1.6.\n\n" +
                 "Slightly smaller than Accept Radius on purpose: a hand-delivered item " +
                 "can be leaned in, but a thrown one should have to actually arrive.\n" +
                 "Higher = generous, bags get sucked in from near misses.\n" +
                 "Lower (0.8) = you have to hit the hopper properly.\n\n" +
                 "Shown as a cyan sphere when this object is selected.")]
        [SerializeField] private float catchRadius = 1.6f;

        [Tooltip("Seconds between catch checks. Default 0.05.\n\n" +
                 "A sweep of one small sphere twenty times a second. Cheaper than a " +
                 "trigger collider on a moving truck, and it can't be tunnelled through " +
                 "by a fast-moving bag the way a thin trigger can.")]
        [SerializeField] private float catchCheckInterval = 0.05f;

        [Header("Prompt")]
        [Tooltip("Fallback verb, used only if whatever you're holding doesn't supply its " +
                 "own.\n\n" +
                 "Normally the item decides: a bin says 'Empty Bin', a bag says 'Throw In " +
                 "Bag'. Edit those on the bin and bag prefabs, not here.")]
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
        [Tooltip("Logs each bin tipped in and each bag caught. Default ON.")]
        [SerializeField] private bool logResults = true;

        private Renderer[] _renderers;
        private MaterialPropertyBlock _block;
        private Coroutine _flash;
        private readonly Collider[] _catchHits = new Collider[16];
        private float _nextCatchCheck;

        // Remembered by CanInteract so InteractionPrompt can name the right verb.
        // InteractionPrompt is a property with no interactor to ask, and PlayerInteractor
        // always calls CanInteract first, so this is safe - just not pretty.
        private Collectable _promptItem;

        /// <summary>
        /// Raised after a bin is successfully emptied here. Stage 8's route manager
        /// listens to this rather than polling every bin.
        /// </summary>
        public event Action<Collectable> BinEmptied;

        /// <summary>How many bins and bags have gone in. Reset only on scene reload.</summary>
        public int EmptiedCount { get; private set; }

        private void Awake()
        {
            _renderers = GetComponentsInChildren<Renderer>();
            _block = new MaterialPropertyBlock();
            SetGlow(idleColour);
        }

        // --- IInteractable ----------------------------------------------------

        public string InteractionPrompt =>
            _promptItem != null ? _promptItem.DeliverPrompt : emptyPrompt;

        public bool CanInteract(PlayerInteractor interactor)
        {
            _promptItem = GetTippableBin(interactor);
            return _promptItem != null;
        }

        public void Interact(PlayerInteractor interactor)
        {
            var carry = interactor.GetComponent<PlayerCarry>();
            Collectable bin = GetTippableBin(interactor);
            if (bin == null || carry == null) return;

            // TryDeliver owns the can't-collect-twice rule. If it returns false something
            // changed between aiming and pressing, so do nothing rather than release
            // something that wasn't actually taken.
            if (!Accept(bin, "Tipped")) return;

            // A bag deactivates itself on delivery and releases its own holder, so only
            // ask the carry system to let go of things that are still there.
            if (releaseAfterEmptying && carry.Held == bin) carry.Release();
        }

        private void Update()
        {
            if (!catchThrownItems) return;
            if (Time.time < _nextCatchCheck) return;

            _nextCatchCheck = Time.time + catchCheckInterval;
            CatchThrownItems();
        }

        /// <summary>
        /// Sweeps the hopper mouth for anything that can simply be thrown in.
        ///
        /// A sphere sweep rather than a trigger collider because the truck moves: a thin
        /// trigger on a moving object is exactly the setup a fast bag tunnels straight
        /// through, and this costs one small overlap test twenty times a second.
        /// </summary>
        private void CatchThrownItems()
        {
            int count = Physics.OverlapSphereNonAlloc(
                transform.position, catchRadius, _catchHits, ~0, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < count; i++)
            {
                Collider hit = _catchHits[i];
                if (hit == null) continue;

                var item = hit.GetComponentInParent<Collectable>();
                if (item == null) continue;

                // Bins are excluded here, by their own AcceptsThrowIn. They have to be
                // carried over and tipped, and that is the whole difference.
                if (!item.AcceptsThrowIn) continue;

                // Walking past the hopper carrying a bag doesn't count as throwing it in.
                if (item.IsHeld) continue;

                if (!item.CanDeliver) continue;

                Accept(item, "Caught");
            }
        }

        /// <summary>
        /// Takes one item into the truck. The single place collection actually happens,
        /// so the button and the catch volume can never drift apart.
        /// </summary>
        private bool Accept(Collectable item, string verb)
        {
            if (item == null || !item.TryDeliver()) return false;

            EmptiedCount++;

            if (logResults)
                Debug.Log($"[Truck] {verb} '{item.name}' into the hopper. " +
                          $"Total: {EmptiedCount}", item);

            BinEmptied?.Invoke(item);

            if (_flash != null) StopCoroutine(_flash);
            _flash = StartCoroutine(FlashRoutine());

            return true;
        }

        /// <summary>
        /// The bin this player could tip in right now, or null.
        /// One place for the rules, so CanInteract and Interact can never disagree -
        /// a prompt that appears but does nothing is worse than no prompt.
        /// </summary>
        private Collectable GetTippableBin(PlayerInteractor interactor)
        {
            if (interactor == null) return null;

            var carry = interactor.GetComponent<PlayerCarry>();
            if (carry == null || carry.Held == null) return null;

            Collectable bin = carry.Held;
            if (!bin.CanDeliver) return null;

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

            if (catchThrownItems)
            {
                Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.7f);
                Gizmos.DrawWireSphere(transform.position, catchRadius);
            }
        }
    }
}
