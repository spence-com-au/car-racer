using System;
using System.Collections.Generic;
using System.Linq;
using CarRacer.Core.Bots;
using CarRacer.Core.Driving;
using CarRacer.Core.Numerics;
using CarRacer.Core.Race;
using CarRacer.Core.Session;
using CarRacer.Core.Track;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class PitLaneTests
    {
        private const float Dt = 0.02f;

        /// <summary>How high above the surface a car's sphere is centred.</summary>
        private const float Ride = 0.6f;

        public static IEnumerable<object[]> Tracks =>
            Enumerable.Range(0, TrackCatalog.Count).Select(i => new object[] { i });

        private static TrackLayout Oval => TrackCatalog.Layouts[0];

        private static Vec3 Raised(Vec3 spot) => spot + new Vec3(0f, Ride, 0f);

        [Theory]
        [MemberData(nameof(Tracks))]
        public void EveryTrackHasALaneThatOpensOutPastTheBoxAndClosesAgain(int track)
        {
            var lane = TrackCatalog.Layouts[track].PitLane;
            Assert.NotNull(lane);
            Assert.InRange(lane.Length, PitLane.MinLength, 80f);
            Assert.True(lane.Entry < 0f && lane.Exit > 0f, "the lane runs past the start line");
            Assert.Equal(0f, lane.Open(lane.Entry), 3);
            Assert.Equal(0f, lane.Open(lane.Exit), 3);
            Assert.Equal(0f, lane.Open(lane.Exit + 10f));
            Assert.InRange(lane.BoxStart, PitLane.MouthLength, lane.Length - PitLane.MouthLength - PitLane.BoxLength);
            for (float along = lane.BoxStart; along <= lane.BoxStart + PitLane.BoxLength; along += 1f)
            {
                Assert.Equal(PitLane.Width, lane.WidthAt(lane.Entry + along), 3);
                Assert.False(lane.InMouth(lane.Entry + along));
            }

            Assert.True(lane.InMouth(lane.Entry + 1f));
            Assert.True(lane.InMouth(lane.Exit - 1f));
            Assert.False(lane.InMouth(lane.Exit + 1f));
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void TheLaneIsLevelAndClearOfTheRestOfTheRoad(int track)
        {
            var layout = TrackCatalog.Layouts[track];
            var lane = layout.PitLane;
            var spline = layout.Spline;
            var ground = TrackCatalog.Ground(layout);
            var others = spline.SampleEvenly(2f).Where(s => lane.Along(s.Distance) > lane.Length + 20f
                && lane.Along(s.Distance) < spline.Length - 20f).ToList();
            for (float along = 0f; along <= lane.Length; along += 1f)
            {
                var road = lane.Road(along);
                var edge = lane.Edge(road);
                var outer = edge + lane.Across(road) * PitLane.Width;
                Assert.InRange(edge.Y, PitLane.Floor, PitLane.Floor + 0.35f);
                Assert.InRange(outer.X, ground.MinX, ground.MaxX);
                Assert.InRange(outer.Z, ground.MinZ, ground.MaxZ);
                foreach (var other in others)
                {
                    float apart = (outer - other.Position).Flattened.Length - other.Width / 2f;
                    float above = Math.Abs(other.Position.Y - edge.Y);
                    Assert.True(apart >= 10f || above >= 6f,
                        $"{layout.Definition.Id}: {along:0} m in, {apart:0.0} m from the road at {other.Distance:0} m");
                }
            }
        }

        [Fact]
        public void ACarIsInTheLaneOnlyOnceItIsPastTheRoadsEdgeBetweenTheMouths()
        {
            var lane = Oval.PitLane;
            float box = lane.Entry + lane.BoxStart + PitLane.BoxLength / 2f;
            var inBox = lane.Locate(Raised(lane.CentreAt(box)));
            Assert.True(inBox.InLane);
            Assert.True(inBox.InBox);

            var pastTheMouth = lane.Locate(Raised(lane.CentreAt(lane.Entry + PitLane.MouthLength + 1f)));
            Assert.True(pastTheMouth.InLane);
            Assert.False(pastTheMouth.InBox);

            var road = Oval.Spline.SampleAtDistance(box);
            var edge = lane.Edge(road);
            Assert.False(lane.Locate(Raised(road.Position)).InLane);
            Assert.False(lane.Locate(Raised(road.Position)).PastEdge);
            var brushing = edge + lane.Across(road) * (PitLane.EdgeClear / 2f);
            Assert.False(lane.Locate(Raised(brushing)).InLane, "brushing the gap in the wall");
            Assert.True(lane.Locate(Raised(brushing)).PastEdge, "but where the mouth's wall would shut it in");
            Assert.True(inBox.PastEdge);
            Assert.False(lane.Locate(Raised(road.Position - lane.Across(road) * (road.Width / 2f + 3f))).InLane);
            Assert.False(lane.Locate(Raised(lane.CentreAt(box) + lane.Across(road) * PitLane.Width)).InLane);
            Assert.False(lane.Locate(Raised(lane.CentreAt(box)) - new Vec3(0f, 3f, 0f)).InLane, "under it");
            Assert.False(lane.Locate(Raised(lane.CentreAt(box)) + new Vec3(0f, 6f, 0f)).InLane, "over it");

            var after = Oval.Spline.SampleAtDistance(lane.Exit + 5f);
            Assert.False(lane.Locate(Raised(lane.Edge(after) + lane.Across(after) * 3f)).InLane, "past the exit");
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void NowhereOnTheRoadIsInTheLane(int track)
        {
            // A car racing past is never held to the lane's limit, wherever it is on the road.
            var layout = TrackCatalog.Layouts[track];
            foreach (var road in layout.Spline.SampleEvenly(1f))
            {
                for (float lateral = -road.Width / 2f; lateral <= road.Width / 2f; lateral += 1f)
                {
                    var car = Raised(road.Position + road.Right * lateral);
                    Assert.False(layout.PitLane.Locate(car).InLane,
                        $"{layout.Definition.Id}: {road.Distance:0} m, {lateral:0} m across");
                }
            }
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void TheWayOutOfTheLaneIsOnTheRoadBesideIt(int track)
        {
            var layout = TrackCatalog.Layouts[track];
            var lane = layout.PitLane;
            for (float along = 1f; along < lane.Length; along += 1f)
            {
                // In the middle of the lane, and in a mouth just past the road's edge, not yet in the lane.
                var road = lane.Road(along);
                var middle = Raised(lane.CentreAt(lane.Entry + along));
                var brushing = Raised(lane.Edge(road) + lane.Across(road) * (PitLane.EdgeClear / 2f));
                foreach (var car in lane.InMouth(lane.Entry + along) ? new[] { middle, brushing } : new[] { middle })
                {
                    string where = $"{layout.Definition.Id}: {along:0} m in, {(car == middle ? "middle" : "brushing")}";
                    Assert.True(lane.Locate(car).PastEdge, where);
                    var way = lane.WayOut(car);
                    Assert.False(lane.Locate(Raised(way.Position)).PastEdge, where);
                    Assert.InRange(lane.Along(way.Distance), along - 2f, along + 2f);

                    var beside = layout.Spline.SampleAtDistance(layout.Spline.FindNearestDistance(way.Position));
                    float across = Vec3.Dot(way.Position - beside.Position, beside.Right);
                    Assert.InRange(across, 1f, beside.Width / 2f - 2f);
                    Assert.InRange(Math.Abs(way.Position.Y - beside.Position.Y), 0f, 0.5f);
                    Assert.True(Vec3.Dot(way.Forward, beside.Forward) > 0.99f, where);
                }
            }
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void ThePitWallOpensOnlyAtTheMouthsAndThePlugsCloseThemAgain(int track)
        {
            var layout = TrackCatalog.Layouts[track];
            var lane = layout.PitLane;
            float height = layout.Definition.WallHeight;
            var plain = RoadMeshBuilder.Build(layout.Spline, height);
            var mesh = RoadMeshBuilder.Build(layout.Spline, height, pit: lane);

            var (wall, whole) = (mesh.RightWall, plain.RightWall);
            Assert.Equal(Triangles(plain.LeftWall), Triangles(mesh.LeftWall));
            Assert.True(Triangles(wall).Count < Triangles(whole).Count);
            Assert.NotEmpty(mesh.PitMouths.Triangles);
            var plugged = Triangles(wall).Concat(Triangles(mesh.PitMouths)).OrderBy(t => t, StringComparer.Ordinal);
            Assert.Equal(Triangles(whole), plugged.ToList());

            // The plugs are the wall's own stretches, so they shade and take its texture as it does.
            Assert.Equal(whole.Normals, mesh.PitMouths.Normals);
            Assert.Equal(whole.Uvs, mesh.PitMouths.Uvs);
            Assert.Null(plain.PitRoad);
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void TheLaneIsTexturedInStepWithTheRoadBesideIt(int track)
        {
            var layout = TrackCatalog.Layouts[track];
            float height = layout.Definition.WallHeight;
            var plain = RoadMeshBuilder.Build(layout.Spline, height);
            var mesh = RoadMeshBuilder.Build(layout.Spline, height, pit: layout.PitLane);

            // The back of the pit wall carries the barrier's blocks where its front, the road's wall, does: the same
            // place in a tile, as a tile ends where the lap does.
            var front = new Dictionary<string, Vec2>();
            for (int i = 0; i < plain.RightWall.Vertices.Count; i++)
            {
                front[Key(plain.RightWall.Vertices[i])] = plain.RightWall.Uvs[i];
            }

            int backs = 0;
            for (int i = 0; i < mesh.PitWalls.Vertices.Count; i++)
            {
                if (front.TryGetValue(Key(mesh.PitWalls.Vertices[i]), out var uv))
                {
                    float back = mesh.PitWalls.Uvs[i].X;
                    float apart = MathF.Abs(uv.X - back) % 1f;
                    Assert.True(Math.Min(apart, 1f - apart) < 1e-3f, $"{uv.X} on the wall's front, {back} behind");
                    Assert.Equal(uv.Y, mesh.PitWalls.Uvs[i].Y);
                    backs++;
                }
            }

            Assert.True(backs > 0);

            // Its floor takes a tile of asphalt every lane width, and crosses the start line on a whole tile.
            Assert.Equal(0f, mesh.PitRoad.Uvs.Min(uv => uv.Y));
            Assert.Equal(MathF.Round(layout.Spline.Length / PitLane.Width), mesh.PitRoad.Uvs.Max(uv => uv.Y), 2);

            static string Key(Vec3 v) => $"{v.X:0.000},{v.Y:0.000},{v.Z:0.000}";
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void TheLaneFloorFacesUpAndItsWallsFaceTheWayTheirNormalsSay(int track)
        {
            var layout = TrackCatalog.Layouts[track];
            var mesh = RoadMeshBuilder.Build(layout.Spline, layout.Definition.WallHeight, pit: layout.PitLane);
            foreach (var floor in new[] { mesh.PitRoad, mesh.PitBox })
            {
                Assert.NotEmpty(floor.Triangles);
                ForEachTriangle(floor, (a, b, c, normal) =>
                {
                    // Where the lane has no width, at the tip of each mouth, a triangle has no area to face either way.
                    Assert.True(Vec3.Cross(b - a, c - a).Y >= -1e-4f, "a floor triangle faces down");
                    Assert.True(Math.Min(a.Y, Math.Min(b.Y, c.Y)) >= PitLane.Floor);
                });
            }

            foreach (var walls in new[] { mesh.PitWalls, mesh.PitMouths })
            {
                ForEachTriangle(walls, (a, b, c, normal) =>
                    Assert.True(Vec3.Dot(Vec3.Cross(b - a, c - a), normal) > 0f, "a wall is wound against its normal"));
            }

            // The lane's floor spans from the road's edge to the lane's width, and no further.
            float widest = 0f;
            for (int i = 0; i < mesh.PitRoad.Vertices.Count; i += 4)
            {
                widest = Math.Max(widest, (mesh.PitRoad.Vertices[i + 1] - mesh.PitRoad.Vertices[i]).Length);
            }

            Assert.Equal(PitLane.Width, widest, 2);
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void TheStartLineReachesAcrossTheLaneOnItsSideOnly(int track)
        {
            var layout = TrackCatalog.Layouts[track];
            var lane = layout.PitLane;
            var line = layout.CheckpointGates()[0];
            Assert.Equal(lane.WidthAt(0f), line.PitWidth, 3);
            Assert.True(line.PitWidth > 5f, $"{layout.Definition.Id}: {line.PitWidth:0.0} m of lane at the line");
            foreach (var gate in layout.CheckpointGates())
            {
                Assert.Equal(lane.WidthAt(gate.Sample.Distance), gate.PitWidth, 3);
            }

            var through = new CheckpointDetector(layout.CheckpointGates());
            Assert.Equal(0, through.Update(Raised(lane.CentreAt(-1f)), Raised(lane.CentreAt(1f))));

            var road = layout.Spline.SampleAtDistance(0f);
            var across = -lane.Across(road) * (road.Width / 2f + CheckpointDetector.EdgeMargin + 1f);
            var otherSide = new CheckpointDetector(layout.CheckpointGates());
            var before = layout.Spline.SampleAtDistance(-1f).Position;
            var after = layout.Spline.SampleAtDistance(1f).Position;
            Assert.Equal(-1, otherSide.Update(Raised(before + across), Raised(after + across)));
        }

        [Fact]
        public void ATrackWithoutPitsHasNoLaneAndATooShortOneIsRejected()
        {
            var definition = TrackCatalog.Moved(Oval.Definition, Vec3.Zero);
            definition.PitExit = definition.PitEntry;
            var layout = new TrackLayout(definition);
            Assert.Null(layout.PitLane);
            Assert.Equal(0f, layout.CheckpointGates()[0].PitWidth);
            Assert.Null(RoadMeshBuilder.Build(layout.Spline, 1.2f, pit: layout.PitLane).PitRoad);
            Assert.Empty(definition.Validate());

            definition.PitExit = definition.PitEntry + PitLane.MinLength - 1f;
            Assert.NotEmpty(definition.Validate());
            definition.PitExit = definition.PitEntry + PitLane.MinLength;
            Assert.Empty(definition.Validate());
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void ADamagedBotPitsIsMendedAndRejoins(int track)
        {
            foreach (var difficulty in LobbySettings.BotDifficulties)
            {
                var layout = TrackCatalog.Layouts[track];
                var run = PitBot(layout, difficulty);
                string name = $"{layout.Definition.Id} {difficulty}";
                Assert.True(run.Served, $"{name}: never served");
                Assert.Equal(0f, run.Damage);
                Assert.True(run.FastestInLane <= PitLane.SpeedLimit + 0.01f, $"{name}: {run.FastestInLane:0.0} m/s");
                Assert.True(run.Margin >= 0f, $"{name}: went {-run.Margin:0.0} m off the road or lane");
                Assert.False(run.ThroughTheWall, $"{name}: drove through the pit wall");
                Assert.True(run.Rejoined, $"{name}: never got back on the road");
            }
        }

        [Fact]
        public void ABotThatDoesNotWantToPitDrivesPastTheLane()
        {
            var run = PitBot(Oval, BotDifficulty.Normal, wantsPit: false);
            Assert.False(run.Served);
            Assert.Equal(0f, run.FastestInLane);
            Assert.True(run.Rejoined);
        }

        private static List<string> Triangles(MeshData mesh)
        {
            // Each triangle as its corners in a fixed order, whichever way it is wound.
            var triangles = new List<string>();
            ForEachTriangle(mesh, (a, b, c, normal) =>
            {
                var corners = new[] { a, b, c }.Select(v => $"{v.X:0.000},{v.Y:0.000},{v.Z:0.000}");
                triangles.Add(string.Join("|", corners.OrderBy(v => v, StringComparer.Ordinal)));
            });
            triangles.Sort(StringComparer.Ordinal);
            return triangles;
        }

        private static void ForEachTriangle(MeshData mesh, Action<Vec3, Vec3, Vec3, Vec3> check)
        {
            for (int t = 0; t < mesh.Triangles.Count; t += 3)
            {
                var vertices = mesh.Vertices;
                check(vertices[mesh.Triangles[t]], vertices[mesh.Triangles[t + 1]], vertices[mesh.Triangles[t + 2]],
                    mesh.Normals[mesh.Triangles[t]]);
            }
        }

        /// <summary>
        /// Drives a badly damaged bot from 80 m before the line to 40 m past the lane's exit, as the host would: the
        /// bot drives, the pit stop takes over in the box and the car model holds it to the stop's speed limit. There
        /// are no walls, so <c>Margin</c> is how close it came to leaving the road or the open lane, and the run notes
        /// whether it crossed the line of the pit wall.
        /// </summary>
        private static PitRun PitBot(TrackLayout layout, BotDifficulty difficulty, bool wantsPit = true)
        {
            var spline = layout.Spline;
            var lane = layout.PitLane;
            var tuning = new CarTuning();
            var driver = new BotDriver(spline, BotSkill.For(difficulty), tuning, 1, lane);
            var damage = new CarDamage { MendsItself = false };
            damage.Add(wantsPit ? 0.6f : 0f);
            var stop = new PitStop();
            var start = spline.SampleAtDistance(-80f);
            var state = new CarState { Heading = MathF.Atan2(start.Forward.X, start.Forward.Z) };
            state.Velocity = start.Forward.Flattened.Normalized * 15f;
            var position = Raised(start.Position);
            var run = new PitRun { Margin = float.PositiveInfinity };
            bool? inLane = null;
            for (float t = 0f; t < 60f; t += Dt)
            {
                float speed = Vec3.Dot(state.Velocity, state.Forward);
                run.Served |= stop.Step(lane, position, speed, damage, Dt);
                driver.WantsPit = wantsPit && PitStop.BotWants(damage.Value, 0, 3);
                var input = driver.Drive(state, position, Dt, null);
                state = CarModel.Step(state, stop.Holding ? default : input, true, Dt, tuning, damage.PerformanceFactor,
                    stop.SpeedLimit);
                if (stop.InLane)
                {
                    run.FastestInLane = Math.Max(run.FastestInLane, Vec3.Dot(state.Velocity, state.Forward));
                }

                position += state.Velocity * Dt;

                var road = spline.SampleAtDistance(driver.TrackDistance);
                float lateral = Vec3.Dot((position - road.Position).Flattened, lane.Across(road));
                float far = lateral > 0f ? road.Width / 2f + lane.WidthAt(road.Distance) : road.Width / 2f;
                run.Margin = Math.Min(run.Margin, far - Math.Abs(lateral));
                bool beyond = lateral > road.Width / 2f;
                run.ThroughTheWall |= lane.Open(road.Distance) >= 1f && inLane.HasValue && inLane != beyond;
                inLane = beyond;
                float floor = beyond ? lane.Edge(road).Y : road.Position.Y;
                position = new Vec3(position.X, floor + Ride, position.Z);

                float along = lane.Along(road.Distance);
                if (along > lane.Length + 40f && along < spline.Length / 2f)
                {
                    run.Damage = damage.Value;
                    run.Rejoined = Math.Abs(lateral) < road.Width / 2f;
                    return run;
                }
            }

            run.Damage = damage.Value;
            return run;
        }

        private struct PitRun
        {
            public bool Served;
            public float Damage;
            public float FastestInLane;
            public float Margin;
            public bool ThroughTheWall;
            public bool Rejoined;
        }
    }
}
