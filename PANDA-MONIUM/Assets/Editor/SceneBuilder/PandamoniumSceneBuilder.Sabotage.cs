using UnityEditor;
using UnityEngine;
using static Pandamonium.EditorTools.BuildKit;

namespace Pandamonium.EditorTools
{
    public static partial class PandamoniumSceneBuilder
    {
        enum Sabotage { LaneShift, CoverUp, Muffle }

        /// <summary>
        /// The level's sabotage schedule (song seconds), written for JungleGroove's chart:
        ///   1. Lane shift, swap pairs: warning from 8.2 s (verse), lanes move in the 10-11 s gap,
        ///      back in the 18-19 s gap.
        ///   2. Cover-up on S: the panda sets off at 19.7 s, walks round the fence in the quiet
        ///      stretch and flings the board just before the chorus (23.5 s); it flies home at 28 s.
        ///   3. Cover-up on D, mid-chorus: sets off at 30.6 s, board lands at 33.75 s, gone by 39 s.
        ///   4. Lane shift, mirror: warning from 40.2 s, lanes move in the 42-43 s gap, back in the
        ///      60-61 s gap.
        ///   5. Muffle: the panda shushes from 61.7 s, the music is muffled through most of the finale
        ///      (64 s) and clears at 70 s, so the last chords ring out normally.
        /// Each lane move sits in one of the chart's one-second gaps between notes (the planner checks
        /// this at run time and in tests).
        /// The cover-up's 2 s cooldown is what lets it come back for the second half of the chorus.
        /// </summary>
        static readonly (Sabotage effect, int variant, float telegraphAt, float activateAt, float recoverAt)[] SabotageSchedule =
        {
            (Sabotage.LaneShift, (int)LaneShiftPattern.SwapPairs, 8.2f, 10.22f, 18.22f),
            (Sabotage.CoverUp, 1, 19.7f, 23.5f, 28.0f),
            (Sabotage.CoverUp, 2, 30.6f, 33.75f, 38.4f),
            (Sabotage.LaneShift, (int)LaneShiftPattern.Mirror, 40.2f, 42.22f, 60.22f),
            (Sabotage.Muffle, 0, 61.7f, 64.0f, 70.0f),
        };

        const float CoverUpCooldown = 2f;

