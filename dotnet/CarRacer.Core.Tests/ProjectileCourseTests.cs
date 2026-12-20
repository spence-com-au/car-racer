using System;
using System.Collections.Generic;
using System.Linq;
using CarRacer.Core.Arena;
using CarRacer.Core.Driving;
using CarRacer.Core.Items;
using CarRacer.Core.Net;
using CarRacer.Core.Numerics;
using CarRacer.Core.Track;
using Xunit;

namespace CarRacer.Core.Tests
{
    /// <summary>Missiles, Seekers and Bombs keep to the road between the walls, or the Battle bowl's floor.</summary>
    public class ProjectileCourseTests
    {
        private const float Dt = 0.02f;

        public static IEnumerable<object[]> Tracks => Enumerable.Range(0, TrackCatalog.Count).Select(i => new object[] { i });

        [Fact]
        public void ARoadPutsAPointPastItsWallBackInsideOnTheBankedRoadUnderIt()
        {
            var spline = TrackCatalog.Layouts.Single(l => l.Definition.Id == "carousel").Spline;
            var road = spline.SampleEvenly(4f).OrderByDescending(s => Math.Abs(s.Right.Y)).First();
            var course = ProjectileCourse.Road(spline);

            var onRoad = road.Position + road.Right * (road.Width / 4f) + Vec3.Up;
            var clear = course.Keep(onRoad, 0.5f);
            Assert.Equal(onRoad, clear.Position);
            Assert.Equal(Vec3.Zero, clear.Wall);
            Assert.Equal(onRoad.Y - 1f, clear.GroundY, 2);

            var past = road.Position + road.Right * (road.Width / 2f + 3f) + Vec3.Up;
            var kept = course.Keep(past, 0.5f);
            var (beyond, above) = OnRoad(spline, kept.Position);
            Assert.InRange(beyond, -0.55f, -0.45f);
            Assert.Equal(past.Y, kept.Position.Y);
            Assert.InRange(kept.GroundY, kept.Position.Y - above - 0.05f, kept.Position.Y - above + 0.05f);
            Assert.True(Vec3.Dot(kept.Wall, -road.Right.Flattened.Normalized) > 0.99f, "the wall faces in");
            Assert.Equal(1f, kept.Wall.Length, 3);
        }

        [Fact]
        public void AnArenaPutsAPointPastItsWallBackInsideOnItsFloor()
        {
            var centre = new Vec3(10f, 2f, -5f);
            var course = ProjectileCourse.Arena(centre, 20f);
            var inside = centre + new Vec3(5f, 1f, 5f);
            Assert.Equal(inside, course.Keep(inside, 0.5f).Position);
            Assert.Equal(2f, course.Keep(inside, 0.5f).GroundY);

            var kept = course.Keep(centre + new Vec3(30f, 1f, 0f), 0.5f);
            Assert.True((centre + new Vec3(19.5f, 1f, 0f)).ApproximatelyEquals(kept.Position, 1e-3f));
            Assert.True(new Vec3(-1f, 0f, 0f).ApproximatelyEquals(kept.Wall, 1e-3f));
            Assert.Equal(inside, course.Aim(centre, Vec3.Forward, true, inside));
            Assert.Null(course.Aim(centre, Vec3.Forward, false, default));
        }

