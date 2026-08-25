using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Refits an object's BoxCollider to whatever meshes it actually has.
    ///
    /// WHY THIS KEEPS MATTERING
    /// Swap a placeholder mesh for a real model and nothing tells you the collider is now
    /// wrong. The object visibly floats or sinks, which you notice - but the collider is
    /// also what PlayerCarry.CanReach measures to, and what a trash bag's burst test
    /// collides with. So a stale collider silently moves the grab prompt and changes how
    /// easily bags split, and neither of those looks like a collider problem when you hit
    /// it. Fitting the collider fixes all three at once.
    ///
    /// Bounds are gathered from the MESHES, not from Renderer.bounds, because renderer
    /// bounds are a world-space AABB - rotate a child and it inflates. Mesh bounds pushed
    /// through the child-to-root matrix give the real extent in the root's own space.
    /// </summary>
    public static class GarbageDayColliderFit
    {
        [MenuItem("Garbage Day/Fit Collider To Model", false, -70)]
        public static void FitSelection()
        {
            GameObject target = Selection.activeGameObject;

            if (target == null)
            {
                Debug.LogWarning("[Garbage Day] Select the ROOT of the object first - the " +
                                 "one carrying the Rigidbody and BoxCollider.");
                return;
            }

            Fit(target);
        }

        [MenuItem("Garbage Day/Fit Collider To Model", true)]
        private static bool FitSelectionValidate() => Selection.activeGameObject != null;

        public static void Fit(GameObject root)
        {
            var box = root.GetComponent<BoxCollider>();

            if (box == null)
            {
                Debug.LogWarning($"[Garbage Day] '{root.name}' has no BoxCollider on its " +
                                 "root. The collider belongs on the root, with the " +
                                 "Rigidbody - a collider on a child mesh is invisible to " +
                                 "Collectable, which looks for one on the root only.", root);
                return;
            }

            var used = new List<string>();

            if (!TryGetLocalBounds(root.transform, used, out Bounds bounds))
            {
                Debug.LogWarning($"[Garbage Day] '{root.name}' has no active mesh to fit " +
                                 "to. Is the model hidden, or is it a skinned mesh?", root);
                return;
            }

            Vector3 oldSize = box.size, oldCentre = box.center;

            Undo.RecordObject(box, "Fit Collider To Model");
            box.center = bounds.center;
            box.size = bounds.size;
            EditorUtility.SetDirty(box);

            float restedAt = bounds.center.y - bounds.size.y * 0.5f;

            Debug.Log($"[Garbage Day] Fitted '{root.name}' collider to {used.Count} mesh(es): " +
                      $"{string.Join(", ", used)}\n" +
                      $"    size    {oldSize}  ->  {box.size}\n" +
                      $"    center  {oldCentre}  ->  {box.center}\n" +
                      $"    the object will now rest with its root {-restedAt:F3}m above the ground\n" +
                      (used.Count > 1
                          ? "NOTE: more than one mesh was included. If a placeholder is still " +
                            "in there, delete it and run this again.\n"
                          : "") +
                      "Also worth re-checking Centre Of Mass and GripPoint - both were " +
                      "positioned for the old shape.", root);
        }

        /// <summary>
        /// Combined mesh extent, expressed in the root's local space.
        ///
        /// Only ACTIVE renderers count. A leftover placeholder left switched on would
        /// otherwise quietly inflate the box, and a collider bigger than the thing you can
        /// see is worse than one that's simply stale - at least a stale one is consistent.
        /// </summary>
        private static bool TryGetLocalBounds(Transform root, List<string> used, out Bounds bounds)
        {
            bounds = default;
            bool any = false;

            Matrix4x4 toRoot = root.worldToLocalMatrix;

            foreach (MeshFilter filter in root.GetComponentsInChildren<MeshFilter>(false))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null) continue;

                var renderer = filter.GetComponent<Renderer>();
                if (renderer == null || !renderer.enabled) continue;

                Matrix4x4 childToRoot = toRoot * filter.transform.localToWorldMatrix;
                Bounds mb = mesh.bounds;

                // All eight corners, not just min and max: a rotated child's extreme
                // point in root space is often a corner neither of those describes.
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3(
                        (i & 1) == 0 ? mb.min.x : mb.max.x,
                        (i & 2) == 0 ? mb.min.y : mb.max.y,
                        (i & 4) == 0 ? mb.min.z : mb.max.z);

                    Vector3 p = childToRoot.MultiplyPoint3x4(corner);

                    if (!any) { bounds = new Bounds(p, Vector3.zero); any = true; }
                    else bounds.Encapsulate(p);
                }

                used.Add(filter.name);
            }

            return any;
        }
    }
}
