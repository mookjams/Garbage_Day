using System;
using System.Collections;
using UnityEngine;
using GarbageDay.Bins;
using GarbageDay.Collect;
using GarbageDay.Player;

namespace GarbageDay.Interaction
{
    /// <summary>
    /// Holds one bin at a time, hovering in front of the player, and throws it.
    ///
    /// CARRYING
    /// The bin is pulled toward a hold point by a spring-damper applied as acceleration
    /// each physics step. A ConfigurableJoint was tried first and is the wrong tool - a
    /// joint limit is a leash, so the bin drifts anywhere inside the limit then jerks at
    /// the edge. A spring tracks the hold point continuously, so the bin sits still at
    /// screen centre and only lags when you move faster than it can keep up. That lag is
    /// the wobble.
    ///
    /// The wobble is emergent, not scripted, from two choices: Follow Damping below 1
    /// leaves the spring slightly under-damped so it overshoots and settles, and the
    /// velocity feed-forward uses only LINEAR velocity, ignoring how fast you turn - so
    /// walking straight keeps the bin centred while spinning on the spot swings it wide.
    ///
    /// Gravity is off while carried, so the spring isn't fighting 22kg every step.
    ///
    /// THROWING
    /// Hold the throw control to charge, release to launch. The impulse is scaled by a
    /// reference mass, so a full 22kg bin genuinely throws shorter than an empty 9kg one -
    /// which means emptying a bin first is also what makes it throwable across a street.
    ///
    /// The bin stays a non-kinematic Rigidbody throughout, so it collides with the world
    /// the whole time - carried, thrown and landed.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(PlayerInteractor))]
    public class PlayerCarry : MonoBehaviour
    {
        [Header("Hold position")]
        [Tooltip("Where the bin hovers, in player-local space. Default (0, 1.30, 0.55).\n\n" +
                 "Y controls carried vs dragged:\n" +
                 "  1.30 = held high, clear of the ground\n" +
                 "  0.95 = base at ground level, rides on its wheels\n" +
                 "Z is how far in front. Lower tucks it against your chest and it may clip " +
                 "the first-person camera.\n\n" +
                 "Shown as a yellow sphere when the Player is selected.")]
        [SerializeField] private Vector3 holdOffset = new Vector3(0f, 1.30f, 0.55f);

        [Header("Follow spring")]
        [Tooltip("How quickly the bin converges on the hold point, in Hz. Default 6.5.\n\n" +
                 "Higher = tracks tighter. Lower (3) = drifts and floats behind you.\n\n" +
                 "IMPORTANT: hard ceiling of about 7 Hz on Unity's default 50 Hz physics " +
                 "step. Physics integrates in discrete steps, and past that the spring " +
                 "overshoots further every step instead of settling - the bin vibrates " +
                 "rather than locking down. Raising this to 'tighten' it does the opposite. " +
                 "Clamped automatically, with a one-time Console warning.\n\n" +
                 "For a genuinely tighter hold, lower Fixed Timestep in " +
                 "Project Settings > Time.")]
        [SerializeField] private float followFrequency = 6.5f;

        [Tooltip("Damping ratio of the follow spring. Default 0.6.\n\n" +
                 "The bounce dial. Measured at 6.5 Hz:\n" +
                 "  1.0  = no overshoot, dead and precise\n" +
                 "  0.6  = about 12% overshoot, settles in 0.22s  <- default\n" +
                 "  0.5  = pronounced boing when you stop\n" +
                 "Below ~0.45 it rings long enough to read as broken rather than bouncy.")]
        [Range(0.3f, 1.2f)]
        [SerializeField] private float followDamping = 0.6f;

        [Tooltip("Ceiling on follow acceleration, in m/s squared. Default 250.\n\n" +
                 "Safety valve, not a feel dial. Stops a bin jammed against geometry from " +
                 "storing enough force to rocket away when it comes free.")]
        [SerializeField] private float maxFollowAcceleration = 250f;

