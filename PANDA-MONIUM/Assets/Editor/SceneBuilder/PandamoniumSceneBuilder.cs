using System;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static Pandamonium.EditorTools.BuildKit;

namespace Pandamonium.EditorTools
{
    /// <summary>
    /// Generates Assets/Scenes/Pandamonium.unity entirely from code, with every cross-object
    /// reference assigned as a serialized field (visible in the Inspector).
    ///
    /// Until the scene is frozen in Phase 7, THIS FILE is the source of truth for the scene:
    /// change the builder, not the scene, because a rebuild overwrites the scene file.
    ///
    /// Run it from the menu (PANDA-MONIUM > Rebuild Scene) or headlessly:
    ///   Unity -batchmode -quit -projectPath . -executeMethod Pandamonium.EditorTools.PandamoniumSceneBuilder.BuildFromCommandLine
    /// </summary>
    public static partial class PandamoniumSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/Pandamonium.unity";
        const string ControlsPath = "Assets/Input/PandamoniumControls.inputactions";
        const string ClickPath = "Assets/Audio/Sfx/UiClick.wav";
        const string ShushPath = "Assets/Audio/Sfx/PandaShush.wav";
        const string SfxFolder = "Assets/Audio/Sfx/";
        const string SongPath = "Assets/Audio/Music/JungleGroove.wav";
        const string ChartPath = "Assets/Charts/JungleGroove.json";
        const string NotePrefabPath = "Assets/Prefabs/Note.prefab";
        const string TmpSettingsPath = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        const string LightingPath = "Assets/Settings/PandamoniumLighting.lighting";

        // ---- Palette (flat colours only) ----
        static readonly Color Sky = Hex("#BDE7F2");
        static readonly Color Cream = Hex("#FFF6E0");
        static readonly Color Ink = Hex("#1E1E1E");
        static readonly Color Sunflower = Hex("#FFC93C");

        /// <summary>Lane colours, left to right at rest. A lane keeps its colour for the whole run.</summary>
        static readonly Color[] LaneColors =
        {
            Hex("#FF5A5F"), // Lane0 (A) coral
            Hex("#FFC93C"), // Lane1 (S) sunflower
            Hex("#3FA9F5"), // Lane2 (D) sky blue
            Hex("#B57BFF")  // Lane3 (F) violet
        };

        [MenuItem("PANDA-MONIUM/Rebuild Scene")]
        static void RebuildFromMenu()
        {
            if (!TmpEssentialsPresent())
            {
                UnityEditor.AssetPackage.Package.Import(TmpEssentialsPackage, interactive: false);
                EditorUtility.DisplayDialog("Importing TextMesh Pro resources",
                    "The scene needs TextMesh Pro's essential resources, which are importing now. " +
                    "Run PANDA-MONIUM > Rebuild Scene again once the import finishes.", "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog("Rebuild PANDA-MONIUM scene?",
                    $"This regenerates {ScenePath} from the builder code and overwrites any hand edits in it.",
                    "Rebuild", "Cancel"))
                return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Build();
            EditorSceneManager.OpenScene(ScenePath);
        }

        /// <summary>
        /// Batch step 1 (one-off): imports TextMesh Pro's essential resources (font, settings, shaders).
        /// Package import is asynchronous, so run this WITHOUT -quit: it exits by itself when the
        /// import completes, fails, or times out.
        /// </summary>
        public static void SetupFromCommandLine()
        {
            if (TmpEssentialsPresent())
            {
                EditorApplication.Exit(0);
                return;
            }

            AssetDatabase.importPackageCompleted += _ =>
            {
                AssetDatabase.Refresh();
                bool ok = TmpEssentialsPresent();
                if (!ok) Debug.LogError("[PANDA-MONIUM] Import finished but TMP Settings is still missing.");
                EditorApplication.Exit(ok ? 0 : 1);
            };
            AssetDatabase.importPackageFailed += (_, error) =>
            {
                Debug.LogError("[PANDA-MONIUM] TMP import failed: " + error);
                EditorApplication.Exit(1);
            };
            double deadline = EditorApplication.timeSinceStartup + 300;
            EditorApplication.update += () =>
            {
                if (EditorApplication.timeSinceStartup < deadline) return;
                Debug.LogError("[PANDA-MONIUM] Timed out waiting for the TMP import.");
                EditorApplication.Exit(1);
            };
            UnityEditor.AssetPackage.Package.Import(TmpEssentialsPackage, interactive: false);
        }

