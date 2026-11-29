using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;

namespace Pandamonium.Tests
{
    /// <summary>
    /// Phase 7: feedback sounds and particles, the Relaxed timing option, and one full playthrough
    /// of the shipped level (song, chart and all five sabotages) by an autoplayer.
    /// </summary>
    public class IntegrationTests : GameSceneFixture
    {
        [UnityTest]
        public IEnumerator HitsTickAndMissesBonkWithAGreyPuff()
        {
            yield return StartWithChart((1.0, 0), (1.5, 1), (2.0, 2));
            yield return WaitForSongTime(0.995);
            yield return Tap(LaneKey(0));
            yield return WaitForSongTime(1.495);
            yield return Tap(LaneKey(1));
            Assert.AreEqual(2, sfx.HitSounds);
            Assert.AreEqual(0, sfx.MissSounds);
            StringAssert.StartsWith("Hit", sfx.LastPlayed);

            yield return WaitForSongTime(2.0 + judge.Windows.good + 0.05); // the third note goes unplayed
            Assert.AreEqual(Judgement.Miss, judged.Last().Judgement);
            Assert.AreEqual(1, sfx.MissSounds);
            Assert.AreEqual("Miss", sfx.LastPlayed);
            Assert.AreEqual(1, particles.MissPuffCount);
            Assert.Greater(particles.GetBurst(2).particleCount, 0, "no miss puff on lane D");
            Assert.AreNotSame(muffle.Filter.GetComponent<AudioSource>(), sfx.Source,
                "hit sounds must not go through the music's muffle filter");
        }

        [UnityTest]
        public IEnumerator AWrongKeyBreaksTheComboAndCostsPoints()
        {
            yield return StartWithChart((1.0, 0), (1.5, 1), (2.0, 2), (3.0, 3));
            yield return WaitForSongTime(0.995);
            yield return Tap(LaneKey(0));
            yield return WaitForSongTime(1.495);
            yield return Tap(LaneKey(1));
            yield return WaitForSongTime(1.995);
            yield return Tap(LaneKey(2));
            Assert.AreEqual(3, score.Stats.Combo);
            int scoreBefore = score.Stats.Score;
            int puffs = particles.MissPuffCount;

            // F with no F note anywhere near: the combo breaks and the penalty comes off the score.
            yield return WaitForSongTime(2.4);
            yield return Tap(LaneKey(3));
            Assert.AreEqual(0, score.Stats.Combo, "a wrong key should break the combo");
            Assert.AreEqual(3, score.Stats.MaxCombo);
            Assert.AreEqual(scoreBefore - score.Rules.wrongKeyPenalty, score.Stats.Score, "a wrong key should cost the penalty");
            Assert.AreEqual(1.0, score.Stats.Accuracy, 1e-9, "a wrong key shouldn't cost accuracy");
            Assert.AreEqual(3, judged.Count, "a wrong key judged a note");
            Assert.AreEqual(1, score.Stats.StrayPressCount);
            StringAssert.Contains("WRONG KEY", feedback.JudgementLabel.text);
            StringAssert.Contains("-" + score.Rules.wrongKeyPenalty, feedback.JudgementLabel.text);
            Assert.AreEqual(puffs + 1, particles.MissPuffCount, "no puff on the wrong lane");
            Assert.AreEqual("Miss", sfx.LastPlayed);
            Assert.AreEqual("", feedback.ComboLabel.text, "the combo counter should disappear");

            // The F note itself is still there to hit.
            yield return WaitForSongTime(2.995);
            yield return Tap(LaneKey(3));
            Assert.IsTrue(judged.Last().IsHit);
            Assert.AreEqual(1, score.Stats.Combo);

            // While paused, presses do nothing at all.
            yield return Tap(keyboard.escapeKey);
            yield return Tap(LaneKey(0));
            Assert.AreEqual(1, score.Stats.Combo, "a press while paused broke the combo");
            Assert.AreEqual(1, score.Stats.StrayPressCount);
        }

