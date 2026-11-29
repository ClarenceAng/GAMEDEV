using UnityEngine;

namespace Pandamonium
{
    /// <summary>Plays interface sounds (button clicks, volume preview) on a 2D audio source.</summary>
    public class UiAudio : MonoBehaviour
    {
        [SerializeField] AudioSource source;
        [SerializeField] AudioClip click;

        public void PlayClick() => source.PlayOneShot(click);
    }
}
