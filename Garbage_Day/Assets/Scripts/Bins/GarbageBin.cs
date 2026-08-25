using UnityEngine;
using UnityEngine.Serialization;
using GarbageDay.Collect;

namespace GarbageDay.Bins
{
    /// <summary>Whether a bin still needs collecting.</summary>
    public enum BinState
    {
        Full,
        Empty
    }

    /// <summary>
    /// A wheelie bin. The slow, thorough collectable: carry it to the truck, tip it,
    /// carry it back to its slot.
    ///
    /// Everything about being picked up, carried and thrown now lives in Collectable,
    /// which trash bags share. What's left here is what actually makes a bin a bin: it
    /// has a full and an empty state rather than simply being taken, it gets lighter once
    /// emptied, it falls over, and it has to be put back.
    ///
    /// The bin stays a real Rigidbody the whole time it's held. It is never parented to
    /// the player and never made kinematic, because the entire point of the chosen carry
    /// model is that it keeps colliding with the world: catching on kerbs, swinging as
    /// you turn, and clattering into teammates.
    /// </summary>
    public class GarbageBin : Collectable
    {
        [Header("State")]
        [Tooltip("State the bin begins in. Default Full.\n\n" +
                 "Every bin on the route should start Full, or it won't need collecting. " +
                 "Set one to Empty to check that an already-empty bin refuses to be " +
                 "counted a second time.")]
        [SerializeField] private BinState startState = BinState.Full;

        [Tooltip("Shown only while the bin is Full - the rubbish visible over the rim. " +
                 "Auto-assigned to the FullVisual child.\n\n" +
                 "Purely cosmetic, and NOT the rubbish that spills out - that's the " +
                 "RubbishSpawner child. This is just the at-a-glance tell that a bin still " +
                 "needs collecting.\n\n" +
                 "Optional: leave empty and the state still works, you just get no visual " +
                 "difference between a full and an empty bin.")]
        // FormerlySerializedAs, not a bare rename. Without it every prefab and scene
        // object silently loses this assignment - Unity matches serialized data by
        // FIELD NAME, so a rename reads as 'old field deleted, new field added'.
        [FormerlySerializedAs("contentsVisual")]
        [SerializeField] private Transform fullVisual;

        [Header("Physics")]
        [Tooltip("Mass in kilograms while Full. Default 22.\n\n" +
                 "A real wheelie bin is 12-15kg empty and 30-60kg full.\n" +
                 "Higher = more inertia, swings harder, more likely to snag out of your " +
                 "hands. Lower = flicks around weightlessly.\n\n" +
                 "The carry spring is mass-independent, so this changes momentum and " +
                 "collisions, not how briskly the bin hovers into place.")]
        [SerializeField] private float mass = 22f;

        [Tooltip("Mass in kilograms once Empty. Default 9.\n\n" +
                 "Applied the moment the bin is emptied, so the walk back to the kerb " +
                 "feels different from the walk to the truck. That contrast is free " +
                 "feedback that the emptying actually worked.\n\n" +
                 "Set equal to Mass if you'd rather emptying changed nothing physical.")]
        [SerializeField] private float emptyMass = 9f;

        [Header("Falling over")]
        [Tooltip("Degrees from upright before the bin counts as knocked over. Default 55.\n\n" +
                 "This is what makes the lid flop open and the rubbish spill.\n" +
                 "Lower (35) = fragile, spills from a decent lean.\n" +
                 "Higher (80) = only spills when flat on its side.\n" +
                 "Below about 25 it will trigger on rough ground and ramps.\n\n" +
                 "Bins only. Trash bags use an impact test instead, because a bag lying " +
                 "on its side is just a bag.")]
        [Range(15f, 90f)]
        [SerializeField] private float knockOverAngle = 55f;

        [Tooltip("Seconds the bin must stay past that angle before it counts. " +
                 "Default 0.15.\n\n" +
                 "Stops a bin that clips a kerb mid-flight and instantly rights itself " +
                 "from dumping its load. Raise if bins spill during near-misses.")]
        [SerializeField] private float knockOverHoldTime = 0.15f;

