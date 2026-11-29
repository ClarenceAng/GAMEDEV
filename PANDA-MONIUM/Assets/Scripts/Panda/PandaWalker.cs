using UnityEngine;
using UnityEngine.AI;

namespace Pandamonium
{
    public enum PandaWalkState { OnStage, HoppingDown, Walking, AtSpot, HoppingUp }

    /// <summary>
    /// Gets the panda off its stump, across the clearing and back, using Unity's NavMesh.
    ///
    /// The stump is not part of the NavMesh, so the panda hops down to a landing spot on the
    /// ground (a scripted arc), then its NavMeshAgent pathfinds around the rocks, fences and the
    /// highway to where it is sent. Going home is the reverse: walk to the landing spot, hop up.
    ///
    /// A walk is given a deadline in song time (when the sabotage lands). Once the path is known
    /// the walking speed is set so the panda arrives just before it, whatever route the NavMesh
    /// found, so moving a rock or a spot never makes the panda late.
    ///
    /// Everything runs on scaled time, so pausing the game (time scale 0) freezes the panda
    /// mid-hop or mid-walk. The agent is switched off while the panda is on the stump or in the air.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class PandaWalker : MonoBehaviour
    {
        [SerializeField] RhythmClock clock;
        [SerializeField] NavMeshAgent agent;
        [SerializeField] PandaAnimatorController animator;

        [Tooltip("Ground spots the panda hops down to (and back up from), left and right of the stump. " +
                 "It uses whichever is on the same side as where it's going.")]
        [SerializeField] Transform landingLeft;
        [SerializeField] Transform landingRight;

        [Header("Hop on/off the stump")]
        [SerializeField, Min(0.1f)] float hopTime = 0.45f;
        [SerializeField, Min(0f)] float hopHeight = 1.3f;

        [Header("Walking")]
        [SerializeField, Min(0.1f)] float minSpeed = 2.5f;
        [SerializeField, Min(0.1f)] float maxSpeed = 10f;
        [Tooltip("Speed for the walk home (there's no deadline).")]
        [SerializeField, Min(0.1f)] float homeSpeed = 5f;
        [Tooltip("Aim to arrive this many seconds before the deadline.")]
        [SerializeField, Min(0f)] float arrivalMargin = 0.4f;
        [Tooltip("Degrees per second the panda turns to face where it's going.")]
        [SerializeField, Min(1f)] float turnSpeed = 720f;

        const float ArriveDistance = 0.15f;

        Vector3 stagePosition;
        Quaternion stageRotation;
        bool stageCaptured;

        Vector3 hopFrom, hopTo;
        float hopProgress;
        Vector3 destination, faceTarget;
        double arriveBy;
        bool goingHome;
        NavMeshPath path;

        public PandaWalkState State { get; private set; } = PandaWalkState.OnStage;

        /// <summary>On its stump, still (the baseline).</summary>
        public bool IsHome => State == PandaWalkState.OnStage;

        /// <summary>Reached the spot it was sent to (and is not heading home).</summary>
        public bool HasArrived => State == PandaWalkState.AtSpot;

        /// <summary>Corners of the most recent NavMesh path (start, turns, end).</summary>
        public Vector3[] LastPathCorners { get; private set; } = System.Array.Empty<Vector3>();

        public float LastPathLength { get; private set; }

        /// <summary>The walking speed chosen for the most recent walk.</summary>
        public float LastSpeed { get; private set; }

        public Vector3 StagePosition
        {
            get
            {
                CaptureStage();
                return stagePosition;
            }
        }

        void Awake()
        {
            CaptureStage();
            path = new NavMeshPath();
        }

        /// <summary>
        /// Sends the panda to <paramref name="spot"/> (hopping off the stump first if needed), to
        /// arrive by <paramref name="arriveBySongTime"/>, then face <paramref name="lookAt"/>.
        /// </summary>
        public void SendTo(Vector3 spot, Vector3 lookAt, double arriveBySongTime)
        {
            destination = spot;
            faceTarget = lookAt;
            arriveBy = arriveBySongTime;
            goingHome = false;

            switch (State)
            {
                case PandaWalkState.OnStage:
                case PandaWalkState.HoppingUp:
                    StartHop(transform.position, LandingFor(spot).position, PandaWalkState.HoppingDown);
                    break;
                case PandaWalkState.Walking:
                case PandaWalkState.AtSpot:
                    StartWalk();
                    break;
                // HoppingDown: the walk starts when it lands.
            }
        }

        /// <summary>Walks back to the stump and hops up onto it.</summary>
        public void ReturnHome()
        {
            switch (State)
            {
                case PandaWalkState.Walking:
                case PandaWalkState.AtSpot:
                    goingHome = true;
                    destination = LandingFor(transform.position).position;
                    StartWalk();
                    break;
                case PandaWalkState.HoppingDown:
                    goingHome = true; // walks back as soon as it lands
                    break;
            }
        }

        /// <summary>Puts the panda back on its stump immediately (new run, song end, end of a sabotage).</summary>
        public void SnapHome()
        {
            CaptureStage();
            if (agent.enabled) agent.enabled = false;
            transform.SetPositionAndRotation(stagePosition, stageRotation);
            State = PandaWalkState.OnStage;
            goingHome = false;
            animator.Walking = false;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            switch (State)
            {
                case PandaWalkState.HoppingDown:
                case PandaWalkState.HoppingUp:
                    UpdateHop(dt);
                    break;

                case PandaWalkState.Walking:
                    var velocity = agent.velocity;
                    velocity.y = 0f;
                    if (velocity.sqrMagnitude > 0.01f) TurnTowards(velocity, dt);
                    var toEnd = LastPathCorners[^1] - transform.position;
                    toEnd.y = 0f;
                    if (toEnd.magnitude <= ArriveDistance)
                    {
                        if (goingHome)
                        {
                            agent.enabled = false;
                            StartHop(transform.position, stagePosition, PandaWalkState.HoppingUp);
                        }
                        else
                        {
                            State = PandaWalkState.AtSpot;
                            animator.Walking = false;
                        }
                    }
                    break;

                case PandaWalkState.AtSpot:
                    TurnTowards(faceTarget - transform.position, dt);
                    break;

                case PandaWalkState.OnStage:
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, stageRotation, turnSpeed * dt);
                    break;
            }
        }

