using System.Linq;
using CarRacer.Core.Arena;
using CarRacer.Game.Arenas;
using NUnit.Framework;
using UnityEngine;

namespace CarRacer.Tests
{
    /// <summary>
    /// Each of Tag's cities builds from code and the City Kit, hidden until shown, with its buildings and barrier
    /// solid.
    /// </summary>
    public class CityVenueTests
    {
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void TheCityBuildsHiddenWithItsBuildingsBakedAndSolid(int index)
        {
            var layout = CityCatalog.Layouts[index];
            var parent = new GameObject("World").transform;
            try
            {
                var city = CityVenue.Build(parent, layout);
                var renderers = city.GetComponentsInChildren<Renderer>();
                Assert.IsTrue(renderers.All(r => !r.enabled), "hidden");

                var buildings = renderers.Where(r => r.name.StartsWith("City buildings")).ToList();
                Assert.Greater(buildings.Count, layout.Buildings.Count, "a mesh to each lot and stretch of fronts");
                foreach (var building in buildings)
                {
                    Assert.Greater(building.GetComponent<MeshFilter>().sharedMesh.vertexCount, 0, building.name);
                    Assert.IsNotNull(building.sharedMaterial.mainTexture, building.name);
                    Assert.IsNull(building.GetComponent<Collider>(), building.name);
                }

                // Each building solid on its own, so a car can squeeze between two, standing on the ground well above
                // a car.
                var solids = city.GetComponentsInChildren<BoxCollider>().Where(c => c.name == "City building").ToList();
                Assert.Greater(solids.Count, buildings.Count, "a box to each building, several to a mesh");
                Assert.IsTrue(solids.All(solid =>
                    solid.size.y > 5f && Mathf.Approximately(solid.transform.position.y, solid.size.y / 2f)));

                Assert.AreEqual(
                    4, city.GetComponentsInChildren<BoxCollider>().Count(c => c.name.StartsWith("City barrier")));
                Assert.AreEqual(
                    layout.Fountains.Count,
                    city.GetComponentsInChildren<MeshCollider>().Count(c => c.name == "Fountain wall"));
                Assert.IsNotNull(city.transform.Find("City streets").GetComponent<MeshCollider>());
                Assert.IsNull(city.transform.Find("City markings").GetComponent<Collider>());

                // A side of the barrier runs the whole length of each side of the fence, just outside it.
                Physics.SyncTransforms();
                var fenced = layout.Fenced;
                var barriers = city.GetComponentsInChildren<BoxCollider>()
                    .Where(c => c.name.StartsWith("City barrier"))
                    .Select(c => c.bounds)
                    .ToList();
                bool AlongX(Bounds b) => b.min.x <= fenced.MinX + 0.01f && b.max.x >= fenced.MaxX - 0.01f;
                bool AlongZ(Bounds b) => b.min.z <= fenced.MinZ + 0.01f && b.max.z >= fenced.MaxZ - 0.01f;
                Assert.IsTrue(barriers.Any(b => Mathf.Abs(b.min.z - fenced.MaxZ) < 0.01f && AlongX(b)), "north");
                Assert.IsTrue(barriers.Any(b => Mathf.Abs(b.max.z - fenced.MinZ) < 0.01f && AlongX(b)), "south");
                Assert.IsTrue(barriers.Any(b => Mathf.Abs(b.min.x - fenced.MaxX) < 0.01f && AlongZ(b)), "east");
                Assert.IsTrue(barriers.Any(b => Mathf.Abs(b.max.x - fenced.MinX) < 0.01f && AlongZ(b)), "west");

                city.Show(true);
                Assert.IsTrue(renderers.All(r => r.enabled), "shown");
            }
            finally
            {
                Object.DestroyImmediate(parent.gameObject);
            }
        }
    }
}
