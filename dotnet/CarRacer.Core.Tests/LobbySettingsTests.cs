using System;
using CarRacer.Core.Arena;
using CarRacer.Core.Bots;
using CarRacer.Core.Session;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class LobbySettingsTests
    {
        [Fact]
        public void TheModeButtonStepsThroughEveryModeAndWraps()
        {
            var mode = GameMode.Race;
            foreach (GameMode expected in Enum.GetValues(typeof(GameMode)))
            {
                Assert.Equal(expected, mode);
                mode = LobbySettings.NextMode(mode);
            }

            Assert.Equal(GameMode.Race, mode);
        }

        [Fact]
        public void CleaningResetsAModeTheLobbyDoesNotOfferToARace()
        {
            var settings = LobbySettings.Default;
            settings.Mode = (GameMode)1;
            Assert.Equal(GameMode.Race, settings.Clean().Mode);
            Assert.Equal(GameMode.Race, LobbySettings.NextMode((GameMode)99));
        }

        [Fact]
        public void CleaningKeepsEveryCityAndResetsAnUnknownOneToTheFirst()
        {
            var settings = LobbySettings.Default;
            Assert.Equal(0, settings.City);
            settings.City = CityCatalog.Count - 1;
            Assert.Equal(CityCatalog.Count - 1, settings.Clean().City);
            settings.City = CityCatalog.Count;
            Assert.Equal(0, settings.Clean().City);
        }

        [Fact]
        public void TheBotButtonStepsThroughEveryDifficultyEasiestFirstAndWraps()
        {
            var difficulty = BotDifficulty.VeryEasy;
            foreach (var expected in new[] { BotDifficulty.Easy, BotDifficulty.Normal, BotDifficulty.Hard, BotDifficulty.VeryEasy })
            {
                difficulty = LobbySettings.NextDifficulty(difficulty);
                Assert.Equal(expected, difficulty);
            }
        }

        [Fact]
        public void CleaningKeepsEveryDifficultyAndResetsAnUnknownOneToNormal()
        {
            foreach (BotDifficulty difficulty in Enum.GetValues(typeof(BotDifficulty)))
            {
                var settings = LobbySettings.Default;
                settings.BotDifficulty = difficulty;
                Assert.Equal(difficulty, settings.Clean().BotDifficulty);
            }

            var unknown = LobbySettings.Default;
            unknown.BotDifficulty = (BotDifficulty)99;
            Assert.Equal(BotDifficulty.Normal, unknown.Clean().BotDifficulty);
        }
    }
}
