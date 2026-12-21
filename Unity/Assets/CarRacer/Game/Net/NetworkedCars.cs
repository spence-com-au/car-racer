using System.Collections.Generic;
using CarRacer.Core.Arena;
using CarRacer.Core.Art;
using CarRacer.Core.Audio;
using CarRacer.Core.Items;
using CarRacer.Core.Net;
using CarRacer.Core.Numerics;
using CarRacer.Core.Physics;
using CarRacer.Core.Race;
using CarRacer.Core.Track;
using CarRacer.Game.Arenas;
using CarRacer.Game.Audio;
using CarRacer.Game.Bots;
using CarRacer.Game.Driving;
using CarRacer.Game.Items;
using CarRacer.Game.Screens;
using UnityEngine;

namespace CarRacer.Game.Net
{
    /// <summary>
    /// Puts everyone in a <see cref="NetworkSession"/> on the track (design doc §2) and runs this
    /// phone's part of a race (§7.2): spawns its car on its grid slot once it has a player id,
    /// sends its state at 30 Hz, shows every other player as a <see cref="RemoteCar"/> that
    /// follows the roster, bumps its car off the others (§2.2), holds the car on the grid through
    /// the countdown, and reports the checkpoints it crosses. In a race it also picks up item boxes
    /// and uses the held item (design doc §8), applying Boost and Shield to its own car at once,
    /// and takes item hits from the host (a shield soaks one up; otherwise the car spins out).
    /// In Battle (§7.0) the cars start round the arena instead, a car that is out can't be
    /// driven any more, and an item hit that lands on this phone's car goes to the host's referee. In
    /// Monster Jam every car is drawn as a monster truck, this phone's truck handles like one, and
    /// its jumps and crushes go to the host for its score. In Tag It wears the beacon, this phone's
    /// car is held at the start and faster while It, and on the host its touches go to the referee.
    /// </summary>
    public sealed class NetworkedCars : MonoBehaviour
    {
        public const float SendIntervalSeconds = 1f / 30f;

        private readonly Dictionary<byte, RemoteCar> _remotes = new Dictionary<byte, RemoteCar>();

        /// <summary>
        /// The body and colour each car was last built with, and in what style, to notice a change of car, event or
        /// setting.
        /// </summary>
        private readonly Dictionary<byte, (CarModel Body, byte Colour, BodyStyle Style)> _looks =
            new Dictionary<byte, (CarModel, byte, BodyStyle)>();
        private readonly HashSet<byte> _inRoster = new HashSet<byte>();
        private readonly List<byte> _gone = new List<byte>();
        private readonly BumpSettings _bumpSettings = new BumpSettings();
        private BumpMonitor _bumpMonitor;
        private float _carExaggeration;
        private readonly List<OtherCar> _others = new List<OtherCar>();
        private readonly List<Bump> _bumps = new List<Bump>();
        private readonly List<OtherCar> _bumped = new List<OtherCar>();
        private readonly Shield _shield = new Shield();

        // Monster Jam: when this phone last showed a crush on each victim, so the popup keeps to the host's cooldown.
        private readonly Dictionary<byte, long> _lastCrushPopupMs = new Dictionary<byte, long>();
        private ShieldBubble _shieldBubble;
        private TagBeacon _beacon;
        private BotCars _botCars;
        private TrackScreen _screen;
        private NetworkSession _session;
        private CheckpointDetector _detector;
        private int _detectorTrack;
        private RacePhase _phase = RacePhase.Lobby;

        /// <summary>The event under way took this phone's car off the track (an arena or the Monster Jam stadium), so the lobby brings it back.</summary>
        private bool _offTrack;
        private Vector3 _lastPosition;
        private bool _spawned;
        private byte _me;
        private uint _sequence;
        private float _sendTimer;

        /// <summary>This phone's own lap count and next checkpoint, for the HUD.</summary>
        public CheckpointDetector Detector => _detector;

        /// <summary>Every other player's car, for the mini-map.</summary>
        public IEnumerable<RemoteCar> RemoteCars => _remotes.Values;

