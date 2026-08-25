using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using GarbageDay.Fx;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only scaffolding: puts a fly swarm inside the trash bag prefab.
    ///
    /// Built as a plain Particle System in Billboard mode, so every particle is already a
    /// camera-facing card. Dropping a fly texture into the material's Base Map is the
    /// whole art pipeline - nothing here needs changing to make them look like flies
    /// rather than specks.
    ///
    /// Edited into the prefab ASSET, so all eight bags get it from one edit.
    /// </summary>
    public static class GarbageDayFlySetup
    {
        private const string BagPrefab = "Assets/Prefabs/TrashBag.prefab";
        private const string MaterialFolder = "Assets/Materials/Prototype";
        private const string FlyMaterial = MaterialFolder + "/Proto_Fly.mat";
        private const string SwarmName = "FlySwarm";

        [MenuItem("Garbage Day/Setup/23. Add Flies To Trash Bags", false, 23)]
        public static void AddFlies()
        {
            Material material = GetOrCreateFlyMaterial();

            GameObject contents = PrefabUtility.LoadPrefabContents(BagPrefab);

            if (contents == null)
            {
                Debug.LogError($"[Garbage Day] No prefab at '{BagPrefab}'. Run step 20 first.");
                return;
            }

            try
            {
                Transform existing = contents.transform.Find(SwarmName);
                if (existing != null) Object.DestroyImmediate(existing.gameObject);

                BuildSwarm(contents.transform, material);
                PrefabUtility.SaveAsPrefabAsset(contents, BagPrefab);
            }
            finally
            {
                // Always unload, or the editor keeps a hidden scene alive per call.
                PrefabUtility.UnloadPrefabContents(contents);
            }

            Debug.Log("[Garbage Day] Fly swarm added to TrashBag.prefab - all bags have it.\n" +
                      $"TO ADD YOUR FLY ART: open {FlyMaterial} and drop your texture into " +
                      "Base Map. It's already Unlit + Transparent, so a cut-out fly with " +
                      "alpha just works.\n" +
                      "FOR WING FLAP: put 2x2 or 4x1 frames in one texture, then on the " +
                      "Particle System enable Texture Sheet Animation and set Tiles to " +
                      "match.\n" +
                      "The swarm reacts: thin while carried or thrown, three times as " +
                      "thick once a bag has split open, and gone once it's collected.");
        }

        private static void BuildSwarm(Transform bagRoot, Material material)
        {
            var go = new GameObject(SwarmName);
            go.transform.SetParent(bagRoot, false);

            // Centred on the collider rather than the root, so the swarm sits around the
            // bag's actual body whatever shape someone models next.
            var box = bagRoot.GetComponent<BoxCollider>();
            go.transform.localPosition = box != null ? box.center : new Vector3(0f, 0.2f, 0f);

            float radius = box != null
                ? Mathf.Max(box.size.x, box.size.z) * 0.75f
                : 0.4f;

            var ps = go.AddComponent<ParticleSystem>();

            // --- Main -------------------------------------------------------
            ParticleSystem.MainModule main = ps.main;
            main.duration = 4f;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.12f, 0.35f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.035f, 0.07f);
            main.startColor = Color.white;
            main.maxParticles = 40;
            main.gravityModifier = 0f;

            // Local, so the swarm travels with the bag instead of being left behind every
            // time it's nudged. The scattering when disturbed is done by emission rate in
            // FlySwarm, which reads better than flies physically lagging behind.
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            // --- Emission ----------------------------------------------------
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 6f;

            // --- Shape -------------------------------------------------------
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius;
            shape.radiusThickness = 1f;

            // --- Orbit -------------------------------------------------------
            // A slow circle stops the cloud drifting off in one direction. On its own it
            // looks mechanical, which is what the noise below is for.
            ParticleSystem.VelocityOverLifetimeModule velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.Local;
            velocity.orbitalY = new ParticleSystem.MinMaxCurve(-0.9f, 0.9f);
            velocity.radial = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);

            // --- Noise -------------------------------------------------------
            // The part that actually sells it. Flies don't glide, they jink.
            ParticleSystem.NoiseModule noise = ps.noise;
            noise.enabled = true;
            noise.strength = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            noise.frequency = 1.8f;
            noise.scrollSpeed = 1.1f;
            noise.quality = ParticleSystemNoiseQuality.Low;
            noise.damping = false;

            // --- Fade in and out ---------------------------------------------
            // Popping in and out is what makes cheap particles look cheap.
            ParticleSystem.ColorOverLifetimeModule colour = ps.colorOverLifetime;
            colour.enabled = true;
            colour.color = new ParticleSystem.MinMaxGradient(FadeInOutGradient());

            // --- Renderer ----------------------------------------------------
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.sharedMaterial = material;

            // Flies casting shadows is a lot of shadow work for something a few pixels
            // across, and it looks like dirt on the pavement.
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var swarm = go.AddComponent<FlySwarm>();
            var so = new SerializedObject(swarm);
            so.FindProperty("owner").objectReferenceValue = bagRoot.GetComponent<Collect.Collectable>();
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Gradient FadeInOutGradient()
        {
            var g = new Gradient();

            g.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(Color.white, 1f),
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f),
                    new GradientAlphaKey(1f, 0.18f),
                    new GradientAlphaKey(1f, 0.8f),
                    new GradientAlphaKey(0f, 1f),
                });

            return g;
        }

        /// <summary>
        /// An Unlit transparent URP material - the right base for a cut-out sprite.
        ///
        /// Unlit rather than Lit on purpose: a fly is a few pixels across, so shading it
        /// achieves nothing and only makes the swarm flicker as particles rotate through
        /// the light. Transparent has to be set across five properties AND a keyword;
        /// setting the surface type alone leaves the material opaque at runtime, which
        /// shows up as black squares around every fly.
        /// </summary>
        private static Material GetOrCreateFlyMaterial()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(FlyMaterial);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Transparent");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            if (shader == null)
            {
                Debug.LogWarning("[Garbage Day] No unlit shader found; flies will use the " +
                                 "default material until you assign one.");
                return null;
            }

            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                AssetDatabase.CreateFolder("Assets", "Materials");
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder("Assets/Materials", "Prototype");

            var material = new Material(shader);

            material.SetFloat("_Surface", 1f);                 // 0 opaque, 1 transparent
            material.SetFloat("_Blend", 0f);                   // alpha blend
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;

            // Dark, so an untextured swarm still reads as flies rather than white confetti.
            material.SetColor("_BaseColor", new Color(0.06f, 0.06f, 0.07f, 1f));

            AssetDatabase.CreateAsset(material, FlyMaterial);
            AssetDatabase.SaveAssets();

            return material;
        }
    }
}
