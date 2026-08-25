using UnityEngine;

namespace GarbageDay.Bins
{
    /// <summary>
    /// Swings the bin lid open when it's tipped, and shuts it again afterwards.
    ///
    /// Rotates a pivot placed at the lid's hinge edge, not the lid mesh itself - a cube's
    /// pivot is its centre, so rotating the mesh directly makes the lid spin about its
    /// middle and pass straight through the bin.
    ///
    /// Purely cosmetic and deliberately collider-free. A moving lid collider would swat
    /// the rubbish it's supposed to be letting out.
    /// </summary>
    public class BinLid : MonoBehaviour
    {
        [Header("Setup")]
        [Tooltip("The bin this lid belongs to. Auto-assigned from the parents.")]
        [SerializeField] private GarbageBin bin;

        [Tooltip("The hinge pivot to rotate. Auto-assigned to this object.\n\n" +
                 "Must sit at the lid's BACK EDGE. If the lid appears to rotate about its " +
                 "centre and clip through the bin, this is pointing at the wrong object.")]
        [SerializeField] private Transform pivot;

        [Header("Motion")]
        [Tooltip("Degrees the lid swings open. Default -105.\n\n" +
                 "Past 90 so it falls back against the bin's rear rather than balancing " +
                 "upright, which reads as a lid held open by hand.")]
        [SerializeField] private float openAngle = -105f;

        [Tooltip("Degrees per second while opening. Default 520.\n\n" +
                 "Fast - the lid should be out of the way before the rubbish arrives, or " +
                 "it looks like the trash phases through it.")]
        [SerializeField] private float openSpeed = 520f;

        [Tooltip("Degrees per second while closing. Default 180.\n\n" +
                 "Deliberately slower than opening. A lid that snaps shut looks " +
                 "spring-loaded; one that falls shut looks heavy.")]
        [SerializeField] private float closeSpeed = 180f;

        [Tooltip("Seconds held open before closing. Default 1.4.\n\n" +
                 "Must outlast the rubbish leaving (about 0.25s of stagger plus fall " +
                 "time) or the lid shuts on trash still on its way out.")]
        [SerializeField] private float holdOpenTime = 1.4f;

        private float _targetAngle;
        private float _currentAngle;
        private float _closeAtTime = -1f;

        private void Awake()
        {
            if (bin == null) bin = GetComponentInParent<GarbageBin>();
            if (pivot == null) pivot = transform;

            _currentAngle = 0f;
            _targetAngle = 0f;
            Apply();
        }

        private void OnEnable()
        {
            if (bin == null) return;
            bin.Delivered += HandleEmptied;
            bin.Restored += HandleRefilled;
            bin.Spilled += HandleKnockedOver;
        }

        private void OnDisable()
        {
            if (bin == null) return;
            bin.Delivered -= HandleEmptied;
            bin.Restored -= HandleRefilled;
            bin.Spilled -= HandleKnockedOver;
        }

        private void Update()
        {
            // A bin lying on its side keeps its lid hanging open until someone stands it
            // back up. Timing it out would look like the lid closing itself against
            // gravity.
            if (bin != null && bin.IsKnockedOver)
            {
                _targetAngle = openAngle;
                _closeAtTime = -1f;
            }
            else if (_closeAtTime > 0f && Time.time >= _closeAtTime)
            {
                _targetAngle = 0f;
                _closeAtTime = -1f;
            }

            if (Mathf.Approximately(_currentAngle, _targetAngle)) return;

            float speed = Mathf.Abs(_targetAngle) > Mathf.Abs(_currentAngle) ? openSpeed : closeSpeed;
            _currentAngle = Mathf.MoveTowards(_currentAngle, _targetAngle, speed * Time.deltaTime);
            Apply();
        }

        private void Apply()
        {
            if (pivot != null) pivot.localRotation = Quaternion.Euler(_currentAngle, 0f, 0f);
        }

        private void HandleEmptied(Collect.Collectable _)
        {
            _targetAngle = openAngle;
            _closeAtTime = Time.time + holdOpenTime;
        }

        private void HandleKnockedOver(Collect.Collectable _)
        {
            // No close timer - Update holds it open for as long as the bin is down.
            _targetAngle = openAngle;
            _closeAtTime = -1f;
        }

        private void HandleRefilled(Collect.Collectable _)
        {
            _targetAngle = 0f;
            _closeAtTime = -1f;
        }
    }
}