        /// <summary>Monster Jam: this phone's truck scored, with a line to show ("Big air! +12").</summary>
        public event System.Action<string> StuntScored;

        public void Initialise(TrackScreen screen, NetworkSession session)
        {
            _screen = screen;
            _session = session;
            _bumpMonitor = new BumpMonitor(_bumpSettings);
            _carExaggeration = _bumpSettings.Exaggeration;
            _beacon = TagBeacon.Build(transform);
            _session.CarStateReceived += OnCarState;
            _session.HitReceived += OnHit;
            if (session.IsHost)
            {
                session.HostSide.RosterChanged += DropDepartedRemotes;
            }
            else
            {
                session.GuestSide.ControlReturned += OnControlReturned;
                session.GuestSide.RosterChanged += DropDepartedRemotes;
            }

            _detector = new CheckpointDetector(screen.Track.CheckpointGates());
            _detectorTrack = screen.TrackIndex;

            // Every track's boxes and the Battle bowl's share one list: they're far apart, so each event only reaches its own.
            var boxes = new List<CarRacer.Core.Numerics.Vec3>();
            var checkpointCounts = new List<int>();
            foreach (var track in TrackCatalog.Layouts)
            {
                boxes.AddRange(track.ItemBoxPositions());
                checkpointCounts.Add(track.CheckpointCount);
            }

            boxes.AddRange(ArenaLayout.BattleItemBoxes(ArenaLayout.BattleCentre, BattleRules.BowlRadius));
            _session.CreateRace(checkpointCounts, FractionToNextCheckpoint, boxes, TryGetCarPosition);
            gameObject.AddComponent<ItemBoxes>().Initialise(_session.Items);
            gameObject.AddComponent<ItemEffectViews>().Initialise(_session.Items, _session.Race, TryGetCarPosition);

            // The demo runs its own races (design doc §7.3), and mustn't save its settings over the ones this phone
            // hosts with.
            HostLobby host = null;
            if (session.IsHost && !session.IsDemo)
            {
                host = gameObject.AddComponent<HostLobby>();
                host.Initialise(session);
            }

            // A host with no player of its own has no lobby to show: a server (design doc §2.3) has nobody looking at
            // it, and the demo draws its own overlay.
            if (!session.IsDedicated)
            {
                gameObject.AddComponent<SessionOverlay>().Initialise(session, this, host);
            }

            if (session.IsHost)
            {
                _botCars = gameObject.AddComponent<BotCars>();
                _botCars.Initialise(screen, session, this);
            }
        }

        private void OnDestroy()
        {
            if (_session != null)
            {
                _session.CarStateReceived -= OnCarState;
                _session.HitReceived -= OnHit;
                if (_session.HostSide != null)
                {
                    _session.HostSide.RosterChanged -= DropDepartedRemotes;
                }

                if (_session.GuestSide != null)
                {
                    _session.GuestSide.ControlReturned -= OnControlReturned;
                    _session.GuestSide.RosterChanged -= DropDepartedRemotes;
                }
            }
        }

        private void OnCarState(CarStateMessage state)
        {
            if (_remotes.TryGetValue(state.PlayerId, out var car))
            {
                car.OnState(state, NetworkSession.NowMs, _session.LatencyMsFor(state.PlayerId));
            }
        }

        private void Update()
        {
            // A dedicated host has no car of its own (its id is NoPlayer) but still shows every car, for item hits and standings.
            if (_session.Ended || (!_session.TryGetLocalPlayerId(out _me) && !_session.IsDedicated))
            {
                return;
            }

            SyncRoster();
            FollowRacePhase();
            FollowLobbyTrack();

            long now = NetworkSession.NowMs;
            foreach (var pair in _remotes)
            {
                pair.Value.Tick(now, _session.LatencyMsFor(pair.Key), Time.deltaTime);
            }

            UseItems();
            FollowOwnEventState();
            byte it = EventCars.MarkedIt(_session.Race);
            _beacon.Follow(BodyOf(it), it == _me);
            _beacon.Ready = now >= _session.Race.ItCanTagFromLocalMs;
            SendOwnState(now);
        }

