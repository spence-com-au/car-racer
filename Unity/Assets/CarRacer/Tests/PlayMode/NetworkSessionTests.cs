using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using CarRacer.Core.Discovery;
using CarRacer.Core.Driving;
using CarRacer.Core.Items;
using CarRacer.Core.Net;
using CarRacer.Core.Numerics;
using CarRacer.Core.Physics;
using CarRacer.Core.Race;
using CarRacer.Core.Session;
using CarRacer.Game;
using CarRacer.Game.Bots;
using CarRacer.Game.Driving;
using CarRacer.Game.Net;
using CarRacer.Game.Screens;
using CarRacer.Game.Ui;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace CarRacer.Tests
{
    /// <summary>
    /// Starts a real NGO host from code (one process can't also join it). The session protocol and the framing of its
    /// messages (`MessageCodec.TryDecodeFrame`, which reads everything a guest sends) are tested by `dotnet test`; this
    /// checks the NGO and Unity Transport setup, and what a session does with the frames it is handed: with no peer to
    /// send them, the tests pass them to `NetworkSession.Receive`. A guest is played by feeding `HostSide.OnMessage`
    /// what its phone would send, which exercises the Game glue that follows the roster (remote cars, a bot taking a
    /// car over and handing it back).
    /// </summary>
    public class NetworkSessionTests
    {
        private const ushort TestPort = 47790;
        private const ushort ServerPort = TestPort + 17;

        // Nothing listens on this one, so a guest that joins it stays connecting.
        private const ushort NobodyPort = TestPort + 16;

        /// <summary>
        /// The connection a simulated guest speaks from. NGO knows no client by it and drops what the host sends it, so
        /// each test says what the guest sends next.
        /// </summary>
        private const ulong GuestConnection = 100;

        // Each is something anyone on the LAN could send, and every one has to be dropped without a word to the game.
        private static readonly byte[][] MalformedFrames =
        {
            // Not even a length.
            new byte[0],
            // A length of nothing.
            new byte[] { 0, 0, 0, 0 },
            // A length of 2 GB, with nothing after it.
            new byte[] { 0xFF, 0xFF, 0xFF, 0x7F },
            // Five bytes of message promised and one sent.
            new byte[] { 5, 0, 0, 0, 1 },
            // A message type nobody has.
            new byte[] { 1, 0, 0, 0, 200 },
        };

        private readonly Dictionary<string, int> _savedSettings = new Dictionary<string, int>();
        private string _savedCup;
        private TrackScreen _screen;
        private NetworkSession _session;

        // Hosting saves the lobby settings to `PlayerPrefs` and loads them back on the next host, so each test starts
        // from the defaults and leaves the developer's own saved settings as it found them.
        [SetUp]
        public void SetUp()
        {
            _savedSettings.Clear();
            foreach (string key in HostLobby.SettingKeys)
            {
                if (PlayerPrefs.HasKey(key))
                {
                    _savedSettings[key] = PlayerPrefs.GetInt(key);
                }

                PlayerPrefs.DeleteKey(key);
            }

            _savedCup = PlayerPrefs.HasKey(HostLobby.SaveKey) ? PlayerPrefs.GetString(HostLobby.SaveKey) : null;
            PlayerPrefs.DeleteKey(HostLobby.SaveKey);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (string key in HostLobby.SettingKeys)
            {
                if (_savedSettings.TryGetValue(key, out int value))
                {
                    PlayerPrefs.SetInt(key, value);
                }
                else
                {
                    PlayerPrefs.DeleteKey(key);
                }
            }

            if (_savedCup != null)
            {
                PlayerPrefs.SetString(HostLobby.SaveKey, _savedCup);
            }
            else
            {
                PlayerPrefs.DeleteKey(HostLobby.SaveKey);
            }
        }

        [UnityTearDown]
        public IEnumerator DestroyTheScreenAndSession()
        {
            if (_screen != null)
            {
                Object.Destroy(_screen.gameObject);
            }

            if (_session != null)
            {
                Object.Destroy(_session.gameObject);
            }

            // Let NGO shut down before anything else starts a NetworkManager. This runs even when an assertion failed.
            yield return null;
            yield return null;
            LogAssert.ignoreFailingMessages = false;
        }

        private sealed class NoInput : ICarInputSource
        {
            public CarInput Read() => default;
        }

        [UnityTest]
        public IEnumerator HostingPutsTheHostsCarOnTheGrid()
        {
            _screen = TrackScreen.Create(new NoInput(), () => NetworkSession.StartHosting("Test host", TestPort));
            yield return null;
            yield return null;

            var session = _screen.Session;
            Assert.IsFalse(session.Ended, session.Status);
            Assert.IsTrue(session.IsHost);
            Assert.IsTrue(session.TryGetLocalPlayerId(out byte me));
            Assert.AreEqual(0, me);
            Assert.AreEqual(1, session.Players.Count);
            Assert.AreEqual("Test host", session.Players[0].Name);
            Assert.IsNotNull(_screen.Car, "the host's car should be spawned");

            int slotIndex = session.Race.GridSlotOf(me);
            var expected = _screen.Track.StartGrid(slotIndex + 1)[slotIndex].Position.ToUnity();
            var actual = _screen.Car.BodyPosition;
            Assert.That(Vector2.Distance(new Vector2(actual.x, actual.z), new Vector2(expected.x, expected.z)), Is.LessThan(0.5f), "the host's car should stand on its grid slot");
            Assert.That(actual.y, Is.EqualTo(expected.y).Within(2f), "on the track, not under or above it");
        }

        [UnityTest]
        public IEnumerator ASoloRaceHoldsTheCarOnTheGridUntilGo()
        {
            var input = new FullThrottle();
            _screen = TrackScreen.Create(input, () => NetworkSession.StartHosting("Solo", TestPort + 1));
            yield return null;
            yield return null;
            var race = (HostRace)_screen.Session.Race;
            Assert.IsTrue(race.Start(laps: 1));

            yield return new WaitForSeconds(1f);
            Assert.AreEqual(RacePhase.Countdown, race.Phase);
            Assert.IsTrue(_screen.Car.InputLocked);
            Assert.That(_screen.Car.ForwardSpeed, Is.EqualTo(0f).Within(0.5f), "held on the grid despite full throttle");

            yield return new WaitForSeconds((HostRace.StartLeadMs + HostRace.CountdownMs) / 1000f);
            Assert.AreEqual(RacePhase.Racing, race.Phase);
            Assert.IsFalse(_screen.Car.InputLocked);

            // Driving off the grid crosses the start line, checkpoint 0.
            yield return new WaitForSeconds(1.5f);
            Assert.AreEqual(1, race.Tracker.Get(0).CheckpointsPassed);
        }

        [UnityTest]
        public IEnumerator AServerHostsWithNoCarOfItsOwn()
        {
            _screen = TrackScreen.CreateServer(() => NetworkSession.StartServer("Test server", TestPort + 2));
            yield return null;
            yield return null;

            var session = _screen.Session;
            Assert.IsFalse(session.Ended, session.Status);
            Assert.IsTrue(session.IsHost);
            Assert.IsTrue(session.IsDedicated);
            Assert.IsFalse(session.TryGetLocalPlayerId(out _));
            Assert.AreEqual(0, session.Players.Count);
            Assert.IsNull(_screen.Car, "a server has no car");
            Assert.IsFalse(session.LeadsRoom, "nobody runs an empty room");
            Assert.IsFalse(session.CanStart);
            Assert.IsNotNull(_screen.GetComponent<HostLobby>());
            Assert.IsNull(_screen.GetComponent<SessionOverlay>(), "nothing is drawn on a server");
        }

        [UnityTest]
        public IEnumerator TheStartCommandStartsTheEventTheSettingsSay()
        {
            _screen = TrackScreen.Create(new NoInput(), () => NetworkSession.StartHosting("Host", TestPort + 3));
            yield return null;
            yield return null;

            var session = _screen.Session;
            var settings = LobbySettings.Default;
            settings.Laps = 2;
            settings.Track = 1;
            session.ChangeSettings(settings);
            session.Command(LobbyCommand.Start);
            yield return null;
            yield return null;

            var race = session.Race;
            Assert.AreEqual(RacePhase.Countdown, race.Phase);
            Assert.AreEqual(2, race.LapCount);
            Assert.AreEqual(1, race.TrackIndex);
            Assert.AreEqual(1, _screen.TrackIndex, "the screen moves to the event's track");
        }

        /// <summary>The host's lobby (design doc §11) shows one tab of settings at a time, with Start under each.</summary>
        [UnityTest]
        public IEnumerator TheHostsLobbyShowsOneTabAtATimeWithStartUnderEach()
        {
            _screen = TrackScreen.Create(new NoInput(), () => NetworkSession.StartHosting("Host", TestPort + 20));
            yield return CheckLobbyTabs("Start Race", ("Event", "Track: "), ("Rules", "Damage: on"), ("Players", "Host (you)"));
        }

        /// <summary>
        /// A guest's lobby has the same tabs, with Ready under each: the next event and their track vote on Event, and
        /// the host's rules on Rules, as text rather than buttons only the host could use.
        /// </summary>
        [UnityTest]
        public IEnumerator AGuestsLobbyHasTheSameTabsWithReadyUnderEach()
        {
            // Let in by a host that isn't there, this guest pings it all the same, which may make the transport log
            // errors.
            LogAssert.ignoreFailingMessages = true;
            _screen = TrackScreen.Create(new NoInput(), () => NetworkSession.Join("Guest", "127.0.0.1", NobodyPort));
            _screen.Session.Receive(GuestSession.HostConnection, AcceptedFrame());
            var roster = new RosterMessage { LeaderId = 1 };
            roster.Players.Add(new RosterEntry { PlayerId = 1, Name = "Host", IsHost = true, TrackVote = VoteTrackMessage.NoVote });
            roster.Players.Add(new RosterEntry { PlayerId = 3, Name = "Guest", ColourIndex = 1, TrackVote = VoteTrackMessage.NoVote });
            _screen.Session.Receive(GuestSession.HostConnection, MessageCodec.EncodeFrame(roster));

            yield return CheckLobbyTabs("Ready", ("Players", "Guest (you)"), ("Event", "Vote for a track"), ("Rules", "Damage: on"));

            Assert.IsNull(FindButton(Lobby(), "Damage: on"), "a guest's rules are text, not buttons");
        }

        [UnityTest]
        public IEnumerator HostingAgainBringsBackTheSettingsTheLastHostSaved()
        {
            _screen = TrackScreen.Create(new NoInput(), () => NetworkSession.StartHosting("Host", TestPort + 6));
            yield return null;
            yield return null;

            // Each setting differs from its default, and from every other setting, so a swapped key shows.
            var changed = new LobbySettings
            {
                Mode = CarRacer.Core.Arena.GameMode.Monster,
                Laps = 7,
                Track = 6,
                Rules = new EventRules(damage: false, items: true, carStats: false),
                BotFill = 4,
                BotDifficulty = CarRacer.Core.Bots.BotDifficulty.Hard,
                Cup = 1,
                ReverseGrid = false,
            };
            _screen.Session.ChangeSettings(changed);

            Object.Destroy(_screen.gameObject);
            yield return null;
            yield return null;

            _screen = TrackScreen.Create(new NoInput(), () => NetworkSession.StartHosting("Host", TestPort + 7));
            yield return null;
            yield return null;

            var loaded = _screen.Session.Settings;
            Assert.AreEqual(changed.Mode, loaded.Mode);
            Assert.AreEqual(changed.Laps, loaded.Laps);
            Assert.AreEqual(changed.Track, loaded.Track);
            Assert.AreEqual(changed.Rules.ToByte(), loaded.Rules.ToByte());
            Assert.AreEqual(changed.BotFill, loaded.BotFill);
            Assert.AreEqual(changed.BotDifficulty, loaded.BotDifficulty);
            Assert.AreEqual(changed.Cup, loaded.Cup);
            Assert.AreEqual(changed.ReverseGrid, loaded.ReverseGrid);
        }

        [UnityTest]
        public IEnumerator MonsterJamPutsTheCarInTheStadiumAsATruck()
        {
            _screen = TrackScreen.Create(new NoInput(), () => NetworkSession.StartHosting("Host", TestPort + 4));
            yield return null;
            yield return null;

            var session = _screen.Session;
            var settings = LobbySettings.Default;
            settings.Mode = CarRacer.Core.Arena.GameMode.Monster;
            session.ChangeSettings(settings);
            session.Command(LobbyCommand.Start);
            yield return null;
            yield return null;

            Assert.AreEqual(CarRacer.Core.Arena.GameMode.Monster, session.Race.Mode);
            Assert.IsTrue(_screen.Car.MonsterTruck, "the car handles as a monster truck");
            var centre = CarRacer.Core.Arena.ArenaLayout.MonsterCentre.ToUnity();
            Assert.Less(Vector3.Distance(_screen.Car.BodyPosition, centre), CarRacer.Core.Arena.MonsterRules.StadiumRadius);
            Assert.IsNotNull(GameObject.Find("Ramp 0"), "the stadium has its ramps");
            Assert.IsNull(_screen.CameraRig.ArenaCentre, "Monster Jam keeps the chase camera");
        }

        [UnityTest]
        public IEnumerator TagPutsEveryoneInTheChosenCityAndMarksItWhichIsHeldThenFaster()
        {
            _screen = TrackScreen.Create(new NoInput(), () => NetworkSession.StartHosting("Host", TestPort + 21));
            yield return null;
            yield return null;

            var session = _screen.Session;
            var settings = LobbySettings.Default;
            settings.Mode = CarRacer.Core.Arena.GameMode.Tag;
            settings.City = 1;
            session.ChangeSettings(settings);
            session.Command(LobbyCommand.Start);
            yield return null;
            yield return null;

            var race = (HostRace)session.Race;
            Assert.AreEqual(CarRacer.Core.Arena.GameMode.Tag, race.Mode);
            Assert.AreEqual(1, race.City);
            var oldTown = CarRacer.Core.Arena.CityCatalog.OldTown;
            Assert.AreEqual(
                CarRacer.Core.Arena.TagRules.LoneBotFill, session.Players.Count, "a lone host gets bots to play with");
            Assert.IsTrue(oldTown.Fenced.Contains(_screen.Car.BodyPosition.ToCore()), "the car starts in that city");
            Assert.IsTrue(CityBuildings("Old Town").enabled, "that city shows");
            Assert.IsFalse(CityBuildings("Downtown").enabled, "the others don't");
            Assert.IsNull(_screen.CameraRig.ArenaCentre, "Tag keeps the chase camera");

            var bots = _screen.GetComponent<BotCars>();
            foreach (var player in session.Players)
            {
                if (player.IsBot)
                {
                    var at = bots.CarOf(player.PlayerId).BodyPosition.ToCore();
                    Assert.IsTrue(oldTown.Fenced.Contains(at), $"{player.Name} starts in that city");
                }
            }

            byte it = race.ItId;
            var itCar = it == session.HostSide.HostPlayerId ? _screen.Car : bots.CarOf(it);
            var beacon = GameObject.Find("Tag beacon");
            Assert.IsNotNull(beacon, "It wears the beacon");
            Assert.Less(Vector3.Distance(beacon.transform.position, itCar.BodyPosition), 3f, "on its roof");

            yield return new WaitForSeconds((HostRace.StartLeadMs + HostRace.CountdownMs) / 1000f + 0.1f);
            Assert.AreEqual(RacePhase.Racing, race.Phase);
            var start = itCar.BodyPosition;
            yield return new WaitForSeconds(1f);
            Assert.Less(Vector3.Distance(start, itCar.BodyPosition), 0.5f, "It is held while the runners scatter");
            Assert.AreEqual(CarRacer.Core.Arena.TagRules.ItSpeedFactor, itCar.SpeedEdge, "It is faster");
            foreach (var player in session.Players)
            {
                if (player.IsBot && player.PlayerId != it)
                {
                    Assert.AreEqual(1f, bots.CarOf(player.PlayerId).SpeedEdge, "a runner is not");
                }
            }

            // A car that gets past the barrier, the host's own or a bot's, is put back on the street.
            var fenced = oldTown.Fenced;
            var beyond = new Vector3(fenced.MaxX + 2f, CarController.SphereRadius + 0.1f, fenced.Middle.Z);
            var strays = new[] { _screen.Car, bots.CarOf(session.Players.First(p => p.IsBot).PlayerId) };
            foreach (var stray in strays)
            {
                stray.Place(beyond, 0f);
                yield return new WaitForFixedUpdate();
                yield return new WaitForFixedUpdate();
                Assert.IsTrue(fenced.Contains(stray.BodyPosition.ToCore()), $"{stray.name} is back in the city");
            }
        }

        [UnityTest]
        public IEnumerator BotsFillTheGridAreHeldUntilGoThenDriveOffAndReportCheckpoints()
        {
            _screen = TrackScreen.Create(new NoInput(), () => NetworkSession.StartHosting("Host", TestPort + 5));
            yield return null;
            yield return null;

            var session = _screen.Session;
            var settings = LobbySettings.Default;
            settings.BotFill = 3;
            session.ChangeSettings(settings);
            session.Command(LobbyCommand.Start);
            yield return null;
            yield return null;

            var botIds = new System.Collections.Generic.List<byte>();
            foreach (var player in session.Players)
            {
                if (player.IsBot)
                {
                    botIds.Add(player.PlayerId);
                }
            }

            Assert.AreEqual(2, botIds.Count, "the bots fill the grid up to the setting");
            var bots = _screen.GetComponent<BotCars>();
            var race = (HostRace)session.Race;
            var grid = new Vector3[botIds.Count];
            for (int i = 0; i < botIds.Count; i++)
            {
                Assert.IsTrue(bots.TryGetPosition(botIds[i], out grid[i]), "every bot in the roster has a car");
            }

            Assert.AreEqual(RacePhase.Countdown, race.Phase);
            yield return new WaitForSeconds(0.5f);
            for (int i = 0; i < botIds.Count; i++)
            {
                bots.TryGetPosition(botIds[i], out var now);
                Assert.Less(Vector3.Distance(grid[i], now), 0.5f, "a bot is held on the grid through the countdown");
            }

            yield return new WaitForSeconds((HostRace.StartLeadMs + HostRace.CountdownMs) / 1000f);
            Assert.AreEqual(RacePhase.Racing, race.Phase);

            // Driving off the grid crosses the start line, checkpoint 0.
            yield return new WaitForSeconds(3f);
            foreach (byte id in botIds)
            {
                Assert.GreaterOrEqual(race.Tracker.Get(id).CheckpointsPassed, 1, "a bot's checkpoints are reported to the referee");
            }
        }

        private static byte[] AcceptedFrame() =>
            MessageCodec.EncodeFrame(new JoinReplyMessage { Result = JoinResult.Accepted, PlayerId = 3 });

        private NetworkSession JoinNobody() => _session = NetworkSession.Join("Guest", "127.0.0.1", NobodyPort);

        [UnityTest]
        public IEnumerator AHostThatCannotBindItsPortEndsWithWhy()
        {
            // The transport logs an error when another socket holds the port.
            LogAssert.ignoreFailingMessages = true;
            using (new System.Net.Sockets.UdpClient(new System.Net.IPEndPoint(System.Net.IPAddress.Any, ServerPort)))
            {
                _session = NetworkSession.StartServer("Test server", ServerPort);
                yield return null;
            }

            Assert.IsTrue(_session.IsHost);
            Assert.IsTrue(_session.Ended);
            Assert.AreEqual($"Couldn't host on port {ServerPort}", _session.Status);
        }

        [UnityTest]
        public IEnumerator AGuestWaitsToBeLetIn()
        {
            JoinNobody();
            yield return null;

            Assert.IsFalse(_session.IsHost);
            Assert.IsFalse(_session.Ended, _session.Status);
            Assert.AreEqual(GuestState.Connecting, _session.GuestSide.State);
            StringAssert.StartsWith("Connecting to 127.0.0.1", _session.Status);
            Assert.IsFalse(_session.TryGetLocalPlayerId(out _));
        }

        [UnityTest]
        public IEnumerator AnAcceptedGuestIsJoined()
        {
            JoinNobody();
            yield return null;

            _session.Receive(GuestSession.HostConnection, AcceptedFrame());

            Assert.IsFalse(_session.Ended, _session.Status);
            Assert.AreEqual("Joined", _session.Status);
            Assert.IsTrue(_session.TryGetLocalPlayerId(out byte me));
            Assert.AreEqual(3, me);
        }

        [UnityTest]
        public IEnumerator ARefusedGuestEndsWithWhy()
        {
            JoinNobody();
            yield return null;

            _session.Receive(
                GuestSession.HostConnection,
                MessageCodec.EncodeFrame(new JoinReplyMessage { Result = JoinResult.EventInProgress }));

            Assert.IsTrue(_session.Ended);
            Assert.AreEqual(GuestSession.RefusalText(JoinResult.EventInProgress), _session.Status);
            Assert.IsFalse(_session.TryGetLocalPlayerId(out _));
        }

        [UnityTest]
        public IEnumerator AGuestGivesUpOnAHostThatGoesQuiet()
        {
            // This guest joins a host that isn't there and pings it all the same, which may make the transport log
            // errors; what's checked is that the guest gives up.
            LogAssert.ignoreFailingMessages = true;
            JoinNobody();
            yield return null;
            _session.Receive(GuestSession.HostConnection, AcceptedFrame());
            Assert.IsFalse(_session.Ended, _session.Status);

            yield return new WaitForSecondsRealtime(GuestSession.GiveUpAfterMs / 1000f + 1f);

            Assert.IsTrue(_session.Ended);
            Assert.AreEqual("Lost the connection to the host", _session.Status);
        }

        [UnityTest]
        public IEnumerator AGuestDropsMalformedMessagesAndCarriesOn()
        {
            JoinNobody();
            yield return null;

            foreach (byte[] frame in MalformedFrames)
            {
                LogAssert.Expect(LogType.Warning, new Regex("Dropped a malformed message from connection 0"));
                _session.Receive(GuestSession.HostConnection, frame);
            }

            Assert.IsFalse(_session.Ended, _session.Status);
            Assert.AreEqual(GuestState.Connecting, _session.GuestSide.State);
            _session.Receive(GuestSession.HostConnection, AcceptedFrame());
            Assert.AreEqual("Joined", _session.Status);
        }

        [UnityTest]
        public IEnumerator AHostDropsMalformedMessagesAndCarriesOn()
        {
            _session = NetworkSession.StartServer("Test server", ServerPort);
            yield return null;

            foreach (byte[] frame in MalformedFrames)
            {
                LogAssert.Expect(LogType.Warning, new Regex("Dropped a malformed message from connection 9"));
                _session.Receive(9, frame);
            }

            Assert.IsFalse(_session.Ended, _session.Status);
            Assert.AreEqual(0, _session.Players.Count);
        }

        [UnityTest]
        public IEnumerator AGuestsCarIsShownWhereItReportsItself()
        {
            byte guest = HostWithAGuest(TestPort + 8);
            yield return null;
            yield return null;

            var session = _screen.Session;
            var cars = _screen.GetComponent<NetworkedCars>();
            var remote = cars.RemoteCars.Single();
            Assert.AreEqual(guest, remote.PlayerId);
            Assert.IsFalse(remote.HasState, "nothing is shown until the guest reports");
            Assert.IsFalse(cars.TryGetCarPosition(guest, out _));

            var reported = OnTheRoad(40f);
            GuestReports(session, guest, 1, reported, heading: 1f);
            yield return null;
            yield return null;

            Assert.IsTrue(remote.HasState);
            Assert.That(Vector3.Distance(remote.transform.position, reported), Is.LessThan(0.01f));
            Assert.That(remote.HeadingRadians, Is.EqualTo(1f).Within(1e-4f));
            Assert.IsTrue(cars.TryGetCarPosition(guest, out var seen), "the host sees the car for its item hits");
            Assert.That(Vector3.Distance(seen.ToUnity(), reported), Is.LessThan(0.01f));
        }

        [UnityTest]
        public IEnumerator AGuestWhoPicksAnotherCarIsRestyledInPlace()
        {
            byte guest = HostWithAGuest(TestPort + 9);
            yield return null;
            yield return null;

            var session = _screen.Session;
            var cars = _screen.GetComponent<NetworkedCars>();
            var remote = cars.RemoteCars.Single();
            int guestBody = session.Players.Single(p => p.PlayerId == guest).BodyIndex;
            byte body = (byte)((guestBody + 1) % LobbyRoster.BodyCount);
            byte colour = FreeColour(session);
            var change = new ChangeCarMessage { BodyIndex = body, ColourIndex = colour };
            session.HostSide.OnMessage(GuestConnection, change);
            yield return null;
            yield return null;

            var entry = session.Players.Single(p => p.PlayerId == guest);
            Assert.AreEqual(body, entry.BodyIndex);
            Assert.AreEqual(colour, entry.ColourIndex);
            Assert.AreEqual(CarColours.ForIndex(colour), remote.Colour);
            Assert.AreSame(remote, cars.RemoteCars.Single(), "the car is repainted, not replaced");
        }

        [UnityTest]
        public IEnumerator AGuestWhoLeavesTheLobbyTakesTheirCarWithThem()
        {
            HostWithAGuest(TestPort + 10);
            yield return null;
            yield return null;

            var cars = _screen.GetComponent<NetworkedCars>();
            var remote = cars.RemoteCars.Single();
            _screen.Session.HostSide.OnDisconnected(GuestConnection);
            yield return null;
            yield return null;

            Assert.AreEqual(1, _screen.Session.Players.Count);
            Assert.IsEmpty(cars.RemoteCars);
            Assert.IsTrue(remote == null, "the guest's car is destroyed");
        }

        [UnityTest]
        public IEnumerator AGuestsBumpReportPushesTheHostsCar()
        {
            byte guest = HostWithAGuest(TestPort + 11);
            yield return null;
            yield return null;

            var session = _screen.Session;
            Assert.IsTrue(session.TryGetLocalPlayerId(out byte me));
            var pushes = new List<Vector3>();
            _screen.Car.Pushed += pushes.Add;
            float heading = _screen.Car.State.Heading;

            // The host takes a guest's bump report only from a car it saw within reach of its own car at its last
            // physics step: past touching (cars are 2.6 m long) but well inside `BumpMonitor.FallbackReach` (8 m).
            GuestReports(session, guest, 1, _screen.Car.BodyPosition + new Vector3(3f, 0f, 0f));
            yield return null;
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.IsEmpty(pushes, "a car 3 m away is no contact");

            session.HostSide.OnMessage(GuestConnection, new HitMessage
            {
                AttackerId = guest,
                TargetId = me,
                SentAtMs = NetworkSession.NowMs,
                Impulse = new Vec3(2f, 0f, 0f),
                Spin = 2f,
            });

            Assert.AreEqual(1, pushes.Count);
            Assert.That(pushes[0].x, Is.EqualTo(2f).Within(1e-3f));
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.Greater(Mathf.DeltaAngle(heading * Mathf.Rad2Deg, _screen.Car.State.Heading * Mathf.Rad2Deg), 1f, "and turned it clockwise");
        }

        [UnityTest]
        public IEnumerator AnItemHitSpinsTheHostsCarOutUnlessAShieldSoaksItUp()
        {
            _screen = TrackScreen.Create(new NoInput(), () => NetworkSession.StartHosting("Host", TestPort + 12));
            yield return null;
            yield return null;

            var session = _screen.Session;
            Assert.IsTrue(session.TryGetLocalPlayerId(out byte me));
            var car = _screen.Car;
            var hit = new HitMessage
            {
                AttackerId = 1,
                TargetId = me,
                SentAtMs = NetworkSession.NowMs,
                Impulse = new Vec3(0f, 0f, 3f),
                Item = ItemKind.Shockwave,
            };

            var shield = new Shield();
            shield.Raise();
            Assert.IsFalse(NetworkedCars.TakeHit(car, shield, new BumpMonitor(), me, hit), "a hit that doesn't land");
            Assert.IsFalse(car.State.SpunOut, "a shield soaks up the hit");
            Assert.IsFalse(shield.IsUp, "and drops");

            // The way the host's item referee delivers one aimed at the host's own car.
            session.SendHit(hit);
            Assert.IsTrue(car.State.SpunOut);

            // Nails pop a tyre instead, and oil makes its tyres slip; a hit that lands, whichever, costs a Battle life.
            hit.Item = ItemKind.Nails;
            Assert.IsTrue(NetworkedCars.TakeHit(car, new Shield(), new BumpMonitor(), me, hit));
            Assert.IsTrue(car.State.FlatTyre);
            hit.Item = ItemKind.OilSlick;
            Assert.IsTrue(NetworkedCars.TakeHit(car, new Shield(), new BumpMonitor(), me, hit));
            Assert.IsTrue(car.State.Slipping);
        }

        [UnityTest]
        public IEnumerator TheHostsCarIsPushedOffAGuestsCarItRunsInto()
        {
            byte guest = HostWithAGuest(TestPort + 13);
            yield return null;
            yield return null;

            var session = _screen.Session;
            var pushes = new List<Vector3>();
            _screen.Car.Pushed += pushes.Add;
            var at = _screen.Car.BodyPosition;

            // A shown car moves to its latest report on the next frame, until when a contact is judged against where
            // it was seen before, so report it far off first.
            GuestReports(session, guest, 1, at + new Vector3(30f, 0f, 0f));
            yield return null;
            yield return null;
            Assert.IsEmpty(pushes, "a car 30 m away is no bump");

            // Closing on the host's car from its +x side. The host shows a car where it will probably be by now, at
            // most 250 ms on, so it gets no nearer than 1 m and stays in contact on the same side.
            GuestReports(session, guest, 2, at + new Vector3(1.5f, 0f, 0f), new Vector3(-2f, 0f, 0f));
            float deadline = Time.realtimeSinceStartup + 3f;
            while (pushes.Count == 0 && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.IsNotEmpty(pushes, "the host's car is bumped");
            Assert.Less(pushes[0].x, 0f, "away from the guest's car");
        }

        [UnityTest]
        public IEnumerator AGuestRunningIntoOneSideOfTheHostsTailTurnsTheHostsCarAway()
        {
            byte guest = HostWithAGuest(TestPort + 18);
            yield return null;
            yield return null;

            var session = _screen.Session;
            var car = _screen.Car;
            var pushes = new List<Vector3>();
            car.Pushed += pushes.Add;
            float heading = car.State.Heading;
            var forward = new Vector3(Mathf.Sin(heading), 0f, Mathf.Cos(heading));
            var right = new Vector3(forward.z, 0f, -forward.x);
            var at = car.BodyPosition;

            GuestReports(session, guest, 1, at + forward * 30f, heading: heading);
            yield return null;
            yield return null;
            Assert.IsEmpty(pushes, "a car 30 m away is no bump");

            // Coming up behind at 8 m/s, half a car to the right, so its nose catches the right of the tail ahead.
            GuestReports(session, guest, 2, at - forward * 3.2f + right * 0.7f, forward * 8f, heading);
            float deadline = Time.realtimeSinceStartup + 3f;
            while (pushes.Count == 0 && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.IsNotEmpty(pushes, "the host's car is bumped");
            Assert.Greater(Vector3.Dot(pushes[0], forward), 0f, "on up the road");
            yield return new WaitForSeconds(0.5f);
            float turned = Mathf.DeltaAngle(heading * Mathf.Rad2Deg, car.State.Heading * Mathf.Rad2Deg);
            Assert.Less(turned, -5f, "and slewed left, away from the side it was hit on");
        }

        [UnityTest]
        public IEnumerator ABotRunningIntoTheHostsTailGivesUpItsSpeedToTheHostsCarAndTurnsIt()
        {
            _screen = TrackScreen.Create(new NoInput(), () => NetworkSession.StartHosting("Host", TestPort + 19));
            yield return null;
            yield return null;

            var session = _screen.Session;
            var settings = LobbySettings.Default;
            settings.BotFill = 2;
            session.ChangeSettings(settings);
            session.Command(LobbyCommand.Start);
            yield return new WaitForSeconds((HostRace.StartLeadMs + HostRace.CountdownMs) / 1000f + 0.2f);
            Assert.AreEqual(RacePhase.Racing, session.Race.Phase);

            var host = _screen.Car;
            var bot = GameObject.Find($"Bot {session.Players.Single(p => p.IsBot).Name}").GetComponent<CarController>();
            var pushes = new List<Vector3>();
            host.Pushed += pushes.Add;
            float heading = host.State.Heading;
            var forward = new Vector3(Mathf.Sin(heading), 0f, Mathf.Cos(heading));
            var right = new Vector3(forward.z, 0f, -forward.x);
            var at = host.BodyPosition;

            // Coming up behind at 12 m/s, half a car to the right, so its nose catches the right of the tail ahead.
            bot.Place(at - forward * 3.2f + right * 0.7f, heading, forward * 12f);
            float deadline = Time.realtimeSinceStartup + 3f;
            while (pushes.Count == 0 && Time.realtimeSinceStartup < deadline)
            {
                yield return new WaitForFixedUpdate();
            }

            Assert.IsNotEmpty(pushes, "the host's car is bumped");
            yield return new WaitForFixedUpdate();
            Assert.Greater(host.ForwardSpeed, 6f, "the host's car is shoved on up the road");
            Assert.Less(bot.ForwardSpeed, 6f, "by the bot, which gave up its speed to do it");
            yield return new WaitForSeconds(0.5f);
            float turned = Mathf.DeltaAngle(heading * Mathf.Rad2Deg, host.State.Heading * Mathf.Rad2Deg);
            Assert.Less(turned, -5f, "and slewed left, away from the side it was hit on");
        }

        [UnityTest]
        public IEnumerator ABotTakesOverTheCarOfAGuestWhoLeavesMidRaceFromWhereItWas()
        {
            byte guest = HostWithAGuest(TestPort + 14);
            yield return null;
            yield return null;

            var session = _screen.Session;
            var cars = _screen.GetComponent<NetworkedCars>();
            var bots = _screen.GetComponent<BotCars>();
            Assert.IsTrue(((HostRace)session.Race).Start(laps: 1));
            yield return null;
            yield return null;

            // Well past the grid, where a bot that started the event would line up instead.
            var seenAt = OnTheRoad(40f);
            GuestReports(session, guest, 1, seenAt);
            yield return null;
            yield return null;
            var remote = cars.RemoteCars.Single();
            Assert.IsTrue(remote.HasState);

            session.HostSide.OnDisconnected(GuestConnection);
            yield return null;
            yield return null;

            Assert.IsTrue(session.HostSide.IsBot(guest));
            Assert.IsTrue(bots.TryGetPosition(guest, out var botAt), "a bot drives the car");
            Assert.That(FlatDistance(botAt, seenAt), Is.LessThan(0.5f), "from where the guest's car was seen");
            Assert.IsEmpty(cars.RemoteCars);
            Assert.IsTrue(remote == null, "the bot replaces the guest's remote car");
        }

        [UnityTest]
        public IEnumerator AGuestWhoGoesQuietIsReplacedByABotUntilTheyAreBack()
        {
            byte guest = HostWithAGuest(TestPort + 15);
            yield return null;
            yield return null;

            var session = _screen.Session;
            var cars = _screen.GetComponent<NetworkedCars>();
            var bots = _screen.GetComponent<BotCars>();
            Assert.IsTrue(((HostRace)session.Race).Start(laps: 1));
            yield return null;
            yield return null;
            GuestReports(session, guest, 1, OnTheRoad(40f));
            yield return null;
            yield return null;
            var remote = cars.RemoteCars.Single();

            // The host's clock is real time, so wait for it.
            float deadline = Time.realtimeSinceStartup + HostSession.AwayAfterMs / 1000f + 5f;
            while (!session.HostSide.IsBot(guest) && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Assert.IsTrue(session.HostSide.IsBot(guest), "the host gives up on a silent guest");
            yield return null;
            yield return null;
            Assert.IsTrue(bots.TryGetPosition(guest, out _), "a bot drives the car");
            Assert.IsEmpty(cars.RemoteCars);
            Assert.IsTrue(remote == null, "the bot replaces the guest's remote car");

            // Anything from the guest is a sign of life.
            GuestReports(session, guest, 2, OnTheRoad(40f));
            Assert.IsFalse(session.HostSide.IsBot(guest));
            Assert.IsFalse(bots.TryGetPosition(guest, out _), "the bot gives the car back");
            yield return null;
            yield return null;

            var back = cars.RemoteCars.Single();
            Assert.AreEqual(guest, back.PlayerId);
            Assert.IsFalse(back.HasState, "the host ignores the guest's reports until it echoes where its car was handed back");

            // As the phone does on taking the car back, which lets its reports through.
            session.HostSide.OnMessage(GuestConnection, new ControlReturnedMessage { PlayerId = guest });
            GuestReports(session, guest, 3, OnTheRoad(60f));
            Assert.IsTrue(back.HasState);
        }

        /// <summary>
        /// Hosts, and lets in a guest that has no phone behind it (see <see cref="GuestConnection"/>). Both cars appear
        /// in the next frame.
        /// </summary>
        private byte HostWithAGuest(ushort port)
        {
            _screen = TrackScreen.Create(new NoInput(), () => NetworkSession.StartHosting("Host", port));
            var session = _screen.Session;
            session.HostSide.OnMessage(GuestConnection, new JoinRequestMessage
            {
                ProtocolVersion = DiscoveryConstants.ProtocolVersion,
                PlayerName = "Guest",
            });

            Assert.AreEqual(2, session.Players.Count, "the guest is let in");
            return session.Players.Single(p => !p.IsHost).PlayerId;
        }

        /// <summary>The guest's phone reports its car, as it does 30 times a second.</summary>
        private static void GuestReports(
            NetworkSession session,
            byte guest,
            uint sequence,
            Vector3 position,
            Vector3 velocity = default,
            float heading = 0f)
        {
            session.HostSide.OnMessage(GuestConnection, new CarStateMessage
            {
                PlayerId = guest,
                Sequence = sequence,
                SentAtMs = NetworkSession.NowMs,
                Position = position.ToCore(),
                Velocity = velocity.ToCore(),
                HeadingRadians = heading,
            });
        }

        /// <summary>Where a car sits on the track's centre line, <paramref name="distance"/> m past the start line.</summary>
        private Vector3 OnTheRoad(float distance)
        {
            var centre = _screen.Track.Spline.SampleAtDistance(distance).Position.ToUnity();
            return centre + Vector3.up * (CarController.SphereRadius + 0.1f);
        }

        /// <summary>
        /// The first chunk of buildings in the city called <paramref name="name"/>, drawn only while it shows.
        /// </summary>
        private static Renderer CityBuildings(string name) =>
            GameObject.Find("City " + name).transform.Find("City buildings 0").GetComponent<Renderer>();

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            return Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
        }

        /// <summary>The lobby's layer, once the overlay has drawn it.</summary>
        private VisualElement Lobby()
        {
            var layer = _screen.transform.Find("Session");
            return layer != null ? layer.GetComponent<UiRoot>().Safe : null;
        }

        /// <summary>
        /// Opens each of the lobby's tabs in turn and checks that it shows only its own text, with the
        /// <paramref name="action"/> button on screen under it and every button at its full height rather than squashed
        /// to fit the panel.
        /// </summary>
        private IEnumerator CheckLobbyTabs(string action, params (string Tab, string Only)[] tabs)
        {
            for (int frame = 0; frame < 60 && FindButton(Lobby(), "Rules") == null; frame++)
            {
                yield return null;
            }

            var lobby = Lobby();
            Assert.IsNotNull(FindButton(lobby, "Rules"), "the lobby should have tabs");
            foreach (var (tab, only) in tabs)
            {
                Press(FindButton(lobby, tab));

                // Rebuilt on the next update, and laid out on the panel's update after that.
                yield return null;
                yield return null;

                var texts = lobby.Query<TextElement>().ToList();
                foreach (var (otherTab, otherOnly) in tabs)
                {
                    bool shown = texts.Any(text => text.text.StartsWith(otherOnly, System.StringComparison.Ordinal));
                    Assert.AreEqual(otherTab == tab, shown, $"\"{otherOnly}\" on the {tab} tab");
                }

                var button = FindButton(lobby, action);
                Assert.IsNotNull(button, $"{action} should be under the {tab} tab");
                float bottom = lobby.worldBound.yMax + 2f;
                Assert.That(button.worldBound.yMax, Is.LessThanOrEqualTo(bottom), $"{action} on screen on the {tab} tab");

                // Within the pixel or so that snapping to the test screen's pixels moves an edge, not squashed to fit.
                foreach (var each in lobby.Query<Button>().ToList())
                {
                    string where = $"\"{each.text}\" on the {tab} tab";
                    Assert.That(each.layout.height, Is.EqualTo(UiKit.ButtonHeight).Within(2f), where);
                }
            }
        }

        /// <summary>The button reading <paramref name="text"/> under <paramref name="root"/>, or null.</summary>
        private static Button FindButton(VisualElement root, string text) =>
            root?.Query<Button>().ToList().FirstOrDefault(button => button.text == text);

        /// <summary>Presses <paramref name="button"/> as a tap would.</summary>
        private static void Press(Button button)
        {
            using (var submit = NavigationSubmitEvent.GetPooled())
            {
                submit.target = button;
                button.SendEvent(submit);
            }
        }

        /// <summary>A car colour nobody in the session has, to change to.</summary>
        private static byte FreeColour(NetworkSession session)
        {
            var colours = Enumerable.Range(0, LobbyRoster.ColourCount);
            return (byte)colours.First(colour => session.Players.All(p => p.ColourIndex != colour));
        }

        private sealed class FullThrottle : ICarInputSource
        {
            public CarInput Read() => new CarInput(0f, 1f);
        }
    }
}
