using UnityEngine;
using UnityEngine.InputSystem;

namespace GarbageDay.Vehicle
{
    /// <summary>
    /// Arcade truck handling. Deliberately NOT a vehicle simulation.
    ///
    /// No WheelColliders, no suspension, no transmission - the design doc asks for
    /// controllability over realism, and WheelColliders bring a whole category of
    /// tuning problems (wheel slip, friction curves, suspension jitter) that would eat
    /// far more time than they'd repay on a truck that mostly drives in a straight line
    /// down one street.
    ///
    /// Instead there are four forces, all applied as acceleration so they're independent
    /// of the truck's mass:
    ///   1. Engine   - pushes along forward, capped at a top speed
    ///   2. Brake    - opposes current motion
    ///   3. Grip     - cancels sideways velocity, which is what stops a box sliding
    ///                 around corners like it's on ice
    ///   4. Rolling resistance - slows it when you're off the throttle
    ///
    /// Steering rotates the body directly rather than applying torque, scaled by speed so
    /// the truck can't pirouette on the spot. That single detail is most of what makes it
    /// read as a vehicle rather than a floating crate.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class TruckController : MonoBehaviour
    {
        [Header("Input")]
        [Tooltip("Assign Assets/InputSystem_Actions.inputactions.\n\n" +
                 "Reuses the Player map's Move action - stick/WASD forward is throttle, " +
                 "sideways is steering. No separate driving bindings to maintain.")]
        [SerializeField] private InputActionAsset inputActions;

        [Tooltip("Drive the truck immediately without needing to get in. Default ON.\n\n" +
                 "Stage 5 scaffolding: enter/exit doesn't exist until Stage 6, so without " +
                 "this there'd be no way to test handling. Turn OFF at Stage 6 - the seat " +
                 "will call SetDriven() instead.")]
        [SerializeField] private bool debugDriveWithoutPlayer = true;

        [Header("Speed")]
        [Tooltip("Top forward speed in m/s. Default 11 (about 40 km/h).\n\n" +
                 "Higher = covers the street faster but overshoots houses.\n" +
                 "Lower = tedious between stops.\n" +
                 "Bear in mind houses are 8m apart, so 11 m/s crosses a frontage in " +
                 "under a second.")]
        [SerializeField] private float maxSpeed = 11f;

        [Tooltip("Top reverse speed in m/s. Default 4.\n\n" +
                 "Deliberately much slower than forward. Reversing a truck should feel " +
                 "careful - it's also how you recover from overshooting a house.")]
        [SerializeField] private float maxReverseSpeed = 4f;

        [Tooltip("How hard the engine pulls, in m/s squared. Default 6.\n\n" +
                 "This is the weight dial. Low values give that laden-truck feel of " +
                 "taking a moment to get going.\n" +
                 "Higher (15+) = sprightly and car-like, undercuts the sense of mass.\n" +
                 "At 6 the truck reaches top speed in roughly two seconds.")]
        [SerializeField] private float enginePower = 6f;

        [Tooltip("Braking deceleration in m/s squared. Default 9.\n\n" +
                 "Higher = stops on a dime, forgiving but weightless.\n" +
                 "Lower (4) = long stopping distances, so you plan your approach.\n" +
                 "Kept above Engine Power so stopping is always more decisive than starting.")]
        [SerializeField] private float brakeDeceleration = 9f;

        [Tooltip("Passive slowdown when off the throttle, in m/s squared. Default 1.8.\n\n" +
                 "Higher = coasts to a halt quickly, feels draggy.\n" +
                 "Lower (0.5) = rolls on forever, and you'll be braking constantly.")]
        [SerializeField] private float rollingResistance = 1.8f;

        [Header("Steering")]
        [Tooltip("Maximum turn rate in degrees per second. Default 55.\n\n" +
                 "At top speed this gives roughly an 11m turning radius - wide, like a " +
                 "real truck.\n" +
                 "Higher = tighter, more car-like.\n" +
                 "Lower = ponderous; below ~30 a U-turn won't fit on the street.")]
        [SerializeField] private float turnRate = 55f;

        [Tooltip("Speed in m/s at which full steering becomes available. Default 6.\n\n" +
                 "Below this, steering scales down with speed - which is what stops the " +
                 "truck spinning on the spot while stationary, the single biggest giveaway " +
                 "that a vehicle is fake.\n" +
                 "Higher = must build real speed before it turns properly.")]
        [SerializeField] private float steerSpeedReference = 6f;

        [Header("Grip")]
        [Tooltip("How hard sideways velocity is cancelled, in m/s squared per m/s of " +
                 "slide. Default 10.\n\n" +
                 "This is the difference between a truck and a hovering crate.\n" +
                 "Higher (20) = rails, no slide at all.\n" +
                 "Lower (3) = drifts and slews through corners, comedic but hard to park.")]
        [SerializeField] private float gripStrength = 10f;

        [Header("Stability")]
        [Tooltip("Centre of mass in local space. Default (0, -0.9, 0).\n\n" +
                 "Well below the body's centre. A tall box with a centred mass will lift " +
                 "a wheel and roll on a hard turn; dropping the mass low makes rollover " +
                 "effectively impossible without freezing rotation outright.")]
        [SerializeField] private Vector3 centreOfMass = new Vector3(0f, -0.9f, 0f);

        [Tooltip("Truck mass in kilograms. Default 3500.\n\n" +
                 "Driving forces are mass-independent, so this only affects COLLISIONS - " +
                 "how convincingly the truck shoves bins and players out of the way.\n" +
                 "A 22kg bin against 3500kg loses decisively, which is correct.")]
        [SerializeField] private float mass = 3500f;

        [Tooltip("Rotational drag. Default 3.\n\n" +
                 "Settles the body after bumps and stops it wallowing. Raise if the truck " +
                 "keeps rocking after you hit something.")]
        [SerializeField] private float angularDamping = 3f;

        [Tooltip("Zero-friction material for the truck's collider. Leave EMPTY - one is " +
                 "created automatically at startup.\n\n" +
                 "This is essential, not cosmetic. The truck is a box sliding on the road, " +
                 "and Unity's default friction of 0.6 resists at about 5.9 m/s squared - " +
                 "very nearly cancelling the 6 m/s squared the engine produces. With " +
                 "default friction the truck barely creeps.\n\n" +
                 "Real grip is faked in script instead: Grip Strength handles sideways " +
                 "hold, Rolling Resistance handles slowing down. Both need the collider " +
                 "itself to be slippery, or they fight the physics material.")]
        [SerializeField] private PhysicsMaterial frictionlessMaterial;

        [Header("Debug")]
        [Tooltip("Draws the velocity vector and centre of mass while the truck is " +
                 "selected. Default ON.")]
        [SerializeField] private bool drawDebugGizmos = true;

        private Rigidbody _rb;
        private InputAction _moveAction;
        private bool _resolved;

        /// <summary>True while someone is driving. Stage 6's seat will drive this.</summary>
        public bool IsDriven { get; private set; }

        /// <summary>Signed speed along the truck's forward axis, in m/s.</summary>
        public float ForwardSpeed { get; private set; }

        /// <summary>Speed regardless of direction, in m/s.</summary>
        public float Speed => _rb != null ? _rb.linearVelocity.magnitude : 0f;

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _rb.mass = mass;
            _rb.angularDamping = angularDamping;
            _rb.centerOfMass = centreOfMass;
            _rb.interpolation = RigidbodyInterpolation.Interpolate;
            _rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            ApplyFrictionlessMaterial();

            if (inputActions == null)
            {
                Debug.LogError($"[{nameof(TruckController)}] No InputActionAsset assigned on " +
                               $"'{name}'. Drag Assets/InputSystem_Actions.inputactions in.", this);
                return;
            }

            InputActionMap map = inputActions.FindActionMap("Player", true);
            _moveAction = map.FindAction("Move", true);
            _resolved = true;

            IsDriven = debugDriveWithoutPlayer;
        }

