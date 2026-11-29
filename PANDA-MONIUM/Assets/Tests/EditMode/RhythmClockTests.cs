using NUnit.Framework;
using UnityEngine;

namespace Pandamonium.Tests
{
    /// <summary>Clock behaviour with a fake, hand-driven time source (no audio, no frames).</summary>
    public class RhythmClockTests
    {
        sealed class FakeTime : IRhythmTimeSource
        {
            public double DspTime { get; set; } = 100.0;
            public double Realtime { get; set; } = 500.0;
            public double OutputLatency { get; set; }

            /// <summary>Moves both clocks forward together, like a real audio buffer tick.</summary>
            public void Advance(double seconds)
            {
                DspTime += seconds;
                Realtime += seconds;
            }
        }

        const double Schedule = 0.1; // RhythmClock's default scheduleAhead

        GameObject go;
        RhythmClock clock;
        FakeTime time;

        [SetUp]
        public void SetUp()
        {
            go = new GameObject("Clock");
            clock = go.AddComponent<RhythmClock>();
            time = new FakeTime();
            clock.TimeSource = time;
            clock.Length = 10f;
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(go);

        [Test]
        public void DoesNotAdvanceBeforeStart()
        {
            time.Advance(1.0);
            clock.Tick();
            Assert.AreEqual(0.0, clock.SongTime);
            Assert.IsFalse(clock.IsRunning);
        }

        [Test]
        public void HoldsAtZeroUntilTheScheduledStartThenFollowsTheAudioClock()
        {
            clock.StartRun();
            time.Advance(Schedule * 0.5);
            clock.Tick();
            Assert.AreEqual(0.0, clock.SongTime, 1e-6, "moved before the music was scheduled to start");

            time.Advance(Schedule * 0.5 + 1.25);
            clock.Tick();
            Assert.AreEqual(1.25, clock.SongTime, 1e-6);
        }

        [Test]
        public void InterpolatesBetweenAudioBufferStepsButCapsTheGuess()
        {
            clock.StartRun();
            time.Advance(Schedule + 1.0);
            clock.Tick();
            Assert.AreEqual(1.0, clock.SongTime, 1e-6);

            // DSP clock stalls (between buffers); real time keeps going.
            time.Realtime += 0.015;
            clock.Tick();
            Assert.AreEqual(1.015, clock.SongTime, 1e-6, "should extrapolate between DSP steps");

            time.Realtime += 1.0; // a long stall: the guess is capped at 0.1 s
            clock.Tick();
            Assert.AreEqual(1.1, clock.SongTime, 1e-6);
        }

        [Test]
        public void NeverRunsBackwards()
        {
            clock.StartRun();
            time.Advance(Schedule + 1.0);
            clock.Tick();                 // observe the DSP step: 1.0
            time.Realtime += 0.05;
            clock.Tick();                 // extrapolate ahead to 1.05
            double ahead = clock.SongTime;
            Assert.AreEqual(1.05, ahead, 1e-6);

            time.DspTime += 0.01;         // the next DSP step lands behind the guess (1.01)
            clock.Tick();
            Assert.AreEqual(ahead, clock.SongTime, 1e-6, "song time went backwards");
        }

        [Test]
        public void SubtractsOutputLatencySoSongTimeMatchesWhatIsHeard()
        {
            time.OutputLatency = 0.04;
            clock.StartRun();
            time.Advance(Schedule + 1.0);
            clock.Tick();
            Assert.AreEqual(0.96, clock.SongTime, 1e-6);
        }

        [Test]
        public void PauseFreezesTimeAndResumeContinuesFromTheSamePoint()
        {
            clock.StartRun();
            time.Advance(Schedule + 2.0);
            clock.Tick();
            clock.Pause();
            Assert.AreEqual(2.0, clock.SongTime, 1e-6);

            time.Advance(30.0);
            clock.Tick();
            Assert.AreEqual(2.0, clock.SongTime, 1e-6, "time moved while paused");

            clock.Resume();
            time.Advance(Schedule * 0.5);
            clock.Tick();
            Assert.AreEqual(2.0, clock.SongTime, 1e-6, "should hold until the music restarts");

            time.Advance(Schedule * 0.5 + 0.5);
            clock.Tick();
            Assert.AreEqual(2.5, clock.SongTime, 1e-6, "resume did not continue from the paused time");
        }

        [Test]
        public void CurrentSongTimeIsFreshMidFrame()
        {
            clock.StartRun();
            time.Advance(Schedule + 1.0);
            clock.Tick();
            time.Advance(0.02); // input arrives before this frame's Tick
            Assert.AreEqual(1.02, clock.CurrentSongTime, 1e-6);
        }

        [Test]
        public void FinishedFiresExactlyOnceAndClampsToLength()
        {
            int finished = 0;
            clock.Finished += () => finished++;
            clock.StartRun();
            time.Advance(Schedule + 9.0);
            clock.Tick();
            Assert.AreEqual(0, finished);

            time.Advance(3.0);
            clock.Tick();
            time.Advance(3.0);
            clock.Tick();
            Assert.AreEqual(1, finished);
            Assert.AreEqual(10.0, clock.SongTime, 1e-6);
            Assert.IsFalse(clock.IsRunning);
            Assert.AreEqual(1f, clock.Progress);
        }

        [Test]
        public void SongEndedFiresOnceJustBeforeFinished()
        {
            var order = new System.Collections.Generic.List<string>();
            clock.SongEnded += () => order.Add("SongEnded");
            clock.Finished += () => order.Add("Finished");
            clock.StartRun();
            time.Advance(Schedule + 11.0);
            clock.Tick();
            clock.Tick();
            CollectionAssert.AreEqual(new[] { "SongEnded", "Finished" }, order);
        }

        [Test]
        public void StartRunResetsTimeAndRaisesRunStarted()
        {
            int started = 0;
            clock.RunStarted += () => started++;
            clock.StartRun();
            time.Advance(Schedule + 4.0);
            clock.Tick();
            clock.Pause();

            clock.StartRun();
            Assert.AreEqual(0.0, clock.SongTime);
            Assert.IsTrue(clock.IsRunning);
            Assert.IsFalse(clock.IsPaused);
            Assert.AreEqual(2, started);
        }
    }
}
