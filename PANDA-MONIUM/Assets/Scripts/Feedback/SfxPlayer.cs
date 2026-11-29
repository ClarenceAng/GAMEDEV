using UnityEngine;

namespace Pandamonium
{
    /// <summary>
    /// Gameplay sound effects on their own 2D source: a tick for every hit (brighter for a
    /// Perfect), a "bonk" for a miss, and the panda's cues (giggle before a lane shift, whoosh and
    /// slap for the board). This source is separate from the music, so the muffle sabotage never
    /// touches it: during a muffle your own hits are still crisp, which is part of what keeps it fair.
    /// </summary>
    public class SfxPlayer : MonoBehaviour
    {
        [SerializeField] HitJudge judge;
        [SerializeField] AudioSource source;

        [Header("Clips")]
        [SerializeField] AudioClip hitPerfect;
        [SerializeField] AudioClip hitGood;
        [SerializeField] AudioClip miss;
        [SerializeField] AudioClip giggle;
        [SerializeField] AudioClip whoosh;
        [SerializeField] AudioClip slap;

        [Header("Volumes")]
        [SerializeField, Range(0f, 1f)] float hitVolume = 0.7f;
        [SerializeField, Range(0f, 1f)] float missVolume = 0.55f;
        [SerializeField, Range(0f, 1f)] float cueVolume = 0.9f;

        /// <summary>The last sound played (clip name), for tests.</summary>
        public string LastPlayed { get; private set; } = "";
        public int HitSounds { get; private set; }
        public int MissSounds { get; private set; }

        public AudioSource Source => source;

        void OnEnable()
        {
            judge.NoteJudged += OnNoteJudged;
            judge.StrayPress += OnStrayPress;
        }

        void OnDisable()
        {
            judge.NoteJudged -= OnNoteJudged;
            judge.StrayPress -= OnStrayPress;
        }

        void OnStrayPress(int lane)
        {
            Play(miss, missVolume * 0.7f); // a softer bonk for a wrong key
            MissSounds++;
        }

        void OnNoteJudged(JudgeResult result)
        {
            switch (result.Judgement)
            {
                case Judgement.Perfect:
                    Play(hitPerfect, hitVolume);
                    HitSounds++;
                    break;
                case Judgement.Good:
                    Play(hitGood, hitVolume);
                    HitSounds++;
                    break;
                case Judgement.Miss:
                    Play(miss, missVolume);
                    MissSounds++;
                    break;
            }
        }

        public void PlayGiggle() => Play(giggle, cueVolume);
        public void PlayWhoosh() => Play(whoosh, cueVolume);
        public void PlaySlap() => Play(slap, cueVolume);

        void Play(AudioClip clip, float volume)
        {
            source.PlayOneShot(clip, volume);
            LastPlayed = clip.name;
        }
    }
}
