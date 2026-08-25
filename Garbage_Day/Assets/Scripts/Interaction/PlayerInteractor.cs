using UnityEngine;
using GarbageDay.Player;

namespace GarbageDay.Interaction
{
    /// <summary>
    /// Finds what the player is looking at and interacts with it.
    ///
    /// Detection casts from the CAMERA, not the player body, because the body turns to
    /// face its direction of travel - so mid-run the body is often pointing somewhere
    /// you aren't looking. Casting from the camera means "aim at the bin, press E" works
    /// while sprinting past it, which matters in a four-player scramble.
    ///
    /// The cost of that choice: the camera sits several metres behind the player, so
    /// raw cast distance is meaningless as a range check. Range is therefore measured
    /// from the PLAYER's position, separately, after the cast. Without that you could
    /// interact with things across the street.
    /// </summary>
    [RequireComponent(typeof(PlayerInputHandler))]
    public class PlayerInteractor : MonoBehaviour
    {
        [Header("Detection")]
        [Tooltip("How far you can reach, in metres, measured from the PLAYER - not the " +
                 "camera. Default 2.5.\n\n" +
                 "Higher = grab things from further away, feels magical past ~4.\n" +
                 "Lower = must be right on top of things, fiddly below ~1.5.\n\n" +
                 "Measured from the player deliberately: the camera sits several metres " +
                 "behind you in third person, so cast distance would be meaningless.\n" +
                 "Shown as a yellow sphere when the Player is selected.\n\n" +
                 "NOT the dial that controls when the grab prompt appears on a BIN. This " +
                 "is only a coarse filter; a bin then applies its own exact reach test " +
                 "via Player Carry > Grab Reach Fraction, so the prompt matches whether " +
                 "the grab will actually stick. Tune that one, not this.")]
        [SerializeField] private float interactRange = 2.5f;

        [Tooltip("Thickness of the aim cast, in metres. Default 0.22.\n\n" +
                 "Higher = forgiving aim, you don't have to be precise.\n" +
                 "Lower = pinpoint, but frustrating with a moving camera.\n\n" +
                 "The cost of raising it: with bins side by side at the kerb you'll start " +
                 "grabbing the wrong one.")]
        [SerializeField] private float castRadius = 0.22f;

        [Tooltip("Which layers can contain interactable objects.\n\n" +
                 "Should exclude the Player layer, or you'll target yourself. The code " +
                 "also skips anything parented under the player as a backstop.")]
        [SerializeField] private LayerMask interactableLayers = ~0;

        [Header("References")]
        [Tooltip("Where the aim ray starts. Leave EMPTY to use Camera.main, which is " +
                 "what you want.\n\n" +
                 "Casting from the camera means 'look at it and press E' works even while " +
                 "sprinting past, because in third person your body faces where you're " +
                 "moving, not where you're looking.")]
        [SerializeField] private Transform cameraTransform;

        [Header("Debug")]
        [Tooltip("Logs to the Console every time the aimed-at object changes. Default OFF.\n\n" +
                 "Turn on when a prompt isn't appearing and you need to know whether the " +
                 "cast is missing entirely or CanInteract is returning false. Very noisy.")]
        [SerializeField] private bool logTargetChanges;

        private PlayerInputHandler _input;
        private PlayerCarry _carry;
        private readonly RaycastHit[] _hits = new RaycastHit[16];

        /// <summary>What the player is currently aiming at, or null.</summary>
        public IInteractable CurrentTarget { get; private set; }

        /// <summary>The MonoBehaviour behind CurrentTarget. Useful for position and naming.</summary>
        public Component CurrentTargetComponent { get; private set; }

        /// <summary>The verb to show in the prompt, or null when there's nothing to do.</summary>
        public string CurrentPrompt => CurrentTarget?.InteractionPrompt;

        public float InteractRange => interactRange;

        private void Awake()
        {
            _input = GetComponent<PlayerInputHandler>();
            _carry = GetComponent<PlayerCarry>();

            if (cameraTransform == null && Camera.main != null)
                cameraTransform = Camera.main.transform;

            if (cameraTransform == null)
                Debug.LogError($"[{nameof(PlayerInteractor)}] No camera found. Tag your camera 'MainCamera'.", this);
        }

