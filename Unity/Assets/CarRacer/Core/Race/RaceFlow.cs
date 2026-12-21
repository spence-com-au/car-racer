using System;
using System.Collections.Generic;
using CarRacer.Core.Arena;
using CarRacer.Core.Art;
using CarRacer.Core.Items;
using CarRacer.Core.Net;
using CarRacer.Core.Numerics;
using CarRacer.Core.Session;
using CarRacer.Core.Track;

namespace CarRacer.Core.Race
{
    public enum RacePhase
    {
        Lobby,
        Countdown,
        Racing,
        Results,
    }

    /// <summary>What the race screen needs, the same on the host and on guests.</summary>
    public interface IRaceView
    {
        RacePhase Phase { get; }
        int LapCount { get; }

        /// <summary>Race, Battle, Monster, Tag or Reverse Tag; set by each countdown.</summary>
        GameMode Mode { get; }

        /// <summary>Which track a race is on (an index into the game's track list); set by each countdown.</summary>
        int TrackIndex { get; }

        /// <summary>
        /// Which city Tag is in (an index into <see cref="CityCatalog"/>), 0 otherwise; set by each countdown.
        /// </summary>
        int City { get; }

        /// <summary>The host's rules for the current event, as they apply in its mode; set by each countdown.</summary>
        EventRules Rules { get; }

        /// <summary>The start slot (grid slot, or spot round an arena) of <paramref name="playerId"/> in the current event.</summary>
        int GridSlotOf(byte playerId);

        /// <summary>When the race starts (or started), in this phone's clock.</summary>
        long StartAtLocalMs { get; }

        /// <summary>Latest race order from the host; null before the first update of a race.</summary>
        StandingsMessage Standings { get; }

        /// <summary>Final results; null until the race ends.</summary>
        RaceResultsMessage Results { get; }

        /// <summary>
        /// Tag (design doc §7.0): who is It, first from the countdown's grid order (It starts on pole) and then from
        /// each tag the host announces; <see cref="HostSession.NoPlayer"/> in other events.
        /// </summary>
        byte ItId { get; }

        /// <summary>
        /// Tag: when <see cref="ItId"/> can tag, or in Reverse Tag lose It, in this phone's clock: at the end of the
        /// start hold, and <see cref="TagRules.CooldownMs"/> after each tag.
        /// </summary>
        long ItCanTagFromLocalMs { get; }

        /// <summary>Call every frame.</summary>
        void Tick();

        /// <summary>This phone's car crossed checkpoint <paramref name="index"/> (from <see cref="CheckpointDetector"/>).</summary>
        void ReportOwnCheckpoint(int index);

        /// <summary>
        /// Monster Jam (design doc §7.0): this phone's truck landed a jump of <paramref name="airMs"/>
        /// (<see cref="StuntKind.Air"/>) or crushed <paramref name="victimId"/>'s truck (<see cref="StuntKind.Crush"/>).
        /// </summary>
        void ReportOwnStunt(StuntKind kind, long airMs, byte victimId);

        /// <summary>
        /// Battle (design doc §7.0): an item hit landed on this phone's own car (it spun out or got a flat tyre; a
        /// Shield didn't stop it), which costs a life.
        /// </summary>
        void ReportOwnItemHit();
    }

    /// <summary>
    /// The host's race referee (design doc §2, §7.1): starts a synced countdown, validates every
    /// player's checkpoints with a <see cref="RaceTracker"/>, announces finishers, broadcasts
    /// standings, ends the race when everyone is home or 30 s after the winner, and reopens the lobby.
    /// In Battle (§7.0) it referees with an <see cref="EliminationTracker"/> instead: each spin-out
    /// costs a life, and the event ends when at most one car is left or the time runs out. Battle
    /// standings carry each player's lives in <see cref="StandingsEntry.LapsCompleted"/> and, once
    /// they are out, their place in <see cref="StandingsEntry.FinishPosition"/>; results carry how
    /// long each lasted as the race time. In Monster Jam it keeps score with a <see cref="StuntTracker"/>
    /// from the stunts each phone reports, standings and results carry the points, and the event
    /// ends when the time runs out. In Tag it draws who starts as It, keeps time with a <see cref="TagTracker"/> from
    /// the touches each phone reports and announces each tag; standings and results carry time as It, and the event
    /// ends when the time runs out.
    /// </summary>
    public sealed class HostRace : IRaceView
    {
        /// <summary>The 3-2-1 countdown.</summary>
        public const long CountdownMs = 3000;

