using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using GarbageDay.Player;
using GarbageDay.UI;
using GarbageDay.Utility;

namespace GarbageDay.EditorTools
{
    /// <summary>
    /// Editor-only scaffolding: builds the splash screen scene and bolts a pause menu
    /// onto the game scene.
    ///
    /// Like every other setup step here, this exists so the layout is reproducible and
    /// version-controlled as code rather than as a scene nobody remembers assembling.
    /// Re-running it rebuilds cleanly.
    /// </summary>
    public static class GarbageDayMenuSetup
    {
        private const string ArtFolder = "Assets/Art/UI";
        private const string SplashPath = ArtFolder + "/Splash_GarbageDay.jpg";
        private const string BackdropPath = ArtFolder + "/Splash_Backdrop.jpg";
        private const string ScrimPath = ArtFolder + "/Splash_Scrim.png";

        private const string MenuScenePath = "Assets/Scenes/MainMenu.unity";
        private const string GameScenePath = "Assets/Scenes/Street_Test.unity";

        // Sampled straight out of the key art's title lettering.
        private static readonly Color Pink = new Color32(0xF8, 0x34, 0x6B, 0xFF);
        private static readonly Color PinkHot = new Color32(0xFF, 0x5C, 0x8A, 0xFF);
        private static readonly Color PinkDeep = new Color32(0xC0, 0x1F, 0x4F, 0xFF);
        private static readonly Color Slate = new Color32(0x18, 0x1D, 0x27, 0xE6);
        private static readonly Color SlateHot = new Color32(0x2A, 0x33, 0x42, 0xF2);
        private static readonly Color SlateDeep = new Color32(0x0C, 0x0F, 0x15, 0xFF);

        private const float ArtAspect = 1680f / 720f;   // 21:9

        // ------------------------------------------------------------------
        // 17. Main menu scene
        // ------------------------------------------------------------------

