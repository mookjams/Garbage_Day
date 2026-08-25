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

        [Header("Falling over")]
        [Tooltip("Degrees from upright before the bin counts as knocked over. Default 55.\n\n" +
                 "This is what makes the lid flop open and the rubbish spill.\n" +
                 "Lower (35) = fragile, spills from a decent lean.\n" +
                 "Higher (80) = only spills when flat on its side.\n" +
                 "Below about 25 it will trigger on rough ground and ramps.")]
        [Range(15f, 90f)]
        [SerializeField] private float knockOverAngle = 55f;

        [Tooltip("Seconds the bin must stay past that angle before it counts. " +
                 "Default 0.15.\n\n" +
                 "Stops a bin that clips a kerb mid-flight and instantly rights itself " +
                 "from dumping its load. Raise if bins spill during near-misses.")]
        [SerializeField] private float knockOverHoldTime = 0.15f;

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
        private Collider _collider;
        private float _pastAngleSince = -1f;

        /// <summary>
        /// Raised once, the first time this bin is emptied. Never fires twice, which is
        /// what lets the Stage 8 route counter simply add 1 without tracking which bins
        /// it has already seen.
        /// </summary>
        public event Action<GarbageBin> Emptied;

        /// <summary>
        /// Raised when the bin is refilled. Only the debug refill does this today, but
        /// the lid and the rubbish inside both need to reset when it happens, and having
        /// them listen to an event keeps GarbageBin from needing to know either exists.
        /// </summary>
        public event Action<GarbageBin> Refilled;

        /// <summary>
        /// Raised once when the bin tips past Knock Over Angle. Fires again only after it
        /// has been stood back up, so a bin lying on its side doesn't spill repeatedly.
        ///
        /// Deliberately independent of FULL/EMPTY. Knocking a bin over spills its rubbish
        /// onto the street - it does NOT count as collecting it. The bin still has to go
        /// to the truck, so a bad throw costs you a mess rather than skipping the job.
        /// </summary>
        public event Action<GarbageBin> KnockedOver;

        /// <summary>True while the bin is lying past its knock-over angle.</summary>
        public bool IsKnockedOver { get; private set; }

        /// <summary>Degrees the bin is currently leaning from upright.</summary>
        public float TiltAngle => Vector3.Angle(transform.up, Vector3.up);

        /// <summary>Full or Empty. Change it through TryEmpty, not directly.</summary>
        public BinState State { get; private set; }

        public bool IsFull => State == BinState.Full;

        public bool IsEmpty => State == BinState.Empty;

        /// <summary>The carry component currently holding this bin, or null if free.</summary>
        public PlayerCarry Holder { get; private set; }

        public bool IsHeld => Holder != null;

        public Rigidbody Body => _rb;

        /// <summary>
        /// The bin's own collider - one box covering the whole thing.
        ///
        /// Exposed so reaching can be measured against the bin's actual surface rather
        /// than a point on it. A point rotates with the bin; a surface doesn't, which is
        /// what lets you pick up a bin that's lying on its lid.
        /// </summary>
        public Collider BodyCollider => _collider;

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

            // Already in YOUR hands. The prompt reads "Drop", and dropping must always be
            // possible - you are by definition within reach of the thing you're holding.
            if (IsHeld) return true;

            // Hands already full with a different bin.
            if (carry.Held != null) return false;

            // Close enough that the grab will actually STICK.
            //
            // This is the line that stops the prompt lying. It used to be gated only by
            // PlayerInteractor's aim cast and its 2.5m reach, while whether a grab held
            // was really decided by PlayerCarry's Drop Distance. That left a band roughly
            // 1.2m to 2.5m out where "E - Grab" appeared, the grab succeeded for exactly
            // one frame, and the carry spring let go again because the bin had started
            // outside Drop Distance - so the button looked broken.
            //
            // Asking PlayerCarry directly means the prompt and the grab are now one test
            // and cannot disagree, whatever anyone tunes later.
            return carry.CanReach(this);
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
            Refilled?.Invoke(this);
        }

        [ContextMenu("Debug: Empty")]
        private void DebugEmpty()
        {
            Debug.Log(TryEmpty()
                ? $"[Bin] '{name}' emptied."
                : $"[Bin] '{name}' was already empty - refused.", this);
        }

        private void Update()
        {
            UpdateKnockedOver();
        }

        /// <summary>
        /// Watches the bin's lean and fires KnockedOver when it goes past the threshold.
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
            KnockedOver?.Invoke(this);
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

            // The root box, not GetComponentInChildren - the rubbish inside has colliders
            // of its own and one of those would be a nonsense thing to reach for.
            _collider = GetComponent<Collider>();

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
