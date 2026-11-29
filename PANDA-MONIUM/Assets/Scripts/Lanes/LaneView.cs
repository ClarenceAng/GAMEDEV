using TMPro;
using UnityEngine;

namespace Pandamonium
{
    /// <summary>
    /// One lane's visuals: the track strip, the receptor disc on the hit line, and the 3D keycap
    /// that shows which key hits this lane. A lane's colour and key never change during a run;
    /// sabotage effects move or cover lanes but keep that pairing, so colour is always a fair cue.
    /// </summary>
    public class LaneView : MonoBehaviour
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] Renderer receptor;
        [SerializeField] Transform keycap;
        [SerializeField] TextMeshPro keyLabel;
        [SerializeField] Color laneColor = Color.white;

        [Header("Press feedback")]
        [SerializeField, Range(0f, 1f)] float restBrightness = 0.55f;
        [SerializeField] float keycapTravel = 0.12f;
        [SerializeField] float recoverSpeed = 12f;

        MaterialPropertyBlock block;
        Vector3 keycapRestPosition;
        Vector3 receptorRestScale;
        bool held;
        float pressAmount; // 0 = at rest, 1 = fully pressed

        public Color LaneColor => laneColor;
        public string KeyLabelText => keyLabel.text;
        public Transform Keycap => keycap;
        public Renderer Receptor => receptor;

        /// <summary>True while the panda's board covers this lane's key label.</summary>
        public bool LabelCovered { get; private set; }

        /// <summary>The key letter can be seen (not covered).</summary>
        public bool LabelVisible => keyLabel.enabled;

        void Awake()
        {
            block = new MaterialPropertyBlock();
            keycapRestPosition = keycap.localPosition;
            receptorRestScale = receptor.transform.localScale;
            ApplyPress(0f);
        }

        public void SetKeyLabel(string text) => keyLabel.text = text;

        /// <summary>
        /// Hides or shows the key letter. The prompt cover calls this as its board lands and lifts:
        /// the board hides the letter on screen, and switching the letter off underneath means no
        /// edge of it can peek out from any angle. Only the letter goes: the keycap's colour, the
        /// receptor and the lane's notes stay visible, and the key itself still works.
        /// </summary>
        public void SetLabelCovered(bool covered)
        {
            LabelCovered = covered;
            keyLabel.enabled = !covered;
        }

        public void SetPressed(bool pressed)
        {
            held = pressed;
            if (pressed) pressAmount = 1f; // snap down instantly so the press feels immediate
        }

        void Update()
        {
            if (!held && pressAmount > 0f)
            {
                pressAmount = Mathf.MoveTowards(pressAmount, 0f, recoverSpeed * Time.deltaTime);
                ApplyPress(pressAmount);
            }
            else if (held)
            {
                ApplyPress(1f);
            }
        }

        void ApplyPress(float amount)
        {
            // Push the keycap "down" along its own (tilted) up axis, in the lane's local space.
            keycap.localPosition = keycapRestPosition - keycap.localRotation * Vector3.up * (keycapTravel * amount);
            receptor.transform.localScale = receptorRestScale * (1f + 0.15f * amount);

            float brightness = Mathf.Lerp(restBrightness, 1f, amount);
            Color c = Color.Lerp(Color.black, laneColor, brightness);
            receptor.GetPropertyBlock(block);
            block.SetColor(BaseColorId, c);
            receptor.SetPropertyBlock(block);
        }
    }
}