        [Tooltip("Drop the bin if it ends up further than this from the hold point, in " +
                 "metres. Default 1.3.\n\n" +
                 "If the bin is wedged behind a wall or under the truck, this quietly lets " +
                 "go instead of letting spring and collision fight.\n" +
                 "Lower (0.7) = butterfingers. Higher (3) = drags it through anything.\n\n" +
                 "Not enforced for the first moment after a grab - see Pickup Time.")]
        [SerializeField] private float dropDistance = 1.3f;

        [Header("Reach")]
        [Tooltip("How much of Drop Distance you must be inside before a bin can be " +
                 "grabbed at all. Default 0.8.\n\n" +
                 "This is the field that keeps the 'E - Grab' prompt honest. The prompt " +
                 "and the grab now run the SAME test, so the prompt appears exactly when " +
                 "the grab will stick - never a step earlier.\n\n" +
                 "  1.0 = grab from the exact edge of Drop Distance. Truthful, but a grab " +
                 "made at the boundary can snag loose again if you're already moving.\n" +
                 "  0.8 = about a quarter-metre of margin  <- default\n" +
                 "  0.5 = you must be right on top of the bin, fiddly.\n\n" +
                 "Deliberately a FRACTION rather than its own distance. Tied to Drop " +
                 "Distance, the two can never drift apart again - which is exactly how " +
                 "the prompt and the grab disagreed in the first place. To reach further, " +
                 "raise Drop Distance and both move together.\n\n" +
                 "Drawn as a green sphere around the hold point when the Player is " +
                 "selected: any part of a bin's collider has to touch it.\n\n" +
                 "Measured to the bin's SURFACE, not to a point on it, so a bin lying on " +
                 "its side or upside down is exactly as reachable as one standing up.")]
        [Range(0.3f, 1f)]
        [SerializeField] private float grabReachFraction = 0.8f;

        [Tooltip("Seconds after a grab before Drop Distance starts being enforced. " +
                 "Default 0.4.\n\n" +
                 "This is the lift. Reach is measured to the bin's surface, but the carry " +
                 "spring aims its GRIP at your hands - and on a bin lying on its lid those " +
                 "are two very different places, up to 1.2m apart. Without this window a " +
                 "toppled bin would be grabbed and dropped on the same frame, which is " +
                 "what a broken button looks like.\n\n" +
                 "The spring pulls the grip back inside Drop Distance within about 0.08s " +
                 "and has the bin settled by 0.30s, so 0.4 is margin rather than a " +
                 "guess.\n\n" +
                 "  0    = no lift; toppled bins become ungrabbable again\n" +
                 "  0.4  = a bin on its side snaps upright into your hands  <- default\n" +
                 "  1.5  = a bin properly wedged under the truck fights you for ages " +
                 "before letting go\n\n" +
                 "If the snap looks too violent, the dial is Max Follow Acceleration, not " +
                 "this one.")]
        [Range(0f, 1.5f)]
        [SerializeField] private float pickupTime = 0.4f;

        [Header("Carry orientation")]
        [Tooltip("How hard the bin holds its orientation. Default 90.\n\n" +
                 "Higher = rigidly upright. Lower (30) = leans and sways.\n\n" +
                 "Needed because rotation is left free: without it the bin hangs from its " +
                 "grip point like a pendulum and tips right over.")]
        [SerializeField] private float uprightSpring = 90f;

        [Tooltip("Damping on the righting motion. Default 11.\n\n" +
                 "If the bin wobbles endlessly rather than settling, RAISE this. Don't " +
                 "lower Upright Spring, or it'll simply tip over instead.")]
        [SerializeField] private float uprightDamping = 11f;

        [Tooltip("Degrees the bin leans back toward you. Default 0 (dead vertical).\n\n" +
                 "15-25 reads as a wheelie bin on its wheels - pair with a lower Hold " +
                 "Offset Y so it actually reaches the ground.")]
        [Range(0f, 45f)]
        [SerializeField] private float carryTiltAngle = 0f;

