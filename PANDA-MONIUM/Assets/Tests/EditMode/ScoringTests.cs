using NUnit.Framework;

namespace Pandamonium.Tests
{
    /// <summary>The scoring policy (ScoreRules), the run stats (ScoreTracker) and how they are written (ScoreText).</summary>
    public class ScoringTests
    {
        static int nextId;

        static JudgeResult R(Judgement judgement, double error = 0.0) =>
            new(new NoteData(nextId++, 0, 1.0), judgement, error);

        static ScoreTracker Track(params JudgeResult[] results)
        {
            var stats = new ScoreTracker(new ScoreRules(), 10);
            foreach (var r in results) stats.Add(r);
            return stats;
        }

        [Test]
        public void PerfectIs100GoodIs60MissIs0()
        {
            Assert.AreEqual(100, Track(R(Judgement.Perfect)).Score);
            Assert.AreEqual(60, Track(R(Judgement.Good)).Score);
            Assert.AreEqual(0, Track(R(Judgement.Miss)).Score);
            Assert.AreEqual(260, Track(R(Judgement.Perfect), R(Judgement.Miss), R(Judgement.Good), R(Judgement.Perfect)).Score);
        }

        [Test]
        public void PointsFollowTheRules()
        {
            var rules = new ScoreRules { perfectPoints = 300, goodPoints = 100, missPoints = -10 };
            var stats = new ScoreTracker(rules, 3);
            stats.Add(R(Judgement.Perfect));
            stats.Add(R(Judgement.Good));
            stats.Add(R(Judgement.Miss));
            Assert.AreEqual(390, stats.Score);
        }

        [Test]
        public void ComboCountsHitsInARowAndAMissResetsIt()
        {
            var stats = Track(R(Judgement.Perfect), R(Judgement.Good), R(Judgement.Perfect));
            Assert.AreEqual(3, stats.Combo);
            stats.Add(R(Judgement.Miss));
            Assert.AreEqual(0, stats.Combo);
            stats.Add(R(Judgement.Good));
            Assert.AreEqual(1, stats.Combo);
        }

        [Test]
        public void MaxComboPersistsAfterTheComboBreaks()
        {
            var stats = Track(R(Judgement.Perfect), R(Judgement.Perfect), R(Judgement.Perfect), R(Judgement.Miss),
                R(Judgement.Perfect), R(Judgement.Good));
            Assert.AreEqual(2, stats.Combo);
            Assert.AreEqual(3, stats.MaxCombo);
            stats.Add(R(Judgement.Perfect));
            stats.Add(R(Judgement.Perfect));
            Assert.AreEqual(4, stats.MaxCombo, "a longer combo becomes the new max");
        }

        [Test]
        public void AccuracyIsHitsOverJudgedNotes()
        {
            Assert.AreEqual(1.0, Track().Accuracy, "100% before anything is judged");
            var stats = Track(R(Judgement.Perfect), R(Judgement.Good), R(Judgement.Miss), R(Judgement.Perfect));
            Assert.AreEqual(3.0 / 4.0, stats.Accuracy, 1e-12, "Perfect and Good count the same for accuracy");
            Assert.AreEqual(4, stats.JudgedCount);
            Assert.AreEqual(3, stats.HitCount);
            Assert.AreEqual(2, stats.PerfectCount);
            Assert.AreEqual(1, stats.GoodCount);
            Assert.AreEqual(1, stats.MissCount);
        }

        [Test]
        public void AResultWithoutAJudgementChangesNothing()
        {
            var stats = Track(R(Judgement.Perfect), R(Judgement.Perfect));
            stats.Add(default);
            stats.Add(R(Judgement.None));
            Assert.AreEqual(200, stats.Score);
            Assert.AreEqual(2, stats.Combo);
            Assert.AreEqual(2, stats.JudgedCount);
        }

