using UnityEngine;
using Unity.Cinemachine;
using GarbageDay.Interaction;
using GarbageDay.Player;

namespace GarbageDay.Vehicle
{
    /// <summary>
    /// The truck's driver position. Press interact to get in, again to get out.
    ///
    /// Getting in is not one action but six, and missing any of them produces a subtle
    /// bug rather than an obvious one:
    ///   1. Movement off, or you walk around inside the cab.
    ///   2. Interaction off, or you grab bins through the windscreen.
    ///   3. Carry off - which drops any held bin, since you can't drive one-handed.
    ///   4. Physics off (kinematic + collider disabled), or the player's capsule fights
    ///      the truck's collider from the inside and shoves the truck across the street.
    ///   5. Parented to the seat, so the player rides along.
    ///   6. Camera reference frame switched (see SetCameraFollowsTruck).
    ///
    /// Exit undoes all six in reverse, and inherits the truck's velocity so stepping out
    /// of a moving truck doesn't leave you standing still in mid-air.
    ///
    /// Only one driver at a time: CanInteract returns false for everyone else, which
    /// hides the prompt rather than showing a button that does nothing.
    /// </summary>
    public class DriverSeat : MonoBehaviour, IInteractable
    {
        [Header("References")]
        [Tooltip("The truck this seat drives. Auto-assigned to the parent truck.")]
        [SerializeField] private TruckController truck;

        [Tooltip("Where the player is parented while driving. Defaults to this object.\n\n" +
                 "In first person this is effectively the driver's eye position, so " +
                 "moving it moves the view from the cab.")]
        [SerializeField] private Transform seatAnchor;

        [Tooltip("Where the player is placed on exit. Auto-assigned to DriverExitPoint.\n\n" +
                 "Must be clear of the truck's collider, or the player spawns inside it " +
                 "and gets violently ejected by the physics solver.")]
        [SerializeField] private Transform exitPoint;

        [Tooltip("The first-person camera's Pan Tilt, so the view can turn with the " +
                 "truck while driving. Optional - leave empty and driving still works, " +
                 "the view just stays locked to world directions through corners.")]
        [SerializeField] private CinemachinePanTilt firstPersonPanTilt;

        [Header("Prompts")]
        [Tooltip("Shown when the seat is empty. The UI adds the key.")]
        [SerializeField] private string drivePrompt = "Drive";

        [Tooltip("Shown to the current driver. Pressing interact again gets out.")]
        [SerializeField] private string exitPrompt = "Exit";

        [Header("Debug")]
        [Tooltip("Logs enter and exit events. Default ON.")]
        [SerializeField] private bool logEvents = true;

        private PlayerInteractor _driver;
        private PlayerInputHandler _driverInput;
        private PlayerMotor _driverMotor;
        private PlayerCarry _driverCarry;
        private Rigidbody _driverBody;
        private Collider _driverCollider;
        private Transform _driverOriginalParent;

        /// <summary>Who is driving, or null.</summary>
        public PlayerInteractor Driver => _driver;

        public bool IsOccupied => _driver != null;

        // --- IInteractable ----------------------------------------------------

        public string InteractionPrompt => IsOccupied ? exitPrompt : drivePrompt;

        public bool CanInteract(PlayerInteractor interactor)
        {
            // Empty seat, anyone may take it. Occupied seat, only the driver may act -
            // and for everyone else the prompt disappears entirely, which reads as
            // "taken" rather than as a broken button.
            return !IsOccupied || _driver == interactor;
        }

        public void Interact(PlayerInteractor interactor)
        {
            if (_driver == interactor) Exit();
            else if (!IsOccupied) Enter(interactor);
        }

        private void Awake()
        {
            if (truck == null) truck = GetComponentInParent<TruckController>();
            if (seatAnchor == null) seatAnchor = transform;

            if (exitPoint == null && truck != null)
                exitPoint = truck.transform.Find("DriverExitPoint");
        }

