using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using static Pandamonium.EditorTools.BuildKit;

namespace Pandamonium.EditorTools
{
    public static partial class PandamoniumSceneBuilder
    {
        static readonly Vector2 Centre = new(0.5f, 0.5f);
        static readonly Vector2 TopCentre = new(0.5f, 1f);
        static readonly Vector2 TopRight = new(1f, 1f);
        static readonly Vector2 TopLeft = new(0f, 1f);
        // UI blends in linear colour space, so tints read lighter than their alpha suggests.
        static readonly Color JungleShade = new(0.06f, 0.12f, 0.05f, 0.35f);
        static readonly Color CardShade = new(0.04f, 0.08f, 0.03f, 0.88f);

        static Sprite uiSprite, backgroundSprite, knobSprite;
        static Material outlinedText;

        static void BuildUi(GameFlowController flow, RhythmClock clock, InputController input, UiAudio uiAudio,
            InputActionAsset controls, ScoreManager score, SabotageManager sabotage, HitJudge judge)
        {
            uiSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            backgroundSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd");
            knobSprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            outlinedText = OutlinedTextMaterial(Ink, 0.26f);

            var canvasGo = new GameObject("UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            string pauseKey = controls.FindAction("Gameplay/Pause", true).GetBindingDisplayString();
            string restartKey = controls.FindAction("Gameplay/Restart", true).GetBindingDisplayString();
            var laneKeys = new string[InputController.LaneCount];
            for (int i = 0; i < laneKeys.Length; i++)
                laneKeys[i] = controls.FindAction($"Gameplay/Lane{i}", true).GetBindingDisplayString();

            // ---- Start screen: a menu card on the left, the panda left visible in the middle ----
            var start = Panel("StartPanel", canvasGo.transform, JungleShade);
            const float col = -540f; // menu column centre
            Card(start, "Card", Centre, new Vector2(col, 0f), new Vector2(780f, 960f));
            var title = Label(start, "Title", "PANDA-MONIUM", 100f, Cream, new Vector2(col, 375f), new Vector2(720f, 130f), bold: true);
            title.enableAutoSizing = true; // fit the column whatever the font
            title.fontSizeMin = 60f;
            title.fontSizeMax = 100f;
            Label(start, "Tagline", "The panda is NOT on your side.", 38f, Sunflower, new Vector2(col, 290f), new Vector2(720f, 60f));
            var play = MakeButton(start, "PlayButton", "Play", new Vector2(col, 170f), new Vector2(440f, 100f), Sunflower, 48f);
            var quit = MakeButton(start, "QuitButton", "Quit", new Vector2(col, 60f), new Vector2(440f, 76f), Cream, 36f);
            Label(start, "VolumeLabel", "Volume", 30f, Cream, new Vector2(col, -35f), new Vector2(440f, 40f));
            VolumeSlider(start, "VolumeSlider", new Vector2(col, -78f), uiAudio);
            AudioSabotageToggle(start, new Vector2(col, -138f), uiAudio);
            var timingButton = MakeButton(start, "TimingButton", "Timing: Normal", new Vector2(col, -204f), new Vector2(440f, 58f), Cream, 28f);
            var timingToggle = timingButton.gameObject.AddComponent<TimingButton>();
            Set(timingToggle, "button", timingButton);
            Set(timingToggle, "label", timingButton.GetComponentInChildren<TextMeshProUGUI>());
            Set(timingToggle, "uiAudio", uiAudio);
            Label(start, "ControlsHeading", "Controls", 32f, Sunflower, new Vector2(col, -272f), new Vector2(700f, 44f), bold: true);
            var controlsLabel = Label(start, "Controls", InputController.FormatControls(laneKeys, pauseKey, restartKey),
                28f, Cream, new Vector2(col, -365f), new Vector2(700f, 150f));

            // ---- HUD (visible while playing and behind the pause overlay) ----
            var hud = Panel("HudPanel", canvasGo.transform, Color.clear);
            var bar = Box(hud, "ProgressBar", new Color(0f, 0f, 0f, 0.45f), TopCentre, new Vector2(0f, -46f), new Vector2(760f, 18f));
            var fill = Box(bar, "Fill", Sunflower, Vector2.zero, Vector2.zero, Vector2.zero);
            var fillRect = fill.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = new Vector2(0f, 1f); // HudUI drives anchorMax.x with song progress
            fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
            var timeLabel = Label(hud, "Time", "0:00 / 0:30", 30f, Ink, new Vector2(520f, -46f), new Vector2(200f, 40f), anchor: TopCentre);
            timeLabel.alignment = TextAlignmentOptions.Left;
            var hudPause = MakeButton(hud, "PauseButton", $"Pause ({pauseKey})", new Vector2(-170f, -52f), new Vector2(290f, 66f),
                Cream, 30f, TopRight);
            // Score card, top left.
            var scoreCard = Card(hud, "ScoreCard", TopLeft, new Vector2(220f, -100f), new Vector2(360f, 150f));
            Label(scoreCard, "Caption", "SCORE", 26f, Sunflower, new Vector2(0f, 44f), new Vector2(320f, 36f), bold: true);
            var scoreValue = Label(scoreCard, "Score", "0", 56f, Cream, new Vector2(0f, 2f), new Vector2(320f, 64f), bold: true);
            var accuracyValue = Label(scoreCard, "Accuracy", "Accuracy 100.0%", 28f, Cream, new Vector2(0f, -46f),
                new Vector2(320f, 36f));

            // Judgement pop and combo, over the far end of the highway: between the panda (who must
            // stay visible for his telegraphs) and the stretch where notes are about to be hit.
            var judgement = Label(hud, "Judgement", "", 76f, Cream, new Vector2(0f, 112f), new Vector2(1000f, 100f), bold: true);
            judgement.fontSharedMaterial = outlinedText;
            var combo = Label(hud, "Combo", "", 52f, Cream, new Vector2(0f, 44f), new Vector2(700f, 70f), bold: true);
            combo.fontSharedMaterial = outlinedText;

            var feedback = hud.AddComponent<FeedbackUI>();
            Set(feedback, "score", score);
            Set(feedback, "judgementLabel", judgement);
            Set(feedback, "comboLabel", combo);
            Set(feedback, "scoreLabel", scoreValue);
            Set(feedback, "accuracyLabel", accuracyValue);

            // Sabotage banner, under the progress bar and above the panda.
            var banner = Card(hud, "SabotageBanner", TopCentre, new Vector2(0f, -122f), new Vector2(640f, 92f));
            var bannerTitle = Label(banner, "Title", "", 36f, Cream, new Vector2(0f, 16f), new Vector2(600f, 46f), bold: true);
            var bannerHint = Label(banner, "Hint", "", 24f, Cream, new Vector2(0f, -18f), new Vector2(600f, 32f));
            var timerBack = Box(banner, "Timer", new Color(1f, 1f, 1f, 0.15f), Centre, new Vector2(0f, -40f), new Vector2(600f, 6f));
            var timerFill = Box(timerBack, "Fill", Cream, Vector2.zero, Vector2.zero, Vector2.zero).GetComponent<RectTransform>();
            timerFill.anchorMin = Vector2.zero;
            timerFill.anchorMax = Vector2.one; // SabotageHud drives anchorMax.x with the timer
            timerFill.offsetMin = timerFill.offsetMax = Vector2.zero;
            banner.SetActive(false);

            var sabotageHud = hud.AddComponent<SabotageHud>();
            Set(sabotageHud, "sabotage", sabotage);
            Set(sabotageHud, "banner", banner);
            Set(sabotageHud, "titleLabel", bannerTitle);
            Set(sabotageHud, "hintLabel", bannerHint);
            Set(sabotageHud, "timerFill", timerFill);

            var hudUi = hud.AddComponent<HudUI>();
            Set(hudUi, "clock", clock);
            Set(hudUi, "progressFill", fillRect);
            Set(hudUi, "timeLabel", timeLabel);

            // ---- Pause screen ----
            var pause = Panel("PausePanel", canvasGo.transform, new Color(0f, 0f, 0f, 0.75f));
            Label(pause, "Heading", "Paused", 100f, Cream, new Vector2(0f, 230f), new Vector2(900f, 130f), bold: true);
            var resume = MakeButton(pause, "ResumeButton", $"Resume ({pauseKey})", new Vector2(0f, 90f), new Vector2(440f, 90f), Sunflower, 42f);
            var pauseRestart = MakeButton(pause, "RestartButton", $"Restart ({restartKey})", new Vector2(0f, -15f), new Vector2(440f, 76f), Cream, 36f);
            var pauseMenu = MakeButton(pause, "MenuButton", "Main menu", new Vector2(0f, -110f), new Vector2(440f, 76f), Cream, 36f);
            Label(pause, "VolumeLabel", "Volume", 30f, Cream, new Vector2(0f, -205f), new Vector2(440f, 40f));
            VolumeSlider(pause, "VolumeSlider", new Vector2(0f, -247f), uiAudio);
            AudioSabotageToggle(pause, new Vector2(0f, -315f), uiAudio);

            // ---- Results screen: grade badge on the left, stats on the right, buttons below ----
            var results = Panel("ResultsPanel", canvasGo.transform, new Color(0f, 0f, 0f, 0.55f));
            Card(results, "Card", Centre, new Vector2(0f, 0f), new Vector2(1200f, 860f));
            Label(results, "Heading", "You survived the panda!", 76f, Cream, new Vector2(0f, 330f), new Vector2(1120f, 110f), bold: true);

            var badge = Box(results, "GradeBadge", Sunflower, Centre, new Vector2(-300f, 70f), new Vector2(300f, 300f));
            badge.GetComponent<Image>().sprite = uiSprite;
            badge.GetComponent<Image>().type = Image.Type.Sliced;
            var grade = Label(badge, "Grade", "S", 230f, Ink, Vector2.zero, new Vector2(300f, 300f), bold: true);
            Label(results, "GradeCaption", "Grade", 32f, Cream, new Vector2(-300f, -120f), new Vector2(300f, 44f));

            var scoreResult = StatRow(results, "Score", 180f, 64f);
            var accuracyResult = StatRow(results, "Accuracy", 92f, 50f);
            var maxComboResult = StatRow(results, "Max combo", 10f, 50f);
            var breakdown = Label(results, "Breakdown", "", 30f, Cream, new Vector2(210f, -72f), new Vector2(620f, 44f));
            var timing = Label(results, "Timing", "", 26f, new Color(Cream.r, Cream.g, Cream.b, 0.75f),
                new Vector2(210f, -118f), new Vector2(620f, 40f));

            var retry = MakeButton(results, "RetryButton", $"Retry ({restartKey})", new Vector2(-230f, -290f), new Vector2(420f, 90f), Sunflower, 42f);
            var resultsMenu = MakeButton(results, "MenuButton", "Main menu", new Vector2(230f, -290f), new Vector2(420f, 90f), Cream, 40f);

            // The saved scene opens on the start screen; ScreenUI keeps panels in sync at runtime.
            hud.SetActive(false);
            pause.SetActive(false);
            results.SetActive(false);

            var screens = canvasGo.AddComponent<ScreenUI>();
            Set(screens, "flow", flow);
            Set(screens, "input", input);
            Set(screens, "uiAudio", uiAudio);
            Set(screens, "startPanel", start);
            Set(screens, "hudPanel", hud);
            Set(screens, "pausePanel", pause);
            Set(screens, "resultsPanel", results);
            Set(screens, "playButton", play);
            Set(screens, "quitButton", quit);
            Set(screens, "controlsLabel", controlsLabel);
            Set(screens, "hudPauseButton", hudPause);
            Set(screens, "resumeButton", resume);
            Set(screens, "pauseRestartButton", pauseRestart);
            Set(screens, "pauseMenuButton", pauseMenu);
            Set(screens, "retryButton", retry);
            Set(screens, "resultsMenuButton", resultsMenu);

            var resultsUi = canvasGo.AddComponent<ResultsUI>();
            Set(resultsUi, "flow", flow);
            Set(resultsUi, "score", score);
            Set(resultsUi, "judge", judge);
            Set(resultsUi, "gradeLabel", grade);
            Set(resultsUi, "scoreLabel", scoreResult);
            Set(resultsUi, "accuracyLabel", accuracyResult);
            Set(resultsUi, "maxComboLabel", maxComboResult);
            Set(resultsUi, "breakdownLabel", breakdown);
            Set(resultsUi, "timingLabel", timing);
        }

        /// <summary>Full-screen panel. A clear colour gets no Image so it never blocks clicks.</summary>
        static GameObject Panel(string name, Transform parent, Color shade)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            if (shade.a > 0f) go.AddComponent<Image>().color = shade;
            return go;
        }

