using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GarbageDay.UI
{
    /// <summary>
    /// The splash screen. Shows the key art, waits for Start, loads the game.
    ///
    /// Lives in its own scene rather than as an overlay on Street_Test, so nothing in the
    /// game world exists while the menu is up - no physics running behind the art, no
    /// half-initialised player, and no chance of the menu and the game fighting over the
    /// cursor. The cost is that Start has to load a scene, which is why the fade exists:
    /// a hitch you can see coming reads as a transition, an identical hitch you can't
    /// reads as a freeze.
    /// </summary>
    public class MainMenuController : MonoBehaviour
    {
        [Header("Scene")]
        [Tooltip("Scene the Start button loads. Default 'Street_Test'.\n\n" +
                 "MUST be listed in File > Build Settings (Unity 6: File > Build Profiles > " +
                 "Scene List) or the load fails at runtime with nothing on screen. Setup " +
                 "step 17 adds both scenes for you.\n\n" +
                 "Checked at Awake, so a typo shows up in the Console the moment you press " +
                 "Play rather than when someone clicks Start.")]
        [SerializeField] private string gameSceneName = "Street_Test";

        [Header("Buttons")]
        [Tooltip("The Start button. Auto-found by name if left empty.")]
        [SerializeField] private Button startButton;

        [Tooltip("The Quit button. Auto-found by name if left empty.\n\n" +
                 "Note Application.Quit does nothing inside the Editor - that's Unity, not " +
                 "a bug here. This script stops Play mode instead so the button is at least " +
                 "testable; in a real build it closes the game.")]
        [SerializeField] private Button quitButton;

        [Header("Transition")]
        [Tooltip("Full-screen black overlay faded in when Start is pressed. Optional - " +
                 "leave empty and the scene just cuts.")]
        [SerializeField] private CanvasGroup fadeGroup;

        [Tooltip("Seconds to fade to black before loading. Default 0.35.\n\n" +
                 "Short on purpose. Long enough to hide the load hitch and read as " +
                 "deliberate, short enough that nobody's waiting on it. Past about 0.8 it " +
                 "starts to feel like the button didn't work.\n\n" +
                 "Set to 0 for an instant cut.")]
        [Range(0f, 1.5f)]
        [SerializeField] private float fadeOutTime = 0.35f;

        private bool _leaving;

        private void Awake()
        {
            // A scene loaded while paused keeps the paused timescale - LoadScene does NOT
            // reset it. Without this line, quitting to the menu from a pause screen leaves
            // the whole menu frozen, fade included.
            Time.timeScale = 1f;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (startButton == null) startButton = FindButton("StartButton");
            if (quitButton == null) quitButton = FindButton("QuitButton");

            if (startButton != null) startButton.onClick.AddListener(StartGame);
            if (quitButton != null) quitButton.onClick.AddListener(QuitGame);

            if (fadeGroup != null)
            {
                fadeGroup.alpha = 0f;
                fadeGroup.blocksRaycasts = false;
            }

            // Fail loudly and early. A missing scene entry otherwise produces a Start
            // button that silently does nothing, which is a miserable thing to debug.
            if (!IsSceneInBuild(gameSceneName))
            {
                Debug.LogError($"[{nameof(MainMenuController)}] Scene '{gameSceneName}' is not in the " +
                               "build list, so Start will do nothing. Add it under " +
                               "File > Build Profiles > Scene List, or re-run " +
                               "Garbage Day > Setup > 17.", this);
            }
        }

        private void Update()
        {
            if (!_leaving || fadeGroup == null) return;

            // Unscaled: the fade must not depend on a timescale some other scene set.
            fadeGroup.alpha += Time.unscaledDeltaTime / Mathf.Max(0.0001f, fadeOutTime);

            if (fadeGroup.alpha >= 1f) Load();
        }

        public void StartGame()
        {
            if (_leaving) return;

            // Latched immediately so a double-click can't queue two scene loads.
            _leaving = true;

            SetInteractable(false);

            if (fadeGroup == null || fadeOutTime <= 0f)
            {
                Load();
                return;
            }

            fadeGroup.blocksRaycasts = true;
        }

        public void QuitGame()
        {
            if (_leaving) return;

#if UNITY_EDITOR
            // Application.Quit is a no-op in the Editor, so the button would look broken.
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void Load()
        {
            SceneManager.LoadScene(gameSceneName);
        }

        private void SetInteractable(bool value)
        {
            if (startButton != null) startButton.interactable = value;
            if (quitButton != null) quitButton.interactable = value;
        }

        /// <summary>
        /// Whether a scene name is actually registered in the build list.
        ///
        /// Walks the build list rather than calling Application.CanStreamedLevelBeLoaded,
        /// which is legacy streaming API. This asks the question directly and can't be
        /// deprecated out from under us.
        /// </summary>
        private static bool IsSceneInBuild(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return false;

            for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
            {
                string path = SceneUtility.GetScenePathByBuildIndex(i);

                if (string.Equals(System.IO.Path.GetFileNameWithoutExtension(path), sceneName,
                                  System.StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private Button FindButton(string childName)
        {
            foreach (Button button in GetComponentsInChildren<Button>(true))
            {
                if (button.name == childName) return button;
            }

            return null;
        }
    }
}
