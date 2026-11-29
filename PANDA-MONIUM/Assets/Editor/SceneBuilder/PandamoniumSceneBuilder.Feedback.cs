using UnityEngine;
using UnityEngine.Rendering;
using static Pandamonium.EditorTools.BuildKit;

namespace Pandamonium.EditorTools
{
    public static partial class PandamoniumSceneBuilder
    {
        /// <summary>
        /// One hit-burst particle system per lane, on its receptor, plus the ParticleFeedback that
        /// fires them. The systems live inside the lane groups so they move with the lanes.
        /// </summary>
        static ParticleFeedback BuildHitParticles(LaneController lanes, HitJudge judge)
        {
            var material = ParticleMat("HitParticle");
            var bursts = new ParticleSystem[lanes.LaneCount];
            for (int i = 0; i < bursts.Length; i++)
                bursts[i] = BuildHitBurst(lanes.GetLane(i).transform, LaneColors[i], material);

            var feedback = lanes.gameObject.AddComponent<ParticleFeedback>();
            Set(feedback, "judge", judge);
            Set(feedback, "lanes", lanes);
            SetArray(feedback, "laneBursts", bursts);
            SetColor(feedback, "sparkleColor", Cream);
            return feedback;
        }

        /// <summary>
        /// Spinning low-poly cubes that spray up and out of the receptor, fall under gravity and
        /// shrink away in about half a second. Emission is off: ParticleFeedback emits per hit.
        /// </summary>
        static ParticleSystem BuildHitBurst(Transform lane, Color laneColor, Material material)
        {
            var go = Group("HitBurst", lane, new Vector3(0f, 0.2f, 0f));
            var system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); // settings below need it stopped

            var main = system.main;
            main.duration = 1f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 5.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.11f, 0.22f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = laneColor;
            main.gravityModifier = 1.6f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local; // ride along if the lane moves
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.maxParticles = 80; // the pool: a few overlapping bursts' worth

            var emission = system.emission;
            emission.enabled = false;

            // A wide upward cone from a disc about the size of the receptor.
            var shape = system.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 32f;
            shape.radius = 0.3f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            var spin = system.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-9f, 9f); // radians per second

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = Cube;
            renderer.alignment = ParticleSystemRenderSpace.Local;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return system;
        }
    }
}
