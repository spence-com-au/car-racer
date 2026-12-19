using System.Linq;
using CarRacer.Core.Numerics;
using CarRacer.Core.Track;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class GroundMeshBuilderTests
    {
        [Fact]
        public void AGridCoversItsAreaFlatInCellsNoBiggerThanTheLimit()
        {
            var mesh = GroundMeshBuilder.Build(-100f, 50f, 10f, 75f, -0.05f);

            Assert.All(mesh.Vertices, v => Assert.Equal(-0.05f, v.Y));
            Assert.Equal(-100f, mesh.Vertices.Min(v => v.X));
            Assert.Equal(50f, mesh.Vertices.Max(v => v.X));
            Assert.Equal(10f, mesh.Vertices.Min(v => v.Z));
            Assert.Equal(75f, mesh.Vertices.Max(v => v.Z));
            Assert.All(mesh.Normals, n => Assert.Equal(Vec3.Up, n));

            double area = 0;
            for (int t = 0; t < mesh.Triangles.Count; t += 3)
            {
                var a = mesh.Vertices[mesh.Triangles[t]];
                var b = mesh.Vertices[mesh.Triangles[t + 1]];
                var c = mesh.Vertices[mesh.Triangles[t + 2]];
                var normal = Vec3.Cross(b - a, c - a);
                Assert.True(normal.Y > 0f, $"triangle {t / 3} faces {normal}");
                area += normal.Y / 2.0;
                foreach (var (p, q) in new[] { (a, b), (b, c), (c, a) })
                {
                    Assert.True(System.Math.Abs(p.X - q.X) <= GroundMeshBuilder.CellMetres + 1e-3f, $"{p} to {q}");
                    Assert.True(System.Math.Abs(p.Z - q.Z) <= GroundMeshBuilder.CellMetres + 1e-3f, $"{p} to {q}");
                }
            }

            Assert.Equal(150.0 * 65.0, area, 1);
        }

        [Fact]
        public void ItsTextureRunsAUnitAMetre()
        {
            var mesh = GroundMeshBuilder.Build(-100f, 50f, 10f, 75f, 0f);
            for (int i = 0; i < mesh.Vertices.Count; i++)
            {
                Assert.Equal(new Vec2(mesh.Vertices[i].X, mesh.Vertices[i].Z), mesh.Uvs[i]);
            }
        }

        [Fact]
        public void TheWholeScenesGroundIsCheapEnoughForAPhone()
        {
            var (minX, maxX, minZ, maxZ) = TrackCatalog.WorldGround();
            var mesh = GroundMeshBuilder.Build(minX, maxX, minZ, maxZ, 0f);
            Assert.InRange(mesh.Vertices.Count, 1, 65535);
            Assert.InRange(mesh.TriangleCount, 1, 20_000);
        }
    }
}
