using System;
using UnityEngine;

namespace Pandamonium
{
    public enum PandaAction { Idle, ButtShake, Taunt, Shush }

    /// <summary>
    /// Animates the primitive panda by posing its pivots (Model, Head, ArmL, ArmR, Tail) from their
    /// rest poses every frame. No animation assets: transform-based animation, as the art brief asks.
    ///   - Idle: bobs and sways on the beat of the song.
    ///   - ButtShake: turns its back on the player and shakes its bum with arms in the air. This is
    ///     the warning before a lane shift; it turns back round just before the lanes move.
    ///   - Taunt: flaps its arms and laughs, head thrown back. Played when a sabotage lands, and when
    ///     the player breaks a long combo.
    ///   - Shush: leans in with a paw to its mouth, wagging its head. The warning before the muffle.
    ///   - Walking (set by <see cref="PandaWalker"/>): a quick side-to-side waddle with a bounce.
    ///   - Carrying (set by the prompt cover): both arms up, holding the wooden board over its head.
    /// Animation runs on scaled time, so it freezes while the game is paused. The panda is cosmetic:
    /// sabotage timing comes from <see cref="SabotageManager"/>, never from here.
    /// </summary>
    public class PandaAnimatorController : MonoBehaviour
    {
        [SerializeField] RhythmClock clock;
        [SerializeField] LevelSong song;
        [SerializeField] ScoreManager score;

        [Header("Rig (pivots inside the panda)")]
        [SerializeField] Transform model;
        [SerializeField] Transform head;
        [SerializeField] Transform armL;
        [SerializeField] Transform armR;
        [SerializeField] Transform tail;

        [Header("Idle: bobs to the beat")]
        [SerializeField] float bobHeight = 0.08f;
        [SerializeField] float headSway = 7f;

        [Header("Butt-shake: the lane shift warning")]
        [Tooltip("Seconds to turn round at the start of the shake, and back at the end.")]
        [SerializeField, Min(0.05f)] float turnTime = 0.25f;
        [SerializeField] float shakesPerSecond = 4.5f;
        [SerializeField] float shakeAngle = 22f;

        [Header("Taunt")]
        [SerializeField, Min(0.2f)] float tauntDuration = 1.3f;
        [Tooltip("Also taunt when the player breaks a combo at least this long (0 = never).")]
        [SerializeField, Min(0)] int tauntOnComboBreak = 10;

        [Header("Walking and carrying")]
        [SerializeField] float stepsPerSecond = 5f;
        [SerializeField] float waddleAngle = 10f;
        [SerializeField] float stepBounce = 0.12f;

        struct RestPose
        {
            public Vector3 Position;
            public Quaternion Rotation;
            public Vector3 Scale;

            public RestPose(Transform t)
            {
                Position = t.localPosition;
                Rotation = t.localRotation;
                Scale = t.localScale;
            }
        }

        RestPose modelRest, headRest, armLRest, armRRest, tailRest;
        bool restCaptured;
        float actionTime, actionDuration, idleTime, walkTime;
        int lastCombo;

        public PandaAction CurrentAction { get; private set; } = PandaAction.Idle;

        /// <summary>0 = facing the player, 1 = back fully turned (mid butt-shake).</summary>
        public float FacingAway { get; private set; }

        /// <summary>Waddles while true (set by <see cref="PandaWalker"/> while it walks or hops).</summary>
        public bool Walking { get; set; }

        /// <summary>Holds both arms over its head while true (carrying the board).</summary>
        public bool Carrying { get; set; }

        void Awake() => CaptureRest();

        void OnEnable()
        {
            score.Scored += OnScored;
            score.StrayPressed += OnStrayPressed;
            score.RunReset += OnRunReset;
        }

        void OnDisable()
        {
            score.Scored -= OnScored;
            score.StrayPressed -= OnStrayPressed;
            score.RunReset -= OnRunReset;
        }

        /// <summary>Turns round and shakes for <paramref name="seconds"/>, turning back by the end.</summary>
        public void PlayButtShake(float seconds) => Begin(PandaAction.ButtShake, Mathf.Max(seconds, turnTime * 2f));

        public void PlayTaunt() => Begin(PandaAction.Taunt, tauntDuration);

        /// <summary>Paw to mouth, "shhh", for <paramref name="seconds"/>.</summary>
        public void PlayShush(float seconds) => Begin(PandaAction.Shush, Mathf.Max(seconds, 0.4f));

        void Begin(PandaAction action, float duration)
        {
            CurrentAction = action;
            actionTime = 0f;
            actionDuration = duration;
        }

        void OnScored(JudgeResult result)
        {
            if (result.Judgement == Judgement.Miss && tauntOnComboBreak > 0 && lastCombo >= tauntOnComboBreak &&
                CurrentAction == PandaAction.Idle)
                PlayTaunt();
            lastCombo = score.Stats.Combo;
        }

        void OnStrayPressed(int lane, int brokenCombo)
        {
            if (tauntOnComboBreak > 0 && brokenCombo >= tauntOnComboBreak && CurrentAction == PandaAction.Idle)
                PlayTaunt();
            lastCombo = 0;
        }

        void OnRunReset() => lastCombo = 0;

        void LateUpdate() => Advance(Time.deltaTime);

        /// <summary>Advances the animation by <paramref name="deltaTime"/> and poses the rig. Public for previews.</summary>
        public void Advance(float deltaTime)
        {
            CaptureRest();
            idleTime += deltaTime;
            walkTime = Walking ? walkTime + deltaTime : 0f;
            if (CurrentAction != PandaAction.Idle)
            {
                actionTime += deltaTime;
                if (actionTime >= actionDuration) CurrentAction = PandaAction.Idle;
            }
            Pose();
        }