        private void Enter(PlayerInteractor interactor)
        {
            if (interactor == null || truck == null) return;

            _driver = interactor;
            GameObject player = interactor.gameObject;

            _driverInput = player.GetComponent<PlayerInputHandler>();
            _driverMotor = player.GetComponent<PlayerMotor>();
            _driverCarry = player.GetComponent<PlayerCarry>();
            _driverBody = player.GetComponent<Rigidbody>();
            _driverCollider = player.GetComponent<Collider>();

            // Disabling PlayerCarry fires its OnDisable, which releases any held bin.
            // You can't drive with a wheelie bin in your arms.
            if (_driverCarry != null) _driverCarry.enabled = false;
            if (_driverMotor != null) _driverMotor.enabled = false;
            _driver.enabled = false;

            // Kinematic AND collider off. Kinematic alone still leaves a capsule inside
            // the truck's box collider, and the solver will try very hard to push them
            // apart - which launches the truck.
            if (_driverBody != null)
            {
                _driverBody.linearVelocity = Vector3.zero;
                _driverBody.angularVelocity = Vector3.zero;
                _driverBody.isKinematic = true;
            }
            if (_driverCollider != null) _driverCollider.enabled = false;

            _driverOriginalParent = player.transform.parent;
            player.transform.SetParent(seatAnchor, false);
            player.transform.localPosition = Vector3.zero;
            player.transform.localRotation = Quaternion.identity;

            // Exit is handled by listening for the interact press directly, because the
            // interactor is disabled - without this you could get in and never get out.
            if (_driverInput != null) _driverInput.InteractPerformed += HandleExitInput;

            SetCameraFollowsTruck(true);
            truck.SetDriven(true);

            if (logEvents) Debug.Log($"[Truck] '{player.name}' took the wheel.", this);
        }

        private void Exit()
        {
            if (_driver == null) return;

            GameObject player = _driver.gameObject;

            if (_driverInput != null) _driverInput.InteractPerformed -= HandleExitInput;

            truck.SetDriven(false);
            SetCameraFollowsTruck(false);

            player.transform.SetParent(_driverOriginalParent, true);

            if (exitPoint != null)
            {
                player.transform.position = exitPoint.position;

                // Face away from the truck so you aren't staring at its flank on exit.
                Vector3 outward = exitPoint.position - truck.transform.position;
                outward.y = 0f;
                if (outward.sqrMagnitude > 0.001f)
                    player.transform.rotation = Quaternion.LookRotation(outward.normalized, Vector3.up);
            }

            if (_driverCollider != null) _driverCollider.enabled = true;

            if (_driverBody != null)
            {
                _driverBody.isKinematic = false;

                // Inherit the truck's velocity. Step out of a moving truck and you should
                // carry its momentum, not stop dead in mid-air beside it.
                var truckBody = truck.GetComponent<Rigidbody>();
                _driverBody.linearVelocity = truckBody != null ? truckBody.linearVelocity : Vector3.zero;
                _driverBody.angularVelocity = Vector3.zero;
            }

            if (_driverMotor != null) _driverMotor.enabled = true;
            if (_driverCarry != null) _driverCarry.enabled = true;
            _driver.enabled = true;

            if (logEvents) Debug.Log($"[Truck] '{player.name}' got out.", this);

            _driver = null;
            _driverInput = null;
            _driverMotor = null;
            _driverCarry = null;
            _driverBody = null;
            _driverCollider = null;
        }

        private void HandleExitInput()
        {
            Exit();
        }

        /// <summary>
        /// Switches what the first-person view treats as "straight ahead".
        ///
        /// On foot, PanTilt is World-referenced - deliberately, because the body follows
        /// camera yaw and a body-relative frame would feed the camera's own rotation back
        /// into itself.
        ///
        /// In the truck that reasoning is inverted. The player is parented to the cab and
        /// their motor is off, so there's no feedback loop - and a world-locked view means
        /// driving round a corner leaves your head pointing at the same compass bearing
        /// while the truck turns underneath you. Switching to the tracking target makes
        /// the view turn with the cab, as a driver's would.
        /// </summary>
        private void SetCameraFollowsTruck(bool driving)
        {
            if (firstPersonPanTilt == null) return;

            firstPersonPanTilt.ReferenceFrame = driving
                ? CinemachinePanTilt.ReferenceFrames.TrackingTarget
                : CinemachinePanTilt.ReferenceFrames.World;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = IsOccupied ? Color.green : Color.yellow;
            Gizmos.DrawWireSphere(seatAnchor != null ? seatAnchor.position : transform.position, 0.4f);

            if (exitPoint != null)
            {
                Gizmos.color = Color.cyan;
                Gizmos.DrawWireSphere(exitPoint.position, 0.35f);
                Gizmos.DrawLine(transform.position, exitPoint.position);
            }
        }
    }
}
