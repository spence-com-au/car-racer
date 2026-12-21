using CarRacer.Core.Arena;
using CarRacer.Core.Art;
using CarRacer.Core.Numerics;
using CarRacer.Core.Race;
using CarRacer.Core.Session;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class EventCarsTests
    {
        [Theory]
        [InlineData(RacePhase.Lobby, RacePhase.Countdown, true)]
        [InlineData(RacePhase.Results, RacePhase.Countdown, true)]
        [InlineData(RacePhase.Countdown, RacePhase.Racing, false)]
        [InlineData(RacePhase.Lobby, RacePhase.Racing, true)]
        [InlineData(RacePhase.Racing, RacePhase.Results, false)]
        [InlineData(RacePhase.Results, RacePhase.Lobby, false)]
        [InlineData(RacePhase.Countdown, RacePhase.Lobby, false)]
        public void CarsLineUpAtTheCountdownOrAtAGoThatCameWithoutOne(RacePhase previous, RacePhase phase, bool expected)
        {
            Assert.Equal(expected, EventCars.LinesUp(previous, phase));
        }

        [Theory]
        [InlineData(RacePhase.Lobby, GameMode.Race, 0, 2)]
        [InlineData(RacePhase.Lobby, GameMode.Race, 1, 1)]
        [InlineData(RacePhase.Lobby, GameMode.Battle, 0, 1)]
        [InlineData(RacePhase.Lobby, GameMode.Tag, 0, 1)]
        [InlineData(RacePhase.Countdown, GameMode.Race, 0, 1)]
        [InlineData(RacePhase.Racing, GameMode.Race, 0, 1)]
        [InlineData(RacePhase.Results, GameMode.Race, 0, 1)]
        public void TheLobbyShowsTheTrackPickedForASingleRace(RacePhase phase, GameMode mode, int cup, int expected)
        {
            var next = LobbySettings.Default;
            next.Mode = mode;
            next.Track = 2;
            next.Cup = cup;
            Assert.Equal(expected, EventCars.LobbyTrack(phase, next, current: 1));
        }

        [Theory]
        [InlineData(GameMode.Monster, RacePhase.Countdown, true)]
        [InlineData(GameMode.Monster, RacePhase.Racing, true)]
        [InlineData(GameMode.Monster, RacePhase.Results, true)]
        [InlineData(GameMode.Monster, RacePhase.Lobby, false)]
        [InlineData(GameMode.Race, RacePhase.Racing, false)]
        [InlineData(GameMode.Battle, RacePhase.Racing, false)]
        public void CarsAreTrucksThroughMonsterJamButNotInItsLobby(GameMode mode, RacePhase phase, bool expected)
        {
            Assert.Equal(expected, EventCars.AreTrucks(mode, phase));
        }

        [Theory]
        [InlineData(GameMode.Race, RacePhase.Racing, 0f, BodyStyle.Car)]
        [InlineData(GameMode.Race, RacePhase.Racing, -3000f, BodyStyle.Boat)]
        [InlineData(GameMode.Race, RacePhase.Lobby, -3000f, BodyStyle.Boat)]
        [InlineData(GameMode.Race, RacePhase.Lobby, 3000f, BodyStyle.Car)]
        [InlineData(GameMode.Monster, RacePhase.Racing, 0f, BodyStyle.MonsterTruck)]
        [InlineData(GameMode.Monster, RacePhase.Lobby, -3000f, BodyStyle.Boat)]
        [InlineData(GameMode.Tag, RacePhase.Racing, 350f, BodyStyle.Car)]
        public void CarsAreBoatsOnTheWaterAndTrucksThroughMonsterJam(
            GameMode mode, RacePhase phase, float x, BodyStyle expected)
        {
            Assert.Equal(expected, EventCars.StyleAt(mode, phase, new Vec3(x, 0f, 0f)));
        }

        [Theory]
        [InlineData(GameMode.Tag, RacePhase.Countdown, true)]
        [InlineData(GameMode.Tag, RacePhase.Racing, true)]
        [InlineData(GameMode.Tag, RacePhase.Results, true)]
        [InlineData(GameMode.Tag, RacePhase.Lobby, false)]
        [InlineData(GameMode.Race, RacePhase.Racing, false)]
        [InlineData(GameMode.Battle, RacePhase.Racing, false)]
        public void CarsAreInTheCityThroughTagButNotInItsLobby(GameMode mode, RacePhase phase, bool expected)
        {
            Assert.Equal(expected, EventCars.InCity(mode, phase));
        }

        [Theory]
        [InlineData(GameMode.Race, RacePhase.Countdown, true, false, true)]
        [InlineData(GameMode.Race, RacePhase.Racing, true, false, true)]
        [InlineData(GameMode.Race, RacePhase.Results, true, false, true)]
        [InlineData(GameMode.Race, RacePhase.Racing, false, true, false)]
        [InlineData(GameMode.Battle, RacePhase.Racing, true, true, false)]
        [InlineData(GameMode.Monster, RacePhase.Racing, true, true, false)]
        [InlineData(GameMode.Race, RacePhase.Lobby, true, false, false)]
        [InlineData(GameMode.Battle, RacePhase.Lobby, false, true, true)]
        public void RampsGorillasAndPitsAreOutForARaceThatHasThemAndInTheLobbyBeforeOne(
            GameMode mode, RacePhase phase, bool now, bool next, bool expected)
        {
            var rules = EventRules.Default.WithRampsAndBoosts(now);
            var nextRules = EventRules.Default.WithRampsAndBoosts(next);
            Assert.Equal(expected, EventCars.RampsAndBoostsOut(mode, phase, rules, nextRules));
            Assert.False(EventCars.GorillasOut(mode, phase, rules, nextRules), "each has its own rule");

            var gorillas = EventRules.Default.WithGorillas(now);
            Assert.Equal(expected, EventCars.GorillasOut(mode, phase, gorillas, EventRules.Default.WithGorillas(next)));

            Assert.False(EventCars.PitsOpen(mode, phase, rules, nextRules), "the pits have their own rule too");
            var pits = EventRules.Default.WithPits(now);
            Assert.Equal(expected, EventCars.PitsOpen(mode, phase, pits, EventRules.Default.WithPits(next)));
        }

        [Theory]
        [InlineData(GameMode.Race, RacePhase.Countdown, true, false, true)]
        [InlineData(GameMode.Race, RacePhase.Results, true, false, true)]
        [InlineData(GameMode.Race, RacePhase.Racing, false, true, false)]
        [InlineData(GameMode.Battle, RacePhase.Racing, true, false, true)]
        [InlineData(GameMode.Monster, RacePhase.Racing, true, true, false)]
        [InlineData(GameMode.Race, RacePhase.Lobby, true, false, false)]
        [InlineData(GameMode.Monster, RacePhase.Lobby, false, true, true)]
        public void SillyVehiclesAreOutForAnyEventButMonsterJamThatHasThemAndInTheLobbyBeforeOne(
            GameMode mode, RacePhase phase, bool now, bool next, bool expected)
        {
            var rules = EventRules.Default.WithSillyVehicles(now);
            var nextRules = EventRules.Default.WithSillyVehicles(next);
            Assert.Equal(expected, EventCars.SillyVehiclesOut(mode, phase, rules, nextRules));
            var gorillas = EventRules.Default.WithGorillas(now);
            var nextGorillas = EventRules.Default.WithGorillas(next);
            Assert.False(EventCars.SillyVehiclesOut(mode, phase, gorillas, nextGorillas), "each has its own rule");
        }

        [Fact]
        public void TrucksBumpHarderThanCars()
        {
            Assert.Equal(MonsterRules.BumpExaggeration, EventCars.BumpExaggeration(true, 1.4f));
            Assert.Equal(1.4f, EventCars.BumpExaggeration(false, 1.4f));
        }
    }
}