        [Tooltip("Keeps the bin's handle turned toward you. Default ON.\n\n" +
                 "OFF leaves yaw to physics, so the bin slowly rotates and you end up " +
                 "carrying it side-on.")]
        [SerializeField] private bool alignHandleToPlayer = true;

        [Tooltip("Ceiling on the righting torque. Default 120. Safety valve.")]
        [SerializeField] private float maxUprightTorque = 120f;

        [Header("Throwing")]
        [Tooltip("Allow throwing carried bins. Default ON.\n\n" +
                 "Hold the throw control (left mouse / gamepad west) to charge, release " +
                 "to launch. Turn off to go back to carry-and-place only.")]
        [SerializeField] private bool enableThrowing = true;

        [Tooltip("Seconds of holding to reach full power. Default 0.9.\n\n" +
                 "Shorter = twitchier, easier to max out, less skill in the timing.\n" +
                 "Longer (1.5) = a real commitment, and you're slowed the whole time.")]
        [SerializeField] private float chargeTime = 0.9f;

        [Tooltip("Launch speed at ZERO charge, in m/s, for a 9kg empty bin. Default 5.\n\n" +
                 "This is the gentle lob for placing a bin a couple of metres away.")]
        [SerializeField] private float minThrowSpeed = 5f;

        [Tooltip("Launch speed at FULL charge, in m/s, for a 9kg empty bin. Default 15.\n\n" +
                 "15 m/s at the default arc carries roughly 20m - across the street and " +
                 "then some. Raise for longer throws, lower to force players to walk closer.")]
        [SerializeField] private float maxThrowSpeed = 15f;

        [Tooltip("Mass the throw speeds above are calibrated for, in kg. Default 9 - an " +
                 "empty bin.\n\n" +
                 "A bin of exactly this mass launches at the speed set above. Anything " +
                 "heavier launches slower, anything lighter faster - by how much is Mass " +
                 "Influence, below.")]
        [SerializeField] private float referenceMass = 9f;

        [Tooltip("How much a bin's weight holds the throw back. Default 0.35.\n\n" +
                 "Real impulse physics is 1.0, and 1.0 was the original setting. It made " +
                 "full bins almost unthrowable - a 22kg bin managed 4.4m at FULL charge, " +
                 "which barely clears the road. That punished exactly the throw the game " +
                 "wants you to make, since a full bin is the one that has to reach the " +
                 "truck.\n\n" +
                 "Range of a fully-charged throw, empty vs full:\n" +
                 "  1.00 = 17.4m vs  4.4m  (25% - physically honest, unplayable)\n" +
                 "  0.50 = 17.4m vs  8.4m  (49% - clears the road with room)\n" +
                 "  0.35 = 17.4m vs 10.4m  (60% - across the street)  <- default\n" +
                 "  0.00 = 17.4m vs 17.4m  (weight makes no difference at all)\n\n" +
                 "Below about 0.2 a full bin stops feeling heavy in the air and the whole " +
                 "empty-it-first incentive goes with it. Keep some of the penalty.")]
        [Range(0f, 1f)]
        [SerializeField] private float massInfluence = 0.35f;

        [Tooltip("Upward bias added to the aim direction. Default 0.35.\n\n" +
                 "Without it, a level throw is flat and drops immediately. This lofts it " +
                 "so aiming straight at a target actually arcs onto it.\n" +
                 "Higher = floatier, more lob. 0 = pure straight-line aiming.")]
        [SerializeField] private float throwArcBias = 0.35f;

        [Tooltip("Charge below this fraction does nothing at all. Default 0.12.\n\n" +
                 "Stops an accidental click from flinging a bin. Use the interact key to " +
                 "drop deliberately - a tap of throw is treated as a misclick.")]
        [Range(0f, 0.5f)]
        [SerializeField] private float minChargeToThrow = 0.12f;

