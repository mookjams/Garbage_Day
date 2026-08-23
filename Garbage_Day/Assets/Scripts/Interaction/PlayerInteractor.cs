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
        [Tooltip("How far the player can reach, measured from the player - not the camera.")]
        [SerializeField] private float interactRange = 2.5f;

        [Tooltip("Thickness of the aim cast. Bigger = more forgiving aim, but easier to " +
                 "grab the wrong thing when two bins are side by side.")]
        [SerializeField] private float castRadius = 0.22f;

        [Tooltip("Which layers can hold interactables. Should exclude the Player layer.")]
        [SerializeField] private LayerMask interactableLayers = ~0;

        [Header("References")]
        [Tooltip("Leave empty to use Camera.main.")]
        [SerializeField] private Transform cameraTransform;

        [Header("Debug")]
        [SerializeField] private bool logTargetChanges;

        private PlayerInputHandler _input;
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

                if (hit.distance < bestDistance)
                {
                    bestDistance = hit.distance;
                    best = interactable;
                    bestOwner = component;
                }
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
