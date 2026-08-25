using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace GarbageDay.UI
{
    /// <summary>
    /// Escape pauses the game and puts a menu over it. Escape again, or Resume, un-pauses.
    ///
    /// Pausing is Time.timeScale = 0, which stops every FixedUpdate in the project at once -
    /// the motor, the truck, the carry spring, the trash despawn timers, the lid animation.
    /// Nothing had to opt in, and nothing can forget to.
    ///
    /// The two things timeScale does NOT stop are Update loops and input, so this also
    /// switches off a list of components while paused - see Disable While Paused. Without
    /// that you could still grab bins and swing the camera behind the pause screen.
    ///
    /// This component stays enabled the whole time; only its Panel is toggled. A script on
    /// a disabled object cannot listen for the key that would re-enable it.
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        [Header("Setup")]
        [Tooltip("The panel switched on and off. Everything visible while paused goes " +
                 "under here.\n\n" +
                 "Kept separate from this component's own object on purpose: a disabled " +
                 "GameObject runs no scripts, so if the script lived on the panel it could " +
                 "never hear the key that re-opens it.")]
        [SerializeField] private GameObject panelRoot;

        [Tooltip("Returns to the game. Auto-found by name if left empty.")]
        [SerializeField] private Button resumeButton;

        [Tooltip("Loads the splash screen. Auto-found by name if left empty.")]
        [SerializeField] private Button menuButton;

        [Tooltip("Scene the Quit To Menu button loads. Default 'MainMenu'.\n\n" +
                 "Must be in the build list - setup step 17 puts it there as scene 0.")]
        [SerializeField] private string mainMenuSceneName = "MainMenu";

        [Header("Behaviour")]
        [Tooltip("Escape opens and closes the pause menu. Default ON.\n\n" +
                 "Gamepad Start does the same thing and isn't affected by this.\n\n" +
                 "Turn OFF only if you hand pausing to something else - note Cursor Locker " +
                 "also used to claim Escape, so its Release On Escape should stay OFF while " +
                 "this is ON, or the two fight over the cursor.")]
        [SerializeField] private bool pauseOnEscape = true;

        [Tooltip("Re-lock and hide the cursor when you resume. Default ON.\n\n" +
                 "This is what lets Escape double as 'give me my mouse back' in the Editor - " +
                 "pause to get the cursor, resume to give it up again.\n\n" +
                 "Turn OFF if you're debugging something that needs a free cursor while " +
                 "playing.")]
        [SerializeField] private bool lockCursorOnResume = true;

        [Tooltip("Components switched off while paused, and restored on resume.\n\n" +
                 "Time.timeScale = 0 freezes physics but NOT Update or input, so without " +
                 "this list you could still grab a bin and swing the camera behind the " +
                 "pause screen.\n\n" +
                 "Step 18 fills this with the player's input handler, the Cursor Locker, " +
                 "and both cameras' Cinemachine input controllers. Drag anything else in " +
                 "that should go quiet while paused.\n\n" +
                 "Deliberately a plain Behaviour list rather than named fields, so adding " +
                 "something later needs no code change. Only components that were ON when " +
                 "you paused get switched back on, so this can never enable something the " +
                 "game had deliberately disabled - like the player's input while they're " +
                 "driving the truck.")]
        [SerializeField] private Behaviour[] disableWhilePaused;

        /// <summary>True while the game is paused. Read it before starting anything timed.</summary>
        public static bool IsPaused { get; private set; }

        private bool[] _wasEnabled;

        private void Awake()
        {
            // Defensive: entering this scene straight from a paused one would otherwise
            // start the game frozen.
            Time.timeScale = 1f;
            IsPaused = false;

            if (resumeButton == null) resumeButton = FindButton("ResumeButton");
            if (menuButton == null) menuButton = FindButton("MenuButton");

            if (resumeButton != null) resumeButton.onClick.AddListener(Resume);
            if (menuButton != null) menuButton.onClick.AddListener(QuitToMenu);

            if (panelRoot != null) panelRoot.SetActive(false);
        }

        private void OnDestroy()
        {
            // Leaving the scene while paused must never carry timeScale 0 into whatever
            // loads next. LoadScene does not reset it.
            Time.timeScale = 1f;
            IsPaused = false;
        }

        private void Update()
        {
            if (WasTogglePressed()) Toggle();
        }

        private bool WasTogglePressed()
        {
            if (pauseOnEscape)
            {
                Keyboard keyboard = Keyboard.current;
                if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) return true;
            }

            Gamepad pad = Gamepad.current;
            return pad != null && pad.startButton.wasPressedThisFrame;
        }

        public void Toggle()
        {
            if (IsPaused) Resume();
            else Pause();
        }

        public void Pause()
        {
            if (IsPaused) return;

            IsPaused = true;
            Time.timeScale = 0f;

            // Remember what was already off, so resuming can't switch on something the
            // game had deliberately disabled - the player's input while driving, say.
            if (disableWhilePaused != null)
            {
                _wasEnabled = new bool[disableWhilePaused.Length];

                for (int i = 0; i < disableWhilePaused.Length; i++)
                {
                    Behaviour b = disableWhilePaused[i];
                    if (b == null) continue;

                    _wasEnabled[i] = b.enabled;
                    b.enabled = false;
                }
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (panelRoot != null) panelRoot.SetActive(true);
        }

        public void Resume()
        {
            if (!IsPaused) return;

            IsPaused = false;
            Time.timeScale = 1f;

            if (disableWhilePaused != null && _wasEnabled != null)
            {
                for (int i = 0; i < disableWhilePaused.Length && i < _wasEnabled.Length; i++)
                {
                    Behaviour b = disableWhilePaused[i];
                    if (b != null && _wasEnabled[i]) b.enabled = true;
                }
            }

            if (lockCursorOnResume)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }

            if (panelRoot != null) panelRoot.SetActive(false);
        }

        public void QuitToMenu()
        {
            // Before the load, not after - a scene that starts at timeScale 0 is a scene
            // that never runs.
            Time.timeScale = 1f;
            IsPaused = false;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (!IsSceneInBuild(mainMenuSceneName))
            {
                Debug.LogError($"[{nameof(PauseMenu)}] Scene '{mainMenuSceneName}' is not in the build " +
                               "list. Add it under File > Build Profiles > Scene List, or " +
                               "re-run Garbage Day > Setup > 17.", this);
                return;
            }

            SceneManager.LoadScene(mainMenuSceneName);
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
