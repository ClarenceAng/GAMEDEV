using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Pandamonium.Tests
{
    /// <summary>
    /// Phase 3 acceptance tests in the real scene: score, combo and accuracy follow the judge,
    /// the HUD and results screen show the run's real stats, and hit particles fire on hits only.
    /// </summary>
    public class ScoringFlowTests : GameSceneFixture
    {
        /// <summary>Taps the lane right on the note's time (a Perfect).</summary>
        IEnumerator HitOnTime(double noteTime, int lane)
        {
            yield return WaitForSongTime(noteTime - 0.005);
            yield return Tap(LaneKey(lane));
        }

        /// <summary>Taps the lane about 0.12 s late (a Good: between the 0.08 s and 0.16 s windows).</summary>
        IEnumerator HitLate(double noteTime, int lane)
        {
            yield return WaitForSongTime(noteTime + 0.115);
            yield return Tap(LaneKey(lane));
        }

        IEnumerator WaitForResults(float timeoutSeconds = 10f)
        {
            float waited = 0f;
            while (flow.State != GameState.Results && waited < timeoutSeconds)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.AreEqual(GameState.Results, flow.State, "the run never reached the results screen");
        }

        /// <summary>The stats as they should be, recomputed independently from the judge's own log.</summary>
        void AssertStatsMatchJudgements()
        {
            var stats = score.Stats;
            int perfect = judged.Count(r => r.Judgement == Judgement.Perfect);
            int good = judged.Count(r => r.Judgement == Judgement.Good);
            int miss = judged.Count(r => r.Judgement == Judgement.Miss);
            Assert.AreEqual(perfect, stats.PerfectCount, "Perfect count");
            Assert.AreEqual(good, stats.GoodCount, "Good count");
            Assert.AreEqual(miss, stats.MissCount, "Miss count");
            Assert.AreEqual(judged.Sum(r => score.Rules.PointsFor(r.Judgement)), stats.Score, "score");
        }

        [UnityTest]
        public IEnumerator StatsChangeOnlyFromJudgements()
        {
            yield return StartWithChart((2.4, 0), (3.0, 1), (3.6, 2));
            var start = score.Stats;
            Assert.AreEqual(0, start.Score);
            Assert.AreEqual("0", feedback.ScoreLabel.text);

            // Presses with no note anywhere near, time passing, and a pause: nothing changes.
            yield return WaitForSongTime(0.8);
            for (int lane = 0; lane < 4; lane++) yield return Tap(LaneKey(lane));
            yield return Tap(keyboard.escapeKey);
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Tap(keyboard.escapeKey);
            yield return WaitForSongTime(1.5);
            Assert.AreSame(start, score.Stats, "the run's stats were replaced mid-run");
            Assert.AreEqual(0, score.Stats.JudgedCount, "stats changed without a judgement");
            Assert.AreEqual(0, score.Stats.Score);
            Assert.AreEqual(0, score.Stats.Combo);

            // Through the notes, the stats match the judge's verdicts on every frame.
            bool hit = false;
            while (clock.SongTime < 3.6 + judge.Windows.good + 0.15)
            {
                if (!hit && clock.SongTime >= 2.395)
                {
                    PressAndRelease(LaneKey(0));
                    hit = true;
                }
                yield return null;
                AssertStatsMatchJudgements();
            }
            Assert.AreEqual(3, judged.Count, "expected all three notes judged");
            Assert.AreEqual(ScoreText.Score(score.Stats.Score), feedback.ScoreLabel.text, "HUD score is stale");
            Assert.AreEqual("Accuracy " + ScoreText.Accuracy(score.Stats.Accuracy), feedback.AccuracyLabel.text);
        }

        [UnityTest]
        public IEnumerator ComboResetsOnMissMaxComboPersistsAndResultsMatchTheRun()
        {
            // Planned run: Perfect, Perfect, Perfect, (unpressed) Miss, Good, Perfect.
            yield return StartWithChart((2.4, 0), (2.9, 1), (3.4, 2), (3.9, 3), (4.4, 0), (4.9, 1));
            clock.Length = 5.6f;

            yield return HitOnTime(2.4, 0);
            yield return HitOnTime(2.9, 1);
            yield return HitOnTime(3.4, 2);
            Assert.AreEqual(3, score.Stats.Combo);
            StringAssert.StartsWith("3", feedback.ComboLabel.text, "combo counter not showing the combo");

            yield return WaitForSongTime(3.9 + judge.Windows.good + 0.05);
            Assert.AreEqual(Judgement.Miss, judged.Last().Judgement);
            Assert.AreEqual(0, score.Stats.Combo, "a miss must reset the combo");
            Assert.AreEqual(3, score.Stats.MaxCombo, "max combo lost on the miss");
            Assert.AreEqual("", feedback.ComboLabel.text, "combo counter still showing after a miss");
            StringAssert.StartsWith("MISS", feedback.JudgementLabel.text);

            yield return HitLate(4.4, 0);
            StringAssert.StartsWith("GOOD", feedback.JudgementLabel.text);
            StringAssert.Contains("LATE", feedback.JudgementLabel.text);
            yield return HitOnTime(4.9, 1);
            Assert.AreEqual(2, score.Stats.Combo);
            Assert.AreEqual(3, score.Stats.MaxCombo, "max combo must persist while a shorter combo runs");

            var expected = new[] { Judgement.Perfect, Judgement.Perfect, Judgement.Perfect, Judgement.Miss, Judgement.Good, Judgement.Perfect };
            CollectionAssert.AreEqual(expected, judged.Select(r => r.Judgement).ToArray(),
                "the run didn't go as planned: " + string.Join(", ", judged.Select(r => $"{r.Judgement} {r.Error * 1000:F0}ms")));

            yield return WaitForResults();
            var stats = score.Stats;
            Assert.AreEqual(460, stats.Score);            // 4 x 100 + 60 + 0
            Assert.AreEqual(5.0 / 6.0, stats.Accuracy, 1e-12);
            Assert.AreEqual(6, stats.JudgedCount);
            Assert.AreEqual(stats.TotalNotes, stats.JudgedCount);

            Assert.AreEqual("B", results.GradeLabel.text);  // 83.3%: B is 70% to 85%
            Assert.AreEqual("460", results.ScoreLabel.text);
            Assert.AreEqual("83.3%", results.AccuracyLabel.text);
            Assert.AreEqual("3", results.MaxComboLabel.text);
            Assert.AreEqual("Perfect 4    Good 1    Miss 1", results.BreakdownLabel.text);
        }

        [UnityTest]
        public IEnumerator StatsAreFinalWhenTheResultsScreenAppears()
        {
            yield return LoadGame();
            // Worst case for event order: re-enabling the judge makes it subscribe to the clock
            // AFTER the game flow. The results must still be final, which only holds because the
            // judge settles the run on the clock's SongEnded, raised before Finished.
            judge.enabled = false;
            judge.enabled = true;
            int judgedWhenShown = -1;
            string accuracyShown = null, gradeShown = null;
            flow.StateChanged += state =>
            {
                if (state != GameState.Results) return;
                judgedWhenShown = score.Stats.JudgedCount;
                accuracyShown = results.AccuracyLabel.text;
                gradeShown = results.GradeLabel.text;
            };
            clock.Length = 1.0f; // end long before the chart does: every note is missed at the end
            flow.Play();
            yield return WaitForResults();

            int total = levelSong.Chart.Notes.Count;
            Assert.AreEqual(total, judgedWhenShown, "results appeared before the last notes were judged");
            Assert.AreEqual(total, score.Stats.MissCount);
            Assert.AreEqual("0.0%", accuracyShown);
            Assert.AreEqual("D", gradeShown);
        }

        [UnityTest]
        public IEnumerator HitsBurstMissesPuffAndEachLaneReusesItsSystem()
        {
            yield return StartWithChart((2.4, 1), (3.0, 2), (3.6, 3), (5.0, 1));
            int systemsInScene = Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include).Length;
            var lane1 = particles.GetBurst(1);

            yield return HitOnTime(2.4, 1);
            Assert.AreEqual(1, particles.BurstCount);
            Assert.Greater(lane1.particleCount, 0, "a Perfect hit emitted no particles");
            Assert.AreEqual(0, particles.GetBurst(0).particleCount, "particles appeared on the wrong lane");
            Assert.AreEqual(0, particles.GetBurst(2).particleCount, "particles appeared on the wrong lane");

            // An unpressed note: a Miss gets only the small grey puff, not a hit burst.
            yield return WaitForSongTime(3.0 + judge.Windows.good + 0.05);
            Assert.AreEqual(Judgement.Miss, judged.Last().Judgement);
            Assert.AreEqual(1, particles.BurstCount, "a miss played a hit burst");
            Assert.AreEqual(1, particles.MissPuffCount);
            Assert.That(particles.GetBurst(2).particleCount, Is.InRange(1, 5), "a miss should leave a small puff");

            yield return HitLate(3.6, 3);
            Assert.AreEqual(Judgement.Good, judged.Last().Judgement);
            Assert.AreEqual(2, particles.BurstCount);
            Assert.Greater(particles.GetBurst(3).particleCount, 0, "a Good hit emitted no particles");

            // The first burst dies out, then lane 1's same system fires again for the next hit.
            yield return WaitForSongTime(4.6);
            Assert.AreEqual(0, lane1.particleCount, "burst particles never died out");
            yield return HitOnTime(5.0, 1);
            Assert.AreEqual(3, particles.BurstCount);
            Assert.Greater(lane1.particleCount, 0, "the lane's system did not fire again");
            Assert.AreSame(lane1, particles.GetBurst(1));
            Assert.AreEqual(systemsInScene, Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Include).Length,
                "particle systems were created during play instead of reused");
        }

        [UnityTest]
        public IEnumerator RestartStartsWithFreshStats()
        {
            yield return LoadGame();
            flow.Play();
            yield return WaitForSongTime(4.3); // the first real note (4.0 s) is due and missed
            Assert.Greater(score.Stats.MissCount, 0);
            yield return Tap(keyboard.escapeKey);

            var old = flow;
            yield return Tap(keyboard.rKey);
            yield return WaitForReload(old);
            Assert.AreEqual(GameState.Playing, flow.State);
            Assert.AreEqual(0, score.Stats.JudgedCount, "stats survived the restart");
            Assert.AreEqual(0, score.Stats.Score);
            Assert.AreEqual(0, score.Stats.MaxCombo);
            Assert.AreEqual("0", feedback.ScoreLabel.text);
            Assert.AreEqual("", feedback.ComboLabel.text);
        }
    }
}
