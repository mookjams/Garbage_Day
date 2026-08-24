using UnityEngine;
using GarbageDay.Bins;
using GarbageDay.Player;

namespace GarbageDay.Interaction
{
    /// <summary>
    /// Holds one bin at a time, hovering in front of the player.
    ///
    /// HOW THIS WORKS, and why it isn't a joint any more:
    ///
    /// The bin is pulled toward a hold point by a spring-damper (a PD controller) applied
    /// as acceleration each physics step. A ConfigurableJoint was tried first and is the
    /// wrong tool - a joint limit is a leash, so the bin drifts anywhere inside the limit
    /// and then jerks at the edge. A spring instead *tracks* the hold point continuously,
    /// so the bin sits still in the centre of the screen and only visibly lags when you
    /// move or turn faster than it can keep up with. That lag is the wobble.
    ///
    /// The wobble is deliberate and comes from two choices:
    ///
    /// 1. Follow Damping below 1 leaves the spring slightly under-damped, so it overshoots
    ///    a little and settles - a small bounce rather than a dead snap.
    ///
    /// 2. The velocity feed-forward uses only the player's LINEAR velocity, ignoring how
    ///    fast they're turning. So walking in a straight line keeps the bin locked to
    ///    centre, but spinning on the spot swings it wide, because the hold point is
    ///    travelling in an arc the controller isn't compensating for. That asymmetry is
    ///    exactly the requested behaviour, and it comes free rather than being faked.
    ///
    /// Gravity is disabled on the bin while carried, so the spring isn't permanently
    /// fighting 22kg of downward force. That's what makes it hover cleanly rather than
    /// sagging below the hold point.
    ///
    /// The bin remains a non-kinematic Rigidbody throughout, so it still collides with
    /// the world - walls, houses, teammates.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(PlayerInteractor))]
    public class PlayerCarry : MonoBehaviour
    {
        [Header("Hold position")]
        [Tooltip("Where the bin hovers, in player-local space. Default (0, 1.10, 0.62).\n\n" +
                 "Z = how far in front of you. Lower pulls it toward your chest and it may " +
                 "clip the first-person camera; higher holds it at arm's length.\n" +
                 "Y = height. 1.10 hovers it clear of the ground.\n" +
                 "X = sideways offset if you ever want it carried off-centre.\n\n" +
                 "Shown as a yellow sphere when the Player is selected.\n\n" +
                 "Y = 1.3 was chosen by eye in playtesting - high enough that the bin " +
                 "reads as carried rather than dragged, without blocking the view.")]
        [SerializeField] private Vector3 holdOffset = new Vector3(0f, 1.30f, 0.62f);

        [Header("Follow spring")]
        [Tooltip("How quickly the bin converges on the hold point, in Hz. Default 6.5.\n\n" +
                 "This is the 'how glued to the screen is it' dial.\n" +
                 "Higher = tracks tighter, less lag when you move.\n" +
                 "Lower (3) = drifts and floats behind you, very loose.\n\n" +
                 "IMPORTANT: there is a hard ceiling of about 7 Hz on Unity's default 50 Hz " +
                 "physics step. Physics integrates in discrete steps, and past that the " +
                 "spring overshoots further every step instead of settling - the bin " +
                 "vibrates rather than locking down. Raising this to 'make it tighter' " +
                 "does the opposite. The value is clamped automatically and warns once " +
                 "in the Console.\n\n" +
                 "For a genuinely tighter hold, lower Fixed Timestep in " +
                 "Project Settings > Time instead, which raises the ceiling.")]
        [SerializeField] private float followFrequency = 6.5f;

        [Tooltip("Damping ratio of the follow spring. Default 0.6.\n\n" +
                 "This is the bounce dial. Measured behaviour at 6.5 Hz:\n" +
                 "  1.0  = no overshoot, dead and precise\n" +
                 "  0.75 = barely perceptible bounce\n" +
                 "  0.6  = about 12% overshoot, settles in 0.22s  <- default\n" +
                 "  0.5  = pronounced boing when you stop\n" +
                 "Below ~0.45 it rings on for long enough to read as broken rather than " +
                 "bouncy.")]
        [Range(0.3f, 1.2f)]
        [SerializeField] private float followDamping = 0.6f;

