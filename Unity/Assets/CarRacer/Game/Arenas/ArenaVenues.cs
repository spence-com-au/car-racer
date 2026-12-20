using CarRacer.Core.Arena;
using CarRacer.Core.Race;
using CarRacer.Core.Track;
using CarRacer.Game.Net;
using UnityEngine;

namespace CarRacer.Game.Arenas
{
    /// <summary>
    /// The arenas (design doc §7.0), built from code next to the track scene: the floating Sumo
    /// platform, which shrinks with <see cref="SumoRules.PlatformRadius"/> once a Sumo event is under
    /// way, with a catch floor far below for the cars that fall off, the walled Battle bowl, and the
    /// Monster Jam stadium with its ramps. Every phone works out the platform's size from the shared
    /// start time, so it shrinks in step everywhere. The floors and walls are textured (<see cref="Surfaces"/>):
    /// a clay ring over a grass catch floor, a concrete bowl and a dirt stadium, walled with padding.
    /// </summary>
    public sealed class ArenaVenues : MonoBehaviour
    {
        private const float PlatformThickness = 1f;
        private const float CatchFloorDepth = 30f;
        private const int BowlWallSegments = 40;
        private const float BowlWallHeight = 1.6f;
        private const float StadiumWallHeight = 3f;

        /// <summary>How much wider a wall segment is than its share of the ring, so it leaves no gaps.</summary>
        private const float WallOverlap = 1.08f;

        private static readonly Color PlatformEdgeColour = new Color(0.9f, 0.3f, 0.25f);
        private static readonly Color RampColour = new Color(0.78f, 0.6f, 0.38f);

        private readonly System.Collections.Generic.List<Object> _owned = new System.Collections.Generic.List<Object>();

        private NetworkSession _session;
        private Transform _platform;
        private Material _clay;
        private float _platformRadius = -1f;

        public static ArenaVenues Build(Transform parent, NetworkSession session)
        {
            var venues = new GameObject("Arenas").AddComponent<ArenaVenues>();
            venues.transform.SetParent(parent, false);
            venues._session = session;
            venues.BuildSumo();
            venues.BuildBattle();
            venues.BuildMonster();
            return venues;
        }

        private void BuildSumo()
        {
            var centre = ArenaLayout.SumoCentre.ToUnity();
            _clay = Own(Surfaces.Clay());
            _platform = Solid(PrimitiveType.Cylinder, "Sumo platform", centre, Vector3.one, _clay);

            // A thin red rim just under the top, so the edge reads from the overhead camera.
            var rim = SimpleMaterials.Part(PrimitiveType.Cylinder, _platform, new Vector3(0f, -0.05f, 0f), new Vector3(1.04f, 0.92f, 1.04f), SimpleMaterials.Get(PlatformEdgeColour));
            rim.name = "Rim";
            SetPlatformRadius(SumoRules.StartRadius);

            // Unity's plane is 10 m square.
            float floorSize = 2f * ArenaLayout.GroundReach(GameMode.Sumo);
            var grass = Own(Surfaces.Grass(floorSize, floorSize));
            var floorScale = new Vector3(floorSize / 10f, 1f, floorSize / 10f);
            var floorCentre = centre + Vector3.down * CatchFloorDepth;
            var floor = Solid(PrimitiveType.Plane, "Sumo catch floor", floorCentre, floorScale, grass);
            floor.gameObject.isStatic = true;
        }

        private void BuildBattle()
        {
            BuildWalledFloor(GameMode.Battle, BowlWallHeight, Own(Surfaces.Concrete()), Surfaces.BowlWall(), "Battle");
        }

