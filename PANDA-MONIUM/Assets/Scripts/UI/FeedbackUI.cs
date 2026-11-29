using TMPro;
using UnityEngine;

namespace Pandamonium
{
    /// <summary>
    /// In-run timing feedback and score HUD:
    ///   - a PERFECT / GOOD / MISS word that pops in for each judgement and fades out, with an
    ///     EARLY or LATE hint when the press was off the beat, and MISS WRONG KEY for a press that
    ///     hit no note (it breaks the combo and shows the points it cost);
    ///   - the current combo, which punches on every hit and disappears when the combo breaks;
    ///   - the score card (score and accuracy so far).
    /// Everything updates from <see cref="ScoreManager"/>'s events only, and the animation runs on
    /// scaled time so it freezes with the rest of the game while paused.
    /// </summary>
    public class FeedbackUI : MonoBehaviour
    {
        [SerializeField] ScoreManager score;

        [Header("Judgement pop")]
        [SerializeField] TMP_Text judgementLabel;
        [SerializeField] Color perfectColor = new(1f, 0.88f, 0.35f);
        [SerializeField] Color goodColor = new(0.5f, 0.88f, 0.5f);
        [SerializeField] Color missColor = new(1f, 0.48f, 0.48f);
        [Tooltip("Seconds the word stays fully visible before it starts to fade.")]
        [SerializeField, Min(0f)] float holdTime = 0.35f;
        [SerializeField, Min(0.01f)] float fadeTime = 0.2f;
        [Tooltip("The word appears this much larger and settles to normal size over Pop Time.")]
        [SerializeField, Min(1f)] float popScale = 1.25f;
        [SerializeField, Min(0.01f)] float popTime = 0.08f;

        [Header("Combo")]
        [SerializeField] TMP_Text comboLabel;
        [Tooltip("The combo counter is shown from this many hits in a row.")]
        [SerializeField, Min(1)] int minComboShown = 2;

        [Header("Score card")]
        [SerializeField] TMP_Text scoreLabel;
        [SerializeField] TMP_Text accuracyLabel;

        float judgementAge = float.MaxValue; // seconds since the last judgement word appeared
        float comboAge = float.MaxValue;     // seconds since the combo last went up

        public TMP_Text JudgementLabel => judgementLabel;
        public TMP_Text ComboLabel => comboLabel;
        public TMP_Text ScoreLabel => scoreLabel;
        public TMP_Text AccuracyLabel => accuracyLabel;

        void OnEnable()
        {
            score.Scored += OnScored;
            score.StrayPressed += OnStrayPressed;
            score.RunReset += OnRunReset;
            ShowStats(score.Stats);
        }

        void OnDisable()
        {
            score.Scored -= OnScored;
            score.StrayPressed -= OnStrayPressed;
            score.RunReset -= OnRunReset;
        }

        void OnStrayPressed(int lane, int brokenCombo)
        {
            judgementLabel.color = missColor;
            int penalty = score.Rules.wrongKeyPenalty;
            judgementLabel.text = penalty > 0 ? $"MISS<size=50%>  WRONG KEY  -{penalty}</size>" : "MISS<size=50%>  WRONG KEY</size>";
            judgementAge = 0f;
            ApplyJudgementAnimation();
            ShowStats(score.Stats);
        }

        void OnRunReset()
        {
            judgementAge = comboAge = float.MaxValue;
            judgementLabel.text = "";
            ShowStats(score.Stats);
        }

        void OnScored(JudgeResult result)
        {
            ShowJudgement(result);
            ShowStats(score.Stats);
            if (result.IsHit) comboAge = 0f;
        }

        /// <summary>Pops the judgement word for <paramref name="result"/>.</summary>
        public void ShowJudgement(JudgeResult result)
        {
            string word;
            switch (result.Judgement)
            {
                case Judgement.Perfect: word = "PERFECT"; judgementLabel.color = perfectColor; break;
                case Judgement.Good: word = "GOOD"; judgementLabel.color = goodColor; break;
                case Judgement.Miss: word = "MISS"; judgementLabel.color = missColor; break;
                default: return;
            }
            judgementLabel.text = TimingHint(result) is { } hint ? $"{word}<size=50%>  {hint}</size>" : word;
            judgementAge = 0f;
            ApplyJudgementAnimation();
        }

        public void ShowStats(ScoreTracker stats)
        {
            scoreLabel.text = ScoreText.Score(stats.Score);
            accuracyLabel.text = "Accuracy " + ScoreText.Accuracy(stats.Accuracy);
            comboLabel.text = stats.Combo >= minComboShown ? $"{stats.Combo}<size=60%> COMBO</size>" : "";
        }

        /// <summary>
        /// EARLY / LATE for presses that were off the beat: Goods, and Misses from pressing too
        /// early. Perfects need no hint; a note that was never pressed has no press to time.
        /// </summary>
        static string TimingHint(JudgeResult result)
        {
            if (result.Judgement == Judgement.Good) return result.Error < 0 ? "EARLY" : "LATE";
            if (result.Judgement == Judgement.Miss && result.Error < 0) return "EARLY";
            return null;
        }

        void Update()
        {
            if (judgementAge < holdTime + fadeTime)
            {
                judgementAge += Time.deltaTime;
                ApplyJudgementAnimation();
            }

            if (comboAge < popTime * 2f)
            {
                comboAge += Time.deltaTime;
                float settle = Mathf.Clamp01(comboAge / (popTime * 2f));
                comboLabel.rectTransform.localScale = Vector3.one * Mathf.Lerp(1.18f, 1f, settle);
            }
        }

        void ApplyJudgementAnimation()
        {
            float settle = Mathf.Clamp01(judgementAge / popTime);
            judgementLabel.rectTransform.localScale = Vector3.one * Mathf.Lerp(popScale, 1f, settle);
            float fade = Mathf.Clamp01((judgementAge - holdTime) / fadeTime);
            judgementLabel.alpha = 1f - fade;
        }
    }
}
