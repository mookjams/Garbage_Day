using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Capture and Apply for the scene layout.
    ///
    /// Capture is the half that never existed. Everything up to now went one way - the
    /// scripts built the scene, and any placement you changed by eye lasted until the
    /// next run. This reads the scene back into an asset, which is what makes moving
    /// something in the editor a decision rather than a suggestion.
    /// </summary>
    public static class GarbageDayLayoutTools
    {
        private const string AssetPath = "Assets/Settings/GarbageDayLayout.asset";

        /// <summary>
        /// What gets captured: the things a designer actually moves.
        ///
        /// Singletons by name, plus every child of the group roots. Deliberately not the
        /// whole scene - capturing every wheel and lid would bury the six placements that
        /// matter in three hundred that never change.
        /// </summary>
        private static readonly string[] Singletons =
        {
            "PlayerSpawn", "Player", "GarbageTruck", "DebugEmptyZone",
        };

        private static readonly string[] GroupRoots =
        {
            "GarbageBins", "TrashBags", "BinHomes", "Houses",
        };

        // ------------------------------------------------------------------

        [MenuItem("Garbage Day/Layout/Capture From Scene", false, -80)]
        public static void CaptureFromScene()
        {
            GarbageDayLayout layout = LoadOrCreate();

            int added = 0, updated = 0;

            foreach (Transform t in CollectTracked())
            {
                string path = PathOf(t);

                if (layout.Record(path, t.position, t.eulerAngles.RoundedForSanity())) added++;
                else updated++;
            }

            EditorUtility.SetDirty(layout);
            AssetDatabase.SaveAssets();

            Debug.Log($"[Garbage Day] Layout captured: {added} new, {updated} updated " +
                      $"({layout.Placements.Count} total) -> {AssetPath}\n" +
                      "This is now the saved arrangement. Build Everything will put things " +
                      "back here rather than at the positions baked into the setup scripts.\n" +
                      "Commit the .asset to keep it.", layout);

            Selection.activeObject = layout;
        }

        [MenuItem("Garbage Day/Layout/Apply To Scene", false, -79)]
        public static void ApplyToScene()
        {
            var layout = AssetDatabase.LoadAssetAtPath<GarbageDayLayout>(AssetPath);

            if (layout == null)
            {
                Debug.Log("[Garbage Day] No saved layout yet. Arrange the scene how you " +
                          "want it, then run Garbage Day > Layout > Capture From Scene.");
                return;
            }

            int moved = 0;
            var missing = new List<string>();

            foreach (GarbageDayLayout.Placement p in layout.Placements)
            {
                if (p == null || string.IsNullOrEmpty(p.Path)) continue;

                Transform t = FindByPath(p.Path);

                if (t == null)
                {
                    missing.Add(p.Path);
                    continue;
                }

                t.SetPositionAndRotation(p.Position, Quaternion.Euler(p.EulerAngles));
                moved++;
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());

            var report = new StringBuilder();
            report.Append($"[Garbage Day] Layout applied: {moved} objects repositioned.");

            if (missing.Count > 0)
            {
                report.Append($"\n{missing.Count} saved placement(s) had nowhere to go - " +
                              "the object doesn't exist in this scene:");

                for (int i = 0; i < missing.Count && i < 8; i++)
                    report.Append($"\n    {missing[i]}");

                if (missing.Count > 8) report.Append($"\n    ...and {missing.Count - 8} more");

                report.Append("\nThat's normal if you captured after adding objects by " +
                              "hand - Apply moves things, it can't create them.");
            }

            report.Append("\nSAVE THE SCENE.");
            Debug.Log(report.ToString());
        }

        [MenuItem("Garbage Day/Layout/Clear Saved Layout", false, -78)]
        public static void ClearSavedLayout()
        {
            var layout = AssetDatabase.LoadAssetAtPath<GarbageDayLayout>(AssetPath);
            if (layout == null) return;

            bool go = EditorUtility.DisplayDialog(
                "Clear saved layout?",
                $"Forgets all {layout.Placements.Count} saved placements.\n\n" +
                "Everything then goes back to the positions baked into the setup scripts " +
                "the next time you build.",
                "Clear it", "Cancel");

            if (!go) return;

            layout.Placements.Clear();
            EditorUtility.SetDirty(layout);
            AssetDatabase.SaveAssets();

            Debug.Log("[Garbage Day] Saved layout cleared.", layout);
        }

        /// <summary>
        /// Called by Build Everything. Silent when there's nothing saved, because a first
        /// build has no layout yet and that isn't a problem worth a warning.
        /// </summary>
        public static void ApplyIfCaptured()
        {
            if (AssetDatabase.LoadAssetAtPath<GarbageDayLayout>(AssetPath) == null) return;
            ApplyToScene();
        }

        // ------------------------------------------------------------------

        private static List<Transform> CollectTracked()
        {
            var found = new List<Transform>();

            foreach (string name in Singletons)
            {
                GameObject go = GameObject.Find(name);
                if (go != null) found.Add(go.transform);
            }

            foreach (string rootName in GroupRoots)
            {
                GameObject root = GameObject.Find(rootName);
                if (root == null) continue;

                for (int i = 0; i < root.transform.childCount; i++)
                    found.Add(root.transform.GetChild(i));
            }

            return found;
        }

        private static string PathOf(Transform t)
        {
            var parts = new List<string>();

            for (Transform cursor = t; cursor != null; cursor = cursor.parent)
                parts.Add(cursor.name);

            parts.Reverse();
            return string.Join("/", parts);
        }

        /// <summary>
        /// Resolves a hierarchy path.
        ///
        /// GameObject.Find handles paths, but only for ACTIVE objects - a bag that's been
        /// collected and deactivated would silently not be found. Walking it by hand
        /// avoids that.
        /// </summary>
        private static Transform FindByPath(string path)
        {
            string[] parts = path.Split('/');
            if (parts.Length == 0) return null;

            Transform current = null;

            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
            {
                if (root.name != parts[0]) continue;
                current = root.transform;
                break;
            }

            for (int i = 1; i < parts.Length && current != null; i++)
                current = current.Find(parts[i]);

            return current;
        }

        private static GarbageDayLayout LoadOrCreate()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GarbageDayLayout>(AssetPath);
            if (existing != null) return existing;

            if (!AssetDatabase.IsValidFolder("Assets/Settings"))
                AssetDatabase.CreateFolder("Assets", "Settings");

            var created = ScriptableObject.CreateInstance<GarbageDayLayout>();
            AssetDatabase.CreateAsset(created, AssetPath);
            AssetDatabase.SaveAssets();

            return created;
        }
    }

    internal static class LayoutMath
    {
        /// <summary>
        /// Trims float noise off Euler angles before they're written to disk.
        ///
        /// Quaternion round-tripping produces things like 359.99997, which then show as a
        /// diff every single time the asset is captured. Rounding keeps version control
        /// quiet about rotations nobody changed.
        /// </summary>
        public static Vector3 RoundedForSanity(this Vector3 euler)
        {
            return new Vector3(
                Mathf.Round(euler.x * 1000f) / 1000f,
                Mathf.Round(euler.y * 1000f) / 1000f,
                Mathf.Round(euler.z * 1000f) / 1000f);
        }
    }
}