        /// <summary>
        /// The floor of <paramref name="mode"/>'s arena, reaching <see cref="ArenaLayout.GroundReach"/>, with a ring of
        /// wall segments just outside its radius, each showing one panel of <paramref name="wall"/>. Each collides
        /// <see cref="RoadMeshBuilder.FenceHeight"/> higher than it is drawn, an invisible fence on top of it as on the
        /// tracks' walls, so no car is thrown over it.
        /// </summary>
        private void BuildWalledFloor(GameMode mode, float wallHeight, Material floor, Material wall, string name)
        {
            var centre = ArenaLayout.CentreFor(mode).ToUnity();
            float radius = ArenaLayout.StartRadiusFor(mode);
            float floorDiameter = 2f * ArenaLayout.GroundReach(mode);
            Surfaces.FitDisc(floor, floorDiameter);
            var floorCentre = centre + Vector3.down * (PlatformThickness / 2f);
            var floorScale = new Vector3(floorDiameter, PlatformThickness / 2f, floorDiameter);
            Solid(PrimitiveType.Cylinder, $"{name} floor", floorCentre, floorScale, floor);

            float segment = 2f * Mathf.PI * radius / BowlWallSegments * WallOverlap;

            // A segment's inner face shows only out to where it meets its neighbour's, a share that doesn't depend on
            // the radius; past that it is inside the neighbour, so the panel goes across that share, its seams at the
            // meeting.
            float half = Mathf.PI / BowlWallSegments;
            Surfaces.FitPanel(wall, Mathf.Tan(half) / (half * WallOverlap));
            for (int i = 0; i < BowlWallSegments; i++)
            {
                var rotation = Quaternion.Euler(0f, 360f * i / BowlWallSegments, 0f);
                var position = centre + rotation * new Vector3(0f, wallHeight / 2f, radius + 0.5f);
                var scale = new Vector3(segment, wallHeight, 1f);
                var part = Solid(PrimitiveType.Cube, $"{name} wall {i}", position, scale, wall);
                part.rotation = rotation;
                var collider = part.GetComponent<BoxCollider>();
                collider.size = new Vector3(1f, 1f + RoadMeshBuilder.FenceHeight / wallHeight, 1f);
                collider.center = new Vector3(0f, RoadMeshBuilder.FenceHeight / (2f * wallHeight), 0f);
            }
        }

        /// <summary>The Monster Jam stadium: a dirt floor, a high wall all round, and the ramps from <see cref="ArenaLayout.MonsterRamps"/>.</summary>
        private void BuildMonster()
        {
            var dirt = Own(Surfaces.Dirt());
            BuildWalledFloor(GameMode.Monster, StadiumWallHeight, dirt, Surfaces.StadiumWall(), "Stadium");

            int n = 0;
            foreach (var ramp in ArenaLayout.MonsterRamps(ArenaLayout.MonsterCentre))
            {
                var mesh = Own(RampMeshBuilder.Build(ramp).ToUnityMesh("Ramp"));
                var part = new GameObject($"Ramp {n++}");
                part.transform.SetParent(transform, false);
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                part.AddComponent<MeshRenderer>().sharedMaterial = SimpleMaterials.Get(RampColour);
                part.AddComponent<MeshCollider>().sharedMesh = mesh;
                part.isStatic = true;
            }
        }

        private void OnDestroy()
        {
            foreach (var owned in _owned)
            {
                Destroy(owned);
            }
        }

        /// <summary>Keeps <paramref name="owned"/> to destroy with the arenas.</summary>
        private T Own<T>(T owned) where T : Object
        {
            _owned.Add(owned);
            return owned;
        }

        /// <summary>A static primitive with its collider swapped for a mesh collider (cylinders come with a capsule).</summary>
        private Transform Solid(PrimitiveType type, string name, Vector3 position, Vector3 scale, Material material)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = name;
            var collider = part.GetComponent<Collider>();
            if (type == PrimitiveType.Cylinder)
            {
                if (collider != null)
                {
                    DestroyImmediate(collider);
                }

                part.AddComponent<MeshCollider>().sharedMesh = part.GetComponent<MeshFilter>().sharedMesh;
            }

            part.transform.SetParent(transform, false);
            part.transform.position = position;
            part.transform.localScale = scale;
            part.GetComponent<Renderer>().sharedMaterial = material;
            return part.transform;
        }

        private void SetPlatformRadius(float radius)
        {
            _platformRadius = radius;

            // Unity's cylinder is 1 m across and 2 m tall, centred on its middle; keep the top at the centre's height.
            _platform.localScale = new Vector3(2f * radius, PlatformThickness / 2f, 2f * radius);
            _platform.position = ArenaLayout.SumoCentre.ToUnity() + Vector3.down * (PlatformThickness / 2f);
            Surfaces.FitDisc(_clay, 2f * radius);
        }

        private void Update()
        {
            var race = _session != null ? _session.Race : null;
            float radius = SumoRules.StartRadius;
            if (race != null && race.Mode == GameMode.Sumo && (race.Phase == RacePhase.Racing || race.Phase == RacePhase.Results))
            {
                radius = SumoRules.PlatformRadius(Mathf.Max(0f, NetworkSession.NowMs - race.StartAtLocalMs) / 1000f);
            }

            if (Mathf.Abs(radius - _platformRadius) > 0.05f)
            {
                SetPlatformRadius(radius);
            }
        }
    }
}
