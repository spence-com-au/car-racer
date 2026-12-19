using System;
using System.Linq;
using CarRacer.Core.Numerics;
using CarRacer.Core.Track;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class RampsAndBoostsTests
    {
        /// <summary>
        /// Gravity on a car in the air: the physics engine's plus the game's extra pull
        /// (<c>CarController.ExtraGravity</c>).
        /// </summary>
        private const float CarGravity = 9.81f + 12f;

        public static TheoryData<int> Tracks()
        {
            var tracks = new TheoryData<int>();
            for (int i = 0; i < TrackCatalog.Count; i++)
            {
                tracks.Add(i);
            }

            return tracks;
        }

        [Fact]
        public void EveryTrackGetsBoostPadsAndMostGetARamp()
        {
            foreach (var layout in TrackCatalog.Layouts)
            {
                var extras = layout.RampsAndBoosts;
                Assert.InRange(extras.Pads.Count, 1, 4);
                Assert.InRange(extras.Ramps.Count, 0, 2);

                // Each ramp has a pad lined up before it, to boost into the jump.
                foreach (var ramp in extras.Ramps)
                {
                    Assert.Contains(extras.Pads, pad =>
                        Math.Abs(Vec3.Dot(pad.Centre - ramp.Centre, ramp.Right)) < 0.5f
                        && Vec3.Dot(pad.Centre - ramp.Centre, ramp.Forward) is > -12f and < -RampsAndBoosts.PadLength);
                }
            }

            Assert.True(TrackCatalog.Layouts.Count(layout => layout.RampsAndBoosts.Ramps.Count > 0) >= 4);
        }

        [Fact]
        public void ThePlacementIsTheSameEveryTime()
        {
            foreach (var layout in TrackCatalog.Layouts)
            {
                var again = RampsAndBoosts.Place(layout);
                Assert.Equal(layout.RampsAndBoosts.Ramps.Select(r => r.Centre), again.Ramps.Select(r => r.Centre));
                Assert.Equal(layout.RampsAndBoosts.Pads.Select(p => p.Centre), again.Pads.Select(p => p.Centre));
            }
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void RampsAndPadsLieFlatOnTheirOwnRoad(int track)
        {
            var layout = TrackCatalog.Layouts[track];
            var extras = layout.RampsAndBoosts;
            foreach (var (spot, halfWidth) in extras.Ramps.Select(r => (r, RampsAndBoosts.RampWidth / 2f))
                .Concat(extras.Pads.Select(p => (p, RampsAndBoosts.PadWidth / 2f))))
            {
                var road = layout.Spline.SampleAtDistance(layout.Spline.FindNearestDistance(spot.Centre));
                var offset = spot.Centre - road.Position;
                string where = $"{layout.Definition.Id}: {spot.Centre}";
                Assert.True(Math.Abs(Vec3.Dot(offset, road.Up)) < 0.05f, $"{where} is off the surface");
                float outer = Math.Abs(Vec3.Dot(offset, road.Right)) + halfWidth;
                Assert.True(outer <= road.Width / 2f - 1f, $"{where} overhangs the road");
                Assert.True(Vec3.Dot(spot.Forward, road.Forward) > 0.99f, $"{where} faces off the road");
            }
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void RampsAndPadsKeepClearOfTheGridAndTheItemBoxes(int track)
        {
            var layout = TrackCatalog.Layouts[track];
            var extras = layout.RampsAndBoosts;
            var spots = extras.Ramps.Concat(extras.Pads).Select(s => s.Centre).ToList();
            string id = layout.Definition.Id;
            foreach (var slot in layout.StartGrid(6))
            {
                Assert.All(spots, spot =>
                    Assert.False(Vec3.WithinFlat(spot, slot.Position, 10f), $"{id}: {spot} is on the grid"));
            }

            foreach (var box in layout.ItemBoxPositions())
            {
                Assert.All(spots, spot =>
                    Assert.False(Vec3.WithinFlat(spot, box, 8f), $"{id}: {spot} is under an item box"));
            }
        }

        /// <summary>
        /// A car leaving each ramp's lip, at top speed or boosting (the pad before it and a top drift boost), lands on
        /// the road it left: a ramp turns some of the car's speed upward as its slope does, and the car flies on along
        /// the ramp.
        /// </summary>
        [Theory]
        [MemberData(nameof(Tracks))]
        public void AJumpLandsOnTheRoadItLeft(int track)
        {
            var layout = TrackCatalog.Layouts[track];
            foreach (var ramp in layout.RampsAndBoosts.Ramps)
            {
                foreach (float speed in new[] { 26f, 38f })
                {
                    float climb = speed * RampsAndBoosts.RampHeight / RampsAndBoosts.RampLength;
                    var lip = RampsAndBoosts.Lip(ramp);
                    float ground = ramp.Centre.Y;

                    // Lands when it is back down at the height the ramp stands on.
                    float height = lip.Y - ground;
                    float seconds = (climb + MathF.Sqrt(climb * climb + 2f * CarGravity * height)) / CarGravity;
                    var landing = lip + ramp.Forward.Flattened.Normalized * (speed * seconds);
                    float near = layout.Spline.FindNearestDistance(ramp.Centre);
                    float along = layout.Spline.FindNearestDistance(landing, near);
                    var road = layout.Spline.SampleAtDistance(along);
                    float across = Math.Abs(Vec3.Dot(landing - road.Position, road.Right));
                    string jump = $"{layout.Definition.Id}: a jump at {speed} m/s lands {across:0.0} m out";
                    Assert.True(across < road.Width / 2f - 1f, jump);
                }
            }
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void FencesStandOnBothWallsPastEachRamp(int track)
        {
            var layout = TrackCatalog.Layouts[track];
            var extras = layout.RampsAndBoosts;
            Assert.Equal(extras.Ramps.Count == 0, extras.Fences.Count == 0);
            foreach (var fence in extras.Fences)
            {
                foreach (var end in new[] { fence.Start, fence.End })
                {
                    var road = layout.Spline.SampleAtDistance(layout.Spline.FindNearestDistance(end));
                    var offset = end - road.Position;
                    Assert.Equal(road.Width / 2f, Math.Abs(Vec3.Dot(offset, road.Right)), 1);
                    Assert.Equal(layout.Definition.WallHeight, Vec3.Dot(offset, road.Up), 1);
                }
            }

            // Each ramp's fences run from its foot to well past where a boosting car lands.
            foreach (var ramp in extras.Ramps)
            {
                float foot = layout.Spline.FindNearestDistance(ramp.Centre);
                float reach = extras.Fences
                    .Where(f => Vec3.WithinFlat(f.Start, ramp.Centre, 80f))
                    .Max(f => layout.Spline.WrapDistance(layout.Spline.FindNearestDistance(f.End) - foot));
                Assert.True(reach > 40f, $"{layout.Definition.Id}: the fences stop {reach:0} m on");
            }
        }

        [Fact]
        public void APadBoostsACarOnItButNotBesideItPastItOrFlyingOverIt()
        {
            var extras = TrackCatalog.Layouts[0].RampsAndBoosts;
            var pad = extras.Pads[0];
            var car = pad.Centre + pad.Up * 0.6f;
            Assert.Equal(0, extras.PadAt(car));
            float edge = RampsAndBoosts.PadWidth / 2f + RampsAndBoosts.PadReach;
            Assert.Equal(0, extras.PadAt(car + pad.Right * (edge - 0.05f)));
            Assert.Equal(-1, extras.PadAt(car + pad.Right * (edge + 0.05f)));
            Assert.Equal(-1, extras.PadAt(car + pad.Forward * (RampsAndBoosts.PadLength / 2f + 0.05f)));
            Assert.Equal(-1, extras.PadAt(car + pad.Up * 3f));
        }

        [Fact]
        public void PadMeshesFaceUpJustAboveTheRoad()
        {
            var extras = TrackCatalog.Layouts[0].RampsAndBoosts;
            var (strip, chevrons) = RampsAndBoostsMeshBuilder.Pads(extras.Pads);
            Assert.Equal(2 * extras.Pads.Count, strip.TriangleCount);
            Assert.Equal(3 * 2 * 2 * extras.Pads.Count, chevrons.TriangleCount);
            foreach (var mesh in new[] { strip, chevrons })
            {
                Assert.All(mesh.Normals, n => Assert.True(n.Y > 0.99f));
                Assert.All(mesh.Triangles, i => Assert.InRange(i, 0, mesh.Vertices.Count - 1));
            }

            float lift = chevrons.Vertices.Min(v => v.Y) - strip.Vertices.Min(v => v.Y);
            Assert.Equal(RampsAndBoostsMeshBuilder.ChevronLift - RampsAndBoostsMeshBuilder.StripLift, lift, 2);
        }

        [Fact]
        public void ARampIsAWedgeRisingFromTheRoadToItsLip()
        {
            var extras = TrackCatalog.Layouts[0].RampsAndBoosts;
            var mesh = RampsAndBoostsMeshBuilder.Ramps(extras.Ramps);

            // The slope and the back are two triangles each, and each side one.
            Assert.Equal(6 * extras.Ramps.Count, mesh.TriangleCount);
            var ramp = extras.Ramps[0];
            var slope = Enumerable.Range(0, 4).Select(i => mesh.Vertices[i]).ToList();
            Assert.All(Enumerable.Range(0, 4), i =>
                Assert.True(Vec3.Dot(mesh.Normals[i], ramp.Up) > 0.9f && Vec3.Dot(mesh.Normals[i], ramp.Forward) < 0f));
            Assert.Equal(ramp.Centre.Y + RampsAndBoosts.RampHeight, slope.Max(v => v.Y), 1);
            Assert.Equal(ramp.Centre.Y - RampsAndBoostsMeshBuilder.RampSink, slope.Min(v => v.Y), 1);
        }
    }
}