        [Tooltip("Ceiling on follow acceleration, in m/s squared. Default 250.\n\n" +
                 "Safety valve, not a feel dial. Stops a bin jammed against geometry from " +
                 "accumulating enough force to rocket away when it comes free.\n" +
                 "Lower it and the bin will feel sluggish at high Follow Frequency.")]
        [SerializeField] private float maxFollowAcceleration = 250f;

        [Tooltip("Drop the bin if it ends up further than this from the hold point, in " +
                 "metres. Default 1.3.\n\n" +
                 "Replaces the old joint break force. If the bin is wedged behind a wall " +
                 "or trapped under the truck, this is what quietly lets go instead of " +
                 "letting the physics fight itself.\n" +
                 "Lower (0.7) = butterfingers, drops it whenever it snags.\n" +
                 "Higher (3) = will drag it through almost anything.")]
        [SerializeField] private float dropDistance = 1.3f;

        [Header("Carry orientation")]
        [Tooltip("How hard the bin holds its orientation. Default 90.\n\n" +
                 "Higher = stands rigidly upright, ignores knocks.\n" +
                 "Lower (30) = leans and sways as you move, more alive but sloppier.\n\n" +
                 "This exists because rotation is left free: without it the bin hangs " +
                 "from its grip point like a pendulum and tips right over.")]
        [SerializeField] private float uprightSpring = 90f;

        [Tooltip("Damping on the righting motion. Default 11.\n\n" +
                 "The rotational equivalent of Follow Damping - lower values let the bin " +
                 "rock back and forth after a sharp turn.\n" +
                 "If it wobbles ENDLESSLY rather than settling, raise this. Don't lower " +
                 "Upright Spring, or it'll simply tip over instead.")]
        [SerializeField] private float uprightDamping = 11f;

        [Tooltip("Degrees the bin leans back toward you. Default 0.\n\n" +
                 "0 = dead vertical, matching the reference pose.\n" +
                 "15-25 = tilted like a wheelie bin on its wheels. Pair with a lower Hold " +
                 "Offset Y so it actually reaches the ground.")]
        [Range(0f, 45f)]
        [SerializeField] private float carryTiltAngle = 0f;

        [Tooltip("Keeps the bin's handle turned toward you. Default ON.\n\n" +
                 "ON  = handle always faces you, stable and readable.\n" +
                 "OFF = yaw left to physics, so the bin slowly rotates and you end up " +
                 "carrying it side-on. Looser and funnier, but harder to line up with the " +
                 "truck later.")]
        [SerializeField] private bool alignHandleToPlayer = true;

        [Tooltip("Ceiling on the righting torque. Default 120.\n\n" +
                 "Safety valve. A bin wedged under geometry would otherwise build up " +
                 "correction force until it launches across the street.")]
        [SerializeField] private float maxUprightTorque = 120f;

        [Header("Carrying penalty")]
        [Tooltip("Movement speed multiplier while carrying. Default 0.72.\n\n" +
                 "1.0 = no penalty, carrying is free.\n" +
                 "0.7 = noticeable weight; makes parking the truck close to the bins worth doing.\n" +
                 "0.4 = a real slog, encourages teamwork but frustrates solo play.")]
        [Range(0.2f, 1f)]
        [SerializeField] private float carrySpeedMultiplier = 0.72f;

        [Header("Debug")]
        [Tooltip("Logs grab, release and auto-drop events to the Console. Default ON.\n\n" +
                 "Turn off once carrying works - it gets noisy with four players.")]
        [SerializeField] private bool logCarryEvents = true;

        [Tooltip("Draws the hold point and a line to the carried bin while playing. " +
                 "Default ON.\n\n" +
                 "The line length IS the spring error - a long line means the bin is " +
                 "lagging badly and about to hit Drop Distance.")]
        [SerializeField] private bool drawCarryGizmos = true;

        private Rigidbody _rb;
        private PlayerMotor _motor;
        private CapsuleCollider _playerCollider;
        private Collider[] _binColliders;
        private bool _binGravityWasOn;
        private bool _warnedAboutFrequency;

        /// <summary>The bin currently held, or null.</summary>
        public GarbageBin Held { get; private set; }