        /// <summary>Extra time before the countdown so the start message reaches every guest first.</summary>
        public const long StartLeadMs = 500;

        /// <summary>Once someone finishes, the others have this long before the race ends without them.</summary>
        public const long PostFinishMs = 30000;

        public const long StandingsIntervalMs = 500;

        private readonly HostSession _session;
        private readonly IReadOnlyList<int> _checkpointCounts;
        private readonly Func<long> _clockMs;
        private readonly Func<int, float> _fractionToNextCheckpoint;
        private readonly CarPositionLookup _carPositions;
        private readonly Func<double> _random01;
        private readonly Dictionary<int, string> _names = new Dictionary<int, string>();
        private readonly List<byte> _gridOrder = new List<byte>();
        private long _firstFinishMs = -1;
        private long _nextStandingsMs;

        /// <param name="checkpointCounts">Each track's checkpoint count, by track index.</param>
        /// <param name="fractionToNextCheckpoint">How far (0..1) a player's car is towards its next checkpoint, from track geometry.</param>
        /// <param name="carPositions">Where the host sees each car, for Monster Jam's crushes and Tag's tags; not needed for races.</param>
        /// <param name="random01">A number in [0, 1), to draw who starts as It in Tag; a shared random one by default.</param>
        public HostRace(
            HostSession session,
            IReadOnlyList<int> checkpointCounts,
            Func<long> clockMs,
            Func<int, float> fractionToNextCheckpoint,
            CarPositionLookup carPositions = null,
            Func<double> random01 = null)
        {
            _session = session;
            _checkpointCounts = checkpointCounts;
            _clockMs = clockMs;
            _fractionToNextCheckpoint = fractionToNextCheckpoint;
            _carPositions = carPositions;
            _random01 = random01 ?? new Random().NextDouble;
            _session.CheckpointReceived += OnCheckpoint;
            _session.StuntReceived += OnStunt;
            _session.ItemHitTakenReceived += taken => ReportItemHit(taken.PlayerId);
            _session.BumpReceived += hit => Touch(hit.AttackerId, hit.TargetId);
        }

        public RacePhase Phase { get; private set; } = RacePhase.Lobby;
        public int LapCount { get; private set; }
        public long StartAtLocalMs { get; private set; }
        public StandingsMessage Standings { get; private set; }
        public RaceResultsMessage Results { get; private set; }
        public GameMode Mode { get; private set; }
        public int TrackIndex { get; private set; }
        public int City { get; private set; }

        public EventRules Rules { get; private set; } = EventRules.Default;

        /// <summary>Player ids from pole back, for the current event.</summary>
        public IReadOnlyList<byte> GridOrder => _gridOrder;

        public int GridSlotOf(byte playerId) => RaceGrid.SlotOf(_gridOrder, playerId);

        /// <summary>The race referee; null in arena modes.</summary>
        public RaceTracker Tracker { get; private set; }

        /// <summary>The arena referee in Battle; null otherwise.</summary>
        public EliminationTracker Arena { get; private set; }

        /// <summary>The Monster Jam scorer; null otherwise.</summary>
        public StuntTracker Stunts { get; private set; }

        /// <summary>Tag's referee; null otherwise.</summary>
        public TagTracker Tags { get; private set; }

        public byte ItId => Tags != null ? (byte)Tags.ItId : HostSession.NoPlayer;

        /// <summary>The referee's own <see cref="TagTracker.CanTagFromMs"/>, so the two never disagree.</summary>
        public long ItCanTagFromLocalMs => StartAtLocalMs + (Tags?.CanTagFromMs ?? TagRules.StartHoldMs);

        /// <summary>Raised by <see cref="Start"/> as each event's countdown begins.</summary>
        public event Action CountdownStarted;

