using System.Collections.Generic;
using CarRacer.Core.Arena;
using CarRacer.Core.Art;
using CarRacer.Core.Bots;
using CarRacer.Core.Driving;
using CarRacer.Core.Items;
using CarRacer.Core.Net;
using CarRacer.Core.Physics;
using CarRacer.Core.Race;
using CarRacer.Game.Driving;
using CarRacer.Game.Items;
using CarRacer.Game.Net;
using CarRacer.Game.Screens;
using UnityEngine;
using Vec3 = CarRacer.Core.Numerics.Vec3;

namespace CarRacer.Game.Bots
{
    /// <summary>
    /// The host's bots on the track (design doc §9). Each bot in the roster gets a real car, with
    /// physics and walls like anyone's, driven by a <see cref="BotDriver"/>. The host lines it up
    /// on the grid and holds it through the countdown, reports its checkpoints, picks up and uses
    /// its items, bumps it off the other cars, applies the item hits aimed at it, and sends its
    /// state to everyone at 30 Hz with the <see cref="CarStateFlags.BotControlled"/> flag. A bot
    /// that takes over a player who left mid-race (design doc §12) carries on from where their car
    /// was, at its speed and with its laps. In Battle an <see cref="ArenaBotDriver"/> drives
    /// it instead, its spin-outs are reported to the referee, and it stops once it is out. In
    /// Monster Jam it is a monster truck driven by a <see cref="MonsterBotDriver"/>, and its jumps
    /// and crushes are reported for its score. In Tag a <see cref="TagBotDriver"/> drives it along the city's streets,
    /// its touches are reported to the referee, and as It it is held at the start and has It's speed edge.
    /// </summary>
    public sealed class BotCars : MonoBehaviour
    {
        private sealed class Bot : ICarInputSource
        {
            public byte PlayerId;
            public byte BodyIndex;
            public byte SillyVehicle;
            public byte ColourIndex;
            public Color Colour;
            public CarController Car;
            public BotDriver Driver;
            public ArenaBotDriver ArenaDriver;
            public MonsterBotDriver MonsterDriver;
            public TagBotDriver TagDriver;

            /// <summary>
            /// The body the car is drawn with now (its garage body or a silly vehicle), and in what style: as itself, a
            /// monster truck or a boat.
            /// </summary>
            public Core.Art.CarModel Body;
            public BodyStyle Style;
            public BotSkill Skill;
            public CheckpointDetector Detector;

            /// <summary>The track <see cref="Driver"/> and <see cref="Detector"/> were made for.</summary>
            public int TrackIndex;
            public readonly Shield Shield = new Shield();
            public BumpMonitor Bumps;
            public ShieldBubble ShieldBubble;
            public Vector3 LastPosition;
            public float HeldSeconds;
            public uint Sequence;
            public BotCars Owner;

            public CarInput Read()
            {
                if (TagDriver != null)
                {
                    return Owner.DriveTag(this);
                }

                if (MonsterDriver != null)
                {
                    return MonsterDriver.Drive(Car.State, Car.BodyPosition.ToCore(), Owner.RivalsOf(PlayerId));
                }

                if (ArenaDriver == null)
                {
                    return Driver.Drive(Car.State, Car.BodyPosition.ToCore(), Time.fixedDeltaTime, Owner.RivalsOf(PlayerId));
                }

                return ArenaDriver.Drive(Car.State, Car.BodyPosition.ToCore(), ArenaLayout.BattleCentre, BattleRules.BowlRadius, Owner.RivalsOf(PlayerId));
            }
        }

        private readonly Dictionary<byte, Bot> _bots = new Dictionary<byte, Bot>();
        private readonly HashSet<byte> _inRoster = new HashSet<byte>();
        private readonly List<byte> _gone = new List<byte>();
        private readonly List<Vec3> _rivals = new List<Vec3>();

        /// <summary>Reverse Tag's It, the one car its chasers go after, kept to save a list each frame.</summary>
        private readonly List<Vec3> _itAlone = new List<Vec3>(1);