        /// <summary>The drawn body of <paramref name="playerId"/>'s car, wherever it is driven from, or null.</summary>
        private Transform BodyOf(byte playerId)
        {
            Transform car = null;
            if (playerId == _me && _screen.Car != null)
            {
                car = _screen.Car.transform;
            }
            else if (_remotes.TryGetValue(playerId, out var remote))
            {
                car = remote.transform;
            }
            else if (_botCars != null && _botCars.CarOf(playerId) != null)
            {
                car = _botCars.CarOf(playerId).transform;
            }

            return car != null ? car.Find("Body") : null;
        }

        /// <summary>
        /// Takes the controls away once this phone's car is out of an arena, or while Tag holds it as It at the start,
        /// and gives it It's speed edge.
        /// </summary>
        private void FollowOwnEventState()
        {
            var car = _screen.Car;
            if (car == null)
            {
                return;
            }

            var race = _session.Race;
            car.SpeedEdge = EventCars.SpeedEdge(race, _me);
            if (_phase == RacePhase.Racing)
            {
                car.InputLocked = ArenaStandings.IsOut(race, _me)
                    || EventCars.HeldAtStart(race, _me, NetworkSession.NowMs);
            }
        }

        /// <summary>Uses the held item when the player presses Item, and keeps the Item button and shield ring up to date.</summary>
        private void UseItems()
        {
            var car = _screen.Car;
            var input = _screen.PlayerInput;
            bool pressed = input != null && input.ConsumeItemPress();
            _shield.Tick(Time.deltaTime);
            // A wreck can't use its item (design doc §4): a Boost would drive it, and the item keeps for later.
            if (pressed && car != null && _phase == RacePhase.Racing && !car.Damage.Wrecked)
            {
                var item = _session.Items.UseHeld(car.BodyPosition.ToCore(), car.BodyVelocity.ToCore(), car.State.Heading);
                if (item == ItemKind.Boost)
                {
                    car.Boost(car.Tuning.ItemBoostSpeed, car.Tuning.ItemBoostDuration);
                }
                else if (item == ItemKind.Shield)
                {
                    _shield.Raise();
                }
            }

            var race = _session.Race;
            _screen.ShowItemButton = _phase == RacePhase.Racing && race != null && race.Rules.ItemsIn(race.Mode);
            _screen.ItemButtonLabel = ItemNames.Label(_session.Items.Held);
            if (car != null && _shieldBubble == null)
            {
                _shieldBubble = ShieldBubble.Build(car.transform);
            }

            if (_shieldBubble != null)
            {
                _shieldBubble.Up = _shield.IsUp;
            }
        }

        /// <summary>Back from the background after a bot drove this phone's car (design doc §12): carry on from where it got to.</summary>
        private void OnControlReturned(ControlReturnedMessage returned)
        {
            var car = _screen.Car;
            if (car == null)
            {
                return;
            }

            car.Place(returned.Position.ToUnity(), returned.HeadingRadians, returned.Velocity.ToUnity());
            _detector.Resume(returned.CheckpointsPassed);
            _lastPosition = car.BodyPosition;
        }

        private void OnHit(HitMessage hit)
        {
            // An item hit that lands costs a Battle life, which the host referees.
            if (_screen.Car != null && TakeHit(_screen.Car, _shield, _bumpMonitor, _me, hit))
            {
                _session.Race.ReportOwnItemHit();
            }
        }