        /// <summary>
        /// Starts the countdown for everyone in the roster, after filling the grid with bots. A race is on track
        /// <paramref name="trackIndex"/>, and Tag in the city the lobby settings say. Players start in order of
        /// <paramref name="gridRank"/> by name (lowest on pole; design doc §10's reverse grid), or by player id without
        /// one; in Tag, whoever is drawn to start as It takes pole. Returns false outside the lobby or for a track that
        /// doesn't exist.
        /// </summary>
        public bool Start(int laps, GameMode mode = GameMode.Race, int trackIndex = 0, Func<string, int> gridRank = null)
        {
            if (mode != GameMode.Race)
            {
                trackIndex = 0;
            }

            if (Phase != RacePhase.Lobby || laps < 1 || laps > byte.MaxValue || trackIndex < 0 || trackIndex >= _checkpointCounts.Count)
            {
                return false;
            }

            _session.AddBotsForEvent(mode);
            var ids = new int[_session.Roster.Count];
            _names.Clear();
            for (int i = 0; i < ids.Length; i++)
            {
                var player = _session.Roster.Players[i];
                ids[i] = player.PlayerId;
                _names[player.PlayerId] = player.Name;
            }

            Mode = mode;
            TrackIndex = trackIndex;
            City = TagRules.IsTag(mode) ? CityCatalog.Clamp(_session.Settings.City) : 0;
            var ranked = new List<(int Rank, byte Id)>();
            foreach (var player in _session.Roster.Players)
            {
                ranked.Add((gridRank?.Invoke(player.Name) ?? 0, player.PlayerId));
            }

            // By rank, ties by player id.
            ranked.Sort((a, b) => a.Rank != b.Rank ? a.Rank.CompareTo(b.Rank) : a.Id.CompareTo(b.Id));
            _gridOrder.Clear();
            foreach (var (_, id) in ranked)
            {
                _gridOrder.Add(id);
            }

            Tracker = mode == GameMode.Race ? new RaceTracker(_checkpointCounts[trackIndex], laps, ids) : null;
            Arena = mode == GameMode.Battle ? new EliminationTracker(ids, BattleRules.StartingLives) : null;
            Stunts = mode == GameMode.Monster ? new StuntTracker(ids) : null;
            Tags = null;
            if (TagRules.IsTag(mode))
            {
                byte it = _gridOrder[Math.Min((int)(_random01() * _gridOrder.Count), _gridOrder.Count - 1)];
                _gridOrder.Remove(it);
                _gridOrder.Insert(0, it);
                Tags = new TagTracker(ids, it, mostWins: mode == GameMode.ReverseTag);
            }

            LapCount = laps;
            StartAtLocalMs = _clockMs() + StartLeadMs + CountdownMs;
            Standings = null;
            Results = null;
            _firstFinishMs = -1;
            _nextStandingsMs = StartAtLocalMs;
            _session.EventInProgress = true;
            Phase = RacePhase.Countdown;
            Rules = _session.Settings.Rules.For(mode);
            _session.Broadcast(new RaceCountdownMessage { StartAtHostMs = StartAtLocalMs, LapCount = (byte)laps, Mode = mode, TrackIndex = (byte)trackIndex, City = (byte)City, GridOrder = new List<byte>(_gridOrder), Rules = Rules.ToByte() }, reliable: true);
            CountdownStarted?.Invoke();
            return true;
        }

        public void Tick()
        {
            long now = _clockMs();
            if (Phase == RacePhase.Countdown && now >= StartAtLocalMs)
            {
                Phase = RacePhase.Racing;
            }

            if (Phase != RacePhase.Racing)
            {
                return;
            }

            if (Mode == GameMode.Monster)
            {
                TickMonster(now);
                return;
            }

            if (TagRules.IsTag(Mode))
            {
                TickTag(now);
                return;
            }

            if (Mode != GameMode.Race)
            {
                TickArena(now);
                return;
            }

            if (now >= _nextStandingsMs)
            {
                SendStandingsNow();
            }

            if (Tracker.AllFinished || (_firstFinishMs >= 0 && now >= _firstFinishMs + PostFinishMs))
            {
                End(now);
            }
        }

        public void ReportOwnCheckpoint(int index) => Report(_session.HostPlayerId, index, _clockMs() - StartAtLocalMs);

        /// <summary>
        /// Battle: an item hit that a shield didn't stop landed on a player's car (it spun out or got a flat tyre),
        /// which costs a life. Each phone reports its own car's (<see cref="ReportOwnItemHit"/>), and the host its
        /// bots'.
        /// </summary>
        public void ReportItemHit(byte playerId)
        {
            if (Phase != RacePhase.Racing || Mode != GameMode.Battle)
            {
                return;
            }

            Arena.LoseLife(playerId, _clockMs() - StartAtLocalMs);
            SendStandingsNow();
        }

        public void ReportOwnStunt(StuntKind kind, long airMs, byte victimId) => Score(_session.HostPlayerId, kind, airMs, victimId);

        public void ReportOwnItemHit() => ReportItemHit(_session.HostPlayerId);

