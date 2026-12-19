using System;
using System.Collections.Generic;
using System.Linq;
using CarRacer.Core.Driving;
using CarRacer.Core.Items;
using CarRacer.Core.Net;
using CarRacer.Core.Numerics;
using CarRacer.Core.Physics;
using CarRacer.Core.Session;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class BumpMonitorTests
    {
        private readonly BumpMonitor _monitor = new BumpMonitor();
        private readonly List<Bump> _bumps = new List<Bump>();

        private void Step(Vec3 selfPos, Vec3 selfVel, long now, params OtherCar[] others) =>
            _monitor.Step(1, new CarBody(selfPos, selfVel, BumpMonitor.CarMass), others, now, _bumps);

        /// <summary>The bumps so far that the car feels, rather than leaning on a car it is still touching.</summary>
        private List<Bump> Felt => _bumps.Where(b => !b.Leaning).ToList();

        /// <summary>A physics step that sees car 2 close by but not touching (cars are 2.6 m long), so it misses the contact.</summary>
        private void StepJustMissing(long now) =>
            Step(Vec3.Zero, Vec3.Zero, now, new OtherCar(2, new Vec3(0f, 0f, 2.8f), Vec3.Zero));

        [Fact]
        public void TouchingAndApproachingBumps()
        {
            // Self drives at 10 m/s into a stationary car 1.8 m ahead (cars are 2.6 m long).
            Step(Vec3.Zero, new Vec3(0f, 0f, 10f), 1000, new OtherCar(2, new Vec3(0f, 0f, 1.8f), Vec3.Zero));

            var bump = Assert.Single(_bumps);
            Assert.Equal(2, bump.OtherCar.PlayerId);
            Assert.True(bump.Self.Impulse.Z < 0f, "pushed back");
            Assert.True(bump.Self.Impulse.Y > 0f, "with a small pop");
        }

        [Fact]
        public void TheFallbackCarriesTheOtherCarsEqualAndOppositePushAndItsTurn()
        {
            var other = new OtherCar(2, new Vec3(0.5f, 0f, 2.3f), new Vec3(1f, 0f, 0f), heading: 0.3f);
            Step(Vec3.Zero, new Vec3(0f, 0f, 10f), 1000, other);

            var bump = Assert.Single(_bumps);
            var hit = bump.Fallback;
            Assert.Equal(1, hit.AttackerId);
            Assert.Equal(2, hit.TargetId);
            Assert.False(hit.IsItemHit);
            Assert.Equal(1000, hit.SentAtMs);
            Assert.True(hit.Impulse.Flattened.ApproximatelyEquals(-bump.Self.Impulse.Flattened, 1e-4f));
            Assert.Equal(bump.Self.Impulse.Y, hit.Impulse.Y, 4);

            var theirs = BumpResolver.Resolve(
                other.Body, new CarBody(Vec3.Zero, new Vec3(0f, 0f, 10f), BumpMonitor.CarMass), new BumpSettings());
            Assert.NotEqual(0f, hit.Spin);
            Assert.Equal(theirs.Spin, hit.Spin, 5);
        }

        [Fact]
        public void TheOtherCarsHeadingShapesTheBump()
        {
            // 1.9 m to the right: clear of a car pointing the same way, but not of one turned across.
            Step(Vec3.Zero, new Vec3(3f, 0f, 0f), 1000, new OtherCar(2, new Vec3(1.9f, 0f, 0f), Vec3.Zero));
            Assert.Empty(_bumps);

            Step(Vec3.Zero, new Vec3(3f, 0f, 0f), 1000, new OtherCar(2, new Vec3(1.9f, 0f, 0f), Vec3.Zero, heading: MathF.PI / 2f));
            Assert.True(Assert.Single(_bumps).Self.Impulse.X < 0f);
        }

        [Theory]
        [InlineData(1f, 1f)]
        [InlineData(3f, 3f)]
        [InlineData(3f, 0.6f)]
        [InlineData(0.6f, 2.5f)]
        public void CarsPartAsFastWhateverTheyWeighAndTheLighterIsMovedMore(float selfMass, float otherMass)
        {
            // Head on through both middles, so the push turns neither car and all of it parts them.
            const float closing = 5f;
            var other = new OtherCar(2, new Vec3(0f, 0f, 1.8f), Vec3.Zero, mass: otherMass);
            var self = new CarBody(Vec3.Zero, new Vec3(0f, 0f, closing), selfMass);
            _monitor.Step(1, self, new[] { other }, 1000, _bumps);

            var bump = Assert.Single(_bumps);
            Assert.Equal(0f, bump.Self.Spin);
            float selfChange = bump.Self.Impulse.Flattened.Length / selfMass;
            float otherChange = bump.Fallback.Impulse.Flattened.Length / otherMass;
            var settings = new BumpSettings();
            Assert.Equal((1f + settings.Restitution) * closing * settings.Exaggeration, selfChange + otherChange, 3);
            Assert.Equal(otherMass / selfMass, selfChange / otherChange, 3);
        }

        [Fact]
        public void CarsApartOrSeparatingDoNotBump()
        {
            Step(Vec3.Zero, new Vec3(0f, 0f, 10f), 1000, new OtherCar(2, new Vec3(0f, 0f, 2.8f), Vec3.Zero));
            Assert.Empty(_bumps);

            // Overlapping but parting, they are only moved apart.
            Step(Vec3.Zero, new Vec3(0f, 0f, -10f), 1000, new OtherCar(2, new Vec3(0f, 0f, 1.5f), Vec3.Zero));
            var bump = Assert.Single(_bumps);
            Assert.True(bump.Leaning);
            Assert.Equal(default, bump.Self);
            Assert.True(bump.Separation.Z < 0f, "moved back out of the car ahead");
        }

        [Fact]
        public void OneContactIsOneBump()
        {
            var other = new OtherCar(2, new Vec3(0f, 0f, 1.8f), Vec3.Zero);
            Step(Vec3.Zero, new Vec3(0f, 0f, 10f), 1000, other);
            Step(Vec3.Zero, new Vec3(0f, 0f, 10f), 1020, other); // next physics step, still overlapping
            Assert.Single(Felt);
            var leaning = _bumps[1];
            Assert.True(leaning.Leaning);
            Assert.True(leaning.Self.Impulse.Z < 0f, "leans back on the car ahead");
            Assert.Equal(0f, leaning.Self.Impulse.Y);
            Assert.Null(leaning.Fallback);

            // Still touching just within the window of last touching, it goes on leaning...
            long touching = 1020 + HitDeduplicator.DefaultWindowMs - 1;
            Step(Vec3.Zero, new Vec3(0f, 0f, 10f), touching, other);
            Assert.Single(Felt);

            // ...and once they have been apart that long, the next touch is a new bump.
            Step(Vec3.Zero, new Vec3(0f, 0f, 10f), touching + HitDeduplicator.DefaultWindowMs, other);
            Assert.Equal(2, Felt.Count);
        }

        [Fact]
        public void TouchingWithoutClosingStartsNoContact()
        {
            var other = new OtherCar(2, new Vec3(0f, 0f, 1.8f), Vec3.Zero);
            Step(Vec3.Zero, Vec3.Zero, 1000, other);
            Assert.Empty(Felt);

            Step(Vec3.Zero, new Vec3(0f, 0f, 10f), 1020, other);
            Assert.Single(Felt);
        }

        [Fact]
        public void SeveralCarsCanBeHitAtOnce()
        {
            Step(Vec3.Zero, new Vec3(0f, 0f, 10f), 1000,
                new OtherCar(2, new Vec3(-0.6f, 0f, 1.7f), Vec3.Zero),
                new OtherCar(3, new Vec3(0.6f, 0f, 1.7f), Vec3.Zero));
            Assert.Equal(new byte[] { 2, 3 }, _bumps.Select(b => b.OtherCar.PlayerId));
        }

        [Fact]
        public void AFallbackHitIsIgnoredIfThisPhoneAlreadyHandledTheContact()
        {
            Step(Vec3.Zero, new Vec3(0f, 0f, 10f), 1000, new OtherCar(2, new Vec3(0f, 0f, 1.8f), Vec3.Zero));
            var fromOther = new HitMessage { AttackerId = 2, TargetId = 1, Impulse = new Vec3(0f, 1f, -5f) };
            Assert.False(_monitor.OnHit(fromOther, 1, 1040, out _));
        }

        [Fact]
        public void AFallbackHitAppliesWhenThisPhoneMissedTheContact()
        {
            StepJustMissing(1020);
            Assert.Empty(_bumps);
            var fromOther = new HitMessage { AttackerId = 2, TargetId = 1, Impulse = new Vec3(0f, 1f, -5f) };
            Assert.True(_monitor.OnHit(fromOther, 1, 1040, out var response));
            Assert.Equal(fromOther.Impulse, response.Impulse);

            // ...and then this phone's own late view of the same contact doesn't bump again.
            Step(Vec3.Zero, new Vec3(0f, 0f, 10f), 1060, new OtherCar(2, new Vec3(0f, 0f, 1.8f), Vec3.Zero));
            Assert.Empty(Felt);
        }

        [Theory]
        [InlineData(1f, 1f)]
        [InlineData(3f, 3f)]
        [InlineData(0.6f, 3f)]
        public void AFallbackHitIsClampedToTheHardestOneCanCarry(float selfMass, float otherMass)
        {
            var settings = new BumpSettings();
            float maxHorizontal = BumpMonitor.MaxFallbackPerMass / (1f / selfMass + 1f / otherMass);
            var forged = new HitMessage { AttackerId = 2, TargetId = 1, Impulse = new Vec3(3e4f, 1e4f, -4e4f), Spin = -900f };

            var near = new OtherCar(2, new Vec3(0f, 0f, 2.8f), Vec3.Zero, mass: otherMass);
            _monitor.Step(1, new CarBody(Vec3.Zero, Vec3.Zero, selfMass), new[] { near }, 1020, _bumps);
            Assert.True(_monitor.OnHit(forged, 1, 1040, out var response));
            Vec3 impulse = response.Impulse;
            Assert.Equal(maxHorizontal, impulse.Flattened.Length, 3);
            Assert.True(impulse.Flattened.Normalized.ApproximatelyEquals(forged.Impulse.Flattened.Normalized));
            Assert.Equal(maxHorizontal * settings.LiftFraction, impulse.Y, 4);
            Assert.Equal(-settings.MaxSpin, response.Spin);
        }

        [Fact]
        public void AnHonestFallbackHitIsNotClamped()
        {
            // Meeting at 16 m/s, a little off the middle of each car.
            var self = new CarBody(Vec3.Zero, new Vec3(0f, 0f, 8f));
            var other = new CarBody(new Vec3(0.9f, 0f, 2.4f), new Vec3(0f, 0f, -8f));
            var bump = BumpResolver.Resolve(self, other, new BumpSettings());
            var honest = new HitMessage { AttackerId = 2, TargetId = 1, Impulse = bump.Impulse, Spin = bump.Spin };

            StepJustMissing(1020);
            Assert.True(_monitor.OnHit(honest, 1, 1040, out var response));
            Assert.True(response.Impulse.ApproximatelyEquals(honest.Impulse));
            Assert.NotEqual(0f, response.Spin);
            Assert.Equal(honest.Spin, response.Spin);
        }

        [Fact]
        public void ANonFiniteHitIsDroppedWithoutUsingUpTheBump()
        {
            StepJustMissing(1020);
            var bad = new HitMessage { AttackerId = 2, TargetId = 1, Impulse = new Vec3(float.NaN, 0f, float.PositiveInfinity) };
            Assert.False(_monitor.OnHit(bad, 1, 1040, out _));
            var spinning = new HitMessage { AttackerId = 2, TargetId = 1, Impulse = new Vec3(0f, 1f, -5f), Spin = float.NaN };
            Assert.False(_monitor.OnHit(spinning, 1, 1045, out _));

            var good = new HitMessage { AttackerId = 2, TargetId = 1, Impulse = new Vec3(0f, 1f, -5f) };
            Assert.True(_monitor.OnHit(good, 1, 1050, out _));
        }

        [Fact]
        public void AFallbackHitFromACarThisPhoneDoesNotSeeNearbyIsDropped()
        {
            var far = new OtherCar(2, new Vec3(0f, 0f, BumpMonitor.FallbackReach + 0.5f), Vec3.Zero);
            var forged = new HitMessage { AttackerId = 2, TargetId = 1, Impulse = new Vec3(0f, 1e4f, -4e4f) };

            var unseen = new HitMessage { AttackerId = 3, TargetId = 1, Impulse = forged.Impulse };

            Step(Vec3.Zero, Vec3.Zero, 1000, far);
            Assert.False(_monitor.OnHit(forged, 1, 1000, out _));
            Assert.False(_monitor.OnHit(unseen, 1, 1000, out _));

            // Once car 2 is close, its next hit applies: the dropped one didn't use up the bump...
            StepJustMissing(1020);
            Assert.True(_monitor.OnHit(forged, 1, 1020, out _));

            // ...and once it has driven off again, it can't bump from there.
            Step(Vec3.Zero, Vec3.Zero, 1020 + BumpMonitor.FallbackCooldownMs, far);
            Assert.False(_monitor.OnHit(forged, 1, 1020 + BumpMonitor.FallbackCooldownMs, out _));
        }

        [Fact]
        public void ACarTakesOneFallbackHitFromAnotherPerCooldown()
        {
            var fromTwo = new HitMessage { AttackerId = 2, TargetId = 1, Impulse = new Vec3(0f, 1f, -5f) };
            var fromThree = new HitMessage { AttackerId = 3, TargetId = 1, Impulse = new Vec3(0f, 1f, 5f) };
            var three = new OtherCar(3, new Vec3(0f, 0f, -2.8f), Vec3.Zero);

            // A hit this phone had already seen for itself doesn't start the cooldown.
            Step(Vec3.Zero, new Vec3(0f, 0f, 10f), 1000, new OtherCar(2, new Vec3(0f, 0f, 1.8f), Vec3.Zero));
            Assert.False(_monitor.OnHit(fromTwo, 1, 1040, out _));
            const long apart = 1000 + HitDeduplicator.DefaultWindowMs;
            Step(Vec3.Zero, Vec3.Zero, apart, new OtherCar(2, new Vec3(0f, 0f, 2.8f), Vec3.Zero), three);
            Assert.True(_monitor.OnHit(fromTwo, 1, apart, out _));

            // Past the dedupe window but within the cooldown, car 2's next is dropped; car 3 has a cooldown of its own.
            const long later = apart + HitDeduplicator.DefaultWindowMs;
            Assert.False(_monitor.OnHit(fromTwo, 1, later, out _));
            Assert.True(_monitor.OnHit(fromThree, 1, later, out _));

            // The dropped one didn't open a dedupe window, so this phone's own view of that contact still applies.
            Step(Vec3.Zero, new Vec3(0f, 0f, 10f), later + 20, new OtherCar(2, new Vec3(0f, 0f, 1.8f), Vec3.Zero));
            Assert.Equal(2, Felt.Count);

            StepJustMissing(apart + BumpMonitor.FallbackCooldownMs - 1);
            Assert.False(_monitor.OnHit(fromTwo, 1, apart + BumpMonitor.FallbackCooldownMs - 1, out _));
            Assert.True(_monitor.OnHit(fromTwo, 1, apart + BumpMonitor.FallbackCooldownMs, out _));
        }

        [Fact]
        public void AModifiedPhoneSendingItsHardestBumpOverAndOverCannotBuildUpSpeedOrSpin()
        {
            // Car 2 keeps close and sends a bump straight ahead every dedupe window, at a car already at top speed with
            // the gas held (auto-accelerate), on the ground, where its handling can wear each push off.
            var tuning = new CarTuning();
            var settings = new BumpSettings();
            var state = new CarState { Velocity = new Vec3(0f, 0f, tuning.MaxSpeed) };
            var forged = new HitMessage { AttackerId = 2, TargetId = 1, Impulse = new Vec3(0f, 0f, 1e4f), Spin = 1e4f };
            float hardest = BumpMonitor.MaxFallbackPerMass * BumpMonitor.ReducedMass / BumpMonitor.CarMass;
            const long stepMs = 20;
            float fastest = 0f;
            float fastestTurn = 0f;
            int taken = 0;
            for (long now = 1000; now < 21_000; now += stepMs)
            {
                StepJustMissing(now);
                if (now % HitDeduplicator.DefaultWindowMs == 0 && _monitor.OnHit(forged, 1, now, out var response))
                {
                    state.Velocity += response.Impulse.Flattened / BumpMonitor.CarMass;
                    state.KnockYawRate += response.Spin;
                    taken++;
                }

                fastestTurn = Math.Max(fastestTurn, Math.Abs(state.KnockYawRate));
                state = CarModel.Step(state, new CarInput(0f, 1f), grounded: true, stepMs / 1000f, tuning);
                fastest = Math.Max(fastest, state.Velocity.Length);
            }

            Assert.True(taken > 1);
            Assert.True(fastest <= tuning.MaxSpeed + hardest + 1e-3f, $"reached {fastest} m/s");
            Assert.True(fastestTurn <= settings.MaxSpin * 1.01f, $"turned at {fastestTurn} rad/s");
        }

        [Fact]
        public void ItemHitsAlwaysApplyAndHitsForOthersNever()
        {
            Step(Vec3.Zero, new Vec3(0f, 0f, 10f), 1000, new OtherCar(0, new Vec3(0f, 0f, 1.8f), Vec3.Zero));
            Assert.True(_monitor.OnHit(new HitMessage { AttackerId = 0, TargetId = 1, Item = ItemKind.Missile }, 1, 1010, out _));
            Assert.False(_monitor.OnHit(new HitMessage { AttackerId = 0, TargetId = 3 }, 1, 5000, out _));
        }
    }

    public class HitRoutingTests
    {
        private readonly RecordingTransport _transport = new RecordingTransport();
        private readonly HostSession _host;

        public HitRoutingTests()
        {
            _host = new HostSession(_transport, "Host", 3, () => 0);
            _host.OnMessage(7, new JoinRequestMessage { ProtocolVersion = 3, PlayerName = "A" }); // player 1
            _host.OnMessage(9, new JoinRequestMessage { ProtocolVersion = 3, PlayerName = "B" }); // player 2
            _transport.Sent.Clear();
        }

        [Fact]
        public void AGuestsBumpOnAnotherGuestIsForwardedToThatGuestOnly()
        {
            var hit = new HitMessage { AttackerId = 1, TargetId = 2 };
            _host.OnMessage(7, hit);
            var sent = Assert.Single(_transport.Sent);
            Assert.Equal(9ul, sent.To);
            Assert.Same(hit, sent.Message);
            Assert.True(sent.Reliable);
        }

        [Fact]
        public void AGuestsBumpOnTheHostIsRaisedLocally()
        {
            HitMessage received = null;
            _host.HitReceived += h => received = h;
            _host.OnMessage(7, new HitMessage { AttackerId = 1, TargetId = 0 });
            Assert.NotNull(received);
            Assert.Empty(_transport.Sent);
        }

        [Fact]
        public void TheHostsOwnBumpGoesToTheTargetGuest()
        {
            _host.SendHit(new HitMessage { AttackerId = 0, TargetId = 1 });
            Assert.Equal(7ul, Assert.Single(_transport.Sent).To);
        }

        [Fact]
        public void GuestsCannotForgeHits()
        {
            _host.OnMessage(7, new HitMessage { AttackerId = 2, TargetId = 0 }); // pretending to be player 2
            _host.OnMessage(7, new HitMessage { AttackerId = 1, TargetId = 2, Item = ItemKind.Missile }); // items come from the host
            _host.OnMessage(42, new HitMessage { AttackerId = 1, TargetId = 2 }); // not joined
            Assert.Empty(_transport.Sent);
        }

        [Fact]
        public void AGuestRaisesOnlyHitsAddressedToIt()
        {
            var link = new RecordingTransport();
            var guest = new GuestSession(link, "A", 3, () => 0);
            guest.OnMessage(new JoinReplyMessage { Result = JoinResult.Accepted, PlayerId = 1 });
            var received = new List<byte>();
            guest.HitReceived += h => received.Add(h.TargetId);

            guest.OnMessage(new HitMessage { AttackerId = 2, TargetId = 1 });
            guest.OnMessage(new HitMessage { AttackerId = 2, TargetId = 3 });
            Assert.Equal(new byte[] { 1 }, received);
        }
    }
}
