using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Cinemachine;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only scaffolding that builds the Stage 1 third-person camera rig.
    ///
    /// Kept in its own file (separate from GarbageDaySetup.cs) because it is the only
    /// script that references Cinemachine. If Cinemachine is ever removed from the
    /// project, deleting this one file restores compilation.
    ///
    /// Throwaway. Delete once the camera rig is a prefab.
    /// </summary>
    public static class GarbageDayCameraSetup
    {
        private const string InputAssetPath = "Assets/InputSystem_Actions.inputactions";
        private const string LookActionName = "Player/Look";

        [MenuItem("Garbage Day/Setup/3. Create Cinemachine Camera", false, 3)]
        public static void CreateCinemachineCamera()
        {
            // --- Find what we need to attach to ------------------------------
            GameObject player = GameObject.Find("Player");
            if (player == null)
            {
                Debug.LogError("[Garbage Day] No GameObject called 'Player' in this scene. " +
                               "Run 'Garbage Day/Setup/2. Create Player' first.");
                return;
            }

            Transform trackingTarget = player.transform.Find("CameraTarget");
            if (trackingTarget == null)
            {
                Debug.LogError("[Garbage Day] Player has no 'CameraTarget' child. " +
                               "Re-run 'Garbage Day/Setup/2. Create Player'.");
                return;
            }

            Camera mainCamera = Camera.main;
            if (mainCamera == null)
            {
                Debug.LogError("[Garbage Day] No camera tagged 'MainCamera' in this scene.");
                return;
            }

            // --- CinemachineBrain lives on the real Unity camera --------------
            // Exactly one brain per rendering camera. At Stage 10 this must end up on the
            // LOCAL player's camera only, or every client will fight over the view.
            if (mainCamera.GetComponent<CinemachineBrain>() == null)
            {
                Undo.AddComponent<CinemachineBrain>(mainCamera.gameObject);
                Debug.Log("[Garbage Day] Added CinemachineBrain to the Main Camera.");
            }

            // --- The virtual camera -------------------------------------------
            var go = new GameObject("CM FreeLook Camera");
            Undo.RegisterCreatedObjectUndo(go, "Create Cinemachine Camera");
            go.transform.position = trackingTarget.position + new Vector3(0f, 2f, -5.5f);

            var cmCamera = go.AddComponent<CinemachineCamera>();

            // Track CameraTarget, never the Player root. The root rotates to face the
            // direction of travel, and the camera would inherit that spin.
            cmCamera.Target.TrackingTarget = trackingTarget;

            // --- Body: orbital follow ------------------------------------------
            var orbital = go.AddComponent<CinemachineOrbitalFollow>();
            orbital.OrbitStyle = CinemachineOrbitalFollow.OrbitStyles.ThreeRing;
            orbital.Orbits = new Cinemachine3OrbitRig.Settings
            {
                SplineCurvature = 0.5f,
                Top = new Cinemachine3OrbitRig.Orbit { Height = 5.0f, Radius = 3.5f },
                Center = new Cinemachine3OrbitRig.Orbit { Height = 2.0f, Radius = 5.5f },
                Bottom = new Cinemachine3OrbitRig.Orbit { Height = -0.3f, Radius = 3.5f }
            };

            // --- Aim: keep the target framed -----------------------------------
            go.AddComponent<CinemachineRotationComposer>();

            // --- Extension: don't let houses block the shot ---------------------
            var deoccluder = go.AddComponent<CinemachineDeoccluder>();
            deoccluder.MinimumDistanceFromTarget = 0.4f;

            // ObstacleAvoidance.Default is internal to Cinemachine, and this field has no
            // initializer of its own, so it must be filled in explicitly. Left at zeros,
            // MaximumEffort = 0 would silently disable deocclusion entirely.
            // Values below mirror Cinemachine's own defaults, with a smaller camera radius.
            deoccluder.AvoidObstacles = new CinemachineDeoccluder.ObstacleAvoidance
            {
                Enabled = true,
                DistanceLimit = 0f,
                MinimumOcclusionTime = 0f,
                CameraRadius = 0.2f,
                Strategy = CinemachineDeoccluder.ObstacleAvoidance.ResolutionStrategy.PullCameraForward,
                MaximumEffort = 4,
                SmoothingTime = 0f,
                Damping = 0.4f,
                DampingWhenOccluded = 0.2f
            };

            // ShotQualityEvaluation is left alone - it has a public field initializer
            // that already sets sensible defaults when the component is added.

            // Never treat the player's own capsule as an obstacle to see past.
            int playerLayer = LayerMask.NameToLayer("Player");
            deoccluder.CollideAgainst = playerLayer >= 0 ? ~(1 << playerLayer) : ~0;

            // --- Input ----------------------------------------------------------
            var axisController = go.AddComponent<CinemachineInputAxisController>();

            // Populates one Controller per drivable axis found on this GameObject.
            // Must run after OrbitalFollow is attached.
            axisController.SynchronizeControllers();

            InputActionReference lookRef = FindLookActionReference();
            if (lookRef == null)
            {
                Debug.LogWarning($"[Garbage Day] Could not find the '{LookActionName}' action in " +
                                 $"{InputAssetPath}. Assign the Input Action fields on " +
                                 "Cinemachine Input Axis Controller by hand.");
            }

            int wired = 0;
            foreach (var controller in axisController.Controllers)
            {
                switch (controller.Name)
                {
                    case "Look Orbit X":
                        controller.Input.InputAction = lookRef;
                        controller.Input.Gain = 1f;
                        controller.Enabled = true;
                        wired++;
                        break;

                    case "Look Orbit Y":
                        controller.Input.InputAction = lookRef;
                        // Negative gain is how Cinemachine inverts an axis. There is no
                        // "invert" checkbox - if look feels wrong, flip this sign.
                        controller.Input.Gain = -1f;
                        controller.Enabled = true;
                        wired++;
                        break;

                    default:
                        // "Orbit Scale" is camera zoom. Not part of Stage 1.
                        controller.Input.InputAction = null;
                        controller.Enabled = false;
                        break;
                }
            }

            EditorUtility.SetDirty(axisController);
            EditorUtility.SetDirty(cmCamera);

            Selection.activeGameObject = go;
            EditorSceneManager.MarkSceneDirty(go.scene);

            Debug.Log($"[Garbage Day] Cinemachine camera created, tracking '{trackingTarget.name}'. " +
                      $"{wired} look axes wired. Save the scene and press Play.");
        }

        /// <summary>
        /// Input Action References live as sub-assets inside the .inputactions file,
        /// named "Map/Action". This is the same lookup Cinemachine's own editor uses.
        /// </summary>
        private static InputActionReference FindLookActionReference()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath(InputAssetPath);
            if (assets == null) return null;

            // Preferred: match the sub-asset name directly.
            foreach (Object asset in assets)
            {
                if (asset is InputActionReference reference && reference.name == LookActionName)
                    return reference;
            }

            // Fallback: inspect the underlying action, in case naming ever changes.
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