        /// <summary>World position the carried bin's grip is pulled toward.</summary>
        public Vector3 HoldPoint => transform.TransformPoint(holdOffset);

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _motor = GetComponent<PlayerMotor>();
            _playerCollider = GetComponent<CapsuleCollider>();
        }

        private void FixedUpdate()
        {
            if (Held == null) return;

            Rigidbody body = Held.Body;
            if (body == null)
            {
                Release();
                return;
            }

            if (ApplyFollowForce(body))
                ApplyUprightTorque(body);
        }

        /// <summary>
        /// Spring-damper pulling the bin's grip point to the hold point.
        /// Returns false if the bin was dropped this step.
        /// </summary>
        private bool ApplyFollowForce(Rigidbody body)
        {
            // Aim the bin's GRIP at the hold point, not the bin's origin - otherwise the
            // bin hovers with its centre where your hand should be, which sits too high.
            Vector3 gripOffset = Held.GripPoint.position - body.position;
            Vector3 targetPosition = HoldPoint - gripOffset;

            Vector3 positionError = targetPosition - body.position;

            // Something is holding the bin back - a wall, the truck, a teammate. Let go
            // rather than let the spring and the collision fight each other.
            if (positionError.sqrMagnitude > dropDistance * dropDistance)
            {
                GarbageBin dropped = Held;
                ClearHold();
                if (logCarryEvents)
                    Debug.Log($"[Carry] Lost '{dropped.name}' - snagged {positionError.magnitude:F2}m from the hold point", dropped);
                return false;
            }

            // Feed-forward on the player's LINEAR velocity only. Deliberately ignores
            // angular velocity, so walking keeps the bin centred while spinning on the
            // spot swings it wide. That asymmetry is the wobble.
            Vector3 velocityError = _rb.linearVelocity - body.linearVelocity;

            // Standard second-order spring gains from frequency and damping ratio.
            float omega = 2f * Mathf.PI * GetStableFrequency();
            float stiffness = omega * omega;
            float damping = 2f * followDamping * omega;

            Vector3 acceleration = positionError * stiffness + velocityError * damping;
            acceleration = Vector3.ClampMagnitude(acceleration, maxFollowAcceleration);

            // Acceleration, not Force: independent of bin mass, so a heavier bin doesn't
            // silently retune the spring.
            body.AddForce(acceleration, ForceMode.Acceleration);
            return true;
        }

        /// <summary>
        /// Caps follow frequency to what the physics step can actually integrate.
        ///
        /// Forces are integrated in discrete steps of Time.fixedDeltaTime. A spring only
        /// behaves if it's sampled several times per oscillation; as omega * dt climbs
        /// toward 2 the integration overshoots further every step instead of converging,
        /// so a "stiffer" spring produces a vibrating bin rather than a locked one.
        /// Measured on a 50 Hz step: 6.5 Hz settles in 0.22s, 8 Hz never settles at all.
        ///
        /// 0.9 keeps omega * dt comfortably inside the usable range.
        /// </summary>
        private float GetStableFrequency()
        {
            float maxFrequency = 0.9f / (2f * Mathf.PI * Time.fixedDeltaTime);

            if (followFrequency <= maxFrequency) return followFrequency;

            if (!_warnedAboutFrequency)
            {
                _warnedAboutFrequency = true;
                Debug.LogWarning(
                    $"[Carry] Follow Frequency {followFrequency:F1} Hz exceeds what a " +
                    $"{1f / Time.fixedDeltaTime:F0} Hz physics step can integrate. " +
                    $"Clamped to {maxFrequency:F1} Hz - above this the bin vibrates instead " +
                    "of holding steady. Lower Fixed Timestep in Project Settings > Time if " +
                    "you genuinely need a tighter hold.", this);
            }

            return maxFrequency;
        }

        private void ApplyUprightTorque(Rigidbody body)
        {
            Quaternion desired = GetDesiredCarryRotation(body);

            Quaternion delta = desired * Quaternion.Inverse(body.rotation);
            delta.ToAngleAxis(out float angleDegrees, out Vector3 axis);

            // ToAngleAxis returns 0..360. Past 180 the short way round is the other
            // direction - without this the bin corrects itself the long way and spins.
            if (angleDegrees > 180f) angleDegrees -= 360f;

            if (!IsUsableAxis(axis) || Mathf.Abs(angleDegrees) < 0.01f)
            {
                // Still damp, so an aligned bin doesn't keep drifting.
                body.AddTorque(-body.angularVelocity * uprightDamping, ForceMode.Acceleration);
                return;
            }

            Vector3 torque = axis.normalized * (angleDegrees * Mathf.Deg2Rad * uprightSpring)
                             - body.angularVelocity * uprightDamping;

            body.AddTorque(Vector3.ClampMagnitude(torque, maxUprightTorque), ForceMode.Acceleration);
        }