        [Tooltip("Speed multiplier at FULL charge, on top of the carry penalty. " +
                 "Default 0.45.\n\n" +
                 "Winding up plants your feet, so a throw is a commitment rather than " +
                 "something you do at a sprint. 1 removes the penalty.")]
        [Range(0.1f, 1f)]
        [SerializeField] private float chargeSpeedMultiplier = 0.45f;

        [Tooltip("Where the bin moves to at full charge, in player-local space. " +
                 "Default (0.45, -0.30, -0.35) - out to the right, down, and back.\n\n" +
                 "Does two jobs. It telegraphs the throw, so you and everyone watching can " +
                 "see it coming. And it clears the bin out of the centre of the screen, " +
                 "which is where the trajectory arc needs to be readable - an earlier " +
                 "version raised the bin instead and it blocked the whole arc.\n\n" +
                 "Negative X winds up over the left shoulder instead. Zero disables the " +
                 "wind-up entirely, at the cost of the arc being hidden behind the bin.")]
        [SerializeField] private Vector3 chargeHoldOffset = new Vector3(0.45f, -0.30f, -0.35f);

        [Tooltip("Scales the tumble of everything you throw. Default 1.\n\n" +
                 "How much a given object spins is set on the OBJECT, as Tumble Spin - a " +
                 "bag whirls, a full bin turns over lazily. This is the one dial that " +
                 "moves all of them together.\n\n" +
                 "  0 = nothing tumbles, everything flies dead straight\n" +
                 "  1 = use each object's own setting  <- default\n" +
                 "  2 = twice as chaotic across the board")]
        [Range(0f, 3f)]
        [SerializeField] private float spinMultiplier = 1f;

        [Tooltip("Seconds before a thrown bin can collide with you again. Default 0.25.\n\n" +
                 "The bin overlaps your capsule while held. Restoring collision the instant " +
                 "you let go makes the solver shove you apart - so a hard throw would " +
                 "bounce the bin off your own face.")]
        [SerializeField] private float collisionRestoreDelay = 0.25f;

        [Header("Carrying penalty")]
        [Tooltip("Movement speed multiplier while carrying. Default 0.72.\n\n" +
                 "0.7 = noticeable weight; makes parking the truck close to the bins worth " +
                 "doing. 1.0 = carrying is free.")]
        [Range(0.2f, 1f)]
        [SerializeField] private float carrySpeedMultiplier = 0.72f;

        [Header("Debug")]
        [Tooltip("Logs grab, release, throw and auto-drop events. Default ON.")]
        [SerializeField] private bool logCarryEvents = true;

        [Tooltip("Draws the hold point and a line to the carried bin while playing.\n\n" +
                 "The line length IS the spring error - a long line means the bin is " +
                 "lagging badly and about to hit Drop Distance.")]
        [SerializeField] private bool drawCarryGizmos = true;

        private Rigidbody _rb;
        private PlayerMotor _motor;
        private PlayerInputHandler _input;
        private CapsuleCollider _playerCollider;
        private Transform _cameraTransform;
        private Collider[] _binColliders;
        private bool _binGravityWasOn;
        private bool _warnedAboutFrequency;
        private float _charge;
        private float _pickupUntil = -1f;

        /// <summary>What's currently held - a bin, a bag - or null.</summary>
        public Collectable Held { get; private set; }

        /// <summary>
        /// How far a bin's grip can be from the hold point and still be grabbable.
        ///
        /// Derived from Drop Distance rather than being its own number, so the range at
        /// which the prompt appears and the range at which the carry spring gives up can
        /// never disagree.
        /// </summary>
        public float GrabReach => dropDistance * grabReachFraction;