        /// <summary>
        /// Applies a hit aimed at <paramref name="playerId"/>'s car, a player's or a bot's: an item hit does nothing in
        /// the pit lane and its shield soaks one up, or else the car spins out, gets a flat tyre from Nails or slips on
        /// oil; a bump the car missed is resolved by its bump monitor. Returns whether an item hit landed, which costs a
        /// Battle life.
        /// </summary>
        public static bool TakeHit(CarController car, Shield shield, BumpMonitor bumps, byte playerId, HitMessage hit)
        {
            switch (ItemHitResponse.Resolve(hit, shield, car.PitStop.InLane))
            {
                case ItemHitOutcome.Blocked:
                    return false;
                case ItemHitOutcome.SpinOut:
                    car.AddImpulse(hit.Impulse.ToUnity());
                    car.SpinOut();
                    car.TakeItemHit();
                    return true;
                case ItemHitOutcome.FlatTyre:
                    car.AddImpulse(hit.Impulse.ToUnity());
                    car.PopTyre();
                    car.TakeItemHit();
                    return true;
                case ItemHitOutcome.Slip:
                    car.AddImpulse(hit.Impulse.ToUnity());
                    car.Slip();
                    car.TakeItemHit();
                    return true;
                default:
                    if (bumps.OnHit(hit, playerId, NetworkSession.NowMs, out var bump))
                    {
                        car.AddImpulse(bump.Impulse.ToUnity(), bump.Spin);
                        car.TakeBump(bump.Impulse.ToUnity());
                    }

                    return false;
            }
        }

        /// <summary>
        /// Host only, when a bot takes over a player who left mid-race (design doc §12): hands over
        /// where that player's car was last seen, and removes the remote car so the bot's car replaces it.
        /// </summary>
        public bool TryTakeOverRemote(byte playerId, out Vector3 position, out float headingRadians, out Vector3 velocity)
        {
            if (!_remotes.TryGetValue(playerId, out var remote) || !remote.HasState)
            {
                position = default;
                headingRadians = 0f;
                velocity = default;
                return false;
            }

            position = remote.transform.position;
            headingRadians = remote.HeadingRadians;
            velocity = remote.Velocity;
            Destroy(remote.gameObject);
            _remotes.Remove(playerId);
            return true;
        }

        /// <summary>Where this phone sees a player's car: for the host's item hits, and the TV viewer's map (design doc §2.4).</summary>
        public bool TryGetCarPosition(byte playerId, out CarRacer.Core.Numerics.Vec3 position)
        {
            if (playerId == _me && _screen.Car != null)
            {
                position = _screen.Car.BodyPosition.ToCore();
                return true;
            }

            if (_remotes.TryGetValue(playerId, out var remote) && remote.HasState)
            {
                position = remote.transform.position.ToCore();
                return true;
            }

            if (_botCars != null && _botCars.TryGetPosition(playerId, out var bot))
            {
                position = bot.ToCore();
                return true;
            }

            position = default;
            return false;
        }

        private void FixedUpdate()
        {
            var car = _screen.Car;
            if (car == null || _session.Ended)
            {
                return;
            }

            foreach (var other in BumpOffOthers(car, _me, _bumpMonitor))
            {
                ReportCrush(car.BodyVelocity.ToCore(), other.PlayerId, other.Position, other.Velocity);

                // In Tag the host judges its own car's touches; a guest's phone sends every bump with the hit.
                (_session.Race as HostRace)?.ReportOwnTouch(other.PlayerId);
            }

            if (_phase != RacePhase.Racing)
            {
                return;
            }

            Vector3 position = car.BodyPosition;
            int crossed = _detector.Update(_lastPosition.ToCore(), position.ToCore());
            _lastPosition = position;
            if (crossed >= 0)
            {
                _session.Race.ReportOwnCheckpoint(crossed);
            }

            if (_session.Items.ClaimTouchedBox(position.ToCore()))
            {
                GameAudio.Play(Sfx.ItemBox);
            }
        }

