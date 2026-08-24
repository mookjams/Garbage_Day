using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only prep for Stage 10: saves the Player as a prefab.
    ///
    /// Netcode for GameObjects spawns PREFABS, not scene objects - a networked player has
    /// to exist as an asset before it can be instantiated per client. Doing this now, while
    /// the player is still simple, is far cheaper than doing it after networking code is
    /// tangled through it.
    /// </summary>
    public static class GarbageDayStage10Prep
    {
        private const string PrefabFolder = "Assets/Prefabs";
        private const string PrefabPath = PrefabFolder + "/Player.prefab";

        [MenuItem("Garbage Day/Setup/13. Save Player As Prefab", false, 13)]
        public static void SavePlayerPrefab()
        {
            GameObject player = GameObject.Find("Player");
            if (player == null)
            {
                Debug.LogError("[Garbage Day] No 'Player' in this scene. Run step 2 first.");
                return;
            }

            if (!AssetDatabase.IsValidFolder(PrefabFolder))
                AssetDatabase.CreateFolder("Assets", "Prefabs");

            // SaveAsPrefabAssetAndConnect, not SaveAsPrefabAsset: the scene object becomes
            // an INSTANCE of the new prefab. Otherwise the scene keeps a disconnected copy
            // and edits to one silently stop reaching the other.
            GameObject prefab = PrefabUtility.SaveAsPrefabAssetAndConnect(
                player, PrefabPath, InteractionMode.UserAction, out bool success);

            if (!success || prefab == null)
            {
                Debug.LogError("[Garbage Day] Failed to save the Player prefab.");
                return;
            }

            EditorSceneManager.MarkSceneDirty(player.scene);
            Selection.activeObject = prefab;

            Debug.Log($"[Garbage Day] Saved {PrefabPath}, and the scene Player is now an " +
                      "instance of it.\n" +
                      "Camera references were deliberately left unassigned in the prefab - " +
                      "a prefab asset can't reference scene objects, so CameraModeController " +
                      "finds and claims the rigs at runtime instead.", prefab);

            ReportDroppedSceneReferences(player, prefab);
        }

        /// <summary>
        /// Lists references that were set on the scene object but came through null in the
        /// prefab asset - i.e. they pointed at something in the scene.
        ///
        /// Unity drops these silently. The first symptom is a spawned player with no
        /// camera, which is a miserable thing to debug at Stage 10.
        ///
        /// Compares the two objects directly rather than inspecting the prefab alone.
        /// The obvious single-object approach uses
        /// SerializedProperty.objectReferenceInstanceIDValue, which Unity 6 marks obsolete
        /// as an ERROR - and one compile error takes down the whole editor assembly, so
        /// every Garbage Day menu disappears rather than just this one.
        /// </summary>
        private static void ReportDroppedSceneReferences(GameObject sceneObject, GameObject prefab)
        {
            MonoBehaviour[] sceneComponents = sceneObject.GetComponentsInChildren<MonoBehaviour>(true);
            MonoBehaviour[] prefabComponents = prefab.GetComponentsInChildren<MonoBehaviour>(true);

            if (sceneComponents.Length != prefabComponents.Length)
            {
                Debug.Log("[Garbage Day] Component counts differ between scene and prefab; " +
                          "skipping the dropped-reference audit.");
                return;
            }

            int dropped = 0;

            for (int i = 0; i < sceneComponents.Length; i++)
            {
                MonoBehaviour sceneComponent = sceneComponents[i];
                MonoBehaviour prefabComponent = prefabComponents[i];
                if (sceneComponent == null || prefabComponent == null) continue;

                SerializedProperty scenePropertyIterator = new SerializedObject(sceneComponent).GetIterator();
                var prefabSerialized = new SerializedObject(prefabComponent);

                while (scenePropertyIterator.NextVisible(true))
                {
                    if (scenePropertyIterator.propertyType != SerializedPropertyType.ObjectReference) continue;
                    if (scenePropertyIterator.objectReferenceValue == null) continue;

                    SerializedProperty prefabProperty =
                        prefabSerialized.FindProperty(scenePropertyIterator.propertyPath);

                    if (prefabProperty == null) continue;
                    if (prefabProperty.objectReferenceValue != null) continue;

                    Debug.LogWarning(
                        $"[Garbage Day] '{sceneComponent.GetType().Name}." +
                        $"{scenePropertyIterator.propertyPath}' pointed at a scene object " +
                        "and is null in the prefab. It must be resolved at runtime.", prefab);
                    dropped++;
                }
            }

            Debug.Log(dropped == 0
                ? "[Garbage Day] No dropped scene references in the prefab."
                : $"[Garbage Day] {dropped} reference(s) dropped - see warnings above.");
        }
    }
}