        /// <summary>
        /// True if this bin is close enough that grabbing it will actually HOLD.
        ///
        /// Measures the hold point to the nearest point on the bin's SURFACE.
        ///
        /// It used to measure to the grip point, and that was a real bug rather than a
        /// nicety. The grip is a fixed spot on the bin, so it rotates with it: on an
        /// upside-down bin the grip ends up 8cm off the ground, 1.22m below the hold
        /// point, which on its own exceeds Grab Reach. There was no position on the
        /// street from which a toppled bin could be picked up - and since righting one
        /// means picking it up, knocking a bin over came close to bricking it.
        ///
        /// A surface doesn't rotate. Measuring to it gives the same reach whether the bin
        /// is standing, on its side, or on its lid, and it also retires the old oddity
        /// where a bin was easier to grab when its handle happened to face you.
        ///
        /// The grab still sticks: from the far edge of Grab Reach the carry spring closes
        /// the gap in about 0.18s and the error never grows on the way, so it can't trip
        /// the Drop Distance check that ApplyFollowForce runs every physics step.
        /// </summary>
        public bool CanReach(Collectable bin)
        {
            if (bin == null) return false;

            Vector3 hold = HoldPoint;
            Collider body = bin.BodyCollider;

            // ClosestPoint returns the query point itself when it's inside the collider,
            // so standing over a bin reads as zero distance rather than as a miss.
            Vector3 target = body != null
                ? body.ClosestPoint(hold)
                : bin.GripPoint != null ? bin.GripPoint.position : bin.transform.position;

            return (hold - target).sqrMagnitude <= GrabReach * GrabReach;
        }

        /// <summary>Throw charge, 0 to 1. Drives the HUD meter.</summary>
        public float ChargeNormalized => _charge;

        /// <summary>True while a throw is being wound up.</summary>
        public bool IsCharging => _charge > 0f && Held != null;

        /// <summary>Raised when a bin is launched, with the bin and its charge 0-1.</summary>
        public event Action<Collectable, float> BinThrown;

        /// <summary>Where a throw would go right now. Camera forward, lofted.</summary>
        public Vector3 ThrowDirection => GetThrowDirection();

        /// <summary>Launch speed at the current charge, for a bin of Reference Mass.</summary>
        public float CurrentThrowSpeed => Mathf.Lerp(minThrowSpeed, maxThrowSpeed, _charge);

        /// <summary>
        /// The speed a bin of this mass actually leaves at, in m/s.
        ///
        /// Straight impulse physics would be speed * referenceMass / mass. That is the
        /// Mass Influence = 1 case, and it is a truthful simulation of a bad idea: it
        /// makes a full bin - the one that has to reach the truck - the hardest thing in
        /// the game to throw anywhere. Raising the exponent to a fraction keeps heavy
        /// bins feeling heavy while leaving them genuinely throwable.
        ///
        /// One method, used by BOTH the arc preview and the throw itself. Two copies of
        /// this sum is how a preview starts lying about where the bin lands.
        /// </summary>
        public float GetLaunchSpeedFor(float mass) => GetLaunchSpeedFor(mass, _charge);

        /// <summary>
        /// Same sum at an explicit charge. The throw passes the charge it was called
        /// with rather than reading the live field, so the launch can't depend on
        /// whether the charge has been reset yet.
        /// </summary>
        public float GetLaunchSpeedFor(float mass, float charge)
        {
            float ratio = referenceMass / Mathf.Max(0.01f, mass);
            float baseSpeed = Mathf.Lerp(minThrowSpeed, maxThrowSpeed, charge);

            return baseSpeed * Mathf.Pow(ratio, massInfluence);
        }

        /// <summary>
        /// The velocity the held bin would ACTUALLY have the instant it's released.
        ///
        /// Not just direction times speed. Two things the naive version gets wrong:
        /// the launch is an impulse so the bin's real speed depends on its own mass, and
        /// the bin is already moving with you, so its current velocity adds on. The arc
        /// preview uses this rather than recomputing, which is what keeps the drawn line
        /// and the thrown bin in agreement.
        /// </summary>
        public Vector3 GetPredictedLaunchVelocity()
        {
            if (Held == null || Held.Body == null) return Vector3.zero;

            Vector3 impulseVelocity = GetThrowDirection() * GetLaunchSpeedFor(Held.Body.mass);

            return Held.Body.linearVelocity + impulseVelocity;
        }

