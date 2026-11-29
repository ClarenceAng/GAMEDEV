using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Pandamonium.Tests
{
    /// <summary>
    /// Phase 2 acceptance tests: chart-driven notes, movement, judging and pause, in the real scene
    /// with the real song playing. Most tests swap in a small chart so timings are exact.
    /// </summary>
    public class NoteFlowTests : GameSceneFixture
    {
        float ExpectedDistance(NoteData note) => (float)((note.Time - clock.SongTime) * spawner.UnitsPerSecond);

        [UnityTest]
        public IEnumerator NotesSpawnOnScheduleAndApproachTheHitLine()
        {
            yield return StartWithChart((3.0, 1));
            double spawnAt = 3.0 - spawner.TravelTime;

            yield return WaitForSongTime(spawnAt - 0.15);
            Assert.AreEqual(0, spawner.ActiveNotes.Count, "note appeared before its travel time");

            yield return WaitForSongTime(spawnAt + 0.05);
            Assert.AreEqual(1, spawner.ActiveNotes.Count, "note did not appear on schedule");
            var note = spawner.ActiveNotes[0];
            Assert.AreSame(lanes.GetLane(1).transform, note.transform.parent, "note is not riding its lane");
            Assert.AreEqual(ExpectedDistance(note.Data), note.transform.localPosition.z, 1e-3f,
                "note position does not match song time");
            float first = note.transform.localPosition.z;

            yield return WaitForSongTime(spawnAt + 0.8);
            float later = note.transform.localPosition.z;
            Assert.Less(later, first - 5f, "note is not travelling toward the hit line");
            Assert.AreEqual(ExpectedDistance(note.Data), later, 1e-3f);
        }

        [UnityTest]
        public IEnumerator OnTimePressScoresAndWrongLaneOrEarlyPressesDoNot()
        {
            yield return StartWithChart((2.6, 0), (3.4, 2));

            // Far too early in the right lane: ignored, note untouched.
            yield return WaitForSongTime(2.1);
            yield return Tap(LaneKey(0));
            Assert.IsEmpty(judged, "a press 0.5 s early judged the note");

            // On time, wrong lane: nothing.
            yield return WaitForSongTime(2.595);
            yield return Tap(LaneKey(1));
            Assert.IsEmpty(judged, "the wrong lane scored");

            // On time, right lane: a hit with a small timing error.
            yield return Tap(LaneKey(0));
            Assert.AreEqual(1, judged.Count);
            Assert.AreEqual(0, judged[0].Note.Id);
            Assert.IsTrue(judged[0].IsHit, $"expected a hit, got {judged[0].Judgement} ({judged[0].Error * 1000:F0} ms)");
            Assert.Less(System.Math.Abs(judged[0].Error), judge.Windows.perfect, "on-time press was not a Perfect");

            // The second note is never pressed: it becomes a Miss once, after its window closes.
            yield return WaitForSongTime(3.4 + judge.Windows.good + 0.1);
            Assert.AreEqual(2, judged.Count);
            Assert.AreEqual(1, judged[1].Note.Id);
            Assert.AreEqual(Judgement.Miss, judged[1].Judgement);
        }

        [UnityTest]
        public IEnumerator SpammingEveryKeyNeverJudgesANoteTwice()
        {
            var notes = new List<(double, int)>();
            for (int i = 0; i < 12; i++) notes.Add((2.4 + i * 0.25, i % 4));
            yield return StartWithChart(notes.ToArray());
            clock.Length = 6.5f;

            // Mash all four keys every 20 ms through the whole chart.
            while (flow.State == GameState.Playing && clock.SongTime < 5.6)
            {
                for (int lane = 0; lane < 4; lane++) PressAndRelease(LaneKey(lane));
                yield return new WaitForSecondsRealtime(0.02f);
            }
            yield return WaitForSongTime(6.0);

            var perNote = judged.GroupBy(r => r.Note.Id).ToDictionary(g => g.Key, g => g.Count());
            Assert.IsTrue(perNote.Values.All(c => c == 1), "a note was judged more than once");
            Assert.AreEqual(12, perNote.Count, "every note must be judged exactly once");
        }

        [UnityTest]
        public IEnumerator PauseFreezesNotesTimeAndMusicThenResumesInSync()
        {
            yield return StartWithChart((3.5, 1));
            var music = levelSong.GetComponent<AudioSource>();

            yield return WaitForSongTime(2.0);
            yield return Tap(keyboard.escapeKey);
            Assert.AreEqual(GameState.Paused, flow.State);
            var note = spawner.ActiveNotes.Single();
            float z = note.transform.localPosition.z;
            double t = clock.SongTime;

            yield return new WaitForSecondsRealtime(0.4f);
            Assert.AreEqual(z, note.transform.localPosition.z, "note moved while paused");
            Assert.AreEqual(t, clock.SongTime, "song time moved while paused");
            Assert.IsFalse(music.isPlaying, "music kept playing while paused");

            yield return Tap(keyboard.escapeKey);
            yield return WaitForSongTime(t + 0.4);
            Assert.IsTrue(music.isPlaying, "music did not resume");
            Assert.Less(note.transform.localPosition.z, z, "note did not continue after resume");
            // The music restarted from the paused position, not from the start or from where it
            // would have been without the pause. (Audio position is coarse: one mixer buffer.)
            Assert.AreEqual(clock.SongTime, music.time, 0.15, "music is out of sync with the clock after resume");
        }

        [UnityTest]
        public IEnumerator SongEndJudgesEveryRemainingNoteExactlyOnce()
        {
            yield return LoadGame();
            judged.Clear();
            judge.NoteJudged += judged.Add;
            clock.Length = 1.0f; // end long before the chart does
            flow.Play();

            float waited = 0f;
            while (flow.State != GameState.Results && waited < 5f)
            {
                waited += Time.unscaledDeltaTime;
                yield return null;
            }
            Assert.AreEqual(GameState.Results, flow.State);
            Assert.AreEqual(levelSong.Chart.Notes.Count, judge.TotalNotes);
            Assert.AreEqual(judge.TotalNotes, judge.JudgedCount, "notes left unjudged at the end");
            Assert.AreEqual(judge.TotalNotes, judged.Select(r => r.Note.Id).Distinct().Count());
            Assert.AreEqual(judge.TotalNotes, judged.Count, "a note was judged twice");
            Assert.IsTrue(judged.All(r => r.Judgement == Judgement.Miss));
        }

        [UnityTest]
        public IEnumerator RestartStartsWithNoNotesAndNoJudgements()
        {
            yield return LoadGame();
            flow.Play();
            yield return WaitForSongTime(4.3); // the first real note (4.0 s) is due and missed
            Assert.Greater(judge.JudgedCount, 0);
            yield return Tap(keyboard.escapeKey);

            var old = flow;
            yield return Tap(keyboard.rKey);
            yield return WaitForReload(old);
            Assert.AreEqual(GameState.Playing, flow.State);
            Assert.AreEqual(0, judge.JudgedCount, "judgements survived the restart");
            Assert.AreEqual(0, spawner.ActiveNotes.Count, "notes survived the restart");
            Assert.AreEqual(levelSong.Chart.Notes.Count, judge.TotalNotes);
        }
    }
}
