using System.Collections;
using UnityEngine;

namespace GarbageDay.Bins
{
    /// <summary>
    /// One piece of rubbish. Spends almost its whole life NOT simulated.
    ///
    /// While stowed it is kinematic with its collider off, parented inside the bin - so
    /// it costs nothing, cannot jitter against the bin walls, and cannot tunnel out
    /// through them when the bin is carried at speed or thrown. Small dynamic bodies
    /// inside a thin moving container is one of the classic ways to make a physics engine
    /// misbehave, and this sidesteps it entirely.
    ///
    /// It becomes a real rigidbody only for the couple of seconds between the lid opening
    /// and landing in the hopper, then despawns. Active bodies are therefore bounded by
    /// how many bins are mid-tip, not by how long the route has been running.
    /// </summary>
    // Only the rigidbody is required. The collider used to be pinned to BoxCollider,
    // which quietly ruled out every shape except a cube: a sphere primitive arrives with
    // a SphereCollider, RequireComponent would force a BoxCollider on top of it, and the
    // piece would then be toggling the wrong one.
    [RequireComponent(typeof(Rigidbody))]
    public class TrashPiece : MonoBehaviour
    {
        [Tooltip("Seconds after release before it starts disappearing. Default 2.\n\n" +
                 "OVERWRITTEN at spawn by the matching field on Rubbish Spawner. Pieces are " +
                 "created at runtime, so this one is unreachable in the Inspector - tune " +
                 "it on the TrashHolder instead.")]
        [SerializeField] private float despawnDelay = 2f;

        [Tooltip("Seconds spent shrinking away. Default 0.45.\n\n" +
                 "Also overwritten at spawn by Rubbish Spawner. Shrinking rather than " +
                 "vanishing - a piece that pops out of existence reads as a bug, one that " +
                 "shrinks reads as intentional.")]
        [SerializeField] private float despawnFade = 0.45f;

        [Tooltip("Never disappear. Default OFF. Set from Rubbish Spawner.\n\n" +
                 "Spilled rubbish stays on the street permanently. Settled pieces sleep, " +
                 "so the cost is low, but it accumulates across a whole route.")]
        [SerializeField] private bool keepForever;

        private Rigidbody _rb;
        private Collider[] _colliders;
        private Vector3 _stowedScale;
        private Coroutine _despawn;

        /// <summary>True while parked inside a bin and not simulated.</summary>
        public bool IsStowed { get; private set; } = true;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();

            // Children included, so a prefab that puts its collider on a child mesh - or
            // uses several - still stows and wakes correctly.
            _colliders = GetComponentsInChildren<Collider>(true);
            _stowedScale = transform.localScale;

            if (_colliders.Length == 0)
                Debug.LogWarning($"[TrashPiece] '{name}' has no collider. It'll fall " +
                                 "straight through the world once tipped out.", this);

            // Discrete, not continuous. Continuous detection on dozens of small fast
            // bodies is a real cost, and a piece of rubbish tunnelling through the floor
            // for one frame is invisible.
            _rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
            _rb.interpolation = RigidbodyInterpolation.None;

            Stow();
        }

        /// <summary>
        /// Pushes the despawn timing down from RubbishSpawner.
        ///
        /// Pieces are generated at runtime, so their own serialized fields can never be
        /// edited by hand - the values have to come from the component that made them.
        /// </summary>
        public void Configure(float delay, float fade, bool never)
        {
            despawnDelay = delay;
            despawnFade = fade;
            keepForever = never;

            // Re-captured here, not just in Awake. A piece spawned from a prefab is
            // scaled AFTER it exists, so the size caught during Awake is the prefab's,
            // not this piece's - and Stow and the despawn shrink would both snap it back
            // to the wrong size. Configure is always called once the scale is final.
            _stowedScale = transform.localScale;
        }

        private void SetCollidersEnabled(bool value)
        {
            if (_colliders == null) return;

            foreach (Collider c in _colliders)
            {
                if (c != null) c.enabled = value;
            }
        }

        /// <summary>Park it: kinematic, no collider, no simulation cost.</summary>
        public void Stow()
        {
            IsStowed = true;

            if (_despawn != null)
            {
                StopCoroutine(_despawn);
                _despawn = null;
            }

            _rb.isKinematic = true;
            SetCollidersEnabled(false);

            transform.localScale = _stowedScale;
            if (!gameObject.activeSelf) gameObject.SetActive(true);
        }

        /// <summary>
        /// Cut it loose with an impulse. Unparented first, or it would inherit the bin's
        /// scale and transform and tumble strangely as the bin moves.
        /// </summary>
        public void Release(Vector3 impulse, float torqueScale)
        {
            if (!IsStowed) return;
            IsStowed = false;

            transform.SetParent(null, true);

            SetCollidersEnabled(true);
            _rb.isKinematic = false;
            _rb.WakeUp();

            _rb.AddForce(impulse, ForceMode.Impulse);

            if (torqueScale > 0f)
                _rb.AddTorque(UnityEngine.Random.insideUnitSphere * torqueScale, ForceMode.Impulse);

            if (!keepForever)
                _despawn = StartCoroutine(DespawnRoutine());
        }

        private IEnumerator DespawnRoutine()
        {
            yield return new WaitForSeconds(despawnDelay);

            // Stop simulating before shrinking - a shrinking collider makes the solver
            // do pointless work and can pop neighbours apart.
            _rb.isKinematic = true;
            SetCollidersEnabled(false);

            float elapsed = 0f;
            while (elapsed < despawnFade)
            {
                elapsed += Time.deltaTime;
                transform.localScale = Vector3.Lerp(_stowedScale, Vector3.zero, elapsed / despawnFade);
                yield return null;
            }

            _despawn = null;
            gameObject.SetActive(false);   // deactivated, not destroyed - RubbishSpawner reuses it
        }
    }
}
