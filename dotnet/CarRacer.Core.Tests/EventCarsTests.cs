using CarRacer.Core.Arena;
using CarRacer.Core.Race;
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
        [InlineData(GameMode.Monster, RacePhase.Countdown, true)]
        [InlineData(GameMode.Monster, RacePhase.Racing, true)]
        [InlineData(GameMode.Monster, RacePhase.Results, true)]
        [InlineData(GameMode.Monster, RacePhase.Lobby, false)]
        [InlineData(GameMode.Race, RacePhase.Racing, false)]
        [InlineData(GameMode.Sumo, RacePhase.Racing, false)]
        [InlineData(GameMode.Battle, RacePhase.Racing, false)]
        public void CarsAreTrucksThroughMonsterJamButNotInItsLobby(GameMode mode, RacePhase phase, bool expected)
        {
            Assert.Equal(expected, EventCars.AreTrucks(mode, phase));
        }

        [Theory]
        [InlineData(GameMode.Race, RacePhase.Countdown, true, false, true)]
        [InlineData(GameMode.Race, RacePhase.Racing, true, false, true)]
        [InlineData(GameMode.Race, RacePhase.Results, true, false, true)]
        [InlineData(GameMode.Race, RacePhase.Racing, false, true, false)]
        [InlineData(GameMode.Sumo, RacePhase.Racing, true, true, false)]
        [InlineData(GameMode.Monster, RacePhase.Racing, true, true, false)]
        [InlineData(GameMode.Race, RacePhase.Lobby, true, false, false)]
        [InlineData(GameMode.Sumo, RacePhase.Lobby, false, true, true)]
        public void RampsAndGorillasAreOutForARaceThatHasThemAndInTheLobbyBeforeOne(
            GameMode mode, RacePhase phase, bool now, bool next, bool expected)
        {
            var rules = EventRules.Default.WithRampsAndBoosts(now);
            var nextRules = EventRules.Default.WithRampsAndBoosts(next);
            Assert.Equal(expected, EventCars.RampsAndBoostsOut(mode, phase, rules, nextRules));
            Assert.False(EventCars.GorillasOut(mode, phase, rules, nextRules), "each has its own rule");

            var gorillas = EventRules.Default.WithGorillas(now);
            Assert.Equal(expected, EventCars.GorillasOut(mode, phase, gorillas, EventRules.Default.WithGorillas(next)));
        }

        [Theory]
        [InlineData(GameMode.Race, RacePhase.Countdown, true, false, true)]
        [InlineData(GameMode.Race, RacePhase.Results, true, false, true)]
        [InlineData(GameMode.Race, RacePhase.Racing, false, true, false)]
        [InlineData(GameMode.Sumo, RacePhase.Racing, true, false, true)]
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

        [Fact]
        public void ASpinOutStartsOnceOnItsRisingEdge()
        {
            bool wasSpunOut = false;
            Assert.False(EventCars.SpinOutStarted(false, ref wasSpunOut));
            Assert.True(EventCars.SpinOutStarted(true, ref wasSpunOut));
            Assert.False(EventCars.SpinOutStarted(true, ref wasSpunOut), "still spinning from the same hit");
            Assert.False(EventCars.SpinOutStarted(false, ref wasSpunOut));
            Assert.True(EventCars.SpinOutStarted(true, ref wasSpunOut), "a second spin-out counts again");
        }
    }
}