        /// <summary>Shared by every bot's bump monitor; Monster Jam's trucks hit harder.</summary>
        private readonly BumpSettings _bumpSettings = new BumpSettings();
        private float _carExaggeration;
        private TrackScreen _screen;
        private NetworkSession _session;
        private NetworkedCars _cars;
        private RacePhase _phase = RacePhase.Lobby;
        private float _sendTimer;

        public void Initialise(TrackScreen screen, NetworkSession session, NetworkedCars cars)
        {
            _screen = screen;
            _session = session;
            _cars = cars;
            _carExaggeration = _bumpSettings.Exaggeration;
            _session.HostSide.BotHitReceived += OnBotHit;
            _session.HostSide.PlayerReturned += OnPlayerReturned;
        }

        private void OnDestroy()
        {
            if (_session != null && _session.HostSide != null)
            {
                _session.HostSide.BotHitReceived -= OnBotHit;
                _session.HostSide.PlayerReturned -= OnPlayerReturned;
            }
        }

        /// <summary>Where a bot's car is, for item hits, standings and the mini-map.</summary>
        public bool TryGetPosition(byte playerId, out Vector3 position)
        {
            if (_bots.TryGetValue(playerId, out var bot))
            {
                position = bot.Car.BodyPosition;
                return true;
            }

            position = default;
            return false;
        }

        /// <summary>A bot's car, for the demo's camera to follow (design doc §7.3); null for anyone else's.</summary>
        public CarController CarOf(byte playerId) => _bots.TryGetValue(playerId, out var bot) ? bot.Car : null;

        /// <summary>Adds every bot's car but <paramref name="car"/> to <paramref name="others"/>, for a bump monitor to check <paramref name="car"/> against.</summary>
        public void AddCarsBesides(CarController car, List<OtherCar> others)
        {
            foreach (var bot in _bots.Values)
            {
                if (bot.Car != car)
                {
                    others.Add(new OtherCar(bot.PlayerId, bot.Car.BumpBody));
                }
            }
        }

        /// <summary>Where every bot is and its colour, for the mini-map.</summary>
        public IEnumerable<(Vector3 Position, Color Colour)> Dots
        {
            get
            {
                foreach (var bot in _bots.Values)
                {
                    yield return (bot.Car.BodyPosition, bot.Colour);
                }
            }
        }

        private void Update()
        {
            if (_session.Ended || _session.Race == null)
            {
                return;
            }

            SyncRoster();
            FollowRacePhase();
            foreach (var bot in _bots.Values)
            {
                // A boat once it is put on the water, and a car again off it.
                if (Dress(bot))
                {
                    FollowEvent(bot);
                }

                bot.Shield.Tick(Time.deltaTime);
                if (bot.ShieldBubble != null)
                {
                    bot.ShieldBubble.Up = bot.Shield.IsUp;
                }
            }

            SendStates();
        }

        private void FixedUpdate()
        {
            if (_session.Ended)
            {
                return;
            }

            // In every phase: bumps, as the cars they meet bump off them, so a push is never one-sided, and the pit
            // lane, so a bot left in it is moved out once it closes.
            foreach (var bot in _bots.Values)
            {
                ResolveBumps(bot);
                bot.Car.PitLane = _screen.PitLane;
                bot.Car.City = _screen.FencedCity;
            }

            if (_phase != RacePhase.Racing)
            {
                return;
            }

            var race = (HostRace)_session.Race;
            var items = (HostItems)_session.Items;
            foreach (var bot in _bots.Values)
            {
                FollowArenaState(bot, race);
                float damage = bot.Car.Damage.Value;
                bot.Driver.WantsPit = _screen.PitLane != null
                    && PitStop.BotWants(damage, bot.Detector.LapsCompleted, race.LapCount);
                bot.Car.RideBoostPads(_screen.RampsAndBoosts);
                bot.Car.FaceGorillas(_screen.Gorillas, _screen.ClockMs);

                Vector3 position = bot.Car.BodyPosition;
                int crossed = bot.Detector.Update(bot.LastPosition.ToCore(), position.ToCore());
                bot.LastPosition = position;
                if (crossed >= 0)
                {
                    race.ReportBotCheckpoint(bot.PlayerId, crossed);
                }

                items.ClaimTouchedBoxForBot(bot.PlayerId, position.ToCore());
                UseItem(bot, items, race);
            }
        }