        void StartHop(Vector3 from, Vector3 to, PandaWalkState state)
        {
            if (agent.enabled) agent.enabled = false;
            hopFrom = from;
            hopTo = to;
            hopProgress = 0f;
            State = state;
            animator.Walking = true;
        }

        void UpdateHop(float dt)
        {
            hopProgress = Mathf.Min(1f, hopProgress + dt / hopTime);
            var p = Vector3.Lerp(hopFrom, hopTo, hopProgress);
            p.y += hopHeight * Mathf.Sin(Mathf.PI * hopProgress);
            transform.position = p;
            TurnTowards(hopTo - hopFrom, dt);
            if (hopProgress < 1f) return;

            if (State == PandaWalkState.HoppingUp)
            {
                State = PandaWalkState.OnStage;
                animator.Walking = false;
                return;
            }

            // Landed: hand over to the NavMesh.
            agent.enabled = true;
            agent.Warp(hopTo);
            if (goingHome)
            {
                // Sent home mid-hop: hop straight back up.
                agent.enabled = false;
                StartHop(transform.position, stagePosition, PandaWalkState.HoppingUp);
                return;
            }
            StartWalk();
        }

        void StartWalk()
        {
            if (!agent.enabled)
            {
                agent.enabled = true;
                agent.Warp(transform.position);
            }
            if (!NavMesh.CalculatePath(transform.position, destination, agent.areaMask, path) ||
                path.status != NavMeshPathStatus.PathComplete)
            {
                Debug.LogWarning($"[PANDA-MONIUM] The panda can't find a path to {destination}; it stays put.", this);
                State = PandaWalkState.AtSpot;
                animator.Walking = false;
                return;
            }

            LastPathCorners = path.corners;
            LastPathLength = 0f;
            for (int i = 1; i < LastPathCorners.Length; i++)
                LastPathLength += Vector3.Distance(LastPathCorners[i - 1], LastPathCorners[i]);

            float speed = homeSpeed;
            if (!goingHome)
            {
                double timeLeft = arriveBy - arrivalMargin - clock.SongTime;
                speed = timeLeft > 0.05 ? (float)(LastPathLength / timeLeft) : maxSpeed;
            }
            LastSpeed = Mathf.Clamp(speed, minSpeed, maxSpeed);
            agent.speed = LastSpeed;
            agent.SetPath(path);
            State = PandaWalkState.Walking;
            animator.Walking = true;
        }

        /// <summary>The model faces the root's -z, so to face a direction the root looks the opposite way.</summary>
        void TurnTowards(Vector3 direction, float dt)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 1e-6f) return;
            var target = Quaternion.LookRotation(-direction.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * dt);
        }

        Transform LandingFor(Vector3 point) => point.x < stagePosition.x ? landingLeft : landingRight;

        void CaptureStage()
        {
            if (stageCaptured) return;
            stagePosition = transform.position;
            stageRotation = transform.rotation;
            stageCaptured = true;
        }
    }
}
