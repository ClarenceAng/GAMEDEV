using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.TestTools;

namespace Pandamonium.Tests
{
    /// <summary>
    /// Phase 5 acceptance tests in the real scene: the panda fetches its board, walks round the
    /// obstacles on the NavMesh, and covers one key letter while the key stays inferable and
    /// working; everything resets through pause, restart and the end of the song.
    /// </summary>
    public class PromptCoverTests : GameSceneFixture
    {
        // Test schedule: warn at 0.5 s, fling at 4.0 s (lands 4.6 s), lift at 9.0 s (back by 9.6 s).
        const float WarnAt = 0.5f, FlingAt = 4.0f, LiftAt = 9.0f;
        const int CoveredLane = 1; // S

        IEnumerator StartRun(int lane, float telegraphAt, float activateAt, float recoverAt,
            params (double time, int lane)[] notes)
        {
            yield return LoadGame();
            UseChart(notes);
            sabotage.OverrideSchedule(new SabotageEvent
            {
                effect = coverUp,
                telegraphAt = telegraphAt,
                activateAt = activateAt,
                recoverAt = recoverAt,
                variant = lane
            });
            flow.Play();
            CollectionAssert.IsEmpty(sabotage.Problems, "the test schedule should be legal");
            Assert.AreEqual(1, sabotage.Plan.Count);
        }

        IEnumerator StartDefaultRun() =>
            StartRun(CoveredLane, WarnAt, FlingAt, LiftAt, (5.0, 1), (5.5, 0), (6.0, 1), (10.5, 1));

        Transform BoardRest => coverUp.Board.parent.Find("BoardRest");

        void AssertBaseline(string when)
        {
            Assert.AreEqual(SabotagePhase.Idle, sabotage.Phase, when);
            Assert.IsTrue(coverUp.BoardAtRest, $"{when}: board not at rest");
            Assert.AreEqual(-1, coverUp.TargetLane, when);
            Assert.Less(Vector3.Distance(coverUp.Board.position, BoardRest.position), 1e-3f, $"{when}: board not on the stump");
            for (int lane = 0; lane < lanes.LaneCount; lane++)
            {
                Assert.IsFalse(lanes.GetLane(lane).LabelCovered, $"{when}: lane {lane} still covered");
                Assert.IsTrue(lanes.GetLane(lane).LabelVisible, $"{when}: lane {lane}'s letter is hidden");
            }
            Assert.IsTrue(walker.IsHome, $"{when}: panda not on its stump ({walker.State})");
            Assert.Less(Vector3.Distance(walker.transform.position, walker.StagePosition), 1e-3f, $"{when}: panda not on its stump");
            Assert.IsFalse(walker.GetComponent<NavMeshAgent>().enabled, $"{when}: agent left on");
            Assert.IsFalse(panda.Carrying, $"{when}: panda still carrying");
        }

        static Bounds RenderBounds(Component root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>();
            var b = renderers[0].bounds;
            foreach (var r in renderers.Skip(1)) b.Encapsulate(r.bounds);
            return b;
        }

