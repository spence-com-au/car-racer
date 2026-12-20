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

        private static readonly List<List<PropPlacement>> Chunks = CityScenery.Chunks(Size);

        private static IEnumerable<PropPlacement> All => Chunks.SelectMany(chunk => chunk);

        /// <summary>
        /// The ground a building stands on: its footprint, turned as it is, as the rectangle round it.
        /// </summary>
        private static GroundRect Footprint(PropPlacement p)
        {
            var size = Size(p.Model) * p.Scale;
            bool turned = MathF.Abs(MathF.Sin(p.Yaw)) > 0.5f;
            float halfX = (turned ? size.Z : size.X) / 2f;
            float halfZ = (turned ? size.X : size.Z) / 2f;
            return new GroundRect(
                p.Position.X - halfX, p.Position.X + halfX, p.Position.Z - halfZ, p.Position.Z + halfZ);
        }

        /// <summary>The way a building's shopfront faces: the kit's -z, turned.</summary>
        private static Vec3 Facing(PropPlacement p) => -new Vec3(MathF.Sin(p.Yaw), 0f, MathF.Cos(p.Yaw));

        private static bool Within(GroundRect inner, GroundRect outer) =>
            inner.MinX >= outer.MinX - 0.01f && inner.MaxX <= outer.MaxX + 0.01f
            && inner.MinZ >= outer.MinZ - 0.01f && inner.MaxZ <= outer.MaxZ + 0.01f;

        [Fact]
        public void EveryLotAndEveryStretchOfFrontsIsBuiltOn()
        {
            Assert.Equal(CityLayout.Buildings.Count + 16, Chunks.Count);
            Assert.All(Chunks, chunk => Assert.NotEmpty(chunk));
            Assert.Contains(All, p => CityScenery.Towers.Contains(p.Model));
            Assert.Contains(All, p => CityScenery.Houses.Contains(p.Model));
            Assert.Equal(
                All.Select(p => (p.Model, p.Position)),
                CityScenery.Chunks(Size).SelectMany(c => c).Select(p => (p.Model, p.Position)));
        }

        [Fact]
        public void BuildingsStandSquareOnTheirLotsWithoutOverlapping()
        {
            for (int i = 0; i < Chunks.Count; i++)
            {
                var lot = i < CityLayout.Buildings.Count
                    ? CityLayout.Buildings[i]
                    : CityLayout.Fronts.Single(f => f.Contains(Chunks[i][0].Position));
                foreach (var p in Chunks[i])
                {
                    Assert.Equal(0f, MathF.Sin(2f * p.Yaw), 3);
                    Assert.True(Within(Footprint(p), lot), $"{p.Model} on {Footprint(p)} outside its lot {lot}");
                }
            }

            var footprints = All.Select(Footprint).ToList();
            for (int i = 0; i < footprints.Count; i++)
            {
                for (int j = i + 1; j < footprints.Count; j++)
                {
                    Assert.False(
                        footprints[i].Inset(0.01f).Overlaps(footprints[j]), $"{footprints[i]} and {footprints[j]}");
                }
            }
        }

        [Fact]
        public void EveryShopfrontIsOnAStreet()
        {
            foreach (var p in All)
            {
                var size = Size(p.Model) * p.Scale;
                var front = p.Position + Facing(p) * (size.Z / 2f);

                // On a block, the pavement and then the street; round the outer street, a front faces the city across
                // the pavement outside the fence.
                if (CityLayout.Fenced.Contains(p.Position))
                {
                    var outside = front + Facing(p) * (CityLayout.PavementWidth + 1f);
                    Assert.True(CityLayout.IsOpen(outside), $"{p.Model} at {p.Position}");
                }
                else
                {
                    Assert.True(Vec3.Dot(Facing(p), CityLayout.Centre - p.Position) > 0f, $"{p.Model} at {p.Position}");
                    float across = MathF.Abs(Vec3.Dot(front - CityLayout.Centre, Facing(p)));
                    Assert.Equal(CityLayout.FenceReach + CityLayout.PavementWidth, across, 2);
                }
            }
        }

        [Fact]
        public void StreetsAreLinedWithFewGaps()
        {
            // Along each lot's edges and the fronts, the buildings' widths fill most of the length.
            float frontage = 0f;
            float built = 0f;
            for (int i = 0; i < CityLayout.Buildings.Count; i++)
            {
                var lot = CityLayout.Buildings[i];
                bool beside = lot.Depth < 2f * CityScenery.BlockRowDepth;
                frontage += beside ? lot.Width : 4f * (lot.Width - CityScenery.BlockRowDepth);
                built += Chunks[i].Sum(p => Size(p.Model).X * p.Scale);
            }

            Assert.True(built / frontage > 0.85f, $"{built:0} m built of {frontage:0} m");
            var fronts = Chunks.Skip(CityLayout.Buildings.Count).SelectMany(c => c).Sum(p => Size(p.Model).X * p.Scale);
            float round = 2f * (CityLayout.Fronts[0].Width + CityLayout.Fronts[2].Depth);
            Assert.True(fronts / round > 0.85f, $"{fronts:0} m of fronts round {round:0} m");
        }

        [Fact]
        public void TheCityIsCheapEnoughToDraw()
        {
            int triangles = All.Sum(p => Models[p.Model].TriangleCount);
            Assert.True(triangles < 400_000, $"{triangles} triangles");
            Assert.All(Chunks, chunk => Assert.True(chunk.Sum(p => Models[p.Model].TriangleCount) < 40_000));
        }
    }
}