        [Header("Collection")]
        [Tooltip("Verb the truck's hopper shows for a full bin. The UI supplies the key.")]
        [SerializeField] private string deliverPrompt = "Empty Bin";

        private float _pastAngleSince = -1f;

        /// <summary>True while the bin is lying past its knock-over angle.</summary>
        public bool IsKnockedOver { get; private set; }

        /// <summary>Full or Empty. Change it through TryEmpty, not directly.</summary>
        public BinState State { get; private set; }

        public bool IsFull => State == BinState.Full;

        public bool IsEmpty => State == BinState.Empty;

        // --- Collectable contract ---------------------------------------------

        // A bin is a round trip. It's emptied at the truck and then has to go back.
        public override bool CanDeliver => IsFull;

        public override bool IsDelivered => IsEmpty;

        public override bool NeedsReturn => true;

        // Bins have to be walked over and tipped deliberately. Letting a thrown bin count
        // would collapse the whole difference between a bin and a bag.
        public override bool AcceptsThrowIn => false;

        public override bool StartsAsWork => IsFull;

        public override string DeliverPrompt => deliverPrompt;

        public override bool TryDeliver() => TryEmpty();

        public override void ResetForRoute() => Refill();

        // --- Bin state --------------------------------------------------------

        /// <summary>
        /// Empties the bin. Returns true only the FIRST time it succeeds.
        ///
        /// Kept as its own named method as well as TryDeliver, because "empty the bin" is
        /// what the truck, the debug zone and every comment in the project actually call
        /// this, and renaming it would have made all of them read worse.
        /// </summary>
        public bool TryEmpty()
        {
            if (State == BinState.Empty) return false;

            State = BinState.Empty;
            ApplyState();

            RaiseDelivered();
            return true;
        }

        /// <summary>
        /// Puts rubbish back in. Testing convenience only - nothing in the game refills
        /// a bin, but re-emptying the same bin is the fastest way to check the
        /// can't-count-twice rule.
        /// </summary>
        [ContextMenu("Debug: Refill")]
        public void Refill()
        {
            State = BinState.Full;
            ApplyState();
            RaiseRestored();
        }

        [ContextMenu("Debug: Empty")]
        private void DebugEmpty()
        {
            Debug.Log(TryEmpty()
                ? $"[Bin] '{name}' emptied."
                : $"[Bin] '{name}' was already empty - refused.", this);
        }

        // --- Falling over -----------------------------------------------------

        private void Update()
        {
            UpdateKnockedOver();
        }

        /// <summary>
        /// Watches the bin's lean and spills when it goes past the threshold.
        ///
        /// A held bin is never knocked over, however it's oriented - the carry system
        /// tilts and swings it deliberately, and spilling because someone turned round
        /// quickly would be maddening.
        /// </summary>
        private void UpdateKnockedOver()
        {
            if (IsHeld)
            {
                _pastAngleSince = -1f;
                IsKnockedOver = false;
                return;
            }

            bool pastAngle = TiltAngle > knockOverAngle;

            if (!pastAngle)
            {
                // Stood back up - re-arm so it can spill again if knocked a second time.
                _pastAngleSince = -1f;
                IsKnockedOver = false;
                return;
            }

            if (_pastAngleSince < 0f) _pastAngleSince = Time.time;

            // Must STAY over for the hold time. A bin that clips a kerb mid-throw and
            // rights itself shouldn't dump its load.
            if (IsKnockedOver || Time.time - _pastAngleSince < knockOverHoldTime) return;

            IsKnockedOver = true;
            RaiseSpilled();
        }

        // --- Unity ------------------------------------------------------------

        private void ApplyState()
        {
            if (fullVisual != null)
                fullVisual.gameObject.SetActive(IsFull);

            if (Body != null)
                Body.mass = IsFull ? mass : emptyMass;
        }

        protected override void Awake()
        {
            // Rigidbody, collider, centre of mass and damping are all set up by the base.
            base.Awake();

            // Sets mass and contents visibility to match, so an Empty starting state
            // isn't silently rendered as a full bin.
            State = startState;
            ApplyState();
        }
    }
}
