using UnityEngine;

namespace GarbageDay.Player
{
    /// <summary>
    /// Rigidbody-based third-person movement.
    ///
    /// Why Rigidbody and not CharacterController: players will drag physics bins,
    /// jostle each other, and ride a moving truck. All three need the player to be
    /// a real participant in the physics simulation.
    ///
    /// The cost of that choice is that a naive Rigidbody character feels floaty and
    /// sticks to walls. Three things fix it, and they are all handled here:
    ///   1. Rotation is frozen so the capsule can never tip over.
    ///   2. A zero-friction physics material stops the capsule catching on geometry.
    ///   3. Movement is applied as a clamped velocity change, not a raw force, so
    ///      the player accelerates predictably instead of sliding like it is on ice.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(CapsuleCollider))]
    [RequireComponent(typeof(PlayerInputHandler))]
    public class PlayerMotor : MonoBehaviour
    {
        [Header("Speed")]
        [SerializeField] private float walkSpeed = 4.5f;
        [SerializeField] private float runSpeed = 7.5f;

        [Tooltip("How fast the player reaches target speed, in m/s per second. " +
                 "Higher = snappier and more arcade. Lower = heavier.")]
        [SerializeField] private float acceleration = 50f;

        [Tooltip("Multiplier on acceleration while airborne. 0 = no air control, 1 = full.")]
        [Range(0f, 1f)]
        [SerializeField] private float airControl = 0.35f;

        /// <summary>
        /// How the body decides which way to face.
        /// Declared before the [Header] below on purpose - [Header] is only legal on
        /// fields, so an attribute sitting directly above a type declaration is a
        /// compile error (CS0592), not a warning.
        /// </summary>
        public enum TurnModes
        {
            /// <summary>Third-person: body turns to face where it is moving.</summary>
            FaceMovementDirection,

            /// <summary>First-person: body always faces the camera, so movement becomes strafe-style.</summary>
            FaceCamera
        }

        [Header("Turning")]
        [Tooltip("FaceMovementDirection for third person, FaceCamera for first person. " +
                 "CameraModeController drives this at runtime.")]
        [SerializeField] private TurnModes turnMode = TurnModes.FaceMovementDirection;

        [Tooltip("How quickly the body swings around to face the movement direction (third person).")]
        [SerializeField] private float turnSharpness = 14f;

        [Tooltip("How tightly the body tracks the camera in first person. Wants to be high - " +
                 "any lag between looking and the body following reads as broken in first person.")]
        [SerializeField] private float firstPersonTurnSharpness = 40f;

        [Header("Jump")]
        [Tooltip("Peak jump height in metres. Jump velocity is derived from this.")]
        [SerializeField] private float jumpHeight = 1.3f;

        [Tooltip("Gravity added on top of Physics.gravity. Makes the jump arc snappier " +
                 "than real-world gravity, which feels sluggish in a game.")]
        [SerializeField] private float extraGravity = 22f;

        [Tooltip("Grace period after walking off a ledge during which a jump still works.")]
        [SerializeField] private float coyoteTime = 0.12f;

        [Tooltip("How early a jump press is remembered before landing.")]
        [SerializeField] private float jumpBufferTime = 0.12f;

        [Header("Ground Check")]
        [Tooltip("Which layers count as ground. Must NOT include the Player layer.")]
        [SerializeField] private LayerMask groundLayers = ~0;

        [SerializeField] private float groundCheckRadius = 0.3f;

        [Tooltip("Height above the capsule base to centre the ground-check sphere.")]
        [SerializeField] private float groundCheckHeight = 0.2f;

        [Header("References")]
        [Tooltip("Leave empty to use Camera.main. Movement is relative to this transform.")]
        [SerializeField] private Transform cameraTransform;

        [Tooltip("Optional. Leave empty and a zero-friction material is created automatically.")]
        [SerializeField] private PhysicsMaterial frictionlessMaterial;

        [Header("Debug")]
        [SerializeField] private bool drawGroundCheckGizmo = true;

        private Rigidbody _rb;
        private CapsuleCollider _capsule;
        private PlayerInputHandler _input;

        // Reused so the ground check never allocates.
        private readonly Collider[] _groundHits = new Collider[8];

        private bool _isGrounded;
        private float _lastGroundedTime = float.NegativeInfinity;

        /// <summary>True while the ground-check sphere is overlapping ground geometry.</summary>
        public bool IsGrounded => _isGrounded;

        /// <summary>
        /// Swapped at runtime by CameraModeController when the player toggles perspective.
        /// </summary>
        public TurnModes TurnMode
        {
            get => turnMode;
            set => turnMode = value;
        }

        /// <summary>Horizontal speed in m/s. Useful later for driving an animator.</summary>
        public float HorizontalSpeed
        {
            get
            {
                Vector3 v = _rb.linearVelocity;
                v.y = 0f;
                return v.magnitude;
            }
        }

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _capsule = GetComponent<CapsuleCollider>();
            _input = GetComponent<PlayerInputHandler>();