        /// <summary>
        /// Tag (design doc §7.0): the host's own car first touched <paramref name="otherId"/>'s. A guest's car's touches
        /// come as its bumps (<see cref="HostSession.BumpReceived"/>).
        /// </summary>
        public void ReportOwnTouch(byte otherId) => Touch(_session.HostPlayerId, otherId);

        /// <summary>Tag: a bot's car (which the host drives) first touched <paramref name="otherId"/>'s.</summary>
        public void ReportBotTouch(byte botId, byte otherId)
        {
            if (_session.IsBot(botId))
            {
                Touch(botId, otherId);
            }
        }

        /// <summary>Monster Jam: a bot's truck (which the host drives) landed a jump or crushed another truck.</summary>
        public void ReportBotStunt(byte botId, StuntKind kind, long airMs, byte victimId)
        {
            if (_session.IsBot(botId))
            {
                Score(botId, kind, airMs, victimId);
            }
        }

        /// <summary>A bot's car (which the host drives) crossed checkpoint <paramref name="index"/>.</summary>
        public void ReportBotCheckpoint(byte botId, int index)
        {
            if (_session.IsBot(botId))
            {
                Report(botId, index, _clockMs() - StartAtLocalMs);
            }
        }

        /// <summary>From the results screen: everyone back to the lobby, Ready cleared, joining reopened.</summary>
        public bool ReturnToLobby()
        {
            if (Phase != RacePhase.Results)
            {
                return false;
            }

            Phase = RacePhase.Lobby;
            Arena = null;
            Stunts = null;
            Tags = null;
            _session.EventInProgress = false;
            _session.Broadcast(new ReturnToLobbyMessage(), reliable: true);
            _session.RemoveBots();
            _session.ResetReady();
            return true;
        }

        private void OnCheckpoint(CheckpointReachedMessage message)
        {
            // Trust the guest's race time only within what has actually elapsed on the host.
            long elapsed = _clockMs() - StartAtLocalMs;
            Report(message.PlayerId, message.CheckpointIndex, Math.Max(0, Math.Min(message.RaceTimeMs, elapsed)));
        }

        private void OnStunt(StuntMessage stunt) => Score(stunt.PlayerId, stunt.Kind, stunt.AirMs, stunt.VictimId);

        private void Score(byte playerId, StuntKind kind, long airMs, byte victimId)
        {
            if (Phase != RacePhase.Racing || Mode != GameMode.Monster)
            {
                return;
            }

            long elapsed = _clockMs() - StartAtLocalMs;
            int points;
            if (kind == StuntKind.Air)
            {
                points = Stunts.AddAir(playerId, airMs, elapsed);
            }
            else
            {
                // Only a crush the host can see: both trucks where it has them, close together.
                points = Stunts.AddCrush(playerId, victimId, elapsed, HostSeenDistance(playerId, victimId));
            }

            if (points > 0)
            {
                SendStandingsNow();
            }
        }

        /// <summary>
        /// How far apart the host sees the cars of <paramref name="a"/> and <paramref name="b"/>, to check a touch one
        /// of them reports; out of any reach unless it has both where they are.
        /// </summary>
        private float HostSeenDistance(byte a, byte b) =>
            _carPositions != null && _carPositions(a, out Vec3 first) && _carPositions(b, out Vec3 second)
                ? (first - second).Length
                : float.MaxValue;

        private void TickMonster(long now)
        {
            long elapsed = now - StartAtLocalMs;
            if (now >= _nextStandingsMs)
            {
                SendStandingsNow();
            }

            if (elapsed < MonsterRules.TimeLimitMs)
            {
                return;
            }

            var results = new RaceResultsMessage();
            foreach (var placing in Stunts.Placings())
            {
                results.Results.Add(new RaceResultEntry
                {
                    PlayerId = (byte)placing.PlayerId,
                    Name = NameOf(placing.PlayerId),
                    Position = (byte)placing.Position,
                    RaceTimeMs = MonsterRules.TimeLimitMs,
                    Points = (ushort)Math.Min(placing.Points, ushort.MaxValue),
                });
            }

            Finish(results);
        }

        /// <summary>
        /// Tag: <paramref name="reporterId"/>'s phone (or the host, for its own car or a bot) saw its car touch
        /// <paramref name="otherId"/>'s. A tag if the tracker believes it, where the host sees the two cars.
        /// </summary>
        private void Touch(byte reporterId, byte otherId)
        {
            if (Phase != RacePhase.Racing || !TagRules.IsTag(Mode))
            {
                return;
            }

            long now = _clockMs();
            byte tagger = (byte)Tags.ItId;
            if (!Tags.Touch(reporterId, otherId, now - StartAtLocalMs, HostSeenDistance(reporterId, otherId)))
            {
                return;
            }

            _session.Broadcast(new TaggedMessage { ItId = (byte)Tags.ItId, TaggerId = tagger, AtHostMs = now }, reliable: true);
            SendStandingsNow();
        }

