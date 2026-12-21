using System.Linq;
using CarRacer.Core.Arena;
using CarRacer.Game.Arenas;
using NUnit.Framework;
using UnityEngine;

namespace CarRacer.Tests
{
    /// <summary>
    /// Tag's city builds from code and the City Kit, hidden until shown, with its lots and barrier solid.
    /// </summary>
    public class CityVenueTests
    {
        [Test]
        public void TheCityBuildsHiddenWithItsBuildingsBakedAndItsLotsSolid()
        {
            var parent = new GameObject("World").transform;
            try
            {
                var city = CityVenue.Build(parent, CityCatalog.Downtown);
                var renderers = city.GetComponentsInChildren<Renderer>();
                Assert.IsTrue(renderers.All(r => !r.enabled), "hidden");

                var buildings = renderers.Where(r => r.name.StartsWith("City buildings")).ToList();
                Assert.Greater(
                    buildings.Count, CityCatalog.Downtown.Buildings.Count, "a mesh to each lot and stretch of fronts");
                foreach (var building in buildings)
                {
                    Assert.Greater(building.GetComponent<MeshFilter>().sharedMesh.vertexCount, 0, building.name);
                    Assert.IsNotNull(building.sharedMaterial.mainTexture, building.name);
                    Assert.IsNull(building.GetComponent<Collider>(), building.name);
                }

                var lots = city.GetComponentsInChildren<BoxCollider>().Where(c => c.name == "City lot").ToList();
                Assert.AreEqual(CityCatalog.Downtown.Buildings.Count, lots.Count);

                // Standing on the ground, well above a car.
                Assert.IsTrue(lots.All(lot =>
                    lot.size.y > 5f && Mathf.Approximately(lot.transform.position.y, lot.size.y / 2f)));

                Assert.AreEqual(
                    4, city.GetComponentsInChildren<BoxCollider>().Count(c => c.name.StartsWith("City barrier")));
                Assert.IsNotNull(city.transform.Find("City streets").GetComponent<MeshCollider>());
                Assert.IsNull(city.transform.Find("City markings").GetComponent<Collider>());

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