        /// <summary>Batch step 2: builds and saves the scene.</summary>
        public static void BuildFromCommandLine() => RunBatch(() =>
        {
            if (!TmpEssentialsPresent())
                throw new InvalidOperationException("TMP Essential Resources missing: run SetupFromCommandLine first.");
            Build();
        });

        static void RunBatch(Action action)
        {
            try
            {
                action();
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        static bool TmpEssentialsPresent() => AssetDatabase.LoadAssetAtPath<TMP_Settings>(TmpSettingsPath) != null;

        // Unity resolves "Packages/<name>" to the package's real folder on disk.
        static string TmpEssentialsPackage =>
            Path.GetFullPath("Packages/com.unity.ugui") + "/Package Resources/TMP Essential Resources.unitypackage";

        public static void Build()
        {
            // Create the scene first: opening a new scene unloads assets nothing references yet,
            // so anything loaded before this point could be destroyed under us.
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            PrepareMeshes();
            var controls = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ControlsPath)
                ?? throw new InvalidOperationException("Missing " + ControlsPath);
            var click = AssetDatabase.LoadAssetAtPath<AudioClip>(ClickPath)
                ?? throw new InvalidOperationException("Missing " + ClickPath + " (run Tools/generate_audio.py)");
            var shush = AssetDatabase.LoadAssetAtPath<AudioClip>(ShushPath)
                ?? throw new InvalidOperationException("Missing " + ShushPath + " (run Tools/generate_audio.py)");
            var songClip = PrepareSongClip();
            var chartJson = AssetDatabase.LoadAssetAtPath<TextAsset>(ChartPath)
                ?? throw new InvalidOperationException("Missing " + ChartPath + " (run Tools/generate_audio.py)");
            RhythmChart.FromJson(chartJson.text, InputController.LaneCount); // fail the build on a broken chart
            var notePrefab = BuildNotePrefab();
            SetupLighting();

            // ---- Systems: no visuals, just the game's logic components ----
            var systems = Group("Systems", null).transform;

            var flowGo = Group("GameFlow", systems);
            var clock = flowGo.AddComponent<RhythmClock>();
            var flow = flowGo.AddComponent<GameFlowController>();

            var input = Group("Input", systems).AddComponent<InputController>();
            Set(input, "actions", controls);

            var audioGo = Group("UiAudio", systems);
            var uiSource = audioGo.AddComponent<AudioSource>();
            uiSource.playOnAwake = false;
            uiSource.spatialBlend = 0f;
            var uiAudio = audioGo.AddComponent<UiAudio>();
            Set(uiAudio, "source", uiSource);
            Set(uiAudio, "click", click);

            Set(flow, "clock", clock);
            Set(flow, "input", input);

            // The level's song: chart + clip, played through a dedicated 2D music source.
            var songGo = Group("Song", systems);
            var music = songGo.AddComponent<AudioSource>();
            music.playOnAwake = false;
            music.loop = false;
            music.spatialBlend = 0f;
            music.priority = 0; // never stolen by other sounds
            // The muffle sabotage's filter. Off (and wide open) except while that sabotage runs.
            var muffle = songGo.AddComponent<AudioLowPassFilter>();
            muffle.cutoffFrequency = 22000f;
            muffle.lowpassResonanceQ = 1f;
            muffle.enabled = false;
            var levelSong = songGo.AddComponent<LevelSong>();
            Set(levelSong, "song", songClip);
            Set(levelSong, "chartJson", chartJson);
            music.clip = songClip;
            Set(clock, "music", music);
            Set(clock, "song", levelSong);

            // ---- World: everything rendered in 3D ----
            var world = Group("World", null).transform;
            BuildCamera(world);
            BuildSun(world);
            BuildEnvironment(world);
            var lanes = BuildLanes(world, input, controls, clock);
            var panda = BuildPanda(world);

            // Judging and note movement (after the lanes exist: notes ride on them).
            var rhythmGo = Group("Rhythm", systems);
            var judge = rhythmGo.AddComponent<HitJudge>();
            Set(judge, "clock", clock);
            Set(judge, "input", input);
            Set(judge, "song", levelSong);
            var spawner = rhythmGo.AddComponent<NoteSpawner>();
            Set(spawner, "clock", clock);
            Set(spawner, "song", levelSong);
            Set(spawner, "lanes", lanes);
            Set(spawner, "judge", judge);
            Set(spawner, "notePrefab", notePrefab);

            // Score, combo and accuracy: fed only by the judge's verdicts.
            var score = Group("Score", systems).AddComponent<ScoreManager>();
            Set(score, "clock", clock);
            Set(score, "judge", judge);
            Set(score, "song", levelSong);

            BuildHitParticles(lanes, judge);

            // Hit/miss ticks and the panda's cues, on a source of their own (never muffled).
            var sfxGo = Group("Sfx", systems);
            var sfxSource = sfxGo.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.spatialBlend = 0f;
            sfxSource.priority = 32;
            var sfx = sfxGo.AddComponent<SfxPlayer>();
            Set(sfx, "judge", judge);
            Set(sfx, "source", sfxSource);
            foreach (var (field, file) in new[] { ("hitPerfect", "HitPerfect"), ("hitGood", "HitGood"), ("miss", "Miss"),
                         ("giggle", "PandaGiggle"), ("whoosh", "BoardWhoosh"), ("slap", "BoardSlap") })
                Set(sfx, field, AssetDatabase.LoadAssetAtPath<AudioClip>(SfxFolder + file + ".wav")
                    ?? throw new InvalidOperationException($"Missing {SfxFolder}{file}.wav (run Tools/generate_audio.py)"));

            Set(panda, "clock", clock);
            Set(panda, "song", levelSong);
            Set(panda, "score", score);
            Set(panda.GetComponent<PandaWalker>(), "clock", clock);

            // The panda's sabotage: schedule, fairness rules and effects.
            var sabotage = BuildSabotage(systems, world, clock, levelSong, lanes, panda, music, muffle, shush, sfx);

            // Last, once everything in the world exists: the NavMesh the panda walks on.
            BakeNavMesh(world);

            // ---- Screen-space UI ----
            BuildUi(flow, clock, input, uiAudio, controls, score, sabotage, judge);

            VerifyNoMissingReferences();
            EnsureFolder("Assets/Scenes");
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Could not save " + ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("[PANDA-MONIUM] Scene built: " + ScenePath);
        }

        /// <summary>
        /// Fails the build if any serialized object reference on the game's own components is empty,
        /// so a broken scene is never saved.
        /// </summary>
        static void VerifyNoMissingReferences()
        {
            var missing = new System.Collections.Generic.List<string>();
            foreach (var behaviour in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
            {
                if (behaviour.GetType().Namespace != "Pandamonium") continue;
                var prop = new SerializedObject(behaviour).GetIterator();
                while (prop.NextVisible(true))
                {
                    if (prop.propertyType == SerializedPropertyType.ObjectReference &&
                        prop.name != "m_Script" && prop.objectReferenceValue == null)
                        missing.Add($"{behaviour.name}/{behaviour.GetType().Name}.{prop.propertyPath}");
                }
            }
            if (missing.Count > 0)
                throw new InvalidOperationException("Unassigned scene references:\n  " + string.Join("\n  ", missing));
        }

        static void SetupLighting()
        {
            // One sun + flat three-colour ambient. No baking, no skybox, no post-processing.
            var settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(LightingPath);
            if (settings == null)
            {
                settings = new LightingSettings { name = "PandamoniumLighting" };
                AssetDatabase.CreateAsset(settings, LightingPath);
            }
            settings.bakedGI = false;
            settings.realtimeGI = false;
            EditorUtility.SetDirty(settings);
            Lightmapping.lightingSettings = settings;

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex("#D3EAF2");
            RenderSettings.ambientEquatorColor = Hex("#AFCBA6");
            RenderSettings.ambientGroundColor = Hex("#6F8A5C");
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Sky;
            RenderSettings.fogStartDistance = 40f;
            RenderSettings.fogEndDistance = 95f;
            DynamicGI.UpdateEnvironment();
        }

        static void BuildCamera(Transform parent)
        {
            // Behind and above the hit line, looking down the lanes towards the panda.
            var go = Group("Main Camera", parent);
            go.tag = "MainCamera";
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Sky;
            cam.fieldOfView = 52f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 150f;
            go.AddComponent<AudioListener>();
            go.transform.position = new Vector3(0f, 5.6f, -7.8f);
            go.transform.LookAt(new Vector3(0f, 0.6f, 7.5f));

            var data = cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
        }

        static void BuildSun(Transform parent)
        {
            var go = Group("Sun", parent);
            var sun = go.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = Hex("#FFF1D6");
            sun.intensity = 1.3f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.55f;
            go.transform.rotation = Quaternion.Euler(48f, -35f, 0f);
            RenderSettings.sun = sun;
        }
    }
}