            // A character capsule must never tip over, and interpolation stops the
            // visual jitter you get from rendering a physics body at fixed timestep.
            _rb.freezeRotation = true;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            if (frictionlessMaterial == null)
            {
                // Without this the capsule grabs onto walls and refuses to slide along them.
                frictionlessMaterial = new PhysicsMaterial("Player_Frictionless")
                {
                    dynamicFriction = 0f,
                    staticFriction = 0f,
                    bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    bounceCombine = PhysicsMaterialCombine.Minimum
                };
            }
            _capsule.material = frictionlessMaterial;

            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }
        }

        private void FixedUpdate()
        {
            UpdateGrounded();
            ApplyMovement();
            ApplyExtraGravity();
            TryJump();
        }

        private void UpdateGrounded()
        {
            Vector3 sphereCentre = transform.position + Vector3.up * groundCheckHeight;

            int count = Physics.OverlapSphereNonAlloc(
                sphereCentre,
                groundCheckRadius,
                _groundHits,
                groundLayers,
                QueryTriggerInteraction.Ignore);

            _isGrounded = false;
            for (int i = 0; i < count; i++)
            {
                Collider hit = _groundHits[i];
                if (hit == null) continue;

                // Ignore our own capsule. A plain CheckSphere would detect it and
                // report permanently grounded (= infinite jumps) whenever the
                // Player layer is missing from the project.
                if (hit.attachedRigidbody == _rb) continue;

                _isGrounded = true;
                break;
            }

            if (_isGrounded)
            {
                _lastGroundedTime = Time.time;
            }
        }

        private void ApplyMovement()
        {
            Vector3 wishDirection = GetCameraRelativeInput();

            float targetSpeed = _input.SprintHeld ? runSpeed : walkSpeed;
            Vector3 targetVelocity = wishDirection * targetSpeed;

            Vector3 currentVelocity = _rb.linearVelocity;
            Vector3 currentFlat = new Vector3(currentVelocity.x, 0f, currentVelocity.z);

            // Clamping the velocity delta gives constant acceleration regardless of
            // how far we are from target speed. Feels much more controlled than AddForce.
            float maxDelta = acceleration * (_isGrounded ? 1f : airControl) * Time.fixedDeltaTime;
            Vector3 velocityChange = Vector3.ClampMagnitude(targetVelocity - currentFlat, maxDelta);

            _rb.AddForce(velocityChange, ForceMode.VelocityChange);

            UpdateBodyRotation(wishDirection);
        }

        private Vector3 GetCameraRelativeInput()
        {
            Vector2 move = _input.Move;
            if (move.sqrMagnitude < 0.0001f) return Vector3.zero;

            Vector3 forward;
            Vector3 right;

            if (cameraTransform != null)
            {
                forward = cameraTransform.forward;
                right = cameraTransform.right;
            }
            else
            {
                forward = Vector3.forward;
                right = Vector3.right;
            }

            // Flatten so looking up or down never changes how fast you walk.
            forward.y = 0f;
            right.y = 0f;
            forward.Normalize();
            right.Normalize();

            Vector3 direction = forward * move.y + right * move.x;

            // Keep analog magnitude for gentle stick pushes, but never exceed 1.
            if (direction.sqrMagnitude > 1f) direction.Normalize();
            return direction;
        }

        private void UpdateBodyRotation(Vector3 wishDirection)
        {
            Vector3 faceDirection;
            float sharpness;

            if (turnMode == TurnModes.FaceCamera)
            {
                // First person: the body follows the camera whether or not you're moving,
                // so that "forward" is always where you're looking and strafing works.
                if (cameraTransform == null) return;

                faceDirection = cameraTransform.forward;
                faceDirection.y = 0f;

                // Looking straight up or down leaves nothing to project onto the ground plane.
                if (faceDirection.sqrMagnitude < 0.0001f) return;

                faceDirection.Normalize();
                sharpness = firstPersonTurnSharpness;
            }
            else
            {
                // Third person: only turn when there's somewhere to turn towards.
                if (wishDirection.sqrMagnitude < 0.0001f) return;

                faceDirection = wishDirection;
                sharpness = turnSharpness;
            }

            Quaternion target = Quaternion.LookRotation(faceDirection, Vector3.up);

            // Exponential smoothing: framerate independent, unlike a plain Slerp with t = speed * dt.
            float t = 1f - Mathf.Exp(-sharpness * Time.fixedDeltaTime);
            _rb.MoveRotation(Quaternion.Slerp(_rb.rotation, target, t));
        }

        private void ApplyExtraGravity()
        {
            // ForceMode.Acceleration ignores mass, so this stays consistent if the
            // player's mass changes later (e.g. carrying a heavy bin).
            _rb.AddForce(Vector3.down * extraGravity, ForceMode.Acceleration);
        }

        private void TryJump()
        {
            bool hasBufferedJump = Time.time - _input.LastJumpPressTime <= jumpBufferTime;
            bool withinCoyoteTime = Time.time - _lastGroundedTime <= coyoteTime;

            if (!hasBufferedJump || !withinCoyoteTime) return;

            // Derive the launch velocity from the height we actually want, using the
            // real effective gravity, so tweaking extraGravity doesn't break jump height.
            float effectiveGravity = Mathf.Abs(Physics.gravity.y) + extraGravity;
            float jumpVelocity = Mathf.Sqrt(2f * effectiveGravity * jumpHeight);

            Vector3 velocity = _rb.linearVelocity;
            velocity.y = jumpVelocity;
            _rb.linearVelocity = velocity;

            _input.ConsumeJump();
            _lastGroundedTime = float.NegativeInfinity; // block a second jump on the same contact
        }

        private void OnDrawGizmosSelected()
        {
            if (!drawGroundCheckGizmo) return;

            Gizmos.color = Application.isPlaying && _isGrounded ? Color.green : Color.red;
            Gizmos.DrawWireSphere(transform.position + Vector3.up * groundCheckHeight, groundCheckRadius);
        }
    }
}
