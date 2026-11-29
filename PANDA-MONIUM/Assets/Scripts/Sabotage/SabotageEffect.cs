using UnityEngine;

namespace Pandamonium
{
    /// <summary>
    /// Base for one kind of panda sabotage (lane shift, prompt cover; audio sabotage later).
    /// <see cref="SabotageManager"/> decides WHEN (from the schedule, by song time) and calls these
    /// in order: BeginTelegraph -> Activate -> BeginRecovery -> ResetToBaseline. An effect only
    /// knows HOW to warn, apply and undo itself.
    /// </summary>
    public abstract class SabotageEffect : MonoBehaviour
    {
        [Tooltip("Minimum seconds after this effect ends before it may be warned again.")]
        [SerializeField, Min(0f)] float cooldown = 6f;

        public float Cooldown => cooldown;

        /// <summary>Name on the HUD banner, e.g. "LANE SHIFT".</summary>
        public abstract string DisplayName { get; }

        /// <summary>One line on the HUD telling the player how to cope (the fair cue).</summary>
        public abstract string Hint { get; }

        /// <summary>Seconds the effect takes to apply, and again to undo.</summary>
        public virtual float TransitionDuration => 0f;

        /// <summary>
        /// True if applying or undoing moves what the player reads (e.g. the lanes), so the planner
        /// only lets it happen in a gap with no notes near the hit line.
        /// </summary>
        public virtual bool NeedsClearHitLine => false;

        /// <summary>Checks an effect-specific option from the schedule. Returns a problem, or null if fine.</summary>
        public virtual string CheckVariant(int variant) => null;

        /// <summary>The warning starts (e.g. the panda's butt-shake). Nothing about the interface changes yet.</summary>
        public abstract void BeginTelegraph(SabotagePlan plan, int variant);

        /// <summary>The effect starts applying at plan.ActivateAt (song time).</summary>
        public abstract void Activate(SabotagePlan plan, int variant);

        /// <summary>The effect starts being undone at plan.RecoverAt (song time).</summary>
        public abstract void BeginRecovery(SabotagePlan plan);

        /// <summary>
        /// Puts everything this effect touches back to normal immediately. Called when a sabotage
        /// finishes, when a run starts, and when the song ends; safe to call at any time.
        /// </summary>
        public abstract void ResetToBaseline();
    }
}
