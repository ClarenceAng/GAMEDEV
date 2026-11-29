using System;
using System.Collections.Generic;
using UnityEngine;

namespace Pandamonium
{
    /// <summary>
    /// When one sabotage happens, in song seconds: the panda starts warning at TelegraphAt, the
    /// effect starts applying at ActivateAt, starts being undone at RecoverAt, and the interface is
    /// back to normal at EndAt.
    /// </summary>
    public readonly struct SabotagePlan
    {
        public readonly int ScheduleIndex;
        public readonly double TelegraphAt;
        public readonly double ActivateAt;
        public readonly double RecoverAt;
        public readonly double EndAt;

        public SabotagePlan(int scheduleIndex, double telegraphAt, double activateAt, double recoverAt, double endAt)
        {
            ScheduleIndex = scheduleIndex;
            TelegraphAt = telegraphAt;
            ActivateAt = activateAt;
            RecoverAt = recoverAt;
            EndAt = endAt;
        }

        public override string ToString() =>
            $"#{ScheduleIndex}: warn {TelegraphAt:F2}s, on {ActivateAt:F2}s, off {RecoverAt:F2}s, done {EndAt:F2}s";
    }

    /// <summary>One scheduled sabotage, as the planner sees it (plain data, no scene objects).</summary>
    public readonly struct SabotageRequest
    {
        public readonly int ScheduleIndex;
        public readonly int EffectId;
        public readonly string Name;
        public readonly double TelegraphAt, ActivateAt, RecoverAt;

        /// <summary>Seconds the effect takes to apply, and again to undo.</summary>
        public readonly double Transition;

        /// <summary>True if applying/undoing the effect moves what the player is reading (e.g. lanes).</summary>
        public readonly bool NeedsClearHitLine;

        public readonly double Cooldown;

        public SabotageRequest(int scheduleIndex, int effectId, string name, double telegraphAt, double activateAt,
            double recoverAt, double transition, bool needsClearHitLine, double cooldown)
        {
            ScheduleIndex = scheduleIndex;
            EffectId = effectId;
            Name = name;
            TelegraphAt = telegraphAt;
            ActivateAt = activateAt;
            RecoverAt = recoverAt;
            Transition = transition;
            NeedsClearHitLine = needsClearHitLine;
            Cooldown = cooldown;
        }
    }

    /// <summary>The fairness rules every sabotage schedule must follow (tunable on SabotageManager).</summary>
    [Serializable]
    public class SabotageRules
    {
        [Tooltip("The panda must warn for at least this long before an effect applies.")]
        [Min(0f)] public float minTelegraph = 1.5f;

        [Tooltip("Seconds of calm between one sabotage ending and the next one's warning. Effects never overlap.")]
        [Min(0f)] public float minGapBetween = 1f;

        [Tooltip("For effects that move what the player reads (lane shift): no note may be due within this long " +
                 "BEFORE the move starts (more than the Good window, so no hit window is ever disturbed).")]
        [Min(0f)] public float clearBefore = 0.2f;

        [Tooltip("...and within this long AFTER the move finishes, so the player sees the new layout first.")]
        [Min(0f)] public float clearAfter = 0.3f;

        [Tooltip("How far a move may be pushed back to find such a gap before the sabotage is dropped.")]
        [Min(0f)] public float maxNudge = 3f;
    }