        private void OnEnable()
        {
            _input.InteractPerformed += HandleInteract;
        }

        private void OnDisable()
        {
            _input.InteractPerformed -= HandleInteract;

            // Clear the target so a disabled player never leaves a stale prompt on screen.
            SetTarget(null, null);
        }

        private void Update()
        {
            IInteractable found = FindBestTarget(out Component owner);
            SetTarget(found, owner);
        }

        private void SetTarget(IInteractable target, Component owner)
        {
            if (ReferenceEquals(target, CurrentTarget)) return;

            CurrentTarget = target;
            CurrentTargetComponent = owner;

            if (logTargetChanges)
                Debug.Log($"[Interaction] Target -> {(owner != null ? owner.name : "none")}");
        }

        private IInteractable FindBestTarget(out Component owner)
        {
            owner = null;
            if (cameraTransform == null) return null;

            // Distance has to cover the camera-to-player gap plus the player's reach.
            float cameraToPlayer = Vector3.Distance(cameraTransform.position, transform.position);
            float maxDistance = cameraToPlayer + interactRange;

            var ray = new Ray(cameraTransform.position, cameraTransform.forward);

            // SphereCastNonAlloc rather than a single SphereCast: a plain cast returns only
            // the closest hit, so a fence post or the ground clipping the sphere would mask
            // the bin behind it. Here we look at everything the cast touches and pick the
            // nearest one that is actually interactable.
            int count = Physics.SphereCastNonAlloc(
                ray, castRadius, _hits, maxDistance, interactableLayers, QueryTriggerInteraction.Collide);

            IInteractable best = null;
            Component bestOwner = null;
            float bestDistance = float.MaxValue;

            // The thing already in your hands is the target of LAST resort.
            //
            // Whatever you're carrying is by definition the closest interactable to the
            // camera, so without this it always wins - and you could never aim at the
            // truck's hopper to empty a bin, because the bin itself would be in the way
            // showing "Drop". Held object only becomes the target when nothing else
            // qualifies, which is exactly when you actually do want to drop it.
            IInteractable heldFallback = null;
            Component heldFallbackOwner = null;
            Component heldBin = _carry != null ? _carry.Held : null;

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _hits[i];
                Collider collider = hit.collider;
                if (collider == null) continue;

                // Never target ourselves or anything parented under us.
                if (collider.transform.IsChildOf(transform)) continue;

                // GetComponentInParent because colliders usually sit on child objects
                // while the script lives on the prefab root.
                var interactable = collider.GetComponentInParent<IInteractable>();
                if (interactable == null) continue;

                var component = interactable as Component;
                if (component == null) continue;

                // A hit distance of 0 means the cast started already overlapping this
                // collider, in which case hit.point is unreliable - fall back to the object.
                Vector3 point = hit.distance <= 0f ? component.transform.position : hit.point;

                // The actual reach check, from the player.
                if (Vector3.Distance(transform.position, point) > interactRange) continue;

                if (!interactable.CanInteract(this)) continue;

                if (heldBin != null && component == heldBin)
                {
                    heldFallback = interactable;
                    heldFallbackOwner = component;
                    continue;
                }

                if (hit.distance < bestDistance)
                {
                    bestDistance = hit.distance;
                    best = interactable;
                    bestOwner = component;
                }
            }

            if (best == null && heldFallback != null)
            {
                owner = heldFallbackOwner;
                return heldFallback;
            }

            owner = bestOwner;
            return best;
        }

        private void HandleInteract()
        {
            if (CurrentTarget == null) return;

            // Re-check: the world may have changed between aiming and pressing.
            if (!CurrentTarget.CanInteract(this)) return;

            CurrentTarget.Interact(this);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, interactRange);

            if (cameraTransform != null)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawLine(cameraTransform.position,
                    cameraTransform.position + cameraTransform.forward *
                    (Vector3.Distance(cameraTransform.position, transform.position) + interactRange));
            }
        }
    }
}
