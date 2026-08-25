using System;
using System.Collections.Generic;
using UnityEngine;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Where everything sits, saved as an asset so it survives a rebuild.
    ///
    /// THE PROBLEM
    /// Positions were hardcoded in the setup scripts - the player spawn at (-32, 1.2, 0),
    /// bins at x = -28 + i*8, and so on. Move the spawn in the scene and it stayed moved
    /// only until the next time that step ran. The scene could be read FROM the scripts
    /// but never written back TO them, so any placement decision made by eye was on loan.
    ///
    /// This is the missing direction. Capture reads the scene into this asset; Apply puts
    /// it back. Because it's an asset it lives in version control, survives Build
    /// Everything, and can be handed to someone else along with the project.
    ///
    /// WHAT IT DOES NOT DO
    /// Move things, not create them. If you add a ninth bin by hand, capturing records
    /// the eight the setup script built plus your ninth - but a rebuild only makes eight,
    /// so the ninth has nowhere to be put back. Adding or removing objects still means
    /// changing the count in the setup script; this is for arranging what exists.
    /// </summary>
    public class GarbageDayLayout : ScriptableObject
    {
        /// <summary>One object's place in the world, keyed by where it sits in the hierarchy.</summary>
        [Serializable]
        public class Placement
        {
            [Tooltip("Hierarchy path from the scene root, e.g. 'GarbageBins/Bin_03'.\n\n" +
                     "A path rather than a bare name so two objects called 'Body' in " +
                     "different prefabs can never be confused for each other.")]
            public string Path;

            [Tooltip("World position to restore.")]
            public Vector3 Position;

            [Tooltip("World rotation to restore, in degrees.")]
            public Vector3 EulerAngles;
        }

        [Tooltip("Every placement captured from the scene.\n\n" +
                 "Safe to edit by hand if you want a position typed exactly rather than " +
                 "dragged - Apply reads whatever is here.\n\n" +
                 "Delete a row to stop that object being repositioned; it'll then keep " +
                 "whatever the setup script gives it.")]
        public List<Placement> Placements = new List<Placement>();

        [Tooltip("Notes for whoever picks this up. Not used by any code.")]
        [TextArea(2, 5)]
        public string Notes =
            "Captured from the scene by Garbage Day > Layout > Capture From Scene.\n" +
            "Applied automatically at the end of Build Everything.";

        /// <summary>Finds an existing row, or null.</summary>
        public Placement Find(string path)
        {
            foreach (Placement p in Placements)
            {
                if (p != null && p.Path == path) return p;
            }

            return null;
        }

        /// <summary>Adds or updates one row. Returns true if it was new.</summary>
        public bool Record(string path, Vector3 position, Vector3 eulerAngles)
        {
            Placement existing = Find(path);

            if (existing != null)
            {
                existing.Position = position;
                existing.EulerAngles = eulerAngles;
                return false;
            }

            Placements.Add(new Placement
            {
                Path = path,
                Position = position,
                EulerAngles = eulerAngles,
            });

            return true;
        }
    }
}