        [Fact]
        public void ARaceKeepsToItsTrackAndBattleToTheBowl()
        {
            var spline = TrackCatalog.Layouts[3].Spline;
            var start = spline.SampleAtDistance(0f);
            var past = start.Position + start.Right * start.Width;
            Assert.True(OnRoad(spline, ProjectileCourse.For(GameMode.Race, 3).Keep(past, 0f).Position).Beyond < 0.01f);

            var bowl = ProjectileCourse.For(GameMode.Battle, 3).Keep(ArenaLayout.BattleCentre + Vec3.Right * 50f, 0f);
            Assert.Equal(BattleRules.BowlRadius, (bowl.Position - ArenaLayout.BattleCentre).Flattened.Length, 3);
            Assert.Null(ProjectileCourse.For(GameMode.Sumo, 3));
            Assert.Null(ProjectileCourse.For(GameMode.Monster, 3));
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void ABombThrownAnywhereBouncesBetweenTheWallsOnTheRoad(int track)
        {
            var layout = TrackCatalog.Layouts[track];
            var course = ProjectileCourse.Road(layout.Spline);
            foreach (var road in layout.Spline.SampleEvenly(25f))
            {
                // Thrown flat out, slanting towards a wall, from a car between the middle and that wall.
                foreach (int side in new[] { -1, 1 })
                {
                    var used = Throw(ItemKind.Bomb, road, side * road.Width / 4f, side * 0.5f, CarTuning.BaseMaxSpeed);
                    var bomb = ProjectileRules.LaunchBomb(used, 0);
                    for (float t = 0f; t < ProjectileRules.BombFuseMs / 1000f; t += Dt)
                    {
                        bomb = ProjectileRules.Step(bomb, Dt, false, default, course);
                        var (beyond, above) = OnRoad(layout.Spline, bomb.Position);
                        Assert.True(beyond <= 0.01f, $"{layout.Definition.Id}: {beyond:0.0} m past the wall");
                        Assert.True(above >= ProjectileRules.RideHeight - 0.01f, $"{layout.Definition.Id}: {above:0.0} m above the road");
                    }
                }
            }
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void AMissileWithNoTargetFollowsTheRoadTheWayItIsFired(int track)
        {
            var spline = TrackCatalog.Layouts[track].Spline;
            var course = ProjectileCourse.Road(spline);
            foreach (var road in spline.SampleEvenly(50f))
            {
                foreach (int way in new[] { -1, 1 })
                {
                    var used = Throw(ItemKind.Missile, road, 0f, way < 0 ? MathF.PI : 0f, 0f);
                    var missile = ProjectileRules.LaunchMissile(used, ProjectileRules.NoTarget, 0);
                    float along = spline.FindNearestDistance(missile.Position);
                    float travelled = 0f;
                    for (float t = 0f; t < ProjectileRules.MissileLifetimeMs / 1000f; t += Dt)
                    {
                        missile = ProjectileRules.Step(missile, Dt, false, default, course);
                        var (beyond, above) = OnRoad(spline, missile.Position);
                        Assert.True(beyond <= 0.01f, $"{spline.Length:0} m track: {beyond:0.0} m past the wall");
                        Assert.Equal(ProjectileRules.RideHeight, above, 1);
                        float next = spline.FindNearestDistance(missile.Position);
                        travelled += way * Signed(spline, next - along);
                        along = next;
                    }

                    float flown = ProjectileRules.MissileSpeed * ProjectileRules.MissileLifetimeMs / 1000f;
                    Assert.True(travelled > flown * 0.8f, $"{spline.Length:0} m track: it got {travelled:0} m along the road");
                }
            }
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void ASeekerFollowsTheRoadToALeaderHalfALapAhead(int track)
        {
            var spline = TrackCatalog.Layouts[track].Spline;
            var course = ProjectileCourse.Road(spline);
            float leader = spline.Length / 2f - 5f;
            var used = Throw(ItemKind.Seeker, spline.SampleAtDistance(0f), 0f, 0f, 0f);
            var seeker = ProjectileRules.LaunchSeeker(used, 1, 0);
            for (float t = 0f; t < ProjectileRules.SeekerLifetimeMs / 1000f; t += Dt)
            {
                leader += CarTuning.BaseMaxSpeed * 1.08f * Dt;
                var target = spline.SampleAtDistance(leader).Position + Vec3.Up * ProjectileRules.RideHeight;
                seeker = ProjectileRules.Step(seeker, Dt, true, target, course);
                Assert.True(OnRoad(spline, seeker.Position).Beyond <= 0.01f);
                if (Vec3.WithinFlat(target, seeker.Position, ProjectileRules.HitRadius))
                {
                    return;
                }
            }

            Assert.Fail($"{TrackCatalog.Layouts[track].Definition.Id}: the Seeker never reached the leader");
        }

        [Fact]
        public void AMissileChasesACarAheadRoundTheBendRatherThanAcrossTheInfield()
        {
            var spline = TrackCatalog.Layouts[0].Spline;
            var course = ProjectileCourse.Road(spline);
            var target = spline.SampleAtDistance(150f).Position + Vec3.Up * ProjectileRules.RideHeight;
            var used = Throw(ItemKind.Missile, spline.SampleAtDistance(0f), 0f, 0f, 0f);
            var missile = ProjectileRules.LaunchMissile(used, 1, 0);
            for (float t = 0f; t < ProjectileRules.MissileLifetimeMs / 1000f; t += Dt)
            {
                missile = ProjectileRules.Step(missile, Dt, true, target, course);
                Assert.True(OnRoad(spline, missile.Position).Beyond <= 0.01f);
                if (Vec3.WithinFlat(target, missile.Position, ProjectileRules.HitRadius))
                {
                    Assert.True(t > 3f, $"it took the long way round, in {t:0.0} s");
                    return;
                }
            }

            Assert.Fail("the missile never reached its target");
        }

        [Fact]
        public void UnderAndOverTheBridgeAMissileKeepsToTheRoadItIsOn()
        {
            var spline = TrackCatalog.Layouts.Single(l => l.Definition.Id == "figure-eight").Spline;
            var course = ProjectileCourse.Road(spline);
            float ground = spline.FindNearestDistance(new Vec3(0f, 0.5f, 0f));
            float bridge = spline.FindNearestDistance(new Vec3(0f, 8.5f, 0f));
            foreach (float crossing in new[] { ground, bridge })
            {
                var used = Throw(ItemKind.Missile, spline.SampleAtDistance(crossing - 20f), 0f, 0f, 0f);
                var missile = ProjectileRules.LaunchMissile(used, ProjectileRules.NoTarget, 0);
                for (float t = 0f; t < 1f; t += Dt)
                {
                    missile = ProjectileRules.Step(missile, Dt, false, default, course);
                    float along = spline.FindNearestDistance(missile.Position);
                    Assert.True(spline.Gap(along, crossing) < 25f, "on the road it was fired along");
                }
            }
        }

        /// <summary>
        /// How far <paramref name="position"/> is past the nearer wall (negative inside) and above the road there.
        /// </summary>
        private static (float Beyond, float Above) OnRoad(TrackSpline spline, Vec3 position)
        {
            var road = spline.SampleAtDistance(spline.FindNearestDistance(position));
            var flatRight = road.Right.Flattened;
            float across = Vec3.Dot((position - road.Position).Flattened, flatRight.Normalized);
            float surface = road.Position.Y + across * road.Right.Y / flatRight.Length;
            return (Math.Abs(across) - road.Width / 2f * flatRight.Length, position.Y - surface);
        }

        /// <summary>
        /// A car <paramref name="lateral"/> across the road at <paramref name="road"/>, turned <paramref name="turn"/>
        /// from its way along it and driving that way at <paramref name="speed"/>, uses <paramref name="item"/>.
        /// </summary>
        private static ItemUsedMessage Throw(ItemKind item, TrackSample road, float lateral, float turn, float speed)
        {
            float heading = Angles.Heading(road.Forward) + turn;
            return new ItemUsedMessage
            {
                PlayerId = 0,
                Item = item,
                Position = road.Position + road.Right * lateral + road.Up * ProjectileRules.RideHeight,
                Velocity = Angles.Forward(heading) * speed,
                HeadingRadians = heading,
            };
        }

        private static float Signed(TrackSpline spline, float distance)
        {
            float wrapped = spline.WrapDistance(distance);
            return wrapped > spline.Length / 2f ? wrapped - spline.Length : wrapped;
        }
    }
}