        [MenuItem("Garbage Day/Setup/17. Build Main Menu Scene", false, 17)]
        public static void BuildMainMenuScene()
        {
            Texture2D splash = ImportUiTexture(SplashPath, uncompressed: true);
            Texture2D backdrop = ImportUiTexture(BackdropPath, uncompressed: false);
            Texture2D scrim = ImportUiTexture(ScrimPath, uncompressed: false);

            if (splash == null)
            {
                Debug.LogError($"[Garbage Day] Couldn't find '{SplashPath}'. The key art has to be " +
                               "in the project before this step can build a menu around it.");
                return;
            }

            // Building the menu replaces whatever is open, so give the user the chance to
            // keep their work first. Cancelling here cancels the whole step.
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            BuildMenuCamera();
            BuildEventSystem();

            // --- Canvas -----------------------------------------------------
            var canvasGo = new GameObject("MenuCanvas",
                typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // --- Blurred backdrop -------------------------------------------
            // The art is 21:9. On a 16:9 screen, filling by height would crop 24% of the
            // width - which either eats the title on the left or the truck on the right,
            // and there's no crop that keeps both. So the art is letterboxed instead, and
            // this blurred copy fills whatever bars are left over. On an ultrawide it's
            // invisible; on 4:3 it's doing a lot of work.
            RectTransform backdropRect = MakeRawImage("Backdrop", canvasGo.transform, backdrop,
                                                      Color.white, out RawImage backdropImage);
            backdropImage.raycastTarget = false;
            AddFitter(backdropRect, AspectRatioFitter.AspectMode.EnvelopeParent);

            // --- The art itself ---------------------------------------------
            RectTransform artRect = MakeRawImage("Art", canvasGo.transform, splash,
                                                 Color.white, out RawImage artImage);
            artImage.raycastTarget = false;
            AddFitter(artRect, AspectRatioFitter.AspectMode.FitInParent);

            // --- Scrim under the buttons ------------------------------------
            // The lower-left of the art is road, raccoon and loose rubbish - readable as
            // art, hopeless as a button background. A gradient is used rather than a flat
            // panel so the art fades out rather than being boxed off.
            if (scrim != null)
            {
                RectTransform scrimRect = MakeRawImage("Scrim", artRect, scrim,
                                                       Color.white, out RawImage scrimImage);
                scrimImage.raycastTarget = false;

                // Anchored to the ART, not the screen, so it tracks the letterbox.
                scrimRect.anchorMin = new Vector2(0f, 0f);
                scrimRect.anchorMax = new Vector2(1f, 0.45f);
                scrimRect.offsetMin = Vector2.zero;
                scrimRect.offsetMax = Vector2.zero;
            }

            // --- Buttons ----------------------------------------------------
            // Parented to the art so they stay pinned to its lower-left corner at every
            // aspect ratio, instead of drifting into the letterbox bars.
            Button start = MakeButton("StartButton", artRect, "START", Pink, PinkHot, PinkDeep,
                                      new Vector2(100f, 190f), new Vector2(360f, 84f), 38);

            Button quit = MakeButton("QuitButton", artRect, "QUIT", Slate, SlateHot, SlateDeep,
                                     new Vector2(100f, 92f), new Vector2(360f, 84f), 32);

            // --- Fade overlay ------------------------------------------------
            var fadeGo = new GameObject("Fade", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            fadeGo.transform.SetParent(canvasGo.transform, false);
            Stretch((RectTransform)fadeGo.transform);

            var fadeImage = fadeGo.GetComponent<Image>();
            fadeImage.color = Color.black;
            fadeImage.raycastTarget = false;

            var fadeGroup = fadeGo.GetComponent<CanvasGroup>();
            fadeGroup.alpha = 0f;
            fadeGroup.blocksRaycasts = false;

            // --- Controller ---------------------------------------------------
            var controller = canvasGo.AddComponent<MainMenuController>();
            var so = new SerializedObject(controller);
            so.FindProperty("gameSceneName").stringValue = "Street_Test";
            so.FindProperty("startButton").objectReferenceValue = start;
            so.FindProperty("quitButton").objectReferenceValue = quit;
            so.FindProperty("fadeGroup").objectReferenceValue = fadeGroup;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Gamepad and keyboard need something selected to navigate from.
            EventSystem eventSystem = Object.FindFirstObjectByType<EventSystem>();
            if (eventSystem != null) eventSystem.firstSelectedGameObject = start.gameObject;

            // --- Save + register ---------------------------------------------
            if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
                AssetDatabase.CreateFolder("Assets", "Scenes");

            EditorSceneManager.SaveScene(scene, MenuScenePath);
            RegisterScenes();

            Debug.Log("[Garbage Day] Main menu built and saved to " + MenuScenePath + ".\n" +
                      "Build list is now 0: MainMenu, 1: Street_Test - so pressing Play from " +
                      "MainMenu starts at the splash.\n" +
                      "NEXT: open Street_Test and run 'Garbage Day > Setup > 18. Add Pause Menu' " +
                      "so Escape works and Quit To Menu has somewhere to go back to.");
        }

        // ------------------------------------------------------------------
        // 18. Pause menu
        // ------------------------------------------------------------------

        [MenuItem("Garbage Day/Setup/18. Add Pause Menu To This Scene", false, 18)]
        public static void AddPauseMenu()
        {
            GameObject canvasGo = GameObject.Find("UI_Canvas");
            if (canvasGo == null)
            {
                Debug.LogError("[Garbage Day] No UI_Canvas in this scene. Open Street_Test - " +
                               "this step adds the pause menu to the GAME scene, not the main menu.");
                return;
            }

            BuildEventSystem();

            Transform existing = canvasGo.transform.Find("PauseMenu");
            if (existing != null) Object.DestroyImmediate(existing.gameObject);

            var rootGo = new GameObject("PauseMenu", typeof(RectTransform));
            rootGo.transform.SetParent(canvasGo.transform, false);
            Stretch((RectTransform)rootGo.transform);

            // Last sibling, so it draws over the crosshair, the prompt and the route HUD.
            rootGo.transform.SetAsLastSibling();

            var panelGo = new GameObject("Panel", typeof(RectTransform));
            panelGo.transform.SetParent(rootGo.transform, false);
            RectTransform panel = (RectTransform)panelGo.transform;
            Stretch(panel);

            // Opaque enough to bury the gameplay HUD underneath rather than fighting it,
            // and a raycast target so stray clicks can't reach the world behind.
            var scrimGo = new GameObject("Scrim", typeof(RectTransform), typeof(Image));
            scrimGo.transform.SetParent(panel, false);
            Stretch((RectTransform)scrimGo.transform);
            scrimGo.GetComponent<Image>().color = new Color(0.02f, 0.03f, 0.05f, 0.88f);

            MakeLabel("Title", panel, "PAUSED", 64, Color.white,
                      new Vector2(0f, 150f), new Vector2(700f, 90f));

            Button resume = MakeButton("ResumeButton", panel, "RESUME", Pink, PinkHot, PinkDeep,
                                       new Vector2(0f, 20f), new Vector2(360f, 84f), 34,
                                       centred: true);

            Button toMenu = MakeButton("MenuButton", panel, "QUIT TO MENU", Slate, SlateHot, SlateDeep,
                                       new Vector2(0f, -78f), new Vector2(360f, 84f), 28,
                                       centred: true);

            var pause = rootGo.AddComponent<PauseMenu>();

            // Everything that keeps running at timeScale 0 and shouldn't.
            var toDisable = new List<Object>();

            foreach (PlayerInputHandler input in
                     Object.FindObjectsByType<PlayerInputHandler>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                toDisable.Add(input);

            foreach (CursorLocker locker in
                     Object.FindObjectsByType<CursorLocker>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                toDisable.Add(locker);

                // Escape belongs to the pause menu now. Left ON, both would answer the same
                // key and the cursor would end up in whichever state won the race.
                var lockerSo = new SerializedObject(locker);
                SerializedProperty release = lockerSo.FindProperty("releaseOnEscape");
                if (release != null)
                {
                    release.boolValue = false;
                    lockerSo.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            // Cinemachine reads Look straight from the input asset, not through
            // PlayerInputHandler, so it needs switching off separately or the camera still
            // swings while paused.
            foreach (CinemachineInputAxisController axis in
                     Object.FindObjectsByType<CinemachineInputAxisController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                toDisable.Add(axis);

            var so = new SerializedObject(pause);
            so.FindProperty("panelRoot").objectReferenceValue = panelGo;
            so.FindProperty("resumeButton").objectReferenceValue = resume;
            so.FindProperty("menuButton").objectReferenceValue = toMenu;
            so.FindProperty("mainMenuSceneName").stringValue = "MainMenu";

            SerializedProperty list = so.FindProperty("disableWhilePaused");
            list.arraySize = toDisable.Count;
            for (int i = 0; i < toDisable.Count; i++)
                list.GetArrayElementAtIndex(i).objectReferenceValue = toDisable[i];

            so.ApplyModifiedPropertiesWithoutUndo();

            panelGo.SetActive(false);

            RegisterScenes();
            EditorSceneManager.MarkSceneDirty(canvasGo.scene);

            Debug.Log($"[Garbage Day] Pause menu added to '{canvasGo.scene.name}'. " +
                      $"{toDisable.Count} components will be switched off while paused.\n" +
                      "SAVE THE SCENE, then press Play and hit Escape.\n" +
                      "Escape now frees the cursor as a side effect of pausing, which is why " +
                      "Cursor Locker's Release On Escape has been turned off.");
        }

        // ------------------------------------------------------------------
        // Shared pieces
        // ------------------------------------------------------------------

        private static void BuildMenuCamera()
        {
            var cameraGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            cameraGo.tag = "MainCamera";

            var camera = cameraGo.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.03f, 0.04f, 0.06f, 1f);

            // Renders nothing - the canvas is a screen-space overlay and draws on top
            // regardless. The camera exists only so Unity has something to render with.
            camera.cullingMask = 0;
        }

        private static void BuildEventSystem()
        {
            if (Object.FindFirstObjectByType<EventSystem>() != null) return;

            // InputSystemUIInputModule, NOT StandaloneInputModule. This project has the
            // legacy Input Manager switched off entirely, and the old module throws on
            // its first frame - which shows up as buttons that simply never respond.
            //
            // Left with no actions assigned on purpose: the module assigns the Input
            // System's own default UI actions in OnEnable, which covers mouse, keyboard
            // and gamepad with nothing to wire up or keep in sync.
            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        private static void RegisterScenes()
        {
            var wanted = new List<EditorBuildSettingsScene>();

            if (System.IO.File.Exists(MenuScenePath))
                wanted.Add(new EditorBuildSettingsScene(MenuScenePath, true));

            if (System.IO.File.Exists(GameScenePath))
                wanted.Add(new EditorBuildSettingsScene(GameScenePath, true));

            // Keep anything else that was already registered, after ours. Index 0 is what
            // a build boots into, and that has to be the menu.
            foreach (EditorBuildSettingsScene existing in EditorBuildSettings.scenes)
            {
                if (existing.path == MenuScenePath || existing.path == GameScenePath) continue;
                wanted.Add(existing);
            }

            EditorBuildSettings.scenes = wanted.ToArray();
        }

        private static Texture2D ImportUiTexture(string path, bool uncompressed)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) return AssetDatabase.LoadAssetAtPath<Texture2D>(path);

            importer.textureType = TextureImporterType.Default;

            // No mipmaps: a full-screen UI image is drawn at roughly 1:1, and mips just
            // make it soft. Clamp so the stretched scrim gradient can't wrap at the edges.
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.maxTextureSize = 2048;

            // Block compression bands badly across the art's sky gradient, and this is one
            // screen that's only ever in memory while the menu is up.
            importer.textureCompression = uncompressed
                ? TextureImporterCompression.Uncompressed
                : TextureImporterCompression.Compressed;

            importer.alphaIsTransparency = path.EndsWith(".png");

            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static void AddFitter(RectTransform rect, AspectRatioFitter.AspectMode mode)
        {
            var fitter = rect.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = mode;
            fitter.aspectRatio = ArtAspect;
        }

        private static RectTransform MakeRawImage(string name, Transform parent, Texture texture,
                                                  Color color, out RawImage image)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(parent, false);

            var rect = (RectTransform)go.transform;
            Stretch(rect);

            image = go.GetComponent<RawImage>();
            image.texture = texture;
            image.color = color;

            return rect;
        }

        private static Button MakeButton(string name, Transform parent, string label,
                                         Color normal, Color hover, Color pressed,
                                         Vector2 position, Vector2 size, int fontSize,
                                         bool centred = false)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);

            var rect = (RectTransform)go.transform;

            if (centred)
            {
                rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
            }
            else
            {
                // Bottom-left of the parent, so the column stays put as the art resizes.
                rect.anchorMin = rect.anchorMax = Vector2.zero;
                rect.pivot = Vector2.zero;
            }

            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            var image = go.GetComponent<Image>();

            // Unity's built-in rounded-rect. If a future version renames it we fall back to
            // a plain quad - square corners rather than a broken button.
            Sprite skin = Resources.GetBuiltinResource<Sprite>("UI/Skin/UISprite.psd");
            if (skin != null)
            {
                image.sprite = skin;
                image.type = Image.Type.Sliced;
            }

            // White, because the Button tints this graphic and the two colours multiply.
            // Leaving the real colour here would make every state come out muddy.
            image.color = Color.white;

            var button = go.GetComponent<Button>();
            button.targetGraphic = image;

            ColorBlock colors = button.colors;
            colors.normalColor = normal;
            colors.highlightedColor = hover;
            colors.pressedColor = pressed;
            colors.selectedColor = normal;
            colors.disabledColor = new Color(0.35f, 0.35f, 0.38f, 0.6f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;

            RectTransform textRect = MakeLabel("Label", rect, label, fontSize, Color.white,
                                               Vector2.zero, size);
            Stretch(textRect);

            return button;
        }

        private static RectTransform MakeLabel(string name, Transform parent, string content,
                                               int fontSize, Color color,
                                               Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline));
            go.transform.SetParent(parent, false);

            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;

            var text = go.GetComponent<Text>();
            text.font = GetBuiltinFont();
            text.text = content;
            text.fontSize = fontSize;
            text.fontStyle = FontStyle.Bold;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;

            // Never a raycast target, or the label swallows clicks meant for its button.
            text.raycastTarget = false;

            var outline = go.GetComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.55f);
            outline.effectDistance = new Vector2(2f, -2f);

            return rect;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        private static Font GetBuiltinFont()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");
            if (font == null) Debug.LogWarning("[Garbage Day] No built-in font found; assign one by hand.");
            return font;
        }
    }
}