        private void TickTag(long now)
        {
            if (now >= _nextStandingsMs)
            {
                SendStandingsNow();
            }

            if (now - StartAtLocalMs < TagRules.TimeLimitMs)
            {
                return;
            }

            var results = new RaceResultsMessage();
            foreach (var placing in Tags.Placings(TagRules.TimeLimitMs))
            {
                results.Results.Add(new RaceResultEntry
                {
                    PlayerId = (byte)placing.PlayerId,
                    Name = NameOf(placing.PlayerId),
                    Position = (byte)placing.Position,
                    RaceTimeMs = placing.ItMs,
                });
            }

            Finish(results);
        }

        private void TickArena(long now)
        {
            long elapsed = now - StartAtLocalMs;
            if (now >= _nextStandingsMs)
            {
                SendStandingsNow();
            }

            if (Arena.IsOver || elapsed >= BattleRules.TimeLimitMs)
            {
                EndArena(elapsed);
            }
        }

        private void SendStandingsNow()
        {
            _nextStandingsMs = _clockMs() + StandingsIntervalMs;
            Standings = BuildStandings();
            _session.Broadcast(Standings, reliable: false);
        }

        private void EndArena(long elapsed)
        {
            var results = new RaceResultsMessage();
            foreach (var placing in Arena.Placings(elapsed))
            {
                results.Results.Add(new RaceResultEntry
                {
                    PlayerId = (byte)placing.PlayerId,
                    Name = NameOf(placing.PlayerId),
                    Position = (byte)placing.Position,
                    RaceTimeMs = placing.SurvivedMs,
                });
            }

            Finish(results);
        }

        private void Report(byte playerId, int index, long raceTimeMs)
        {
            if (Phase != RacePhase.Racing || Mode != GameMode.Race)
            {
                return;
            }

            if (Tracker.ReportCheckpoint(playerId, index, raceTimeMs) != CheckpointResult.Finished)
            {
                return;
            }

            if (_firstFinishMs < 0)
            {
                _firstFinishMs = _clockMs();
            }

            var racer = Tracker.Get(playerId);
            _session.Broadcast(new PlayerFinishedMessage { PlayerId = playerId, FinishPosition = (byte)racer.FinishPosition, RaceTimeMs = racer.FinishTimeMs }, reliable: true);
        }

        private void End(long now)
        {
            Tracker.FinishRemaining(_fractionToNextCheckpoint, now - StartAtLocalMs);
            var results = new RaceResultsMessage();
            foreach (int id in Tracker.FinishOrder)
            {
                var racer = Tracker.Get(id);
                results.Results.Add(new RaceResultEntry
                {
                    PlayerId = (byte)id,
                    Name = NameOf(id),
                    Position = (byte)racer.FinishPosition,
                    RaceTimeMs = racer.FinishTimeMs,
                    DidNotFinish = racer.DidNotFinish,
                });
            }

            Finish(results);
        }

        private string NameOf(int playerId) => _names.TryGetValue(playerId, out string name) ? name : string.Empty;

        /// <summary>Ends the event: freezes the final standings and sends everyone the results.</summary>
        private void Finish(RaceResultsMessage results)
        {
            Results = results;
            Standings = BuildStandings();
            Phase = RacePhase.Results;
            _session.Broadcast(Results, reliable: true);
        }

