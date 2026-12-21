using System.Collections.Generic;
using System.Linq;
using CarRacer.Core.Arena;
using CarRacer.Core.Net;
using CarRacer.Core.Numerics;
using CarRacer.Core.Race;
using CarRacer.Core.Session;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class TagTests
    {
        private const ushort Version = 41;

        private long _now = 10_000;
        private double _draw;
        private readonly HostLink _link = new HostLink();
        private readonly HostSession _host;
        private readonly HostRace _race;
        private readonly GuestSession _guest;
        private readonly GuestRace _guestRace;
        private readonly Dictionary<byte, Vec3> _cars = new Dictionary<byte, Vec3>();

        public TagTests()
        {
            _host = new HostSession(_link, "Host", Version, () => _now);
            _race = new HostRace(_host, new[] { 4 }, () => _now, id => 0f, _cars.TryGetValue, () => _draw);
            _guest = _link.Join(_host, "Guest", Version, () => _now);
            _guestRace = new GuestRace(_guest, () => _now);
        }

        private byte HostId => _host.HostPlayerId;
        private byte GuestId => _guest.PlayerId;

        private byte Runner => _race.ItId == HostId ? GuestId : HostId;

        /// <summary>
        /// Starts a Tag event, or one of <paramref name="mode"/>, and runs the clock to GO, or to
        /// <paramref name="afterGoMs"/> after it.
        /// </summary>
        private void Start(long afterGoMs = 0, GameMode mode = GameMode.Tag)
        {
            Assert.True(_race.Start(1, mode));
            _now += HostRace.StartLeadMs + HostRace.CountdownMs + afterGoMs;
            Tick();
            Assert.Equal(RacePhase.Racing, _race.Phase);
        }

        private void Tick()
        {
            _race.Tick();
            _guestRace.Tick();
        }

        /// <summary>Where the host sees the two cars: a few metres apart, as cars that just touched are.</summary>
        private void Together()
        {
            _cars[HostId] = new Vec3(0f, 0f, 0f);
            _cars[GuestId] = new Vec3(3f, 0f, 0f);
        }

        /// <summary>The guest's car bumps the host's: its phone tells the host, as it does of every bump.</summary>
        private void GuestBumpsHost() => _guest.SendToHost(new HitMessage { AttackerId = GuestId, TargetId = HostId }, reliable: true);

        [Fact]
        public void OnlyATouchWithItCloseByOnceItIsFreeTags()
        {
            var tags = new TagTracker(new[] { 1, 2, 3 }, firstIt: 1);
            Assert.False(tags.Touch(2, 3, 5_000, 1f), "neither is It");
            Assert.False(tags.Touch(1, 1, 5_000, 0f));
            Assert.False(tags.Touch(1, 7, 5_000, 1f), "not in the event");
            Assert.False(tags.Touch(1, 2, 5_000, TagRules.Reach + 0.1f), "too far apart where the host sees them");
            Assert.False(tags.Touch(1, 2, TagRules.StartHoldMs - 1, 1f), "still held at the start");
            Assert.Equal(1, tags.ItId);

            Assert.True(tags.Touch(2, 1, TagRules.StartHoldMs, TagRules.Reach), "either car of the touch may report it");
            Assert.Equal(2, tags.ItId);
            Assert.Equal(TagRules.StartHoldMs + TagRules.CooldownMs, tags.CanTagFromMs);
            Assert.False(tags.Touch(2, 1, TagRules.StartHoldMs + TagRules.CooldownMs - 1, 1f), "no tag back in the cooldown");
            Assert.False(tags.Touch(2, 3, TagRules.StartHoldMs + TagRules.CooldownMs - 1, 1f), "nor anyone else");
            Assert.True(tags.Touch(3, 2, TagRules.StartHoldMs + TagRules.CooldownMs, 1f));
            Assert.Equal(3, tags.ItId);
            Assert.False(tags.Touch(3, 1, TagRules.TimeLimitMs, 1f), "time is up");
        }

        [Fact]
        public void TimeAsItCountsFromTheReleaseAndTheLeastWinsWithTiesInJoinOrder()
        {
            var tags = new TagTracker(new[] { 5, 3, 9 }, firstIt: 3);
            Assert.Equal(0, tags.ItMs(3, TagRules.StartHoldMs));
            Assert.True(tags.Touch(3, 9, 5_000, 1f));
            Assert.Equal(2_000, tags.ItMs(3, 6_000));
            Assert.Equal(1_000, tags.ItMs(9, 6_000));
            Assert.True(tags.Touch(5, 9, 7_000, 1f));

            var placings = tags.Placings(10_000);
            Assert.Equal(new[] { 3, 9, 5 }, placings.Select(p => p.PlayerId));
            Assert.Equal(new long[] { 2_000, 2_000, 3_000 }, placings.Select(p => p.ItMs));
            Assert.Equal(new[] { 1, 2, 3 }, placings.Select(p => p.Position));
        }

        [Theory]
        [InlineData(0.0, 0)]
        [InlineData(0.99, 1)]
        public void TheDrawnItStartsOnPoleAndEveryPhoneKnowsAtTheCountdown(double draw, int drawn)
        {
            _draw = draw;
            Assert.True(_race.Start(1, GameMode.Tag));
            byte it = new[] { HostId, GuestId }.OrderBy(id => id).ElementAt(drawn);
            Assert.Equal(it, _race.ItId);
            Assert.Equal(0, _race.GridSlotOf(it));
            Assert.Equal(RacePhase.Countdown, _guestRace.Phase);
            Assert.Equal(it, _guestRace.ItId);
            Assert.Equal(_race.StartAtLocalMs + TagRules.StartHoldMs, _race.ItCanTagFromLocalMs);
            Assert.Equal(_race.ItCanTagFromLocalMs, _guestRace.ItCanTagFromLocalMs);
        }

        [Fact]
        public void ATouchWithItTagsOnlyWhereTheHostSeesTheCarsAndEveryoneHears()
        {
            Start(afterGoMs: TagRules.StartHoldMs + 1_000);
            byte it = _race.ItId;
            byte runner = Runner;

            GuestBumpsHost();
            Assert.Equal(it, _race.ItId);

            Together();
            GuestBumpsHost();
            Assert.Equal(runner, _race.ItId);
            Assert.Equal(runner, _guestRace.ItId);
            Assert.Equal(_now + TagRules.CooldownMs, _race.ItCanTagFromLocalMs);
            Assert.Equal(_now + TagRules.CooldownMs, _guestRace.ItCanTagFromLocalMs);

            var tagged = Assert.Single(_link.Sent.OfType<TaggedMessage>());
            Assert.Equal(it, tagged.TaggerId);
            Assert.Equal(runner, tagged.ItId);
            Assert.Equal(runner, _guestRace.Standings.Order[0].PlayerId);
            Assert.Equal(1_000, _guestRace.Standings.Order.Single(e => e.PlayerId == it).ItMs);
        }

        [Fact]
        public void TheSameTouchReportedByBothPhonesTagsOnceAndItCanTagBackAfterTheCooldown()
        {
            Start(afterGoMs: TagRules.StartHoldMs + 1_000);
            Together();
            byte it = _race.ItId;
            GuestBumpsHost();
            _race.ReportOwnTouch(GuestId);
            Assert.NotEqual(it, _race.ItId);
            Assert.Single(_link.Sent.OfType<TaggedMessage>());

            _now += TagRules.CooldownMs;
            _race.ReportOwnTouch(GuestId);
            Assert.Equal(it, _race.ItId);
            Assert.Equal(it, _guestRace.ItId);
        }

        [Fact]
        public void ItCannotTagWhileHeldAtTheStart()
        {
            Start(afterGoMs: TagRules.StartHoldMs - 1);
            Together();
            byte it = _race.ItId;
            GuestBumpsHost();
            Assert.Equal(it, _race.ItId);
            _now++;
            GuestBumpsHost();
            Assert.NotEqual(it, _race.ItId);
        }

        [Fact]
        public void ATagJustAsItIsLetGoStillStartsTheCooldownOnEveryPhone()
        {
            Start(afterGoMs: TagRules.StartHoldMs);
            Together();
            GuestBumpsHost();
            Assert.Single(_link.Sent.OfType<TaggedMessage>());
            foreach (IRaceView race in new IRaceView[] { _race, _guestRace })
            {
                Assert.Equal(_now + TagRules.CooldownMs, race.ItCanTagFromLocalMs);
            }
        }

        [Fact]
        public void EveryPhoneHoldsItAtTheStartGivesItTheSpeedEdgeAndKnowsWhenItCanTag()
        {
            Start();
            byte it = _race.ItId;
            byte runner = Runner;
            foreach (IRaceView race in new IRaceView[] { _race, _guestRace })
            {
                Assert.True(EventCars.HeldAtStart(race, it, _now + TagRules.StartHoldMs - 1));
                Assert.False(EventCars.HeldAtStart(race, it, _now + TagRules.StartHoldMs));
                Assert.False(EventCars.HeldAtStart(race, runner, _now));
                Assert.Equal(TagRules.ItSpeedFactor, EventCars.SpeedEdge(race, it));
                Assert.Equal(1f, EventCars.SpeedEdge(race, runner));
            }

            foreach (IRaceView race in new IRaceView[] { _race, _guestRace })
            {
                Assert.Equal(_now + TagRules.StartHoldMs, race.ItCanTagFromLocalMs);
            }

            _now += TagRules.StartHoldMs + 500;
            Together();
            GuestBumpsHost();
            Tick();
            foreach (IRaceView race in new IRaceView[] { _race, _guestRace })
            {
                Assert.Equal(TagRules.ItSpeedFactor, EventCars.SpeedEdge(race, runner));
                Assert.Equal(1f, EventCars.SpeedEdge(race, it));
                Assert.False(EventCars.HeldAtStart(race, runner, _now), "only at the start");
                Assert.Equal(_now + TagRules.CooldownMs, race.ItCanTagFromLocalMs);
            }
        }

        [Fact]
        public void AGuestCannotReportATouchForAnotherPlayer()
        {
            Start(afterGoMs: TagRules.StartHoldMs + 1_000);
            Together();
            byte it = _race.ItId;
            _host.OnMessage(GuestLink.Connection, new HitMessage { AttackerId = HostId, TargetId = GuestId });
            Assert.Equal(it, _race.ItId);
        }

        [Fact]
        public void ABotsTouchTagsButOnlyATouchWithIt()
        {
            _host.BotFill = 3;
            _draw = 0.99;
            Start(afterGoMs: TagRules.StartHoldMs + 1_000);
            byte bot = _host.Roster.Players.Single(p => p.IsBot).PlayerId;
            Assert.Equal(bot, _race.ItId);
            Together();
            _cars[bot] = new Vec3(1f, 0f, 2f);

            _race.ReportOwnTouch(GuestId);
            _race.ReportBotTouch(GuestId, bot);
            Assert.Equal(bot, _race.ItId);

            _race.ReportBotTouch(bot, GuestId);
            Assert.Equal(GuestId, _race.ItId);
            Assert.Equal(GuestId, _guestRace.ItId);
        }

        [Fact]
        public void TheLeastTimeAsItWinsWhenTheTimeRunsOut()
        {
            Start(afterGoMs: TagRules.StartHoldMs + 10_000);
            Together();
            byte first = _race.ItId;
            byte second = Runner;
            GuestBumpsHost();

            // A bump that comes in as time runs out, before the tick that ends the event, is no tag.
            _now += TagRules.TimeLimitMs;
            GuestBumpsHost();
            Assert.Equal(second, _race.ItId);
            Tick();
            Assert.Equal(RacePhase.Results, _guestRace.Phase);
            var results = _guestRace.Results.Results;
            Assert.Equal(new[] { first, second }, results.Select(r => r.PlayerId));
            Assert.Equal(10_000, results[0].RaceTimeMs);
            Assert.Equal(TagRules.TimeLimitMs - TagRules.StartHoldMs - 10_000, results[1].RaceTimeMs);

            // Touches after the whistle don't count, and It goes with the event.
            _now += TagRules.CooldownMs;
            GuestBumpsHost();
            Assert.Equal(second, _race.ItId);
            Assert.True(_race.ReturnToLobby());
            Assert.Null(_race.Tags);
            Assert.Equal(HostSession.NoPlayer, _race.ItId);
            Assert.Equal(HostSession.NoPlayer, _guestRace.ItId);
        }

        [Fact]
        public void TouchesOutsideTagAreIgnored()
        {
            Assert.True(_race.Start(1, GameMode.Monster));
            _now += HostRace.StartLeadMs + HostRace.CountdownMs + TagRules.StartHoldMs;
            Tick();
            Together();
            GuestBumpsHost();
            _race.ReportOwnTouch(GuestId);
            Assert.Null(_race.Tags);
            Assert.Equal(HostSession.NoPlayer, _race.ItId);
            Assert.Equal(HostSession.NoPlayer, _guestRace.ItId);
            Assert.Empty(_link.Sent.OfType<TaggedMessage>());
        }

        [Theory]
        [InlineData(0, 1, TagRules.LoneBotFill)]
        [InlineData(0, 2, 0)]
        [InlineData(4, 1, 4)]
        [InlineData(6, 3, 6)]
        public void BotsFillAGridTooSmallForTag(int fill, int players, int expected)
        {
            Assert.Equal(expected, TagRules.BotFill(fill, players));
        }

        [Fact]
        public void TagIsPlayedInTheCityTheLobbyChoseOnEveryPhone()
        {
            var settings = _host.Settings;
            settings.City = 2;
            Assert.True(_host.ChangeSettings(settings));
            Start();
            Assert.Equal(2, _race.City);
            Assert.Equal(2, _guestRace.City);
        }

        [Fact]
        public void ARaceIsInNoCityWhateverTheLobbyChoseForTag()
        {
            var settings = _host.Settings;
            settings.City = 2;
            Assert.True(_host.ChangeSettings(settings));
            Assert.True(_race.Start(1, GameMode.Race));
            _now += HostRace.StartLeadMs;
            Tick();
            Assert.Equal(0, _race.City);
            Assert.Equal(0, _guestRace.City);
        }

        [Fact]
        public void AHostAloneGetsBotsToPlayTagWith()
        {
            var host = new HostSession(new RecordingTransport(), "Host", Version, () => _now);
            var race = new HostRace(host, new[] { 4 }, () => _now, id => 0f);
            Assert.True(race.Start(1, GameMode.Tag));
            Assert.Equal(TagRules.LoneBotFill, host.Roster.Count);
            Assert.Equal(TagRules.TimeLimitMs, EventClock.TimeLimitMs(GameMode.Tag));
        }

        [Fact]
        public void InReverseTagTheMostTimeAsItWins()
        {
            var tags = new TagTracker(new[] { 5, 3, 9 }, firstIt: 3, mostWins: true);
            Assert.True(tags.Touch(3, 9, 5_000, 1f));
            Assert.True(tags.Touch(5, 9, 8_000, 1f));

            var placings = tags.Placings(9_000);
            Assert.Equal(new[] { 9, 3, 5 }, placings.Select(p => p.PlayerId));
            Assert.Equal(new long[] { 3_000, 2_000, 1_000 }, placings.Select(p => p.ItMs));
            Assert.Equal(new[] { 1, 2, 3 }, placings.Select(p => p.Position));

            var tied = new TagTracker(new[] { 5, 3, 9 }, firstIt: 9, mostWins: true).Placings(TagRules.StartHoldMs);
            Assert.Equal(new[] { 5, 3, 9 }, tied.Select(p => p.PlayerId));
        }

        [Fact]
        public void EveryPhoneHoldsTheChasersInReverseTagAndSlowsIt()
        {
            Start(mode: GameMode.ReverseTag);
            byte it = _race.ItId;
            byte chaser = Runner;
            foreach (IRaceView race in new IRaceView[] { _race, _guestRace })
            {
                Assert.Equal(GameMode.ReverseTag, race.Mode);
                Assert.Equal(it, race.ItId);
                Assert.True(EventCars.InCity(race.Mode, race.Phase));
                Assert.Equal(it, EventCars.MarkedIt(race));
                Assert.False(EventCars.HeldAtStart(race, it, _now));
                Assert.True(EventCars.HeldAtStart(race, chaser, _now + TagRules.StartHoldMs - 1));
                Assert.False(EventCars.HeldAtStart(race, chaser, _now + TagRules.StartHoldMs));
                Assert.Equal(TagRules.ReverseItSpeedFactor, EventCars.SpeedEdge(race, it));
                Assert.Equal(1f, EventCars.SpeedEdge(race, chaser));
            }
        }

        [Fact]
        public void InReverseTagAChaserTakesItAndTheMostTimeAsItWins()
        {
            Start(afterGoMs: TagRules.StartHoldMs + 10_000, mode: GameMode.ReverseTag);
            Together();
            byte first = _race.ItId;
            byte second = Runner;
            GuestBumpsHost();
            Assert.Equal(second, _race.ItId);
            Assert.Equal(second, _guestRace.ItId);
            Assert.Equal(first, Assert.Single(_link.Sent.OfType<TaggedMessage>()).TaggerId);

            _now += TagRules.CooldownMs - 1;
            GuestBumpsHost();
            Assert.Equal(second, _race.ItId);

            _now = _race.StartAtLocalMs + TagRules.TimeLimitMs;
            Tick();
            Assert.Equal(RacePhase.Results, _guestRace.Phase);
            var results = _guestRace.Results.Results;
            Assert.Equal(new[] { second, first }, results.Select(r => r.PlayerId));
            Assert.Equal(TagRules.TimeLimitMs - TagRules.StartHoldMs - 10_000, results[0].RaceTimeMs);
            Assert.Equal(10_000, results[1].RaceTimeMs);
        }

        [Fact]
        public void AHostAloneGetsBotsToPlayReverseTagWith()
        {
            var host = new HostSession(new RecordingTransport(), "Host", Version, () => _now);
            var race = new HostRace(host, new[] { 4 }, () => _now, id => 0f);
            Assert.True(race.Start(1, GameMode.ReverseTag));
            Assert.Equal(TagRules.LoneBotFill, host.Roster.Count);
            Assert.Equal(TagRules.TimeLimitMs, EventClock.TimeLimitMs(GameMode.ReverseTag));
        }

        [Fact]
        public void ReverseTagIsPlayedInTheCityTheLobbyChose()
        {
            var settings = _host.Settings;
            settings.City = 1;
            settings.Mode = GameMode.ReverseTag;
            Assert.True(_host.ChangeSettings(settings));
            Assert.Equal(GameMode.ReverseTag, _host.Settings.Mode);
            Start(mode: GameMode.ReverseTag);
            Assert.Equal(1, _race.City);
            Assert.Equal(1, _guestRace.City);
        }

        [Fact]
        public void TagMessagesAndTimeAsItTravelOnTheWire()
        {
            var tagged = Assert.IsType<TaggedMessage>(MessageCodec.Decode(MessageCodec.Encode(new TaggedMessage { ItId = 2, TaggerId = 4, AtHostMs = 123_456_789 })));
            Assert.Equal(2, tagged.ItId);
            Assert.Equal(4, tagged.TaggerId);
            Assert.Equal(123_456_789, tagged.AtHostMs);

            Assert.Equal(TagRules.TimeLimitMs / 100, StandingsEntry.ItTenths(TagRules.TimeLimitMs));
            Assert.Equal(0, StandingsEntry.ItTenths(-5));
            Assert.Equal(ushort.MaxValue, StandingsEntry.ItTenths(long.MaxValue));
            var standings = new StandingsMessage();
            standings.Order.Add(new StandingsEntry { PlayerId = 2, Points = StandingsEntry.ItTenths(42_399) });
            Assert.Equal(42_300, Assert.IsType<StandingsMessage>(MessageCodec.Decode(MessageCodec.Encode(standings))).Order[0].ItMs);
        }
    }
}
