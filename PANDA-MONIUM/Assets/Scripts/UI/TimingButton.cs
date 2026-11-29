using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Pandamonium
{
    /// <summary>"Timing: Normal / Relaxed" button on the start screen. Applies from the next run.</summary>
    public class TimingButton : MonoBehaviour
    {
        [SerializeField] Button button;
        [SerializeField] TMP_Text label;
        [SerializeField] UiAudio uiAudio;

        void OnEnable()
        {
            button.onClick.AddListener(OnClick);
            TimingSetting.Changed += Show;
            Show(TimingSetting.Level);
        }

        void OnDisable()
        {
            button.onClick.RemoveListener(OnClick);
            TimingSetting.Changed -= Show;
        }

        void OnClick()
        {
            TimingSetting.Level = TimingSetting.Next(TimingSetting.Level);
            uiAudio.PlayClick();
        }

        void Show(TimingLevel level) => label.text = "Timing: " + TimingSetting.Describe(level);
    }
}