        [UnityTest]
        public IEnumerator PandaWalksRoundTheFenceAndTheBoardHidesOnlyOneLetter()
        {
            yield return StartDefaultRun();

            yield return WaitForSongTime(0.3);
            AssertBaseline("before");

            // Warning: board picked up, panda off the stump and walking.
            yield return WaitForSongTime(1.5);
            Assert.AreEqual(SabotagePhase.Telegraph, sabotage.Phase);
            StringAssert.Contains("COVER-UP", sabotageHud.TitleLabel.text);
            Assert.IsTrue(panda.Carrying);
            Assert.IsFalse(walker.IsHome);
            var carry = panda.transform.Find("Model/CarryPoint");
            Assert.Less(Vector3.Distance(coverUp.Board.position, carry.position), 0.05f, "board isn't in the panda's hands");
            Assert.IsTrue(lanes.GetLane(CoveredLane).LabelVisible, "letter hidden before the board arrived");

            // It reaches its spot beside the highway in time, by a route that weaves round the obstacles.
            yield return WaitForSongTime(FlingAt - 0.1);
            Assert.IsTrue(walker.HasArrived, $"panda didn't make it in time ({walker.State})");
            var spot = coverUp.ThrowSpotFor(CoveredLane).position;
            Assert.Less(Vector3.Distance(Flat(walker.transform.position), Flat(spot)), 0.3f, "panda isn't at its throwing spot");
            Assert.Less(spot.x, 0f, "lane S should be covered from the left");
            var corners = walker.LastPathCorners;
            Assert.GreaterOrEqual(corners.Length, 4, "the NavMesh path should turn round the fence and rock");
            float straight = Vector3.Distance(Flat(corners[0]), Flat(corners[^1]));
            Assert.Greater(walker.LastPathLength, straight + 1f, "the route didn't detour round anything");

            // Fling: the board lands over S's letter.
            yield return WaitForSongTime(FlingAt + 0.7);
            Assert.AreEqual(SabotagePhase.Active, sabotage.Phase);
            Assert.IsTrue(coverUp.IsCovering);
            Assert.AreEqual(CoveredLane, coverUp.TargetLane);
            Assert.IsFalse(panda.Carrying);
            var target = lanes.GetLane(CoveredLane);
            Assert.IsTrue(target.LabelCovered);
            Assert.IsFalse(target.LabelVisible, "S's letter still shows");
            Assert.Less(Vector3.Distance(coverUp.Board.position, coverUp.CoverPose(CoveredLane).position), 0.01f);
            for (int lane = 0; lane < lanes.LaneCount; lane++)
                if (lane != CoveredLane) Assert.IsTrue(lanes.GetLane(lane).LabelVisible, $"lane {lane}'s letter was hidden too");

            // Only the letter: the board sits over the keycap, short of the receptor/hit line, and
            // the lane's colour cues are all still showing.
            var board = RenderBounds(coverUp.Board);
            var label = target.Keycap.Find("KeyLabel").position;
            Assert.IsTrue(board.min.x < label.x && label.x < board.max.x && board.min.z < label.z && label.z < board.max.z,
                "the board isn't over the letter");
            Assert.Less(board.max.z, target.Receptor.bounds.min.z, "the board reaches the hit zone");
            Assert.Less(board.size.x, 1.25f, "the board is wider than one lane");
            Assert.IsTrue(target.Receptor.enabled && target.Keycap.GetComponentInChildren<MeshRenderer>().enabled,
                "the lane's colour cues should stay visible");
            Assert.AreEqual(1, lanes.LaneAtSlot(1), "lanes should be in their usual places");

            // The covered key still works: S hits S's notes, A hits A's.
            yield return WaitForSongTime(4.995);
            yield return Tap(LaneKey(1));
            yield return WaitForSongTime(5.495);
            yield return Tap(LaneKey(0));
            yield return WaitForSongTime(5.995);
            yield return Tap(LaneKey(1));
            Assert.AreEqual(3, judged.Count);
            Assert.IsTrue(judged.All(r => r.IsHit), string.Join(", ", judged.Select(r => r.Judgement)));
            CollectionAssert.AreEqual(new[] { 1, 0, 1 }, judged.Select(r => r.Note.Lane).ToArray());

            // After gloating, the panda walks back and hops onto its stump by itself.
            yield return WaitForSongTime(LiftAt - 0.2);
            Assert.IsTrue(walker.IsHome, $"panda didn't walk home ({walker.State})");
            Assert.IsTrue(coverUp.IsCovering, "board left early");

            // Recovery: the letter is back and the board flies home.
            yield return WaitForSongTime(LiftAt + 0.1);
            Assert.AreEqual(SabotagePhase.Recovering, sabotage.Phase);
            Assert.IsTrue(target.LabelVisible, "letter not back once the board lifted");
            yield return WaitForSongTime(LiftAt + 0.7);
            AssertBaseline("after recovery");
            StringAssert.Contains("NORMAL", sabotageHud.TitleLabel.text);
        }

