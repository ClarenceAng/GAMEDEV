using UnityEngine;
using UnityEngine.UI;

namespace Pandamonium
{
    /// <summary>
    /// Master volume slider. Drives AudioListener.volume (every sound in the game) and remembers
    /// the value between sessions. Several sliders can exist (start and pause screens); each one
    /// reads the current volume when it is shown, so they always agree.
    /// </summary>
    public class VolumeSetting : MonoBehaviour
    {
        public const string PrefsKey = "pandamonium.masterVolume";
        const float DefaultVolume = 0.8f;
        const float PreviewInterval = 0.08f;

        [SerializeField] Slider slider;
        [SerializeField] UiAudio uiAudio;

        float lastPreviewTime = -1f;

        /// <summary>Applies the saved volume before any sound can play.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void ApplySavedVolume()
        {
            AudioListener.volume = PlayerPrefs.GetFloat(PrefsKey, DefaultVolume);
        }

        void OnEnable()
        {
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.SetValueWithoutNotify(AudioListener.volume);
            slider.onValueChanged.AddListener(OnValueChanged);
        }

        void OnDisable()
        {
            slider.onValueChanged.RemoveListener(OnValueChanged);
            PlayerPrefs.Save();
        }

        void OnValueChanged(float value)
        {
            AudioListener.volume = value;
            PlayerPrefs.SetFloat(PrefsKey, value);

            // Tick while dragging so the player can hear the new level. Unscaled: works when paused.
            if (Time.unscaledTime - lastPreviewTime >= PreviewInterval)
            {
                lastPreviewTime = Time.unscaledTime;
                uiAudio.PlayClick();
            }
        }
    }
}
