using System;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Pandamonium.Tests
{
    public class RhythmChartTests
    {
        const int Lanes = 4;
        const string ShippedChart = "Assets/Charts/JungleGroove.json";
        const string ShippedSong = "Assets/Audio/Music/JungleGroove.wav";

        [Test]
        public void ParsesBeatsIntoSortedTimesWithIds()
        {
            const string json = @"{ ""title"": ""T"", ""bpm"": 120, ""offsetSeconds"": 0.5,
                ""notes"": [ { ""beat"": 4, ""lane"": 3 }, { ""beat"": 1, ""lane"": 2 }, { ""beat"": 1, ""lane"": 0 } ] }";
            var chart = RhythmChart.FromJson(json, Lanes);

            Assert.AreEqual("T", chart.Title);
            Assert.AreEqual(3, chart.Notes.Count);
            // 120 BPM -> 0.5 s per beat, plus the 0.5 s offset.
            Assert.AreEqual(1.0, chart.Notes[0].Time, 1e-6);
            Assert.AreEqual(0, chart.Notes[0].Lane, "same-time notes are ordered by lane");
            Assert.AreEqual(2, chart.Notes[1].Lane);
            Assert.AreEqual(2.5, chart.Notes[2].Time, 1e-6);
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, chart.Notes.Select(n => n.Id));
        }

        [Test]
        public void RejectsLanesOutOfRange()
        {
            const string json = @"{ ""bpm"": 120, ""notes"": [ { ""beat"": 1, ""lane"": 4 } ] }";
            Assert.Throws<FormatException>(() => RhythmChart.FromJson(json, Lanes));
        }

        [Test]
        public void RejectsDuplicateNotes()
        {
            const string json = @"{ ""bpm"": 120, ""notes"": [ { ""beat"": 1, ""lane"": 1 }, { ""beat"": 1, ""lane"": 1 } ] }";
            Assert.Throws<FormatException>(() => RhythmChart.FromJson(json, Lanes));
        }

        [Test]
        public void RejectsMissingBpm()
        {
            Assert.Throws<FormatException>(() => RhythmChart.FromJson(@"{ ""notes"": [] }", Lanes));
        }

        [Test]
        public void ShippedChartIsPlayableAgainstItsSong()
        {
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(ShippedChart);
            var song = AssetDatabase.LoadAssetAtPath<AudioClip>(ShippedSong);
            Assert.IsNotNull(json, ShippedChart);
            Assert.IsNotNull(song, ShippedSong);

            var chart = RhythmChart.FromJson(json.text, Lanes);
            Assert.Greater(chart.Notes.Count, 100);
            Assert.GreaterOrEqual(chart.Notes[0].Time, 2.5, "first note needs time to travel in");
            Assert.Less(chart.Notes[chart.Notes.Count - 1].Time + 0.16, song.length, "last note must be judgeable before the song ends");

            // Same-lane notes far enough apart that their Good windows never overlap.
            foreach (var lane in chart.Notes.GroupBy(n => n.Lane))
            {
                var times = lane.Select(n => n.Time).ToArray();
                for (int i = 1; i < times.Length; i++)
                    Assert.GreaterOrEqual(times[i] - times[i - 1], 0.32 - 1e-6,
                        $"lane {lane.Key}: notes at {times[i - 1]:F3}s and {times[i]:F3}s are too close");
            }
        }
    }
}
