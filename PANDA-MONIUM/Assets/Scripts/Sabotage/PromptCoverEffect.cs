using UnityEngine;

namespace Pandamonium
{
    /// <summary>
    /// Prompt Cover sabotage ("COVER-UP"). The schedule's variant is the lane whose key gets covered.
    ///   - Warning: the panda picks up its wooden board, hops off the stump and walks (NavMesh, round
    ///     the rocks and fences) to its throwing spot beside the highway on that lane's side.
    ///   - Applying: it flings the board, which lands flat over that lane's keycap letter. The panda
    ///     gloats, then walks back to its stump.
    ///   - Active: the letter is hidden. Only the letter: the keycap's colour, the receptor and the
    ///     notes stay visible and the lanes are in their usual A S D F places, so the key is still
    ///     inferable from colour and position, and the key works exactly as before.
    ///   - Recovering: the board flies back to its spot on the stump and the letter reappears.
    ///
    /// The board's flight is driven by song time and the planned moments, so it freezes with a
    /// pause and lands at the same moment on every run. (The panda's walk uses scaled time; it is
    /// timed to arrive before the board is thrown, but the board never waits for it.)
    /// </summary>
    [DefaultExecutionOrder(100)] // after the panda is posed, so the carried board sits in its hands
    public class PromptCoverEffect : SabotageEffect
    {
        enum BoardStage { Resting, Carried, Flying, Covering, Returning }

        [SerializeField] RhythmClock clock;
        [SerializeField] LaneController lanes;
        [SerializeField] PandaAnimatorController panda;
        [SerializeField] PandaWalker walker;
        [SerializeField] SfxPlayer sfx;
        [Tooltip("A puff of dust where the board lands.")]
        [SerializeField] ParticleSystem dust;
        [SerializeField, Min(0)] int dustParticles = 18;

        [Header("Board")]
        [Tooltip("The wooden board (its root; the planks are children).")]
        [SerializeField] Transform board;
        [Tooltip("Where the board waits on the stump between sabotages.")]
        [SerializeField] Transform boardRest;
        [Tooltip("Above the panda's head, where it carries the board.")]
        [SerializeField] Transform carryPoint;
        [Tooltip("Board centre in the keycap's local space while covering (just above the letter).")]
        [SerializeField] Vector3 coverOffset = new(0f, 0.235f, 0f);

        [Header("Where the panda throws from")]
        [Tooltip("Spot beside the highway for the left lanes (0, 1).")]
        [SerializeField] Transform throwSpotLeft;
        [Tooltip("Spot beside the highway for the right lanes (2, 3).")]
        [SerializeField] Transform throwSpotRight;

        [Header("Motion (song seconds)")]
        [Tooltip("Seconds the board is in the air when thrown on, and again when it flies back.")]
        [SerializeField, Range(0.2f, 1f)] float flightTime = 0.6f;
        [SerializeField, Min(0.05f)] float pickUpTime = 0.3f;
        [SerializeField, Min(0f)] float throwArc = 2.5f;
        [SerializeField, Min(0f)] float returnArc = 5f;
        [Tooltip("Seconds the panda stays to gloat after throwing, before it walks home.")]
        [SerializeField, Min(0f)] float gloatTime = 1f;

        BoardStage stage = BoardStage.Resting;
        SabotagePlan plan;
        int lane = -1;
        Pose launch;
        Vector3 boardScale;
        bool scaleCaptured;
        double walkHomeAt = double.NaN;

        public override string DisplayName => "COVER-UP";
        public override string Hint => "Same lanes, same keys: go by the colours";
        public override float TransitionDuration => flightTime;

        /// <summary>The lane whose letter the board is on (or flying to/from); -1 when the board is resting.</summary>
        public int TargetLane => stage == BoardStage.Resting ? -1 : lane;

        /// <summary>The board has landed and is hiding <see cref="TargetLane"/>'s letter.</summary>
        public bool IsCovering => stage == BoardStage.Covering;

        public bool BoardAtRest => stage == BoardStage.Resting;
        public Transform Board => board;

        public override string CheckVariant(int variant) =>
            variant >= 0 && variant < InputController.LaneCount
                ? null
                : $"lane {variant} doesn't exist (use 0-{InputController.LaneCount - 1}).";

        /// <summary>Where the board sits while covering <paramref name="laneIndex"/>'s letter (follows the keycap).</summary>
        public Pose CoverPose(int laneIndex)
        {
            var keycap = lanes.GetLane(laneIndex).Keycap;
            return new Pose(keycap.TransformPoint(coverOffset), keycap.rotation);
        }

        /// <summary>Where the panda stands to throw at <paramref name="laneIndex"/>.</summary>
        public Transform ThrowSpotFor(int laneIndex) =>
            lanes.SlotOf(laneIndex) < InputController.LaneCount / 2 ? throwSpotLeft : throwSpotRight;

