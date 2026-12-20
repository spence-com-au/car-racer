using System.Linq;
using CarRacer.Core.Art;
using CarRacer.Core.Numerics;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class SpaceModelTests
    {
        public static TheoryData<string> Models()
        {
            var data = new TheoryData<string>();
            foreach (string name in SpaceModels.All)
            {
                data.Add(name);
            }

            return data;
        }

        [Theory]
        [MemberData(nameof(Models))]
        public void EachModelIsTheSameEveryTimeAndFitsTheRoomTrackSceneryGivesIt(string name)
        {
            var model = SpaceModels.Build(name);
            var again = SpaceModels.Build(name);
            Assert.Equal(model.Parts.SelectMany(p => p.Positions), again.Parts.SelectMany(p => p.Positions));
            Assert.True(model.TriangleCount >= 50, $"{model.TriangleCount} triangles");

            // TrackScenery keeps the middle of each piece's footprint this far from anything else.
            bool asteroid = name is SpaceModels.Asteroid or SpaceModels.RoundAsteroid;
            float room = asteroid ? SpaceModels.AsteroidRadius : SpaceModels.SpacecraftRadius;
            var middle = (model.Min + model.Max) / 2f;
            foreach (var p in model.Parts.SelectMany(part => part.Positions))
            {
                Assert.True((p - middle).Flattened.Length <= room + 1e-3f, $"{p} is outside {room} m");
            }
        }

        // Unity draws a triangle's front face, clockwise seen from outside: the way the cross product of its first two
        // edges points, which its shading must agree with. A part built of closed blocks wound that way encloses a
        // positive volume; one turned inside out, a negative one. An asteroid's faces all look away from its middle.
        [Theory]
        [MemberData(nameof(Models))]
        public void EveryFaceIsWoundAndShadedFacingOut(string name)
        {
            foreach (var part in SpaceModels.Build(name).Parts)
            {
                Assert.True(SpaceModels.Colours.ContainsKey(part.Material), part.Material);
                Assert.Equal(part.Positions.Count, part.Normals.Count);
                Assert.Equal(part.Positions.Count, part.Uvs.Count);
                float volume = 0f;
                for (int i = 0; i < part.Triangles.Count; i += 3)
                {
                    var a = part.Positions[part.Triangles[i]];
                    var b = part.Positions[part.Triangles[i + 1]];
                    var c = part.Positions[part.Triangles[i + 2]];
                    var facing = Vec3.Cross(b - a, c - a);
                    Assert.True(Vec3.Dot(facing.Normalized, part.Normals[part.Triangles[i]]) > 0.999f);
                    volume += Vec3.Dot(a, Vec3.Cross(b, c)) / 6f;
                    if (name is SpaceModels.Asteroid or SpaceModels.RoundAsteroid)
                    {
                        Assert.True(Vec3.Dot(facing, a + b + c) > 0f, $"face {i / 3}");
                    }
                }

                Assert.True(volume > 0.01f, $"{name} {part.Name}: {volume} m³");
            }
        }

        [Fact]
        public void TheSpacecraftFlyNoseFirstAlongPlusZ()
        {
            foreach (string name in SpaceModels.Spacecraft)
            {
                var model = SpaceModels.Build(name);
                var engines = model.Parts.Where(p => p.Material == "space-engine").SelectMany(p => p.Positions);
                Assert.True(engines.Max(p => p.Z) < (model.Min.Z + model.Max.Z) / 2f, $"{name}'s engines are behind");
                Assert.True(model.Max.Z - model.Min.Z > model.Max.X - model.Min.X, $"{name} is longer than it is wide");
            }
        }

        [Fact]
        public void AsteroidsAreLumpy()
        {
            foreach (string name in new[] { SpaceModels.Asteroid, SpaceModels.RoundAsteroid })
            {
                var radii = SpaceModels.Build(name).Parts.SelectMany(p => p.Positions).Select(p => p.Length).ToList();
                Assert.True(radii.Max() - radii.Min() > 0.4f, $"{name} is too smooth");
                Assert.True(radii.Min() > 0.5f * SpaceModels.AsteroidRadius, $"{name} is too lumpy");
            }
        }
    }
}
