using System.Collections.Generic;
using CarRacer.Core.Arena;
using CarRacer.Core.Track;
using UnityEngine;

namespace CarRacer.Game.Arenas
{
    /// <summary>
    /// The arenas (design doc §7.0), built from code next to the track scene: the walled Battle bowl,
    /// the Monster Jam stadium with its ramps and Tag's <see cref="Cities"/>. The floors and walls are textured
    /// (<see cref="Surfaces"/>): a concrete bowl and a dirt stadium, walled with padding.
    /// </summary>
    public sealed class ArenaVenues : MonoBehaviour
    {
        private const float FloorThickness = 1f;
        private const int BowlWallSegments = 40;
        private const float BowlWallHeight = 1.6f;
        private const float StadiumWallHeight = 3f;

        /// <summary>How much wider a wall segment is than its share of the ring, so it leaves no gaps.</summary>
        private const float WallOverlap = 1.08f;

        private static readonly Color RampColour = new Color(0.78f, 0.6f, 0.38f);

        private readonly List<Object> _owned = new List<Object>();

        /// <summary>Tag's cities, each hidden until shown, in <see cref="CityCatalog.Layouts"/>' order.</summary>
        public IReadOnlyList<CityVenue> Cities { get; private set; }

        public static ArenaVenues Build(Transform parent)
        {
            var venues = new GameObject("Arenas").AddComponent<ArenaVenues>();
            venues.transform.SetParent(parent, false);
            venues.BuildBattle();
            venues.BuildMonster();
            var cities = new List<CityVenue>();
            foreach (var layout in CityCatalog.Layouts)
            {
                cities.Add(CityVenue.Build(venues.transform, layout));
            }

            venues.Cities = cities;
            return venues;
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
            var floorCentre = centre + Vector3.down * (FloorThickness / 2f);
            var floorScale = new Vector3(floorDiameter, FloorThickness / 2f, floorDiameter);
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
    }
}
