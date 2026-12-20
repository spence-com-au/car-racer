using System.Collections.Generic;
using System.Linq;
using CarRacer.Core.Arena;
using CarRacer.Core.Net;
using CarRacer.Core.Numerics;
using CarRacer.Core.Race;
using CarRacer.Core.Session;
using CarRacer.Core.Track;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class TrackCatalogPlacementTests
    {
        [Fact]
        public void TheCatalogHoldsEveryBuiltInTrackInOrder()
        {
            var all = SampleTracks.All();
            Assert.Equal(all.Length, TrackCatalog.Count);
            for (int i = 0; i < all.Length; i++)
            {
                Assert.Equal(all[i].Id, TrackCatalog.Layouts[i].Definition.Id);
                Assert.Equal(all[i].CheckpointCount, TrackCatalog.Layouts[i].CheckpointCount);
                Assert.Equal(new TrackLayout(all[i]).Spline.Length, TrackCatalog.Layouts[i].Spline.Length, 1);
            }
        }

        [Fact]
        public void MovingATrackMovesEveryPointAndKeepsTheRest()
        {
            var offset = new Vec3(10f, 2f, -5f);
            foreach (var original in SampleTracks.All())
            {
                var before = original.Points.Select(p => p.Position).ToArray();
                var moved = TrackCatalog.Moved(original, offset);
                Assert.Equal(before.Length, moved.Points.Length);
                for (int i = 0; i < before.Length; i++)
                {
                    Assert.Equal(before[i], original.Points[i].Position);
                    Assert.Equal(before[i] + offset, moved.Points[i].Position);
                    Assert.Equal(original.Points[i].Width, moved.Points[i].Width);
                    Assert.Equal(original.Points[i].BankDegrees, moved.Points[i].BankDegrees);
                }

                // Found by reflection, so a field added to `TrackDefinition` cannot be dropped by `Moved` unnoticed.
                foreach (var field in typeof(TrackDefinition).GetFields().Where(f => f.Name != nameof(TrackDefinition.Points)))
                {
                    Assert.Equal(field.GetValue(original), field.GetValue(moved));
                }
            }
        }

        [Fact]
        public void OutOfRangeTrackIndicesFallBackToTheFirst()
        {
            Assert.Equal(1, TrackCatalog.Clamp(1));
            Assert.Equal(0, TrackCatalog.Clamp(-1));
            Assert.Equal(0, TrackCatalog.Clamp(TrackCatalog.Count));
        }

        [Fact]
        public void TracksAndArenasKeepToTheirOwnGround()
        {
            var areas = new List<(string Name, float MinX, float MaxX, float MinZ, float MaxZ)>();
            foreach (var layout in TrackCatalog.Layouts)
            {
                var (minX, maxX, minZ, maxZ) = TrackCatalog.Ground(layout);
                areas.Add((layout.Definition.Id, minX, maxX, minZ, maxZ));
            }

            foreach (var mode in new[] { GameMode.Battle, GameMode.Monster })
            {
                var centre = ArenaLayout.CentreFor(mode);
                float reach = ArenaLayout.GroundReach(mode);
                areas.Add((mode.ToString(), centre.X - reach, centre.X + reach, centre.Z - reach, centre.Z + reach));
            }

            for (int a = 0; a < areas.Count; a++)
            {
                for (int b = a + 1; b < areas.Count; b++)
                {
                    bool overlap = areas[a].MinX < areas[b].MaxX && areas[b].MinX < areas[a].MaxX
                        && areas[a].MinZ < areas[b].MaxZ && areas[b].MinZ < areas[a].MaxZ;
                    Assert.False(overlap, $"{areas[a].Name} overlaps {areas[b].Name}");
                }
            }
        }

        [Fact]
        public void TheWorldsGrassReachesAsFarAsTheCamerasSeePastEveryTrackOnEarthAndArena()
        {
            var world = TrackCatalog.WorldGround();
            var areas = TrackCatalog.Layouts.Where(l => l.Definition.Setting == TrackSetting.Earth)
                .Select(TrackCatalog.Ground).ToList();
            foreach (var mode in new[] { GameMode.Battle, GameMode.Monster })
            {
                var centre = ArenaLayout.CentreFor(mode);
                float reach = ArenaLayout.GroundReach(mode);
                areas.Add((centre.X - reach, centre.X + reach, centre.Z - reach, centre.Z + reach));
            }

            const float sight = TrackCatalog.ViewDistance - 0.01f;
            foreach (var area in areas)
            {
                Assert.True(area.MinX - world.MinX >= sight, $"{area} in {world}");
                Assert.True(world.MaxX - area.MaxX >= sight, $"{area} in {world}");
                Assert.True(area.MinZ - world.MinZ >= sight, $"{area} in {world}");
                Assert.True(world.MaxZ - area.MaxZ >= sight, $"{area} in {world}");
            }
        }

        [Fact]
        public void TheSpaceTracksAreInSpaceOutOfSightOfTheGrass()
        {
            var world = TrackCatalog.WorldGround();
            Assert.False(SpaceRules.Contains(new Vec3(world.MaxX, 0f, 0f)));
            var space = TrackCatalog.Layouts.Where(l => l.Definition.Setting == TrackSetting.Space).ToList();
            Assert.NotEmpty(space);
            foreach (var layout in space)
            {
                var ground = TrackCatalog.Ground(layout);
                Assert.True(SpaceRules.Contains(new Vec3(ground.MinX, 0f, 0f)), layout.Definition.Id);
                Assert.True(ground.MinX - world.MaxX >= TrackCatalog.ViewDistance, layout.Definition.Id);
            }
        }

        [Fact]
        public void TheWaterTracksAreFlatOnTheLakeOutOfSightOfTheGrass()
        {
            var world = TrackCatalog.WorldGround();
            Assert.False(WaterRules.Contains(new Vec3(world.MinX, 0f, 0f)));
            var water = TrackCatalog.Layouts.Where(l => l.Definition.Setting == TrackSetting.Water).ToList();
            Assert.NotEmpty(water);
            foreach (var layout in water)
            {
                var ground = TrackCatalog.Ground(layout);
                Assert.True(WaterRules.Contains(new Vec3(ground.MaxX, 0f, 0f)), layout.Definition.Id);
                Assert.True(world.MinX - ground.MaxX >= TrackCatalog.ViewDistance, layout.Definition.Id);

                // Boats float, so the course lies on the lake's surface all the way round.
                Assert.All(layout.Spline.SampleEvenly(1f), s => Assert.Equal(0f, s.Position.Y, 3));
            }

            // The lake reaches the horizon round them but stops short of the grass, so the two never overlap.
            var lake = TrackCatalog.Lake();
            Assert.True(lake.MaxX < world.MinX, $"{lake} meets {world}");
            Assert.All(water, l => Assert.True(
                TrackCatalog.Ground(l).MinX - lake.MinX >= TrackCatalog.ViewDistance, l.Definition.Id));

            Assert.All(
                TrackCatalog.Layouts.Where(l => l.Definition.Setting != TrackSetting.Water),
                l => Assert.False(WaterRules.Contains(new Vec3(TrackCatalog.Ground(l).MinX, 0f, 0f)), l.Definition.Id));
        }
    }

    public class TrackChoiceTests
    {
        private const ushort Version = 17;

        private readonly long _now = 10_000;
        private readonly HostSession _host;
        private readonly HostRace _race;
        private readonly GuestRace _guestRace;

        public TrackChoiceTests()
        {
            var hostLink = new HostLink();
            _host = new HostSession(hostLink, "Host", Version, () => _now);
            _race = new HostRace(_host, new[] { 4, 6, 10 }, () => _now, id => 0f);
            _guestRace = new GuestRace(hostLink.Join(_host, "Guest", Version, () => _now), () => _now);
        }

        [Fact]
        public void TheCountdownTellsGuestsTheTrack()
        {
            Assert.True(_race.Start(2, GameMode.Race, 2));
            Assert.Equal(2, _race.TrackIndex);
            Assert.Equal(2, _guestRace.TrackIndex);

            // The race is refereed with that track's checkpoints.
            Assert.Equal(10, _race.Tracker.CheckpointCount);
        }

        [Fact]
        public void ATrackThatDoesNotExistIsRefused()
        {
            Assert.False(_race.Start(2, GameMode.Race, 3));
            Assert.False(_race.Start(2, GameMode.Race, -1));
            Assert.Equal(RacePhase.Lobby, _race.Phase);
        }

        [Fact]
        public void ArenasIgnoreTheTrack()
        {
            Assert.True(_race.Start(1, GameMode.Battle, 2));
            Assert.Equal(0, _race.TrackIndex);
            Assert.Equal(0, _guestRace.TrackIndex);
        }

        [Fact]
        public void TheTrackIndexSurvivesTheWire()
        {
            var countdown = Assert.IsType<RaceCountdownMessage>(MessageCodec.Decode(MessageCodec.Encode(new RaceCountdownMessage { LapCount = 3, Mode = GameMode.Race, TrackIndex = 2 })));
            Assert.Equal(2, countdown.TrackIndex);
            Assert.Equal(3, countdown.LapCount);
        }
    }
}
