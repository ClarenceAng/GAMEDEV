using System;
using UnityEngine;

namespace Pandamonium
{
    /// <summary>How a lane shift rearranges the lanes (the schedule's "variant").</summary>
    public enum LaneShiftPattern
    {
        /// <summary>Neighbours trade places: S A F D.</summary>
        SwapPairs = 0,

        /// <summary>The whole row flips: F D S A.</summary>
        Mirror = 1,

        /// <summary>Everything moves one place right, the last lane wraps to the left: F A S D.</summary>
        RotateRight = 2
    }

    /// <summary>
    /// Lane Shift sabotage. The panda turns round and shakes its bum (the warning), then the lanes
    /// hop into new places and it taunts the player. Each lane keeps its colour, key label and
    /// notes, so the right key is always the one printed on the lane the note is in: only the
    /// player's muscle memory ("A is on the left") is wrong. When it ends, the lanes hop home.
    /// </summary>
    public class LaneShiftEffect : SabotageEffect
    {
        [SerializeField] LaneController lanes;
        [SerializeField] PandaAnimatorController panda;
        [SerializeField] SfxPlayer sfx;
        [Tooltip("Seconds of song time the lanes take to hop to their new places, and again to hop back.")]
        [SerializeField, Range(0.2f, 1f)] float slideDuration = 0.4f;

        public override string DisplayName => "LANE SHIFT";
        public override string Hint => "Keys stay with their colours";
        public override float TransitionDuration => slideDuration;
        public override bool NeedsClearHitLine => true;

        /// <summary>The layout for a pattern: result[lane] = slot.</summary>
        public static int[] Layout(LaneShiftPattern pattern) => pattern switch
        {
            LaneShiftPattern.SwapPairs => new[] { 1, 0, 3, 2 },
            LaneShiftPattern.Mirror => new[] { 3, 2, 1, 0 },
            LaneShiftPattern.RotateRight => new[] { 1, 2, 3, 0 },
            _ => throw new ArgumentOutOfRangeException(nameof(pattern), pattern, "Unknown lane shift pattern")
        };

        public override string CheckVariant(int variant) =>
            Enum.IsDefined(typeof(LaneShiftPattern), variant) ? null : $"unknown lane shift pattern {variant} (use 0-2).";

        public override void BeginTelegraph(SabotagePlan plan, int variant)
        {
            panda.PlayButtShake((float)(plan.ActivateAt - plan.TelegraphAt));
            sfx.PlayGiggle();
        }

        public override void Activate(SabotagePlan plan, int variant)
        {
            lanes.MoveTo(Layout((LaneShiftPattern)variant), plan.ActivateAt, slideDuration);
            panda.PlayTaunt();
        }

        public override void BeginRecovery(SabotagePlan plan) =>
            lanes.MoveTo(LaneController.Home, plan.RecoverAt, slideDuration);

        public override void ResetToBaseline() => lanes.SnapHome();
    }
}