        /// <summary>
        /// Takes a bot's controls away once it is out of an arena event, or while Tag holds it as It at the start, and
        /// gives it It's speed edge.
        /// </summary>
        private static void FollowArenaState(Bot bot, HostRace race)
        {
            bot.Car.InputLocked = ArenaStandings.IsOut(race, bot.PlayerId)
                || EventCars.HeldAtStart(race, bot.PlayerId, NetworkSession.NowMs);
            bot.Car.SpeedEdge = EventCars.SpeedEdge(race, bot.PlayerId);
        }

        /// <summary>
        /// Tag: as It, after the nearest runner by road; as a runner, away from It once it comes close. Reverse Tag: as
        /// It, away from the nearest chaser once one comes close; as a chaser, after It.
        /// </summary>
        private CarInput DriveTag(Bot bot)
        {
            var car = bot.Car;
            var position = car.BodyPosition.ToCore();
            byte it = _session.Race.ItId;
            bool reverse = _session.Race.Mode == GameMode.ReverseTag;
            if (it == bot.PlayerId)
            {
                return reverse
                    ? bot.TagDriver.KeepAway(car.State, position, Time.fixedDeltaTime, RivalsOf(bot.PlayerId))
                    : bot.TagDriver.Chase(car.State, position, Time.fixedDeltaTime, RivalsOf(bot.PlayerId));
            }

            if (!_cars.TryGetCarPosition(it, out var itPosition))
            {
                return bot.TagDriver.Cruise(car.State, position, Time.fixedDeltaTime);
            }

            if (!reverse)
            {
                return bot.TagDriver.Flee(car.State, position, Time.fixedDeltaTime, itPosition);
            }

            _itAlone.Clear();
            _itAlone.Add(itPosition);
            return bot.TagDriver.Chase(car.State, position, Time.fixedDeltaTime, _itAlone);
        }

        private void UseItem(Bot bot, HostItems items, HostRace race)
        {
            var held = items.Slots.Held(bot.PlayerId);
            if (held == ItemKind.None)
            {
                bot.HeldSeconds = 0f;
                return;
            }

            bot.HeldSeconds += Time.fixedDeltaTime;
            if (bot.Car.Damage.Wrecked || !BotItems.ShouldUse(held, bot.HeldSeconds, bot.Skill, Situation(bot, race)))
            {
                return;
            }

            var used = items.UseHeldForBot(bot.PlayerId, bot.Car.BodyPosition.ToCore(), bot.Car.BodyVelocity.ToCore(), bot.Car.State.Heading);
            if (used == ItemKind.Boost)
            {
                bot.Car.Boost(bot.Car.Tuning.ItemBoostSpeed, bot.Car.Tuning.ItemBoostDuration);
            }
            else if (used == ItemKind.Shield)
            {
                bot.Shield.Raise();
            }
        }

        /// <summary>What the bot can see for its item decision: the nearest rivals in front and behind, the bend ahead, and whether anyone leads it.</summary>
        private BotItemSituation Situation(Bot bot, HostRace race)
        {
            return BotItems.Observe(
                bot.Car.BodyPosition.ToCore(),
                bot.Car.State.Forward,
                RivalsOf(bot.PlayerId),
                bot.ArenaDriver != null ? 0f : bot.Driver.CurvatureAhead,
                race.Standings,
                bot.PlayerId);
        }

        /// <summary>Every other car still in the event: this phone's own car, the other bots and the other phones' cars.</summary>
        private List<Vec3> RivalsOf(byte playerId)
        {
            _rivals.Clear();
            var race = _session.Race;
            if (_screen.Car != null && _session.TryGetLocalPlayerId(out byte me) && !ArenaStandings.IsOut(race, me))
            {
                _rivals.Add(_screen.Car.BodyPosition.ToCore());
            }

            foreach (var pair in _bots)
            {
                if (pair.Key != playerId && !ArenaStandings.IsOut(race, pair.Key))
                {
                    _rivals.Add(pair.Value.Car.BodyPosition.ToCore());
                }
            }

            foreach (var remote in _cars.RemoteCars)
            {
                if (remote.HasState && !ArenaStandings.IsOut(race, remote.PlayerId))
                {
                    _rivals.Add(remote.transform.position.ToCore());
                }
            }

            return _rivals;
        }

