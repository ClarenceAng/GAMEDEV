using System;
using UnityEngine;

namespace Pandamonium
{
    public enum AudioSabotageLevel { Off = 0, Reduced = 1, Full = 2 }

    /// <summary>
    /// The player's comfort setting for the panda's audio sabotage (start and pause screens),
    /// remembered between sessions. Full = the designed effect; Reduced = a much lighter muffle;
    /// Off = the music is never touched (the panda still warns, so the sabotage is still visible).
    /// </summary>
    public static class AudioSabotageSetting
    {
        public const string PrefsKey = "pandamonium.audioSabotage";
        const AudioSabotageLevel DefaultLevel = AudioSabotageLevel.Full;

        /// <summary>Raised when the level changes, so every button showing it can update.</summary>
        public static event Action<AudioSabotageLevel> Changed;

        public static AudioSabotageLevel Level
        {
            get => (AudioSabotageLevel)Mathf.Clamp(PlayerPrefs.GetInt(PrefsKey, (int)DefaultLevel), 0, 2);
            set
            {
                PlayerPrefs.SetInt(PrefsKey, (int)value);
                PlayerPrefs.Save();
                Changed?.Invoke(value);
            }
        }

        /// <summary>How much of the effect is applied: 0 (off) to 1 (full).</summary>
        public static float Strength(AudioSabotageLevel level) => level switch
        {
            AudioSabotageLevel.Off => 0f,
            AudioSabotageLevel.Reduced => 0.4f,
            _ => 1f
        };

        /// <summary>Full -> Reduced -> Off -> Full.</summary>
        public static AudioSabotageLevel Next(AudioSabotageLevel level) => level switch
        {
            AudioSabotageLevel.Full => AudioSabotageLevel.Reduced,
            AudioSabotageLevel.Reduced => AudioSabotageLevel.Off,
            _ => AudioSabotageLevel.Full
        };

        public static string Describe(AudioSabotageLevel level) => level switch
        {
            AudioSabotageLevel.Off => "Off",
            AudioSabotageLevel.Reduced => "Reduced",
            _ => "Full"
        };
    }
}
