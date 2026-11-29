using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Pandamonium.Tests
{
    /// <summary>
    /// Phase 4 acceptance tests in the real scene: the panda warns, the lanes shift with their keys,
    /// inputs follow what's on screen, and everything returns to normal (also through pause,
    /// restart and the end of the song). Most tests use a short chart and schedule so timings are exact.
    /// </summary>
    public class LaneShiftTests : GameSceneFixture
    {
        /// <summary>
        /// Loads the game with a test chart and a one-shift schedule, and starts the run. (The
        /// schedule is built after loading: it must point at this scene's lane shift effect.)
        /// </summary>
        IEnumerator StartRun(LaneShiftPattern pattern, float telegraphAt, float activateAt, float recoverAt,
            params (double time, int lane)[] notes)
        {
            yield return LoadGame();
            UseChart(notes);
            sabotage.OverrideSchedule(new SabotageEvent
            {
                effect = laneShift,
                telegraphAt = telegraphAt,
                activateAt = activateAt,
                recoverAt = recoverAt,
                variant = (int)pattern
            });
            flow.Play();
            CollectionAssert.IsEmpty(sabotage.Problems, "the test schedule should be legal");
            Assert.AreEqual(1, sabotage.Plan.Count);
        }

        void AssertLanesAt(IReadOnlyList<int> layout, string when)
        {
            for (int lane = 0; lane < layout.Count; lane++)
            {
                var position = lanes.GetLane(lane).transform.localPosition;
                Assert.AreEqual(layout[lane], lanes.SlotOf(lane), $"{when}: lane {lane} is in the wrong slot");
                Assert.AreEqual(lanes.SlotX(layout[lane]), position.x, 1e-4f, $"{when}: lane {lane} is not at its slot");
                Assert.AreEqual(0f, position.y, 1e-4f, $"{when}: lane {lane} is still in the air");
            }
        }

        Vector3[] LanePositions() =>
            Enumerable.Range(0, lanes.LaneCount).Select(i => lanes.GetLane(i).transform.localPosition).ToArray();

        [UnityTest]
        public IEnumerator PandaWarnsThenLanesShiftKeysFollowAndEverythingIsRestored()
        {
            yield return StartRun(LaneShiftPattern.Mirror, 1.0f, 2.6f, 5.0f,
                (3.4, 0), (4.0, 3), (6.6, 0));

            yield return WaitForSongTime(0.8);
            Assert.AreEqual(SabotagePhase.Idle, sabotage.Phase);
            Assert.AreEqual(PandaAction.Idle, panda.CurrentAction);
            Assert.IsFalse(sabotageHud.Banner.activeSelf, "banner showing before any sabotage");
            AssertLanesAt(LaneController.Home, "before");

            // The warning: the panda turns its back and shakes it, the banner warns, nothing moves yet.
            yield return WaitForSongTime(1.8);
            Assert.AreEqual(SabotagePhase.Telegraph, sabotage.Phase);
            Assert.AreEqual(PandaAction.ButtShake, panda.CurrentAction);
            Assert.Greater(panda.FacingAway, 0.9f, "the panda isn't showing its back");
            Assert.IsTrue(sabotageHud.Banner.activeSelf, "no warning banner");
            StringAssert.Contains("LANE SHIFT", sabotageHud.TitleLabel.text);
            AssertLanesAt(LaneController.Home, "during the warning");

            // The lanes have hopped into the mirrored layout, taking their keys and notes along.
            yield return WaitForSongTime(3.1);
            Assert.AreEqual(SabotagePhase.Active, sabotage.Phase);
            Assert.IsFalse(lanes.IsMoving);
            AssertLanesAt(LaneShiftEffect.Layout(LaneShiftPattern.Mirror), "after the shift");
            string[] leftToRight = Enumerable.Range(0, 4).Select(slot => lanes.GetLane(lanes.LaneAtSlot(slot)).KeyLabelText).ToArray();
            CollectionAssert.AreEqual(new[] { "F", "D", "S", "A" }, leftToRight, "keycaps didn't move with their lanes");
            Assert.IsTrue(spawner.TryGetActive(0, out var noteA), "lane A's note should be on screen");
            Assert.AreEqual(lanes.GetLane(0).transform.position.x, noteA.transform.position.x, 1e-4f, "the note didn't move with its lane");
            Assert.AreEqual(PandaAction.Taunt, panda.CurrentAction, "the panda should gloat as the lanes land");
            Assert.AreEqual(0f, panda.FacingAway, 1e-3f);

            // Muscle memory is now wrong: F sits where A used to be and does NOT hit A's note; A does.
            yield return WaitForSongTime(3.395);
            yield return Tap(LaneKey(3));
            Assert.IsEmpty(judged, "the key now in A's old place judged A's note");
            yield return Tap(LaneKey(0));
            Assert.AreEqual(1, judged.Count);
            Assert.AreEqual(0, judged[0].Note.Id);
            Assert.IsTrue(judged[0].IsHit, $"A's note should be hit, got {judged[0].Judgement}");

            // F's note, in F's lane (now leftmost), is hit with F.
            yield return WaitForSongTime(3.995);
            yield return Tap(LaneKey(3));
            Assert.AreEqual(2, judged.Count);
            Assert.AreEqual(1, judged[1].Note.Id);
            Assert.IsTrue(judged[1].IsHit);

            // Recovery: the lanes hop home and the banner says so.
            yield return WaitForSongTime(5.5);
            Assert.AreEqual(SabotagePhase.Idle, sabotage.Phase);
            Assert.IsTrue(lanes.IsHome);
            AssertLanesAt(LaneController.Home, "after recovery");
            StringAssert.Contains("NORMAL", sabotageHud.TitleLabel.text);

            yield return WaitForSongTime(6.595);
            yield return Tap(LaneKey(0));
            Assert.AreEqual(3, judged.Count, "a note was lost");
            Assert.IsTrue(judged.All(r => r.IsHit));
            Assert.AreEqual(3, judged.Select(r => r.Note.Id).Distinct().Count(), "a note was judged twice");
        }

        [UnityTest]
        public IEnumerator PauseMidHopFreezesTheLanesAndResumeFinishesTheHop()
        {
            yield return StartRun(LaneShiftPattern.SwapPairs, 0.5f, 2.2f, 4.0f, (6.0, 1));

            yield return WaitForSongTime(2.35); // the hop runs 2.2 s to 2.6 s
            Assert.IsTrue(lanes.IsMoving);
            yield return Tap(keyboard.escapeKey);
            Assert.AreEqual(GameState.Paused, flow.State);
            var frozen = LanePositions();
            Assert.AreNotEqual(lanes.SlotX(0), frozen[0].x, "lane 0 should be mid-hop");

            yield return new WaitForSecondsRealtime(0.4f);
            CollectionAssert.AreEqual(frozen, LanePositions(), "lanes moved while paused");
            Assert.AreEqual(SabotagePhase.Active, sabotage.Phase);

            yield return Tap(keyboard.escapeKey);
            yield return WaitForSongTime(2.8);
            AssertLanesAt(LaneShiftEffect.Layout(LaneShiftPattern.SwapPairs), "after resuming");

            yield return WaitForSongTime(4.6);
            Assert.AreEqual(SabotagePhase.Idle, sabotage.Phase);
            AssertLanesAt(LaneController.Home, "after recovery");
        }

        [UnityTest]
        public IEnumerator RestartOrSongEndDuringAShiftLeavesTheLanesHome()
        {
            // The song ends while the lanes are shifted: they are put back before the results.
            yield return StartRun(LaneShiftPattern.RotateRight, 0.3f, 1.9f, 6.0f, (8.0, 2));
            clock.Length = 2.8f;
            yield return WaitForSongTime(2.5);
            AssertLanesAt(LaneShiftEffect.Layout(LaneShiftPattern.RotateRight), "mid-shift");
            float waited = 0f;
            while (flow.State != GameState.Results && waited < 3f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.AreEqual(GameState.Results, flow.State);
            Assert.AreEqual(SabotagePhase.Idle, sabotage.Phase);
            AssertLanesAt(LaneController.Home, "at the results screen");

            // Restart from the middle of a shift: the new run starts with everything home.
            yield return StartRun(LaneShiftPattern.Mirror, 0.3f, 1.9f, 6.0f, (8.0, 2));
            yield return WaitForSongTime(2.5);
            AssertLanesAt(LaneShiftEffect.Layout(LaneShiftPattern.Mirror), "mid-shift");
            yield return Tap(keyboard.escapeKey);
            var old = flow;
            yield return Tap(keyboard.rKey);
            yield return WaitForReload(old);
            Assert.AreEqual(GameState.Playing, flow.State);
            Assert.AreEqual(SabotagePhase.Idle, sabotage.Phase);
            Assert.AreEqual(PandaAction.Idle, panda.CurrentAction);
            Assert.IsFalse(sabotageHud.Banner.activeSelf);
            AssertLanesAt(LaneController.Home, "after restart");
        }

        [UnityTest]
        public IEnumerator MashingThroughAShiftJudgesEveryNoteExactlyOnce()
        {
            // Notes before, during and after the shift, none near the two lane moves (2.5 s, 4.5 s).
            var notes = new (double, int)[]
            {
                (1.0, 0), (1.5, 1), (2.0, 2), (3.4, 3), (3.8, 0), (4.1, 1), (5.4, 2), (5.8, 3), (6.2, 0)
            };
            yield return StartRun(LaneShiftPattern.RotateRight, 0.8f, 2.5f, 4.5f, notes);

            while (clock.SongTime < 6.6)
            {
                for (int lane = 0; lane < 4; lane++) PressAndRelease(LaneKey(lane));
                yield return new WaitForSecondsRealtime(0.02f);
            }
            yield return WaitForSongTime(6.6);

            Assert.AreEqual(notes.Length, spawner.SpawnedCount, "a note was lost or spawned twice");
            Assert.AreEqual(notes.Length, judged.Count, "every note must be judged");
            Assert.AreEqual(notes.Length, judged.Select(r => r.Note.Id).Distinct().Count(), "a note was judged twice");
            AssertLanesAt(LaneController.Home, "at the end");
        }

        [UnityTest]
        public IEnumerator PandaTauntsWhenALongComboBreaksButNotAShortOne()
        {
            // A miss with no combo, then 10 hits in a row, then a miss.
            var notes = new List<(double, int)> { (0.8, 3) };
            for (int i = 0; i < 10; i++) notes.Add((1.4 + i * 0.3, i % 4));
            notes.Add((4.8, 1));
            yield return StartWithChart(notes.ToArray());

            yield return WaitForSongTime(0.8 + judge.Windows.good + 0.05);
            Assert.AreEqual(Judgement.Miss, judged.Last().Judgement);
            Assert.AreEqual(PandaAction.Idle, panda.CurrentAction, "taunted a miss that broke no combo");

            for (int i = 0; i < 10; i++)
            {
                yield return WaitForSongTime(1.4 + i * 0.3 - 0.005);
                yield return Tap(LaneKey(i % 4));
            }
            Assert.AreEqual(10, score.Stats.Combo, "the test needs a 10-hit combo: " +
                string.Join(", ", judged.Select(r => r.Judgement)));
            Assert.AreEqual(PandaAction.Idle, panda.CurrentAction);

            yield return WaitForSongTime(4.8 + judge.Windows.good + 0.05);
            Assert.AreEqual(Judgement.Miss, judged.Last().Judgement);
            Assert.AreEqual(PandaAction.Taunt, panda.CurrentAction, "no taunt when a 10-hit combo broke");
        }

        [UnityTest]
        public IEnumerator TheShippedScheduleIsFairForTheShippedSong()
        {
            yield return LoadGame();
            flow.Play();
            CollectionAssert.IsEmpty(sabotage.Problems);
            Assert.GreaterOrEqual(sabotage.Schedule.Count(e => e.effect is LaneShiftEffect), 2,
                "the level should shift the lanes more than once");
            Assert.AreEqual(sabotage.Schedule.Count, sabotage.Plan.Count);

            var notes = levelSong.Chart.Notes;
            var rules = sabotage.Rules;
            SabotagePlan? previous = null;
            foreach (var plan in sabotage.Plan)
            {
                var entry = sabotage.Schedule[plan.ScheduleIndex];
                Assert.AreEqual(entry.activateAt, plan.ActivateAt, 1e-4, $"{plan}: authored on-time needed nudging");
                Assert.AreEqual(entry.recoverAt, plan.RecoverAt, 1e-4, $"{plan}: authored off-time needed nudging");
                Assert.GreaterOrEqual(plan.ActivateAt - plan.TelegraphAt, rules.minTelegraph - 1e-6, $"{plan}: warning too short");
                Assert.Less(plan.EndAt, clock.Length, $"{plan}: not over before the song ends");

                if (entry.effect.NeedsClearHitLine)
                {
                    foreach (double move in new[] { plan.ActivateAt, plan.RecoverAt })
                    {
                        double from = move - rules.clearBefore, to = move + entry.effect.TransitionDuration + rules.clearAfter;
                        var clash = notes.Where(n => n.Time > from + 1e-6 && n.Time < to - 1e-6).ToList();
                        CollectionAssert.IsEmpty(clash, $"notes due while the lanes move at {move:F2}s");
                    }
                }
                if (previous is { } p)
                    Assert.GreaterOrEqual(plan.TelegraphAt, p.EndAt + rules.minGapBetween - 1e-6, $"{plan} overlaps {p}");
                previous = plan;
            }
        }
    }
}