        /// <summary>Bumps a bot off the other cars: other phones', this phone's own and the other bots.</summary>
        private void ResolveBumps(Bot bot)
        {
            foreach (var other in _cars.BumpOffOthers(bot.Car, bot.PlayerId, bot.Bumps))
            {
                ReportCrush(bot, bot.Car.BodyVelocity.ToCore(), other.PlayerId, other.Position, other.Velocity);
                (_session.Race as HostRace)?.ReportBotTouch(bot.PlayerId, other.PlayerId);
            }
        }

        /// <summary>Monster Jam: a bot's truck landed a jump.</summary>
        private void OnBotLanded(Bot bot, float seconds)
        {
            if (_session.Race is HostRace race && race.Mode == GameMode.Monster)
            {
                race.ReportBotStunt(bot.PlayerId, StuntKind.Air, (long)(seconds * 1000f), 0);
            }
        }

        /// <summary>Monster Jam: a bot's truck, moving at <paramref name="velocity"/>, touched another car; a crush if it came down on it or did the hitting.</summary>
        private void ReportCrush(Bot bot, Vec3 velocity, byte victimId, Vec3 victimPosition, Vec3 victimVelocity)
        {
            if (_session.Race is HostRace race && race.Mode == GameMode.Monster
                && MonsterRules.IsCrush(bot.Car.BodyPosition.ToCore(), velocity, victimPosition, victimVelocity))
            {
                race.ReportBotStunt(bot.PlayerId, StuntKind.Crush, 0, victimId);
            }
        }

        private void OnBotHit(HitMessage hit)
        {
            if (!_bots.TryGetValue(hit.TargetId, out var bot))
            {
                return;
            }

            // An item hit that lands costs a Battle life.
            bool landed = NetworkedCars.TakeHit(bot.Car, bot.Shield, bot.Bumps, bot.PlayerId, hit);
            if (landed && _session.Race is HostRace race)
            {
                race.ReportItemHit(bot.PlayerId);
            }
        }

        private void FollowRacePhase()
        {
            var phase = _session.Race.Phase;
            if (phase == _phase)
            {
                return;
            }

            bool lineUp = EventCars.LinesUp(_phase, phase);
            if (lineUp)
            {
                _screen.FollowEventTrack(_session.Race);
            }

            _bumpSettings.Exaggeration = EventCars.BumpExaggeration(EventCars.AreTrucks(_session.Race.Mode, phase), _carExaggeration);
            foreach (var bot in _bots.Values)
            {
                if (lineUp)
                {
                    GiveDrivers(bot);
                    LineUp(bot, CurrentMode);
                }

                FollowEvent(bot);
            }

            _phase = phase;
        }

        /// <summary>
        /// A guest whose car a bot drove while their app was away is back (design doc §12): the bot
        /// goes, and the guest is told where the car got to and how many checkpoints it has crossed.
        /// </summary>
        private void OnPlayerReturned(byte playerId)
        {
            if (!_bots.TryGetValue(playerId, out var bot))
            {
                return;
            }

            var racer = (_session.Race as HostRace)?.Tracker?.Get(playerId);
            _session.HostSide.SendControlReturned(new ControlReturnedMessage
            {
                PlayerId = playerId,
                Position = bot.Car.BodyPosition.ToCore(),
                Velocity = bot.Car.BodyVelocity.ToCore(),
                HeadingRadians = bot.Car.State.Heading,
                CheckpointsPassed = (ushort)(racer != null ? racer.CheckpointsPassed : 0),
            });
            Destroy(bot.Car.gameObject);
            _bots.Remove(playerId);
        }

        /// <summary>Puts a bot in a departed player's car: where it was, moving as it was, with its race progress.</summary>
        private void TakeOver(Bot bot, Vector3 position, float headingRadians, Vector3 velocity)
        {
            bot.Car.Place(position, headingRadians, velocity);
            bot.LastPosition = position;
            var racer = (_session.Race as HostRace)?.Tracker?.Get(bot.PlayerId);
            bot.Detector.Resume(racer != null ? racer.CheckpointsPassed : 0);
            GiveDrivers(bot);
            FollowEvent(bot);
        }

