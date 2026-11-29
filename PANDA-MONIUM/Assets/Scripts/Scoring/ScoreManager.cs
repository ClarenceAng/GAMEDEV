using System;
using UnityEngine;

namespace Pandamonium
{
    /// <summary>
    /// Keeps the run's score, combo and accuracy. Stats change only when <see cref="HitJudge"/>
    /// judges a note, or reports a stray press (which breaks the combo and costs points); never from time
    /// passing or pausing. They start fresh with each run. The policy is in <see cref="ScoreRules"/>; the arithmetic in <see cref="ScoreTracker"/>.
    /// </summary>
    public class ScoreManager : MonoBehaviour
    {
        [SerializeField] RhythmClock clock;
        [SerializeField] HitJudge judge;
        [SerializeField] LevelSong song;
        [SerializeField] ScoreRules rules = new();

        /// <summary>The current run's stats. Replaced (not cleared) when a new run starts.</summary>
        public ScoreTracker Stats { get; private set; }

        public ScoreRules Rules => rules;

        /// <summary>Raised after a judgement has been added to <see cref="Stats"/>.</summary>
        public event Action<JudgeResult> Scored;

        /// <summary>Raised after a stray press broke the combo and cost points: (lane, the combo it broke).</summary>
        public event Action<int, int> StrayPressed;

        /// <summary>Raised after a new run's empty <see cref="Stats"/> are in place.</summary>
        public event Action RunReset;

        void Awake() => Stats = new ScoreTracker(rules, song.Chart.Notes.Count);

        void OnEnable()
        {
            clock.RunStarted += ResetRun;
            judge.NoteJudged += OnNoteJudged;
            judge.StrayPress += OnStrayPress;
        }

        void OnDisable()
        {
            clock.RunStarted -= ResetRun;
            judge.NoteJudged -= OnNoteJudged;
            judge.StrayPress -= OnStrayPress;
        }

        void ResetRun()
        {
            Stats = new ScoreTracker(rules, song.Chart.Notes.Count);
            RunReset?.Invoke();
        }

        void OnNoteJudged(JudgeResult result)
        {
            if (!result.IsValid) return;
            Stats.Add(result);
            Scored?.Invoke(result);
        }

        void OnStrayPress(int lane)
        {
            int broken = Stats.Combo;
            Stats.AddStrayPress();
            StrayPressed?.Invoke(lane, broken);
        }
    }
}