        /// <summary>
        /// The truck is a box sliding on the road, not a set of wheels. Unity's default
        /// physics material has 0.6 friction, which resists motion at about
        /// mu * g = 5.9 m/s squared - almost exactly cancelling the engine's 6, so the
        /// truck barely creeps however hard you press.
        ///
        /// Grip is simulated in script instead (ApplyGrip sideways, rolling resistance
        /// forwards), which only works if the collider itself is slippery. Same treatment
        /// the player capsule gets, for the same reason.
        /// </summary>
        private void ApplyFrictionlessMaterial()
        {
            var col = GetComponent<Collider>();
            if (col == null) return;

            if (frictionlessMaterial == null)
            {
                frictionlessMaterial = new PhysicsMaterial("Truck_Frictionless")
                {
                    dynamicFriction = 0f,
                    staticFriction = 0f,
                    bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    bounceCombine = PhysicsMaterialCombine.Minimum
                };
            }

            col.material = frictionlessMaterial;
        }

        private void OnEnable()
        {
            if (_resolved) _moveAction.Enable();
        }

        private void OnDisable()
        {
            // Not disabled: the player's own handler shares this action, and killing it
            // here would leave them unable to walk after getting out.
            IsDriven = false;
        }

        /// <summary>Called by the driver seat at Stage 6.</summary>
        public void SetDriven(bool driven)
        {
            IsDriven = driven;
        }