        /// <summary>A dark rounded card that keeps text readable over the 3D scene.</summary>
        static GameObject Card(GameObject parent, string name, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var card = Box(parent, name, CardShade, anchor, position, size);
            var image = card.GetComponent<Image>();
            image.sprite = uiSprite;
            image.type = Image.Type.Sliced;
            return card;
        }

        /// <summary>A results row: caption on the left of the stats column, value on the right.</summary>
        static TextMeshProUGUI StatRow(GameObject parent, string caption, float y, float valueSize)
        {
            var label = Label(parent, caption.Replace(" ", "") + "Caption", caption, 36f, Cream, new Vector2(70f, y),
                new Vector2(300f, 70f));
            label.alignment = TextAlignmentOptions.Left;
            var value = Label(parent, caption.Replace(" ", ""), "", valueSize, Sunflower, new Vector2(300f, y),
                new Vector2(400f, 80f), bold: true);
            value.alignment = TextAlignmentOptions.Right;
            return value;
        }

        static GameObject Box(GameObject parent, string name, Color color, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent.transform, false);
            Place(go, anchor, position, size);
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return go;
        }

        static TextMeshProUGUI Label(GameObject parent, string name, string text, float size, Color color,
            Vector2 position, Vector2 box, bool bold = false, Vector2? anchor = null)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent.transform, false);
            Place(go, anchor ?? Centre, position, box);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.font = TMP_Settings.defaultFontAsset;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.textWrappingMode = TextWrappingModes.Normal;
            tmp.raycastTarget = false;
            return tmp;
        }

        static Button MakeButton(GameObject parent, string name, string caption, Vector2 position, Vector2 size,
            Color fill, float fontSize, Vector2? anchor = null)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent.transform, false);
            Place(go, anchor ?? Centre, position, size);
            var image = go.GetComponent<Image>();
            image.sprite = uiSprite;
            image.type = Image.Type.Sliced;
            image.color = fill;

            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = new Color(0.9f, 0.9f, 0.9f);
            colors.selectedColor = new Color(0.85f, 0.85f, 0.85f); // keyboard focus is visibly darker
            colors.pressedColor = new Color(0.7f, 0.7f, 0.7f);
            button.colors = colors;

            var label = Label(go, "Label", caption, fontSize, Ink, Vector2.zero, size, bold: true);
            var rt = label.rectTransform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return button;
        }

        static void VolumeSlider(GameObject parent, string name, Vector2 position, UiAudio uiAudio)
        {
            var resources = new DefaultControls.Resources { standard = uiSprite, background = backgroundSprite, knob = knobSprite };
            var go = DefaultControls.CreateSlider(resources);
            go.name = name;
            go.transform.SetParent(parent.transform, false);
            Place(go, Centre, position, new Vector2(440f, 28f));
            go.transform.Find("Fill Area/Fill").GetComponent<Image>().color = Sunflower;

            var slider = go.GetComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 0.8f;

            var setting = go.AddComponent<VolumeSetting>();
            Set(setting, "slider", slider);
            Set(setting, "uiAudio", uiAudio);
        }

        /// <summary>The "Audio sabotage: Full / Reduced / Off" button.</summary>
        static void AudioSabotageToggle(GameObject parent, Vector2 position, UiAudio uiAudio)
        {
            var button = MakeButton(parent, "AudioSabotageButton", "Audio sabotage: Full", position,
                new Vector2(440f, 58f), Cream, 28f);
            var toggle = button.gameObject.AddComponent<AudioSabotageButton>();
            Set(toggle, "button", button);
            Set(toggle, "label", button.GetComponentInChildren<TextMeshProUGUI>());
            Set(toggle, "uiAudio", uiAudio);
        }

        static void Place(GameObject go, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = Centre;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
        }
    }
}