        [UnityTest]
        public IEnumerator PauseFreezesThePandaAndTheBoardMidWay()
        {
            yield return StartDefaultRun();

            yield return WaitForSongTime(2.0);
            Assert.AreEqual(PandaWalkState.Walking, walker.State);
            yield return Tap(keyboard.escapeKey);
            Assert.AreEqual(GameState.Paused, flow.State);
            yield return null; // the pause lands mid-frame (that frame still animates); measure after it
            var pandaAt = walker.transform.position;
            var boardAt = coverUp.Board.position;
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.AreEqual(pandaAt, walker.transform.position, "panda walked while paused");
            Assert.AreEqual(boardAt, coverUp.Board.position, "board moved while paused");
            yield return Tap(keyboard.escapeKey);

            yield return WaitForSongTime(FlingAt - 0.1);
            Assert.IsTrue(walker.HasArrived, "panda didn't arrive after the pause");

            yield return WaitForSongTime(FlingAt + 0.25); // mid-flight
            Assert.IsFalse(coverUp.IsCovering);
            yield return Tap(keyboard.escapeKey);
            yield return null;
            boardAt = coverUp.Board.position;
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.AreEqual(boardAt, coverUp.Board.position, "board flew on while paused");
            Assert.IsTrue(lanes.GetLane(CoveredLane).LabelVisible);
            yield return Tap(keyboard.escapeKey);

            yield return WaitForSongTime(FlingAt + 0.7);
            Assert.IsTrue(coverUp.IsCovering);
            Assert.IsFalse(lanes.GetLane(CoveredLane).LabelVisible);
        }

        [UnityTest]
        public IEnumerator RestartOrSongEndMidCoverPutsEverythingBack()
        {
            // The song ends with the board down and the panda away: all put back before the results.
            yield return StartDefaultRun();
            clock.Length = 5.2f;
            yield return WaitForSongTime(4.8);
            Assert.IsTrue(coverUp.IsCovering);
            float waited = 0f;
            while (flow.State != GameState.Results && waited < 3f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.AreEqual(GameState.Results, flow.State);
            AssertBaseline("at the results screen");

            // Restart while the panda is mid-walk with the board: the new run starts clean.
            yield return StartDefaultRun();
            yield return WaitForSongTime(2.0);
            Assert.AreEqual(PandaWalkState.Walking, walker.State);
            yield return Tap(keyboard.escapeKey);
            var old = flow;
            yield return Tap(keyboard.rKey);
            yield return WaitForReload(old);
            Assert.AreEqual(GameState.Playing, flow.State);
            Assert.IsFalse(sabotageHud.Banner.activeSelf);
            AssertBaseline("after restart");
            yield return WaitForSongTime(0.4);
            AssertBaseline("early in the new run");
        }

        [UnityTest]
        public IEnumerator TheChorusIsCoveredTwiceOnDifferentKeysAndThePandaCanMakeIt()
        {
            yield return LoadGame();
            flow.Play();
            CollectionAssert.IsEmpty(sabotage.Problems);

            var covers = sabotage.Plan.Where(p => sabotage.Schedule[p.ScheduleIndex].effect is PromptCoverEffect).ToList();
            Assert.AreEqual(2, covers.Count, "the chorus should be covered twice");
            var coveredLanes = covers.Select(p => sabotage.Schedule[p.ScheduleIndex].variant).ToList();
            Assert.AreNotEqual(coveredLanes[0], coveredLanes[1], "the board should move to another key");
            Assert.AreNotSame(coverUp.ThrowSpotFor(coveredLanes[0]), coverUp.ThrowSpotFor(coveredLanes[1]),
                "the panda should cross to the other side for the second cover");
            foreach (var plan in covers)
            {
                Assert.GreaterOrEqual(plan.ActivateAt + coverUp.TransitionDuration, 23.0, $"{plan}: lands before the chorus build-up");
                Assert.LessOrEqual(plan.EndAt, 40.0, $"{plan}: still up after the chorus");
            }

            // Each walk exists on the NavMesh and fits in its warning at a sensible pace.
            var landings = new[] { walker.transform.parent.Find("PandaPaths/LandingLeft"), walker.transform.parent.Find("PandaPaths/LandingRight") };
            foreach (var plan in covers)
            {
                int lane = sabotage.Schedule[plan.ScheduleIndex].variant;
                var spot = coverUp.ThrowSpotFor(lane).position;
                var landing = landings[spot.x < 0 ? 0 : 1].position;
                var path = new NavMeshPath();
                Assert.IsTrue(NavMesh.CalculatePath(landing, spot, NavMesh.AllAreas, path), $"no path for lane {lane}");
                Assert.AreEqual(NavMeshPathStatus.PathComplete, path.status);
                float length = 0f;
                for (int i = 1; i < path.corners.Length; i++) length += Vector3.Distance(path.corners[i - 1], path.corners[i]);
                double walkTime = plan.ActivateAt - plan.TelegraphAt - 0.45 - 0.4; // minus the hop and arrival margin
                Assert.Less(length / walkTime, 8.0, $"lane {lane}: the panda would have to sprint {length / walkTime:F1} m/s");
            }
        }

        static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);
    }
}
