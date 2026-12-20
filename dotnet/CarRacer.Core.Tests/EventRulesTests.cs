using CarRacer.Core.Arena;
using CarRacer.Core.Race;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class EventRulesTests
    {
        [Theory]
        [InlineData(true, true, true, false, false, false, false)]
        [InlineData(false, true, true, false, false, false, false)]
        [InlineData(true, false, true, false, false, false, false)]
        [InlineData(true, true, false, false, false, false, false)]
        [InlineData(true, true, true, true, false, false, false)]
        [InlineData(true, true, true, false, true, false, false)]
        [InlineData(true, true, true, false, false, true, false)]
        [InlineData(true, true, true, false, false, false, true)]
        [InlineData(false, false, false, false, false, false, false)]
        [InlineData(false, false, false, true, true, true, true)]
        public void RulesSurviveTheWire(
            bool damage, bool items, bool carStats, bool ramps, bool gorillas, bool vehicles, bool pits)
        {
            var sent = new EventRules(damage, items, carStats, ramps, gorillas, vehicles, pits);
            var rules = EventRules.FromByte(sent.ToByte());
            Assert.Equal(damage, rules.Damage);
            Assert.Equal(items, rules.Items);
            Assert.Equal(carStats, rules.CarStats);
            Assert.Equal(ramps, rules.RampsAndBoosts);
            Assert.Equal(gorillas, rules.Gorillas);
            Assert.Equal(vehicles, rules.SillyVehicles);
            Assert.Equal(pits, rules.Pits);
        }

        [Fact]
        public void AZeroByteIsTheDefaultEverythingOnAndNothingSilly()
        {
            Assert.Equal(0, EventRules.Default.ToByte());
            var rules = EventRules.FromByte(0);
            Assert.True(rules.Damage && rules.Items && rules.CarStats);
            Assert.False(rules.RampsAndBoosts);
            Assert.False(rules.Gorillas);
            Assert.False(rules.SillyVehicles);
            Assert.False(rules.Pits, "damage mends by itself unless the host opens the pits");
        }

        [Fact]
        public void ChangingOneRuleKeepsTheOthers()
        {
            var ramps = EventRules.Default.WithRampsAndBoosts(true);
            Assert.True(ramps.WithDamage(false).RampsAndBoosts);
            Assert.True(ramps.WithItems(false).RampsAndBoosts);
            Assert.True(ramps.WithCarStats(false).RampsAndBoosts);
            Assert.True(ramps.WithItems(false).For(GameMode.Battle).RampsAndBoosts);
            Assert.False(ramps.WithDamage(false).WithRampsAndBoosts(false).Damage);
            Assert.True(ramps.WithGorillas(true).RampsAndBoosts);
            Assert.True(ramps.WithGorillas(true).WithRampsAndBoosts(false).Gorillas);
            Assert.True(ramps.WithGorillas(true).WithItems(false).For(GameMode.Battle).Gorillas);
            Assert.True(ramps.WithSillyVehicles(true).WithGorillas(true).RampsAndBoosts);
            Assert.True(ramps.WithSillyVehicles(true).WithCarStats(false).For(GameMode.Battle).SillyVehicles);

            var pits = EventRules.Default.WithPits(true);
            Assert.True(pits.WithDamage(false).WithItems(false).WithCarStats(false).Pits);
            Assert.True(pits.WithRampsAndBoosts(true).WithGorillas(true).WithSillyVehicles(true).For(GameMode.Battle).Pits);
            Assert.True(ramps.WithPits(true).RampsAndBoosts);
            Assert.True(ramps.WithSillyVehicles(true).WithPits(true).SillyVehicles);
            Assert.False(pits.WithPits(false).Pits);
        }

        [Fact]
        public void BattleAlwaysHasItems()
        {
            var noItems = EventRules.Default.WithItems(false);
            Assert.True(noItems.For(GameMode.Battle).Items);
            Assert.False(noItems.For(GameMode.Race).Items);
            Assert.False(noItems.For(GameMode.Monster).Items);
            Assert.False(noItems.WithDamage(false).For(GameMode.Battle).Damage, "only items are forced");
        }

        [Theory]
        [InlineData(GameMode.Race, true, true)]
        [InlineData(GameMode.Race, false, false)]
        [InlineData(GameMode.Battle, true, true)]
        [InlineData(GameMode.Battle, false, true)]
        [InlineData(GameMode.Monster, true, false)]
        [InlineData(GameMode.Monster, false, false)]
        public void OnlyRacesWithItemsOnAndBattleHaveItems(GameMode mode, bool items, bool expected)
        {
            Assert.Equal(expected, EventRules.Default.WithItems(items).ItemsIn(mode));
            Assert.Equal(mode != GameMode.Monster, EventRules.ModeHasItems(mode));
        }

        [Theory]
        [InlineData(GameMode.Race, RacePhase.Racing, true, true)]
        [InlineData(GameMode.Race, RacePhase.Racing, false, false)]
        [InlineData(GameMode.Race, RacePhase.Lobby, true, false)]
        [InlineData(GameMode.Race, RacePhase.Countdown, true, false)]
        [InlineData(GameMode.Race, RacePhase.Results, true, false)]
        [InlineData(GameMode.Battle, RacePhase.Racing, true, false)]
        [InlineData(GameMode.Monster, RacePhase.Racing, true, false)]
        public void DamageCountsOnlyWhileRacingARace(GameMode mode, RacePhase phase, bool damage, bool expected)
        {
            Assert.Equal(expected, EventRules.Default.WithDamage(damage).DamageIn(mode, phase));
        }

        [Theory]
        [InlineData(RacePhase.Lobby, false, true)]
        [InlineData(RacePhase.Lobby, true, true)]
        [InlineData(RacePhase.Countdown, false, false)]
        [InlineData(RacePhase.Racing, false, false)]
        [InlineData(RacePhase.Racing, true, true)]
        [InlineData(RacePhase.Results, false, false)]
        public void TheLobbyAlwaysKeepsCarStats(RacePhase phase, bool carStats, bool expected)
        {
            Assert.Equal(expected, EventRules.Default.WithCarStats(carStats).CarStatsIn(phase));
        }
    }
}
