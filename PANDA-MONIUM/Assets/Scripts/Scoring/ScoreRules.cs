using System;
using UnityEngine;

namespace Pandamonium
{
    /// <summary>One grade band: the lowest accuracy (0..1) that earns <see cref="grade"/>.</summary>
    [Serializable]
    public struct GradeBand
    {
        public string grade;
        [Range(0f, 1f)] public float minAccuracy;

        public GradeBand(string grade, float minAccuracy)
        {
            this.grade = grade;
            this.minAccuracy = minAccuracy;
        }
    }

    /// <summary>
    /// The scoring policy, tunable on <see cref="ScoreManager"/> in the Inspector. Defaults:
    ///   - Points: Perfect 100, Good 60, Miss 0. No combo multiplier.
    ///   - Combo: +1 per Perfect or Good; any Miss resets it to 0.
    ///   - Wrong key (a press that hits no note): -20 points and the combo resets. The score
    ///     never goes below 0.
    ///   - Accuracy = (Perfect + Good) / notes judged so far (100% before the first judgement).
    ///     Every note is judged by the end of the song, so the final accuracy is
    ///     (Perfect + Good) / total notes. Timing quality (Perfect vs Good) shows in the score,
    ///     not in accuracy.
    ///   - Grade from the final accuracy: S >= 95%, A >= 85%, B >= 70%, C >= 50%, otherwise D.
    /// </summary>
    [Serializable]
    public class ScoreRules
    {
        // Bands are floats, so 0.85f is a hair above 0.85: compare with a little slack so exactly
        // 85% still earns an A.
        const double Slack = 1e-6;

        public int perfectPoints = 100;
        public int goodPoints = 60;
        public int missPoints = 0;

        [Tooltip("Points taken off for a press that hits no note (wrong key or mashing). The score never goes below 0.")]
        [Min(0)] public int wrongKeyPenalty = 20;

        [Tooltip("Any order. The highest band whose minimum the accuracy reaches wins.")]
        public GradeBand[] grades =
        {
            new("S", 0.95f),
            new("A", 0.85f),
            new("B", 0.70f),
            new("C", 0.50f)
        };

        [Tooltip("Grade when the accuracy reaches no band.")]
        public string lowestGrade = "D";

        public int PointsFor(Judgement judgement) => judgement switch
        {
            Judgement.Perfect => perfectPoints,
            Judgement.Good => goodPoints,
            Judgement.Miss => missPoints,
            _ => 0
        };

        public string GradeFor(double accuracy)
        {
            string best = lowestGrade;
            float bestMin = float.NegativeInfinity;
            foreach (var band in grades)
            {
                if (accuracy + Slack >= band.minAccuracy && band.minAccuracy > bestMin)
                {
                    best = band.grade;
                    bestMin = band.minAccuracy;
                }
            }
            return best;
        }
    }
}