        /// <summary>World position the carried bin's grip is pulled toward.</summary>
        public Vector3 HoldPoint =>
            transform.TransformPoint(holdOffset + chargeHoldOffset * _charge);

        private void Awake()
        {
            _rb = GetComponent<Rigidbody>();
            _motor = GetComponent<PlayerMotor>();
            _input = GetComponent<PlayerInputHandler>();
            _playerCollider = GetComponent<CapsuleCollider>();

            if (Camera.main != null) _cameraTransform = Camera.main.transform;
        }

        private void OnEnable()
        {
            if (_input != null) _input.ThrowReleased += HandleThrowReleased;
        }

        private void OnDisable()
        {
            if (_input != null) _input.ThrowReleased -= HandleThrowReleased;

            // Never leave a bin attached to a disabled player - Stage 6 disables the
            // player when they climb into the truck.
            if (Held != null) Release();
        }

        private void Update()
        {
            UpdateCharge();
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

        // --- Throwing ---------------------------------------------------------

        private void UpdateCharge()
        {
            if (!enableThrowing || Held == null || _input == null)
            {
                if (_charge != 0f) ResetCharge();
                return;
            }

            if (!_input.ThrowHeld) return;

            _charge = Mathf.Clamp01(_charge + Time.deltaTime / Mathf.Max(0.01f, chargeTime));
            RefreshSpeedMultiplier();
        }

        private void HandleThrowReleased()
        {
            if (!enableThrowing || Held == null)
            {
                ResetCharge();
                return;
            }

            // A tap is a misclick, not a throw. Dropping is the interact key's job.
            if (_charge < minChargeToThrow)
            {
                ResetCharge();
                return;
            }

            Throw(_charge);
        }

        private void Throw(float charge)
        {
            Collectable bin = Held;
            Rigidbody body = bin.Body;
            if (body == null) { ResetCharge(); return; }

            // Captured before ClearHold nulls it - the delayed restore needs this list.
            Collider[] thrownColliders = _binColliders;

            float mass = Mathf.Max(0.01f, body.mass);
            float launchSpeed = GetLaunchSpeedFor(mass, charge);
            Vector3 direction = GetThrowDirection();

            // Let go WITHOUT restoring collision yet, or the solver shoves the overlapping
            // bin and player apart and the throw bounces off your own capsule.
            ClearHold(restoreCollision: false);
            ResetCharge();

            // Impulse of mass * desired speed, so the bin leaves at exactly the speed the
            // arc preview drew. Still an impulse rather than VelocityChange because the
            // mass term is where the weight penalty lives - it is just softened by Mass
            // Influence now instead of being the raw ratio.
            body.AddForce(direction * (launchSpeed * mass), ForceMode.Impulse);

            // VelocityChange, not Impulse. An impulse torque is divided by the inertia
            // tensor, so the same number produces wildly different spin depending on an
            // object's size and mass - the old 0.5 worked out at 30 degrees a second on a
            // bag, a barely visible quarter turn across a whole throw. VelocityChange
            // ignores inertia, so Tumble Spin is literally the rad/s you asked for.
            float spin = bin.TumbleSpin * spinMultiplier;

            if (spin > 0f)
                body.AddTorque(UnityEngine.Random.insideUnitSphere * spin,
                               ForceMode.VelocityChange);

            if (thrownColliders != null)
                StartCoroutine(RestoreCollisionAfter(thrownColliders, collisionRestoreDelay));

            if (logCarryEvents)
                Debug.Log($"[Carry] Threw '{bin.name}' at {charge * 100f:F0}% - " +
                          $"{mass:F0}kg leaves at {launchSpeed:F1} m/s " +
                          $"(a {referenceMass:F0}kg bin would leave at " +
                          $"{Mathf.Lerp(minThrowSpeed, maxThrowSpeed, charge):F1})", bin);

            BinThrown?.Invoke(bin, charge);
        }

        /// <summary>
        /// Aim direction: where the camera looks, lofted upward.
        ///
        /// The bias matters - a level throw with no loft drops almost immediately, so
        /// aiming directly at a slot would always fall short. With it, pointing at the
        /// target actually arcs onto it.
        /// </summary>
        private Vector3 GetThrowDirection()
        {
            Vector3 forward = _cameraTransform != null ? _cameraTransform.forward : transform.forward;
            return (forward + Vector3.up * throwArcBias).normalized;
        }

        private IEnumerator RestoreCollisionAfter(Collider[] colliders, float delay)
        {
            yield return new WaitForSeconds(delay);

            if (_playerCollider == null) yield break;

            foreach (Collider c in colliders)
            {
                if (c == null || c.isTrigger) continue;
                Physics.IgnoreCollision(c, _playerCollider, false);
            }
        }

        private void ResetCharge()
        {
            _charge = 0f;
            RefreshSpeedMultiplier();
        }

        private void RefreshSpeedMultiplier()
        {
            if (_motor == null) return;

            if (Held == null)
            {
                _motor.SpeedMultiplier = 1f;
                return;
            }

            _motor.SpeedMultiplier =
                carrySpeedMultiplier * Mathf.Lerp(1f, chargeSpeedMultiplier, _charge);
        }

        // --- Carry physics ----------------------------------------------------

        private bool ApplyFollowForce(Rigidbody body)
        {
            // Aim the bin's GRIP at the hold point, not the bin's origin - otherwise the
            // bin hovers with its centre where your hand should be, which sits too high.
            Vector3 gripOffset = Held.GripPoint.position - body.position;
            Vector3 targetPosition = HoldPoint - gripOffset;

            Vector3 positionError = targetPosition - body.position;

            // The grip can legitimately start well outside Drop Distance - reach is
            // measured to the bin's surface, and on a toppled bin the grip is somewhere
            // else entirely. Give the spring a moment to haul it in before deciding the
            // bin is snagged.
            bool lifting = Time.time < _pickupUntil;

            if (!lifting && positionError.sqrMagnitude > dropDistance * dropDistance)
            {
                Collectable dropped = Held;
                ClearHold();
                ResetCharge();
                if (logCarryEvents)
                    Debug.Log($"[Carry] Lost '{dropped.name}' - snagged " +
                              $"{positionError.magnitude:F2}m from the hold point", dropped);
                return false;
            }

            // Feed-forward on LINEAR velocity only. Ignoring angular velocity is what
            // makes walking keep the bin centred while spinning swings it wide.
            Vector3 velocityError = _rb.linearVelocity - body.linearVelocity;

            float omega = 2f * Mathf.PI * GetStableFrequency();
            float stiffness = omega * omega;
            float damping = 2f * followDamping * omega;

            Vector3 acceleration = positionError * stiffness + velocityError * damping;
            acceleration = Vector3.ClampMagnitude(acceleration, maxFollowAcceleration);

            body.AddForce(acceleration, ForceMode.Acceleration);
            return true;
        }

        /// <summary>
        /// Caps follow frequency to what the physics step can integrate.
        ///
        /// Forces integrate in discrete steps of Time.fixedDeltaTime. A spring only
        /// behaves if sampled several times per oscillation; as omega * dt climbs toward
        /// 2 the integration overshoots further each step instead of converging, so a
        /// "stiffer" spring produces a vibrating bin. Measured on a 50 Hz step: 6.5 Hz
        /// settles in 0.22s, 8 Hz never settles.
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
                    $"{1f / Time.fixedDeltaTime:F0} Hz physics step can integrate. Clamped " +
                    $"to {maxFrequency:F1} Hz - above this the bin vibrates instead of " +
                    "holding steady.", this);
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
                body.AddTorque(-body.angularVelocity * uprightDamping, ForceMode.Acceleration);
                return;
            }

