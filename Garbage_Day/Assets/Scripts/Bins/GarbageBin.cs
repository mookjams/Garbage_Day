using System;
using UnityEngine;
using GarbageDay.Interaction;

namespace GarbageDay.Bins
{
    /// <summary>Whether a bin still needs collecting.</summary>
    public enum BinState
    {
        Full,
        Empty
    }

    /// <summary>
    /// A wheelie bin. Stage 3 scope: grab, drag, release. No FULL/EMPTY state yet -
    /// that is Stage 4.
    ///
    /// The bin stays a real Rigidbody the whole time it's held. It is never parented to
    /// the player and never made kinematic, because the entire point of the chosen carry
    /// model is that the bin keeps colliding with the world: catching on curbs, swinging
    /// as you turn, and clattering into teammates.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class GarbageBin : MonoBehaviour, IInteractable
    {
        [Header("Grip")]
        [Tooltip("Where the player's hand attaches. Auto-assigned to the GripPoint child.\n\n" +
                 "Sits at the top rim on the handle side. Moving it changes how the bin " +
                 "hangs: further from the centre of mass means it wants to tip harder, " +
                 "which the carry system then has to fight.\n\n" +
                 "If this is empty the bin's own origin is used, and it'll be held by " +
                 "its middle - which looks wrong.")]
        [SerializeField] private Transform gripPoint;

        [Header("State")]
        [Tooltip("State the bin begins in. Default Full.\n\n" +
                 "Every bin on the route should start Full, or it won't need collecting. " +
                 "Set one to Empty to check that an already-empty bin refuses to be " +
                 "counted a second time.")]
        [SerializeField] private BinState startState = BinState.Full;

        [Tooltip("Object shown only while the bin is Full - the rubbish inside. " +
                 "Auto-assigned to the Contents child.\n\n" +
                 "Optional: leave empty and the state still works, you just get no " +
                 "visual difference between a full and an empty bin.")]
        [SerializeField] private Transform contentsVisual;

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

        [Tooltip("Centre of mass in the bin's local space. Default (0, 0.28, 0).\n\n" +
                 "This is what keeps a tall box standing at the kerb instead of falling " +
                 "over the moment anything brushes it.\n" +
                 "Lower (0.15) = very hard to tip, almost weeble-like.\n" +
                 "Higher (0.5) = topples easily, more slapstick.\n" +
                 "Not zero, or it becomes impossible to knock over at all.\n\n" +
                 "Shown as a magenta sphere when the bin is selected.")]
        [SerializeField] private Vector3 centreOfMass = new Vector3(0f, 0.28f, 0f);

        [Tooltip("Rotational drag. Default 2.5.\n\n" +
                 "Stops the bin spinning like a top after being knocked or dropped.\n" +
                 "Higher = settles quickly, calmer.\n" +
                 "Lower (0.5) = keeps spinning after a hit, chaotic.")]
        [SerializeField] private float angularDamping = 2.5f;

        [Header("Prompts")]
        [Tooltip("Verb shown when the bin is free. The UI supplies the key, so put only " +
                 "the verb here - 'Grab' renders as 'E - Grab'.")]
        [SerializeField] private string grabPrompt = "Grab";

        [Tooltip("Verb shown while YOU are holding this bin. Pressing interact again " +
                 "releases it.\n\n" +
                 "Other players see no prompt at all on a bin someone else is holding, " +
                 "which reads as unavailable rather than broken.")]
        [SerializeField] private string dropPrompt = "Drop";

        private Rigidbody _rb;

        /// <summary>
        /// Raised once, the first time this bin is emptied. Never fires twice, which is
        /// what lets the Stage 8 route counter simply add 1 without tracking which bins
        /// it has already seen.
        /// </summary>
        public event Action<GarbageBin> Emptied;

        /// <summary>Full or Empty. Change it through TryEmpty, not directly.</summary>
        public BinState State { get; private set; }

        public bool IsFull => State == BinState.Full;

        public bool IsEmpty => State == BinState.Empty;

        /// <summary>The carry component currently holding this bin, or null if free.</summary>
        public PlayerCarry Holder { get; private set; }

        public bool IsHeld => Holder != null;

        public Rigidbody Body => _rb;

        /// <summary>Where the joint attaches. Falls back to the bin's own origin.</summary>
        public Transform GripPoint => gripPoint != null ? gripPoint : transform;

        // --- IInteractable ----------------------------------------------------

        public string InteractionPrompt => IsHeld ? dropPrompt : grabPrompt;

        public bool CanInteract(PlayerInteractor interactor)
        {
            var carry = interactor.GetComponent<PlayerCarry>();
            if (carry == null) return false;

            // Held by someone else - not yours to take. Returning false hides the prompt
            // entirely, which reads as "not available" rather than as a broken button.
            if (IsHeld && Holder != carry) return false;

            // Hands already full with a different bin.
            if (!IsHeld && carry.Held != null) return false;

            return true;
        }

        public void Interact(PlayerInteractor interactor)
        {
            var carry = interactor.GetComponent<PlayerCarry>();
            if (carry == null) return;

            if (IsHeld && Holder == carry)
                carry.Release();
            else
                carry.Grab(this);
        }

        // --- Held state -------------------------------------------------------

        /// <summary>Called by PlayerCarry only. Keeps ownership in one place.</summary>
        internal void SetHolder(PlayerCarry carry)
        {
            Holder = carry;
        }

        // --- Bin state --------------------------------------------------------

        /// <summary>
        /// Empties the bin. Returns true only the FIRST time it succeeds.
        ///
        /// The guard lives here rather than in whatever calls it, so every future caller -
        /// the Stage 4 test zone, the Stage 7 truck, and the networked path at Stage 11 -
        /// inherits it. If each caller had to remember not to double-count, one of them
        /// eventually wouldn't, and the route total would drift above the real number.
        /// </summary>
        public bool TryEmpty()
        {
            if (State == BinState.Empty) return false;

            State = BinState.Empty;
            ApplyState();

            Emptied?.Invoke(this);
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
        }

        [ContextMenu("Debug: Empty")]
        private void DebugEmpty()
        {
            Debug.Log(TryEmpty()
                ? $"[Bin] '{name}' emptied."
                : $"[Bin] '{name}' was already empty - refused.", this);
        }

        private void ApplyState()
        {
            if (contentsVisual != null)
                contentsVisual.gameObject.SetActive(IsFull);

            if (_rb != null)
                _rb.mass = IsFull ? mass : emptyMass;
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.angularDamping = angularDamping;

            // Sets mass and contents visibility to match, so an Empty starting state
            // isn't silently rendered as a full bin.
            State = startState;
            ApplyState();

            // A high centre of mass makes a tall box fall over the instant anything
            // touches it. Dropping it near the wheels is what keeps a bin standing.
            _rb.centerOfMass = centreOfMass;

            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }

        private void OnDrawGizmosSelected()
        {
            Transform grip = GripPoint;
            if (grip != null)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawWireSphere(grip.position, 0.08f);
            }

            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(transform.TransformPoint(centreOfMass), 0.06f);
        }
    }
}
