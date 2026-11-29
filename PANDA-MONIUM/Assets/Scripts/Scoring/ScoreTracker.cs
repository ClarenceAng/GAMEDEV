namespace Pandamonium
{
    /// <summary>
    /// One run's stats, in plain C# so the rules can be unit-tested without a scene. The only way
    /// to change them is <see cref="Add"/>, with a judgement; <see cref="ScoreRules"/> documents the
    /// policy (points, combo, accuracy, grade).
    /// </summary>
    public sealed class ScoreTracker
    {
        readonly ScoreRules rules;
        double hitErrorSum;

        public ScoreTracker(ScoreRules rules, int totalNotes)
        {
            this.rules = rules;
            TotalNotes = totalNotes;
        }

        public int TotalNotes { get; }
        public int Score { get; private set; }
        public int Combo { get; private set; }
        public int MaxCombo { get; private set; }
        public int PerfectCount { get; private set; }
        public int GoodCount { get; private set; }
        public int MissCount { get; private set; }

        /// <summary>Presses that hit no note (wrong key or mashing). They break the combo and cost points.</summary>
        public int StrayPressCount { get; private set; }

        public int HitCount => PerfectCount + GoodCount;
        public int JudgedCount => HitCount + MissCount;

        /// <summary>(Perfect + Good) / notes judged so far; 1 before anything is judged.</summary>
        public double Accuracy => JudgedCount == 0 ? 1.0 : (double)HitCount / JudgedCount;

        public string Grade => rules.GradeFor(Accuracy);

        /// <summary>
        /// Average press-minus-note time of the hits, in seconds (positive = late). 0 with no hits.
        /// A steady offset across runs points at audio latency (see README).
        /// </summary>
        public double MeanHitError => HitCount == 0 ? 0.0 : hitErrorSum / HitCount;

        /// <summary>
        /// A press that hit no note: the combo breaks and the wrong-key penalty comes off the score
        /// (never below 0), so mashing every key doesn't pay. Accuracy and max combo are untouched.
        /// </summary>
        public void AddStrayPress()
        {
            StrayPressCount++;
            Combo = 0;
            Score -= rules.wrongKeyPenalty;
            if (Score < 0) Score = 0;
        }

        /// <summary>Counts one judged note. Invalid results (no note judged) change nothing.</summary>
        public void Add(JudgeResult result)
        {
            switch (result.Judgement)
            {
                case Judgement.Perfect: PerfectCount++; break;
                case Judgement.Good: GoodCount++; break;
                case Judgement.Miss: MissCount++; break;
                default: return;
            }

            Score += rules.PointsFor(result.Judgement);
            if (result.IsHit)
            {
                Combo++;
                if (Combo > MaxCombo) MaxCombo = Combo;
                hitErrorSum += result.Error;
            }
            else
            {
                Combo = 0;
            }
        }
    }
}
