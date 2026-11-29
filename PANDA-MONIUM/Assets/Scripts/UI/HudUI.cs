using TMPro;
using UnityEngine;

namespace Pandamonium
{
    /// <summary>In-run HUD: song progress bar and elapsed / total time.</summary>
    public class HudUI : MonoBehaviour
    {
        [SerializeField] RhythmClock clock;
        [Tooltip("Bar that grows left-to-right; its right anchor is set to the song progress.")]
        [SerializeField] RectTransform progressFill;
        [SerializeField] TMP_Text timeLabel;

        void Update()
        {
            progressFill.anchorMax = new Vector2(clock.Progress, 1f);
            timeLabel.text = $"{FormatTime(clock.SongTime)} / {FormatTime(clock.Length)}";
        }

        public static string FormatTime(double seconds)
        {
            int total = Mathf.FloorToInt((float)seconds);
            return $"{total / 60}:{total % 60:00}";
        }
    }
}