        private StandingsMessage BuildStandings()
        {
            var message = new StandingsMessage();
            if (Stunts != null)
            {
                foreach (var placing in Stunts.Placings())
                {
                    message.Order.Add(new StandingsEntry { PlayerId = (byte)placing.PlayerId, Points = (ushort)Math.Min(placing.Points, ushort.MaxValue) });
                }

                return message;
            }

            if (Tags != null)
            {
                foreach (var placing in Tags.Placings(Math.Min(_clockMs() - StartAtLocalMs, TagRules.TimeLimitMs)))
                {
                    message.Order.Add(new StandingsEntry { PlayerId = (byte)placing.PlayerId, Points = StandingsEntry.ItTenths(placing.ItMs) });
                }

                return message;
            }

            if (Arena != null)
            {
                foreach (var placing in Arena.Placings(_clockMs() - StartAtLocalMs))
                {
                    message.Order.Add(new StandingsEntry
                    {
                        PlayerId = (byte)placing.PlayerId,
                        LapsCompleted = (byte)placing.Lives,
                        FinishPosition = Arena.IsOut(placing.PlayerId) ? (byte)placing.Position : (byte)0,
                    });
                }

                return message;
            }

            foreach (int id in Tracker.ComputeStandings(_fractionToNextCheckpoint))
            {
                var racer = Tracker.Get(id);
                message.Order.Add(new StandingsEntry
                {
                    PlayerId = (byte)id,
                    LapsCompleted = (byte)Math.Min(racer.LapsCompleted, byte.MaxValue),
                    FinishPosition = (byte)racer.FinishPosition,
                });
            }

            return message;
        }
    }

    /// <summary>A guest's view of the race: follows the host's messages and reports its own checkpoints.</summary>
    public sealed class GuestRace : IRaceView
    {
        private readonly GuestSession _session;
        private readonly Func<long> _clockMs;
        private List<byte> _gridOrder = new List<byte>();

        public GuestRace(GuestSession session, Func<long> clockMs)
        {
            _session = session;
            _clockMs = clockMs;
            _session.RaceMessageReceived += OnMessage;
        }

        public RacePhase Phase { get; private set; } = RacePhase.Lobby;
        public int LapCount { get; private set; }
        public GameMode Mode { get; private set; }
        public int TrackIndex { get; private set; }
        public int City { get; private set; }
        public EventRules Rules { get; private set; } = EventRules.Default;
        public long StartAtLocalMs { get; private set; }
        public StandingsMessage Standings { get; private set; }
        public RaceResultsMessage Results { get; private set; }
        public byte ItId { get; private set; } = HostSession.NoPlayer;
        public long ItCanTagFromLocalMs { get; private set; }

        public int GridSlotOf(byte playerId) => RaceGrid.SlotOf(_gridOrder, playerId);

        /// <summary>
        /// The cup table after the latest event of a cup (design doc §10); cleared when everyone
        /// goes back to the lobby or the next event counts down.
        /// </summary>
        public CupStandingsMessage CupStandings { get; private set; }

        public void Tick()
        {
            if (Phase == RacePhase.Countdown && _clockMs() >= StartAtLocalMs)
            {
                Phase = RacePhase.Racing;
            }
        }

        public void ReportOwnCheckpoint(int index)
        {
            if (Phase != RacePhase.Racing)
            {
                return;
            }

            _session.SendToHost(new CheckpointReachedMessage
            {
                PlayerId = _session.PlayerId,
                CheckpointIndex = (ushort)index,
                RaceTimeMs = _clockMs() - StartAtLocalMs,
            }, reliable: true);
        }

        public void ReportOwnStunt(StuntKind kind, long airMs, byte victimId)
        {
            if (Phase != RacePhase.Racing || Mode != GameMode.Monster)
            {
                return;
            }

            _session.SendToHost(new StuntMessage
            {
                PlayerId = _session.PlayerId,
                Kind = kind,
                AirMs = (ushort)Math.Max(0L, Math.Min(airMs, ushort.MaxValue)),
                VictimId = victimId,
            }, reliable: true);
        }

        public void ReportOwnItemHit()
        {
            if (Phase == RacePhase.Racing && Mode == GameMode.Battle)
            {
                _session.SendToHost(new ItemHitTakenMessage { PlayerId = _session.PlayerId }, reliable: true);
            }
        }

