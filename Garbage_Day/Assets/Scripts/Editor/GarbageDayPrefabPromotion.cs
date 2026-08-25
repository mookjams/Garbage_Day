using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using GarbageDay.Bins;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Turns the generated street into prefabs and instances.
    ///
    /// THE PROBLEM THIS SOLVES
    /// Every bin, bag and home marker was an independently built GameObject - 24 loose
    /// copies of three designs. Changing the bin meant regenerating all eight, any
    /// Inspector tweak was lost on the next rebuild, and swapping in a real model meant
    /// editing generator code rather than dragging a mesh into a prefab.
    ///
    /// WHY PROMOTE RATHER THAN REWRITE THE GENERATORS
    /// The generators are tested and their output is known-good. Rewriting five of them
    /// to author prefabs directly would risk all of that at once. Instead this takes the
    /// FIRST of each family as the canonical copy, saves it as a prefab, and replaces its
    /// siblings with instances at their recorded positions. The generators are untouched,
    /// and this works on the street already in your scene - no rebuild required.
    ///
    /// WHAT IS DELIBERATELY NOT PROMOTED
    /// The truck. DriverSeat.firstPersonPanTilt points at the CM First Person Camera,
    /// which lives outside the truck, and a prefab asset cannot hold a scene reference -
    /// promoting it would quietly null that field. There is also exactly one truck, so a
    /// prefab buys none of the edit-one-update-many leverage that makes this worth doing
    /// for bins. Worth revisiting if a second vehicle ever appears.
    /// </summary>
    public static class GarbageDayPrefabPromotion
    {
        private const string PrefabFolder = "Assets/Prefabs";

        [MenuItem("Garbage Day/Setup/20. Promote To Prefabs", false, 20)]
        public static void PromoteToPrefabs()
        {
            if (!AssetDatabase.IsValidFolder(PrefabFolder))
                AssetDatabase.CreateFolder("Assets", "Prefabs");

            int bins = Promote("GarbageBins", "Bin");
            int bags = Promote("TrashBags", "TrashBag");
            int homes = Promote("BinHomes", "BinHomeMarker");

            // Must run AFTER both, because each marker points at a specific bin and both
            // ends of that reference get replaced by this process.
            int relinked = RelinkMarkers();

            MarkDirty();

            Debug.Log($"[Garbage Day] Promoted to prefabs: {bins} bins, {bags} bags, " +
                      $"{homes} home markers ({relinked} markers relinked to their bin).\n" +
                      "Assets/Prefabs now holds Bin, TrashBag and BinHomeMarker. Edit one " +
                      "and every instance in the street updates.\n" +
                      "The truck is deliberately NOT a prefab - it references the first " +
                      "person camera, which a prefab asset can't hold.\n" +
                      "SAVE THE SCENE.");
        }

        /// <summary>
        /// Saves the first child of a group as a prefab, then rebuilds its siblings as
        /// instances of it.
        ///
        /// Positions and rotations are captured BEFORE anything is destroyed, because a
        /// destroyed Transform can't be asked where it used to be.
        /// </summary>
        private static int Promote(string rootName, string prefabName)
        {
            GameObject rootGo = GameObject.Find(rootName);
            if (rootGo == null)
            {
                Debug.LogWarning($"[Garbage Day] No '{rootName}' in this scene - skipping.");
                return 0;
            }

            Transform root = rootGo.transform;
            if (root.childCount == 0) return 0;

            var children = new List<Transform>();
            for (int i = 0; i < root.childCount; i++) children.Add(root.GetChild(i));

            // Sorted so the canonical copy is Bin_01 rather than whichever happens to be
            // first in the hierarchy.
            children.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

            if (PrefabUtility.IsPartOfPrefabInstance(children[0].gameObject))
            {
                Debug.Log($"[Garbage Day] '{rootName}' is already prefab instances - " +
                          "nothing to do.");
                return 0;
            }

            // Snapshot every placement first. After this we're free to destroy.
            var names = new List<string>();
            var positions = new List<Vector3>();
            var rotations = new List<Quaternion>();

            foreach (Transform child in children)
            {
                names.Add(child.name);
                positions.Add(child.position);
                rotations.Add(child.rotation);
            }

            string path = $"{PrefabFolder}/{prefabName}.prefab";

            // SaveAsPrefabAssetAndConnect, not SaveAsPrefabAsset: the scene object becomes
            // an INSTANCE of the new prefab rather than a disconnected twin of it.
            GameObject prefab = PrefabUtility.SaveAsPrefabAssetAndConnect(
                children[0].gameObject, path, InteractionMode.AutomatedAction, out bool ok);

            if (!ok || prefab == null)
            {
                Debug.LogError($"[Garbage Day] Failed to save '{path}'. Leaving '{rootName}' alone.");
                return 0;
            }

            // Destroy the old siblings before instantiating replacements, so sibling
            // indices land in a readable order rather than interleaved.
            for (int i = 1; i < children.Count; i++)
            {
                if (children[i] != null) Object.DestroyImmediate(children[i].gameObject);
            }

            for (int i = 1; i < names.Count; i++)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
                instance.name = names[i];
                instance.transform.SetPositionAndRotation(positions[i], rotations[i]);
                instance.transform.SetSiblingIndex(i);
            }

            // The canonical one may have drifted from index 0 during all that.
            children[0].SetSiblingIndex(0);
            children[0].name = names[0];

            return names.Count;
        }

        /// <summary>
        /// Points every home marker back at its own bin.
        ///
        /// BinHomeMarker.bin is a reference to another scene object, which is exactly the
        /// thing a prefab asset cannot store - it is nulled in the asset by design. So it
        /// has to be set per instance, after both families have been replaced.
        ///
        /// The pairing is by name: Home_03 belongs to Bin_03, which is how the marker
        /// setup named them in the first place.
        /// </summary>
        private static int RelinkMarkers()
        {
            BinHomeMarker[] markers = Object.FindObjectsByType<BinHomeMarker>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            if (markers.Length == 0) return 0;

            // Index the bins by name once, rather than searching the scene per marker.
            var binsByName = new Dictionary<string, GarbageBin>();

            foreach (GarbageBin bin in Object.FindObjectsByType<GarbageBin>(
                         FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                binsByName[bin.name] = bin;
            }

            int relinked = 0;

            foreach (BinHomeMarker marker in markers)
            {
                string binName = "Bin_" + marker.name.Replace("Home_", string.Empty);

                if (!binsByName.TryGetValue(binName, out GarbageBin bin) || bin == null)
                {
                    Debug.LogWarning($"[Garbage Day] '{marker.name}' has no matching " +
                                     $"'{binName}' - its slot will never read as filled.", marker);
                    continue;
                }

                var so = new SerializedObject(marker);
                so.FindProperty("bin").objectReferenceValue = bin;
                so.ApplyModifiedPropertiesWithoutUndo();

                relinked++;
            }

            return relinked;
        }

        private static void MarkDirty()
        {
            EditorSceneManager.MarkSceneDirty(
                UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        }
    }
}
