using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Cinemachine;
using GarbageDay.Player;
using GarbageDay.Utility;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only scaffolding: builds the first-person rig beside the existing third-person
    /// one and wires the runtime toggle.
    ///
    /// Throwaway, like the rest of the Setup menu. Delete along with CameraModeController
    /// once a perspective is chosen.
    /// </summary>
    public static class GarbageDayFirstPersonSetup
    {
        private const string InputAssetPath = "Assets/InputSystem_Actions.inputactions";
        private const string LookActionName = "Player/Look";
        private const string FirstPersonCameraName = "CM First Person Camera";
        private const string ThirdPersonCameraName = "CM FreeLook Camera";

        [MenuItem("Garbage Day/Setup/5. Add First Person Camera + Toggle", false, 5)]
        public static void CreateFirstPersonRig()
        {
            GameObject player = GameObject.Find("Player");
            if (player == null)
            {
                Debug.LogError("[Garbage Day] No 'Player' in this scene. Run setup steps 1-4 first.");
                return;
            }

            var motor = player.GetComponent<PlayerMotor>();
            if (motor == null)
            {
                Debug.LogError("[Garbage Day] Player has no PlayerMotor.");
                return;
            }

            // --- Eye-height target, separate from the third-person orbit target ------
            // Kept separate so tuning one rig never quietly moves the other.
            Transform eyeTarget = player.transform.Find("FirstPersonTarget");
            if (eyeTarget == null)
            {
                var eyeGo = new GameObject("FirstPersonTarget");
                Undo.RegisterCreatedObjectUndo(eyeGo, "Create First Person Target");
                eyeGo.transform.SetParent(player.transform, false);
                eyeGo.transform.localPosition = new Vector3(0f, 1.62f, 0f);
                eyeTarget = eyeGo.transform;
            }

            // --- The first-person camera ---------------------------------------------
            GameObject fpGo = GameObject.Find(FirstPersonCameraName);
            if (fpGo == null)
            {
                fpGo = new GameObject(FirstPersonCameraName);
                Undo.RegisterCreatedObjectUndo(fpGo, "Create First Person Camera");
            }

            var fpCamera = GetOrAdd<CinemachineCamera>(fpGo);
            fpCamera.Target.TrackingTarget = eyeTarget;

            // A script-created CinemachineCamera gets LensSettings.Default, which is
            // FieldOfView = 40. That is fine-to-stylish in third person but genuinely
            // bad in first person - 40 degrees reads as looking down a telescope and is
            // a classic cause of "first person feels wrong / makes me queasy".
            // Creating the camera via the GameObject menu would have inherited the Main
            // Camera's 60; by script we have to set it ourselves.
            fpCamera.Lens.FieldOfView = 70f;

            // Close near plane so the world doesn't clip when you back into a wall.
            fpCamera.Lens.NearClipPlane = 0.05f;

            // HardLockToTarget puts the camera exactly at the eye position, no smoothing.
            // Any damping here reads as motion sickness in first person.
            var hardLock = GetOrAdd<CinemachineHardLockToTarget>(fpGo);
            hardLock.Damping = 0f;

            var panTilt = GetOrAdd<CinemachinePanTilt>(fpGo);

            // World, not ParentObject. The body follows camera yaw in first person, so a
            // body-relative reference frame would feed the camera's own rotation back into
            // itself and the view would drift or spin.
            panTilt.ReferenceFrame = CinemachinePanTilt.ReferenceFrames.World;

            var fpAxis = GetOrAdd<CinemachineInputAxisController>(fpGo);
            fpAxis.SynchronizeControllers();
            WireLookAxes(fpAxis);

            // --- Faster blend --------------------------------------------------------
            // Cinemachine's default blend is 2 seconds, which is unusable for an A/B toggle.
            Camera mainCamera = Camera.main;
            if (mainCamera != null)
            {
                var brain = mainCamera.GetComponent<CinemachineBrain>();
                if (brain != null)
                {
                    brain.DefaultBlend = new CinemachineBlendDefinition(
                        CinemachineBlendDefinition.Styles.EaseInOut, 0.35f);
                    EditorUtility.SetDirty(brain);
                }
            }

            // --- Toggle controller ----------------------------------------------------
            var controller = player.GetComponent<CameraModeController>();
            if (controller == null)
                controller = Undo.AddComponent<CameraModeController>(player);

            GameObject tpGo = GameObject.Find(ThirdPersonCameraName);
            CinemachineCamera tpCamera = tpGo != null ? tpGo.GetComponent<CinemachineCamera>() : null;
            if (tpCamera == null)
                Debug.LogWarning($"[Garbage Day] Couldn't find '{ThirdPersonCameraName}'. " +
                                 "Assign the Third Person Camera field by hand.");

            Transform visual = player.transform.Find("Visual");

            var so = new SerializedObject(controller);
            so.FindProperty("thirdPersonCamera").objectReferenceValue = tpCamera;
            so.FindProperty("firstPersonCamera").objectReferenceValue = fpCamera;
            so.FindProperty("playerMotor").objectReferenceValue = motor;
            so.FindProperty("playerVisual").objectReferenceValue = visual != null ? visual.gameObject : null;

            // First person is the primary perspective now. Set explicitly rather than
            // relying on the C# default, because a component already in the scene keeps
            // whatever value was serialised when it was first added.
            so.FindProperty("startMode").enumValueIndex = (int)CameraModeController.Mode.FirstPerson;

            so.ApplyModifiedPropertiesWithoutUndo();

            Selection.activeGameObject = fpGo;
            EditorSceneManager.MarkSceneDirty(player.scene);

            Debug.Log("[Garbage Day] First-person rig created. Save the scene, press Play, " +
                      "and tap V to switch perspective.");
        }

        private static T GetOrAdd<T>(GameObject go) where T : Component
        {
            T component = go.GetComponent<T>();
            return component != null ? component : go.AddComponent<T>();
        }

        private static void WireLookAxes(CinemachineInputAxisController axisController)
        {
            InputActionReference lookRef = FindLookActionReference();
            if (lookRef == null)
            {
                Debug.LogWarning($"[Garbage Day] Couldn't find '{LookActionName}'. " +
                                 "Assign the Input Action fields by hand.");
                return;
            }

            foreach (var controller in axisController.Controllers)
            {
                switch (controller.Name)
                {
                    // PanTilt's axis names differ from OrbitalFollow's.
                    case "Look X (Pan)":
                        controller.Input.InputAction = lookRef;
                        controller.Input.Gain = 1f;
                        controller.Enabled = true;
                        break;

                    case "Look Y (Tilt)":
                        controller.Input.InputAction = lookRef;
                        controller.Input.Gain = -1f;
                        controller.Enabled = true;
                        break;

                    default:
                        controller.Input.InputAction = null;
                        controller.Enabled = false;
                        break;
                }
            }

            EditorUtility.SetDirty(axisController);
        }

        private static InputActionReference FindLookActionReference()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(InputAssetPath);
            if (assets == null) return null;

            foreach (Object asset in assets)
            {
                if (asset is InputActionReference reference && reference.name == LookActionName)
                    return reference;
            }

            foreach (Object asset in assets)
            {
                if (asset is InputActionReference reference
                    && reference.action != null
                    && reference.action.name == "Look"
                    && reference.action.actionMap != null
                    && reference.action.actionMap.name == "Player")
                {
                    return reference;
                }
            }

            return null;
        }
    }
}