    /// <summary>
    /// Turns the authored schedule into a run's sabotage plan, enforcing the fairness rules. Pure
    /// function of the schedule and the chart, so every run (and every test) gets the same plan.
    /// A move that would happen near a note is pushed back to the next clear gap (so a swapped-in
    /// song stays fair); anything that still breaks a rule is dropped with a reason.
    /// </summary>
    public static class SabotagePlanner
    {
        public static List<SabotagePlan> Build(IReadOnlyList<SabotageRequest> requests, IReadOnlyList<NoteData> notes,
            SabotageRules rules, List<string> problems)
        {
            var ordered = new List<SabotageRequest>(requests);
            ordered.Sort((a, b) => a.TelegraphAt != b.TelegraphAt
                ? a.TelegraphAt.CompareTo(b.TelegraphAt)
                : a.ScheduleIndex.CompareTo(b.ScheduleIndex));

            var plans = new List<SabotagePlan>();
            var lastEndByEffect = new Dictionary<int, double>();
            double previousEnd = double.NegativeInfinity;

            foreach (var r in ordered)
            {
                string label = $"Sabotage #{r.ScheduleIndex} ({r.Name})";
                if (!(r.TelegraphAt >= 0 && r.TelegraphAt < r.ActivateAt && r.ActivateAt < r.RecoverAt))
                {
                    problems.Add($"{label}: times must run warning < on < off (got {r.TelegraphAt}, {r.ActivateAt}, {r.RecoverAt}).");
                    continue;
                }

                double activate = r.ActivateAt, recover = r.RecoverAt;
                if (r.NeedsClearHitLine)
                {
                    var on = FindClearTime(notes, r.ActivateAt, r.Transition, rules.clearBefore, rules.clearAfter, rules.maxNudge);
                    if (on == null)
                    {
                        problems.Add($"{label}: no note-free gap to apply it within {rules.maxNudge}s of {r.ActivateAt}s.");
                        continue;
                    }
                    activate = on.Value;
                    double earliestOff = Math.Max(r.RecoverAt, activate + r.Transition);
                    var off = FindClearTime(notes, earliestOff, r.Transition, rules.clearBefore, rules.clearAfter, rules.maxNudge);
                    if (off == null)
                    {
                        problems.Add($"{label}: no note-free gap to undo it within {rules.maxNudge}s of {earliestOff}s.");
                        continue;
                    }
                    recover = off.Value;
                }

                if (activate - r.TelegraphAt < rules.minTelegraph - 1e-9)
                {
                    problems.Add($"{label}: the warning is only {activate - r.TelegraphAt:F2}s (minimum {rules.minTelegraph}s).");
                    continue;
                }
                if (r.TelegraphAt < previousEnd + rules.minGapBetween - 1e-9)
                {
                    problems.Add($"{label}: starts before the previous sabotage has ended (+{rules.minGapBetween}s calm).");
                    continue;
                }
                if (lastEndByEffect.TryGetValue(r.EffectId, out double lastEnd) && r.TelegraphAt < lastEnd + r.Cooldown - 1e-9)
                {
                    problems.Add($"{label}: still cooling down ({r.Cooldown}s after it last ended at {lastEnd:F2}s).");
                    continue;
                }

                double end = recover + r.Transition;
                plans.Add(new SabotagePlan(r.ScheduleIndex, r.TelegraphAt, activate, recover, end));
                previousEnd = end;
                lastEndByEffect[r.EffectId] = end;
            }
            return plans;
        }

        /// <summary>
        /// The earliest time t in [from, from + maxNudge] such that no note is due in
        /// [t - clearBefore, t + transition + clearAfter], or null if there is none.
        /// <paramref name="notes"/> must be sorted by time (RhythmChart's are).
        /// </summary>
        public static double? FindClearTime(IReadOnlyList<NoteData> notes, double from, double transition,
            double clearBefore, double clearAfter, double maxNudge)
        {
            const double Eps = 1e-6; // a note exactly on the edge counts as clear (and guarantees progress below)
            double t = from;
            while (t <= from + maxNudge + Eps)
            {
                bool clear = true;
                foreach (var note in notes)
                {
                    if (note.Time <= t - clearBefore + Eps) continue;
                    if (note.Time >= t + transition + clearAfter - Eps) break;
                    t = note.Time + clearBefore; // the earliest start that leaves this note behind (always later)
                    clear = false;
                    break;
                }
                if (clear) return t;
            }
            return null;
        }
    }
}