        /// <summary>
        /// Pushes and turns <paramref name="playerId"/>'s car, this phone's own or a bot's, off the other cars it
        /// touches (design doc §2.2): other phones' cars, which have no collider here, and on the host the other cars
        /// it simulates, its own and the bots, which pass through each other in the physics engine. Each of those takes
        /// its own share of a bump from its own monitor; another phone's car is shown taking it here at once, and its
        /// phone is told in case it missed the contact. While they stay in touch the cars only lean on each other, and
        /// the car is moved out of any it overlaps. Returns the cars it bumped, for Monster Jam's crushes, in a list
        /// the next call reuses.
        /// </summary>
        public List<OtherCar> BumpOffOthers(CarController car, byte playerId, BumpMonitor monitor)
        {
            _others.Clear();
            foreach (var pair in _remotes)
            {
                if (pair.Value.HasState)
                {
                    _others.Add(Seen(pair.Key, pair.Value));
                }
            }

            var own = _screen.Car;
            if (own != null && own != car)
            {
                _others.Add(new OtherCar(_me, own.BumpBody));
            }

            _botCars?.AddCarsBesides(car, _others);
            _bumps.Clear();
            _bumped.Clear();
            long now = NetworkSession.NowMs;
            monitor.Step(playerId, car.BumpBody, _others, now, _bumps);
            foreach (var bump in _bumps)
            {
                car.Shift(bump.Separation.ToUnity());
                bool remote = _remotes.TryGetValue(bump.OtherCar.PlayerId, out var remoteCar);
                if (remote)
                {
                    var push = bump.Other.Impulse.ToUnity() / bump.OtherCar.Mass;
                    remoteCar.Push(push, bump.Other.Spin, !bump.Leaning, now);
                }

                if (bump.Leaning)
                {
                    car.Lean(bump.Self.Impulse.ToUnity(), bump.Self.Spin);
                    continue;
                }

                car.AddImpulse(bump.Self.Impulse.ToUnity(), bump.Self.Spin);
                car.TakeBump(bump.Self.Impulse.ToUnity());
                _bumped.Add(bump.OtherCar);
                if (remote)
                {
                    _session.SendHit(bump.Fallback);
                }
            }

            return _bumped;
        }

        /// <summary>
        /// Another phone's car where this phone predicts it, as its own phone simulates it: with the footprint of the
        /// body the roster gives it, and its weight, or a garage car's with car stats off for the event (design doc
        /// §11).
        /// </summary>
        private OtherCar Seen(byte playerId, RemoteCar remote)
        {
            var body = _looks.TryGetValue(playerId, out var look) ? look.Body : CarModels.Race;
            var race = _session.Race;
            bool carStats = race == null || race.Rules.CarStatsIn(race.Phase);
            return new OtherCar(
                playerId, remote.transform.position.ToCore(), remote.Velocity.ToCore(), remote.HeadingRadians,
                carStats ? body.Weight : BumpMonitor.CarMass, body.Footprint);
        }

        private bool ScoringStunts => _session.Race != null && _session.Race.Mode == GameMode.Monster && _session.Race.Phase == RacePhase.Racing;

        /// <summary>Monster Jam: this phone's truck landed a jump; the host scores it, and a long one shows here straight away.</summary>
        private void OnLanded(float seconds)
        {
            if (!ScoringStunts)
            {
                return;
            }

            long airMs = (long)(seconds * 1000f);
            _session.Race.ReportOwnStunt(StuntKind.Air, airMs, 0);
            int points = MonsterRules.AirPoints(airMs);
            if (points > 0)
            {
                StuntScored?.Invoke($"Big air! +{points}");
            }
        }

        /// <summary>Monster Jam: this phone's truck, moving at <paramref name="velocity"/>, touched another; a crush if it came down on it or did the hitting.</summary>
        private void ReportCrush(CarRacer.Core.Numerics.Vec3 velocity, byte victimId, CarRacer.Core.Numerics.Vec3 victimPosition, CarRacer.Core.Numerics.Vec3 victimVelocity)
        {
            var car = _screen.Car;
            if (!ScoringStunts || car == null || !MonsterRules.IsCrush(car.BodyPosition.ToCore(), velocity, victimPosition, victimVelocity))
            {
                return;
            }

            _session.Race.ReportOwnStunt(StuntKind.Crush, 0, victimId);

            // The host scores nothing for a repeat crush on the same truck within the cooldown, so don't show one.
            long now = NetworkSession.NowMs;
            if (_lastCrushPopupMs.TryGetValue(victimId, out long last) && now - last < MonsterRules.CrushCooldownMs)
            {
                return;
            }

            _lastCrushPopupMs[victimId] = now;
            StuntScored?.Invoke($"Crush! +{MonsterRules.CrushPoints}");
        }

