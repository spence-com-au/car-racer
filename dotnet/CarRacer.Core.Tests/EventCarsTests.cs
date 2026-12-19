using CarRacer.Core.Arena;
using CarRacer.Core.Net;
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

        [Fact]
        public void TrucksBumpHarderThanCars()
        {
            Assert.Equal(MonsterRules.BumpExaggeration, EventCars.BumpExaggeration(true, 1.4f));
            Assert.Equal(1.4f, EventCars.BumpExaggeration(false, 1.4f));
        }

        [Fact]
        public void AnItemHitLandsOnceOnTheRisingEdgeOfASpinOutOrAFlatTyre()
        {
            var before = CarStateFlags.None;
            Assert.False(EventCars.ItemHitLanded(CarStateFlags.Drifting, ref before));
            Assert.True(EventCars.ItemHitLanded(CarStateFlags.SpunOut, ref before));
            Assert.False(EventCars.ItemHitLanded(CarStateFlags.SpunOut, ref before), "the same spin-out");
            Assert.False(EventCars.ItemHitLanded(CarStateFlags.None, ref before));
            Assert.True(EventCars.ItemHitLanded(CarStateFlags.SpunOut, ref before), "a second spin-out counts again");

            // Nails pop a tyre without a spin-out; a spin-out while still on the flat is a hit of its own.
            before = CarStateFlags.None;
            Assert.True(EventCars.ItemHitLanded(CarStateFlags.FlatLeft, ref before));
            Assert.False(EventCars.ItemHitLanded(CarStateFlags.FlatLeft, ref before), "still on the same flat");
            Assert.True(EventCars.ItemHitLanded(CarStateFlags.FlatLeft | CarStateFlags.SpunOut, ref before));
            Assert.False(EventCars.ItemHitLanded(CarStateFlags.FlatLeft, ref before));
            Assert.False(EventCars.ItemHitLanded(CarStateFlags.None, ref before));
            Assert.True(EventCars.ItemHitLanded(CarStateFlags.FlatRight, ref before));
        }
    }
}
