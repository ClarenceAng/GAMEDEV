using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Pandamonium.Tests
{
    /// <summary>
    /// Phase 6 acceptance tests in the real scene: the panda warns, the music is muffled and then
    /// restored exactly (also through pause, restart and the end of the song), timing and judging
    /// are untouched, and the player's Full / Reduced / Off setting is honoured.
    /// </summary>
    public class AudioSabotageTests : GameSceneFixture
    {
        // Test schedule: shush from 0.5 s, muffle fades in 2.5-3.0 s, fades out from 5.0 s (normal by 5.5 s).
        const float WarnAt = 0.5f, OnAt = 2.5f, OffAt = 5.0f;

        AudioSource Music => muffle.Filter.GetComponent<AudioSource>();

        IEnumerator StartRun(params (double time, int lane)[] notes)
        {
            yield return LoadGame();
            UseChart(notes);
            sabotage.OverrideSchedule(new SabotageEvent
            {
                effect = muffle, telegraphAt = WarnAt, activateAt = OnAt, recoverAt = OffAt, variant = 0
            });
            flow.Play();
            CollectionAssert.IsEmpty(sabotage.Problems, "the test schedule should be legal");
            Assert.AreEqual(1, sabotage.Plan.Count);
        }

        void AssertNormal(string when)
        {
            Assert.IsFalse(muffle.Filter.enabled, $"{when}: filter still on");
            Assert.AreEqual(22000f, muffle.Filter.cutoffFrequency, 1e-3f, $"{when}: cutoff not restored");
            Assert.AreEqual(muffle.BaseVolume, Music.volume, 1e-6f, $"{when}: music volume not restored");
            Assert.AreEqual(0f, muffle.Amount, when);
        }

        [UnityTest]
        public IEnumerator PandaShushesThenTheMusicIsMuffledAndRestoredWhileTimingStaysExact()
        {
            yield return StartRun((3.4, 1), (4.2, 2), (6.0, 0));
            Assert.AreEqual(1f, Music.volume, 1e-6f, "the music should start at full volume");

            yield return WaitForSongTime(0.3);
            AssertNormal("before");

            // Warning: the panda shushes, the banner warns, the music is still normal.
            yield return WaitForSongTime(1.2);
            Assert.AreEqual(SabotagePhase.Telegraph, sabotage.Phase);
            Assert.AreEqual(PandaAction.Shush, panda.CurrentAction);
            StringAssert.Contains("MUFFLE", sabotageHud.TitleLabel.text);
            AssertNormal("during the warning");

            // Half way through the fade-in: partly muffled.
            yield return WaitForSongTime(OnAt + 0.2);
            Assert.That(muffle.Amount, Is.GreaterThan(0.05f).And.LessThan(0.95f), "the muffle should fade in");

            // Fully muffled: low cutoff, quieter, but still playing.
            yield return WaitForSongTime(OnAt + 0.6);
            Assert.AreEqual(SabotagePhase.Active, sabotage.Phase);
            Assert.AreEqual(1f, muffle.Amount, 1e-4f);
            Assert.IsTrue(muffle.Filter.enabled);
            Assert.AreEqual(500f, muffle.Filter.cutoffFrequency, 1f);
            Assert.AreEqual(0.55f, Music.volume, 1e-3f);
            Assert.IsTrue(Music.isPlaying, "the music must keep playing");
            Assert.AreEqual(1f, Music.pitch, "pitch changes would pull the music off the song clock");
            StringAssert.Contains("Trust the notes", sabotageHud.HintLabel.text);

            // Judging doesn't care: notes hit on time are still Perfect.
            yield return WaitForSongTime(3.395);
            yield return Tap(LaneKey(1));
            yield return WaitForSongTime(4.195);
            yield return Tap(LaneKey(2));
            Assert.AreEqual(2, judged.Count);
            Assert.IsTrue(judged.All(r => r.IsHit), string.Join(", ", judged.Select(r => r.Judgement)));

            // Restored: filter off, exact volume back.
            yield return WaitForSongTime(OffAt + 0.6);
            Assert.AreEqual(SabotagePhase.Idle, sabotage.Phase);
            AssertNormal("after recovery");
            StringAssert.Contains("NORMAL", sabotageHud.TitleLabel.text);
        }

        [UnityTest]
        public IEnumerator ThePlayersSettingReducesOrSwitchesOffTheMuffleEvenMidWay()
        {
            AudioSabotageSetting.Level = AudioSabotageLevel.Reduced;
            yield return StartRun((8.0, 0));

            yield return WaitForSongTime(OnAt + 0.7);
            Assert.AreEqual(AudioSabotageSetting.Strength(AudioSabotageLevel.Reduced), muffle.Amount, 1e-4f);
            Assert.That(muffle.Filter.cutoffFrequency, Is.GreaterThan(2000f).And.LessThan(10000f), "reduced should be a light muffle");
            Assert.That(Music.volume, Is.GreaterThan(0.75f).And.LessThan(1f));

            // Switched off from the pause screen while muffled: normal at once, before resuming.
            yield return Tap(keyboard.escapeKey);
            Assert.AreEqual(GameState.Paused, flow.State);
            var toggle = screens.PausePanel.GetComponentInChildren<AudioSabotageButton>();
            Assert.IsNotNull(toggle, "no audio sabotage button on the pause screen");
            var label = toggle.GetComponentInChildren<TMPro.TMP_Text>();
            StringAssert.EndsWith("Reduced", label.text);
            toggle.GetComponent<UnityEngine.UI.Button>().onClick.Invoke(); // Reduced -> Off
            Assert.AreEqual(AudioSabotageLevel.Off, AudioSabotageSetting.Level);
            StringAssert.EndsWith("Off", label.text);
            yield return null;
            AssertNormal("switched off mid-muffle");

            yield return Tap(keyboard.escapeKey);
            yield return WaitForSongTime(OnAt + 1.2);
            Assert.AreEqual(SabotagePhase.Active, sabotage.Phase, "the sabotage still runs (and is still shown)");
            AssertNormal("with audio sabotage off");
            StringAssert.Contains("switched off", sabotageHud.HintLabel.text);

            // Back to Full: the muffle comes straight back.
            AudioSabotageSetting.Level = AudioSabotageLevel.Full;
            yield return null;
            Assert.AreEqual(1f, muffle.Amount, 1e-4f);
            Assert.AreEqual(500f, muffle.Filter.cutoffFrequency, 1f);
        }

        [UnityTest]
        public IEnumerator PauseFreezesTheFadeAndSongEndOrRestartRestoresTheMusic()
        {
            yield return StartRun((8.0, 0));

            yield return WaitForSongTime(OnAt + 0.2); // mid fade-in
            yield return Tap(keyboard.escapeKey);
            yield return null;
            float cutoff = muffle.Filter.cutoffFrequency, volume = Music.volume;
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.AreEqual(cutoff, muffle.Filter.cutoffFrequency, "the fade carried on while paused");
            Assert.AreEqual(volume, Music.volume);

            // Restart while muffled: the new run starts with normal sound.
            var old = flow;
            yield return Tap(keyboard.rKey);
            yield return WaitForReload(old);
            Assert.AreEqual(GameState.Playing, flow.State);
            AssertNormal("after restart");

            // The song ends while muffled: the sound is put back before the results.
            yield return StartRun((8.0, 0));
            clock.Length = 3.4f;
            yield return WaitForSongTime(3.1);
            Assert.AreEqual(1f, muffle.Amount, 1e-4f);
            float waited = 0f;
            while (flow.State != GameState.Results && waited < 3f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.AreEqual(GameState.Results, flow.State);
            AssertNormal("at the results screen");
        }

        [UnityTest]
        public IEnumerator TheFinaleIsMuffledAndClearsBeforeTheLastChords()
        {
            yield return LoadGame();
            flow.Play();
            CollectionAssert.IsEmpty(sabotage.Problems);
            var plans = sabotage.Plan.Where(p => sabotage.Schedule[p.ScheduleIndex].effect is AudioSabotageEffect).ToList();
            Assert.AreEqual(1, plans.Count, "the finale should have one muffle");
            var plan = plans[0];
            Assert.GreaterOrEqual(plan.ActivateAt, 62.0, "muffle should be in the finale");
            Assert.Less(plan.EndAt, levelSong.Chart.Notes.Last().Time, "the last notes should be heard clearly");

            // Every kind of sabotage is in the level.
            var kinds = sabotage.Plan.Select(p => sabotage.Schedule[p.ScheduleIndex].effect.GetType()).Distinct().ToList();
            CollectionAssert.AreEquivalent(new[] { typeof(LaneShiftEffect), typeof(PromptCoverEffect), typeof(AudioSabotageEffect) }, kinds);
        }
    }
}
