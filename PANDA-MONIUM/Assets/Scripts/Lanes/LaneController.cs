using System;
using System.Collections.Generic;
using UnityEngine;

namespace Pandamonium
{
    /// <summary>
    /// Owns the four lanes: labels each keycap from the live key bindings, routes lane presses to
    /// the matching lane's press feedback, and places the lanes.
    ///
    /// Identity vs position: lane i is ALWAYS the lane bound to input "Lane{i}" (its key, colour,
    /// notes and particles never change). Where it sits is its slot: slot 0 is leftmost. At rest
    /// lane i is in slot i. Lane-shift sabotage moves lanes to other slots, and because notes,
    /// keycap and receptor all live inside the lane, the whole lane moves together and the keys
    /// keep matching what the player sees.
    /// </summary>
    public class LaneController : MonoBehaviour
    {
        static readonly int[] HomeLayout = { 0, 1, 2, 3 };

        [SerializeField] InputController input;
        [SerializeField] RhythmClock clock;
        [SerializeField] LaneView[] lanes = new LaneView[InputController.LaneCount];

        [Tooltip("Peak height of the hop when lanes change places. Lanes that travel further hop higher " +
                 "(and leftward ones higher still), so lanes crossing each other never meet.")]
        [SerializeField, Min(0f)] float hopHeight = 0.7f;

        float[] slotX;                 // local x of each slot, taken from the lanes' rest positions
        readonly int[] slotOfLane = (int[])HomeLayout.Clone();
        float[] fromX, toX, lift;
        double moveStart;
        float moveDuration;

        /// <summary>Lane i sits in slot i: the authored, untouched layout.</summary>
        public static IReadOnlyList<int> Home => HomeLayout;

        public int LaneCount => lanes.Length;
        public LaneView GetLane(int index) => lanes[index];

        /// <summary>The slot lane <paramref name="lane"/> is in (or heading to while moving).</summary>
        public int SlotOf(int lane) => slotOfLane[lane];

        public int LaneAtSlot(int slot) => Array.IndexOf(slotOfLane, slot);

        public bool IsMoving { get; private set; }

        public bool IsHome
        {
            get
            {
                if (IsMoving) return false;
                for (int i = 0; i < slotOfLane.Length; i++)
                    if (slotOfLane[i] != i) return false;
                return true;
            }
        }

        /// <summary>Local x (in this object's space) of a slot.</summary>
        public float SlotX(int slot)
        {
            EnsureSlots();
            return slotX[slot];
        }

        void Awake() => EnsureSlots();

        void OnEnable()
        {
            input.LanePressed += OnLanePressed;
            input.LaneReleased += OnLaneReleased;
        }

        void OnDisable()
        {
            input.LanePressed -= OnLanePressed;
            input.LaneReleased -= OnLaneReleased;
        }

        void Start()
        {
            for (int i = 0; i < lanes.Length; i++)
                lanes[i].SetKeyLabel(input.GetLaneKeyLabel(i));
        }

        /// <summary>
        /// Starts moving lanes to a new layout (<paramref name="layout"/>[lane] = slot), hopping from
        /// <paramref name="startSongTime"/> for <paramref name="duration"/> seconds of song time. The
        /// motion follows song time, so it freezes with a pause and is the same on every run.
        /// </summary>
        public void MoveTo(IReadOnlyList<int> layout, double startSongTime, float duration)
        {
            CheckLayout(layout);
            EnsureSlots();
            float span = Mathf.Max(1e-3f, Mathf.Abs(slotX[^1] - slotX[0]));
            for (int i = 0; i < lanes.Length; i++)
            {
                fromX[i] = lanes[i].transform.localPosition.x;
                toX[i] = slotX[layout[i]];
                slotOfLane[i] = layout[i];
                float dx = toX[i] - fromX[i];
                lift[i] = Mathf.Abs(dx) < 1e-4f ? 0f : hopHeight * (0.25f + 0.5f * Mathf.Abs(dx) / span + (dx < 0f ? 0.25f : 0f));
            }
            moveStart = startSongTime;
            moveDuration = Mathf.Max(0f, duration);
            IsMoving = true;
            ApplyMove(clock.SongTime);
        }

        /// <summary>Puts the lanes in a layout instantly (no hop).</summary>
        public void SnapTo(IReadOnlyList<int> layout)
        {
            CheckLayout(layout);
            EnsureSlots();
            for (int i = 0; i < lanes.Length; i++)
            {
                slotOfLane[i] = layout[i];
                SetLanePosition(i, slotX[layout[i]], 0f);
            }
            IsMoving = false;
        }

        public void SnapHome() => SnapTo(HomeLayout);

        void Update()
        {
            if (IsMoving) ApplyMove(clock.SongTime);
        }

        void ApplyMove(double songTime)
        {
            float s = moveDuration <= 0f ? 1f : Mathf.Clamp01((float)((songTime - moveStart) / moveDuration));
            float eased = s * s * (3f - 2f * s);
            float arc = Mathf.Sin(Mathf.PI * s);
            for (int i = 0; i < lanes.Length; i++)
                SetLanePosition(i, Mathf.Lerp(fromX[i], toX[i], eased), lift[i] * arc);
            if (s >= 1f) IsMoving = false;
        }

        void SetLanePosition(int lane, float x, float y)
        {
            var t = lanes[lane].transform;
            var p = t.localPosition;
            t.localPosition = new Vector3(x, y, p.z);
        }

        /// <summary>The slots are wherever the lanes were authored (lane i in slot i), read once.</summary>
        void EnsureSlots()
        {
            if (slotX != null) return;
            slotX = new float[lanes.Length];
            fromX = new float[lanes.Length];
            toX = new float[lanes.Length];
            lift = new float[lanes.Length];
            for (int i = 0; i < lanes.Length; i++) slotX[i] = lanes[i].transform.localPosition.x;
        }

        void CheckLayout(IReadOnlyList<int> layout)
        {
            if (layout == null || layout.Count != lanes.Length)
                throw new ArgumentException($"A layout needs one slot per lane ({lanes.Length}).");
            var seen = new bool[lanes.Length];
            foreach (int slot in layout)
            {
                if (slot < 0 || slot >= lanes.Length || seen[slot])
                    throw new ArgumentException("A layout must put each lane in a different slot: " + string.Join(",", layout));
                seen[slot] = true;
            }
        }

        void OnLanePressed(int lane) => lanes[lane].SetPressed(true);
        void OnLaneReleased(int lane) => lanes[lane].SetPressed(false);
    }
}
