using Unity.AI.Navigation;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using static Pandamonium.EditorTools.BuildKit;

namespace Pandamonium.EditorTools
{
    public static partial class PandamoniumSceneBuilder
    {
        // ---- Layout (world units). The hit line is at z = 0; notes will travel towards -z. ----
        const float LaneSpacing = 1.25f;
        const float LaneLength = 23.4f;     // track runs from just behind the hit line to the far end
        const float LaneCentreZ = 10.4f;
        const float KeycapZ = -1.45f;       // keycaps sit just in front of the hit line, nearest the camera
        static readonly Vector3 StagePosition = new(0f, 0f, 25.5f);

        // ---- The panda's walk (see PandaWalker / PromptCoverEffect). Mirrored left/right. ----
        // It hops off the stump to a landing spot, then walks to a throwing spot beside the highway.
        // A fence and a rock sit between the two on each side, so the NavMesh route has to weave.
        static readonly Vector3 LandingRight = new(3.4f, 0f, 23.6f);
        static readonly Vector3 ThrowSpotRight = new(3.9f, 0f, 15f);
        const float FenceZ = 19.8f;
        const float FenceOuterX = 5.2f;
        const string NavMeshPath = "Assets/Scenes/Pandamonium_NavMesh.asset";

        static void BuildEnvironment(Transform world)
        {
            var env = Group("Environment", world).transform;
            var rng = new System.Random(7); // fixed seed: the same jungle every rebuild

            var grass = Mat("Grass", Hex("#5FAE4A"));
            var dirt = Mat("Dirt", Hex("#C9A46A"));
            var bark = Mat("Bark", Hex("#7A4E2D"));
            var stumpTop = Mat("StumpTop", Hex("#D2A46A"));
            var leavesA = Mat("LeavesA", Hex("#3E8E41"));
            var leavesB = Mat("LeavesB", Hex("#69B34C"));
            var leavesC = Mat("LeavesC", Hex("#2F7D5B"));
            var bamboo = Mat("Bamboo", Hex("#9CCB4F"));
            var rockA = Mat("RockA", Hex("#9A9A92"));
            var rockB = Mat("RockB", Hex("#7D7D78"));

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.SetParent(env, false);
            ground.transform.localPosition = new Vector3(0f, 0f, 15f);
            ground.transform.localScale = new Vector3(14f, 1f, 14f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = grass;

            Shape("Clearing", Cylinder, dirt, env, new Vector3(0f, 0.01f, 11f), new Vector3(28f, 0.02f, 30f));

            // The panda's stage: a big tree stump behind the far end of the lanes.
            var stage = Group("Stage", env, StagePosition).transform;
            Shape("Stump", Cylinder, bark, stage, new Vector3(0f, 0.3f, 0f), new Vector3(5.4f, 0.6f, 5.4f));
            Shape("StumpTop", Cylinder, stumpTop, stage, new Vector3(0f, 0.605f, 0f), new Vector3(5.0f, 0.01f, 5.0f));
            Shape("StumpRing", Cylinder, bark, stage, new Vector3(0f, 0.612f, 0f), new Vector3(2.4f, 0.01f, 2.4f));

            var trees = Group("Trees", env).transform;
            var leaves = new[] { leavesA, leavesB, leavesC };
            Vector2[] treeSpots =
            {
                new(-9f, 4f), new(-12f, 12f), new(-10.5f, 20f), new(-14f, 27f), new(-7f, 33f),
                new(9f, 5f), new(12.5f, 13f), new(10.5f, 21f), new(14f, 28f), new(6.5f, 34f), new(0f, 38f)
            };
            for (int i = 0; i < treeSpots.Length; i++)
                Tree(trees, $"Tree{i}", treeSpots[i], rng, bark, leaves[i % leaves.Length]);

            var groves = Group("Bamboo", env).transform;
            Vector2[] bambooSpots = { new(-4.6f, 26.5f), new(4.6f, 26.5f), new(-7.2f, 8f), new(7.4f, 9.5f) };
            for (int i = 0; i < bambooSpots.Length; i++)
                BambooCluster(groves, $"Grove{i}", bambooSpots[i], rng, bamboo, leavesB);

            var rocks = Group("Rocks", env).transform;
            // Rocks 2 and 3 sit just past the fences, on the panda's route to its throwing spots.
            Vector2[] rockSpots = { new(-4.2f, 6f), new(4.5f, 10f), new(-5.6f, 16.8f), new(5.6f, 16.6f), new(-9.5f, 17f), new(9.8f, 19f) };
            for (int i = 0; i < rockSpots.Length; i++)
            {
                float s = 0.8f + (float)rng.NextDouble() * 0.7f;
                Shape($"Rock{i}", IcoLow, i % 2 == 0 ? rockA : rockB, rocks,
                    new Vector3(rockSpots[i].x, 0.25f * s, rockSpots[i].y),
                    new Vector3(1.4f * s, 0.85f * s, 1.15f * s), new Vector3(0f, rng.Next(0, 360), 0f));
            }

            var bushes = Group("Bushes", env).transform;
            Vector2[] bushSpots = { new(-6.5f, 2f), new(6.8f, 1.5f), new(-7.8f, 12f), new(7.9f, 16f), new(-7f, 22f), new(8f, 25f) };
            for (int i = 0; i < bushSpots.Length; i++)
                Shape($"Bush{i}", Icosphere, leaves[(i + 1) % leaves.Length], bushes,
                    new Vector3(bushSpots[i].x, 0.35f, bushSpots[i].y), new Vector3(1.7f, 1.0f, 1.4f),
                    new Vector3(0f, rng.Next(0, 360), 0f));

            // Low wooden fences running out from each side of the highway, across the panda's path.
            var fences = Group("Fences", env).transform;
            var plank = Mat("FenceWood", Hex("#A87B4F"));
            for (int side = -1; side <= 1; side += 2)
                Fence(fences, side < 0 ? "FenceLeft" : "FenceRight", side * 2.85f, side * FenceOuterX, FenceZ, plank);
        }

        /// <summary>A fence from x0 to x1 at z: posts every ~0.6 m and two rails.</summary>
        static void Fence(Transform parent, string name, float x0, float x1, float z, Material wood)
        {
            var fence = Group(name, parent, new Vector3((x0 + x1) / 2f, 0f, z)).transform;
            float length = Mathf.Abs(x1 - x0);
            int posts = Mathf.Max(2, Mathf.RoundToInt(length / 0.6f) + 1);
            for (int i = 0; i < posts; i++)
            {
                float x = -length / 2f + length * i / (posts - 1);
                Shape($"Post{i}", Cube, wood, fence, new Vector3(x, 0.45f, 0f), new Vector3(0.14f, 0.9f, 0.14f),
                    new Vector3(0f, 0f, i % 2 == 0 ? 3f : -4f));
            }
            Shape("RailTop", Cube, wood, fence, new Vector3(0f, 0.72f, 0f), new Vector3(length + 0.2f, 0.1f, 0.06f));
            Shape("RailLow", Cube, wood, fence, new Vector3(0f, 0.36f, 0f), new Vector3(length + 0.2f, 0.1f, 0.06f));
        }

        /// <summary>
        /// Bakes the NavMesh the panda walks on: the ground and clearing are walkable; the highway,
        /// stump, trees, bamboo, rocks, bushes and fences are not (and the agent keeps its radius away
        /// from them). The lanes, panda and board are left out. Saved next to the scene.
        /// </summary>
        static void BakeNavMesh(Transform world)
        {
            int notWalkable = NavMesh.GetAreaFromName("Not Walkable");
            foreach (string blocked in new[] { "Highway", "Environment/Stage", "Environment/Trees", "Environment/Bamboo",
                         "Environment/Rocks", "Environment/Bushes", "Environment/Fences" })
            {
                var target = world.Find(blocked) ?? throw new System.InvalidOperationException("NavMesh: missing " + blocked);
                var modifier = target.gameObject.AddComponent<NavMeshModifier>();
                modifier.overrideArea = true;
                modifier.area = notWalkable;
                modifier.applyToChildren = true;
            }
            foreach (string ignored in new[] { "Lanes", "Panda", "CoverUp" })
            {
                var target = world.Find(ignored) ?? throw new System.InvalidOperationException("NavMesh: missing " + ignored);
                var modifier = target.gameObject.AddComponent<NavMeshModifier>();
                modifier.ignoreFromBuild = true;
                modifier.applyToChildren = true;
            }

            var surface = world.gameObject.AddComponent<NavMeshSurface>();
            surface.agentTypeID = 0; // Humanoid: radius 0.5, height 2
            surface.collectObjects = CollectObjects.Children;
            surface.useGeometry = NavMeshCollectGeometry.RenderMeshes;
            surface.defaultArea = 0; // Walkable
            surface.BuildNavMesh();
            if (surface.navMeshData == null) throw new System.InvalidOperationException("NavMesh bake produced no data");

            AssetDatabase.DeleteAsset(NavMeshPath);
            AssetDatabase.CreateAsset(surface.navMeshData, NavMeshPath);
            EditorUtility.SetDirty(surface);
        }

        static void Tree(Transform parent, string name, Vector2 spot, System.Random rng, Material bark, Material leaves)
        {
            float height = 3f + (float)rng.NextDouble() * 2f;
            float canopy = 3f + (float)rng.NextDouble() * 1.5f;
            var tree = Group(name, parent, new Vector3(spot.x, 0f, spot.y)).transform;
            tree.localRotation = Quaternion.Euler(0f, rng.Next(0, 360), 0f);
            Shape("Trunk", Cylinder, bark, tree, new Vector3(0f, height / 2f, 0f), new Vector3(0.6f, height, 0.6f));
            Shape("Canopy", Icosphere, leaves, tree, new Vector3(0f, height + canopy * 0.25f, 0f),
                new Vector3(canopy, canopy * 0.8f, canopy));
            Shape("CanopyTop", Icosphere, leaves, tree, new Vector3(canopy * 0.15f, height + canopy * 0.7f, 0f),
                Vector3.one * canopy * 0.55f);
        }

        static void BambooCluster(Transform parent, string name, Vector2 spot, System.Random rng, Material stalk, Material leaves)
        {
            var grove = Group(name, parent, new Vector3(spot.x, 0f, spot.y)).transform;
            for (int i = 0; i < 5; i++)
            {
                float h = 2.8f + (float)rng.NextDouble() * 2.2f;
                var offset = new Vector3((float)rng.NextDouble() * 1.4f - 0.7f, 0f, (float)rng.NextDouble() * 1.4f - 0.7f);
                Shape($"Stalk{i}", ThinCylinder, stalk, grove, offset + new Vector3(0f, h / 2f, 0f), new Vector3(0.2f, h, 0.2f));
                Shape($"Leaves{i}", Icosphere, leaves, grove, offset + new Vector3(0.2f, h, 0f), new Vector3(0.9f, 0.3f, 0.5f),
                    new Vector3(0f, rng.Next(0, 360), 20f));
            }
        }

        static LaneController BuildLanes(Transform world, InputController input, InputActionAsset controls, RhythmClock clock)
        {
            // Static highway: the wooden board the lanes sit on, dividers, and the hit line.
            var highway = Group("Highway", world).transform;
            Shape("Base", Cube, Mat("HighwayBase", Hex("#4A3426")), highway,
                new Vector3(0f, 0.05f, 10f), new Vector3(5.5f, 0.1f, 25.4f));
            var divider = Mat("Divider", Hex("#E9DFC6"));
            for (int d = 0; d <= InputController.LaneCount; d++)
            {
                float x = (d - InputController.LaneCount / 2f) * LaneSpacing;
                bool edge = d == 0 || d == InputController.LaneCount;
                Shape($"Divider{d}", Cube, divider, highway, new Vector3(x, 0.115f, LaneCentreZ),
                    new Vector3(edge ? 0.1f : 0.05f, 0.03f, LaneLength));
            }
            Shape("HitLine", Cube, Mat("HitLine", Cream), highway, new Vector3(0f, 0.13f, 0f), new Vector3(5.4f, 0.03f, 0.16f));

            // Lanes: each lane is one movable group (track + receptor + keycap) so a lane shift
            // moves everything that identifies the lane together.
            var root = Group("Lanes", world);
            var controller = root.AddComponent<LaneController>();
            var views = new LaneView[InputController.LaneCount];
            for (int i = 0; i < views.Length; i++)
            {
                Color c = LaneColors[i];
                string key = controls.FindAction($"Gameplay/Lane{i}", throwIfNotFound: true).GetBindingDisplayString();
                float x = (i - (views.Length - 1) / 2f) * LaneSpacing;
                var lane = Group($"Lane{i}_{key}", root.transform, new Vector3(x, 0f, 0f));

                Shape("Track", Cube, Mat($"LaneTrack{i}", Color.Lerp(Hex("#2E2622"), c, 0.28f)), lane.transform,
                    new Vector3(0f, 0.11f, LaneCentreZ), new Vector3(1.15f, 0.02f, LaneLength));
                var receptor = Shape("Receptor", Cylinder, Mat($"LaneReceptor{i}", c), lane.transform,
                    new Vector3(0f, 0.14f, 0f), new Vector3(0.95f, 0.04f, 0.95f));

                // The keycap tilts towards the camera so its letter reads at a glance.
                var keycap = Group("Keycap", lane.transform, new Vector3(0f, 0.32f, KeycapZ)).transform;
                keycap.localRotation = Quaternion.Euler(-25f, 0f, 0f);
                Shape("Cap", Cube, Mat($"LaneKey{i}", c), keycap, Vector3.zero, new Vector3(0.95f, 0.36f, 0.82f));
                var label = WorldText("KeyLabel", keycap, key, 5.5f, Ink, new Vector2(0.9f, 0.8f),
                    new Vector3(0f, 0.185f, 0f), new Vector3(90f, 0f, 0f));

                var view = lane.AddComponent<LaneView>();
                Set(view, "receptor", receptor.GetComponent<MeshRenderer>());
                Set(view, "keycap", keycap);
                Set(view, "keyLabel", label);
                SetColor(view, "laneColor", c);
                views[i] = view;
            }
            Set(controller, "input", input);
            Set(controller, "clock", clock);
            SetArray(controller, "lanes", views);
            return controller;
        }

        /// <summary>
        /// The panda and its animator. The animator's clock/song/score references are set by the
        /// caller once those exist.
        /// </summary>
        static PandaAnimatorController BuildPanda(Transform world)
        {
            // Built facing -z (towards the camera). "Panda" is the root that will move around the
            // stage; "Model" is what PandaAnimatorController animates (bob, taunt, butt-shake). Head
            // and arms have their own pivots (neck, shoulders) so they can be animated independently.
            var white = Mat("PandaWhite", Hex("#F4F4F0"), 0.15f);
            var black = Mat("PandaBlack", Hex("#232323"), 0.15f);
            var blush = Mat("PandaBlush", Hex("#FFB3C1"));

            var panda = Group("Panda", world, StagePosition + new Vector3(0f, 0.6f, 0f));
            panda.transform.localScale = Vector3.one * 1.15f;
            var model = Group("Model", panda.transform).transform;

            Shape("Body", Icosphere, white, model, new Vector3(0f, 1.15f, 0f), new Vector3(1.7f, 1.9f, 1.5f));
            Shape("Shoulders", Icosphere, black, model, new Vector3(0f, 1.72f, 0f), new Vector3(1.6f, 0.55f, 1.4f));
            var tail = Shape("Tail", Icosphere, white, model, new Vector3(0f, 0.75f, 0.72f), Vector3.one * 0.38f);
            Shape("LegL", Icosphere, black, model, new Vector3(-0.5f, 0.3f, -0.2f), new Vector3(0.65f, 0.6f, 0.75f));
            Shape("LegR", Icosphere, black, model, new Vector3(0.5f, 0.3f, -0.2f), new Vector3(0.65f, 0.6f, 0.75f));

            for (int side = -1; side <= 1; side += 2)
            {
                var arm = Group(side < 0 ? "ArmL" : "ArmR", model, new Vector3(0.72f * side, 1.85f, -0.15f)).transform;
                Shape("Arm", Icosphere, black, arm, new Vector3(0.12f * side, -0.45f, -0.1f),
                    new Vector3(0.5f, 1.0f, 0.5f), new Vector3(0f, 0f, 20f * side));
            }

            var head = Group("Head", model, new Vector3(0f, 2.05f, -0.05f)).transform;
            Shape("Skull", Icosphere, white, head, new Vector3(0f, 0.5f, -0.05f), new Vector3(1.5f, 1.3f, 1.35f));
            for (int side = -1; side <= 1; side += 2)
            {
                string s = side < 0 ? "L" : "R";
                Shape("Ear" + s, Icosphere, black, head, new Vector3(0.58f * side, 1.07f, 0f), new Vector3(0.5f, 0.5f, 0.3f));
                Shape("EyePatch" + s, Icosphere, black, head, new Vector3(0.32f * side, 0.57f, -0.65f),
                    new Vector3(0.36f, 0.5f, 0.2f), new Vector3(0f, 0f, -22f * side));
                Shape("Eye" + s, Icosphere, white, head, new Vector3(0.3f * side, 0.63f, -0.75f), Vector3.one * 0.13f);
                Shape("Pupil" + s, Icosphere, black, head, new Vector3(0.3f * side, 0.63f, -0.81f), Vector3.one * 0.07f);
                Shape("Cheek" + s, Icosphere, blush, head, new Vector3(0.5f * side, 0.31f, -0.57f), new Vector3(0.2f, 0.12f, 0.08f));
            }
            Shape("Nose", Icosphere, black, head, new Vector3(0f, 0.33f, -0.73f), new Vector3(0.24f, 0.16f, 0.16f));

            // Where it holds the wooden board: above its head, tilted forward like a placard so it
            // reads from the camera (moves with the waddle).
            var carryPoint = Group("CarryPoint", model, new Vector3(0f, 3.5f, -0.15f)).transform;
            carryPoint.localRotation = Quaternion.Euler(-60f, 0f, 0f);

            var animator = panda.AddComponent<PandaAnimatorController>();
            Set(animator, "model", model);
            Set(animator, "head", head);
            Set(animator, "armL", model.Find("ArmL"));
            Set(animator, "armR", model.Find("ArmR"));
            Set(animator, "tail", tail.transform);

            // NavMesh walking. Off while it's on the stump (the stump isn't on the NavMesh).
            var agent = panda.AddComponent<NavMeshAgent>();
            agent.agentTypeID = 0;
            agent.radius = 0.5f;
            agent.height = 2f;
            agent.speed = 5f;
            agent.acceleration = 40f;
            agent.angularSpeed = 0f;      // PandaWalker turns it (the model faces the root's -z)
            agent.updateRotation = false;
            agent.stoppingDistance = 0f;
            agent.autoBraking = true;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
            agent.enabled = false;
            var walker = panda.AddComponent<PandaWalker>();
            Set(walker, "agent", agent);
            Set(walker, "animator", animator);

            var paths = Group("PandaPaths", world).transform;
            for (int side = -1; side <= 1; side += 2)
            {
                var mirror = new Vector3(side, 1f, 1f);
                string s = side < 0 ? "Left" : "Right";
                var landing = Group("Landing" + s, paths, Vector3.Scale(LandingRight, mirror));
                Group("ThrowSpot" + s, paths, Vector3.Scale(ThrowSpotRight, mirror));
                Set(walker, "landing" + s, landing.transform);
            }
            return animator;
        }
    }
}
