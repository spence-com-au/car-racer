using System.Linq;
using CarRacer.Core.Arena;
using CarRacer.Core.Bots;
using CarRacer.Core.Race;
using CarRacer.Core.Session;
using CarRacer.Core.Track;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class DemoReelTests
    {
        private const ushort Version = 5;
        private const int Gates = 4;

        private long _now = 10_000;
        private readonly HostSession _host;
        private readonly HostRace _race;
        private readonly DemoReel _demo;

        public DemoReelTests()
        {
            _host = HostSession.Dedicated(new RecordingTransport(), Version, () => _now);
            var checkpointCounts = Enumerable.Repeat(Gates, TrackCatalog.Count).ToArray();
            _race = new HostRace(_host, checkpointCounts, () => _now, id => 0f);
            _demo = new DemoReel(_host, _race, () => _now, firstTrack: 2);
        }

        private void Tick()
        {
            _race.Tick();
            _demo.Tick();
        }

        private void StartRacing()
        {
            _now += HostRace.StartLeadMs + HostRace.CountdownMs;
            Tick();
            Assert.Equal(RacePhase.Racing, _race.Phase);
        }

        /// <summary>Every bot takes every checkpoint of the race under way, in grid order, and the race ends.</summary>
        private void FinishRace()
        {
            StartRacing();
            foreach (byte bot in _race.GridOrder)
            {
                for (int lap = 0; lap < _race.LapCount; lap++)
                {
                    for (int gate = 0; gate < Gates; gate++)
                    {
                        _race.ReportBotCheckpoint(bot, gate);
                    }
                }

                _race.ReportBotCheckpoint(bot, 0);
            }

            _now += 100;
            Tick();
            Assert.Equal(RacePhase.Results, _race.Phase);
        }

        /// <summary>Leaves the results up for as long as the demo shows them, then lines the next race up.</summary>
        private void NextRace()
        {
            _now += DemoReel.ResultsMs;
            Tick();
            Assert.Equal(RacePhase.Lobby, _race.Phase);
            Tick();
            Assert.Equal(RacePhase.Countdown, _race.Phase);
        }

        [Fact]
        public void ARaceOfHardBotsStartsAtOnceOnTheFirstTrack()
        {
            Tick();

            Assert.Equal(RacePhase.Countdown, _race.Phase);
            Assert.Equal(GameMode.Race, _race.Mode);
            Assert.Equal(2, _race.TrackIndex);
            Assert.Equal(DemoReel.Laps, _race.LapCount);
            Assert.Equal(LobbyRoster.MaxPlayers, _host.Roster.Count);
            Assert.True(_host.Roster.Players.All(p => p.IsBot));
            Assert.Equal(BotDifficulty.Hard, _host.Settings.BotDifficulty);
            Assert.True(_race.Rules.Items, "items fly in the demo");
            Assert.True(_race.Rules.Damage);
        }

        [Fact]
        public void TheResultsStayUpForAWhileThenTheNextRaceIsOnTheNextTrack()
        {
            Tick();
            FinishRace();

            _now += DemoReel.ResultsMs - 100;
            Tick();
            Assert.Equal(RacePhase.Results, _race.Phase);

            NextRace();
            Assert.Equal(3, _race.TrackIndex);
            Assert.Equal(LobbyRoster.MaxPlayers, _host.Roster.Count);
        }

        [Fact]
        public void AfterTheLastTrackTheDemoGoesRoundAgain()
        {
            Tick();
            for (int race = 1; race < TrackCatalog.Count; race++)
            {
                FinishRace();
                NextRace();
            }

            Assert.Equal(1, _race.TrackIndex);
            FinishRace();
            NextRace();
            Assert.Equal(2, _race.TrackIndex);
        }

        [Fact]
        public void TheCameraWatchesThePoleSitterThenCutsBackThroughTheOrder()
        {
            Tick();
            byte pole = _race.GridOrder[0];
            Assert.Equal(pole, _demo.Watched);

            _now += DemoReel.WatchMs - 100;
            Tick();
            Assert.Equal(RacePhase.Racing, _race.Phase);
            Assert.Equal(pole, _demo.Watched);

            // Each cut is to the car behind in the standings, and after the last car it is back to the leader.
            var order = _race.Standings.Order.Select(e => e.PlayerId).ToList();
            int at = order.IndexOf(pole);
            for (int cut = 1; cut <= order.Count; cut++)
            {
                _now += cut == 1 ? 100 : DemoReel.WatchMs;
                Tick();
                Assert.Equal(order[(at + cut) % order.Count], _demo.Watched);
            }
        }

        [Fact]
        public void NobodyIsWatchedBetweenRaces()
        {
            Tick();
            FinishRace();
            Assert.NotEqual(HostSession.NoPlayer, _demo.Watched);

            _now += DemoReel.ResultsMs;
            Tick();
            Assert.Equal(RacePhase.Lobby, _race.Phase);
            Assert.Equal(HostSession.NoPlayer, _demo.Watched);
            Assert.Empty(_host.Roster.Players);
        }
    }
}
