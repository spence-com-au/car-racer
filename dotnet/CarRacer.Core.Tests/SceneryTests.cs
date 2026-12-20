using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CarRacer.Core.Art;
using CarRacer.Core.Numerics;
using CarRacer.Core.Platform;
using CarRacer.Core.Track;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class SceneryTests
    {
        private static readonly Dictionary<string, ObjModel> Models = LoadModels();

        private static Dictionary<string, ObjModel> LoadModels()
        {
            var models = new Dictionary<string, ObjModel>();
            foreach (string name in TrackScenery.Models)
            {
                models[name] = ObjModel.Parse(File.ReadAllText(ModelFiles.Resolve(name + ".obj.bytes")));
            }

            foreach (string name in SpaceModels.All)
            {
                models[name] = SpaceModels.Build(name);
            }

            models[LakeModels.Lighthouse] = LakeModels.Build(LakeModels.Lighthouse);
            return models;
        }

        private static float Width(string name) => Models[name].Max.X - Models[name].Min.X;

        public static IEnumerable<object[]> Tracks() => Enumerable.Range(0, TrackCatalog.Layouts.Count).Select(i => new object[] { i });

        private static bool InSpace(int track) => TrackCatalog.Layouts[track].Definition.Setting == TrackSetting.Space;

        private static bool OnWater(int track) => TrackCatalog.Layouts[track].Definition.Setting == TrackSetting.Water;

        /// <summary>The scenery of track <paramref name="track"/>, in its own setting.</summary>
        private static List<PropPlacement> Place(int track, float treeShare = 1f, bool pit = false)
        {
            var layout = TrackCatalog.Layouts[track];
            return TrackScenery.Place(
                layout.Spline, Width, treeShare, pit ? layout.PitLane : null, layout.Definition.Setting);
        }

        /// <summary>
        /// The pieces scattered round a track, fewer on Low quality: trees, asteroids in space or rocks on the water.
        /// </summary>
        private static bool Scattered(PropPlacement p) => p.Model is TrackScenery.TreeLarge or TrackScenery.TreeSmall
            or SpaceModels.Asteroid or SpaceModels.RoundAsteroid;

        [Theory]
        [MemberData(nameof(Tracks))]
        public void EveryTrackGetsAGantryAndPlentyOfScenery(int track)
        {
            var spline = TrackCatalog.Layouts[track].Spline;
            var placements = Place(track);
            Assert.Single(placements, p => p.Model == TrackScenery.Gantry);
            Assert.True(placements.Count(Scattered) > 20, $"track {track}");

            // The gantry spans the road at the start line, a metre past each wall.
            var gantry = placements.Single(p => p.Model == TrackScenery.Gantry);
            var start = spline.SampleAtDistance(0f);
            Assert.True(gantry.Position.ApproximatelyEquals(start.Position));
            Assert.Equal(start.Width + 2f, Width(TrackScenery.Gantry) * gantry.Scale, 3);
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void SceneryStaysClearOfEveryPartOfTheRoad(int track)
        {
            var spline = TrackCatalog.Layouts[track].Spline;
            var road = spline.SampleEvenly(1f);
            foreach (var p in Place(track).Where(p => p.Model != TrackScenery.Gantry))
            {
                foreach (var s in road)
                {
                    float dx = s.Position.X - p.Position.X;
                    float dz = s.Position.Z - p.Position.Z;
                    Assert.True(MathF.Sqrt(dx * dx + dz * dz) > s.Width / 2f + TrackScenery.Clearance, $"{p.Model} at {p.Position} on track {track}");
                }
            }
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void TheGantrySpansThePitLaneTooAndSceneryKeepsClearOfIt(int track)
        {
            var layout = TrackCatalog.Layouts[track];
            var pit = layout.PitLane;
            var placements = Place(track, pit: true);
            var gantry = placements.Single(p => p.Model == TrackScenery.Gantry);
            var start = layout.Spline.SampleAtDistance(0f);
            float pitWidth = pit.WidthAt(0f);
            Assert.True(gantry.Position.ApproximatelyEquals(start.Position + pit.Across(start) * (pitWidth / 2f)));
            Assert.Equal(start.Width + pitWidth + 2f, Width(TrackScenery.Gantry) * gantry.Scale, 3);

            foreach (var p in placements.Where(p => p.Model != TrackScenery.Gantry))
            {
                for (float along = 0f; along <= pit.Length; along += 1f)
                {
                    float distance = pit.Entry + along;
                    float apart = (pit.CentreAt(distance) - p.Position).Flattened.Length;
                    Assert.True(apart > pit.WidthAt(distance) / 2f + TrackScenery.Clearance,
                        $"{p.Model} at {p.Position} on track {track}, {along:0} m along the pit lane");
                }
            }
        }

        private static float Radius(PropPlacement p)
        {
            switch (p.Model)
            {
                case TrackScenery.StandModel:
                    return TrackScenery.StandRadius;
                case TrackScenery.TowerRed:
                case TrackScenery.TowerGreen:
                    return TrackScenery.TowerRadius;
                case SpaceModels.Asteroid:
                case SpaceModels.RoundAsteroid:
                    return p.Scale * SpaceModels.AsteroidRadius;
                case var model when SpaceModels.Spacecraft.Contains(model):
                    return SpaceModels.SpacecraftRadius;
                case LakeModels.Lighthouse:
                    return LakeModels.LighthouseRadius;
                default:
                    return p.Scale * TrackScenery.TreeRadiusPerScale;
            }
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void SceneryNeverOverlapsOtherScenery(int track)
        {
            var pieces = Place(track).Where(p => p.Model != TrackScenery.Gantry).ToList();
            for (int i = 0; i < pieces.Count; i++)
            {
                for (int j = i + 1; j < pieces.Count; j++)
                {
                    float dx = pieces[i].Position.X - pieces[j].Position.X;
                    float dz = pieces[i].Position.Z - pieces[j].Position.Z;
                    float reach = Radius(pieces[i]) + Radius(pieces[j]);
                    Assert.True(dx * dx + dz * dz >= reach * reach, $"{pieces[i].Model} at {pieces[i].Position} and {pieces[j].Model} at {pieces[j].Position} on track {track}");
                }
            }
        }

        [Fact]
        public void SomeTracksHaveRaisedOrSunkenRoad()
        {
            Assert.Contains(
                Enumerable.Range(0, TrackCatalog.Layouts.Count),
                track => TrackCatalog.Layouts[track].Spline.SampleEvenly(1f).Any(s => Math.Abs(s.Position.Y) > TrackScenery.MaxRoadHeight));
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void SceneryStaysAwayFromRaisedAndSunkenRoad(int track)
        {
            // In space the scenery floats, with no ground to look wrong.
            if (InSpace(track))
            {
                return;
            }

            var spline = TrackCatalog.Layouts[track].Spline;

            // Sampled every 4 m, as placement does; a finer sample finds slivers of height that it never saw.
            var uneven = spline.SampleEvenly(4f).Where(s => Math.Abs(s.Position.Y) > TrackScenery.MaxRoadHeight).ToList();
            foreach (var p in Place(track).Where(p => p.Model != TrackScenery.Gantry))
            {
                foreach (var s in uneven)
                {
                    float dx = s.Position.X - p.Position.X;
                    float dz = s.Position.Z - p.Position.Z;
                    float near = s.Width / 2f + TrackScenery.Clearance + Radius(p) + 10f;
                    Assert.True(dx * dx + dz * dz >= near * near, $"{p.Model} at {p.Position} on track {track}");
                }
            }
        }

        [Fact]
        public void TheOvalHasGrandstandsFacingTheStartStraight()
        {
            var spline = TrackCatalog.Layouts[0].Spline;
            var stands = TrackScenery.Place(spline, Width).Where(p => p.Model == TrackScenery.StandModel).ToList();
            Assert.Equal(3, stands.Count);
            foreach (var stand in stands)
            {
                // Seats face the stand's -z; that should point at the road.
                var seatsFace = new Vec3(-MathF.Sin(stand.Yaw), 0f, -MathF.Cos(stand.Yaw));
                var near = spline.SampleAtDistance(spline.FindNearestDistance(stand.Position, 0f, 60f));
                var toRoad = (near.Position - stand.Position).Flattened.Normalized;
                Assert.True(seatsFace.X * toRoad.X + seatsFace.Z * toRoad.Z > 0.9f);
            }
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void LowQualityGetsAboutHalfTheTrees(int track)
        {
            int all = Place(track).Count(Scattered);
            float lowShare = QualityPresets.For(QualityLevel.Low).TreeShare;
            int low = Place(track, lowShare).Count(Scattered);
            Assert.Equal(all / 2, low);

            // The gantry, towers, stands and spacecraft stay whatever the quality.
            Assert.Equal(Place(track).Count(p => !Scattered(p)), Place(track, 0.5f).Count(p => !Scattered(p)));
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void InSpaceAsteroidsFloatAndSpacecraftFlyTheWayTheRoadRuns(int track)
        {
            var spline = TrackCatalog.Layouts[track].Spline;
            var placements = Place(track);
            var models = placements.Select(p => p.Model).ToList();
            if (!InSpace(track))
            {
                Assert.DoesNotContain(models, m => SpaceModels.Spacecraft.Contains(m));
                if (!OnWater(track))
                {
                    Assert.DoesNotContain(models, m => SpaceModels.All.Contains(m) || LakeModels.All.Contains(m));
                }

                return;
            }

            Assert.DoesNotContain(
                models, m => m is TrackScenery.TreeLarge or TrackScenery.TreeSmall or TrackScenery.StandModel);
            var asteroids = placements.Where(Scattered).ToList();
            float Above(PropPlacement p) =>
                p.Position.Y - spline.SampleAtDistance(spline.FindNearestDistance(p.Position)).Position.Y;
            Assert.Contains(asteroids, a => Above(a) < -5f);
            Assert.Contains(asteroids, a => Above(a) > 5f);

            var craft = placements.Where(p => SpaceModels.Spacecraft.Contains(p.Model)).ToList();
            Assert.True(craft.Count >= 4, $"{craft.Count} spacecraft");
            var road = Enumerable.Range(0, (int)spline.Length).Select(d => spline.SampleAtDistance(d)).ToList();
            foreach (var p in craft)
            {
                // A spacecraft's nose is its +z. It flies above a road beside it, though another may pass nearer.
                var nose = new Vec3(MathF.Sin(p.Yaw), 0f, MathF.Cos(p.Yaw));
                Assert.Contains(road, s => (p.Position - s.Position).Flattened.Length < 60f
                    && Vec3.Dot(nose, s.Forward.Flattened.Normalized) > 0.99f
                    && p.Position.Y - s.Position.Y > 5f);
            }
        }

        [Theory]
        [InlineData(-1)]
        [MemberData(nameof(Tracks))]
        public void OnTheWaterRocksRiseOutOfTheLakeAndALighthouseStandsInItsMostOpenWater(int track)
        {
            // Each water track, and the oval with its bends levelled (-1), laid out on the water.
            TrackSpline spline;
            if (track < 0)
            {
                var flat = SampleTracks.Oval();
                flat.Points = flat.Points
                    .Select(p => new TrackPoint(p.Position.X, 0f, p.Position.Z, p.Width))
                    .ToArray();
                spline = new TrackLayout(flat).Spline;
            }
            else if (OnWater(track))
            {
                spline = TrackCatalog.Layouts[track].Spline;
            }
            else
            {
                return;
            }

            Assert.All(spline.SampleEvenly(1f), s => Assert.Equal(0f, s.Position.Y, 3));
            var placements = TrackScenery.Place(spline, Width, 1f, null, TrackSetting.Water);
            Assert.DoesNotContain(
                placements,
                p => p.Model is TrackScenery.TreeLarge or TrackScenery.TreeSmall or TrackScenery.StandModel);

            // Each rock is sunk with only its top showing above the water.
            var rocks = placements.Where(Scattered).ToList();
            Assert.NotEmpty(rocks);
            foreach (var rock in rocks)
            {
                var model = Models[rock.Model];
                float top = rock.Position.Y + (model.Max.Y - model.Min.Y) * rock.Scale;
                Assert.True(
                    rock.Position.Y < 0f && top > 0.2f && top < -rock.Position.Y, $"{rock.Position}, top {top}");
            }

            // The lighthouse's islet is under the water at its foot, and the road is nowhere near it.
            var lighthouse = Assert.Single(placements, p => p.Model == LakeModels.Lighthouse);
            Assert.Equal(-LakeModels.IsletDepth, lighthouse.Position.Y);
            float clear = spline.SampleEvenly(1f)
                .Min(s => (s.Position - lighthouse.Position).Flattened.Length - s.Width / 2f);
            Assert.True(clear > 30f, $"{clear:0.0} m from the road");
            Assert.True(Models[LakeModels.Lighthouse].Max.Y > 12f);
        }

        [Fact]
        public void PlacementIsTheSameEveryTime()
        {
            var spline = TrackCatalog.Layouts[1].Spline;
            var a = TrackScenery.Place(spline, Width);
            var b = TrackScenery.Place(spline, Width);
            Assert.Equal(a.Select(p => (p.Model, p.Position)), b.Select(p => (p.Model, p.Position)));
        }

        [Fact]
        public void EveryPartOfTheSceneryModelsHasAColour()
        {
            var colours = new Dictionary<string, Vec3>();
            foreach (string name in TrackScenery.Models)
            {
                ObjMaterials.Parse(File.ReadAllText(ModelFiles.Resolve(name + ".mtl.bytes")), colours);
            }

            foreach (var pair in SpaceModels.Colours.Concat(LakeModels.Colours))
            {
                Assert.True(colours.TryAdd(pair.Key, pair.Value), $"{pair.Key} is another model's material too");
            }

            foreach (var model in Models.Values)
            {
                Assert.All(model.Parts.Where(p => p.Triangles.Count > 0), part => Assert.True(colours.ContainsKey(part.Material), part.Material));
            }

            Assert.Equal(new Vec3(0.9098039f, 0.3333333f, 0.3254902f), colours["red"]);
        }
    }

    public class SceneryMeshTests
    {
        private const string Box = @"mtllib box.mtl
g box
usemtl red
v 0 0 0
v 2 0 0
v 2 0 1
vn 0 1 0
vt 0 0
vt 1 0
vt 0 1
f 1/1/1 3/3/1 2/2/1
usemtl blue
f 1/1/1 2/2/1 3/3/1
";

        [Fact]
        public void ColoursBecomeSeparateMeshes()
        {
            var model = ObjModel.Parse(Box);
            Assert.Equal(new[] { "red", "blue" }, model.Parts.Select(p => p.Material));
            var colours = new Dictionary<string, Vec3> { ["red"] = new Vec3(1f, 0f, 0f), ["blue"] = new Vec3(0f, 0f, 1f) };
            var meshes = SceneryMesh.Build(
                new[] { new PropPlacement { Model = "box", Position = Vec3.Zero, Scale = 1f }, new PropPlacement { Model = "box", Position = new Vec3(10f, 0f, 0f), Scale = 1f } },
                new Dictionary<string, ObjModel> { ["box"] = model },
                colours);
            Assert.Equal(2, meshes.Count);
            Assert.Equal(6, meshes[0].Mesh.Vertices.Count); // three corners, twice
            Assert.Equal(new Vec3(1f, 0f, 0f), meshes[0].Colour);

            // The second piece's triangle points at its own corners, after the first piece's.
            Assert.Equal(new[] { 0, 1, 2, 3, 4, 5 }, meshes[0].Mesh.Triangles);
            Assert.Equal(new[] { 0, 1, 2, 3, 4, 5 }, meshes[1].Mesh.Triangles);
            Assert.Equal(new[] { new Vec2(0f, 0f), new Vec2(1f, 0f), new Vec2(0f, 1f), new Vec2(0f, 0f), new Vec2(1f, 0f), new Vec2(0f, 1f) }, meshes[0].Mesh.Uvs);
            Assert.Equal(new[] { new Vec2(0f, 0f), new Vec2(0f, 1f), new Vec2(1f, 0f), new Vec2(0f, 0f), new Vec2(0f, 1f), new Vec2(1f, 0f) }, meshes[1].Mesh.Uvs);
        }

        [Fact]
        public void PiecesAreCentredScaledTurnedAndMoved()
        {
            // The triangle spans x -2..0 (mirrored) and z 0..1, so its footprint's middle is (-1, 0, 0.5).
            var model = ObjModel.Parse(Box);
            var meshes = SceneryMesh.Build(
                new[] { new PropPlacement { Model = "box", Position = new Vec3(100f, 5f, 0f), Yaw = MathF.PI / 2f, Scale = 2f } },
                new Dictionary<string, ObjModel> { ["box"] = model },
                new Dictionary<string, Vec3>());

            // Vertex (0,0,0) is (+1, 0, -0.5) from the middle; doubled to (2, 0, -1); a quarter turn
            // takes +z to +x and +x to -z, so (2, 0, -1) becomes (-1, 0, -2).
            var mesh = meshes[0].Mesh;
            Assert.Contains(mesh.Vertices, v => v.ApproximatelyEquals(new Vec3(99f, 5f, -2f)));
            Assert.All(mesh.Normals, n => Assert.True(n.ApproximatelyEquals(Vec3.Up)));
        }
    }
}