        static SabotageManager BuildSabotage(Transform systems, Transform world, RhythmClock clock, LevelSong song,
            LaneController lanes, PandaAnimatorController panda, AudioSource music, AudioLowPassFilter muffleFilter,
            AudioClip shush, SfxPlayer sfx)
        {
            var go = Group("Sabotage", systems);
            var manager = go.AddComponent<SabotageManager>();

            var laneShift = Group("LaneShift", go.transform).AddComponent<LaneShiftEffect>();
            Set(laneShift, "lanes", lanes);
            Set(laneShift, "panda", panda);
            Set(laneShift, "sfx", sfx);

            var coverUp = BuildCoverUp(go.transform, world, clock, lanes, panda, sfx);

            var muffleGo = Group("Muffle", go.transform);
            var cueSource = muffleGo.AddComponent<AudioSource>();
            cueSource.playOnAwake = false;
            cueSource.spatialBlend = 0f;
            var muffle = muffleGo.AddComponent<AudioSabotageEffect>();
            Set(muffle, "clock", clock);
            Set(muffle, "music", music);
            Set(muffle, "muffle", muffleFilter);
            Set(muffle, "panda", panda);
            Set(muffle, "cueSource", cueSource);
            Set(muffle, "shushCue", shush);

            Set(manager, "clock", clock);
            Set(manager, "song", song);
            SetArray(manager, "effects", new Object[] { laneShift, coverUp, muffle });

            var so = new SerializedObject(manager);
            var schedule = so.FindProperty("schedule");
            schedule.arraySize = SabotageSchedule.Length;
            for (int i = 0; i < SabotageSchedule.Length; i++)
            {
                var (effect, variant, telegraphAt, activateAt, recoverAt) = SabotageSchedule[i];
                var entry = schedule.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("effect").objectReferenceValue = effect switch
                {
                    Sabotage.LaneShift => laneShift,
                    Sabotage.CoverUp => coverUp,
                    _ => muffle
                };
                entry.FindPropertyRelative("telegraphAt").floatValue = telegraphAt;
                entry.FindPropertyRelative("activateAt").floatValue = activateAt;
                entry.FindPropertyRelative("recoverAt").floatValue = recoverAt;
                entry.FindPropertyRelative("variant").intValue = variant;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            return manager;
        }

        /// <summary>The wooden board, its resting place on the stump, and the Cover-Up effect.</summary>
        static PromptCoverEffect BuildCoverUp(Transform sabotage, Transform world, RhythmClock clock,
            LaneController lanes, PandaAnimatorController panda, SfxPlayer sfx)
        {
            var root = Group("CoverUp", world).transform;

            // Resting on the stump beside the panda, propped up so it's visible from the camera.
            var rest = Group("BoardRest", root, StagePosition + new Vector3(1.75f, 1.1f, -0.9f)).transform;
            rest.rotation = Quaternion.Euler(-75f, -15f, 0f);

            // Three planks held by two battens, with a few nails. A little smaller than a keycap's top
            // (0.95 x 0.82): it hides the letter but leaves a rim of the keycap's colour showing, and
            // the receptor and hit line stay in view.
            var board = Group("WoodenBoard", root).transform;
            board.SetPositionAndRotation(rest.position, rest.rotation);
            var plankA = Mat("BoardPlankA", Hex("#C8935A"));
            var plankB = Mat("BoardPlankB", Hex("#B47E48"));
            var batten = Mat("BoardBatten", Hex("#8A5A33"));
            var nail = Mat("BoardNail", Hex("#5B5B5B"), 0.5f);
            for (int i = 0; i < 3; i++)
                Shape($"Plank{i}", Cube, i == 1 ? plankB : plankA, board, new Vector3(0f, 0f, (i - 1) * 0.245f),
                    new Vector3(0.84f, 0.07f, 0.23f), new Vector3(0f, (i - 1) * 1.5f, 0f));
            for (int side = -1; side <= 1; side += 2)
            {
                Shape(side < 0 ? "BattenL" : "BattenR", Cube, batten, board, new Vector3(0.28f * side, 0.055f, 0f),
                    new Vector3(0.12f, 0.05f, 0.74f));
                for (int n = -1; n <= 1; n++)
                    Shape($"Nail{(side < 0 ? "L" : "R")}{n + 1}", Cube, nail, board,
                        new Vector3(0.28f * side, 0.085f, n * 0.245f), Vector3.one * 0.035f);
            }

            var effect = Group("CoverUp", sabotage).AddComponent<PromptCoverEffect>();
            var walker = panda.GetComponent<PandaWalker>();
            var paths = world.Find("PandaPaths");
            Set(effect, "clock", clock);
            Set(effect, "lanes", lanes);
            Set(effect, "panda", panda);
            Set(effect, "walker", walker);
            Set(effect, "sfx", sfx);
            Set(effect, "dust", BuildBoardDust(root));
            Set(effect, "board", board);
            Set(effect, "boardRest", rest);
            Set(effect, "carryPoint", panda.transform.Find("Model/CarryPoint"));
            Set(effect, "throwSpotLeft", paths.Find("ThrowSpotLeft"));
            Set(effect, "throwSpotRight", paths.Find("ThrowSpotRight"));

            var so = new SerializedObject(effect);
            so.FindProperty("cooldown").floatValue = CoverUpCooldown;
            so.ApplyModifiedPropertiesWithoutUndo();
            return effect;
        }

        /// <summary>A puff of tan dust (world space) that PromptCoverEffect moves to the board as it lands.</summary>
        static ParticleSystem BuildBoardDust(Transform parent)
        {
            var system = BuildHitBurst(parent, Hex("#D9C29A"), ParticleMat("BoardDust"));
            system.gameObject.name = "BoardDust";
            var main = system.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.2f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.75f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
            main.gravityModifier = 0.4f;
            var shape = system.shape;
            shape.angle = 80f;
            shape.radius = 0.45f;
            return system;
        }
    }
}
