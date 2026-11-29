using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Pandamonium
{
    /// <summary>
    /// Shows the panel for the current <see cref="GameState"/> and wires every menu button to
    /// <see cref="GameFlowController"/>. Lives on the always-active Canvas root.
    /// </summary>
    public class ScreenUI : MonoBehaviour
    {
        [SerializeField] GameFlowController flow;
        [SerializeField] InputController input;
        [SerializeField] UiAudio uiAudio;

        [Header("Panels")]
        [SerializeField] GameObject startPanel;
        [SerializeField] GameObject hudPanel;
        [SerializeField] GameObject pausePanel;
        [SerializeField] GameObject resultsPanel;

        [Header("Start screen")]
        [SerializeField] Button playButton;
        [SerializeField] Button quitButton;
        [SerializeField] TMP_Text controlsLabel;

        [Header("HUD")]
        [SerializeField] Button hudPauseButton;

        [Header("Pause screen")]
        [SerializeField] Button resumeButton;
        [SerializeField] Button pauseRestartButton;
        [SerializeField] Button pauseMenuButton;

        [Header("Results screen")]
        [SerializeField] Button retryButton;
        [SerializeField] Button resultsMenuButton;

        public GameObject StartPanel => startPanel;
        public GameObject HudPanel => hudPanel;
        public GameObject PausePanel => pausePanel;
        public GameObject ResultsPanel => resultsPanel;
        public Button PlayButton => playButton;
        public Button ResumeButton => resumeButton;
        public Button PauseRestartButton => pauseRestartButton;
        public Button PauseMenuButton => pauseMenuButton;
        public Button RetryButton => retryButton;
        public Button ResultsMenuButton => resultsMenuButton;
        public Button HudPauseButton => hudPauseButton;

        void Awake()
        {
            Wire(playButton, flow.Play);
            Wire(quitButton, Quit);
            Wire(hudPauseButton, flow.Pause);
            Wire(resumeButton, flow.Resume);
            Wire(pauseRestartButton, flow.Restart);
            Wire(pauseMenuButton, flow.ReturnToMenu);
            Wire(retryButton, flow.Restart);
            Wire(resultsMenuButton, flow.ReturnToMenu);
        }

        void OnEnable()
        {
            flow.StateChanged += Show;
            Show(flow.State);
        }

        void OnDisable() => flow.StateChanged -= Show;

        void Start()
        {
            // Text built from the live key bindings. Done in Start, after InputController.Awake.
            controlsLabel.text = input.DescribeControls();
            SetCaption(hudPauseButton, $"Pause ({input.PauseKeyLabel})");
            SetCaption(resumeButton, $"Resume ({input.PauseKeyLabel})");
            SetCaption(pauseRestartButton, $"Restart ({input.RestartKeyLabel})");
            SetCaption(retryButton, $"Retry ({input.RestartKeyLabel})");
        }

        void Show(GameState state)
        {
            startPanel.SetActive(state == GameState.Menu);
            hudPanel.SetActive(state == GameState.Playing || state == GameState.Paused);
            pausePanel.SetActive(state == GameState.Paused);
            resultsPanel.SetActive(state == GameState.Results);

            // Keyboard focus goes to the panel's main button; nothing is focused during play so
            // Space/Enter can never trigger a hidden menu action.
            Button focus = state switch
            {
                GameState.Menu => playButton,
                GameState.Paused => resumeButton,
                GameState.Results => retryButton,
                _ => null
            };
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(focus != null ? focus.gameObject : null);
        }

        void Wire(Button button, UnityEngine.Events.UnityAction action)
        {
            button.onClick.AddListener(uiAudio.PlayClick);
            button.onClick.AddListener(action);
        }

        static void SetCaption(Button button, string text)
        {
            var label = button.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.text = text;
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
