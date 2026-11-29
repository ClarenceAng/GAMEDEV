using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Pandamonium.Tests
{
    /// <summary>
    /// Base for PlayMode tests that run the real Pandamonium scene with a simulated keyboard. Key
    /// presses go through the same path as a real keyboard:
    /// device -> PandamoniumControls.inputactions -> InputController -> game.
    ///
    /// Two quirks of the Input System test fixture shape this class:
    ///  - Its Setup() swaps in a fresh, isolated input system, and the test framework runs
    ///    [UnitySetUp] BEFORE [SetUp]. So the keyboard is added in Setup() after the swap, and each
    ///    test loads the scene itself (LoadGame) once input is ready.
    ///  - In a [UnityTest], simulated input is only queued; the game sees it on the next frame's
    ///    input update. So every simulated key (Tap) is followed by one frame.
    /// Any Debug.LogError or exception during a test fails it (Unity Test Framework default).
    /// </summary>
    public abstract class GameSceneFixture : InputTestFixture
    {
        protected const string SceneName = "Pandamonium";
        static int emptySceneCounter;

        protected Keyboard keyboard;
        protected GameFlowController flow;
        protected RhythmClock clock;
        protected InputController input;
        protected ScreenUI screens;
        protected LaneController lanes;
        protected HitJudge judge;
        protected NoteSpawner spawner;
        protected LevelSong levelSong;
        protected ScoreManager score;
        protected FeedbackUI feedback;
        protected ResultsUI results;
        protected ParticleFeedback particles;
        protected SabotageManager sabotage;
        protected LaneShiftEffect laneShift;
        protected PandaAnimatorController panda;
        protected SabotageHud sabotageHud;
        protected PromptCoverEffect coverUp;
        protected PandaWalker walker;
        protected AudioSabotageEffect muffle;
        protected SfxPlayer sfx;

        // The player's saved options are put back after each test; tests start from the defaults.
        int savedTiming = -1, savedAudio = -1;

        /// <summary>Every judgement of the current test's run, in order (filled by <see cref="StartWithChart"/>).</summary>
        protected readonly List<JudgeResult> judged = new();

        public override void Setup()
        {
            base.Setup();
            keyboard = InputSystem.AddDevice<Keyboard>();
            savedTiming = PlayerPrefs.GetInt(TimingSetting.PrefsKey, -1);
            savedAudio = PlayerPrefs.GetInt(AudioSabotageSetting.PrefsKey, -1);
            TimingSetting.Level = TimingLevel.Normal;
            AudioSabotageSetting.Level = AudioSabotageLevel.Full;
        }

        static void RestorePref(string key, int value)
        {
            if (value < 0) PlayerPrefs.DeleteKey(key);
            else PlayerPrefs.SetInt(key, value);
        }

        public override void TearDown()
        {
            // Switch the game off (disabling its input actions and stopping audio) while the isolated
            // input system is still active, then let the fixture restore the real one.
            Time.timeScale = 1f;
            RestorePref(TimingSetting.PrefsKey, savedTiming);
            RestorePref(AudioSabotageSetting.PrefsKey, savedAudio);
            PlayerPrefs.Save();
            var game = SceneManager.GetSceneByName(SceneName);
            if (game.IsValid() && game.isLoaded)
                foreach (var root in game.GetRootGameObjects()) root.SetActive(false);
            base.TearDown();
        }

        [UnityTearDown]
        public IEnumerator UnloadGameScene()
        {
            var empty = SceneManager.CreateScene("TestEmpty" + emptySceneCounter++);
            SceneManager.SetActiveScene(empty);
            var game = SceneManager.GetSceneByName(SceneName);
            if (game.IsValid() && game.isLoaded) yield return SceneManager.UnloadSceneAsync(game);
        }

        protected IEnumerator LoadGame()
        {
            SceneManager.LoadScene(SceneName);
            yield return null; // load
            yield return null; // Start
            FindSystems();
        }

        /// <summary>Loads the game, swaps in a small chart so timings are exact, and starts a run.</summary>
        protected IEnumerator StartWithChart(params (double time, int lane)[] notes)
        {
            yield return LoadGame();
            UseChart(notes);
            flow.Play();
        }

        /// <summary>Swaps in a small chart for the next run and records its judgements in <see cref="judged"/>.</summary>
        protected void UseChart(params (double time, int lane)[] notes)
        {
            levelSong.OverrideChart(RhythmChart.FromTimes("test", InputController.LaneCount, notes));
            judged.Clear();
            judge.NoteJudged += judged.Add;
        }

        protected KeyControl LaneKey(int lane) => lane switch
        {
            0 => keyboard.aKey,
            1 => keyboard.sKey,
            2 => keyboard.dKey,
            _ => keyboard.fKey
        };

        protected IEnumerator Tap(KeyControl key)
        {
            PressAndRelease(key);
            yield return null;
        }

        /// <summary>Waits (in real time) until the song clock reaches <paramref name="songTime"/>.</summary>
        protected IEnumerator WaitForSongTime(double songTime, float timeoutSeconds = 10f)
        {
            float waited = 0f;
            while (clock.SongTime < songTime && waited < timeoutSeconds)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.GreaterOrEqual(clock.SongTime, songTime, $"song clock never reached {songTime:F2}s");
        }

        protected IEnumerator WaitForReload(GameFlowController old)
        {
            float waited = 0f;
            while (old != null && waited < 5f) // destroyed Unity objects compare equal to null
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.IsTrue(old == null, "scene did not reload");
            yield return null; // let the new scene's Start run
            FindSystems();
        }

        protected void FindSystems()
        {
            flow = Object.FindAnyObjectByType<GameFlowController>();
            clock = Object.FindAnyObjectByType<RhythmClock>();
            input = Object.FindAnyObjectByType<InputController>();
            screens = Object.FindAnyObjectByType<ScreenUI>();
            lanes = Object.FindAnyObjectByType<LaneController>();
            judge = Object.FindAnyObjectByType<HitJudge>();
            spawner = Object.FindAnyObjectByType<NoteSpawner>();
            levelSong = Object.FindAnyObjectByType<LevelSong>();
            score = Object.FindAnyObjectByType<ScoreManager>();
            results = Object.FindAnyObjectByType<ResultsUI>();
            particles = Object.FindAnyObjectByType<ParticleFeedback>();
            feedback = screens != null ? screens.HudPanel.GetComponent<FeedbackUI>() : null; // HUD starts hidden
            sabotageHud = screens != null ? screens.HudPanel.GetComponent<SabotageHud>() : null;
            sabotage = Object.FindAnyObjectByType<SabotageManager>();
            laneShift = Object.FindAnyObjectByType<LaneShiftEffect>();
            panda = Object.FindAnyObjectByType<PandaAnimatorController>();
            coverUp = Object.FindAnyObjectByType<PromptCoverEffect>();
            walker = Object.FindAnyObjectByType<PandaWalker>();
            muffle = Object.FindAnyObjectByType<AudioSabotageEffect>();
            sfx = Object.FindAnyObjectByType<SfxPlayer>();
            Assert.IsNotNull(flow, "GameFlowController missing");
            Assert.IsNotNull(clock, "RhythmClock missing");
            Assert.IsNotNull(input, "InputController missing");
            Assert.IsNotNull(screens, "ScreenUI missing");
            Assert.IsNotNull(lanes, "LaneController missing");
            Assert.IsNotNull(judge, "HitJudge missing");
            Assert.IsNotNull(spawner, "NoteSpawner missing");
            Assert.IsNotNull(levelSong, "LevelSong missing");
            Assert.IsNotNull(score, "ScoreManager missing");
            Assert.IsNotNull(results, "ResultsUI missing");
            Assert.IsNotNull(particles, "ParticleFeedback missing");
            Assert.IsNotNull(feedback, "FeedbackUI missing from the HUD panel");
            Assert.IsNotNull(sabotageHud, "SabotageHud missing from the HUD panel");
            Assert.IsNotNull(sabotage, "SabotageManager missing");
            Assert.IsNotNull(laneShift, "LaneShiftEffect missing");
            Assert.IsNotNull(panda, "PandaAnimatorController missing");
            Assert.IsNotNull(coverUp, "PromptCoverEffect missing");
            Assert.IsNotNull(walker, "PandaWalker missing");
            Assert.IsNotNull(muffle, "AudioSabotageEffect missing");
            Assert.IsNotNull(sfx, "SfxPlayer missing");
        }
    }
}
