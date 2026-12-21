using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CarRacer.Core.Arena;
using CarRacer.Core.Art;
using CarRacer.Core.Numerics;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class CitySceneryTests
    {
        private static readonly Dictionary<string, ObjModel> Models = CityScenery.Houses.Concat(CityScenery.Towers)
            .ToDictionary(name => name, Load);

        private static ObjModel Load(string name) =>
            ObjModel.Parse(File.ReadAllText(ModelFiles.Resolve($"{CityScenery.Folder}/{name}.obj.bytes")));

        private static Vec3 Size(string model) => Models.TryGetValue(model, out var m) ? m.Max - m.Min : Vec3.Zero;

        private static readonly Dictionary<string, List<List<PropPlacement>>> Placed =
            TestCities.All.ToDictionary(city => city.Name, city => CityScenery.Chunks(city));

        public static IEnumerable<object[]> Cities => TestCities.Names;

        private static GroundRect Footprint(PropPlacement p) => CityScenery.Footprint(p);

        /// <summary>The way a building's shopfront faces: the kit's -z, turned.</summary>
        private static Vec3 Facing(PropPlacement p) => CityScenery.Facing(p);

        private static bool Within(GroundRect inner, GroundRect outer) =>
            inner.MinX >= outer.MinX - 0.01f && inner.MaxX <= outer.MaxX + 0.01f
            && inner.MinZ >= outer.MinZ - 0.01f && inner.MaxZ <= outer.MaxZ + 0.01f;

        [Fact]
        public void TheModelsExtentsAreTheirFiles()
        {
            Assert.Equal(Models.Keys.OrderBy(k => k), CityScenery.Extents.Keys.OrderBy(k => k));
            foreach (var (model, extent) in CityScenery.Extents)
            {
                Assert.True((Size(model) - extent).Length < 1e-3f, $"{model}: {Size(model)}, not {extent}");
            }
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void EveryLotAndEveryStretchOfFrontsIsBuiltOn(string name)
        {
            var city = TestCities.Named(name);
            var chunks = Placed[name];
            var all = chunks.SelectMany(chunk => chunk).ToList();
            Assert.True(chunks.Count > city.Buildings.Count + 4, "fronts in more than one stretch a side");
            Assert.All(chunks, chunk => Assert.NotEmpty(chunk));
            Assert.Equal(city.TowerShare > 0f, all.Any(p => CityScenery.Towers.Contains(p.Model)));
            Assert.Contains(all, p => CityScenery.Houses.Contains(p.Model));
            Assert.Equal(
                all.Select(p => (p.Model, p.Position)),
                CityScenery.Chunks(city).SelectMany(c => c).Select(p => (p.Model, p.Position)));
        }

        [Fact]
        public void UptownHasTheMostTowersAndOldTownNone()
        {
            float Towers(CityLayout city)
            {
                var all = Placed[city.Name].SelectMany(chunk => chunk).ToList();
                return (float)all.Count(p => CityScenery.Towers.Contains(p.Model)) / all.Count;
            }

            Assert.Equal(0f, Towers(CityCatalog.OldTown));
            Assert.True(Towers(CityCatalog.Downtown) > 0.1f, $"{Towers(CityCatalog.Downtown):P0} towers downtown");
            Assert.True(
                Towers(CityCatalog.Uptown) > 2f * Towers(CityCatalog.Downtown),
                $"{Towers(CityCatalog.Uptown):P0} towers uptown, {Towers(CityCatalog.Downtown):P0} downtown");
        }

        [Fact]
        public void DowntownsFrontsComeInFourStretchesASide()
        {
            Assert.Equal(CityCatalog.Downtown.Buildings.Count + 16, Placed[CityCatalog.Downtown.Name].Count);
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void BuildingsStandSquareOnTheirLotsWithoutOverlapping(string name)
        {
            var city = TestCities.Named(name);
            var chunks = Placed[name];
            for (int i = 0; i < chunks.Count; i++)
            {
                var lot = i < city.Buildings.Count
                    ? city.Buildings[i]
                    : city.Fronts.Single(f => f.Contains(chunks[i][0].Position));
                foreach (var p in chunks[i])
                {
                    Assert.Equal(0f, MathF.Sin(2f * p.Yaw), 3);
                    Assert.True(Within(Footprint(p), lot), $"{p.Model} on {Footprint(p)} outside its lot {lot}");
                }
            }

            var footprints = chunks.SelectMany(chunk => chunk).Select(Footprint).ToList();
            for (int i = 0; i < footprints.Count; i++)
            {
                for (int j = i + 1; j < footprints.Count; j++)
                {
                    Assert.False(
                        footprints[i].Inset(0.01f).Overlaps(footprints[j]), $"{footprints[i]} and {footprints[j]}");
                }
            }
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void EveryShopfrontIsOnAStreet(string name)
        {
            var city = TestCities.Named(name);
            foreach (var p in Placed[name].SelectMany(chunk => chunk))
            {
                var size = Size(p.Model) * p.Scale;
                var front = p.Position + Facing(p) * (size.Z / 2f);

                // On a block, the pavement and then the street; round the outer street, a front faces the city across
                // the pavement outside the fence.
                if (city.Fenced.Contains(p.Position))
                {
                    var outside = front + Facing(p) * (CityLayout.PavementWidth + 1f);
                    Assert.True(city.IsOpen(outside), $"{p.Model} at {p.Position}");
                }
                else
                {
                    Assert.True(Vec3.Dot(Facing(p), city.Centre - p.Position) > 0f, $"{p.Model} at {p.Position}");
                    float across = MathF.Abs(Vec3.Dot(front - city.Centre, Facing(p)));
                    float fence = MathF.Abs(Facing(p).Z) > 0.5f ? city.Fenced.Depth / 2f : city.Fenced.Width / 2f;
                    Assert.Equal(fence + CityLayout.PavementWidth, across, 2);
                }
            }
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void StreetsAreLinedWithFewGaps(string name)
        {
            // Along each lot's edges and the fronts, the buildings' widths fill most of the length.
            var city = TestCities.Named(name);
            var chunks = Placed[name];
            const float row = CityScenery.BlockRowDepth;
            float frontage = 0f;
            float built = 0f;
            for (int i = 0; i < city.Buildings.Count; i++)
            {
                var lot = city.Buildings[i];
                bool beside = Math.Min(lot.Width, lot.Depth) < 2f * row;
                frontage += beside ? Math.Max(lot.Width, lot.Depth) : 2f * (lot.Width + lot.Depth) - 4f * row;
                built += chunks[i].Sum(p => Size(p.Model).X * p.Scale);
            }

            Assert.True(built / frontage > 0.8f, $"{built:0} m built of {frontage:0} m");
            var fronts = chunks.Skip(city.Buildings.Count).SelectMany(c => c).Sum(p => Size(p.Model).X * p.Scale);
            float round = 2f * (city.Fronts[0].Width + city.Fronts[2].Depth);
            Assert.True(fronts / round > 0.85f, $"{fronts:0} m of fronts round {round:0} m");
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void ACarCanSqueezeBetweenSomeBuildings(string name)
        {
            // Neighbours in a row on a lot, side by side, with more than a car's width between them: on a lot, the
            // buildings facing the same way are one row.
            var city = TestCities.Named(name);
            float car = 2f * Physics.Footprint.Car.HalfWidth + 0.2f;
            int ways = 0;
            foreach (var chunk in Placed[name].Take(city.Buildings.Count))
            {
                foreach (var a in chunk)
                {
                    foreach (var b in chunk.Where(b => Vec3.Dot(Facing(a), Facing(b)) > 0.99f))
                    {
                        // Along the row, with nothing of it in the gap.
                        bool alongX = MathF.Abs(Facing(a).Z) > 0.5f;
                        float Along(PropPlacement p) => alongX ? p.Position.X : p.Position.Z;
                        var (fa, fb) = (Footprint(a), Footprint(b));
                        float gap = alongX ? fb.MinX - fa.MaxX : fb.MinZ - fa.MaxZ;
                        bool next = !chunk.Any(c =>
                            Vec3.Dot(Facing(a), Facing(c)) > 0.99f && Along(c) > Along(a) && Along(c) < Along(b));
                        if (gap > car && next)
                        {
                            ways++;
                        }
                    }
                }
            }

            Assert.True(ways >= 10, $"{ways} gaps a car fits through");
        }

        [Theory]
        [MemberData(nameof(Cities))]
        public void TheCityIsCheapEnoughToDraw(string name)
        {
            var chunks = Placed[name];
            int triangles = chunks.SelectMany(chunk => chunk).Sum(p => Models[p.Model].TriangleCount);
            Assert.True(triangles < 400_000, $"{triangles} triangles");
            Assert.All(chunks, chunk => Assert.True(chunk.Sum(p => Models[p.Model].TriangleCount) < 40_000));
        }
    }
}