        /// <summary>The mode of the event under way, or Race in the lobby.</summary>
        private GameMode CurrentMode => _session.Race.Phase == RacePhase.Lobby ? GameMode.Race : _session.Race.Mode;

        /// <summary>
        /// Gives a bot the arena, stadium or city driver for the event under way, or none for a race.
        /// </summary>
        private void GiveDrivers(Bot bot)
        {
            var mode = CurrentMode;
            bot.ArenaDriver = mode == GameMode.Battle ? new ArenaBotDriver(bot.Skill, bot.Car.Tuning, bot.PlayerId) : null;
            bot.TagDriver = TagRules.IsTag(mode)
                ? new TagBotDriver(_screen.EventCity, bot.Skill, bot.Car.Tuning, bot.PlayerId)
                : null;
            bot.MonsterDriver = mode == GameMode.Monster
                ? new MonsterBotDriver(bot.Skill, bot.Car.Tuning, ArenaLayout.MonsterRamps(ArenaLayout.MonsterCentre), ArenaLayout.MonsterCentre, MonsterRules.StadiumRadius, bot.PlayerId)
                : null;
        }

        /// <summary>Dresses a bot's car for the race phase and plays it by the event's rules: controls only while racing.</summary>
        private void FollowEvent(Bot bot)
        {
            var race = _session.Race;

            // Monster Jam's trucks or the silly vehicles for the event (this resets the handling, so it comes first).
            Dress(bot);
            bot.Car.InputLocked = race.Phase != RacePhase.Racing;
            bot.Car.SpeedEdge = EventCars.SpeedEdge(race, bot.PlayerId);
            bot.Car.DamageEnabled = race.Rules.DamageIn(race.Mode, race.Phase);
            bot.Car.Damage.MendsItself = !race.Rules.Pits;
            bot.Car.UseBodyStats(race.Rules.CarStatsIn(race.Phase));
        }

        /// <summary>
        /// Draws the bot's car as the event has it: its garage body, or the silly vehicle dealt it, as a monster truck
        /// through Monster Jam, with the handling that goes with it, and as a boat on the water. True if that changed
        /// the car.
        /// </summary>
        private bool Dress(Bot bot)
        {
            var race = _session.Race;
            var style = EventCars.StyleAt(race.Mode, race.Phase, bot.Car.transform.position.ToCore());
            bool silly = EventCars.SillyVehiclesOut(race.Mode, race.Phase, race.Rules, _session.Settings.Rules);
            var body = SillyVehicles.BodyFor(bot.BodyIndex, bot.SillyVehicle, silly);
            bot.Car.MonsterTruck = style == BodyStyle.MonsterTruck;
            if (body == bot.Body && style == bot.Style)
            {
                return false;
            }

            CarFactory.ReplaceBody(bot.Car.gameObject, bot.Colour, body, style);
            bot.Body = body;
            bot.Style = style;
            return true;
        }

        /// <summary>
        /// Redraws a bot's car if its roster entry has another body or colour, or the host turned the silly vehicles on
        /// or off in the lobby. A cup moves on to its next event within one frame, removing its bots and adding new
        /// ones, and <c>LobbyRoster.AddBot</c> takes the lowest free id, so a new bot can arrive under the id of a
        /// guest who left mid-event and whose car a bot was driving.
        /// </summary>
        private void Restyle(Bot bot, RosterEntry player)
        {
            if (player.ColourIndex != bot.ColourIndex)
            {
                bot.ColourIndex = player.ColourIndex;
                bot.Colour = CarColours.ForIndex(player.ColourIndex);
                bot.Body = null;
            }

            bot.BodyIndex = player.BodyIndex;
            bot.SillyVehicle = player.SillyVehicle;

            // Replacing the body resets the handling to the body's own, so the event's rules go back on after it.
            if (Dress(bot))
            {
                FollowEvent(bot);
            }
        }

