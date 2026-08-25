using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Renames the generated hierarchy to say what each object DOES.
    ///
    /// WHY
    /// The old names described where things sat rather than what they were for, and two
    /// of them actively misled. "Contents" sounded like the rubbish that spills out; it
    /// is in fact a cosmetic blob that hides when a bin is emptied. "TrashHolder" was the
    /// one that actually spawns rubbish. Someone reading the prefab cold - an artist
    /// picking this up without the conversation that produced it - would reasonably get
    /// that backwards.
    ///
    /// WHAT THIS IS FOR
    /// The setup scripts now build with the new names, but that only helps a scene built
    /// from scratch. This renames what is ALREADY in your prefabs and scene, so you keep
    /// everything you've tuned instead of rebuilding to get better labels.
    ///
    /// Prefab ASSETS are edited directly rather than their instances. Renaming a child on
    /// an instance would record a per-instance override, so eight bins would carry eight
    /// copies of the same rename and the prefab itself would still say the old thing.
    /// </summary>
    public static class GarbageDayNaming
    {
        /// <summary>
        /// Old name to new name. Also the single written-down record of the convention,
        /// which is the bit worth keeping once someone else is editing these.
        /// </summary>
        private static readonly (string Old, string New, string Means)[] Renames =
        {
            ("Visual",      "Model",          "the mesh an artist replaces"),
            ("Contents",    "FullVisual",     "shown only while it still needs collecting"),
            ("TrashHolder", "RubbishSpawner", "spawns the loose rubbish that spills out"),
        };

        [MenuItem("Garbage Day/Setup/22. Apply Object Naming", false, 22)]
        public static void ApplyNaming()
        {
            int inPrefabs = RenameInPrefabs();
            int inScene = RenameInOpenScene();

            AssetDatabase.SaveAssets();

            var legend = new List<string>();
            foreach ((string old, string now, string means) in Renames)
                legend.Add($"    {old,-12} -> {now,-15} {means}");

            Debug.Log($"[Garbage Day] Renamed {inPrefabs} objects across the prefabs and " +
                      $"{inScene} loose objects in the scene.\n" +
                      string.Join("\n", legend) + "\n" +
                      "Serialized references are by object, not by name, so nothing needed " +
                      "re-assigning.\n" +
                      "SAVE THE SCENE.");
        }

        /// <summary>
        /// Edits the prefab assets themselves.
        ///
        /// LoadPrefabContents gives a throwaway scene containing the prefab's real
        /// hierarchy; changes only stick if SaveAsPrefabAsset is called before unloading,
        /// and the contents MUST be unloaded either way or the editor leaks a hidden
        /// scene per prefab.
        /// </summary>
        private static int RenameInPrefabs()
        {
            string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" });
            int renamed = 0;

            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                GameObject contents = PrefabUtility.LoadPrefabContents(path);

                if (contents == null) continue;

                try
                {
                    int n = RenameRecursive(contents.transform);

                    if (n > 0)
                    {
                        PrefabUtility.SaveAsPrefabAsset(contents, path);
                        renamed += n;
                    }
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(contents);
                }
            }

            return renamed;
        }

        /// <summary>
        /// Catches whatever isn't in a prefab - the debug empty zone, and anything else
        /// left loose.
        ///
        /// Prefab instances are skipped deliberately: their names come from the asset,
        /// which the pass above already fixed, and renaming them here would only create
        /// overrides that mask it.
        /// </summary>
        private static int RenameInOpenScene()
        {
            int renamed = 0;

            foreach (GameObject root in UnityEngine.SceneManagement.SceneManager
                         .GetActiveScene().GetRootGameObjects())
            {
                if (PrefabUtility.IsPartOfPrefabInstance(root)) continue;
                renamed += RenameRecursive(root.transform, skipPrefabInstances: true);
            }

            if (renamed > 0)
                EditorSceneManager.MarkSceneDirty(
                    UnityEngine.SceneManagement.SceneManager.GetActiveScene());

            return renamed;
        }

        private static int RenameRecursive(Transform t, bool skipPrefabInstances = false)
        {
            int renamed = 0;

            foreach ((string old, string now, string _) in Renames)
            {
                if (t.name != old) continue;

                t.name = now;
                renamed++;
                break;
            }

            for (int i = 0; i < t.childCount; i++)
            {
                Transform child = t.GetChild(i);

                if (skipPrefabInstances && PrefabUtility.IsPartOfPrefabInstance(child.gameObject))
                    continue;

                renamed += RenameRecursive(child, skipPrefabInstances);
            }

            return renamed;
        }
    }
}
