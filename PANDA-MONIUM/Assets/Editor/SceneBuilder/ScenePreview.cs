using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Pandamonium.EditorTools
{
    /// <summary>
    /// Development aid: renders the scene's main camera (with the UI) to PNG files without
    /// entering Play mode, so layout changes can be checked from the command line:
    ///   Unity -batchmode -projectPath . -executeMethod Pandamonium.EditorTools.ScenePreview.CaptureFromCommandLine -previewDir &lt;folder&gt;
    /// (no -nographics: rendering needs a graphics device). The default folder is Logs/Preview (not
    /// Temp: Unity empties Temp when it quits). The scene file is never saved; the stats, notes and
    /// particles shown are samples placed for the picture.
    /// </summary>
    public static class ScenePreview
    {
        const int Width = 1600, Height = 900;

        public static void CaptureFromCommandLine()
        {
            try
            {
                string dir = ArgValue("-previewDir") ?? "Logs/Preview";
                Directory.CreateDirectory(dir);
                EditorSceneManager.OpenScene(PandamoniumSceneBuilder.ScenePath, OpenSceneMode.Single);

                var screens = UnityEngine.Object.FindAnyObjectByType<ScreenUI>();
                // The first batch-mode render comes out with wrong colours (renderer warm-up), so
                // render once and throw it away.
                Capture(null, screens, screens.StartPanel);
                Capture(Path.Combine(dir, "preview_menu.png"), screens, screens.StartPanel);
                var stats = SampleStats();
                PlaceDemoNotes();
                PlayDemoBursts();
                var feedback = screens.HudPanel.GetComponent<FeedbackUI>();
                feedback.ShowStats(stats);
                feedback.ShowJudgement(new JudgeResult(new NoteData(0, 2, 0.0), Judgement.Good, 0.11)); // with a LATE hint
                Capture(Path.Combine(dir, "preview_play.png"), screens, screens.HudPanel);
                Capture(Path.Combine(dir, "preview_pause.png"), screens, screens.HudPanel, screens.PausePanel);
                screens.GetComponent<ResultsUI>().Show(stats);
                Capture(Path.Combine(dir, "preview_results.png"), screens, screens.ResultsPanel);

                // Lane shift: the warning (lanes still home), then the shifted lanes.
                var lanes = UnityEngine.Object.FindAnyObjectByType<LaneController>();
                var panda = UnityEngine.Object.FindAnyObjectByType<PandaAnimatorController>();
                var laneShift = UnityEngine.Object.FindAnyObjectByType<LaneShiftEffect>();
                var sabotageHud = screens.HudPanel.GetComponent<SabotageHud>();
                feedback.JudgementLabel.text = "";
                panda.PlayButtShake(2f);
                panda.Advance(0.93f); // mid-shake
                sabotageHud.Show(SabotagePhase.Telegraph, laneShift);
                Capture(Path.Combine(dir, "preview_telegraph.png"), screens, screens.HudPanel);

                lanes.SnapTo(LaneShiftEffect.Layout(LaneShiftPattern.Mirror));
                panda.PlayTaunt();
                panda.Advance(0.3f);
                sabotageHud.Show(SabotagePhase.Active, laneShift);
                Capture(Path.Combine(dir, "preview_shifted.png"), screens, screens.HudPanel);

                // Cover-up: the panda on its way round the right-hand fence with the board, then the
                // board down on D's keycap with the panda at its throwing spot.
                lanes.SnapHome();
                var coverUp = UnityEngine.Object.FindAnyObjectByType<PromptCoverEffect>();
                var pandaRoot = panda.transform;
                var stagePosition = pandaRoot.position;
                var carry = pandaRoot.Find("Model/CarryPoint");
                panda.PlayTaunt(); // finish the taunt pose before carrying
                panda.Advance(5f);
                panda.Carrying = true;
                panda.Walking = true;
                pandaRoot.SetPositionAndRotation(new Vector3(5.9f, 0f, 18.6f), Quaternion.LookRotation(-new Vector3(-0.2f, 0f, -1f)));
                panda.Advance(0.15f);
                coverUp.Board.SetPositionAndRotation(carry.position, carry.rotation);
                sabotageHud.Show(SabotagePhase.Telegraph, coverUp);
                Capture(Path.Combine(dir, "preview_coverwalk.png"), screens, screens.HudPanel);

                panda.Carrying = false;
                panda.Walking = false;
                var spot = coverUp.ThrowSpotFor(2).position;
                var keycap = lanes.GetLane(2).Keycap.position;
                pandaRoot.SetPositionAndRotation(spot, Quaternion.LookRotation(-new Vector3(keycap.x - spot.x, 0f, keycap.z - spot.z)));
                panda.PlayTaunt();
                panda.Advance(0.3f);
                var cover = coverUp.CoverPose(2);
                coverUp.Board.SetPositionAndRotation(cover.position, cover.rotation);
                lanes.GetLane(2).SetLabelCovered(true);
                sabotageHud.Show(SabotagePhase.Active, coverUp);
                Capture(Path.Combine(dir, "preview_cover.png"), screens, screens.HudPanel);

                // Muffle: the panda back on its stump, shushing (the warning).
                lanes.GetLane(2).SetLabelCovered(false);
                var boardRest = coverUp.Board.parent.Find("BoardRest");
                coverUp.Board.SetPositionAndRotation(boardRest.position, boardRest.rotation);
                pandaRoot.SetPositionAndRotation(stagePosition, Quaternion.identity);
                var muffle = UnityEngine.Object.FindAnyObjectByType<AudioSabotageEffect>();
                panda.Advance(5f);
                panda.PlayShush(2f);
                panda.Advance(0.6f);
                sabotageHud.Show(SabotagePhase.Telegraph, muffle);
                Capture(Path.Combine(dir, "preview_muffle.png"), screens, screens.HudPanel);
                Debug.Log("[PANDA-MONIUM] Preview written to " + Path.GetFullPath(dir));
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// Notes only exist at runtime, so for the gameplay preview drop a few note prefabs onto the
        /// lanes at fixed distances (as they would look mid-song). Never saved.
        /// </summary>
        static void PlaceDemoNotes()
        {
            var spawner = UnityEngine.Object.FindAnyObjectByType<NoteSpawner>();
            var lanes = UnityEngine.Object.FindAnyObjectByType<LaneController>();
            var prefab = (RhythmNote)new SerializedObject(spawner).FindProperty("notePrefab").objectReferenceValue;
            (int lane, float z)[] demo = { (0, 2.5f), (1, 5.5f), (2, 8.5f), (3, 11.5f), (1, 14.5f), (2, 17.5f), (0, 20f) };
            var block = new MaterialPropertyBlock();
            foreach (var (lane, z) in demo)
            {
                var view = lanes.GetLane(lane);
                var note = (RhythmNote)PrefabUtility.InstantiatePrefab(prefab);
                note.transform.SetParent(view.transform, false);
                note.transform.localPosition = new Vector3(0f, 0.19f, z);
                var body = note.GetComponentInChildren<MeshRenderer>();
                block.SetColor("_BaseColor", view.LaneColor);
                body.SetPropertyBlock(block);
            }
        }

        /// <summary>A plausible full run: mostly Perfects, some late Goods, a few Misses.</summary>
        static ScoreTracker SampleStats()
        {
            const int notes = 152;
            var stats = new ScoreTracker(new ScoreRules(), notes);
            for (int i = 0; i < notes; i++)
            {
                var note = new NoteData(i, i % 4, 4.0 + i * 0.45);
                stats.Add(i % 13 == 5 ? new JudgeResult(note, Judgement.Miss, 0.16)
                    : i % 6 == 0 ? new JudgeResult(note, Judgement.Good, 0.11)
                    : new JudgeResult(note, Judgement.Perfect, 0.012));
            }
            return stats;
        }

        /// <summary>Fires a Perfect burst on lane 1 and a Good burst on lane 2, caught mid-flight.</summary>
        static void PlayDemoBursts()
        {
            var particles = UnityEngine.Object.FindAnyObjectByType<ParticleFeedback>();
            particles.PlayHit(1, perfect: true);
            particles.PlayHit(2, perfect: false);
            for (int lane = 1; lane <= 2; lane++)
                particles.GetBurst(lane).Simulate(0.12f, withChildren: true, restart: false);
        }

        /// <summary>Renders with only the given panels visible. A null path renders without saving.</summary>
        static void Capture(string path, ScreenUI screens, params GameObject[] visiblePanels)
        {
            foreach (var panel in new[] { screens.StartPanel, screens.HudPanel, screens.PausePanel, screens.ResultsPanel })
                panel.SetActive(Array.IndexOf(visiblePanels, panel) >= 0);

            var cam = Camera.main;
            var canvas = screens.GetComponent<Canvas>();
            // Overlay canvases are not part of a camera render; draw the UI through the camera instead.
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1f;

            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.aspect = (float)Width / Height;
            Canvas.ForceUpdateCanvases();
            foreach (var text in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude))
                text.ForceMeshUpdate(true, true);

            cam.Render();

            var previous = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;
            cam.targetTexture = null;

            if (path != null) File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
        }

        static string ArgValue(string name)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
