using UnityEngine;
using Unity.Cinemachine;
using GarbageDay.Player;

namespace GarbageDay.Utility
{
    /// <summary>
    /// Swaps between the third-person and first-person rigs at runtime so the two can be
    /// compared in a single Play session.
    ///
    /// PROTOTYPE SCAFFOLDING. The design doc specifies third person; this exists purely to
    /// test that decision with hands rather than argument. Once a perspective is chosen,
    /// delete this script, the losing camera, and the ToggleCamera input action.
    ///
    /// Perspective is not just a camera change - it changes how the body moves:
    ///   Third person: body turns to face where it's going. Camera orbits around it.
    ///   First person: body always faces the camera, so movement becomes strafe-style,
    ///                 and the player mesh has to be hidden or you're staring inside it.
    /// All three of those flip together here.
    /// </summary>
    public class CameraModeController : MonoBehaviour
    {
        public enum Mode
        {
            ThirdPerson,
            FirstPerson
        }

        [Header("Cameras")]
        [Tooltip("The orbiting FreeLook rig. Auto-assigned to 'CM FreeLook Camera'.\n\n" +
                 "Tune its feel on the camera object itself: Orbital Follow for the orbit " +
                 "rings, Lens for FOV (currently 40, which gives its telephoto look).")]
        [SerializeField] private CinemachineCamera thirdPersonCamera;

        [Tooltip("The eye-level rig. Auto-assigned to 'CM First Person Camera'.\n\n" +
                 "Its FOV is 70 - noticeably wider than third person, because 40 in first " +
                 "person reads as looking down a telescope.")]
        [SerializeField] private CinemachineCamera firstPersonCamera;

        [Header("Player")]
        [Tooltip("Auto-assigned. Its TurnMode is switched every time perspective changes, " +
                 "because first person needs the body locked to the camera and third " +
                 "person needs it turning toward movement.")]
        [SerializeField] private PlayerMotor playerMotor;

        [Tooltip("The player's mesh, hidden in first person. Auto-assigned to the 'Visual' " +
                 "child.\n\n" +
                 "Without this you'd be looking at the inside of your own capsule. Leave " +
                 "empty and the body stays visible in both modes, which is only useful if " +
                 "you later build a proper first-person body with no head.")]
        [SerializeField] private GameObject playerVisual;

        [Header("Behaviour")]
        [Tooltip("Which perspective the game starts in. Default FirstPerson.\n\n" +
                 "First person is the primary perspective; third is the alternate you " +
                 "toggle to with V.\n\n" +
                 "Note the design doc still specifies third person - that's a deliberate " +
                 "open question, not an oversight.")]
        [SerializeField] private Mode startMode = Mode.FirstPerson;

        [Tooltip("Priority given to the active camera. Default 20.\n\n" +
                 "Cinemachine simply shows whichever camera has the highest priority. The " +
                 "exact numbers don't matter, only that active is higher than inactive.\n\n" +
                 "To change how fast the two blend, edit Default Blend on the " +
                 "CinemachineBrain on Main Camera - currently 0.35s.")]
        [SerializeField] private int activePriority = 20;

        [Tooltip("Priority given to the inactive camera. Default 0.\n\n" +
                 "Must be lower than Active Priority. Both cameras keep updating while " +
                 "inactive, which is why the third-person view is already pointing the " +
                 "right way when you toggle back to it.")]
        [SerializeField] private int inactivePriority = 0;

        [Tooltip("Logs '[Camera] FirstPerson' / '[Camera] ThirdPerson' on each toggle. " +
                 "Default ON.\n\n" +
                 "Useful for confirming V registered when the blend is quick enough to " +
                 "be ambiguous.")]
        [SerializeField] private bool logModeChanges = true;

        private PlayerInputHandler _input;

        public Mode CurrentMode { get; private set; }

        private void Awake()
        {
            _input = GetComponent<PlayerInputHandler>();

            if (playerMotor == null)
                playerMotor = GetComponent<PlayerMotor>();

            ResolveCameras();
            ClaimCameras();

            Apply(startMode);
        }

        /// <summary>
        /// Finds the two camera rigs at runtime if they weren't assigned.
        ///
        /// Necessary because the player needs to become a PREFAB for Netcode to spawn it,
        /// and a prefab asset cannot hold references to objects that live in a scene -
        /// they serialise as null. So the references have to be recoverable at startup.
        ///
        /// Identified by which behaviours they carry rather than by name: the
        /// first-person rig is the one with Pan Tilt, the third-person rig the one with
        /// Orbital Follow. Renaming a camera then can't quietly break this.
        /// </summary>
        private void ResolveCameras()
        {
            if (firstPersonCamera != null && thirdPersonCamera != null) return;

            CinemachineCamera[] cameras = FindObjectsByType<CinemachineCamera>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            foreach (CinemachineCamera cam in cameras)
            {
                if (cam == null) continue;

                if (firstPersonCamera == null && cam.GetComponent<CinemachinePanTilt>() != null)
                    firstPersonCamera = cam;
                else if (thirdPersonCamera == null && cam.GetComponent<CinemachineOrbitalFollow>() != null)
                    thirdPersonCamera = cam;
            }
        }

        /// <summary>
        /// Points both rigs at THIS player's targets.
        ///
        /// Without this, a player spawned from the prefab would leave the cameras still
        /// tracking whichever player was in the scene first - so at Stage 10 every client
        /// would watch the same body. Claiming on Awake means whoever spawns last owns the
        /// view, which is correct for now and becomes an IsOwner check once Netcode lands.
        /// </summary>
        private void ClaimCameras()
        {
            Transform firstPersonTarget = transform.Find("FirstPersonTarget");
            Transform thirdPersonTarget = transform.Find("CameraTarget");

            if (firstPersonCamera != null && firstPersonTarget != null)
                firstPersonCamera.Target.TrackingTarget = firstPersonTarget;

            if (thirdPersonCamera != null && thirdPersonTarget != null)
                thirdPersonCamera.Target.TrackingTarget = thirdPersonTarget;
        }

        private void OnEnable()
        {
            if (_input != null)
                _input.ToggleCameraPerformed += Toggle;
        }

        private void OnDisable()
        {
            if (_input != null)
                _input.ToggleCameraPerformed -= Toggle;
        }

        public void Toggle()
        {
            Apply(CurrentMode == Mode.ThirdPerson ? Mode.FirstPerson : Mode.ThirdPerson);
        }

        public void Apply(Mode mode)
        {
            CurrentMode = mode;
            bool firstPerson = mode == Mode.FirstPerson;

            // Cinemachine blends automatically when the highest priority changes.
            SetPriority(firstPersonCamera, firstPerson ? activePriority : inactivePriority);
            SetPriority(thirdPersonCamera, firstPerson ? inactivePriority : activePriority);

            if (playerMotor != null)
            {
                playerMotor.TurnMode = firstPerson
                    ? PlayerMotor.TurnModes.FaceCamera
                    : PlayerMotor.TurnModes.FaceMovementDirection;
            }

            if (playerVisual != null)
                playerVisual.SetActive(!firstPerson);

            if (logModeChanges)
                Debug.Log($"[Camera] {mode}");
        }

        private static void SetPriority(CinemachineCamera camera, int value)
        {
            if (camera == null) return;

            // PrioritySettings has an implicit conversion from int that also flips its
            // Enabled flag - which matters, because a PrioritySettings with Enabled false
            // reports 0 no matter what value it holds.
            camera.Priority = value;
        }
    }
}