        private void FollowRacePhase()
        {
            var phase = _session.Race.Phase;
            if (phase == _phase)
            {
                return;
            }

            // Line up for the countdown (or straight away if GO came before the countdown was seen),
            // and come back to the track from an arena or the stadium for the lobby. With no car of its own yet (or
            // ever, on a dedicated host), the screen still moves to the event's track, which standings use.
            bool lineUp = EventCars.LinesUp(_phase, phase);
            if (lineUp)
            {
                _screen.FollowEventTrack(_session.Race);
            }

            if (_screen.Car == null)
            {
                return;
            }

            if (lineUp)
            {
                if (_detectorTrack != _screen.TrackIndex)
                {
                    _detector = new CheckpointDetector(_screen.Track.CheckpointGates());
                    _detectorTrack = _screen.TrackIndex;
                }

                _screen.PlaceLocalCarAtStart(_session.Race.GridSlotOf(_me), _session.Race.Mode);
                _offTrack = _session.Race.Mode != GameMode.Race;
                _detector.Reset();
                _shield.Clear();
                _lastPosition = _screen.Car.BodyPosition;
            }
            else if (phase == RacePhase.Lobby && _offTrack)
            {
                _screen.PlaceLocalCarOnGrid(_me);
                _offTrack = false;
                _lastPosition = _screen.Car.BodyPosition;
            }

            _screen.Car.InputLocked = phase == RacePhase.Countdown;

            // Monster Jam: truck handling and heavier bumps for the event (the look follows the roster sync).
            bool trucks = EventCars.AreTrucks(_session.Race.Mode, phase);
            _screen.Car.MonsterTruck = trucks;
            _bumpSettings.Exaggeration = EventCars.BumpExaggeration(trucks, _carExaggeration);

            var rules = _session.Race.Rules;
            _screen.Car.DamageEnabled = rules.DamageIn(_session.Race.Mode, phase);
            _screen.Car.Damage.MendsItself = !rules.Pits;
            _screen.Car.UseBodyStats(rules.CarStatsIn(phase));
            _phase = phase;
        }

        /// <summary>
        /// Moves to the track picked in the lobby as soon as it is picked, so it shows behind the menu, and puts this
        /// phone's car on its grid. Every phone does the same for its own car, so remote cars follow.
        /// </summary>
        private void FollowLobbyTrack()
        {
            int track = EventCars.LobbyTrack(_session.Race.Phase, _session.Settings, _screen.TrackIndex);
            if (!_screen.UseTrack(track) || _screen.Car == null)
            {
                return;
            }

            _screen.PlaceLocalCarOnGrid(_me);
            _offTrack = false;
            _lastPosition = _screen.Car.BodyPosition;
        }

        private void SendOwnState(long now)
        {
            var car = _screen.Car;
            if (car == null)
            {
                return;
            }

            _sendTimer += Time.deltaTime;
            if (_sendTimer < SendIntervalSeconds)
            {
                return;
            }

            _sendTimer = Mathf.Min(_sendTimer - SendIntervalSeconds, SendIntervalSeconds);
            _session.SendCarState(new CarStateMessage
            {
                PlayerId = _me,
                Sequence = ++_sequence,
                SentAtMs = now,
                Position = car.BodyPosition.ToCore(),
                Velocity = car.BodyVelocity.ToCore(),
                HeadingRadians = car.State.Heading,
                Flags = CarFlags.For(car.State, _shield.IsUp, car.Damage),
                KnockYawRate = car.State.KnockYawRate,
                Pushes = car.Pushes,
            });
        }

        /// <summary>Host only, for standings: how far a player's car is towards its next checkpoint.</summary>
        private float FractionToNextCheckpoint(int playerId)
        {
            Vector3 position;
            if (playerId == _me && _screen.Car != null)
            {
                position = _screen.Car.BodyPosition;
            }
            else if (_remotes.TryGetValue((byte)playerId, out var remote) && remote.HasState)
            {
                position = remote.transform.position;
            }
            else if (_botCars == null || !_botCars.TryGetPosition((byte)playerId, out position))
            {
                return 0f;
            }

            var tracker = (_session.Race as HostRace)?.Tracker;
            if (tracker == null)
            {
                return 0f;
            }

            float distance = _screen.Track.Spline.FindNearestDistance(position.ToCore());
            return _screen.Track.FractionToNextCheckpoint(distance, tracker.Get(playerId).NextCheckpoint);
        }

