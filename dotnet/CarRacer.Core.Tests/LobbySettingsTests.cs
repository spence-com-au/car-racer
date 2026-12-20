using System;
using System.Linq;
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
            // Every mode but Tag, which the lobby offers once its city is in the game (design doc §16, M26).
            var mode = GameMode.Race;
            foreach (GameMode expected in Enum.GetValues(typeof(GameMode)).Cast<GameMode>().Where(m => m != GameMode.Tag))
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
