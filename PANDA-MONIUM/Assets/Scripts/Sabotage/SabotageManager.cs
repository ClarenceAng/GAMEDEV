using System;
using System.Collections.Generic;
using UnityEngine;

namespace Pandamonium
{
    public enum SabotagePhase { Idle, Telegraph, Active, Recovering }

    /// <summary>One entry in the level's sabotage schedule (song seconds).</summary>
    [Serializable]
    public struct SabotageEvent
    {
        public SabotageEffect effect;
        [Tooltip("The panda starts warning.")] public float telegraphAt;
        [Tooltip("The effect starts applying (may be pushed back to a note-free gap).")] public float activateAt;
        [Tooltip("The effect starts being undone (may be pushed back to a note-free gap).")] public float recoverAt;
        [Tooltip("Effect-specific option. Lane Shift: 0 = swap pairs, 1 = mirror, 2 = rotate right. Cover-Up: the lane to cover (0-3).")]
        public int variant;
    }

    /// <summary>
    /// Runs the panda's sabotage schedule: one effect at a time, each going
    /// Idle -> Telegraph (warning) -> Active -> Recovering -> Idle.
    ///
    /// Everything is timed by song time, so pausing freezes sabotage with the music, and every run
    /// of the level plays out identically (the plan is a pure function of schedule + chart; see
    /// <see cref="SabotagePlanner"/> for the fairness rules). Each new run, and the end of the song,
    /// puts every effect back to its baseline; a restart reloads the scene anyway.
    /// </summary>
    public class SabotageManager : MonoBehaviour
    {
        [SerializeField] RhythmClock clock;
        [SerializeField] LevelSong song;
        [Tooltip("Every sabotage effect in the level. All are reset to normal when a run starts or the song ends.")]
        [SerializeField] SabotageEffect[] effects = Array.Empty<SabotageEffect>();
        [SerializeField] SabotageEvent[] schedule = Array.Empty<SabotageEvent>();
        [SerializeField] SabotageRules rules = new();

        readonly List<SabotagePlan> plan = new();
        readonly List<string> problems = new();
        SabotageEvent[] scheduleOverride;
        SabotageEvent[] runSchedule = Array.Empty<SabotageEvent>();
        int nextPlan;
        int currentVariant;

        public SabotagePhase Phase { get; private set; } = SabotagePhase.Idle;

        /// <summary>The effect in progress (null when Idle).</summary>
        public SabotageEffect CurrentEffect { get; private set; }

        public SabotagePlan CurrentPlan { get; private set; }
        public SabotageRules Rules => rules;

        /// <summary>This run's plan, in order.</summary>
        public IReadOnlyList<SabotagePlan> Plan => plan;

        /// <summary>Schedule entries the planner dropped this run, with reasons (also logged as warnings).</summary>
        public IReadOnlyList<string> Problems => problems;

        /// <summary>The schedule this run uses (the authored one, or a test override).</summary>
        public IReadOnlyList<SabotageEvent> Schedule => runSchedule;

        /// <summary>Raised after every phase change (the effect has already been told).</summary>
        public event Action<SabotagePhase> PhaseChanged;

        /// <summary>0..1 through the current phase (warning countdown, active time, recovery).</summary>
        public float PhaseProgress
        {
            get
            {
                double t = clock.SongTime;
                var p = CurrentPlan;
                return Phase switch
                {
                    SabotagePhase.Telegraph => Fraction(t, p.TelegraphAt, p.ActivateAt),
                    SabotagePhase.Active => Fraction(t, p.ActivateAt, p.RecoverAt),
                    SabotagePhase.Recovering => Fraction(t, p.RecoverAt, p.EndAt),
                    _ => 0f
                };
            }
        }

        /// <summary>Replaces the schedule for the next run (tests). Call before the run starts.</summary>
        public void OverrideSchedule(params SabotageEvent[] events) => scheduleOverride = events;

        void OnEnable()
        {
            clock.RunStarted += OnRunStarted;
            clock.SongEnded += OnSongEnded;
        }

        void OnDisable()
        {
            clock.RunStarted -= OnRunStarted;
            clock.SongEnded -= OnSongEnded;
        }

