using UnityEngine;
using UnityEngine.Serialization;

namespace GarbageDay.Collect
{
    /// <summary>
    /// A bin bag. The fast collectable.
    ///
    /// HOW IT DIFFERS FROM A BIN
    /// A bin is a round trip: carry it to the truck, tip it, carry it back to its slot.
    /// A bag is one way - the whole thing goes in the hopper and is gone. It's light, so
    /// it throws a long way, and it can be lobbed straight into the truck from the
    /// pavement without walking over.
    ///
    /// That makes bags worth less time each but far more forgiving of where the truck is
    /// parked, which is the actual decision the two of them together create: park close
    /// and work bins, or park badly and throw bags.
    ///
    /// WHY NOT TILT KNOCK-OVER
    /// GarbageBin spills when it leans past an angle. That rule is meaningless here - a
    /// bag lying on its side is just a bag. Bags burst on IMPACT instead, so the risk
    /// lands on the long throw rather than on being nudged, which is where the interesting
    /// decision is.
    /// </summary>
    public class TrashBag : Collectable
    {
        [Header("State")]
        [Tooltip("Bag starts out needing collecting. Default ON.\n\n" +
                 "Turn OFF to leave a bag lying around as scenery - the route won't count " +
                 "it and the truck won't take it.")]
        [SerializeField] private bool startsFull = true;

        [Tooltip("Shown only while the bag is intact and uncollected - the bulge that " +
                 "makes it look packed. Auto-assigned to the FullVisual child.\n\n" +
                 "Hiding it is what makes a burst bag read as deflated: the smaller Model " +
                 "underneath stays visible. Without it, a burst bag looks identical to a " +
                 "full one.\n\n" +
                 "NOT the rubbish that spills out - that's the RubbishSpawner child.")]
        // FormerlySerializedAs, not a bare rename. Without it every prefab and scene
        // object silently loses this assignment - Unity matches serialized data by
        // FIELD NAME, so a rename reads as 'old field deleted, new field added'.
        [FormerlySerializedAs("contentsVisual")]
        [SerializeField] private Transform fullVisual;

        [Header("Physics")]
        [Tooltip("Mass in kilograms. Default 6.\n\n" +
                 "Deliberately lighter than an empty bin (9kg), so a bag throws FURTHER " +
                 "than anything else in the game - about 22m at full charge against a " +
                 "bin's 17m. That's the whole reason to reach for one.\n\n" +
                 "Raise toward 9 and a bag stops being distinct from an empty bin. Drop " +
                 "below about 3 and it flies so far it's hard to aim.")]
        [SerializeField] private float mass = 6f;

        [Header("Bursting")]
        [Tooltip("Bags split open when they land hard. Default ON.\n\n" +
                 "This is the cost that makes the long throw a decision rather than a " +
                 "free win. Turn OFF and throwing bags becomes pure upside.")]
        [SerializeField] private bool canBurst = true;

        [Tooltip("Impact speed that splits a bag, in m/s. Default 8.\n\n" +
                 "For reference, at the default throw settings a bag leaves your hands at " +
                 "roughly 17 m/s on full charge and about 5.7 m/s on a gentle lob, and " +
                 "picks up speed on the way down.\n" +
                 "  5  = almost any throw bursts it; bags become carry-only\n" +
                 "  8  = a full-power throw is a gamble, a half throw is safe  <- default\n" +
                 "  20 = effectively unburstable\n\n" +
                 "A burst bag still has to reach the truck. You've made a mess, not done " +
                 "the job - same rule as a spilled bin.")]
        [SerializeField] private float burstSpeed = 8f;

        [Tooltip("Seconds after being released before a bag can burst. Default 0.15.\n\n" +
                 "Stops the release frame itself registering as an impact. Without it a " +
                 "bag brushing the ground as you let go would split at your feet.")]
        [SerializeField] private float burstArmDelay = 0.15f;

        [Tooltip("Seconds before a bag can burst AGAIN. Default 1.\n\n" +
                 "Bursting used to be permanent - a bag split once and never again. It " +
                 "now repeats every time the bag lands hard, so this exists only to stop " +
                 "one tumble across the road registering as five separate bursts.\n\n" +
                 "  0.3 = every bounce of a long tumble spills\n" +
                 "  1   = one spill per throw  <- default\n" +
                 "  5   = bursts feel rationed\n\n" +
                 "How soon there's actually rubbish to spill again is a different dial - " +
                 "that's the despawn timing on Rubbish Spawner, since a piece has to " +
                 "vanish from the street before it can go back in the bag.")]
        [SerializeField] private float burstCooldown = 1f;