        private void OnMessage(IGameMessage message)
        {
            switch (message)
            {
                case RaceCountdownMessage countdown:
                    Phase = RacePhase.Countdown;
                    LapCount = countdown.LapCount;
                    Mode = countdown.Mode;
                    TrackIndex = countdown.TrackIndex;
                    City = CityCatalog.Clamp(countdown.City);
                    Rules = EventRules.FromByte(countdown.Rules).For(countdown.Mode);
                    _gridOrder = countdown.GridOrder;
                    CupStandings = null;
                    StartAtLocalMs = _session.Clock.ToLocalTime(countdown.StartAtHostMs);
                    ItId = TagRules.IsTag(countdown.Mode) && _gridOrder.Count > 0
                        ? _gridOrder[0]
                        : HostSession.NoPlayer;
                    ItCanTagFromLocalMs = StartAtLocalMs + TagRules.StartHoldMs;
                    Standings = null;
                    Results = null;
                    Tick();
                    break;
                case TaggedMessage tagged when Phase == RacePhase.Racing || Phase == RacePhase.Countdown:
                    ItId = tagged.ItId;
                    ItCanTagFromLocalMs = _session.Clock.ToLocalTime(tagged.AtHostMs) + TagRules.CooldownMs;
                    break;
                case StandingsMessage standings when Phase == RacePhase.Racing || Phase == RacePhase.Countdown:
                    Standings = standings;
                    break;
                case RaceResultsMessage results:
                    Results = results;
                    Phase = RacePhase.Results;
                    break;
                case ReturnToLobbyMessage _:
                    Phase = RacePhase.Lobby;
                    CupStandings = null;
                    ItId = HostSession.NoPlayer;
                    break;
                case CupStandingsMessage cup:
                    CupStandings = cup;
                    break;
            }
        }
    }

    /// <summary>Start slots from a countdown's grid order.</summary>
    public static class RaceGrid
    {
        /// <summary>
        /// <paramref name="playerId"/>'s place in <paramref name="gridOrder"/> (0 is pole). Someone
        /// missing from it (it was empty, or they joined late) takes the slot after everyone listed,
        /// offset by their id so two late joiners don't share a slot.
        /// </summary>
        public static int SlotOf(IReadOnlyList<byte> gridOrder, byte playerId)
        {
            for (int i = 0; i < gridOrder.Count; i++)
            {
                if (gridOrder[i] == playerId)
                {
                    return i;
                }
            }

            return gridOrder.Count == 0 ? playerId : gridOrder.Count + playerId;
        }
    }

    /// <summary>Who is out of a Battle (design doc §7.0), as every phone sees it.</summary>
    public static class ArenaStandings
    {
        /// <summary>Whether <paramref name="playerId"/> is out of the arena event, from the latest standings.</summary>
        public static bool IsOut(IRaceView race, byte playerId)
        {
            var standings = race.Standings;
            if (standings == null)
            {
                return false;
            }

            foreach (var entry in standings.Order)
            {
                if (entry.PlayerId == playerId)
                {
                    return entry.IsOut(race.Mode);
                }
            }

            return false;
        }
    }

    /// <summary>
    /// How a car this phone drives follows the event under way (design doc §7), the same for its own car and, on the
    /// host, the bots: when it lines up and when it is a monster truck or a boat.
    /// </summary>
    public static class EventCars
    {
        /// <summary>
        /// Whether the phase moving from <paramref name="previous"/> to <paramref name="phase"/> lines the cars up for
        /// the event: at the countdown, or straight away at GO if this phone never saw the countdown.
        /// </summary>
        public static bool LinesUp(RacePhase previous, RacePhase phase) =>
            phase == RacePhase.Countdown || (phase == RacePhase.Racing && previous != RacePhase.Countdown);

        /// <summary>
        /// The track to show in <paramref name="phase"/>, given the next event's settings, <paramref name="next"/>,
        /// and the track showing now, <paramref name="current"/>: in the lobby, the track picked for a single race, so
        /// everyone waits on it and can try it out (design doc §11); otherwise the one showing, as an event's own track
        /// comes with its countdown, and a cup's or another mode's next event has no track to pick.
        /// </summary>
        public static int LobbyTrack(RacePhase phase, LobbySettings next, int current) =>
            phase == RacePhase.Lobby && next.Mode == GameMode.Race && !next.CupChosen
                ? TrackCatalog.Clamp(next.Track)
                : current;

        /// <summary>Whether the cars are monster trucks in <paramref name="phase"/> of a <paramref name="mode"/> event: through Monster Jam, and cars again in the lobby.</summary>
        public static bool AreTrucks(GameMode mode, RacePhase phase) => mode == GameMode.Monster && phase != RacePhase.Lobby;

        /// <summary>
        /// Whether the cars are in Tag's city in <paramref name="phase"/> of a <paramref name="mode"/> event: through
        /// Tag or Reverse Tag, and back on the track in the lobby.
        /// </summary>
        public static bool InCity(GameMode mode, RacePhase phase) => TagRules.IsTag(mode) && phase != RacePhase.Lobby;

