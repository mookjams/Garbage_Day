using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using GarbageDay.Bins;
using GarbageDay.Collect;
using GarbageDay.Route;
using GarbageDay.UI;
using GarbageDay.Vehicle;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// One button that runs every setup step, in the right order, and saves at the right
    /// moments.
    ///
    /// WHY THIS EXISTS
    /// The setup steps are numbered, but the number is NOT the order.
    ///
    /// Menu step 13 saves the player as a prefab and has to run dead last, after the
    /// throw meter, the arc preview and the pause menu have all had their say, or the
    /// prefab is a snapshot of a half-built player. Menu step 17 replaces the open scene,
    /// so the street has to be saved before it and reopened after it for step 18.
    ///
    /// None of that was written down anywhere except in conversation, which is a terrible
    /// place to keep a build procedure.
    ///
    /// THE MISSING STEP NOBODY HAD
    /// No setup step ever created the Main Camera, the Directional Light or the Global
    /// Volume - those came from Unity's new-scene template, so a genuinely from-scratch
    /// rebuild would produce a black screen and step 3 would hard-error on a missing
    /// MainCamera tag. That's now step 0 below, which is what makes this reproducible
    /// rather than merely convenient.
    /// </summary>
    public static class GarbageDayBuildAll
    {
        private const string GameScenePath = "Assets/Scenes/Street_Test.unity";
        private const string MenuScenePath = "Assets/Scenes/MainMenu.unity";

        // The Global Volume in the hand-built scene points at this. Recreated by name so
        // a rebuilt scene is lit and post-processed identically to the original.
        private const string VolumeProfilePath = "Assets/Settings/SampleSceneProfile.asset";

        private static readonly List<string> Failures = new List<string>();

        // ------------------------------------------------------------------
        // Build everything
        // ------------------------------------------------------------------

        [MenuItem("Garbage Day/Build Everything", false, -100)]
        public static void BuildEverything()
        {
            bool go = EditorUtility.DisplayDialog(
                "Build Garbage Day from scratch?",
                "This throws away the currently open scene and rebuilds both scenes " +
                "from the setup scripts.\n\n" +
                "OVERWRITTEN:\n" +
                "    Assets/Scenes/Street_Test.unity\n" +
                "    Assets/Scenes/MainMenu.unity\n\n" +
                "Any hand-tweaked Inspector values in those scenes are lost - only what " +
                "the setup scripts set is rebuilt.\n\n" +
                "POSITIONS ARE KEPT if you've run Layout > Capture From Scene. Do that " +
                "first if you've moved anything.\n\n" +
                "You'll be asked to save the current scene first.",
                "Build it", "Cancel");

            if (!go) return;

            // Last chance to keep whatever is open. Cancelling here cancels the build.
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Failures.Clear();
            double started = EditorApplication.timeSinceStartup;

            try
            {
                // --- The street ---------------------------------------------
                // DefaultGameObjects, not EmptyScene: it gives us the Main Camera and
                // Directional Light that every later step silently assumed were there.
                Step(0, "Fresh scene, camera, light and volume", () =>
                {
                    EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                    CreateGlobalVolume();
                });

                Step(1,  "Test street",             GarbageDaySetup.BuildTestStreet);
                Step(2,  "Player",                  GarbageDaySetup.CreatePlayer);
                Step(3,  "Cinemachine camera",      GarbageDayCameraSetup.CreateCinemachineCamera);
                Step(4,  "Interaction UI",          GarbageDayStage2Setup.CreateInteractionSetup);
                Step(5,  "First person rig",        GarbageDayFirstPersonSetup.CreateFirstPersonRig);
                Step(6,  "Garbage bins",            GarbageDayStage3Setup.CreateBins);
                Step(7,  "Bin state + empty zone",  GarbageDayStage4Setup.SetupBinState);
                Step(8,  "Bin home markers",        GarbageDayBinHomeSetup.CreateHomeMarkers);
                Step(9,  "Garbage truck",           GarbageDayStage5Setup.CreateTruck);
                Step(10, "Driver seat",             GarbageDayStage6Setup.SetupDriverSeat);
                Step(11, "Rear hopper",             GarbageDayStage7Setup.SetupCollectionPoint);
                Step(12, "Route manager + HUD",     GarbageDayStage8Setup.SetupRoute);
                Step(13, "Throw charge meter",      GarbageDayThrowSetup.CreateChargeMeter);
                Step(14, "Throw arc preview",       GarbageDayThrowArcSetup.CreateThrowArc);
                Step(15, "Bin lids + trash",        GarbageDayTrashSetup.AddLidsAndTrash);
                Step(16, "Trash bags",              GarbageDayBagSetup.AddTrashBags);

                // Before promotion on purpose: this assigns the rubbish list to every
                // RubbishSpawner, and doing it first means the list is baked INTO Bin.prefab
                // rather than surviving as an override on a single instance.
                Step(17, "Trash piece prefabs",     GarbageDayTrashPrefabSetup.CreateTrashPrefabs);

                // After every generator has had its say, so the prefabs capture the
                // finished article - lids, rubbish and all - rather than a bare shell
                // that later steps would then have to patch on 8 instances at a time.
                Step(18, "Promote to prefabs",      GarbageDayPrefabPromotion.PromoteToPrefabs);

                // After promotion, so it renames inside the prefab ASSETS rather than
                // recording the same override on eight instances.
                Step(19, "Apply object naming",     GarbageDayNaming.ApplyNaming);

                // Saving here is not tidiness. The next step replaces the open scene,
                // so an unsaved street would simply cease to exist.
                Step(20, "Save Street_Test", () => SaveOpenScene(GameScenePath));

                // --- The menus ----------------------------------------------
                Step(21, "Main menu scene",         GarbageDayMenuSetup.BuildMainMenuScene);

                // Back to the street, because the pause menu belongs in the GAME scene.
                Step(22, "Reopen Street_Test", () =>
                    EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single));

                Step(23, "Pause menu",              GarbageDayMenuSetup.AddPauseMenu);

                // Near the end, so it overrides the positions baked into the setup
                // scripts rather than being overwritten by them. Silent if you've never
                // captured a layout - a first build has nothing to restore.
                // Before the layout restore only because it edits the bag PREFAB, and
                // doing prefab work after positioning instances is asking for overrides.
                Step(24, "Flies on trash bags",     GarbageDayFlySetup.AddFlies);

                Step(25, "Restore saved layout",    GarbageDayLayoutTools.ApplyIfCaptured);

                // Dead last, whatever its menu number says, for two reasons. The prefab
                // is a snapshot, so every component the player will ever have must
                // already be on it - the charge meter and arc preview from earlier. And
                // the pause menu step switches OFF CursorLocker's Release On Escape;
                // saving before that would bake the old value into the prefab, and the
                // networked players spawned from it at Stage 10 would all fight the pause
                // menu for the Escape key.
                Step(26, "Save player prefab",      GarbageDayStage10Prep.SavePlayerPrefab);

                Step(27, "Save Street_Test again",  () => SaveOpenScene(GameScenePath));
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            double seconds = EditorApplication.timeSinceStartup - started;
            Report(seconds);
        }

        // ------------------------------------------------------------------
        // Verify
        // ------------------------------------------------------------------

        [MenuItem("Garbage Day/Verify Scene", false, -99)]
        public static void VerifyScene()
        {
            var lines = new List<string>();
            bool allGood = true;

            foreach ((string label, bool ok, string detail) in RunChecks())
            {
                allGood &= ok;
                lines.Add($"  {(ok ? "OK  " : "MISSING")}  {label}{(string.IsNullOrEmpty(detail) ? "" : $"  ({detail})")}");
            }

            string body = string.Join("\n", lines);

            if (allGood)
                Debug.Log($"[Garbage Day] Scene '{SceneManager.GetActiveScene().name}' verified - " +
                          $"everything present.\n{body}");
            else
                Debug.LogWarning($"[Garbage Day] Scene '{SceneManager.GetActiveScene().name}' is " +
                                 $"INCOMPLETE. Run 'Garbage Day > Build Everything'.\n{body}");
        }

        /// <summary>
        /// What a finished game scene has in it.
        ///
        /// Counts as well as presence, because "there is a GarbageBins object" and "there
        /// are eight bins in it" fail in different ways, and the second is the one that
        /// happens when a step half-ran.
        /// </summary>
        private static IEnumerable<(string, bool, string)> RunChecks()
        {
            yield return Named("Main Camera");
            yield return Named("Directional Light");
            yield return Named("TestStreet");
            yield return Named("Player");
            yield return Named("UI_Canvas");
            yield return Named("CM FreeLook Camera");
            yield return Named("CM First Person Camera");
            yield return Named("GarbageTruck");
            yield return Named("RouteManager");
            yield return Named("PauseMenu");

            // Expected counts are READ from the setup scripts' own constants, never
            // written down here. A verifier that has to be kept in sync by hand is a
            // verifier that eventually lies about the thing it exists to check.
            int expectedBins = GarbageDayStage3Setup.HouseCount;
            int expectedBags = GarbageDayBagSetup.TotalBags;

            yield return Count<GarbageBin>("Garbage bins", expectedBins);
            yield return Count<BinHomeMarker>("Bin home markers", expectedBins);
            yield return Count<TrashBag>("Trash bags", expectedBags);
            yield return Count<RearCollectionPoint>("Rear hopper", 1);
            yield return Count<RouteManager>("Route manager", 1);
            yield return Count<PauseMenu>("Pause menu script", 1);
            yield return Count<BinLid>("Bin lids", expectedBins);
            yield return Count<RubbishSpawner>("Rubbish loads (bins + bags)", expectedBins + expectedBags);

            yield return Prefab("Player.prefab", "run step 13");
            yield return Prefab("Bin.prefab", "run step 20");
            yield return Prefab("TrashBag.prefab", "run step 20");
            yield return Prefab("BinHomeMarker.prefab", "run step 20");
            yield return Prefab("House.prefab", "run step 20");
            yield return Prefab("Truck.prefab", "run step 20");
            yield return Prefab("Trash/Trash_Box.prefab", "run step 21");
            yield return Prefab("Trash/Trash_Bottle.prefab", "run step 21");

            // The point of the whole migration: the street should be instances, not 24
            // loose copies. Checked on the bins because they're the family with the most
            // to gain from it.
            yield return LinkedToPrefab("Bins are prefab instances", "GarbageBins");
            yield return LinkedToPrefab("Bags are prefab instances", "TrashBags");
            yield return LinkedToPrefab("Markers are prefab instances", "BinHomes");
            yield return LinkedToPrefab("Houses are prefab instances", "Houses");

            // The truck is a single object, so it has no group to look inside.
            GameObject truck = GameObject.Find("GarbageTruck");
            bool truckLinked = truck != null && PrefabUtility.IsPartOfPrefabInstance(truck);
            yield return ("Truck is a prefab instance", truckLinked,
                          truckLinked ? "" : "still a loose object - run step 20");

            bool menuScene = System.IO.File.Exists(MenuScenePath);
            yield return ("MainMenu.unity", menuScene, menuScene ? "" : "run step 17");

            bool inBuild = false;
            foreach (EditorBuildSettingsScene s in EditorBuildSettings.scenes)
                if (s.path == MenuScenePath) inBuild = true;
            yield return ("MainMenu in build list", inBuild, inBuild ? "" : "Start button won't work");
        }

        private static (string, bool, string) Prefab(string file, string hint)
        {
            bool found = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Prefabs/{file}") != null;
            return (file, found, found ? "" : hint);
        }

        /// <summary>
        /// Whether a group's children are prefab instances rather than loose GameObjects.
        ///
        /// Checks the first child only - promotion is all-or-nothing per group, so one
        /// is representative and eight lookups would say the same thing eight times.
        /// </summary>
        private static (string, bool, string) LinkedToPrefab(string label, string rootName)
        {
            GameObject root = GameObject.Find(rootName);

            if (root == null || root.transform.childCount == 0)
                return (label, false, $"no '{rootName}'");

            GameObject first = root.transform.GetChild(0).gameObject;
            bool linked = PrefabUtility.IsPartOfPrefabInstance(first);

            return (label, linked, linked ? "" : "still loose objects - run step 20");
        }

        private static (string, bool, string) Named(string name)
        {
            bool found = GameObject.Find(name) != null;
            return (name, found, "");
        }

        private static (string, bool, string) Count<T>(string label, int expected) where T : Component
        {
            // Fully qualified on purpose. This file imports System (for Action), which
            // brings System.Object into scope alongside UnityEngine.Object and makes a
            // bare 'Object' ambiguous - CS0104. Every other setup script gets away with
            // the short form only because none of them import System.
            int n = UnityEngine.Object
                .FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Length;

            return (label, n >= expected, $"{n} of {expected}");
        }

        // ------------------------------------------------------------------
        // Plumbing
        // ------------------------------------------------------------------

        /// <summary>
        /// Runs one step, and keeps going if it throws.
        ///
        /// A step that fails is recorded rather than aborting the build, because one
        /// broken step hiding the other eighteen is exactly the situation this whole
        /// script exists to stop.
        /// </summary>
        private static void Step(int index, string label, Action action)
        {
            EditorUtility.DisplayProgressBar("Building Garbage Day",
                $"{index:00}  {label}", index / 27f);

            try
            {
                action();
            }
            catch (Exception e)
            {
                Failures.Add($"{index:00} {label} - {e.GetType().Name}: {e.Message}");
                Debug.LogError($"[Garbage Day] Step {index} ({label}) failed: {e}");
            }
        }

        private static void SaveOpenScene(string path)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
                AssetDatabase.CreateFolder("Assets", "Scenes");

            EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), path);
        }

        /// <summary>
        /// Recreates the URP post-processing volume the template scene came with.
        ///
        /// Not cosmetic trivia: without it a rebuilt scene is noticeably flatter than the
        /// one you've been looking at all along, and the difference is the kind that gets
        /// blamed on a lighting change nobody made.
        /// </summary>
        private static void CreateGlobalVolume()
        {
            if (GameObject.Find("Global Volume") != null) return;

            var go = new GameObject("Global Volume");
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;

            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);

            if (profile != null)
            {
                volume.sharedProfile = profile;
            }
            else
            {
                Debug.LogWarning($"[Garbage Day] No volume profile at '{VolumeProfilePath}'. " +
                                 "The scene will render, just without post-processing.");
            }
        }

        private static void Report(double seconds)
        {
            if (Failures.Count > 0)
            {
                Debug.LogError($"[Garbage Day] Build finished with {Failures.Count} failed " +
                               $"step(s) in {seconds:F1}s:\n  " + string.Join("\n  ", Failures) +
                               "\n\nFix the cause and run 'Garbage Day > Build Everything' again.");
                return;
            }

            Debug.Log($"[Garbage Day] BUILD COMPLETE in {seconds:F1}s. Both scenes built and saved.\n" +
                      "  Street_Test.unity - the game\n" +
                      "  MainMenu.unity    - the splash screen, build index 0\n\n" +
                      "Press Play from MainMenu to start at the splash, or from Street_Test " +
                      "to drop straight into the street.\n" +
                      "Run 'Garbage Day > Verify Scene' any time to check nothing is missing.");

            VerifyScene();
        }
    }
}