        /// <summary>Spawns this phone's car once its roster entry (and colour) is known, and adds or removes remote cars to match the roster.</summary>
        private void SyncRoster()
        {
            var race = _session.Race;
            bool silly = race != null
                && EventCars.SillyVehiclesOut(race.Mode, race.Phase, race.Rules, _session.Settings.Rules);
            foreach (var player in _session.Players)
            {
                var body = SillyVehicles.BodyFor(player.BodyIndex, player.SillyVehicle, silly);

                // A truck through Monster Jam, and a boat wherever the car is on the water; one not yet built is drawn
                // again once it is placed.
                Transform car = player.PlayerId == _me
                    ? (_screen.Car != null ? _screen.Car.transform : null)
                    : (_remotes.TryGetValue(player.PlayerId, out var built) ? built.transform : null);
                var at = car != null ? car.position.ToCore() : Vec3.Zero;
                var style = race != null ? EventCars.StyleAt(race.Mode, race.Phase, at) : BodyStyle.Car;
                var look = (body, player.ColourIndex, style);
                var colour = CarColours.ForIndex(player.ColourIndex);
                bool restyled = _looks.TryGetValue(player.PlayerId, out var had) && had != look;
                if (player.PlayerId == _me)
                {
                    if (!_spawned)
                    {
                        _screen.SpawnLocalCar(player.PlayerId, colour, body);
                        _screen.Car.PlayerId = player.PlayerId;
                        _screen.Car.Landed += OnLanded;
                        if (style != BodyStyle.Car)
                        {
                            _screen.ReplaceLocalCarBody(colour, body, style);
                        }

                        _spawned = true;
                    }
                    else if (restyled)
                    {
                        // A new body brings its own handling, which the event may not allow (as BotCars.FollowEvent).
                        _screen.ReplaceLocalCarBody(colour, body, style);
                        if (race != null)
                        {
                            _screen.Car.UseBodyStats(race.Rules.CarStatsIn(race.Phase));
                        }
                    }
                }
                else if (_session.IsHost && player.IsBot)
                {
                    // The host drives its bots itself (BotCars); they aren't remote cars here.
                }
                else if (!_remotes.TryGetValue(player.PlayerId, out var remote))
                {
                    var added = CarFactory.BuildRemote(
                        $"Remote car {player.PlayerId}", player.PlayerId, colour, _screen.transform, body);
                    if (style != BodyStyle.Car)
                    {
                        CarFactory.ReplaceBody(added.gameObject, colour, body, style);
                    }

                    _remotes[player.PlayerId] = added;
                }
                else if (restyled)
                {
                    CarFactory.ReplaceBody(remote.gameObject, colour, body, style);
                    remote.Colour = colour;
                }

                _looks[player.PlayerId] = look;
            }

            DropDepartedRemotes();
        }

        /// <summary>
        /// Removes the remote cars of players no longer in the roster. It runs on every roster change as well as each
        /// frame, because a player id is reused: someone who leaves and rejoins between two frames would otherwise keep
        /// their old <see cref="RemoteCar"/>, whose predictor rejects the restarted sequence numbers of the new driver.
        /// </summary>
        private void DropDepartedRemotes()
        {
            _inRoster.Clear();
            foreach (var player in _session.Players)
            {
                _inRoster.Add(player.PlayerId);
            }

            _gone.Clear();
            foreach (byte id in _remotes.Keys)
            {
                if (!_inRoster.Contains(id))
                {
                    _gone.Add(id);
                }
            }

            foreach (byte id in _gone)
            {
                Destroy(_remotes[id].gameObject);
                _remotes.Remove(id);
                _looks.Remove(id);
            }
        }
    }
}
