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
        [Tooltip("Default movement speed in metres per second. Default 4.5.\n\n" +
                 "Higher = brisker, arcade-like. Lower = heavier, more deliberate.\n" +
                 "For reference: real walking is about 1.4, jogging about 3.")]
        [SerializeField] private float walkSpeed = 4.5f;

        [Tooltip("Speed while holding Sprint. Default 7.5.\n\n" +
                 "Keep it around 1.5-2x walk speed. Much more and the street feels tiny; " +
                 "much less and sprinting isn't worth pressing.")]
        [SerializeField] private float runSpeed = 7.5f;

        [Tooltip("How fast the player reaches target speed, in m/s per second. Default 50.\n\n" +
                 "This is the snappiness dial, and the one most worth playing with.\n" +
                 "Higher (80+) = near-instant, twitchy, very arcade.\n" +
                 "Lower (20) = heavy and slidey, takes a moment to get going or stop.\n\n" +
                 "It also doubles as slope-stick: it's what stops the frictionless capsule " +
                 "sliding down ramps when you stand still.")]
        [SerializeField] private float acceleration = 50f;

        [Tooltip("Fraction of acceleration you keep while airborne. Default 0.35.\n\n" +
                 "0 = no steering mid-jump, fully committed to your take-off direction.\n" +
                 "1 = full control in the air, floaty and unrealistic.\n" +
                 "0.3-0.4 is the usual sweet spot.")]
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
        [Tooltip("Which way the body faces. CameraModeController overwrites this at " +
                 "runtime when you toggle perspective, so editing it here only affects " +
                 "the first frame.\n\n" +
                 "FaceMovementDirection = third person: body turns toward where you're going.\n" +
                 "FaceCamera = first person: body locks to the camera, movement becomes strafe-style.")]
        [SerializeField] private TurnModes turnMode = TurnModes.FaceMovementDirection;

        [Tooltip("How quickly the body swings to face its movement direction, third " +
                 "person only. Default 14.\n\n" +
                 "Higher = sharper, more responsive turns.\n" +
                 "Lower = wide, drifting turns like a heavy character.\n" +
                 "Below about 6 it starts to look like the body is on ice.")]
        [SerializeField] private float turnSharpness = 14f;

        [Tooltip("How tightly the body tracks the camera in first person. Default 40.\n\n" +
                 "Wants to be high. Any visible lag between looking and the body following " +
                 "reads as broken in first person, because your movement direction stops " +
                 "matching your view.\n" +
                 "Below about 20 you'll feel it fighting you.")]
        [SerializeField] private float firstPersonTurnSharpness = 40f;

        [Header("Jump")]
        [Tooltip("Peak jump height in metres. Default 1.3.\n\n" +
                 "This is real height, not an arbitrary force: the launch velocity is " +
                 "calculated from it. That means changing Extra Gravity below will NOT " +
                 "break your jump height, which is the usual trap.")]
        [SerializeField] private float jumpHeight = 1.3f;

        [Tooltip("Extra gravity on top of Unity's -9.81. Default 22.\n\n" +
                 "This is the floatiness dial.\n" +
                 "Higher = faster fall, snappier and more arcade.\n" +
                 "Lower = hangs in the air, moon-like.\n" +
                 "Set to 0 for real-world gravity, which feels sluggish in a game.")]
        [SerializeField] private float extraGravity = 22f;

        [Tooltip("Grace period after walking off a ledge where a jump still works, in " +
                 "seconds. Default 0.12.\n\n" +
                 "Players consistently press jump slightly too late. This forgives that, " +
                 "and they never notice it exists - they just think the controls feel good.\n" +
                 "Above ~0.25 it starts to look like jumping off thin air.")]
        [SerializeField] private float coyoteTime = 0.12f;

        [Tooltip("How early a jump press is remembered before you land, in seconds. " +
                 "Default 0.12.\n\n" +
                 "The mirror of Coyote Time: forgives pressing jump slightly too early " +
                 "while still falling, instead of swallowing the input.")]
        [SerializeField] private float jumpBufferTime = 0.12f;

        [Header("Ground Check")]
        [Tooltip("Which layers count as ground.\n\n" +
                 "Should exclude the Player layer. The code also filters out the player's " +
                 "own collider as a backstop, because a self-detecting ground check reports " +
                 "permanently grounded and gives you infinite jumps.")]
        [SerializeField] private LayerMask groundLayers = ~0;

        [Tooltip("Radius of the ground-check sphere at the feet. Default 0.3.\n\n" +
                 "Keep it slightly SMALLER than the capsule radius (0.32), or you'll " +
                 "register as grounded while merely brushing a wall - and be able to jump " +
                 "up it. Select the Player while playing to see this sphere: green when " +
                 "grounded, red when airborne.")]
        [SerializeField] private float groundCheckRadius = 0.3f;

        [Tooltip("Height above the capsule base to centre the ground-check sphere. " +
                 "Default 0.2.\n\n" +
                 "With radius 0.3 this reaches 0.1 below the feet - the tolerance that lets " +
                 "you stay grounded over small bumps and stair edges.\n" +
                 "Raise it and you'll detect ground you aren't touching; lower it and you'll " +
                 "flicker airborne on rough surfaces.")]
        [SerializeField] private float groundCheckHeight = 0.2f;

        [Header("References")]
        [Tooltip("The transform movement is relative to. Leave EMPTY and it finds " +
                 "Camera.main automatically, which is what you want.\n\n" +
                 "Only set this by hand if you deliberately want movement relative to " +
                 "something other than the active camera.")]
        [SerializeField] private Transform cameraTransform;

        [Tooltip("Zero-friction physics material for the capsule. Leave EMPTY - one is " +
                 "created automatically at startup.\n\n" +
                 "Without zero friction the capsule grabs onto walls and refuses to slide " +
                 "along them, which feels like getting stuck on nothing.")]
        [SerializeField] private PhysicsMaterial frictionlessMaterial;

        [Header("Debug")]
        [Tooltip("Draws the ground-check sphere in the Scene view when the Player is " +
                 "selected. Green = grounded, red = airborne.\n\n" +
                 "The fastest way to diagnose 'why can't I jump' or 'why can I jump forever'.")]
        [SerializeField] private bool drawGroundCheckGizmo = true;

        private Rigidbody _rb;
        private CapsuleCollider _capsule;
        private PlayerInputHandler _input;

        // Reused so the ground check never allocates.
        private readonly Collider[] _groundHits = new Collider[8];

        private bool _isGrounded;

        // What we're standing on, when it's a physics body rather than the world.
        private Rigidbody _groundBody;
        private float _lastGroundedTime = float.NegativeInfinity;

        /// <summary>True while the ground-check sphere is overlapping ground geometry.</summary>
        public bool IsGrounded => _isGrounded;

        /// <summary>
        /// Scales walk and run speed. PlayerCarry drops this while a bin is held so
        /// hauling costs you something. The motor deliberately doesn't know what a bin
        /// is - it just multiplies.
        /// </summary>
        public float SpeedMultiplier { get; set; } = 1f;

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
            _groundBody = null;

            for (int i = 0; i < count; i++)
            {
                Collider hit = _groundHits[i];
                if (hit == null) continue;

                // Ignore our own capsule. A plain CheckSphere would detect it and
                // report permanently grounded (= infinite jumps) whenever the
                // Player layer is missing from the project.
                if (hit.attachedRigidbody == _rb) continue;

                _isGrounded = true;

                // Remember what we're standing ON, not just that we're standing.
                // Null for static geometry, which is the common case.
                _groundBody = hit.attachedRigidbody;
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

            float targetSpeed = (_input.SprintHeld ? runSpeed : walkSpeed) * SpeedMultiplier;

            // Movement is relative to whatever we're standing on.
            //
            // Without this, the clamp below drags horizontal velocity toward a WORLD
            // target - so standing still on a moving truck means being pulled to world
            // zero, and you slide off the back while appearing to stand perfectly still.
            //
            // GetPointVelocity rather than linearVelocity, because it includes the
            // rotational component: standing near the edge of a TURNING truck, your
            // patch of floor is moving faster than the truck's centre is.
            Vector3 groundVelocity = GetGroundVelocity();

            Vector3 targetVelocity = groundVelocity + wishDirection * targetSpeed;

            Vector3 currentVelocity = _rb.linearVelocity;
            Vector3 currentFlat = new Vector3(currentVelocity.x, 0f, currentVelocity.z);

            // Clamping the velocity delta gives constant acceleration regardless of
            // how far we are from target speed. Feels much more controlled than AddForce.
            float maxDelta = acceleration * (_isGrounded ? 1f : airControl) * Time.fixedDeltaTime;
            Vector3 velocityChange = Vector3.ClampMagnitude(targetVelocity - currentFlat, maxDelta);

            _rb.AddForce(velocityChange, ForceMode.VelocityChange);

            UpdateBodyRotation(wishDirection);
        }

        /// <summary>
        /// Horizontal velocity of the surface underfoot. Zero on static geometry.
        ///
        /// Only applies while grounded - stepping off a moving truck should leave you
        /// carrying your own momentum through the air, not still matching the truck.
        /// </summary>
        private Vector3 GetGroundVelocity()
        {
            if (!_isGrounded || _groundBody == null) return Vector3.zero;

            // A kinematic platform still reports point velocity if it's moved with
            // MovePosition, so kinematic bodies are deliberately not excluded.
            Vector3 velocity = _groundBody.GetPointVelocity(transform.position);
            velocity.y = 0f;   // vertical is gravity and jumping's business
            return velocity;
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
