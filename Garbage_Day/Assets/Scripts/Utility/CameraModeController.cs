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
        [SerializeField] private CinemachineCamera thirdPersonCamera;
        [SerializeField] private CinemachineCamera firstPersonCamera;

        [Header("Player")]
        [SerializeField] private PlayerMotor playerMotor;

        [Tooltip("Hidden in first person - otherwise the camera sits inside the capsule mesh.")]
        [SerializeField] private GameObject playerVisual;

        [Header("Behaviour")]
        [SerializeField] private Mode startMode = Mode.ThirdPerson;

        [Tooltip("Cinemachine picks the highest-priority camera. These just need to differ.")]
        [SerializeField] private int activePriority = 20;
        [SerializeField] private int inactivePriority = 0;

        [SerializeField] private bool logModeChanges = true;

        private PlayerInputHandler _input;

        public Mode CurrentMode { get; private set; }

        private void Awake()
        {
            _input = GetComponent<PlayerInputHandler>();

            if (playerMotor == null)
                playerMotor = GetComponent<PlayerMotor>();

            Apply(startMode);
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