        [TestCase(1.0, "S")]
        [TestCase(0.95, "S")]
        [TestCase(0.9499, "A")]
        [TestCase(0.85, "A")]   // 0.85f is a hair above 0.85: the boundary must still count
        [TestCase(0.8499, "B")]
        [TestCase(0.70, "B")]
        [TestCase(0.50, "C")]
        [TestCase(0.4999, "D")]
        [TestCase(0.0, "D")]
        public void GradeComesFromAccuracyBands(double accuracy, string grade)
        {
            Assert.AreEqual(grade, new ScoreRules().GradeFor(accuracy));
        }

        [Test]
        public void GradeBandsWorkInAnyOrder()
        {
            var rules = new ScoreRules { grades = new[] { new GradeBand("B", 0.7f), new GradeBand("S", 0.95f), new GradeBand("A", 0.85f) } };
            Assert.AreEqual("A", rules.GradeFor(0.9));
            Assert.AreEqual("S", rules.GradeFor(0.99));
        }

        [Test]
        public void MeanHitErrorAveragesHitsOnly()
        {
            var stats = Track(R(Judgement.Perfect, 0.02), R(Judgement.Good, -0.12), R(Judgement.Miss, 0.16),
                R(Judgement.Perfect, 0.04));
            Assert.AreEqual((0.02 - 0.12 + 0.04) / 3.0, stats.MeanHitError, 1e-12);
            Assert.AreEqual(0.0, Track(R(Judgement.Miss, 0.16)).MeanHitError);
        }

        [Test]
        public void TextFormatting()
        {
            Assert.AreEqual("12,340", ScoreText.Score(12340));
            Assert.AreEqual("0", ScoreText.Score(0));
            Assert.AreEqual("100.0%", ScoreText.Accuracy(1.0));
            Assert.AreEqual("99.9%", ScoreText.Accuracy(0.99999), "rounds down: never 100% with a miss");
            Assert.AreEqual("83.3%", ScoreText.Accuracy(5.0 / 6.0));
            Assert.AreEqual("70.0%", ScoreText.Accuracy(0.7));
            Assert.AreEqual("0.0%", ScoreText.Accuracy(0.0));

            Assert.AreEqual("Perfect 2    Good 1    Miss 1",
                ScoreText.Breakdown(Track(R(Judgement.Perfect), R(Judgement.Good), R(Judgement.Miss), R(Judgement.Perfect))));
            Assert.AreEqual("Average timing: 30 ms late", ScoreText.Timing(Track(R(Judgement.Perfect, 0.03))));
            Assert.AreEqual("Average timing: 12 ms early", ScoreText.Timing(Track(R(Judgement.Good, -0.012))));
            Assert.AreEqual("Average timing: right on the beat", ScoreText.Timing(Track(R(Judgement.Perfect, 0.0004))));
            Assert.AreEqual("No hits to time", ScoreText.Timing(Track(R(Judgement.Miss))));
        }

        [Test]
        public void AStrayPressBreaksTheComboAndCostsPoints()
        {
            var stats = Track(R(Judgement.Perfect), R(Judgement.Good), R(Judgement.Perfect));
            int score = stats.Score;
            double accuracy = stats.Accuracy;
            stats.AddStrayPress();
            Assert.AreEqual(0, stats.Combo);
            Assert.AreEqual(3, stats.MaxCombo, "max combo keeps the run it reached");
            Assert.AreEqual(score - new ScoreRules().wrongKeyPenalty, stats.Score, "a wrong key costs the penalty");
            Assert.AreEqual(accuracy, stats.Accuracy);
            Assert.AreEqual(3, stats.JudgedCount, "a stray press judges no note");
            Assert.AreEqual(1, stats.StrayPressCount);
            stats.Add(R(Judgement.Perfect));
            Assert.AreEqual(1, stats.Combo, "the combo starts again from the next hit");
        }

        [Test]
        public void TheWrongKeyPenaltyNeverTakesTheScoreBelowZero()
        {
            var stats = Track();
            stats.AddStrayPress();
            stats.AddStrayPress();
            Assert.AreEqual(0, stats.Score);
            Assert.AreEqual(2, stats.StrayPressCount);
        }
    }
}
