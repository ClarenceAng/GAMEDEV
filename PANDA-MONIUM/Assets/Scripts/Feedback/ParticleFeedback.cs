using UnityEngine;

namespace Pandamonium
{
    /// <summary>
    /// Bursts of low-poly confetti from a lane's receptor when one of its notes is hit: lane-coloured
    /// chunks for a Good, more of them plus cream sparkles for a Perfect, and a small grey puff that
    /// barely leaves the receptor for a Miss.
    ///
    /// Pooling: each lane has ONE particle system, created with the scene and sitting on its
    /// receptor (inside the lane, so it moves with lane-shift sabotage). A hit only emits particles
    /// into that system, which recycles its own fixed-size particle buffer, so no objects are
    /// created or destroyed during play.
    /// </summary>
    public class ParticleFeedback : MonoBehaviour
    {
        [SerializeField] HitJudge judge;
        [SerializeField] LaneController lanes;
        [Tooltip("One burst system per lane, index = lane. Emission is off; bursts are emitted from code.")]
        [SerializeField] ParticleSystem[] laneBursts = new ParticleSystem[InputController.LaneCount];

        [SerializeField, Min(0)] int perfectParticles = 14;
        [SerializeField, Min(0)] int goodParticles = 8;
        [SerializeField, Min(0)] int perfectSparkles = 6;
        [SerializeField] Color sparkleColor = Color.white;
        [SerializeField, Min(0)] int missParticles = 5;
        [SerializeField] Color missColor = new(0.45f, 0.45f, 0.45f);

        /// <summary>Number of bursts played this scene (for tests and debugging).</summary>
        public int BurstCount { get; private set; }

        /// <summary>Number of miss puffs played this scene.</summary>
        public int MissPuffCount { get; private set; }

        public ParticleSystem GetBurst(int lane) => laneBursts[lane];

        void OnEnable()
        {
            judge.NoteJudged += OnNoteJudged;
            judge.StrayPress += PlayMiss; // a wrong key puffs on the lane that was pressed
        }

        void OnDisable()
        {
            judge.NoteJudged -= OnNoteJudged;
            judge.StrayPress -= PlayMiss;
        }

        void OnNoteJudged(JudgeResult result)
        {
            if (result.IsHit) PlayHit(result.Note.Lane, result.Judgement == Judgement.Perfect);
            else if (result.Judgement == Judgement.Miss) PlayMiss(result.Note.Lane);
        }

        /// <summary>Emits one hit burst on <paramref name="lane"/>.</summary>
        public void PlayHit(int lane, bool perfect)
        {
            var system = laneBursts[lane];
            // In Play mode Emit starts a stopped system by itself, but outside Play mode (the
            // editor's preview renders) it only works on a playing one. Emission is off and the
            // system doesn't loop, so Play() emits nothing itself either way.
            if (!system.isPlaying) system.Play();
            var emit = new ParticleSystem.EmitParams { startColor = lanes.GetLane(lane).LaneColor };
            system.Emit(emit, perfect ? perfectParticles : goodParticles);
            if (perfect && perfectSparkles > 0)
            {
                emit.startColor = sparkleColor;
                system.Emit(emit, perfectSparkles);
            }
            BurstCount++;
        }

        /// <summary>A few slow grey chunks on <paramref name="lane"/>'s receptor.</summary>
        public void PlayMiss(int lane)
        {
            var system = laneBursts[lane];
            if (!system.isPlaying) system.Play();
            var emit = new ParticleSystem.EmitParams
            {
                startColor = missColor,
                velocity = new Vector3(0f, 1.2f, 0f),
                startSize = 0.12f
            };
            system.Emit(emit, missParticles);
            MissPuffCount++;
        }
    }
}