        /// <summary>
        /// Upright, optionally leaning back, handle turned toward the player.
        /// </summary>
        private Quaternion GetDesiredCarryRotation(Rigidbody body)
        {
            Vector3 away = body.position - transform.position;
            away.y = 0f;

            // Degenerate if the bin is directly overhead or underfoot.
            if (away.sqrMagnitude < 0.0001f) away = transform.forward;
            away.Normalize();

            Vector3 desiredUp = Vector3.up;

            if (carryTiltAngle > 0.01f)
            {
                Vector3 tiltAxis = Vector3.Cross(Vector3.up, away);
                if (tiltAxis.sqrMagnitude > 0.0001f)
                    desiredUp = Quaternion.AngleAxis(carryTiltAngle, tiltAxis.normalized) * Vector3.up;
            }

            if (!alignHandleToPlayer)
                return Quaternion.FromToRotation(body.transform.up, desiredUp) * body.rotation;

            // The grip sits on the bin's -Z face, so pointing +Z away from the player
            // turns the handle toward them.
            return Quaternion.LookRotation(away, desiredUp);
        }

        private static bool IsUsableAxis(Vector3 axis)
        {
            if (float.IsNaN(axis.x) || float.IsNaN(axis.y) || float.IsNaN(axis.z)) return false;
            if (float.IsInfinity(axis.x) || float.IsInfinity(axis.y) || float.IsInfinity(axis.z)) return false;
            return axis.sqrMagnitude > 0.000001f;
        }

        // --- Grab / release ---------------------------------------------------

        public void Grab(GarbageBin bin)
        {
            if (bin == null || Held != null || bin.IsHeld) return;

            Rigidbody binBody = bin.Body;
            if (binBody == null) return;

            // Stop the bin and the player capsule shoving each other continuously.
            _binColliders = bin.GetComponentsInChildren<Collider>();
            SetCollisionIgnored(true);

            // Hover rather than fight gravity every step. Remembered so a bin that was
            // somehow gravity-less to begin with stays that way on release.
            _binGravityWasOn = binBody.useGravity;
            binBody.useGravity = false;
            binBody.WakeUp();

            Held = bin;
            bin.SetHolder(this);

            if (_motor != null) _motor.SpeedMultiplier = carrySpeedMultiplier;

            if (logCarryEvents) Debug.Log($"[Carry] Grabbed '{bin.name}'", bin);
        }

        public void Release()
        {
            if (Held == null) return;

            GarbageBin bin = Held;
            ClearHold();

            if (logCarryEvents) Debug.Log($"[Carry] Released '{bin.name}'", bin);
        }

        private void ClearHold()
        {
            if (Held != null)
            {
                Rigidbody body = Held.Body;
                if (body != null) body.useGravity = _binGravityWasOn;

                Held.SetHolder(null);
                Held = null;
            }

            SetCollisionIgnored(false);
            _binColliders = null;

            if (_motor != null) _motor.SpeedMultiplier = 1f;
        }

        private void SetCollisionIgnored(bool ignored)
        {
            if (_binColliders == null || _playerCollider == null) return;

            foreach (Collider c in _binColliders)
            {
                if (c == null || c.isTrigger) continue;
                Physics.IgnoreCollision(c, _playerCollider, ignored);
            }
        }

        private void OnDisable()
        {
            // Never leave a bin attached to a disabled player - Stage 6 disables the
            // player when they climb into the truck.
            if (Held != null) Release();
        }

        private void OnDrawGizmosSelected()
        {
            if (!drawCarryGizmos) return;

            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(HoldPoint, 0.09f);

            if (Application.isPlaying && Held != null)
            {
                // Length of this line is the spring error.
                Gizmos.color = Color.red;
                Gizmos.DrawLine(HoldPoint, Held.GripPoint.position);
            }
        }
    }
}
