using System;
using System.Collections.Generic;
using CarRacer.Core.Arena;
using CarRacer.Core.Bots;
using CarRacer.Core.Race;
using CarRacer.Core.Track;

namespace CarRacer.Core.Session
{
    /// <summary>
    /// The demo (design doc §7.3): a full grid of bots races with nobody driving, one race after another, each on the
    /// next track, while the camera cuts from car to car. It runs a host with no player of its own and no guests
    /// (<see cref="HostSession.Dedicated"/>) in place of <see cref="HostLobbyRules"/>: it starts each race as soon as
    /// the lobby opens, leaves the results up for <see cref="ResultsMs"/>, and says which car to watch.
    /// </summary>
    public sealed class DemoReel
    {
        public const int Laps = 2;

        /// <summary>How long a race's results stay up before the next race lines up.</summary>
        public const long ResultsMs = 6000;

        /// <summary>How long the camera watches one car before it cuts to the next.</summary>
        public const long WatchMs = 8000;

        private readonly HostSession _session;
        private readonly HostRace _race;
        private readonly Func<long> _clockMs;
        private int _nextTrack;
        private long _watchedAtMs;
        private long _resultsAtMs = -1;

        /// <param name="firstTrack">The track of the first race, so each demo needn't open on the same one.</param>
        public DemoReel(HostSession session, HostRace race, Func<long> clockMs, int firstTrack)
        {
            _session = session;
            _race = race;
            _clockMs = clockMs;
            _nextTrack = TrackCatalog.Clamp(firstTrack);
        }

        /// <summary>The car the camera watches, or <see cref="HostSession.NoPlayer"/> between races.</summary>
        public byte Watched { get; private set; } = HostSession.NoPlayer;

        /// <summary>
        /// What every demo race is: a race of <see cref="Laps"/> on track <paramref name="track"/> by the default
        /// rules, so items fly and cars take damage, with the grid full of Hard bots, who race closest.
        /// </summary>
        public static LobbySettings SettingsFor(int track)
        {
            var settings = LobbySettings.Default;
            settings.Mode = GameMode.Race;
            settings.Laps = Laps;
            settings.Track = track;
            settings.BotFill = LobbyRoster.MaxPlayers;
            settings.BotDifficulty = BotDifficulty.Hard;
            return settings;
        }

        /// <summary>Call every frame.</summary>
        public void Tick()
        {
            long now = _clockMs();
            switch (_race.Phase)
            {
                case RacePhase.Lobby:
                    StartNextRace(now);
                    break;
                case RacePhase.Results:
                    if (_resultsAtMs < 0)
                    {
                        _resultsAtMs = now;
                    }
                    else if (now - _resultsAtMs >= ResultsMs)
                    {
                        _resultsAtMs = -1;
                        Watched = HostSession.NoPlayer;
                        _race.ReturnToLobby();
                    }

                    break;
                default:
                    if (now - _watchedAtMs >= WatchMs)
                    {
                        Watch(NextCar(), now);
                    }

                    break;
            }
        }

        private void StartNextRace(long now)
        {
            var settings = SettingsFor(_nextTrack);
            _session.ChangeSettings(settings);
            if (!_race.Start(settings.Laps, settings.Mode, settings.Track))
            {
                return;
            }

            _nextTrack = (_nextTrack + 1) % TrackCatalog.Count;
            Watch(_race.GridOrder.Count > 0 ? _race.GridOrder[0] : HostSession.NoPlayer, now);
        }

        private void Watch(byte playerId, long now)
        {
            Watched = playerId;
            _watchedAtMs = now;
        }

        /// <summary>The car behind the watched one in the race order, or the leader after the last.</summary>
        private byte NextCar()
        {
            var order = new List<byte>();
            if (_race.Standings != null)
            {
                foreach (var entry in _race.Standings.Order)
                {
                    order.Add(entry.PlayerId);
                }
            }
            else
            {
                order.AddRange(_race.GridOrder);
            }

            if (order.Count == 0)
            {
                return Watched;
            }

            return order[(order.IndexOf(Watched) + 1) % order.Count];
        }
    }
}
