using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace Pandamonium.Tests
{
    /// <summary>Game flow acceptance tests (menu, pause, restart, results, input routing, volume).</summary>
    public class GameFlowTests : GameSceneFixture
    {
        [UnityTest]
        public IEnumerator SceneOpensOnMenuWithEveryReferenceAssigned()
        {
            yield return LoadGame();
            Assert.AreEqual(GameState.Menu, flow.State);
            Assert.IsTrue(screens.StartPanel.activeSelf, "start panel hidden");
            Assert.IsFalse(screens.HudPanel.activeSelf);
            Assert.IsFalse(screens.PausePanel.activeSelf);
            Assert.IsFalse(screens.ResultsPanel.activeSelf);
            Assert.IsFalse(clock.IsRunning);
            CollectionAssert.IsEmpty(FindMissingReferences(), "unassigned serialized references");

            string[] expectedKeys = { "A", "S", "D", "F" };
            for (int i = 0; i < expectedKeys.Length; i++)
                Assert.AreEqual(expectedKeys[i], lanes.GetLane(i).KeyLabelText, $"lane {i} keycap label");
        }

        [UnityTest]
        public IEnumerator PlayButtonStartsARunWithTheSong()
        {
            yield return LoadGame();
            screens.PlayButton.onClick.Invoke();
            Assert.AreEqual(GameState.Playing, flow.State);
            Assert.IsTrue(clock.IsRunning);
            Assert.IsFalse(screens.StartPanel.activeSelf);
            Assert.IsTrue(screens.HudPanel.activeSelf);
            Assert.AreEqual(levelSong.Song.length, clock.Length, 1e-3, "the run should last as long as the song");

            yield return WaitForSongTime(0.3);
            Assert.IsTrue(levelSong.GetComponent<AudioSource>().isPlaying, "the song is not playing");
        }

        [UnityTest]
        public IEnumerator EscPausesAndResumesWithoutResettingTheRun()
        {
            yield return LoadGame();
            flow.Play();
            yield return WaitForSongTime(0.3);

            yield return Tap(keyboard.escapeKey);
            Assert.AreEqual(GameState.Paused, flow.State);
            Assert.AreEqual(0f, Time.timeScale);
            Assert.IsTrue(screens.PausePanel.activeSelf);
            double frozen = clock.SongTime;

            yield return new WaitForSecondsRealtime(0.3f);
            Assert.AreEqual(frozen, clock.SongTime, "song time advanced while paused");

            yield return Tap(keyboard.escapeKey);
            Assert.AreEqual(GameState.Playing, flow.State);
            Assert.AreEqual(1f, Time.timeScale);
            Assert.IsFalse(screens.PausePanel.activeSelf);

            yield return new WaitForSecondsRealtime(0.5f);
            Assert.Greater(clock.SongTime, frozen, "run did not continue after resume");
            Assert.Less(clock.SongTime, frozen + 0.8, "time spent paused leaked into the clock");
        }

        [UnityTest]
        public IEnumerator RestartKeyIsIgnoredWhilePlaying()
        {
            yield return LoadGame();
            flow.Play();
            yield return WaitForSongTime(0.3);
            var before = flow;

            yield return Tap(keyboard.rKey);
            yield return null;
            yield return null;

            Assert.IsTrue(before != null, "R reloaded the scene mid-run");
            Assert.AreEqual(GameState.Playing, flow.State);
            Assert.GreaterOrEqual(clock.SongTime, 0.3);

            // Prove the keyboard is actually reaching the game, so the check above is meaningful.
            yield return Tap(keyboard.escapeKey);
            Assert.AreEqual(GameState.Paused, flow.State, "simulated keys are not reaching the game");
        }

        [UnityTest]
        public IEnumerator RestartFromPauseStartsAFreshRun()
        {
            yield return LoadGame();
            flow.Play();
            yield return WaitForSongTime(0.5);
            yield return Tap(keyboard.escapeKey);
            Assert.AreEqual(GameState.Paused, flow.State);

            var old = flow;
            PressAndRelease(keyboard.rKey);
            yield return WaitForReload(old);

            Assert.AreEqual(GameState.Playing, flow.State, "restart should go straight into a run");
            Assert.Less(clock.SongTime, 0.3, "restart did not reset the clock");
            Assert.AreEqual(1f, Time.timeScale);
            Assert.IsFalse(screens.PausePanel.activeSelf);
            Assert.IsTrue(screens.HudPanel.activeSelf);
        }

        [UnityTest]
        public IEnumerator RunEndsOnResultsThenRetryAndMenuWork()
        {
            yield return LoadGame();
            clock.Length = 0.5f;
            flow.Play();
            float waited = 0f;
            while (flow.State != GameState.Results && waited < 3f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.AreEqual(GameState.Results, flow.State, "run never reached the results screen");
            Assert.IsTrue(screens.ResultsPanel.activeSelf);
            Assert.IsFalse(screens.HudPanel.activeSelf);

            var old = flow;
            screens.RetryButton.onClick.Invoke();
            yield return WaitForReload(old);
            Assert.AreEqual(GameState.Playing, flow.State);
            Assert.Less(clock.SongTime, 0.3);

            yield return Tap(keyboard.escapeKey);
            Assert.AreEqual(GameState.Paused, flow.State);
            old = flow;
            screens.PauseMenuButton.onClick.Invoke();
            yield return WaitForReload(old);
            Assert.AreEqual(GameState.Menu, flow.State);
            Assert.IsTrue(screens.StartPanel.activeSelf);
            Assert.IsFalse(clock.IsRunning);
        }

        [UnityTest]
        public IEnumerator LaneKeysReachLanesOnlyWhilePlaying()
        {
            yield return LoadGame();
            var pressed = new List<int>();
            input.LanePressed += pressed.Add;

            yield return Tap(keyboard.aKey);
            Assert.IsEmpty(pressed, "lane input leaked through on the menu");

            flow.Play();
            yield return Tap(keyboard.aKey);
            yield return Tap(keyboard.sKey);
            yield return Tap(keyboard.dKey);
            yield return Tap(keyboard.fKey);
            CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, pressed, "A/S/D/F should map to lanes 0..3");

            Press(keyboard.aKey);
            yield return null;
            Assert.IsTrue(input.IsLaneHeld(0));
            yield return Tap(keyboard.escapeKey);
            Assert.AreEqual(GameState.Paused, flow.State);
            Assert.IsFalse(input.IsLaneHeld(0), "a lane held through pause stayed pressed");
            Release(keyboard.aKey);
            yield return null;

            pressed.Clear();
            yield return Tap(keyboard.dKey);
            Assert.IsEmpty(pressed, "lane input leaked through while paused");

            input.LanePressed -= pressed.Add;
        }

        [UnityTest]
        public IEnumerator VolumeSliderSetsMasterVolumeAndPauseSliderAgrees()
        {
            yield return LoadGame();
            float originalVolume = AudioListener.volume;
            bool hadPref = PlayerPrefs.HasKey(VolumeSetting.PrefsKey);
            float originalPref = PlayerPrefs.GetFloat(VolumeSetting.PrefsKey, originalVolume);
            try
            {
                var startSlider = screens.StartPanel.GetComponentInChildren<Slider>();
                startSlider.value = 0.25f;
                Assert.AreEqual(0.25f, AudioListener.volume, 1e-4f);
                Assert.AreEqual(0.25f, PlayerPrefs.GetFloat(VolumeSetting.PrefsKey), 1e-4f);

                flow.Play();
                yield return Tap(keyboard.escapeKey);
                Assert.AreEqual(GameState.Paused, flow.State);
                var pauseSlider = screens.PausePanel.GetComponentInChildren<Slider>();
                Assert.AreEqual(0.25f, pauseSlider.value, 1e-4f, "pause-screen slider does not show the current volume");
            }
            finally
            {
                // Do not leave the developer's real volume setting changed by the test.
                AudioListener.volume = originalVolume;
                if (hadPref) PlayerPrefs.SetFloat(VolumeSetting.PrefsKey, originalPref);
                else PlayerPrefs.DeleteKey(VolumeSetting.PrefsKey);
            }
        }

        /// <summary>Every serialized object reference on the game's own components must be assigned.</summary>
        static List<string> FindMissingReferences()
        {
            var missing = new List<string>();
            foreach (var behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
            {
                var type = behaviour.GetType();
                if (type.Namespace != "Pandamonium") continue;
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (!field.IsPublic && !field.IsDefined(typeof(SerializeField), false)) continue;
                    string where = $"{behaviour.name}/{type.Name}.{field.Name}";
                    if (typeof(Object).IsAssignableFrom(field.FieldType))
                    {
                        if ((Object)field.GetValue(behaviour) == null) missing.Add(where);
                    }
                    else if (field.FieldType.IsArray && typeof(Object).IsAssignableFrom(field.FieldType.GetElementType()))
                    {
                        var array = (System.Array)field.GetValue(behaviour);
                        if (array == null || array.Length == 0) missing.Add(where + " (empty)");
                        else
                            for (int i = 0; i < array.Length; i++)
                                if ((Object)array.GetValue(i) == null) missing.Add($"{where}[{i}]");
                    }
                }
            }
            return missing;
        }
    }
}
