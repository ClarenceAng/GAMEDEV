using System;
using System.Globalization;

namespace Pandamonium
{
    /// <summary>How stats are written on screen. Shared by the HUD and the results screen so they agree.</summary>
    public static class ScoreText
    {
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        /// <summary>12,340</summary>
        public static string Score(int score) => score.ToString("N0", Invariant);

        /// <summary>
        /// 93.4% (one decimal, rounded DOWN, so a run with a single miss never shows 100.0%).
        /// </summary>
        public static string Accuracy(double accuracy) =>
            (Math.Floor(accuracy * 1000.0 + 1e-9) / 10.0).ToString("0.0", Invariant) + "%";

        public static string Breakdown(ScoreTracker stats) =>
            $"Perfect {stats.PerfectCount}    Good {stats.GoodCount}    Miss {stats.MissCount}";

        /// <summary>The average timing of the hits, in whole milliseconds.</summary>
        public static string Timing(ScoreTracker stats)
        {
            if (stats.HitCount == 0) return "No hits to time";
            int ms = (int)Math.Round(stats.MeanHitError * 1000.0, MidpointRounding.AwayFromZero);
            if (ms == 0) return "Average timing: right on the beat";
            return ms > 0 ? $"Average timing: {ms} ms late" : $"Average timing: {-ms} ms early";
        }
    }
}