        private void FixedUpdate()
        {
            ForwardSpeed = Vector3.Dot(_rb.linearVelocity, transform.forward);

            Vector2 input = (_resolved && IsDriven) ? _moveAction.ReadValue<Vector2>() : Vector2.zero;

            ApplyDrive(input.y);
            ApplySteering(input.x);
            ApplyGrip();
        }

        private void ApplyDrive(float throttle)
        {
            // Pressing back while rolling forward means BRAKE, not instant reverse.
            // Without this distinction the truck lurches into reverse mid-roll, which
            // feels broken and makes parking miserable.
            bool braking = throttle < -0.05f && ForwardSpeed > 0.5f;

            if (braking)
            {
                float decel = Mathf.Min(brakeDeceleration, Mathf.Abs(ForwardSpeed) / Time.fixedDeltaTime);
                _rb.AddForce(-transform.forward * decel, ForceMode.Acceleration);
                return;
            }

            if (Mathf.Abs(throttle) > 0.05f)
            {
                // Don't keep pushing past the speed cap in the direction of travel.
                float limit = throttle > 0f ? maxSpeed : maxReverseSpeed;
                bool atLimit = throttle > 0f ? ForwardSpeed >= limit : ForwardSpeed <= -limit;

                if (!atLimit)
                    _rb.AddForce(transform.forward * (throttle * enginePower), ForceMode.Acceleration);

                return;
            }

            // Coasting. Clamped so it decelerates to a stop rather than reversing through
            // zero on the last step.
            if (Mathf.Abs(ForwardSpeed) > 0.01f)
            {
                float decel = Mathf.Min(rollingResistance, Mathf.Abs(ForwardSpeed) / Time.fixedDeltaTime);
                _rb.AddForce(-transform.forward * (Mathf.Sign(ForwardSpeed) * decel), ForceMode.Acceleration);
            }
        }

        private void ApplySteering(float steer)
        {
            if (Mathf.Abs(steer) < 0.01f) return;

            // Steering authority scales with speed. A parked truck turning on the spot is
            // the clearest possible tell that a vehicle isn't real.
            float speedFactor = Mathf.Clamp01(Mathf.Abs(ForwardSpeed) / steerSpeedReference);
            if (speedFactor < 0.01f) return;

            // Reversing inverts the steering, exactly as a real vehicle does.
            float direction = Mathf.Sign(ForwardSpeed);

            float yaw = steer * turnRate * speedFactor * direction * Time.fixedDeltaTime;
            _rb.MoveRotation(_rb.rotation * Quaternion.Euler(0f, yaw, 0f));
        }

        private void ApplyGrip()
        {
            // Cancel sideways velocity. Without this the truck keeps its momentum through
            // a turn and slides outward like a curling stone - it steers but never
            // actually changes direction.
            Vector3 right = transform.right;
            float lateralSpeed = Vector3.Dot(_rb.linearVelocity, right);

            _rb.AddForce(-right * (lateralSpeed * gripStrength), ForceMode.Acceleration);
        }

        private void OnDrawGizmosSelected()
        {
            if (!drawDebugGizmos) return;

            Gizmos.color = Color.magenta;
            Gizmos.DrawWireSphere(transform.TransformPoint(centreOfMass), 0.35f);

            if (Application.isPlaying && _rb != null)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawLine(transform.position, transform.position + _rb.linearVelocity);
            }
        }
    }
}