        [UnityTest]
        public IEnumerator MashingAllFourKeysCannotBuildACombo()
        {
            var notes = Enumerable.Range(0, 8).Select(i => (1.0 + i * 0.5, i % 4)).ToArray();
            yield return StartWithChart(notes);
            foreach (var (time, _) in notes)
            {
                yield return WaitForSongTime(time - 0.005);
                for (int lane = 0; lane < 4; lane++) PressAndRelease(LaneKey(lane));
                yield return null;
            }
            Assert.AreEqual(notes.Length, judged.Count(r => r.IsHit), "mashing still hits the notes");
            // Keys are handled A, S, D, F in turn, so an F hit (pressed last) can carry 1 into the
            // next A note; beyond that every mash breaks the combo.
            Assert.LessOrEqual(score.Stats.MaxCombo, 2, "mashing kept a combo going");
            Assert.GreaterOrEqual(score.Stats.StrayPressCount, notes.Length * 3);
            Assert.Less(score.Stats.Score, notes.Length * score.Rules.perfectPoints, "mashing should score less than clean play");
        }

        [UnityTest]
        public IEnumerator RelaxedTimingWidensTheWindowsAndSaysSoOnTheResults()
        {
            TimingSetting.Level = TimingLevel.Relaxed;
            yield return StartWithChart((1.0, 0), (2.0, 1));
            Assert.AreEqual(TimingLevel.Relaxed, judge.TimingLevel);
            Assert.AreEqual(0.24f, judge.Windows.good, 1e-5f);
            Assert.AreEqual(0.12f, judge.Windows.perfect, 1e-5f);

            // 0.2 s late: a Miss on Normal timing (Good is +/-0.16 s), a Good on Relaxed.
            yield return WaitForSongTime(1.19);
            yield return Tap(LaneKey(0));
            Assert.AreEqual(Judgement.Good, judged.Single().Judgement, $"error {judged.Single().Error:F3}");

            // 0.1 s late: a Good on Normal, a Perfect on Relaxed.
            yield return WaitForSongTime(2.09);
            yield return Tap(LaneKey(1));
            Assert.AreEqual(Judgement.Perfect, judged.Last().Judgement, $"error {judged.Last().Error:F3}");

            clock.Length = 2.6f;
            float waited = 0f;
            while (flow.State != GameState.Results && waited < 3f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.AreEqual(GameState.Results, flow.State);
            StringAssert.Contains("Relaxed timing", results.TimingLabel.text);
        }

        [UnityTest]
        public IEnumerator ThePandasCuesAreHeardAndTheBoardKicksUpDust()
        {
            // Lane shift: a giggle with the butt-shake.
            yield return LoadGame();
            UseChart((60.0, 0));
            sabotage.OverrideSchedule(new SabotageEvent
            {
                effect = laneShift, telegraphAt = 0.5f, activateAt = 2.2f, recoverAt = 3.0f,
                variant = (int)LaneShiftPattern.SwapPairs
            });
            flow.Play();
            yield return WaitForSongTime(0.7);
            Assert.AreEqual("PandaGiggle", sfx.LastPlayed);

            // Cover-up: a whoosh as it's flung, a slap and dust as it lands.
            yield return LoadGame();
            UseChart((60.0, 0));
            sabotage.OverrideSchedule(new SabotageEvent
            {
                effect = coverUp, telegraphAt = 0.5f, activateAt = 4.0f, recoverAt = 6.0f, variant = 2
            });
            flow.Play();
            yield return WaitForSongTime(4.1);
            Assert.AreEqual("BoardWhoosh", sfx.LastPlayed);
            yield return WaitForSongTime(4.7);
            Assert.AreEqual("BoardSlap", sfx.LastPlayed);
            var dust = coverUp.Board.parent.Find("BoardDust").GetComponent<ParticleSystem>();
            Assert.Greater(dust.particleCount, 0, "no dust where the board landed");
            Assert.Less(Vector3.Distance(dust.transform.position, coverUp.CoverPose(2).position), 0.05f);
        }

        /// <summary>
        /// Plays the whole shipped level as a perfect player would: presses each note's key on its
        /// beat, whatever the panda is doing. Every note must be judged once and hit, every sabotage
        /// must play out (the panda reaching its throwing spots in time), and the level must end on
        /// the results screen with everything back to normal.
        /// </summary>
        [UnityTest, Timeout(240000)]
        public IEnumerator AnAutoplayerSurvivesTheWholeLevel()
        {
            yield return LoadGame();
            judged.Clear();
            judge.NoteJudged += judged.Add;

            var phases = new List<(System.Type effect, SabotagePhase phase)>();
            var coverArrivals = new List<bool>();
            sabotage.PhaseChanged += phase =>
            {
                if (sabotage.CurrentEffect != null) phases.Add((sabotage.CurrentEffect.GetType(), phase));
                if (phase == SabotagePhase.Active && sabotage.CurrentEffect is PromptCoverEffect)
                    coverArrivals.Add(walker.HasArrived);
            };

            flow.Play();
            CollectionAssert.IsEmpty(sabotage.Problems);
            var notes = levelSong.Chart.Notes;

            foreach (var chord in notes.GroupBy(n => n.Time).OrderBy(g => g.Key))
            {
                yield return WaitForSongTime(chord.Key - 0.008);
                foreach (var note in chord) PressAndRelease(LaneKey(note.Lane));
                yield return null;
            }

            float waited = 0f;
            while (flow.State != GameState.Results && waited < 8f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.AreEqual(GameState.Results, flow.State, "the level didn't end");

            // Every note judged once, all hit.
            Assert.AreEqual(notes.Count, judged.Count, "notes lost");
            Assert.AreEqual(notes.Count, judged.Select(r => r.Note.Id).Distinct().Count(), "a note was judged twice");
            var misses = judged.Where(r => !r.IsHit).Select(r => $"{r.Note.Time:F2}s lane {r.Note.Lane}").ToList();
            CollectionAssert.IsEmpty(misses, "the autoplayer missed (a sabotage got in the way?)");
            Assert.GreaterOrEqual(score.Stats.Accuracy, 0.999);
            Assert.AreEqual(notes.Count, score.Stats.MaxCombo);

            // Every sabotage ran its course, in order, and the panda was always in place in time.
            var actives = phases.Where(p => p.phase == SabotagePhase.Active).Select(p => p.effect).ToList();
            CollectionAssert.AreEqual(new[]
            {
                typeof(LaneShiftEffect), typeof(PromptCoverEffect), typeof(PromptCoverEffect),
                typeof(LaneShiftEffect), typeof(AudioSabotageEffect)
            }, actives);
            Assert.AreEqual(5, phases.Count(p => p.phase == SabotagePhase.Recovering), "a sabotage never recovered");
            CollectionAssert.AreEqual(new[] { true, true }, coverArrivals, "the panda was late to its throwing spot");

            // Everything back to normal on the results screen.
            Assert.IsTrue(lanes.IsHome);
            for (int lane = 0; lane < lanes.LaneCount; lane++) Assert.IsTrue(lanes.GetLane(lane).LabelVisible);
            Assert.IsTrue(coverUp.BoardAtRest);
            Assert.IsTrue(walker.IsHome);
            Assert.IsFalse(walker.GetComponent<NavMeshAgent>().enabled);
            Assert.IsFalse(muffle.Filter.enabled);
            Assert.AreEqual(muffle.BaseVolume, muffle.Filter.GetComponent<AudioSource>().volume, 1e-6f);
            Assert.AreEqual("S", results.GradeLabel.text);
        }
    }
}
