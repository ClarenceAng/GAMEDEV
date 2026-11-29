using TMPro;
using UnityEngine;

namespace Pandamonium
{
    /// <summary>
    /// Fills the results screen when a run ends: grade, score, accuracy, max combo, the
    /// Perfect/Good/Miss breakdown and the average timing. The stats are final by then, because the
    /// judge settles every remaining note on <see cref="RhythmClock.SongEnded"/>, before the clock's
    /// Finished event ends the run.
    /// </summary>
    public class ResultsUI : MonoBehaviour
    {
        [SerializeField] GameFlowController flow;
        [SerializeField] ScoreManager score;
        [SerializeField] HitJudge judge;
        [SerializeField] TMP_Text gradeLabel;
        [SerializeField] TMP_Text scoreLabel;
        [SerializeField] TMP_Text accuracyLabel;
        [SerializeField] TMP_Text maxComboLabel;
        [SerializeField] TMP_Text breakdownLabel;
        [SerializeField] TMP_Text timingLabel;

        public TMP_Text GradeLabel => gradeLabel;
        public TMP_Text ScoreLabel => scoreLabel;
        public TMP_Text AccuracyLabel => accuracyLabel;
        public TMP_Text MaxComboLabel => maxComboLabel;
        public TMP_Text BreakdownLabel => breakdownLabel;
        public TMP_Text TimingLabel => timingLabel;

        void OnEnable() => flow.StateChanged += OnStateChanged;
        void OnDisable() => flow.StateChanged -= OnStateChanged;

        void OnStateChanged(GameState state)
        {
            if (state == GameState.Results) Show(score.Stats);
        }

        public void Show(ScoreTracker stats)
        {
            gradeLabel.text = stats.Grade;
            scoreLabel.text = ScoreText.Score(stats.Score);
            accuracyLabel.text = ScoreText.Accuracy(stats.Accuracy);
            maxComboLabel.text = stats.MaxCombo.ToString();
            breakdownLabel.text = ScoreText.Breakdown(stats);
            timingLabel.text = ScoreText.Timing(stats);
            if (judge.TimingLevel == TimingLevel.Relaxed) timingLabel.text += "  (Relaxed timing)";
        }
    }
}
