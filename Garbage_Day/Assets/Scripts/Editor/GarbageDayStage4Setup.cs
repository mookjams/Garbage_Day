using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using GarbageDay.Bins;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only scaffolding for Stage 4.
    ///
    /// Upgrades bins that already exist in the scene with a Contents visual, and drops a
    /// test zone in the street so FULL -> EMPTY can be exercised before the truck exists.
    ///
    /// Throwaway. The zone goes away at Stage 7 when the truck's rear collection point
    /// takes over.
    /// </summary>
    public static class GarbageDayStage4Setup
    {
        private const string MaterialFolder = "Assets/Materials/Prototype";
        private const string ContentsName = "Contents";

        [MenuItem("Garbage Day/Setup/7. Add Bin Contents + Test Empty Zone", false, 7)]
        public static void SetupBinState()
        {
            // FindObjectsInactive.Include so a bin that's been disabled for testing still
            // gets upgraded rather than silently skipped.
            GarbageBin[] bins = Object.FindObjectsByType<GarbageBin>(
                FindObjectsInactive.Include, FindObjectsSortMode.None);

            if (bins.Length == 0)
            {
                Debug.LogError("[Garbage Day] No bins in this scene. Run step 6 first.");
                return;
            }

            Material contentsMat = GetOrCreateMaterial("Proto_BinContents", new Color(0.42f, 0.35f, 0.22f));

            int added = 0;
            foreach (GarbageBin bin in bins)
            {
                if (AddContentsTo(bin, contentsMat)) added++;
            }

            BuildTestZone();

            EditorSceneManager.MarkSceneDirty(bins[0].gameObject.scene);
            Debug.Log($"[Garbage Day] Stage 4 ready. Added contents to {added} of {bins.Length} bins. " +
                      "Save the scene, then carry a bin into the blue zone by the kerb.");
        }

        private static bool AddContentsTo(GarbageBin bin, Material material)
        {
            Transform existing = bin.transform.Find(ContentsName);

            if (existing == null)
            {
                GameObject contents = GameObject.CreatePrimitive(PrimitiveType.Cube);
                contents.name = ContentsName;
                contents.transform.SetParent(bin.transform, false);

                // Sits just below the rim so it reads as rubbish filling the bin rather
                // than a lid sitting on top.
                contents.transform.localPosition = new Vector3(0f, 0.34f, 0f);
                contents.transform.localScale = new Vector3(0.50f, 0.16f, 0.60f);

                // Visual only. A collider here would fight the bin's own box.
                Object.DestroyImmediate(contents.GetComponent<Collider>());

                var renderer = contents.GetComponent<Renderer>();
                if (renderer != null && material != null) renderer.sharedMaterial = material;

                existing = contents.transform;
            }

            var so = new SerializedObject(bin);
            SerializedProperty prop = so.FindProperty("contentsVisual");

            bool changed = prop.objectReferenceValue != existing;
            prop.objectReferenceValue = existing;
            so.ApplyModifiedPropertiesWithoutUndo();

            return changed;
        }

        private const float ZoneWidth = 3f;
        private const float ZoneHeight = 2.2f;
        private const float ZoneCentreY = 1.1f;

        private static void BuildTestZone()
        {
            GameObject zone = GameObject.Find("DebugEmptyZone");

            if (zone == null)
            {
                zone = new GameObject("DebugEmptyZone");
                Undo.RegisterCreatedObjectUndo(zone, "Create Debug Empty Zone");

                // Mid-street on the road: a short carry from any bin, but not somewhere
                // you'd blunder into by accident.
                zone.transform.position = new Vector3(0f, ZoneCentreY, 0f);

                var box = zone.AddComponent<BoxCollider>();
                box.isTrigger = true;
                box.size = new Vector3(ZoneWidth, ZoneHeight, ZoneWidth);

                zone.AddComponent<DebugEmptyZone>();
            }

            // Upgrade path: an existing zone from before the marker existed gets the
            // visuals added rather than being skipped.
            if (zone.transform.Find("Visual") != null)
            {
                Debug.Log("[Garbage Day] Test empty zone already has its marker.");
                return;
            }

            BuildZoneMarker(zone.transform);
        }

        /// <summary>
        /// Real geometry, not Gizmos. Gizmos draw only in the Scene view, so a
        /// Gizmo-only zone is invisible in the Game view - which is where you actually
        /// need to see it while carrying a bin.
        /// </summary>
        private static void BuildZoneMarker(Transform zone)
        {
            Material padMat = GetOrCreateEmissiveMaterial("Proto_ZonePad", new Color(0.16f, 0.55f, 0.75f));
            Material postMat = GetOrCreateEmissiveMaterial("Proto_ZonePost", new Color(0.20f, 0.70f, 0.95f));
            Material volumeMat = GetOrCreateTransparentMaterial("Proto_ZoneVolume", new Color(0.25f, 0.75f, 1f, 0.13f));

            var visual = new GameObject("Visual");
            visual.transform.SetParent(zone, false);

            float half = ZoneWidth * 0.5f;

            // Flat pad on the road. Sits a few mm above the surface to avoid z-fighting
            // with the road mesh.
            MakePart(visual.transform, "Pad",
                new Vector3(0f, -ZoneCentreY + 0.03f, 0f),
                new Vector3(ZoneWidth, 0.04f, ZoneWidth), padMat);

            // Corner posts. These are what make the zone readable from INSIDE it - in
            // first person, standing on the pad, a flat marker on the floor is out of
            // view the moment you look up.
            float postInset = half - 0.08f;
            for (int i = 0; i < 4; i++)
            {
                float x = (i is 0 or 1) ? -postInset : postInset;
                float z = (i is 0 or 3) ? -postInset : postInset;

                MakePart(visual.transform, $"Post_{i + 1}",
                    new Vector3(x, 0f, z),
                    new Vector3(0.1f, ZoneHeight, 0.1f), postMat);
            }

            // Translucent body so the trigger's actual volume is visible in 3D.
            MakePart(visual.transform, "Volume",
                Vector3.zero,
                new Vector3(ZoneWidth, ZoneHeight, ZoneWidth), volumeMat);

            Debug.Log("[Garbage Day] Built in-game marker for the empty zone.");
        }

        private static void MakePart(Transform parent, string name, Vector3 localPosition,
                                     Vector3 localScale, Material material)
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;

            // Visual only - the zone's own trigger does the detecting. A solid collider
            // here would physically block the bins we're trying to let in.
            Object.DestroyImmediate(part.GetComponent<Collider>());

            var renderer = part.GetComponent<Renderer>();
            if (renderer != null && material != null) renderer.sharedMaterial = material;
        }

        /// <summary>
        /// Opaque URP Lit material with emission enabled, so DebugEmptyZone can drive
        /// _EmissionColor at runtime to flash it.
        /// </summary>
        private static Material GetOrCreateEmissiveMaterial(string name, Color color)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Material material = NewUrpMaterial(color);
            if (material == null) return null;

            // Without the keyword the emission colour is ignored entirely, however
            // bright you set it.
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            material.SetColor("_EmissionColor", color * 2.5f);

            EnsureFolders();
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>
        /// Transparent URP Lit material.
        ///
        /// URP doesn't expose a "make this transparent" call - the surface type is a
        /// combination of a float, two blend modes, depth write and a shader keyword.
        /// Setting only the colour alpha does nothing; the material stays opaque.
        /// </summary>
        private static Material GetOrCreateTransparentMaterial(string name, Color color)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Material material = NewUrpMaterial(color);
            if (material == null) return null;

            material.SetFloat("_Surface", 1f);   // 0 = Opaque, 1 = Transparent
            material.SetFloat("_Blend", 0f);     // 0 = Alpha
            material.SetFloat("_AlphaClip", 0f);
            material.SetFloat("_ZWrite", 0f);
            // RGB and ALPHA channels blend differently. Values copied from URP 17's own
            // BaseShaderGUI for BlendMode.Alpha - the alpha channel uses One, not
            // SrcAlpha, or the result darkens where surfaces overlap.
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);

            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

            EnsureFolders();
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static Material NewUrpMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null)
            {
                Debug.LogWarning("[Garbage Day] No usable shader found for the zone marker.");
                return null;
            }

            var material = new Material(shader);

            // URP Lit reads _BaseColor; .color maps to it via the shader's MainColor
            // attribute. Setting both keeps this working if it ever falls back to Standard.
            material.SetColor("_BaseColor", color);
            material.color = color;
            return material;
        }

        private static void EnsureFolders()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                AssetDatabase.CreateFolder("Assets", "Materials");
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Materials", "Prototype");
        }

        private static Material GetOrCreateMaterial(string name, Color color)
        {
            string path = $"{MaterialFolder}/{name}.mat";

            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                AssetDatabase.CreateFolder("Assets", "Materials");
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Materials", "Prototype");

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) return null;

            var material = new Material(shader) { color = color };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
