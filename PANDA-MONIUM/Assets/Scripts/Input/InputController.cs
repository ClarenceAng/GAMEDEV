using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Pandamonium
{
    /// <summary>
    /// The one place player input enters the game.
    ///
    /// Every key binding lives in Assets/Input/PandamoniumControls.inputactions (Gameplay map:
    /// Lane0..Lane3, Pause, Restart). Change a key there and the lane key labels and the controls
    /// text follow automatically, because both read the binding display strings from here.
    /// </summary>
    [DefaultExecutionOrder(-100)] // initialise actions before anything asks for key labels
    public class InputController : MonoBehaviour
    {
        public const int LaneCount = 4;
        const string MapName = "Gameplay";

        [SerializeField] InputActionAsset actions;

        InputAction[] laneActions;
        InputAction pauseAction;
        InputAction restartAction;
        Action<InputAction.CallbackContext>[] lanePressedHandlers;
        Action<InputAction.CallbackContext>[] laneReleasedHandlers;
        readonly bool[] laneHeld = new bool[LaneCount];
        bool laneInputEnabled;

        /// <summary>Lane index (0 = leftmost lane at rest). Raised only while lane input is enabled.</summary>
        public event Action<int> LanePressed;
        public event Action<int> LaneReleased;
        public event Action PausePressed;
        public event Action RestartPressed;

        void Awake()
        {
            var map = actions.FindActionMap(MapName, throwIfNotFound: true);
            laneActions = new InputAction[LaneCount];
            lanePressedHandlers = new Action<InputAction.CallbackContext>[LaneCount];
            laneReleasedHandlers = new Action<InputAction.CallbackContext>[LaneCount];
            for (int i = 0; i < LaneCount; i++)
            {
                int lane = i; // captured per handler
                laneActions[i] = map.FindAction("Lane" + i, throwIfNotFound: true);
                lanePressedHandlers[i] = _ => SetLaneHeld(lane, true);
                laneReleasedHandlers[i] = _ => SetLaneHeld(lane, false);
            }
            pauseAction = map.FindAction("Pause", throwIfNotFound: true);
            restartAction = map.FindAction("Restart", throwIfNotFound: true);
        }

        void OnEnable()
        {
            for (int i = 0; i < LaneCount; i++)
            {
                laneActions[i].performed += lanePressedHandlers[i];
                laneActions[i].canceled += laneReleasedHandlers[i];
            }
            pauseAction.performed += OnPause;
            restartAction.performed += OnRestart;
            actions.Enable();
        }

        void OnDisable()
        {
            for (int i = 0; i < LaneCount; i++)
            {
                laneActions[i].performed -= lanePressedHandlers[i];
                laneActions[i].canceled -= laneReleasedHandlers[i];
            }
            pauseAction.performed -= OnPause;
            restartAction.performed -= OnRestart;
            actions.Disable();
        }

        /// <summary>
        /// Lane presses are only routed while a run is being played, so nothing in the gameplay
        /// layer can react to A/S/D/F on the menu or while paused.
        /// </summary>
        public void SetLaneInputEnabled(bool enabled)
        {
            if (!enabled)
            {
                // A key held when the game pauses would never deliver its release while input is
                // disabled, leaving the lane stuck "pressed". Release everything on the way out.
                for (int i = 0; i < LaneCount; i++) SetLaneHeld(i, false);
            }
            laneInputEnabled = enabled;
        }

        public bool IsLaneHeld(int lane) => laneHeld[lane];

        void SetLaneHeld(int lane, bool held)
        {
            if (!laneInputEnabled || laneHeld[lane] == held) return;
            laneHeld[lane] = held;
            if (held) LanePressed?.Invoke(lane);
            else LaneReleased?.Invoke(lane);
        }

        /// <summary>The key shown on a lane's keycap, e.g. "A".</summary>
        public string GetLaneKeyLabel(int lane) => laneActions[lane].GetBindingDisplayString();

        public string PauseKeyLabel => pauseAction.GetBindingDisplayString();
        public string RestartKeyLabel => restartAction.GetBindingDisplayString();

        /// <summary>Controls summary for the start screen, built from the live bindings.</summary>
        public string DescribeControls()
        {
            var lanes = new string[LaneCount];
            for (int i = 0; i < LaneCount; i++) lanes[i] = GetLaneKeyLabel(i);
            return FormatControls(lanes, PauseKeyLabel, RestartKeyLabel);
        }

        /// <summary>Shared with the scene builder so the saved scene shows the same text.</summary>
        public static string FormatControls(string[] laneKeys, string pauseKey, string restartKey) =>
            $"<b>{string.Join("  ", laneKeys)}</b>   hit the four lanes\n" +
            $"<b>{pauseKey}</b>   pause / resume\n" +
            $"<b>{restartKey}</b>   restart (only while paused or on results)";

        void OnPause(InputAction.CallbackContext _) => PausePressed?.Invoke();
        void OnRestart(InputAction.CallbackContext _) => RestartPressed?.Invoke();
    }
}