        void Awake() => CaptureScale();

        public override void BeginTelegraph(SabotagePlan plan, int variant)
        {
            this.plan = plan;
            lane = variant;
            stage = BoardStage.Carried;
            walkHomeAt = double.NaN;
            panda.Carrying = true;
            walker.SendTo(ThrowSpotFor(lane).position, lanes.GetLane(lane).Keycap.position, plan.ActivateAt);
        }

        public override void Activate(SabotagePlan plan, int variant)
        {
            this.plan = plan;
            lane = variant;
            launch = new Pose(board.position, board.rotation);
            stage = BoardStage.Flying;
            panda.Carrying = false;
            panda.PlayTaunt();
            sfx.PlayWhoosh();
            walkHomeAt = plan.ActivateAt + gloatTime;
        }

        public override void BeginRecovery(SabotagePlan plan)
        {
            this.plan = plan;
            if (lane >= 0) lanes.GetLane(lane).SetLabelCovered(false);
            launch = new Pose(board.position, board.rotation);
            stage = BoardStage.Returning;
        }

        public override void ResetToBaseline()
        {
            CaptureScale();
            stage = BoardStage.Resting;
            lane = -1;
            walkHomeAt = double.NaN;
            for (int i = 0; i < lanes.LaneCount; i++) lanes.GetLane(i).SetLabelCovered(false);
            panda.Carrying = false;
            walker.SnapHome();
            board.SetPositionAndRotation(boardRest.position, boardRest.rotation);
            board.localScale = boardScale;
        }

        void LateUpdate()
        {
            if (stage == BoardStage.Resting) return;
            double t = clock.SongTime;

            if (!double.IsNaN(walkHomeAt) && t >= walkHomeAt)
            {
                walkHomeAt = double.NaN;
                walker.ReturnHome();
            }

            var scale = boardScale;
            switch (stage)
            {
                case BoardStage.Carried:
                {
                    // Lifted from the stump into the panda's hands, then carried wherever it walks.
                    float s = Smooth(Fraction(t, plan.TelegraphAt, pickUpTime));
                    var rest = new Pose(boardRest.position, boardRest.rotation);
                    var hands = new Pose(carryPoint.position, carryPoint.rotation);
                    SetBoard(Arc(rest, hands, s, 0.6f, 0f));
                    break;
                }
                case BoardStage.Flying:
                {
                    float s = Fraction(t, plan.ActivateAt, flightTime);
                    SetBoard(Arc(launch, CoverPose(lane), s, throwArc, 2f));
                    if (s >= 1f)
                    {
                        stage = BoardStage.Covering;
                        lanes.GetLane(lane).SetLabelCovered(true);
                        Slap();
                    }
                    break;
                }
                case BoardStage.Covering:
                {
                    SetBoard(CoverPose(lane));
                    // A quick squash as it slaps down.
                    float k = 1f - Fraction(t, plan.ActivateAt + flightTime, 0.18f);
                    scale = Vector3.Scale(boardScale, new Vector3(1f + 0.12f * k, 1f - 0.45f * k, 1f + 0.12f * k));
                    break;
                }
                case BoardStage.Returning:
                {
                    float s = Fraction(t, plan.RecoverAt, flightTime);
                    SetBoard(Arc(launch, new Pose(boardRest.position, boardRest.rotation), s, returnArc, -1f));
                    break; // the manager calls ResetToBaseline once the flight is over
                }
            }
            board.localScale = scale;
        }

        /// <summary>The landing: a slap and a puff of dust round the keycap.</summary>
        void Slap()
        {
            sfx.PlaySlap();
            dust.transform.position = board.position;
            if (!dust.isPlaying) dust.Play();
            dust.Emit(dustParticles);
        }

        void SetBoard(Pose pose) => board.SetPositionAndRotation(pose.position, pose.rotation);

        /// <summary>
        /// A pose along a thrown arc from a to b (0..1), rising <paramref name="height"/> at the top and
        /// tumbling <paramref name="flips"/> full turns end over end on the way.
        /// </summary>
        static Pose Arc(Pose a, Pose b, float s, float height, float flips)
        {
            float e = Smooth(s);
            var position = Vector3.Lerp(a.position, b.position, e) + Vector3.up * (height * Mathf.Sin(Mathf.PI * s));
            var rotation = Quaternion.Slerp(a.rotation, b.rotation, e) * Quaternion.AngleAxis(360f * flips * e, Vector3.right);
            return new Pose(position, rotation);
        }

        void CaptureScale()
        {
            if (scaleCaptured) return;
            boardScale = board.localScale;
            scaleCaptured = true;
        }

        static float Fraction(double t, double from, float duration) =>
            duration <= 0f ? 1f : Mathf.Clamp01((float)((t - from) / duration));

        static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }
    }
}
