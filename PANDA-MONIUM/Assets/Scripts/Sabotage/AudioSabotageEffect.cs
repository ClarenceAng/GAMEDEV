using UnityEngine;

namespace Pandamonium
{
    /// <summary>
    /// Audio sabotage ("MUFFLE"). The panda puts a paw to its mouth and shushes (the warning, with a
    /// "shhh" sound), then the music goes muffled and quieter, as if heard through a wall, and comes
    /// back at the end.
    ///
    /// Fairness: only the sound changes. The music keeps playing in time (no pitch or speed changes,
    /// which would pull it away from the song clock), the notes and hit line are untouched, and
    /// judging never listens to the audio. So the notes on screen are always right; the player just
    /// can't lean on the beat. The player can reduce or switch it off (<see cref="AudioSabotageSetting"/>).
    ///
    /// Restoring: the effect is a low-pass filter on the music source plus a volume factor. Both
    /// ease in and out by song time (frozen by a pause, identical every run), and
    /// <see cref="ResetToBaseline"/> switches the filter off and puts the exact original volume back.
    /// </summary>
    public class AudioSabotageEffect : SabotageEffect
    {
        const float OpenCutoff = 22000f; // Hz: the filter lets everything through

        enum Stage { Idle, Warning, Active, Recovering }

        [SerializeField] RhythmClock clock;
        [SerializeField] AudioSource music;
        [Tooltip("Low-pass filter on the music source. Disabled whenever the effect is not running.")]
        [SerializeField] AudioLowPassFilter muffle;
        [SerializeField] PandaAnimatorController panda;
        [Tooltip("Plays the panda's shush when the warning starts (not muffled: it's a separate source).")]
        [SerializeField] AudioSource cueSource;
        [SerializeField] AudioClip shushCue;

        [Header("At full strength")]
        [SerializeField, Range(200f, 5000f)] float muffledCutoff = 500f;
        [SerializeField, Range(0.1f, 1f)] float muffledVolume = 0.55f;
        [Tooltip("Song seconds to fade the muffle in, and again to fade it out.")]
        [SerializeField, Range(0.1f, 2f)] float fadeTime = 0.5f;

        Stage stage = Stage.Idle;
        SabotagePlan plan;
        float baseVolume;
        bool baseCaptured;

        public override string DisplayName => "MUFFLE";

        public override string Hint => AudioSabotageSetting.Level == AudioSabotageLevel.Off
            ? "Audio sabotage is switched off"
            : "Trust the notes, not your ears";

        public override float TransitionDuration => fadeTime;

        /// <summary>How muffled the music is right now, after the player's setting: 0 = normal, 1 = full muffle.</summary>
        public float Amount { get; private set; }

        public float Cutoff => muffle.enabled ? muffle.cutoffFrequency : OpenCutoff;
        public float BaseVolume => baseVolume;
        public AudioLowPassFilter Filter => muffle;

        public override string CheckVariant(int variant) => variant == 0 ? null : "the muffle has no variants (use 0).";

        void Awake() => CaptureBase();

        public override void BeginTelegraph(SabotagePlan plan, int variant)
        {
            this.plan = plan;
            stage = Stage.Warning;
            panda.PlayShush((float)(plan.ActivateAt - plan.TelegraphAt));
            cueSource.PlayOneShot(shushCue);
        }

        public override void Activate(SabotagePlan plan, int variant)
        {
            this.plan = plan;
            stage = Stage.Active;
            panda.PlayTaunt();
            Apply();
        }

        public override void BeginRecovery(SabotagePlan plan)
        {
            this.plan = plan;
            stage = Stage.Recovering;
            Apply();
        }

        public override void ResetToBaseline()
        {
            CaptureBase();
            stage = Stage.Idle;
            Amount = 0f;
            muffle.cutoffFrequency = OpenCutoff;
            muffle.enabled = false;
            music.volume = baseVolume;
        }

        void Update()
        {
            if (stage == Stage.Active || stage == Stage.Recovering) Apply();
        }

        /// <summary>Sets the filter and volume for the current song time and the player's setting.</summary>
        void Apply()
        {
            double t = clock.SongTime;
            float envelope = stage switch
            {
                Stage.Active => Fraction(t, plan.ActivateAt),
                Stage.Recovering => 1f - Fraction(t, plan.RecoverAt),
                _ => 0f
            };
            envelope = envelope * envelope * (3f - 2f * envelope);
            Amount = envelope * AudioSabotageSetting.Strength(AudioSabotageSetting.Level);

            if (Amount <= 0f)
            {
                muffle.cutoffFrequency = OpenCutoff;
                muffle.enabled = false;
                music.volume = baseVolume;
                return;
            }
            // Sweep the cutoff on a log scale so the muffle closes in evenly to the ear.
            muffle.enabled = true;
            muffle.cutoffFrequency = Mathf.Exp(Mathf.Lerp(Mathf.Log(OpenCutoff), Mathf.Log(muffledCutoff), Amount));
            music.volume = baseVolume * Mathf.Lerp(1f, muffledVolume, Amount);
        }

        float Fraction(double t, double from) => Mathf.Clamp01((float)((t - from) / fadeTime));

        void CaptureBase()
        {
            if (baseCaptured) return;
            baseVolume = music.volume;
            baseCaptured = true;
        }
    }
}