        private void LineUp(Bot bot, GameMode mode)
        {
            if (bot.TrackIndex != _screen.TrackIndex)
            {
                var track = _screen.Track;
                bot.Driver = new BotDriver(track.Spline, bot.Skill, bot.Car.Tuning, bot.PlayerId, track.PitLane);
                bot.Detector = new CheckpointDetector(_screen.Track.CheckpointGates());
                bot.TrackIndex = _screen.TrackIndex;
            }

            _screen.PlaceAtStart(bot.Car, _session.Race.GridSlotOf(bot.PlayerId), mode);
            bot.Detector.Reset();
            bot.Driver.Reset();
            bot.Shield.Clear();
            bot.HeldSeconds = 0f;
            bot.LastPosition = bot.Car.BodyPosition;
        }

        /// <summary>Builds a car for each new bot in the roster, repaints any whose car has changed and removes the cars of bots that have gone.</summary>
        private void SyncRoster()
        {
            _inRoster.Clear();
            foreach (var player in _session.Players)
            {
                if (!player.IsBot)
                {
                    continue;
                }

                _inRoster.Add(player.PlayerId);
                if (_bots.TryGetValue(player.PlayerId, out var had))
                {
                    Restyle(had, player);
                }
                else
                {
                    var colour = CarColours.ForIndex(player.ColourIndex);
                    var car = CarFactory.Build($"Bot {player.Name}", colour, _screen.transform, haptics: false, body: CarModels.ForIndex(player.BodyIndex));
                    var skill = BotSkill.For(_session.HostSide.BotDifficulty);
                    var bot = new Bot
                    {
                        PlayerId = player.PlayerId,
                        BodyIndex = player.BodyIndex,
                        SillyVehicle = player.SillyVehicle,
                        ColourIndex = player.ColourIndex,
                        Colour = colour,
                        Body = CarModels.ForIndex(player.BodyIndex),
                        Car = car,
                        Skill = skill,
                        Driver = new BotDriver(
                            _screen.Track.Spline, skill, car.Tuning, player.PlayerId, _screen.Track.PitLane),
                        Detector = new CheckpointDetector(_screen.Track.CheckpointGates()),
                        TrackIndex = _screen.TrackIndex,
                        Owner = this,
                        Bumps = new BumpMonitor(_bumpSettings),
                    };
                    bot.ShieldBubble = ShieldBubble.Build(car.transform);
                    car.InputSource = bot;
                    car.PlayerId = player.PlayerId;
                    car.Landed += seconds => OnBotLanded(bot, seconds);
                    if (_cars.TryTakeOverRemote(player.PlayerId, out var at, out float heading, out var velocity))
                    {
                        TakeOver(bot, at, heading, velocity);
                    }
                    else
                    {
                        GiveDrivers(bot);
                        FollowEvent(bot);
                        LineUp(bot, CurrentMode);
                    }

                    _bots[player.PlayerId] = bot;
                }
            }

            _gone.Clear();
            foreach (byte id in _bots.Keys)
            {
                if (!_inRoster.Contains(id))
                {
                    _gone.Add(id);
                }
            }

            foreach (byte id in _gone)
            {
                Destroy(_bots[id].Car.gameObject);
                _bots.Remove(id);
            }
        }

        private void SendStates()
        {
            _sendTimer += Time.deltaTime;
            if (_sendTimer < NetworkedCars.SendIntervalSeconds)
            {
                return;
            }

            _sendTimer = Mathf.Min(_sendTimer - NetworkedCars.SendIntervalSeconds, NetworkedCars.SendIntervalSeconds);
            long now = NetworkSession.NowMs;
            foreach (var bot in _bots.Values)
            {
                _session.SendCarState(new CarStateMessage
                {
                    PlayerId = bot.PlayerId,
                    Sequence = ++bot.Sequence,
                    SentAtMs = now,
                    Position = bot.Car.BodyPosition.ToCore(),
                    Velocity = bot.Car.BodyVelocity.ToCore(),
                    HeadingRadians = bot.Car.State.Heading,
                    Flags = CarStateFlags.BotControlled | CarFlags.For(bot.Car.State, bot.Shield.IsUp, bot.Car.Damage),
                    KnockYawRate = bot.Car.State.KnockYawRate,
                    Pushes = bot.Car.Pushes,
                });
            }
        }
    }
}
