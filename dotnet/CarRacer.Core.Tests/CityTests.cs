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
        private static readonly CityAlley[] NoAlleys = Array.Empty<CityAlley>();

        private static CityLayout Downtown => CityCatalog.Downtown;

        public static IEnumerable<object[]> Cities => TestCities.Names;

        /// <summary>A two-by-one city with the given blocks, to see what it refuses.</summary>
        private static CityLayout Layout(IReadOnlyList<(int, int)> plazas, IReadOnlyList<CityAlley> alleys) =>
            new CityLayout("Test", Vec3.Zero, columns: 2, rows: 1, 30f, 30f, plazas, alleys, towerShare: 0f);

        private static IEnumerable<(int Column, int Row)> Blocks(CityLayout city) =>
            from row in Enumerable.Range(0, city.Rows)
            from column in Enumerable.Range(0, city.Columns)
            select (column, row);

        [Fact]
        public void DowntownIsThreeByThreeBlocksThirtyMetresSquare()
        {
            Assert.Equal(3, Downtown.Columns);
            Assert.Equal(3, Downtown.Rows);
            Assert.InRange(Downtown.Fenced.Width, 140f, 160f);
            Assert.Equal(Downtown.Fenced.Width, Downtown.Fenced.Depth, 3);
            Assert.All(Blocks(Downtown), b => Assert.Equal(30f, Downtown.Block(b.Column, b.Row).Width, 3));
        }

        [Fact]
        public void DowntownsMiddleBlockIsAPlazaWithAnAlleyEitherSideOnTheFountainsLine()
        {
            Assert.Equal(new[] { (1, 1) }, Downtown.Plazas);
            Assert.Equal(new[] { Downtown.Centre }, Downtown.Fountains);
            var withAlleys = Blocks(Downtown).Where(b => Downtown.TryGetAlley(b.Column, b.Row, out _)).ToList();
            Assert.Equal(new[] { (0, 1), (2, 1) }, withAlleys);
            Assert.All(Downtown.Alleys, a => Assert.True(a.AlongX));
            Assert.All(Downtown.Alleys, a => Assert.Equal(Downtown.Centre.Z, Downtown.Ground(a).Middle.Z, 3));
            Assert.Equal(10, Downtown.Buildings.Count);
            Assert.Equal(16 + 6 + 2 * Downtown.Roads.Count(r => r.Width < CityLayout.AlleyWidth), Downtown.Nodes.Count);
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void ACarPastTheBarrierIsPutBackOnTheStreetNearestIt(string name)
        {
            var city = TestCities.Named(name);
            var fenced = city.Fenced;
            float inside = CityLayout.BarrierClearance;
            var middle = fenced.Middle;

            Assert.Null(city.BackInside(middle));
            Assert.Null(city.BackInside(new Vec3(fenced.MaxX - 0.1f, 0.6f, middle.Z)));
            Assert.Equal(
                new Vec3(fenced.MaxX - inside, 0f, middle.Z),
                city.BackInside(new Vec3(fenced.MaxX + 0.1f, 0.6f, middle.Z)));
            Assert.Equal(
                new Vec3(fenced.MinX + inside, 0f, fenced.MinZ + inside),
                city.BackInside(new Vec3(fenced.MinX - 3f, 9f, fenced.MinZ - 5f)));

            // Anywhere along a side, it comes back to where a car can be.
            for (float x = fenced.MinX - 2f; x <= fenced.MaxX + 2f; x += 1f)
            {
                Assert.True(city.IsOpen(city.BackInside(new Vec3(x, 0f, fenced.MinZ - 1f)).Value), $"x {x}");
            }
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void TheBlocksStandInAGridWithStreetsBetweenAndRoundThem(string name)
        {
            var city = TestCities.Named(name);
            var fenced = city.Fenced;
            Assert.Equal(city.Centre, fenced.Middle);
            foreach (var (column, row) in Blocks(city))
            {
                var block = city.Block(column, row);
                Assert.Equal(city.BlockWidth, block.Width, 3);
                Assert.Equal(city.BlockDepth, block.Depth, 3);
                float west = column == 0 ? fenced.MinX : city.Block(column - 1, row).MaxX;
                float south = row == 0 ? fenced.MinZ : city.Block(column, row - 1).MaxZ;
                Assert.Equal(CityLayout.StreetWidth, block.MinX - west, 3);
                Assert.Equal(CityLayout.StreetWidth, block.MinZ - south, 3);
            }

            Assert.Equal(CityLayout.StreetWidth, fenced.MaxX - city.Block(city.Columns - 1, 0).MaxX, 3);
            Assert.Equal(CityLayout.StreetWidth, fenced.MaxZ - city.Block(0, city.Rows - 1).MaxZ, 3);
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void EveryPlazaIsOpenRoundTheFountainInItsMiddle(string name)
        {
            var city = TestCities.Named(name);
            Assert.NotEmpty(city.Plazas);
            Assert.Equal(city.Plazas.Count, city.Plazas.Distinct().Count());
            for (int i = 0; i < city.Plazas.Count; i++)
            {
                var (column, row) = city.Plazas[i];
                Assert.True(city.IsPlaza(column, row));
                Assert.False(city.TryGetAlley(column, row, out _), "a plaza has no alley");
                var plaza = city.Block(column, row);
                Assert.Equal(plaza.Middle, city.Fountains[i]);
                Assert.DoesNotContain(city.Buildings, b => b.Overlaps(plaza));
                for (float x = plaza.MinX; x <= plaza.MaxX; x += 1f)
                {
                    for (float z = plaza.MinZ; z <= plaza.MaxZ; z += 1f)
                    {
                        var point = new Vec3(x, 0f, z);
                        bool inFountain = Vec3.WithinFlat(point, city.Fountains[i], CityLayout.FountainRadius);
                        Assert.Equal(!inFountain, city.IsOpen(point));
                    }
                }
            }
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void BuildingsStandInsideTheBlocksPavementsAndClearOfEachOtherAndTheAlleys(string name)
        {
            var city = TestCities.Named(name);
            var alleys = city.Alleys.Select(city.Ground).ToList();
            int blocks = city.Columns * city.Rows;
            Assert.Equal(blocks - city.Plazas.Count + city.Alleys.Count, city.Buildings.Count);
            foreach (var building in city.Buildings)
            {
                Assert.Contains(
                    Blocks(city), b => Inside(building, city.Block(b.Column, b.Row).Inset(CityLayout.PavementWidth)));
                Assert.DoesNotContain(alleys, alley => alley.Overlaps(building));
                Assert.Single(city.Buildings, other => other.Overlaps(building));
            }
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void AnAlleyCutsThroughTheMiddleOfItsBlockFromStreetToStreet(string name)
        {
            var city = TestCities.Named(name);
            Assert.Equal(city.Alleys.Count, city.Alleys.Select(a => (a.Column, a.Row)).Distinct().Count());
            foreach (var alley in city.Alleys)
            {
                Assert.True(city.TryGetAlley(alley.Column, alley.Row, out var found));
                Assert.Equal(alley.AlongX, found.AlongX);
                var ground = city.Ground(alley);
                var block = city.Block(alley.Column, alley.Row);
                Assert.Equal(block.Middle, ground.Middle);
                Assert.Equal(CityLayout.AlleyWidth, alley.AlongX ? ground.Depth : ground.Width, 3);
                Assert.Equal(alley.AlongX ? block.Width : block.Depth, alley.AlongX ? ground.Width : ground.Depth, 3);
                foreach (float t in new[] { 0.02f, 0.5f, 0.98f })
                {
                    var point = alley.AlongX
                        ? new Vec3(ground.MinX + t * ground.Width, 0f, ground.Middle.Z)
                        : new Vec3(ground.Middle.X, 0f, ground.MinZ + t * ground.Depth);
                    Assert.True(city.IsOpen(point), point.ToString());
                }
            }
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void NothingOutsideTheFenceIsOpen(string name)
        {
            var city = TestCities.Named(name);
            var fenced = city.Fenced;
            Assert.True(city.IsOpen(new Vec3(fenced.MinX + 0.5f, 0f, fenced.MinZ + 0.5f)));
            Assert.False(city.IsOpen(new Vec3(fenced.MinX - 0.5f, 0f, fenced.MinZ + 0.5f)));
            Assert.False(city.IsOpen(new Vec3(fenced.MaxX - 0.5f, 0f, fenced.MaxZ + 0.5f)));
            foreach (var front in city.Fronts)
            {
                Assert.False(front.Overlaps(fenced.Inset(-CityLayout.PavementWidth)), front.ToString());
            }
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void EveryRoadIsClearToDriveAcrossItsWholeWidth(string name)
        {
            var city = TestCities.Named(name);
            foreach (var road in city.Roads)
            {
                var from = city.Nodes[road.From];
                var to = city.Nodes[road.To];
                var along = (to - from).Normalized;
                var across = Vec3.Cross(Vec3.Up, along);
                for (float t = 0f; t <= 1.0001f; t += 0.02f)
                {
                    var point = Vec3.Lerp(from, to, t);
                    foreach (float side in new[] { -1f, 0f, 1f })
                    {
                        var at = point + across * (side * (road.Width / 2f - 0.5f));
                        Assert.True(city.IsOpen(at), $"{at} on the road from {from} to {to}");
                    }
                }
            }
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void TheRoadsJoinEveryNodeWithDeadEndsOnlyIntoGaps(string name)
        {
            var city = TestCities.Named(name);
            var nodes = city.Nodes;
            for (int a = 0; a < nodes.Count; a++)
            {
                Assert.True(city.IsOpen(nodes[a]), nodes[a].ToString());
                for (int b = a + 1; b < nodes.Count; b++)
                {
                    Assert.True(Vec3.Distance(nodes[a], nodes[b]) > 10f, $"{nodes[a]} and {nodes[b]}");
                }
            }

            var links = nodes.Select(_ => new List<int>()).ToList();
            foreach (var road in city.Roads)
            {
                Assert.NotEqual(road.From, road.To);
                Assert.DoesNotContain(road.To, links[road.From]);
                links[road.From].Add(road.To);
                links[road.To].Add(road.From);
            }

            // A way into a gap ends behind the buildings' fronts, straight from the street it opens onto.
            for (int node = 0; node < nodes.Count; node++)
            {
                Assert.InRange(links[node].Count, 1, 5);
                if (links[node].Count == 1)
                {
                    var mouth = nodes[links[node][0]];
                    Assert.Contains(city.Buildings, lot => lot.Contains(nodes[node]));
                    Assert.Equal(2, links[links[node][0]].Count(n => links[n].Count > 1));
                    Assert.True(
                        city.ClearBetween(mouth, nodes[node], Physics.Footprint.Car.HalfWidth),
                        $"{mouth} to {nodes[node]}");
                }
            }

            Assert.Contains(links, l => l.Count == 1);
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

        [Theory]
        [MemberData(nameof(Cities))]
        public void AnAlleyAndEverySideOfAPlazaMeetTheStreetsHalfwayAlongThem(string name)
        {
            var city = TestCities.Named(name);
            foreach (var alley in city.Alleys)
            {
                var ground = city.Ground(alley);
                float reach = (alley.AlongX ? ground.Width : ground.Depth) / 2f + CityLayout.StreetWidth / 2f;
                var along = alley.AlongX ? Vec3.Right : Vec3.Forward;
                int from = NodeAt(city, ground.Middle - along * reach);
                int to = NodeAt(city, ground.Middle + along * reach);
                Assert.Contains(city.Roads, r => r.Width == CityLayout.AlleyWidth && (r.From, r.To) == (from, to));
            }

            for (int i = 0; i < city.Plazas.Count; i++)
            {
                var plaza = city.Block(city.Plazas[i].Column, city.Plazas[i].Row);
                var acrossX = Vec3.Right * (plaza.Width / 2f + CityLayout.StreetWidth / 2f);
                var acrossZ = Vec3.Forward * (plaza.Depth / 2f + CityLayout.StreetWidth / 2f);
                var middle = city.Fountains[i];
                int west = NodeAt(city, middle - acrossX);
                int south = NodeAt(city, middle - acrossZ);
                int east = NodeAt(city, middle + acrossX);
                int north = NodeAt(city, middle + acrossZ);
                var round = new[] { (west, south), (south, east), (east, north), (north, west) };
                Assert.All(round, corner => Assert.Contains(
                    city.Roads, r => r.Width == CityLayout.PlazaPathWidth && (r.From, r.To) == corner));
            }

            // Every node past the junctions is halfway along a street that an alley or a plaza meets.
            int junctions = (city.Columns + 1) * (city.Rows + 1);
            Assert.Equal(junctions, city.Nodes.Take(junctions).Distinct().Count());
            Assert.All(
                city.Roads.Where(r => r.Width < CityLayout.StreetWidth),
                r => Assert.True(r.From >= junctions && r.To >= junctions));
        }

        /// <summary>The node at <paramref name="point"/>, which there must be.</summary>
        private static int NodeAt(CityLayout city, Vec3 point)
        {
            var nodes = city.Nodes
                .Select((node, index) => (node, index))
                .Where(n => Vec3.Distance(n.node, point) < 0.01f);
            return Assert.Single(nodes).index;
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void ItStartsInTheFirstPlazaFacingTheStreet(string name)
        {
            var city = TestCities.Named(name);
            var it = city.StartSlot(0);
            var plaza = city.Block(city.Plazas[0].Column, city.Plazas[0].Row);
            Assert.True(plaza.Contains(it.Position));
            Assert.True(city.IsOpen(it.Position));
            Assert.True(city.IsOpen(it.Position + it.Forward * 15f));
            Assert.False(plaza.Contains(it.Position + it.Forward * 15f));
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void TheRunnersStartAtJunctionsRoundTheEdgeCornersFirstEachFacingAlongTheOuterStreet(string name)
        {
            var city = TestCities.Named(name);
            var edge = city.EdgeJunctions.Select(j => city.Nodes[j]).ToList();
            Assert.Equal(2 * (city.Columns + city.Rows), edge.Count);
            float cornerX = city.Fenced.Width / 2f - CityLayout.StreetWidth / 2f;
            float cornerZ = city.Fenced.Depth / 2f - CityLayout.StreetWidth / 2f;
            var spots = new List<Vec3>();
            for (int slot = 1; slot <= edge.Count; slot++)
            {
                var start = city.StartSlot(slot);
                Assert.Contains(start.Position, edge);
                Assert.DoesNotContain(start.Position, spots);
                spots.Add(start.Position);
                Assert.Equal(1f, start.Forward.Length, 3);
                float pitch = Math.Min(city.BlockWidth, city.BlockDepth) + CityLayout.StreetWidth;
                Assert.True(city.IsOpen(start.Position + start.Forward * (pitch - 1f)), $"slot {slot}");
                var offset = start.Position - city.Centre;
                bool atCorner =
                    Math.Abs(Math.Abs(offset.X) - cornerX) < 0.01f && Math.Abs(Math.Abs(offset.Z) - cornerZ) < 0.01f;
                Assert.Equal(slot <= 4, atCorner);
            }

            Assert.Equal(city.StartSlot(1).Position, city.StartSlot(1 + edge.Count).Position);
            for (int slot = 0; slot < LobbyRoster.MaxPlayers; slot++)
            {
                for (int other = slot + 1; other < LobbyRoster.MaxPlayers; other++)
                {
                    Assert.True(Vec3.Distance(city.StartSlot(slot).Position, city.StartSlot(other).Position) > 20f);
                }
            }
        }

        [Fact]
        public void ACityWithoutAPlazaIsRefused() =>
            Assert.Throws<ArgumentException>(() => Layout(plazas: Array.Empty<(int, int)>(), alleys: NoAlleys));

        [Fact]
        public void ABlockOffTheGridIsRefused()
        {
            Assert.Throws<ArgumentException>(() => Layout(plazas: new[] { (2, 0) }, alleys: NoAlleys));
            Assert.Throws<ArgumentException>(
                () => Layout(plazas: new[] { (0, 0) }, alleys: new[] { new CityAlley(0, -1, alongX: true) }));
        }

        [Fact]
        public void ABlockGivenTwiceIsRefused()
        {
            Assert.Throws<ArgumentException>(() => Layout(plazas: new[] { (0, 0), (0, 0) }, alleys: NoAlleys));
            Assert.Throws<ArgumentException>(
                () => Layout(plazas: new[] { (0, 0) }, alleys: new[] { new CityAlley(0, 0, alongX: false) }));
        }

        [Fact]
        public void TagsArenaIsACityNotTheModesOwn()
        {
            Assert.Throws<ArgumentException>(() => ArenaLayout.CentreFor(GameMode.Tag));
            Assert.Throws<ArgumentException>(() => ArenaLayout.GroundReach(GameMode.Tag));
            Assert.Throws<ArgumentException>(() => ArenaLayout.StartSlotFor(GameMode.Tag, 0));
            Assert.Equal(
                CityCatalog.Layouts.Select(city => city.Name),
                ArenaLayout.Grounds().Select(ground => ground.Name).Skip(2));
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void TheGroundReachesPastTheFronts(string name)
        {
            var city = TestCities.Named(name);
            float reach = city.GroundReach;
            var ground = new GroundRect(-reach, reach, -reach, reach).Moved(city.Centre);
            Assert.All(city.Fronts, f => Assert.True(Inside(f, ground)));
        }

        [Fact]
        public void EveryCityHasItsOwnName()
        {
            Assert.Equal(CityCatalog.Count, CityCatalog.Layouts.Select(city => city.Name).Distinct().Count());
            Assert.Equal(1, CityCatalog.Clamp(1));
            Assert.Equal(0, CityCatalog.Clamp(CityCatalog.Count));
            Assert.Equal(0, CityCatalog.Clamp(-1));
        }

        private static bool Inside(GroundRect inner, GroundRect outer) =>
            inner.MinX >= outer.MinX - 1e-3f && inner.MaxX <= outer.MaxX + 1e-3f && inner.MinZ >= outer.MinZ - 1e-3f && inner.MaxZ <= outer.MaxZ + 1e-3f;
    }

    public class CityMeshBuilderTests
    {
        private static readonly Dictionary<string, CityMesh> Meshes =
            TestCities.All.ToDictionary(city => city.Name, CityMeshBuilder.Build);

        public static IEnumerable<object[]> Cities => TestCities.Names;

        [Theory]
        [MemberData(nameof(Cities))]
        public void TheGroundCoversTheCityOnceOverFromTheFenceToPastTheFronts(string name)
        {
            var city = TestCities.Named(name);
            var mesh = Meshes[name];
            var surfaces = new[] { new Cover(mesh.Asphalt), new Cover(mesh.Paving), new Cover(mesh.Kerbs) };
            var paved = city.Fenced.Inset(-(CityLayout.PavementWidth + CityLayout.FrontsDepth));
            var blocks = Enumerable.Range(0, city.Columns * city.Rows)
                .Select(i => city.Block(i % city.Columns, i / city.Columns)).ToList();
            var alleys = city.Alleys.Select(city.Ground).ToList();
            for (float x = paved.MinX + 0.25f; x < paved.MaxX; x += 0.5f)
            {
                for (float z = paved.MinZ + 0.25f; z < paved.MaxZ; z += 0.5f)
                {
                    var point = new Vec3(x, city.Centre.Y, z);
                    Assert.Equal(1, surfaces.Count(s => s.Covers(point)));
                    if (city.Fenced.Contains(point))
                    {
                        bool street = !blocks.Any(b => b.Contains(point)) || alleys.Any(a => a.Contains(point));
                        Assert.True(street == surfaces[0].Covers(point), $"{point}");
                    }
                }
            }
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void TheGroundIsFlatAndFacesUp(string name)
        {
            var city = Meshes[name];
            foreach (var mesh in new[] { city.Asphalt, city.Paving, city.Kerbs })
            {
                Assert.All(mesh.Vertices, v => Assert.Equal(TestCities.Named(name).Centre.Y, v.Y));
                Assert.All(mesh.Normals, n => Assert.Equal(Vec3.Up, n));
            }
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void TheMarkingsArePaintedJustAboveTheStreetsOffTheJunctionsAndAlleys(string name)
        {
            var city = TestCities.Named(name);
            var asphalt = new Cover(Meshes[name].Asphalt);
            var alleys = city.Alleys.Select(city.Ground).ToList();
            float half = CityLayout.StreetWidth / 2f;
            var paint = Meshes[name].Markings;
            Assert.All(paint.Vertices, v => Assert.Equal(city.Centre.Y + CityMeshBuilder.MarkingLift, v.Y, 4));
            for (int i = 0; i < paint.Triangles.Count; i += 3)
            {
                var middle = (paint.Vertices[paint.Triangles[i]] + paint.Vertices[paint.Triangles[i + 1]] + paint.Vertices[paint.Triangles[i + 2]]) / 3f;
                Assert.True(asphalt.Covers(middle), middle.ToString());
                Assert.DoesNotContain(alleys, a => a.Contains(middle));
                var offset = middle - city.Centre;
                bool inJunction =
                    Enumerable.Range(0, city.Columns + 1).Any(c => Math.Abs(offset.X - city.StreetLineX(c)) < half)
                    && Enumerable.Range(0, city.Rows + 1).Any(r => Math.Abs(offset.Z - city.StreetLineZ(r)) < half);
                Assert.False(inJunction, middle.ToString());
            }
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void EveryStreetBetweenJunctionsHasAZebraCrossingAtEachEndAndADashedLineBetween(string name)
        {
            var city = TestCities.Named(name);
            var paint = new Cover(Meshes[name].Markings);
            float half = CityLayout.StreetWidth / 2f;
            float crossing = half + CityMeshBuilder.CrossingSetback + CityMeshBuilder.CrossingDepth / 2f;

            // Along X, between streets along Z; then along Z, between streets along X.
            var stretches =
                (from row in Enumerable.Range(0, city.Rows + 1)
                 from column in Enumerable.Range(0, city.Columns)
                 select (AlongX: true, Line: city.StreetLineZ(row), From: city.StreetLineX(column),
                     To: city.StreetLineX(column + 1)))
                .Concat(
                    from column in Enumerable.Range(0, city.Columns + 1)
                    from row in Enumerable.Range(0, city.Rows)
                    select (AlongX: false, Line: city.StreetLineX(column), From: city.StreetLineZ(row),
                        To: city.StreetLineZ(row + 1)));

            foreach (var (alongX, line, from, to) in stretches)
            {
                Vec3 At(float along, float across) =>
                    city.Centre + (alongX ? new Vec3(along, 0f, line + across) : new Vec3(line + across, 0f, along));

                // A dash in the middle, or either side of a gap there.
                float period = CityMeshBuilder.DashLength + CityMeshBuilder.DashGap;
                float middle = (from + to) / 2f;
                Assert.True(
                    paint.Covers(At(middle, 0f))
                    || (paint.Covers(At(middle - period / 2f, 0f)) && paint.Covers(At(middle + period / 2f, 0f))),
                    $"a dash at {At(middle, 0f)}");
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

        [Theory]
        [MemberData(nameof(Cities))]
        public void TheCityIsCheapEnoughForAPhone(string name)
        {
            var city = Meshes[name];
            foreach (var mesh in new[] { city.Asphalt, city.Paving, city.Kerbs, city.Markings })
            {
                Assert.InRange(mesh.Vertices.Count, 4, 65535);
                Assert.Equal(mesh.Vertices.Count, mesh.Normals.Count);
                Assert.Equal(mesh.Vertices.Count, mesh.Uvs.Count);
            }

            int triangles = city.Asphalt.TriangleCount + city.Paving.TriangleCount + city.Kerbs.TriangleCount
                + city.Markings.TriangleCount;
            Assert.InRange(triangles, 1, 5000);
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
