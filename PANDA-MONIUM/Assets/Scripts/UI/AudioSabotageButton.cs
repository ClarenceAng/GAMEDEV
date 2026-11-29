using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Pandamonium
{
    /// <summary>
    /// "Audio sabotage: Full / Reduced / Off" button (start and pause screens). Each click moves to
    /// the next level; every such button shows the current level, so they always agree. A change
    /// made from the pause screen applies to a muffle already in progress.
    /// </summary>
    public class AudioSabotageButton : MonoBehaviour
    {
        [SerializeField] Button button;
        [SerializeField] TMP_Text label;
        [SerializeField] UiAudio uiAudio;

        void OnEnable()
        {
            button.onClick.AddListener(OnClick);
            AudioSabotageSetting.Changed += Show;
            Show(AudioSabotageSetting.Level);
        }

        void OnDisable()
        {
            button.onClick.RemoveListener(OnClick);
            AudioSabotageSetting.Changed -= Show;
        }

        void OnClick()
        {
            AudioSabotageSetting.Level = AudioSabotageSetting.Next(AudioSabotageSetting.Level);
            uiAudio.PlayClick();
        }

        void Show(AudioSabotageLevel level) => label.text = "Audio sabotage: " + AudioSabotageSetting.Describe(level);
    }
}
