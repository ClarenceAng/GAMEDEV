using TMPro;
using UnityEngine;

namespace Pandamonium
{
    /// <summary>
    /// The sabotage banner under the progress bar:
    ///   - warning:   "LANE SHIFT INCOMING!" pulsing, with a bar filling up to the moment it hits;
    ///   - active:    "LANE SHIFT!" plus how to cope ("Keys stay with their colours"), with a bar
    ///                draining until it ends;
    ///   - afterwards "BACK TO NORMAL" for a moment, then the banner hides.
    /// Driven by <see cref="SabotageManager"/>; animates on scaled time (freezes while paused).
    /// </summary>
    public class SabotageHud : MonoBehaviour
    {
        [SerializeField] SabotageManager sabotage;
        [SerializeField] GameObject banner;
        [SerializeField] TMP_Text titleLabel;
        [SerializeField] TMP_Text hintLabel;
        [Tooltip("Bar that grows left-to-right; its right anchor is set to the timer.")]
        [SerializeField] RectTransform timerFill;
        [SerializeField] Color warningColor = new(1f, 0.62f, 0.26f);
        [SerializeField] Color activeColor = new(1f, 0.42f, 0.42f);
        [SerializeField] Color restoredColor = new(0.5f, 0.88f, 0.5f);
        [SerializeField, Min(0f)] float restoredMessageTime = 1.2f;

        SabotagePhase shown = SabotagePhase.Idle;
        SabotageEffect lastEffect;
        float restoredTimer, pulseTime;

        public GameObject Banner => banner;
        public TMP_Text TitleLabel => titleLabel;
        public TMP_Text HintLabel => hintLabel;

        void OnEnable()
        {
            sabotage.PhaseChanged += OnPhaseChanged;
            Show(sabotage.Phase, sabotage.CurrentEffect);
            if (sabotage.Phase == SabotagePhase.Idle) banner.SetActive(false);
        }

        void OnDisable() => sabotage.PhaseChanged -= OnPhaseChanged;

        void OnPhaseChanged(SabotagePhase phase) => Show(phase, sabotage.CurrentEffect);

        /// <summary>Shows the banner for <paramref name="phase"/> of <paramref name="effect"/>.</summary>
        public void Show(SabotagePhase phase, SabotageEffect effect)
        {
            bool finished = phase == SabotagePhase.Idle && shown != SabotagePhase.Idle;
            shown = phase;
            if (effect != null) lastEffect = effect;
            string name = lastEffect != null ? lastEffect.DisplayName : "SABOTAGE";
            string hint = lastEffect != null ? lastEffect.Hint : "";

            switch (phase)
            {
                case SabotagePhase.Telegraph:
                    Set($"{name} INCOMING!", "Watch the panda...", warningColor);
                    break;
                case SabotagePhase.Active:
                case SabotagePhase.Recovering:
                    Set($"{name}!", hint, activeColor);
                    break;
                default:
                    if (finished)
                    {
                        Set("BACK TO NORMAL", "", restoredColor);
                        restoredTimer = restoredMessageTime;
                    }
                    else
                    {
                        banner.SetActive(false);
                    }
                    break;
            }
        }

        void Set(string title, string hint, Color color)
        {
            banner.SetActive(true);
            titleLabel.text = title;
            titleLabel.color = color;
            hintLabel.text = hint;
            banner.transform.localScale = Vector3.one;
            pulseTime = 0f;
            UpdateTimer();
        }

        void Update()
        {
            if (!banner.activeSelf) return;
            UpdateTimer();

            // A hint can change mid-effect (e.g. audio sabotage switched off from the pause screen).
            if ((shown == SabotagePhase.Active || shown == SabotagePhase.Recovering) && lastEffect != null &&
                hintLabel.text != lastEffect.Hint)
                hintLabel.text = lastEffect.Hint;

            if (shown == SabotagePhase.Telegraph)
            {
                pulseTime += Time.deltaTime;
                banner.transform.localScale = Vector3.one * (1f + 0.05f * Mathf.Abs(Mathf.Sin(pulseTime * 8f)));
            }
            else if (shown == SabotagePhase.Idle)
            {
                restoredTimer -= Time.deltaTime;
                if (restoredTimer <= 0f) banner.SetActive(false);
            }
        }

        void UpdateTimer()
        {
            float fill = shown switch
            {
                SabotagePhase.Telegraph => sabotage.PhaseProgress,       // fills up to the hit
                SabotagePhase.Active => 1f - sabotage.PhaseProgress,     // drains until it ends
                _ => 0f
            };
            timerFill.anchorMax = new Vector2(fill, 1f);
        }
    }
}
