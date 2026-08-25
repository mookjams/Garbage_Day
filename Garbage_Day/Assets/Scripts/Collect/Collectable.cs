using System;
using UnityEngine;
using GarbageDay.Interaction;

namespace GarbageDay.Collect
{
    /// <summary>
    /// Anything the player can pick up, carry, throw, and hand to the truck.
    ///
    /// Extracted from GarbageBin when trash bags arrived. Everything here is the part
    /// that was never really about wheelie bins: a grip to hold it by, a rigidbody that
    /// stays a rigidbody the whole time it's carried, and a contract the route and the
    /// truck can talk to without knowing what they're holding.
    ///
    /// WHAT SUBCLASSES DECIDE
    /// The truck asks CanDeliver / TryDeliver. The route asks IsDelivered / NeedsReturn.
    /// Neither ever asks "are you a bin". That's what lets a bag be collected by being
    /// hurled into the hopper while a bin still has to be carried there and tipped, with
    /// no branching anywhere in the systems that move them.
    ///
    /// WHY NOT AN INTERFACE
    /// Because the shared half is real behaviour and real serialized state, not just a
    /// shape. An interface would have meant every collectable re-implementing the same
    /// rigidbody setup, and one of them eventually getting it subtly wrong.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public abstract class Collectable : MonoBehaviour, IInteractable
    {
        [Header("Grip")]
        [Tooltip("Where the player's hand attaches. Auto-assigned to the GripPoint child.\n\n" +
                 "Moving it changes how the thing hangs: further from the centre of mass " +
                 "means it wants to tip harder, which the carry system then has to fight.\n\n" +
                 "If this is empty the object's own origin is used, and it'll be held by " +
                 "its middle - which usually looks wrong.")]
        [SerializeField] private Transform gripPoint;

        [Header("Physics")]
        [Tooltip("Centre of mass in local space. Default (0, 0.28, 0).\n\n" +
                 "For a tall object this is what keeps it standing instead of falling " +
                 "over the moment anything brushes it.\n" +
                 "Lower = very hard to tip. Higher = topples easily, more slapstick.\n" +
                 "Not zero, or it becomes impossible to knock over at all.\n\n" +
                 "Shown as a magenta sphere when selected.")]
        [SerializeField] private Vector3 centreOfMass = new Vector3(0f, 0.28f, 0f);

        [Tooltip("Rotational drag. Default 2.5.\n\n" +
                 "Stops the object spinning like a top after being knocked or thrown.\n" +
                 "Higher = settles quickly, calmer.\n" +
                 "Lower (0.5) = keeps spinning after a hit, chaotic.\n\n" +
                 "THIS IS WHAT KILLS A TUMBLE. Drag is exponential, so it bites far harder " +
                 "than the number suggests: over a 1.5 second throw, 3.5 leaves 0.6% of the " +
                 "spin, 2.5 leaves 3%, but 0.4 leaves 55%. Raising Tumble Spin while this " +
                 "is high does almost nothing - the spin is gone before the object lands.")]
        [SerializeField] private float angularDamping = 2.5f;

        [Tooltip("How hard this tumbles when thrown, in radians per second. Default 6.\n\n" +
                 "6 rad/s is a little under one full rotation per second, which reads as a " +
                 "definite tumble without making where it lands a lottery.\n" +
                 "  0  = flies dead straight, like it was fired\n" +
                 "  6  = tumbles once or so before it lands  <- default\n" +
                 "  15 = whirls; funny for bags, silly for bins\n\n" +
                 "Applied as a velocity change, so this IS the spin in rad/s regardless of " +
                 "mass or shape - a number you can picture rather than a torque you can't. " +
                 "Set it per object: a light bag should whirl where a 22kg bin turns over " +
                 "lazily.\n\n" +
                 "Pointless on its own if Angular Damping above is high.")]
        [SerializeField] private float tumbleSpin = 6f;

        [Header("Prompts")]
        [Tooltip("Verb shown when this is free. The UI supplies the key, so put only the " +
                 "verb here - 'Grab' renders as 'E - Grab'.")]
        [SerializeField] private string grabPrompt = "Grab";

        [Tooltip("Verb shown while YOU are holding this. Pressing interact again releases " +
                 "it.\n\n" +
                 "Other players see no prompt at all on something someone else is holding, " +
                 "which reads as unavailable rather than broken.")]
        [SerializeField] private string dropPrompt = "Drop";

        private Rigidbody _rb;
        private Collider _collider;

        // --- Events -----------------------------------------------------------

        /// <summary>
        /// Handed to the truck - a bin tipped in, a bag swallowed by the hopper.
        ///
        /// Guaranteed to fire at most once per collectable per route, because the guard
        /// lives in TryDeliver rather than in whatever called it. Every caller inherits
        /// it, so the route total can't drift above the real number.
        /// </summary>
        public event Action<Collectable> Delivered;

        /// <summary>
        /// Contents dumped on the street - a bin knocked over, a bag split open.
        ///
        /// Deliberately independent of Delivered. Spilling makes a mess; it does NOT
        /// count as collecting. The thing still has to reach the truck, so bad handling
        /// costs you a mess rather than skipping the job.
        /// </summary>
        public event Action<Collectable> Spilled;

        /// <summary>Reset to its starting state. Only the debug route reset does this.</summary>
        public event Action<Collectable> Restored;

        /// <summary>
        /// Rubbish has been put back inside, so this can spill again.
        ///
        /// Separate from Restored, which means "back to the starting state for a fresh
        /// route". This one is smaller: the contents reloaded, nothing about collection
        /// state changed.
        /// </summary>
        public event Action<Collectable> Reloaded;

        // --- Shared state -----------------------------------------------------

        /// <summary>The carry component currently holding this, or null if free.</summary>
        public PlayerCarry Holder { get; private set; }

        public bool IsHeld => Holder != null;

        public Rigidbody Body => _rb;

        /// <summary>
        /// The object's own collider.
        ///
        /// Exposed so reaching can be measured against the actual surface rather than a
        /// point on it. A point rotates with the object; a surface doesn't, which is what
        /// lets you pick up something lying on its side.
        /// </summary>
        public Collider BodyCollider => _collider;

        /// <summary>Where the carry spring pulls. Falls back to the object's origin.</summary>
        public Transform GripPoint => gripPoint != null ? gripPoint : transform;

        /// <summary>Degrees this is currently leaning from upright.</summary>
        public float TiltAngle => Vector3.Angle(transform.up, Vector3.up);

        /// <summary>
        /// Spin given to this on release, in rad/s.
        ///
        /// Lives here rather than on PlayerCarry because how something tumbles is a
        /// property of the thing, not of the arm that threw it. One number on the player
        /// would mean a bin and a bag either both whirl or neither does.
        /// </summary>
        public float TumbleSpin => tumbleSpin;

        // --- The contract the truck and the route talk to ---------------------

        /// <summary>True if the truck would accept this right now.</summary>
        public abstract bool CanDeliver { get; }

        /// <summary>True once this has been handed over and needs nothing more doing to it.</summary>
        public abstract bool IsDelivered { get; }

        /// <summary>
        /// True if this still has to go back to a kerbside marker after delivery.
        ///
        /// Bins do - putting them back is step 8 of the loop. Bags don't; the whole bag
        /// goes in the truck, so there is nothing left to return.
        /// </summary>
        public abstract bool NeedsReturn { get; }

        /// <summary>
        /// True if simply landing in the hopper collects this, no button press.
        ///
        /// Bags yes, bins no. That single bool is the entire difference in how the two
        /// feel to run a route with: bags can be lobbed from the pavement, bins have to
        /// be walked over and tipped deliberately.
        /// </summary>
        public abstract bool AcceptsThrowIn { get; }

        /// <summary>
        /// True if this counts as work at the start of a route.
        ///
        /// An already-emptied bin or an already-collected bag is scenery, not a job.
        /// </summary>
        public abstract bool StartsAsWork { get; }

        /// <summary>Verb the truck's hopper shows for this. 'Empty Bin', 'Throw In Bag'.</summary>
        public abstract string DeliverPrompt { get; }

        /// <summary>
        /// Hand it over. Returns true ONLY the first time it succeeds.
        ///
        /// The can't-count-twice guard belongs in here, in one place, rather than in each
        /// caller. The debug zone, the truck's button, the truck's catch volume and the
        /// networked path at Stage 13 all inherit it - and if each had to remember, one
        /// of them eventually wouldn't.
        /// </summary>
        public abstract bool TryDeliver();

        /// <summary>Put it back to its starting state for a repeat run.</summary>
        public abstract void ResetForRoute();

        // --- IInteractable ----------------------------------------------------

        public string InteractionPrompt => IsHeld ? dropPrompt : grabPrompt;

        public virtual bool CanInteract(PlayerInteractor interactor)
        {
            if (interactor == null) return false;

            var carry = interactor.GetComponent<PlayerCarry>();
            if (carry == null) return false;

            // Held by someone else - not yours to take. Returning false hides the prompt
            // entirely, which reads as "not available" rather than as a broken button.
            if (IsHeld && Holder != carry) return false;

            // Already in YOUR hands. The prompt reads "Drop", and dropping must always be
            // possible - you are by definition within reach of what you're holding.
            if (IsHeld) return true;

            // Hands already full.
            if (carry.Held != null) return false;

            // Close enough that the grab will actually STICK. Asking PlayerCarry rather
            // than measuring here is what keeps the prompt and the grab a single test.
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
            OnHeldChanged();
        }

        /// <summary>Hook for subclasses that care about being picked up or let go.</summary>
        protected virtual void OnHeldChanged() { }

        // --- Raising ----------------------------------------------------------

        protected void RaiseDelivered() => Delivered?.Invoke(this);

        protected void RaiseSpilled() => Spilled?.Invoke(this);

        protected void RaiseRestored() => Restored?.Invoke(this);

        /// <summary>Called by RubbishSpawner only, once it has re-stowed some rubbish.</summary>
        internal void NotifyReloaded()
        {
            OnRubbishReloaded();
            Reloaded?.Invoke(this);
        }

        /// <summary>
        /// Hook for subclasses that show something different once they're empty.
        ///
        /// A bag deliberately does something here - it stops looking burst. A bin does
        /// not: its full/empty look tracks whether it's been tipped at the truck, which
        /// has nothing to do with how much loose rubbish is modelled inside it.
        /// </summary>
        protected virtual void OnRubbishReloaded() { }

        // --- Unity ------------------------------------------------------------

        protected virtual void Awake()
        {
            _rb = GetComponent<Rigidbody>();

            // The root collider, not GetComponentInChildren - the rubbish inside has
            // colliders of its own and one of those would be a nonsense thing to reach for.
            _collider = GetComponent<Collider>();

            _rb.angularDamping = angularDamping;
            _rb.centerOfMass = centreOfMass;

            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        }

        protected virtual void OnDrawGizmosSelected()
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
