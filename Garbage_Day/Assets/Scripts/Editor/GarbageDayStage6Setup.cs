using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.Cinemachine;
using GarbageDay.Vehicle;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only scaffolding for Stage 6: makes the truck's driver seat interactable
    /// and turns off the Stage 5 debug driving.
    /// </summary>
    public static class GarbageDayStage6Setup
    {
        [MenuItem("Garbage Day/Setup/10. Make Driver Seat Interactable", false, 10)]
        public static void SetupDriverSeat()
        {
            GameObject truckGo = GameObject.Find("GarbageTruck");
            if (truckGo == null)
            {
                Debug.LogError("[Garbage Day] No 'GarbageTruck' in this scene. Run step 9 first.");
                return;
            }

            var truck = truckGo.GetComponent<TruckController>();
            Transform seat = truckGo.transform.Find("DriverSeat");
            Transform exit = truckGo.transform.Find("DriverExitPoint");

            if (truck == null || seat == null || exit == null)
            {
                Debug.LogError("[Garbage Day] Truck is missing TruckController, DriverSeat or " +
                               "DriverExitPoint. Delete GarbageTruck and re-run step 9.");
                return;
            }

            // --- Make the seat targetable -------------------------------------
            // A TRIGGER collider: PlayerInteractor's cast uses
            // QueryTriggerInteraction.Collide so it still detects it, but it won't
            // physically block the player climbing past the cab.
            var box = seat.GetComponent<BoxCollider>();
            if (box == null) box = Undo.AddComponent<BoxCollider>(seat.gameObject);
            box.isTrigger = true;
            box.size = new Vector3(1.3f, 1.5f, 1.3f);
            box.center = Vector3.zero;

            var driverSeat = seat.GetComponent<DriverSeat>();
            if (driverSeat == null) driverSeat = Undo.AddComponent<DriverSeat>(seat.gameObject);

            // The first-person PanTilt, so the view turns with the cab while driving.
            CinemachinePanTilt panTilt = null;
            GameObject fpCamera = GameObject.Find("CM First Person Camera");
            if (fpCamera != null) panTilt = fpCamera.GetComponent<CinemachinePanTilt>();

            if (panTilt == null)
            {
                Debug.LogWarning("[Garbage Day] Couldn't find the first-person camera's Pan Tilt. " +
                                 "Driving still works, but the view won't turn with the truck " +
                                 "through corners.");
            }

            var so = new SerializedObject(driverSeat);
            so.FindProperty("truck").objectReferenceValue = truck;
            so.FindProperty("seatAnchor").objectReferenceValue = seat;
            so.FindProperty("exitPoint").objectReferenceValue = exit;
            so.FindProperty("firstPersonPanTilt").objectReferenceValue = panTilt;
            so.ApplyModifiedPropertiesWithoutUndo();

            // --- Turn off Stage 5's debug driving -------------------------------
            // Otherwise the truck responds to WASD while you're walking around, which
            // looks exactly like a haunted vehicle.
            var truckSo = new SerializedObject(truck);
            SerializedProperty debugDrive = truckSo.FindProperty("debugDriveWithoutPlayer");
            bool wasDebugDriving = debugDrive.boolValue;
            debugDrive.boolValue = false;
            truckSo.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(truckGo.scene);

            Debug.Log("[Garbage Day] Driver seat is interactable" +
                      (wasDebugDriving ? ", and debug driving is now off" : "") +
                      ". Save the scene, then walk to the driver's side and press E.");
        }
    }
}
