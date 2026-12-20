using CarRacer.Game.Arenas;
using NUnit.Framework;
using UnityEngine;

namespace CarRacer.Tests
{
    /// <summary>The arenas' floors repeat their texture every few metres, whatever their size.</summary>
    public class SurfacesTests
    {
        // Surfaces.FitDisc counts on this: a point on the cylinder's top is as far from the middle of the texture as it
        // is from the middle of the top, so the texture spans the top once.
        [Test]
        public void ACylindersTopSpreadsItsTextureOnceAcross()
        {
            var cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            try
            {
                var mesh = cylinder.GetComponent<MeshFilter>().sharedMesh;
                var vertices = mesh.vertices;
                var normals = mesh.normals;
                var uvs = mesh.uv;
                int top = 0;
                for (int i = 0; i < vertices.Length; i++)
                {
                    if (normals[i].y > 0.99f)
                    {
                        top++;
                        float fromMiddle = new Vector2(vertices[i].x, vertices[i].z).magnitude;
                        Assert.AreEqual(fromMiddle, (uvs[i] - new Vector2(0.5f, 0.5f)).magnitude, 0.01f, $"vertex {i}");
                    }
                }

                Assert.Greater(top, 3);
            }
            finally
            {
                Object.DestroyImmediate(cylinder);
            }
        }

        [Test]
        public void AFloorRepeatsEveryFewMetresAndKeepsItsMiddleWhateverItsSize()
        {
            var floor = Surfaces.Concrete();
            try
            {
                foreach (float diameter in new[] { 50f, 20f })
                {
                    Surfaces.FitDisc(floor, diameter);
                    Assert.AreEqual(diameter / Surfaces.FloorTileMetres, floor.mainTextureScale.x, 1e-4f);
                    Assert.AreEqual(diameter / Surfaces.FloorTileMetres, floor.mainTextureScale.y, 1e-4f);

                    // The middle of the top, at (0.5, 0.5) on the mesh, shows the same spot of the texture.
                    var middle = floor.mainTextureScale * 0.5f + floor.mainTextureOffset;
                    Assert.AreEqual(0.5f, middle.x, 1e-4f);
                    Assert.AreEqual(0.5f, middle.y, 1e-4f);
                }
            }
            finally
            {
                Object.DestroyImmediate(floor);
            }
        }

        [Test]
        public void APanelSpansTheShareOfAFaceThatShows()
        {
            var wall = new Material(Surfaces.BowlWall());
            try
            {
                Surfaces.FitPanel(wall, 0.9f);

                // A cube's face runs u from 0 to 1 across it: the panel's ends are 0.05 in from each side.
                Assert.AreEqual(0f, 0.05f * wall.mainTextureScale.x + wall.mainTextureOffset.x, 1e-5f);
                Assert.AreEqual(1f, 0.95f * wall.mainTextureScale.x + wall.mainTextureOffset.x, 1e-5f);
                Assert.AreEqual(Vector2.up, new Vector2(wall.mainTextureOffset.y, wall.mainTextureScale.y));
            }
            finally
            {
                Object.DestroyImmediate(wall);
            }
        }
    }
}
