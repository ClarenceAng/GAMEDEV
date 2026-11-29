using System.Collections.Generic;
using NUnit.Framework;

namespace Pandamonium.Tests
{
    /// <summary>Timing windows and the judging rules (ChartPlayback), with no scene involved.</summary>
    public class JudgingTests
    {
        const int Lanes = 4;
        static readonly TimingWindows Windows = new() { perfect = 0.08f, good = 0.16f, earlyMiss = 0.22f };

        static ChartPlayback Playback(params (double time, int lane)[] notes) =>
            new(RhythmChart.FromTimes("test", Lanes, notes), Lanes, Windows);

        // ---- TimingWindows ----

        [TestCase(0.0, Judgement.Perfect)]
        [TestCase(0.08, Judgement.Perfect)]
        [TestCase(-0.08, Judgement.Perfect)]
        [TestCase(0.081, Judgement.Good)]
        [TestCase(-0.16, Judgement.Good)]
        [TestCase(0.16, Judgement.Good)]
        [TestCase(-0.161, Judgement.Miss)]   // clearly early: uses up the note
        [TestCase(-0.22, Judgement.Miss)]
        [TestCase(-0.221, Judgement.None)]   // too early to count at all
        [TestCase(0.161, Judgement.None)]    // too late: the note auto-misses instead
        public void WindowsClassifyTimingErrors(double error, Judgement expected)
        {
            Assert.AreEqual(expected, Windows.Classify(error));
        }

        // ---- ChartPlayback ----

        [Test]
        public void OnTimePressIsPerfectAndSlightlyLateIsGood()
        {
            var p = Playback((1.0, 0), (2.0, 0));
            var r1 = p.TryHit(0, 1.03);
            Assert.AreEqual(Judgement.Perfect, r1.Judgement);
            Assert.AreEqual(0, r1.Note.Id);
            Assert.AreEqual(0.03, r1.Error, 1e-9);

            var r2 = p.TryHit(0, 2.12);
            Assert.AreEqual(Judgement.Good, r2.Judgement);
            Assert.AreEqual(1, r2.Note.Id);
        }

        [Test]
        public void WrongLaneDoesNotScoreOrConsumeTheNote()
        {
            var p = Playback((1.0, 2));
            Assert.AreEqual(Judgement.None, p.TryHit(1, 1.0).Judgement);
            Assert.IsFalse(p.IsJudged(0));
            Assert.AreEqual(Judgement.Perfect, p.TryHit(2, 1.0).Judgement);
        }

        [Test]
        public void FarTooEarlyPressIsIgnoredAndClearlyEarlyPressIsAMiss()
        {
            var p = Playback((1.0, 0));
            Assert.AreEqual(Judgement.None, p.TryHit(0, 0.5).Judgement, "a press 0.5 s early must not touch the note");
            Assert.IsFalse(p.IsJudged(0));

            var early = p.TryHit(0, 0.8); // 0.2 s early
            Assert.AreEqual(Judgement.Miss, early.Judgement);
            Assert.IsTrue(p.IsJudged(0));
            Assert.AreEqual(Judgement.None, p.TryHit(0, 1.0).Judgement, "a judged note cannot be hit again");
        }

        [Test]
        public void OnePressJudgesAtMostOneNote()
        {
            // A chord in lanes 0 and 1, plus a second lane-0 note close behind.
            var p = Playback((1.0, 0), (1.0, 1), (1.34, 0));
            var r = p.TryHit(0, 1.0);
            Assert.AreEqual(0, r.Note.Id);
            Assert.AreEqual(1, p.JudgedCount, "one press judged more than one note");
            Assert.IsFalse(p.IsJudged(1), "a lane-0 press touched the lane-1 chord note");
            Assert.IsFalse(p.IsJudged(2));
        }

        [Test]
        public void PrefersARealHitOverAnEarlyMissOnTheNextNote()
        {
            // Press 0.15 s after note A (Good) and 0.19 s before note B (an early Miss): A wins.
            var p = Playback((1.0, 0), (1.34, 0));
            var r = p.TryHit(0, 1.15);
            Assert.AreEqual(0, r.Note.Id);
            Assert.AreEqual(Judgement.Good, r.Judgement);
        }

        [Test]
        public void UnpressedNotesBecomeMissesExactlyOnce()
        {
            var p = Playback((1.0, 0), (1.5, 1), (3.0, 2));
            var misses = new List<JudgeResult>();

            p.CollectMisses(1.16, misses);
            Assert.IsEmpty(misses, "a note still inside its Good window was missed early");

            p.CollectMisses(1.7, misses);
            CollectionAssert.AreEqual(new[] { 0, 1 }, misses.ConvertAll(m => m.Note.Id));
            Assert.IsTrue(misses.TrueForAll(m => m.Judgement == Judgement.Miss));

            misses.Clear();
            p.CollectMisses(1.8, misses);
            p.CollectMisses(2.0, misses);
            Assert.IsEmpty(misses, "a note was missed twice");
            Assert.AreEqual(Judgement.None, p.TryHit(0, 1.0).Judgement, "a missed note was hit afterwards");
        }

        [Test]
        public void HitNotesAreNeverAutoMissed()
        {
            var p = Playback((1.0, 0), (2.0, 0));
            p.TryHit(0, 1.0);
            var misses = new List<JudgeResult>();
            p.CollectMisses(5.0, misses);
            CollectionAssert.AreEqual(new[] { 1 }, misses.ConvertAll(m => m.Note.Id));
            Assert.IsTrue(p.AllJudged);
        }

        [Test]
        public void EndOfSongMissesEverythingLeftExactlyOnce()
        {
            var p = Playback((1.0, 0), (50.0, 1), (60.0, 3));
            p.TryHit(0, 1.0);
            var misses = new List<JudgeResult>();
            p.CollectMisses(double.MaxValue, misses);
            Assert.AreEqual(2, misses.Count);
            Assert.IsTrue(p.AllJudged);
            Assert.AreEqual(3, p.JudgedCount);
        }

        [Test]
        public void PressesNeedNoStrictOrderAcrossLanes()
        {
            var p = Playback((1.0, 0), (1.0, 3), (1.25, 1));
            Assert.AreEqual(1, p.TryHit(3, 1.01).Note.Id);
            Assert.AreEqual(2, p.TryHit(1, 1.25).Note.Id);
            Assert.AreEqual(0, p.TryHit(0, 1.05).Note.Id);
        }

        [Test]
        public void RelaxedTimingScalesEveryWindowWithoutTouchingTheAuthoredOnes()
        {
            var authored = new TimingWindows();
            var relaxed = TimingSetting.Apply(authored, TimingLevel.Relaxed);
            Assert.AreEqual(authored.perfect * TimingSetting.RelaxedScale, relaxed.perfect, 1e-6f);
            Assert.AreEqual(authored.good * TimingSetting.RelaxedScale, relaxed.good, 1e-6f);
            Assert.AreEqual(authored.earlyMiss * TimingSetting.RelaxedScale, relaxed.earlyMiss, 1e-6f);
            Assert.AreEqual(0.08f, authored.perfect, 1e-6f, "the authored windows were changed");
            var normal = TimingSetting.Apply(authored, TimingLevel.Normal);
            Assert.AreEqual(authored.good, normal.good);
            Assert.AreNotSame(authored, normal);
            Assert.AreEqual(Judgement.Good, relaxed.Classify(0.2));
            Assert.AreEqual(Judgement.None, authored.Classify(0.2));
        }
    }
}