        [Header("Collection")]
        [Tooltip("Verb the truck's hopper shows for a bag. The UI supplies the key.\n\n" +
                 "You'll rarely see it - a bag thrown into the hopper is taken without any " +
                 "prompt at all. This is for walking one over and handing it in.")]
        [SerializeField] private string deliverPrompt = "Throw In Bag";

        [Tooltip("Hide the bag the moment it's collected. Default ON.\n\n" +
                 "The bag goes into the truck, so there is nothing left to look at. " +
                 "Deactivated rather than destroyed, so the debug route reset can bring " +
                 "every bag back without rebuilding the street.")]
        [SerializeField] private bool hideWhenCollected = true;

        private bool _collected;
        private bool _burst;
        private float _canBurstFrom;

        /// <summary>True once this bag has gone into the truck.</summary>
        public bool IsCollected => _collected;

        /// <summary>True once this bag has split open.</summary>
        public bool HasBurst => _burst;

        // --- Collectable contract ---------------------------------------------

        // A bag is a one-way trip: into the hopper and gone. No emptying, no return.
        public override bool CanDeliver => !_collected;

        public override bool IsDelivered => _collected;

        public override bool NeedsReturn => false;

        // The one line that makes bags feel different from bins.
        public override bool AcceptsThrowIn => true;

        public override bool StartsAsWork => !_collected;

        public override string DeliverPrompt => deliverPrompt;

        public override bool TryDeliver()
        {
            if (_collected) return false;

            _collected = true;

            // Let go of the carry system BEFORE vanishing. A bag that deactivates while
            // still registered as held would leave PlayerCarry springing at a corpse.
            if (IsHeld) Holder.Release();

            RaiseDelivered();

            if (hideWhenCollected) gameObject.SetActive(false);

            return true;
        }

        public override void ResetForRoute()
        {
            _collected = false;
            _burst = false;

            if (!gameObject.activeSelf) gameObject.SetActive(true);

            ApplyState();
            RaiseRestored();
        }

        // --- Bursting ---------------------------------------------------------

        private void OnCollisionEnter(Collision collision)
        {
            if (!canBurst || _collected) return;

            // A carried bag can't burst. The carry spring drags it through the world and
            // clips it off kerbs constantly; bursting on that would be maddening and has
            // nothing to do with how you threw it.
            if (IsHeld) return;

            if (Time.time < _canBurstFrom) return;

            if (collision.relativeVelocity.magnitude < burstSpeed) return;

            Burst();
        }

        /// <summary>
        /// Splits the bag open. Contents spill; the bag itself still needs collecting.
        /// </summary>
        [ContextMenu("Debug: Burst")]
        public void Burst()
        {
            // The cooldown IS the guard now. _burst is only a look, not a latch - the
            // spawner decides whether there's anything left to pour, so a bag with an
            // empty load simply spills nothing rather than being locked out forever.
            if (Time.time < _canBurstFrom) return;

            _canBurstFrom = Time.time + Mathf.Max(0f, burstCooldown);
            _burst = true;

            if (fullVisual != null) fullVisual.gameObject.SetActive(false);

            RaiseSpilled();
        }

        /// <summary>
        /// Rubbish went back in, so the bag stops looking split open.
        ///
        /// Without this a bag would spill correctly forever while permanently looking
        /// deflated, which reads as the visual being broken rather than as a full bag.
        /// </summary>
        protected override void OnRubbishReloaded()
        {
            if (_collected) return;

            _burst = false;
            ApplyState();
        }

        // --- Unity ------------------------------------------------------------

        protected override void OnHeldChanged()
        {
            // Re-arm on release, not on grab: the moment that matters is letting go, and
            // the release frame is exactly the one that would false-trigger.
            if (!IsHeld) _canBurstFrom = Time.time + burstArmDelay;
        }

        protected override void Awake()
        {
            base.Awake();

            _collected = !startsFull;
            ApplyState();

            // Armed from the start so a bag dropped into the scene from a height can
            // still burst on the first landing.
            _canBurstFrom = Time.time + burstArmDelay;
        }

        private void ApplyState()
        {
            if (fullVisual != null)
                fullVisual.gameObject.SetActive(!_collected && !_burst);

            if (Body != null) Body.mass = mass;
        }
    }
}