        void OnRunStarted()
        {
            ResetAllEffects();
            Phase = SabotagePhase.Idle;
            CurrentEffect = null;
            nextPlan = 0;
            BuildPlan();
            PhaseChanged?.Invoke(Phase);
        }

        void BuildPlan()
        {
            runSchedule = scheduleOverride ?? schedule;
            plan.Clear();
            problems.Clear();

            var requests = new List<SabotageRequest>();
            for (int i = 0; i < runSchedule.Length; i++)
            {
                var e = runSchedule[i];
                if (e.effect == null)
                {
                    problems.Add($"Sabotage #{i}: no effect assigned.");
                    continue;
                }
                int effectId = Array.IndexOf(effects, e.effect); // identifies the effect for its cooldown
                if (effectId < 0)
                {
                    problems.Add($"Sabotage #{i} ({e.effect.DisplayName}): effect is not in the Effects list.");
                    continue;
                }
                string variantProblem = e.effect.CheckVariant(e.variant);
                if (variantProblem != null)
                {
                    problems.Add($"Sabotage #{i} ({e.effect.DisplayName}): {variantProblem}");
                    continue;
                }
                requests.Add(new SabotageRequest(i, effectId, e.effect.DisplayName, e.telegraphAt,
                    e.activateAt, e.recoverAt, e.effect.TransitionDuration, e.effect.NeedsClearHitLine, e.effect.Cooldown));
            }
            plan.AddRange(SabotagePlanner.Build(requests, song.Chart.Notes, rules, problems));

            foreach (string problem in problems)
                Debug.LogWarning("[PANDA-MONIUM] Sabotage skipped. " + problem, this);
        }

        void Update()
        {
            if (clock.IsRunning && !clock.IsPaused) Step(clock.SongTime);
        }

        /// <summary>
        /// Moves through every phase change due by <paramref name="songTime"/>, in order (a long frame
        /// can cross more than one). Effects are given the planned times, not the frame time, so
        /// their animations line up with the song exactly.
        /// </summary>
        void Step(double songTime)
        {
            while (true)
            {
                switch (Phase)
                {
                    case SabotagePhase.Idle:
                        if (nextPlan >= plan.Count || songTime < plan[nextPlan].TelegraphAt) return;
                        CurrentPlan = plan[nextPlan++];
                        var entry = runSchedule[CurrentPlan.ScheduleIndex];
                        CurrentEffect = entry.effect;
                        currentVariant = entry.variant;
                        Phase = SabotagePhase.Telegraph;
                        CurrentEffect.BeginTelegraph(CurrentPlan, currentVariant);
                        break;

                    case SabotagePhase.Telegraph:
                        if (songTime < CurrentPlan.ActivateAt) return;
                        Phase = SabotagePhase.Active;
                        CurrentEffect.Activate(CurrentPlan, currentVariant);
                        break;

                    case SabotagePhase.Active:
                        if (songTime < CurrentPlan.RecoverAt) return;
                        Phase = SabotagePhase.Recovering;
                        CurrentEffect.BeginRecovery(CurrentPlan);
                        break;

                    case SabotagePhase.Recovering:
                        if (songTime < CurrentPlan.EndAt) return;
                        CurrentEffect.ResetToBaseline(); // exactly back to normal, whatever the frame timing
                        CurrentEffect = null;
                        Phase = SabotagePhase.Idle;
                        break;
                }
                PhaseChanged?.Invoke(Phase);
            }
        }

        void OnSongEnded()
        {
            // Nothing outlives the song: whatever is mid-way is undone before the results appear.
            bool wasBusy = Phase != SabotagePhase.Idle;
            ResetAllEffects();
            CurrentEffect = null;
            Phase = SabotagePhase.Idle;
            nextPlan = plan.Count;
            if (wasBusy) PhaseChanged?.Invoke(Phase);
        }

        void ResetAllEffects()
        {
            foreach (var effect in effects)
                if (effect != null) effect.ResetToBaseline();
        }

        static float Fraction(double t, double from, double to) =>
            to <= from ? 1f : Mathf.Clamp01((float)((t - from) / (to - from)));
    }
}