        void Pose()
        {
            // Beat phase in [0, 2): follows the song during a run, so the bob lands on the beat.
            var chart = song.Chart;
            double beatsPerSecond = chart.Bpm / 60.0;
            double beats = clock.IsRunning ? (clock.SongTime - chart.OffsetSeconds) * beatsPerSecond : idleTime * beatsPerSecond;
            float phase = (float)(beats - 2.0 * Math.Floor(beats / 2.0));
            float bounce = Mathf.Abs(Mathf.Sin(Mathf.PI * phase)); // 0 on each beat (down), 1 between
            float sway = Mathf.Sin(Mathf.PI * phase);              // leans one way for a beat, then the other
            float squash = 1f - bounce;

            var modelOffset = Vector3.up * (bobHeight * bounce);
            var modelScale = new Vector3(1f + 0.03f * squash, 1f - 0.05f * squash, 1f + 0.03f * squash);
            float modelYaw = 0f, modelRoll = 0f;
            float headPitch = 0f, headYaw = 0f, headRoll = headSway * sway;
            float armLRoll = 8f * sway, armRRoll = 8f * sway;
            float armRPitch = 0f;
            float tailScale = 1f;
            FacingAway = 0f;

            const float TwoPi = Mathf.PI * 2f;
            switch (CurrentAction)
            {
                case PandaAction.ButtShake:
                {
                    float turned = Smooth(actionTime / turnTime) * Smooth((actionDuration - actionTime) / turnTime);
                    float wiggle = Mathf.Sin(TwoPi * shakesPerSecond * actionTime) * turned;
                    FacingAway = turned;
                    modelYaw = 180f * turned;
                    modelRoll = shakeAngle * wiggle;
                    modelOffset += new Vector3(0.18f * wiggle, 0.1f * Mathf.Abs(wiggle), 0f);
                    armLRoll += -130f * turned + 15f * wiggle; // arms up in the air, waving
                    armRRoll += 130f * turned + 15f * wiggle;
                    headYaw = 70f * turned;                     // peeks back over its shoulder
                    tailScale = 1f + 0.35f * Mathf.Abs(wiggle);
                    break;
                }
                case PandaAction.Taunt:
                {
                    float amount = Smooth(actionTime / 0.15f) * Smooth((actionDuration - actionTime) / 0.15f);
                    float flap = Mathf.Sin(TwoPi * 3f * actionTime);
                    armLRoll += -(70f + 35f * flap) * amount;  // arms flap alternately
                    armRRoll += (70f - 35f * flap) * amount;
                    headPitch = 15f * amount;                  // head thrown back, laughing
                    headRoll += 10f * Mathf.Sin(TwoPi * 6f * actionTime) * amount;
                    modelOffset += Vector3.up * (0.18f * Mathf.Abs(Mathf.Sin(TwoPi * 2.5f * actionTime)) * amount);
                    break;
                }
                case PandaAction.Shush:
                {
                    float amount = Smooth(actionTime / 0.2f) * Smooth((actionDuration - actionTime) / 0.2f);
                    armRPitch = 140f * amount;                 // right paw swings up in front of its mouth
                    armRRoll += -60f * amount;
                    headPitch = -8f * amount;                  // leans in, conspiratorially
                    headRoll = Mathf.Lerp(headRoll, 9f * Mathf.Sin(TwoPi * 1.5f * actionTime), amount);
                    modelOffset += Vector3.forward * (-0.12f * amount);
                    break;
                }
            }

            if (Walking)
            {
                // Each step rocks the body onto one foot and bounces it up.
                float step = Mathf.PI * stepsPerSecond * walkTime;
                modelRoll += waddleAngle * Mathf.Sin(step);
                modelOffset += Vector3.up * (stepBounce * Mathf.Abs(Mathf.Sin(step)));
                if (!Carrying)
                {
                    armLRoll += 25f * Mathf.Sin(step); // arms swing with the steps
                    armRRoll += 25f * Mathf.Sin(step);
                }
            }
            float armStretch = 1f;
            if (Carrying)
            {
                armLRoll = -150f + 4f * sway; // both arms up in a V, stretched to reach the board
                armRRoll = 150f + 4f * sway;
                armStretch = 1.45f;
            }

            model.localPosition = modelRest.Position + modelOffset;
            model.localRotation = modelRest.Rotation * Quaternion.Euler(0f, modelYaw, modelRoll);
            model.localScale = Vector3.Scale(modelRest.Scale, modelScale);
            head.localRotation = headRest.Rotation * Quaternion.Euler(headPitch, headYaw, headRoll);
            armL.localRotation = armLRest.Rotation * Quaternion.Euler(0f, 0f, armLRoll);
            armR.localRotation = armRRest.Rotation * Quaternion.Euler(armRPitch, 0f, armRRoll);
            armL.localScale = Vector3.Scale(armLRest.Scale, new Vector3(1f, armStretch, 1f));
            armR.localScale = Vector3.Scale(armRRest.Scale, new Vector3(1f, armStretch, 1f));
            tail.localScale = tailRest.Scale * tailScale;
        }

        void CaptureRest()
        {
            if (restCaptured) return;
            modelRest = new RestPose(model);
            headRest = new RestPose(head);
            armLRest = new RestPose(armL);
            armRRest = new RestPose(armR);
            tailRest = new RestPose(tail);
            restCaptured = true;
        }

        static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }
    }
}
