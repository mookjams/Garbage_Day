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
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(BoxCollider))]
    public class TrashPiece : MonoBehaviour
    {
        [Tooltip("Seconds after release before it starts disappearing. Default 2.\n\n" +
                 "OVERWRITTEN at spawn by the matching field on Bin Contents. Pieces are " +
                 "created at runtime, so this one is unreachable in the Inspector - tune " +
                 "it on the TrashHolder instead.")]
        [SerializeField] private float despawnDelay = 2f;

        [Tooltip("Seconds spent shrinking away. Default 0.45.\n\n" +
                 "Also overwritten at spawn by Bin Contents. Shrinking rather than " +
                 "vanishing - a piece that pops out of existence reads as a bug, one that " +
                 "shrinks reads as intentional.")]
        [SerializeField] private float despawnFade = 0.45f;

        [Tooltip("Never disappear. Default OFF. Set from Bin Contents.\n\n" +
                 "Spilled rubbish stays on the street permanently. Settled pieces sleep, " +
                 "so the cost is low, but it accumulates across a whole route.")]
        [SerializeField] private bool keepForever;

        private Rigidbody _rb;
        private BoxCollider _collider;
        private Vector3 _stowedScale;
        private Coroutine _despawn;

        /// <summary>True while parked inside a bin and not simulated.</summary>
        public bool IsStowed { get; private set; } = true;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _collider = GetComponent<BoxCollider>();
            _stowedScale = transform.localScale;

            // Discrete, not continuous. Continuous detection on dozens of small fast
            // bodies is a real cost, and a piece of rubbish tunnelling through the floor
            // for one frame is invisible.
            _rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
            _rb.interpolation = RigidbodyInterpolation.None;

            Stow();
        }

        /// <summary>
        /// Pushes the despawn timing down from BinContents.
        ///
        /// Pieces are generated at runtime, so their own serialized fields can never be
        /// edited by hand - the values have to come from the component that made them.
        /// </summary>
        public void Configure(float delay, float fade, bool never)
        {
            despawnDelay = delay;
            despawnFade = fade;
            keepForever = never;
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
            _collider.enabled = false;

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

            _collider.enabled = true;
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
            _collider.enabled = false;

            float elapsed = 0f;
            while (elapsed < despawnFade)
            {
                elapsed += Time.deltaTime;
                transform.localScale = Vector3.Lerp(_stowedScale, Vector3.zero, elapsed / despawnFade);
                yield return null;
            }

            _despawn = null;
            gameObject.SetActive(false);   // deactivated, not destroyed - BinContents reuses it
        }
    }
}
