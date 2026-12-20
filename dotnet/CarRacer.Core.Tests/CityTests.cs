using System;
using System.Collections.Generic;
using System.Linq;
using CarRacer.Core.Arena;
using CarRacer.Core.Numerics;
using CarRacer.Core.Session;
using CarRacer.Core.Track;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class CityLayoutTests
    {
        private static IEnumerable<(int Column, int Row)> Blocks() =>
            from row in Enumerable.Range(0, CityLayout.BlocksAcross)
            from column in Enumerable.Range(0, CityLayout.BlocksAcross)
            select (column, row);

        [Fact]
        public void TheCityIsThreeByThreeBlocksWithStreetsBetweenAndRoundThem()
        {
            var fenced = CityLayout.Fenced;
            Assert.InRange(fenced.Width, 140f, 160f);
            Assert.Equal(fenced.Width, fenced.Depth, 3);
            Assert.Equal(CityLayout.Centre, fenced.Middle);
            foreach (var (column, row) in Blocks())
            {
                var block = CityLayout.Block(column, row);
                Assert.Equal(CityLayout.BlockSize, block.Width, 3);
                Assert.Equal(CityLayout.BlockSize, block.Depth, 3);
                float west = column == 0 ? fenced.MinX : CityLayout.Block(column - 1, row).MaxX;
                float south = row == 0 ? fenced.MinZ : CityLayout.Block(column, row - 1).MaxZ;
                Assert.Equal(CityLayout.StreetWidth, block.MinX - west, 3);
                Assert.Equal(CityLayout.StreetWidth, block.MinZ - south, 3);
            }

            Assert.Equal(CityLayout.StreetWidth, fenced.MaxX - CityLayout.Block(2, 0).MaxX, 3);
            Assert.Equal(CityLayout.StreetWidth, fenced.MaxZ - CityLayout.Block(0, 2).MaxZ, 3);
        }

        [Fact]
        public void TheMiddleBlockIsAnOpenPlazaRoundAFountain()
        {
            Assert.True(CityLayout.IsPlaza(1, 1));
            Assert.Single(Blocks(), b => CityLayout.IsPlaza(b.Column, b.Row));
            var plaza = CityLayout.Block(1, 1);
            Assert.Equal(CityLayout.Centre, plaza.Middle);
            Assert.DoesNotContain(CityLayout.Buildings, b => b.Overlaps(plaza));
            Assert.False(CityLayout.IsOpen(CityLayout.Centre));
            for (float x = plaza.MinX; x <= plaza.MaxX; x += 1f)
            {
                for (float z = plaza.MinZ; z <= plaza.MaxZ; z += 1f)
                {
                    var point = new Vec3(x, 0f, z);
                    Assert.Equal(!Vec3.WithinFlat(point, CityLayout.Centre, CityLayout.FountainRadius), CityLayout.IsOpen(point));
                }
            }
        }

        [Fact]
        public void BuildingsStandInsideTheBlocksPavementsAndClearOfEachOtherAndTheAlleys()
        {
            var alleys = Blocks().Where(b => CityLayout.HasAlley(b.Column, b.Row)).Select(b => CityLayout.Alley(b.Column)).ToList();
            Assert.Equal(10, CityLayout.Buildings.Count);
            foreach (var building in CityLayout.Buildings)
            {
                Assert.Contains(Blocks(), b => Inside(building, CityLayout.Block(b.Column, b.Row).Inset(CityLayout.PavementWidth)));
                Assert.DoesNotContain(alleys, alley => alley.Overlaps(building));
                Assert.Single(CityLayout.Buildings, other => other.Overlaps(building));
            }
        }

        [Fact]
        public void AnAlleyCutsThroughEachBlockBesideThePlazaFromStreetToStreetOnTheFountainsLine()
        {
            var withAlleys = Blocks().Where(b => CityLayout.HasAlley(b.Column, b.Row)).ToList();
            Assert.Equal(new[] { (0, 1), (2, 1) }, withAlleys);
            foreach (var (column, row) in withAlleys)
            {
                var alley = CityLayout.Alley(column);
                var block = CityLayout.Block(column, row);
                Assert.Equal(CityLayout.AlleyWidth, alley.Depth, 3);
                Assert.Equal(block.MinX, alley.MinX, 3);
                Assert.Equal(block.MaxX, alley.MaxX, 3);
                Assert.Equal(CityLayout.Centre.Z, alley.Middle.Z, 3);
                for (float x = alley.MinX - 1f; x <= alley.MaxX + 1f; x += 0.5f)
                {
                    Assert.True(CityLayout.IsOpen(new Vec3(x, 0f, alley.MinZ + 0.2f)), $"{x} in {alley}");
                    Assert.True(CityLayout.IsOpen(new Vec3(x, 0f, alley.MaxZ - 0.2f)), $"{x} in {alley}");
                }
            }
        }

        [Fact]
        public void NothingOutsideTheFenceIsOpen()
        {
            var fenced = CityLayout.Fenced;
            Assert.True(CityLayout.IsOpen(new Vec3(fenced.MinX + 0.5f, 0f, fenced.MinZ + 0.5f)));
            Assert.False(CityLayout.IsOpen(new Vec3(fenced.MinX - 0.5f, 0f, fenced.MinZ + 0.5f)));
            Assert.False(CityLayout.IsOpen(new Vec3(fenced.MaxX - 0.5f, 0f, fenced.MaxZ + 0.5f)));
            foreach (var front in CityLayout.Fronts)
            {
                Assert.False(front.Overlaps(fenced.Inset(-CityLayout.PavementWidth)), front.ToString());
            }
        }

        [Fact]
        public void EveryRoadIsClearToDriveAcrossItsWholeWidth()
        {
            foreach (var road in CityLayout.Roads)
            {
                var from = CityLayout.Nodes[road.From];
                var to = CityLayout.Nodes[road.To];
                var along = (to - from).Normalized;
                var across = Vec3.Cross(Vec3.Up, along);
                for (float t = 0f; t <= 1.0001f; t += 0.02f)
                {
                    var point = Vec3.Lerp(from, to, t);
                    foreach (float side in new[] { -1f, 0f, 1f })
                    {
                        var at = point + across * (side * (road.Width / 2f - 0.5f));
                        Assert.True(CityLayout.IsOpen(at), $"{at} on the road from {from} to {to}");
                    }
                }
            }
        }

        [Fact]
        public void TheRoadsJoinEveryNodeWithoutDeadEnds()
        {
            var nodes = CityLayout.Nodes;
            Assert.Equal(CityLayout.StreetsAcross * CityLayout.StreetsAcross + 6, nodes.Count);
            for (int a = 0; a < nodes.Count; a++)
            {
                Assert.True(CityLayout.IsOpen(nodes[a]), nodes[a].ToString());
                for (int b = a + 1; b < nodes.Count; b++)
                {
                    Assert.True(Vec3.Distance(nodes[a], nodes[b]) > 10f, $"{nodes[a]} and {nodes[b]}");
                }
            }

            var links = nodes.Select(_ => new List<int>()).ToList();
            foreach (var road in CityLayout.Roads)
            {
                Assert.NotEqual(road.From, road.To);
                Assert.DoesNotContain(road.To, links[road.From]);
                links[road.From].Add(road.To);
                links[road.To].Add(road.From);
            }

            Assert.All(links, l => Assert.InRange(l.Count, 2, 5));
            var reached = new HashSet<int> { 0 };
            var queue = new Queue<int>(reached);
            while (queue.Count > 0)
            {
                foreach (int next in links[queue.Dequeue()].Where(reached.Add))
                {
                    queue.Enqueue(next);
                }
            }

            Assert.Equal(nodes.Count, reached.Count);
        }

        [Fact]
        public void ItStartsInThePlazaFacingTheStreet()
        {
            var it = CityLayout.StartSlot(0);
            Assert.True(CityLayout.Block(1, 1).Contains(it.Position));
            Assert.True(CityLayout.IsOpen(it.Position));
            Assert.True(CityLayout.IsOpen(it.Position + it.Forward * 15f));
            Assert.False(CityLayout.Block(1, 1).Contains(it.Position + it.Forward * 15f));
        }

        [Fact]
        public void TheRunnersStartAtJunctionsRoundTheEdgeCornersFirstEachFacingAlongTheOuterStreet()
        {
            var edge = CityLayout.EdgeJunctions.Select(j => CityLayout.Nodes[j]).ToList();
            Assert.Equal(12, edge.Count);
            float corner = CityLayout.FenceReach - CityLayout.StreetWidth / 2f;
            var spots = new List<Vec3>();
            for (int slot = 1; slot <= edge.Count; slot++)
            {
                var start = CityLayout.StartSlot(slot);
                Assert.Contains(start.Position, edge);
                Assert.DoesNotContain(start.Position, spots);
                spots.Add(start.Position);
                Assert.Equal(1f, start.Forward.Length, 3);
                Assert.True(CityLayout.IsOpen(start.Position + start.Forward * (CityLayout.StreetPitch - 1f)), $"slot {slot}");
                var offset = start.Position - CityLayout.Centre;
                bool atCorner = Math.Abs(Math.Abs(offset.X) - corner) < 0.01f && Math.Abs(Math.Abs(offset.Z) - corner) < 0.01f;
                Assert.Equal(slot <= 4, atCorner);
            }

            Assert.Equal(CityLayout.StartSlot(1).Position, CityLayout.StartSlot(1 + edge.Count).Position);
        }

        [Fact]
        public void TagsArenaIsTheCity()
        {
            Assert.Contains(GameMode.Tag, ArenaLayout.Arenas);
            Assert.Equal(CityLayout.Centre, ArenaLayout.CentreFor(GameMode.Tag));
            Assert.Equal(CityLayout.FenceReach, ArenaLayout.StartRadiusFor(GameMode.Tag));
            var reach = ArenaLayout.GroundReach(GameMode.Tag);
            Assert.All(CityLayout.Fronts, f => Assert.True(Inside(f, new GroundRect(-reach, reach, -reach, reach).Moved(CityLayout.Centre))));
            for (int slot = 0; slot < LobbyRoster.MaxPlayers; slot++)
            {
                var start = ArenaLayout.StartSlotFor(GameMode.Tag, slot);
                Assert.Equal(CityLayout.StartSlot(slot).Position, start.Position);
                for (int other = slot + 1; other < LobbyRoster.MaxPlayers; other++)
                {
                    Assert.True(Vec3.Distance(start.Position, ArenaLayout.StartSlotFor(GameMode.Tag, other).Position) > 20f);
                }
            }
        }

        private static bool Inside(GroundRect inner, GroundRect outer) =>
            inner.MinX >= outer.MinX - 1e-3f && inner.MaxX <= outer.MaxX + 1e-3f && inner.MinZ >= outer.MinZ - 1e-3f && inner.MaxZ <= outer.MaxZ + 1e-3f;
    }

    public class CityMeshBuilderTests
    {
        private static readonly CityMesh City = CityMeshBuilder.Build();

        [Fact]
        public void TheGroundCoversTheCityOnceOverFromTheFenceToPastTheFronts()
        {
            var surfaces = new[] { new Cover(City.Asphalt), new Cover(City.Paving), new Cover(City.Kerbs) };
            float reach = CityLayout.FenceReach + CityLayout.PavementWidth + CityLayout.FrontsDepth;
            var fenced = CityLayout.Fenced;
            var alleys = new[] { CityLayout.Alley(0), CityLayout.Alley(2) };
            for (float dx = -reach + 0.25f; dx < reach; dx += 0.5f)
            {
                for (float dz = -reach + 0.25f; dz < reach; dz += 0.5f)
                {
                    var point = CityLayout.Centre + new Vec3(dx, 0f, dz);
                    Assert.Equal(1, surfaces.Count(s => s.Covers(point)));
                    if (fenced.Contains(point))
                    {
                        bool inBlock = Enumerable.Range(0, 9).Any(i => CityLayout.Block(i % 3, i / 3).Contains(point));
                        bool street = !inBlock || alleys.Any(a => a.Contains(point));
                        Assert.True(street == surfaces[0].Covers(point), $"{point}");
                    }
                }
            }
        }

        [Fact]
        public void TheGroundIsFlatAndFacesUp()
        {
            foreach (var mesh in new[] { City.Asphalt, City.Paving, City.Kerbs })
            {
                Assert.All(mesh.Vertices, v => Assert.Equal(CityLayout.Centre.Y, v.Y));
                Assert.All(mesh.Normals, n => Assert.Equal(Vec3.Up, n));
            }
        }

        [Fact]
        public void TheMarkingsArePaintedJustAboveTheStreetsOffTheJunctionsAndAlleys()
        {
            var asphalt = new Cover(City.Asphalt);
            var alleys = new[] { CityLayout.Alley(0), CityLayout.Alley(2) };
            float half = CityLayout.StreetWidth / 2f;
            var paint = City.Markings;
            Assert.All(paint.Vertices, v => Assert.Equal(CityLayout.Centre.Y + CityMeshBuilder.MarkingLift, v.Y, 4));
            for (int i = 0; i < paint.Triangles.Count; i += 3)
            {
                var middle = (paint.Vertices[paint.Triangles[i]] + paint.Vertices[paint.Triangles[i + 1]] + paint.Vertices[paint.Triangles[i + 2]]) / 3f;
                Assert.True(asphalt.Covers(middle), middle.ToString());
                Assert.DoesNotContain(alleys, a => a.Contains(middle));
                var offset = middle - CityLayout.Centre;
                bool inJunction = Enumerable.Range(0, CityLayout.StreetsAcross).Any(c => Math.Abs(offset.X - CityLayout.StreetLine(c)) < half)
                    && Enumerable.Range(0, CityLayout.StreetsAcross).Any(r => Math.Abs(offset.Z - CityLayout.StreetLine(r)) < half);
                Assert.False(inJunction, middle.ToString());
            }
        }

        [Fact]
        public void EveryStreetBetweenJunctionsHasAZebraCrossingAtEachEndAndADashedLineBetween()
        {
            var paint = new Cover(City.Markings);
            float half = CityLayout.StreetWidth / 2f;
            float crossing = half + CityMeshBuilder.CrossingSetback + CityMeshBuilder.CrossingDepth / 2f;
            for (int street = 0; street < CityLayout.StreetsAcross; street++)
            {
                for (int block = 0; block < CityLayout.BlocksAcross; block++)
                {
                    float from = CityLayout.StreetLine(block);
                    float to = CityLayout.StreetLine(block + 1);
                    float line = CityLayout.StreetLine(street);
                    foreach (bool alongX in new[] { true, false })
                    {
                        Vec3 At(float along, float across) => CityLayout.Centre + (alongX ? new Vec3(along, 0f, line + across) : new Vec3(line + across, 0f, along));

                        Assert.True(paint.Covers(At((from + to) / 2f, 0f)), $"a dash at {At((from + to) / 2f, 0f)}");
                        foreach (float end in new[] { from + crossing, to - crossing })
                        {
                            int stripes = 0;
                            bool wasPainted = false;
                            for (float across = -half; across <= half; across += 0.05f)
                            {
                                bool painted = paint.Covers(At(end, across));
                                stripes += painted && !wasPainted ? 1 : 0;
                                wasPainted = painted;
                            }

                            Assert.InRange(stripes, 6, 12);
                        }
                    }
                }
            }
        }

        [Fact]
        public void TheCityIsCheapEnoughForAPhone()
        {
            foreach (var mesh in new[] { City.Asphalt, City.Paving, City.Kerbs, City.Markings })
            {
                Assert.InRange(mesh.Vertices.Count, 4, 65535);
                Assert.Equal(mesh.Vertices.Count, mesh.Normals.Count);
                Assert.Equal(mesh.Vertices.Count, mesh.Uvs.Count);
            }

            Assert.InRange(City.Asphalt.TriangleCount + City.Paving.TriangleCount + City.Kerbs.TriangleCount + City.Markings.TriangleCount, 1, 5000);
        }

        /// <summary>Whether a flat mesh's triangles cover a point, seen from above.</summary>
        private sealed class Cover
        {
            private readonly List<(Vec3 A, Vec3 B, Vec3 C, GroundRect Bounds)> _triangles = new List<(Vec3, Vec3, Vec3, GroundRect)>();

            public Cover(MeshData mesh)
            {
                for (int i = 0; i < mesh.Triangles.Count; i += 3)
                {
                    var a = mesh.Vertices[mesh.Triangles[i]];
                    var b = mesh.Vertices[mesh.Triangles[i + 1]];
                    var c = mesh.Vertices[mesh.Triangles[i + 2]];
                    var bounds = new GroundRect(
                        Math.Min(a.X, Math.Min(b.X, c.X)), Math.Max(a.X, Math.Max(b.X, c.X)),
                        Math.Min(a.Z, Math.Min(b.Z, c.Z)), Math.Max(a.Z, Math.Max(b.Z, c.Z)));
                    _triangles.Add((a, b, c, bounds));
                }
            }

            public bool Covers(Vec3 point)
            {
                foreach (var (a, b, c, bounds) in _triangles)
                {
                    if (bounds.Contains(point) && Inside(point, a, b, c))
                    {
                        return true;
                    }
                }

                return false;
            }

            private static bool Inside(Vec3 p, Vec3 a, Vec3 b, Vec3 c)
            {
                float d1 = Side(p, a, b);
                float d2 = Side(p, b, c);
                float d3 = Side(p, c, a);
                bool negative = d1 < 0f || d2 < 0f || d3 < 0f;
                bool positive = d1 > 0f || d2 > 0f || d3 > 0f;
                return !(negative && positive);
            }

            private static float Side(Vec3 p, Vec3 a, Vec3 b) => (p.X - b.X) * (a.Z - b.Z) - (a.X - b.X) * (p.Z - b.Z);
        }
    }
}