            Vector3 torque = axis.normalized * (angleDegrees * Mathf.Deg2Rad * uprightSpring)
                             - body.angularVelocity * uprightDamping;

            body.AddTorque(Vector3.ClampMagnitude(torque, maxUprightTorque), ForceMode.Acceleration);
        }

        private Quaternion GetDesiredCarryRotation(Rigidbody body)
        {
            Vector3 away = body.position - transform.position;
            away.y = 0f;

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

            // Grip sits on the bin's -Z face, so pointing +Z away turns the handle to you.
            return Quaternion.LookRotation(away, desiredUp);
        }

        private static bool IsUsableAxis(Vector3 axis)
        {
            if (float.IsNaN(axis.x) || float.IsNaN(axis.y) || float.IsNaN(axis.z)) return false;
            if (float.IsInfinity(axis.x) || float.IsInfinity(axis.y) || float.IsInfinity(axis.z)) return false;
            return axis.sqrMagnitude > 0.000001f;
        }

        // --- Grab / release ---------------------------------------------------

        public void Grab(Collectable bin)
        {
            if (bin == null || Held != null || bin.IsHeld) return;

            // Backstop. Collectable.CanInteract runs this same test to decide whether to
            // show the prompt, so in normal play it never fires - but Grab is public, and
            // a scripted or networked caller at Stage 11 shouldn't be able to yank a bin
            // across the street only for the spring to drop it a frame later.
            if (!CanReach(bin))
            {
                if (logCarryEvents)
                    Debug.Log($"[Carry] '{bin.name}' is out of reach - grip is " +
                              $"{(HoldPoint - bin.GripPoint.position).magnitude:F2}m from " +
                              $"the hold point, limit is {GrabReach:F2}m. Grab refused.", bin);
                return;
            }

            Rigidbody binBody = bin.Body;
            if (binBody == null) return;

            _binColliders = bin.GetComponentsInChildren<Collider>();
            SetCollisionIgnored(true);

            _binGravityWasOn = binBody.useGravity;
            binBody.useGravity = false;
            binBody.WakeUp();

            Held = bin;
            bin.SetHolder(this);

            // Starts the lift window. Until it expires the bin is being picked up, not
            // carried, and Drop Distance doesn't apply.
            _pickupUntil = Time.time + pickupTime;

            ResetCharge();
            RefreshSpeedMultiplier();

            if (logCarryEvents) Debug.Log($"[Carry] Grabbed '{bin.name}'", bin);
        }

        public void Release()
        {
            if (Held == null) return;

            Collectable bin = Held;
            ClearHold();
            ResetCharge();

            if (logCarryEvents) Debug.Log($"[Carry] Released '{bin.name}'", bin);
        }

        private void ClearHold(bool restoreCollision = true)
        {
            if (Held != null)
            {
                Rigidbody body = Held.Body;
                if (body != null) body.useGravity = _binGravityWasOn;

                Held.SetHolder(null);
                Held = null;
            }

            if (restoreCollision) SetCollisionIgnored(false);
            _binColliders = null;

            RefreshSpeedMultiplier();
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

        private void OnDrawGizmosSelected()
        {
            if (!drawCarryGizmos) return;

            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(HoldPoint, 0.09f);

            // The real grab range. Any part of a bin's collider inside this sphere and
            // the prompt appears - which is also the only thing that decides whether the
            // grab sticks. Measured to the bin's surface, so it doesn't care which way up
            // the bin is.
            Gizmos.color = new Color(0.3f, 1f, 0.45f, 0.5f);
            Gizmos.DrawWireSphere(HoldPoint, GrabReach);

            if (Application.isPlaying && Held != null)
            {
                Gizmos.color = Color.red;
                Gizmos.DrawLine(HoldPoint, Held.GripPoint.position);

                if (_charge > 0f)
                {
                    Gizmos.color = Color.cyan;
                    Gizmos.DrawRay(HoldPoint, GetThrowDirection() *
                        Mathf.Lerp(minThrowSpeed, maxThrowSpeed, _charge) * 0.3f);
                }
            }
        }
    }
}
