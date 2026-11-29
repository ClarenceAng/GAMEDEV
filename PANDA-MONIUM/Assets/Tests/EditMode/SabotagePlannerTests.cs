using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace Pandamonium.Tests
{
    /// <summary>The sabotage fairness rules (SabotagePlanner) and the lane shift patterns, without a scene.</summary>
    public class SabotagePlannerTests
    {
        static readonly SabotageRules Rules = new()
        {
            minTelegraph = 1.5f, minGapBetween = 1f, clearBefore = 0.2f, clearAfter = 0.3f, maxNudge = 3f
        };

        static IReadOnlyList<NoteData> Notes(params double[] times) =>
            RhythmChart.FromTimes("test", 4, times.Select(t => (t, 0))).Notes;

        static SabotageRequest Req(int index, double warn, double on, double off, int effect = 1,
            double transition = 0.4, bool needsClear = true, double cooldown = 6) =>
            new(index, effect, "test", warn, on, off, transition, needsClear, cooldown);

        static List<SabotagePlan> Plan(IReadOnlyList<NoteData> notes, List<string> problems, params SabotageRequest[] requests) =>
            SabotagePlanner.Build(requests, notes, Rules, problems);

        // ---- FindClearTime ----

        [Test]
        public void AClearMomentIsUsedAsIs()
        {
            Assert.AreEqual(2.5, SabotagePlanner.FindClearTime(Notes(1, 5), 2.5, 0.4, 0.2, 0.3, 3));
        }

        [Test]
        public void AMoveTooCloseToANoteIsPushedPastIt()
        {
            // The note at 10.0 is only 0.1 s before the requested 10.1: start 0.2 s after it instead.
            Assert.AreEqual(10.2, SabotagePlanner.FindClearTime(Notes(10, 11), 10.1, 0.4, 0.2, 0.3, 3).Value, 1e-6);
            // A note just after the move ends (inside the 0.3 s clearance) pushes it past that note too.
            Assert.AreEqual(10.7, SabotagePlanner.FindClearTime(Notes(10.5, 12), 9.9, 0.4, 0.2, 0.3, 3).Value, 1e-6);
        }

        [Test]
        public void ANoteExactlyOnTheClearanceEdgeIsFineAndNeverLoops()
        {
            Assert.AreEqual(10.2, SabotagePlanner.FindClearTime(Notes(10, 10.9), 10.2, 0.4, 0.2, 0.3, 3).Value, 1e-6);
        }

        [Test]
        public void NoGapWithinReachMeansNoMove()
        {
            var dense = Enumerable.Range(0, 40).Select(i => i * 0.5).ToArray();
            Assert.IsNull(SabotagePlanner.FindClearTime(Notes(dense), 2.0, 0.4, 0.2, 0.3, 3));
        }

        // ---- Build ----

        [Test]
        public void ALegalScheduleIsPlannedExactlyAsWritten()
        {
            var problems = new List<string>();
            var plan = Plan(Notes(10, 11, 18, 19), problems, Req(0, 8.2, 10.22, 18.22));
            CollectionAssert.IsEmpty(problems);
            Assert.AreEqual(1, plan.Count);
            Assert.AreEqual(8.2, plan[0].TelegraphAt, 1e-6);
            Assert.AreEqual(10.22, plan[0].ActivateAt, 1e-6);
            Assert.AreEqual(18.22, plan[0].RecoverAt, 1e-6);
            Assert.AreEqual(18.62, plan[0].EndAt, 1e-6, "ends once the lanes are back home");
        }

        [Test]
        public void ApplyingAndUndoingAreBothKeptClearOfNotes()
        {
            var problems = new List<string>();
            var plan = Plan(Notes(10, 18, 20), problems, Req(0, 8, 10.05, 18.0));
            CollectionAssert.IsEmpty(problems);
            Assert.AreEqual(10.2, plan[0].ActivateAt, 1e-6);
            Assert.AreEqual(18.2, plan[0].RecoverAt, 1e-6);
        }

        [Test]
        public void EffectsThatDontMoveAnythingAreNotNudged()
        {
            var problems = new List<string>();
            var plan = Plan(Notes(10, 18), problems, Req(0, 8, 10, 18, needsClear: false, transition: 0));
            Assert.AreEqual(10, plan[0].ActivateAt, 1e-6);
            Assert.AreEqual(18, plan[0].RecoverAt, 1e-6);
        }

        [Test]
        public void ATooShortWarningIsDropped()
        {
            var problems = new List<string>();
            var plan = Plan(Notes(), problems, Req(0, 9.5, 10.2, 15));
            CollectionAssert.IsEmpty(plan);
            Assert.AreEqual(1, problems.Count);
            StringAssert.Contains("warning", problems[0]);
        }

        [Test]
        public void OverlappingSabotageIsDropped()
        {
            var problems = new List<string>();
            var plan = Plan(Notes(), problems, Req(0, 2, 4, 10, effect: 1), Req(1, 10.5, 13, 16, effect: 2));
            Assert.AreEqual(1, plan.Count, "the second starts 0.1 s after the first ends; 1 s of calm is required");
            Assert.AreEqual(0, plan[0].ScheduleIndex);
            Assert.AreEqual(1, problems.Count);
        }

        [Test]
        public void TheSameEffectMustCoolDown()
        {
            var problems = new List<string>();
            // First ends at 10.4. Effect 1 again at 12 breaks its 6 s cooldown; effect 2 at 12 is fine.
            var plan = Plan(Notes(), problems, Req(0, 2, 4, 10, effect: 1), Req(1, 12, 14, 16, effect: 1));
            Assert.AreEqual(1, plan.Count);
            StringAssert.Contains("cooling down", problems.Single());

            problems.Clear();
            plan = Plan(Notes(), problems, Req(0, 2, 4, 10, effect: 1), Req(1, 12, 14, 16, effect: 2));
            Assert.AreEqual(2, plan.Count);
            CollectionAssert.IsEmpty(problems);
        }

        [Test]
        public void TimesOutOfOrderAreDropped()
        {
            var problems = new List<string>();
            CollectionAssert.IsEmpty(Plan(Notes(), problems, Req(0, 5, 4, 10)));
            CollectionAssert.IsEmpty(Plan(Notes(), problems, Req(1, 2, 4, 4)));
            Assert.AreEqual(2, problems.Count);
        }

        [Test]
        public void ThePlanFollowsWarningOrderNotScheduleOrder()
        {
            var problems = new List<string>();
            var plan = Plan(Notes(), problems, Req(0, 20, 22, 25, effect: 1), Req(1, 2, 4, 8, effect: 2));
            CollectionAssert.AreEqual(new[] { 1, 0 }, plan.Select(p => p.ScheduleIndex).ToArray());
        }

        // ---- Lane shift patterns ----

        [TestCase(LaneShiftPattern.SwapPairs, new[] { 1, 0, 3, 2 })]
        [TestCase(LaneShiftPattern.Mirror, new[] { 3, 2, 1, 0 })]
        [TestCase(LaneShiftPattern.RotateRight, new[] { 1, 2, 3, 0 })]
        public void LaneShiftPatternsMoveEveryLane(LaneShiftPattern pattern, int[] expected)
        {
            var layout = LaneShiftEffect.Layout(pattern);
            CollectionAssert.AreEqual(expected, layout);
            CollectionAssert.AreEquivalent(new[] { 0, 1, 2, 3 }, layout, "each lane needs its own slot");
            for (int lane = 0; lane < 4; lane++) Assert.AreNotEqual(lane, layout[lane], $"lane {lane} didn't move");
        }

        [Test]
        public void UnknownLaneShiftVariantsAreRejected()
        {
            var go = new GameObject("LaneShift");
            try
            {
                var effect = go.AddComponent<LaneShiftEffect>();
                Assert.IsNull(effect.CheckVariant((int)LaneShiftPattern.Mirror));
                Assert.IsNotNull(effect.CheckVariant(3));
                Assert.IsNotNull(effect.CheckVariant(-1));
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void TheAudioSabotageSettingCyclesAndScales()
        {
            Assert.AreEqual(AudioSabotageLevel.Reduced, AudioSabotageSetting.Next(AudioSabotageLevel.Full));
            Assert.AreEqual(AudioSabotageLevel.Off, AudioSabotageSetting.Next(AudioSabotageLevel.Reduced));
            Assert.AreEqual(AudioSabotageLevel.Full, AudioSabotageSetting.Next(AudioSabotageLevel.Off));
            Assert.AreEqual(0f, AudioSabotageSetting.Strength(AudioSabotageLevel.Off));
            Assert.AreEqual(1f, AudioSabotageSetting.Strength(AudioSabotageLevel.Full));
            float reduced = AudioSabotageSetting.Strength(AudioSabotageLevel.Reduced);
            Assert.That(reduced, Is.GreaterThan(0f).And.LessThan(1f));
        }

        [Test]
        public void TheMuffleHasNoVariants()
        {
            var go = new GameObject("Muffle");
            try
            {
                var effect = go.AddComponent<AudioSabotageEffect>();
                Assert.IsNull(effect.CheckVariant(0));
                Assert.IsNotNull(effect.CheckVariant(1));
                Assert.IsFalse(effect.NeedsClearHitLine, "the muffle moves nothing on screen");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void TheCoverUpOnlyAcceptsRealLanes()
        {
            var go = new GameObject("CoverUp");
            try
            {
                var effect = go.AddComponent<PromptCoverEffect>();
                for (int lane = 0; lane < 4; lane++) Assert.IsNull(effect.CheckVariant(lane));
                Assert.IsNotNull(effect.CheckVariant(4));
                Assert.IsNotNull(effect.CheckVariant(-1));
                Assert.IsFalse(effect.NeedsClearHitLine, "covering a label moves nothing, so it isn't held to note gaps");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }
    }
}