        /// <summary>
        /// Whether <paramref name="playerId"/>'s car is held still at <paramref name="nowMs"/>, in this phone's clock,
        /// for <see cref="TagRules.StartHoldMs"/> after GO (design doc §7.0): in Tag It is, while the runners scatter,
        /// and in Reverse Tag everyone else is, while It gets away.
        /// </summary>
        public static bool HeldAtStart(IRaceView race, byte playerId, long nowMs) =>
            TagRules.IsTag(race.Mode) && race.Phase == RacePhase.Racing
            && nowMs < race.StartAtLocalMs + TagRules.StartHoldMs
            && (race.ItId == playerId) == (race.Mode == GameMode.Tag);

        /// <summary>
        /// How many times its own top speed and acceleration <paramref name="playerId"/>'s car has: It has
        /// <see cref="TagRules.ItSpeedFactorIn"/> its mode, so a chase can end (design doc §7.0).
        /// </summary>
        public static float SpeedEdge(IRaceView race, byte playerId) =>
            IsIt(race, playerId) ? TagRules.ItSpeedFactorIn(race.Mode) : 1f;

        /// <summary>
        /// Tag's or Reverse Tag's It from the countdown to the end of the event, for the beacon, the HUD and the map to
        /// mark (design doc §7.0); <see cref="HostSession.NoPlayer"/> otherwise.
        /// </summary>
        public static byte MarkedIt(IRaceView race) =>
            TagRules.IsTag(race.Mode) && (race.Phase == RacePhase.Countdown || race.Phase == RacePhase.Racing)
                ? race.ItId
                : HostSession.NoPlayer;

        private static bool IsIt(IRaceView race, byte playerId) =>
            TagRules.IsTag(race.Mode) && race.Phase == RacePhase.Racing && race.ItId == playerId;

        /// <summary>
        /// How a car at <paramref name="position"/> is drawn in <paramref name="phase"/> of a <paramref name="mode"/>
        /// event: as a monster truck through Monster Jam (<see cref="AreTrucks"/>), as a boat wherever it is on the
        /// water (<see cref="WaterRules.Contains"/>), in a race there or in the lobby after one, and otherwise as
        /// itself.
        /// </summary>
        public static BodyStyle StyleAt(GameMode mode, RacePhase phase, Vec3 position) =>
            AreTrucks(mode, phase) ? BodyStyle.MonsterTruck
            : WaterRules.Contains(position) ? BodyStyle.Boat
            : BodyStyle.Car;

        /// <summary>
        /// Whether the track's ramps and boost pads are out (design doc §13) in <paramref name="phase"/> of a
        /// <paramref name="mode"/> event played by <paramref name="rules"/>: through a race the host turned them on
        /// for, and in the lobby when the next event's rules, <paramref name="next"/>, have them, to try them out while
        /// everyone gets ready.
        /// </summary>
        public static bool RampsAndBoostsOut(GameMode mode, RacePhase phase, EventRules rules, EventRules next) =>
            TrackExtraOut(mode, phase, rules.RampsAndBoosts, next.RampsAndBoosts);

        /// <summary>Whether the track's gorillas are out, as <see cref="RampsAndBoostsOut"/> for ramps.</summary>
        public static bool GorillasOut(GameMode mode, RacePhase phase, EventRules rules, EventRules next) =>
            TrackExtraOut(mode, phase, rules.Gorillas, next.Gorillas);

        /// <summary>
        /// Whether the track's pit lane is open (design doc §13), as <see cref="RampsAndBoostsOut"/> for ramps.
        /// </summary>
        public static bool PitsOpen(GameMode mode, RacePhase phase, EventRules rules, EventRules next) =>
            TrackExtraOut(mode, phase, rules.Pits, next.Pits);

        /// <summary>
        /// Whether the cars are silly vehicles (design doc §11) in <paramref name="phase"/> of a
        /// <paramref name="mode"/> event, as <see cref="RampsAndBoostsOut"/> for ramps, but in any event but Monster
        /// Jam, whose cars are trucks.
        /// </summary>
        public static bool SillyVehiclesOut(GameMode mode, RacePhase phase, EventRules rules, EventRules next) =>
            phase == RacePhase.Lobby ? next.SillyVehicles : mode != GameMode.Monster && rules.SillyVehicles;

        private static bool TrackExtraOut(GameMode mode, RacePhase phase, bool now, bool next) =>
            phase == RacePhase.Lobby ? next : mode == GameMode.Race && now;

        /// <summary>How much more dramatic than the physics bumps are: a truck's, or else <paramref name="carExaggeration"/>.</summary>
        public static float BumpExaggeration(bool trucks, float carExaggeration) => trucks ? MonsterRules.BumpExaggeration : carExaggeration;
    }
}
