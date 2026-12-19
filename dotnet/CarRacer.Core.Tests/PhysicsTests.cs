using System;
using CarRacer.Core.Net;
using CarRacer.Core.Numerics;
using CarRacer.Core.Physics;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class PhysicsTests
    {
        private static readonly BumpSettings Settings = new BumpSettings();

        [Fact]
        public void BumpSeverityRunsFromTheGentlestToTheHardestBump()
        {
            Assert.Equal(0f, Settings.Severity(0f));
            Assert.Equal(0f, Settings.Severity(Settings.MinImpulsePerMass));
            Assert.Equal(0.5f, Settings.Severity((Settings.MinImpulsePerMass + Settings.MaxImpulsePerMass) / 2f), 4);
            Assert.Equal(1f, Settings.Severity(Settings.MaxImpulsePerMass));
            Assert.Equal(1f, Settings.Severity(Settings.MaxImpulsePerMass * 2f));
        }

        [Fact]
        public void AnEmptyBumpRangeMakesEveryBumpTheHardest()
        {
            var flat = new BumpSettings { MinImpulsePerMass = 5f, MaxImpulsePerMass = 5f };
            Assert.Equal(1f, flat.Severity(0f));
            Assert.Equal(1f, flat.Severity(5f));
        }

        [Fact]
        public void HeadOnBumpPushesBothCarsApartEquallyWithoutTurningThem()
        {
            var a = new CarBody(new Vec3(0f, 0f, 0f), new Vec3(0f, 0f, 10f));
            var b = new CarBody(new Vec3(0f, 0f, 1.9f), new Vec3(0f, 0f, -10f));

            var onA = BumpResolver.Resolve(a, b, Settings);
            var onB = BumpResolver.Resolve(b, a, Settings);

            Assert.True(onA.Impulse.Z < 0f, "A is pushed back");
            Assert.True(onB.Impulse.Z > 0f, "B is pushed back");
            Assert.True(onA.Impulse.Flattened.ApproximatelyEquals(-onB.Impulse.Flattened));
            Assert.Equal(onA.Impulse.Y, onB.Impulse.Y, 5);
            Assert.True(onA.Impulse.Y > 0f, "bumps pop cars slightly upward");
            Assert.Equal(0f, onA.Spin, 5);
            Assert.Equal(0f, onB.Spin, 5);
        }

        [Theory]
        [InlineData(0f, 0f, 5f, 3f, 0.5f, 1f, -2f, 1f, 1f, 2f, 0f, 0.3f)]
        [InlineData(1f, 0f, 2f, -8f, 0f, 1.5f, 3f, 0.2f, 1f, 1f, 1.2f, -0.4f)]
        [InlineData(-3f, 1f, 2f, 4f, -1.5f, -0.2f, -1f, 0f, 2f, 1f, 1.6f, 1.2f)]
        [InlineData(0f, 0f, 4f, 1f, 1.6f, 1.2f, -3f, -1f, 1f, 1f, 0.7f, 2.5f)]
        public void BothCarsAgreeOnABump(
            float ax, float az, float avz, float avx, float bx, float bz, float bvx, float bvz, float massA, float massB,
            float headingA, float headingB)
        {
            var a = new CarBody(new Vec3(ax, 0f, az), new Vec3(avx, 0f, avz), massA, headingA);
            var b = new CarBody(new Vec3(bx, 0f, bz), new Vec3(bvx, 0f, bvz), massB, headingB);

            var onA = BumpResolver.Resolve(a, b, Settings);
            var onB = BumpResolver.Resolve(b, a, Settings);

            Assert.NotEqual(Vec3.Zero, onA.Impulse);
            Assert.True(onA.Impulse.Flattened.ApproximatelyEquals(-onB.Impulse.Flattened, 1e-3f), $"{onA.Impulse} vs {onB.Impulse}");
            Assert.Equal(onA.Impulse.Y, onB.Impulse.Y, 4);

            // Pushed equally and oppositely at the same point, the two cars' turns together make up the turn of the
            // push about A's centre landing at B's: neither more nor less, so both saw the bump land in one place.
            Vec3 push = onA.Impulse.Flattened;
            Vec3 apart = b.Position - a.Position;
            float aboutA = apart.Z * push.X - apart.X * push.Z;
            float turns = onA.Spin * massA * Settings.YawInertia + onB.Spin * massB * Settings.YawInertia;
            Assert.Equal(aboutA, turns, 3);
        }

        [Fact]
        public void SeparatingCarsGetNoImpulse()
        {
            var a = new CarBody(new Vec3(0f, 0f, 0f), new Vec3(0f, 0f, -5f));
            var b = new CarBody(new Vec3(0f, 0f, 1.5f), new Vec3(0f, 0f, 5f));
            Assert.Equal(default, BumpResolver.Resolve(a, b, Settings));
        }

        [Fact]
        public void CarsApartGetNoImpulse()
        {
            var a = new CarBody(new Vec3(0f, 0f, 0f), new Vec3(0f, 0f, 30f));
            var b = new CarBody(new Vec3(0.3f, 0f, 2.7f), Vec3.Zero);
            Assert.Equal(default, BumpResolver.Resolve(a, b, Settings));
        }

        [Fact]
        public void GentleTouchStillNudgesButTurnsNothing()
        {
            var a = new CarBody(new Vec3(0f, 0f, 0f), new Vec3(0f, 0f, 0.01f));
            var b = new CarBody(new Vec3(0.8f, 0f, 2.5f), Vec3.Zero);
            var onA = BumpResolver.Resolve(a, b, Settings);
            float reducedMass = 0.5f;
            Assert.Equal(Settings.MinImpulsePerMass * reducedMass, onA.Impulse.Flattened.Length, 2);
            Assert.Equal(0f, onA.Spin, 2);
        }

        [Theory]
        [InlineData(5f)]
        [InlineData(500f)]
        public void ABumpPartsTwoCarsAtTheirBouncinessUpToTheLimit(float speed)
        {
            var a = new CarBody(new Vec3(0f, 0f, 0f), new Vec3(0f, 0f, speed));
            var b = new CarBody(new Vec3(0f, 0f, 2f), new Vec3(0f, 0f, -speed));

            float after = speed + BumpResolver.Resolve(a, b, Settings).Impulse.Z / a.Mass;

            // However hard they meet, they stop closing, then part no faster than the limit.
            float parting = Math.Min(Settings.Restitution * 2f * speed, Settings.MaxImpulsePerMass);
            Assert.Equal(-parting / 2f, after, 2);
        }

        [Fact]
        public void LeaningOnACarOnlyStopsThemClosingWithoutAPop()
        {
            var a = new CarBody(new Vec3(0f, 0f, 0f), new Vec3(0f, 0f, 1f));
            var b = new CarBody(new Vec3(0f, 0f, 2.5f), new Vec3(0f, 0f, 0.4f), mass: 3f);

            var onA = BumpResolver.Lean(a, b, Settings);
            var onB = BumpResolver.Lean(b, a, Settings);

            Assert.True(onA.Impulse.ApproximatelyEquals(-onB.Impulse, 1e-5f));
            Assert.Equal(0f, onA.Impulse.Y);
            float aAfter = a.Velocity.Z + onA.Impulse.Z / a.Mass;
            float bAfter = b.Velocity.Z + onB.Impulse.Z / b.Mass;
            Assert.Equal(aAfter, bAfter, 4);
            Assert.True(bAfter > b.Velocity.Z, "the car ahead is shoved on");
        }

        [Fact]
        public void LeaningPushesNoHarderThanTheLimitEachStep()
        {
            var a = new CarBody(new Vec3(0f, 0f, 0f), new Vec3(0f, 0f, 30f));
            var b = new CarBody(new Vec3(0f, 0f, 2.5f), Vec3.Zero);

            var onA = BumpResolver.Lean(a, b, Settings);

            Assert.Equal(Settings.MaxLeanPerMass * BumpResolver.ReducedMass(a, b), onA.Impulse.Length, 4);
            Assert.Equal(default, BumpResolver.Lean(a, new CarBody(new Vec3(0f, 0f, 2.7f), Vec3.Zero), Settings));
        }

        [Fact]
        public void OverlappingCarsAreMovedApartByWeight()
        {
            // 0.6 m into each other along their length; the lighter car takes the larger share of the way out.
            var light = new CarBody(Vec3.Zero, Vec3.Zero, mass: 1f);
            var heavy = new CarBody(new Vec3(0f, 0f, 2f), Vec3.Zero, mass: 3f);

            Vec3 onLight = BumpResolver.Separation(light, heavy, Settings);
            Vec3 onHeavy = BumpResolver.Separation(heavy, light, Settings);

            Assert.True(onLight.Z < 0f && onHeavy.Z > 0f, $"{onLight} and {onHeavy}");
            Assert.Equal(0.6f * Settings.OverlapCorrection, onHeavy.Z - onLight.Z, 4);
            Assert.Equal(3f, onLight.Length / onHeavy.Length, 3);
            var clear = new CarBody(new Vec3(0f, 0f, 2.7f), Vec3.Zero);
            Assert.Equal(Vec3.Zero, BumpResolver.Separation(light, clear, Settings));
        }

        [Fact]
        public void CarsSideBySideAreMovedApartSidewaysWhicheverWayTheyAreGoing()
        {
            // Overlapping by 0.1 m side by side, and drifting apart sideways while one creeps up on the other: the
            // shortest way out is across, not along the road they overlap 2.3 m along.
            var a = new CarBody(Vec3.Zero, new Vec3(-1f, 0f, 20f));
            var b = new CarBody(new Vec3(1.3f, 0f, 0.3f), new Vec3(0f, 0f, 19.9f));

            Vec3 onA = BumpResolver.Separation(a, b, Settings);

            Assert.Equal(-0.1f * Settings.OverlapCorrection / 2f, onA.X, 4);
            Assert.Equal(0f, onA.Z, 4);
        }

        [Fact]
        public void HeavierCarIsDeflectedLess()
        {
            var light = new CarBody(new Vec3(0f, 0f, 0f), new Vec3(0f, 0f, 5f), mass: 1f);
            var heavy = new CarBody(new Vec3(0f, 0f, 2f), new Vec3(0f, 0f, -5f), mass: 3f);

            float lightDeltaV = BumpResolver.Resolve(light, heavy, Settings).Impulse.Flattened.Length / light.Mass;
            float heavyDeltaV = BumpResolver.Resolve(heavy, light, Settings).Impulse.Flattened.Length / heavy.Mass;
            Assert.True(lightDeltaV > heavyDeltaV);
        }

        [Fact]
        public void CoincidentCentresStillSeparate()
        {
            var a = new CarBody(Vec3.Zero, new Vec3(1f, 0f, 0f));
            var b = new CarBody(Vec3.Zero, new Vec3(-1f, 0f, 0f));
            var onA = BumpResolver.Resolve(a, b, Settings);
            var onB = BumpResolver.Resolve(b, a, Settings);
            Assert.True(onA.Impulse.X < 0f);
            Assert.True(onA.Impulse.Flattened.ApproximatelyEquals(-onB.Impulse.Flattened));
        }

        [Fact]
        public void ANonFiniteVelocityOrHeadingGivesNoImpulse()
        {
            var self = new CarBody(Vec3.Zero, new Vec3(0f, 0f, 10f));
            var other = new CarBody(new Vec3(0f, 0f, 1.8f), new Vec3(float.NaN, 0f, 0f));
            Assert.Equal(default, BumpResolver.Resolve(self, other, Settings));
            Assert.Equal(default, BumpResolver.Resolve(other, self, Settings));

            var turnedNowhere = new CarBody(new Vec3(0f, 0f, 1.8f), Vec3.Zero, heading: float.NaN);
            Assert.Equal(default, BumpResolver.Resolve(self, turnedNowhere, Settings));
            Assert.False(BumpResolver.AreTouching(self, turnedNowhere));
        }

        [Fact]
        public void TouchingUsesEachCarsFootprintOnTheGroundPlane()
        {
            // 2.6 m long and 1.4 m wide, at any height.
            var car = new CarBody(Vec3.Zero, Vec3.Zero);
            Assert.True(BumpResolver.AreTouching(car, new CarBody(new Vec3(0f, 5f, 2.5f), Vec3.Zero)));
            Assert.False(BumpResolver.AreTouching(car, new CarBody(new Vec3(0f, 0f, 2.7f), Vec3.Zero)));
            Assert.True(BumpResolver.AreTouching(car, new CarBody(new Vec3(1.3f, 0f, 0f), Vec3.Zero)));
            Assert.False(BumpResolver.AreTouching(car, new CarBody(new Vec3(1.5f, 0f, 0f), Vec3.Zero)));

            // Turned across, the other car reaches 1.3 m this way instead of 0.7 m.
            Assert.True(BumpResolver.AreTouching(car, new CarBody(new Vec3(1.9f, 0f, 0f), Vec3.Zero, heading: MathF.PI / 2f)));

            // Two cars turned 45° the same way, side by side, are nearer each other's corners than a circle would say.
            float diagonal = MathF.PI / 4f;
            var turned = new CarBody(Vec3.Zero, Vec3.Zero, heading: diagonal);
            Assert.False(BumpResolver.AreTouching(turned, new CarBody(new Vec3(1.1f, 0f, -1.1f), Vec3.Zero, heading: diagonal)));
            Assert.True(BumpResolver.AreTouching(turned, new CarBody(new Vec3(0.9f, 0f, -0.9f), Vec3.Zero, heading: diagonal)));
        }

        [Fact]
        public void ALongVehicleIsTouchedAsFarOutAsItsFootprint()
        {
            var bus = new CarBody(Vec3.Zero, Vec3.Zero, footprint: new Footprint(2.65f, 0.9f));
            var car = new CarBody(Vec3.Zero, Vec3.Zero);

            // 3.9 m behind and 2.1 m beside: clear of a car, but touching the bus's tail and its side.
            var behind = new CarBody(new Vec3(0f, 0f, -3.9f), new Vec3(0f, 0f, 5f));
            var beside = new CarBody(new Vec3(2.1f, 0f, 1f), new Vec3(-5f, 0f, 0f), heading: MathF.PI / 2f);
            Assert.False(BumpResolver.AreTouching(car, behind));
            Assert.False(BumpResolver.AreTouching(car, beside));
            Assert.True(BumpResolver.Resolve(bus, behind, Settings).Impulse.Z > 0f);
            Assert.True(BumpResolver.Resolve(bus, beside, Settings).Impulse.X < 0f);
        }

        [Fact]
        public void ALongerVehicleTurnsLessFromTheSameHitOnOneCornerOfItsTail()
        {
            float SpinOf(Footprint footprint)
            {
                var target = new CarBody(Vec3.Zero, Vec3.Zero, footprint: footprint);
                float touching = footprint.HalfLength + Footprint.Car.HalfLength - 0.1f;
                var hitter = new CarBody(new Vec3(0.6f, 0f, -touching), new Vec3(0f, 0f, 5f));
                return BumpResolver.Resolve(target, hitter, Settings).Spin;
            }

            // As long as a bus but no wider, so the hit lands as far from its middle line.
            float car = SpinOf(Footprint.Car);
            float bus = SpinOf(new Footprint(2.65f, Footprint.Car.HalfWidth));
            Assert.True(car < 0f, $"the car turned left, by {-car} rad/s");
            Assert.InRange(bus, car / 2f, 0f);
        }

        [Fact]
        public void RunningIntoOneCornerOfACarsTailTurnsItAwayFromThatSide()
        {
            // The car behind is half a car to the right: its nose catches the right of the tail ahead.
            var ahead = new CarBody(Vec3.Zero, new Vec3(0f, 0f, 15f));
            var behind = new CarBody(new Vec3(0.6f, 0f, -2.5f), new Vec3(0f, 0f, 21f));

            var onAhead = BumpResolver.Resolve(ahead, behind, Settings);
            var onBehind = BumpResolver.Resolve(behind, ahead, Settings);

            Assert.True(onAhead.Impulse.Z > 0f, "pushed on");
            Assert.True(onAhead.Spin < -0.5f, $"the right of its tail is shoved on, so it slews left, not {onAhead.Spin} rad/s");
            Assert.True(onBehind.Spin < -0.5f, $"the left of the other's nose is held back, so it slews left too, not {onBehind.Spin} rad/s");
        }

        [Fact]
        public void ShovingACarsTailSidewaysSwingsItsNoseTowardsTheShove()
        {
            // Alongside on the right, the other car's nose by the tail, closing sideways: a PIT.
            var target = new CarBody(Vec3.Zero, new Vec3(0f, 0f, 20f));
            var pusher = new CarBody(new Vec3(1.3f, 0f, -2f), new Vec3(-3f, 0f, 20f));

            var onTarget = BumpResolver.Resolve(target, pusher, Settings);

            Assert.True(onTarget.Impulse.X < 0f, "its tail is pushed left");
            Assert.True(onTarget.Spin > 0.5f, $"so its nose swings right, not {onTarget.Spin} rad/s");
        }

        [Fact]
        public void TurningACarTakesSomeOfThePush()
        {
            var ahead = new CarBody(Vec3.Zero, Vec3.Zero);
            var square = new CarBody(new Vec3(0f, 0f, -2.5f), new Vec3(0f, 0f, 5f));
            var offset = new CarBody(new Vec3(0.6f, 0f, -2.5f), new Vec3(0f, 0f, 5f));

            float straight = BumpResolver.Resolve(ahead, square, Settings).Impulse.Flattened.Length;
            float glancing = BumpResolver.Resolve(ahead, offset, Settings).Impulse.Flattened.Length;
            Assert.True(glancing < straight, $"{glancing} vs {straight}");
        }

        [Fact]
        public void AHardHitOnACornerSpinsNoFasterThanTheLimit()
        {
            // Nose first into the right of a car's tail at 40 m/s.
            var target = new CarBody(Vec3.Zero, Vec3.Zero);
            var hitter = new CarBody(new Vec3(1.9f, 0f, -1f), new Vec3(-40f, 0f, 0f), heading: -MathF.PI / 2f);

            Assert.Equal(Settings.MaxSpin, BumpResolver.Resolve(target, hitter, Settings).Spin, 4);
        }

        [Fact]
        public void DeduplicatorAppliesEachBumpOnce()
        {
            var dedupe = new HitDeduplicator(windowMs: 100);

            // Local detection first, then the other phone's fallback message for the same bump.
            dedupe.Touch(2, 1000);
            Assert.False(dedupe.TryApplyRemoteHit(2, 1040));

            // Fallback first (we missed it locally), then a late local detection of the same contact.
            Assert.True(dedupe.TryApplyRemoteHit(3, 1000));
            Assert.True(dedupe.InContact(3, 1090));

            // The contact goes on while the cars keep touching, and ends once they have been apart for the window;
            // other opponents are independent.
            dedupe.Touch(2, 1080);
            Assert.True(dedupe.InContact(2, 1170));
            Assert.False(dedupe.InContact(2, 1180));
            Assert.False(dedupe.InContact(4, 1080));
            Assert.True(dedupe.TryApplyRemoteHit(2, 1180));
        }

        private static CarStateMessage State(uint seq, Vec3 position, Vec3 velocity) =>
            new CarStateMessage { Sequence = seq, Position = position, Velocity = velocity };

        [Fact]
        public void PredictorExtrapolatesByAgeAndLatency()
        {
            var predictor = new RemoteCarPredictor();
            predictor.OnState(State(1, Vec3.Zero, new Vec3(0f, 0f, 20f)), receivedAtMs: 1000, oneWayLatencyMs: 10f);

            // 40 ms since receipt + 10 ms latency = 50 ms ahead at 20 m/s = 1 m.
            Assert.True(predictor.PredictRaw(1040, 10f).ApproximatelyEquals(new Vec3(0f, 0f, 1f)));
        }

        [Fact]
        public void PredictorCapsExtrapolation()
        {
            var predictor = new RemoteCarPredictor(new PredictionSettings { MaxExtrapolationMs = 250f });
            predictor.OnState(State(1, Vec3.Zero, new Vec3(0f, 0f, 20f)), 0, 0f);
            Assert.True(predictor.PredictRaw(10_000, 0f).ApproximatelyEquals(new Vec3(0f, 0f, 5f)));
        }

        [Fact]
        public void PredictorIgnoresStaleStatesAcrossSequenceWrap()
        {
            var predictor = new RemoteCarPredictor();
            Assert.True(predictor.OnState(State(uint.MaxValue, Vec3.Zero, Vec3.Zero), 0, 0f));
            Assert.True(predictor.OnState(State(0, new Vec3(1f, 0f, 0f), Vec3.Zero), 10, 0f)); // wrapped: newer
            Assert.False(predictor.OnState(State(uint.MaxValue, Vec3.Zero, Vec3.Zero), 20, 0f));
            Assert.Equal(0u, predictor.Latest.Sequence);
        }

        [Fact]
        public void PredictorFollowsTheCarWhenABotTakesOverOrHandsBack()
        {
            var predictor = new RemoteCarPredictor();
            Assert.True(predictor.OnState(State(5000, Vec3.Zero, Vec3.Zero), 0, 0f));

            var bot = State(1, new Vec3(1f, 0f, 0f), Vec3.Zero);
            bot.Flags = CarStateFlags.BotControlled;
            Assert.True(predictor.OnState(bot, 10, 0f));
            Assert.Equal(1u, predictor.Latest.Sequence);

            // The bot counts past the guest's sequence, so the guest's hand-back state is older by sequence alone.
            var botLater = State(6000, new Vec3(2f, 0f, 0f), Vec3.Zero);
            botLater.Flags = CarStateFlags.BotControlled;
            Assert.True(predictor.OnState(botLater, 20, 0f));
            Assert.False(predictor.OnState(bot, 30, 0f));

            Assert.True(predictor.OnState(State(5001, new Vec3(3f, 0f, 0f), Vec3.Zero), 40, 0f));
            Assert.Equal(5001u, predictor.Latest.Sequence);
        }

        [Fact]
        public void CorrectionsAreSmoothedNotSnapped()
        {
            var predictor = new RemoteCarPredictor(new PredictionSettings { SmoothingSeconds = 0.1f });
            predictor.OnState(State(1, Vec3.Zero, Vec3.Zero), 0, 0f);
            predictor.UpdateDisplayPosition(0, 0f, 0.016f);

            predictor.OnState(State(2, new Vec3(1f, 0f, 0f), Vec3.Zero), 33, 0f);
            Vec3 justAfter = predictor.UpdateDisplayPosition(33, 0f, 0f);
            Assert.True(justAfter.ApproximatelyEquals(Vec3.Zero), "no visible jump at the moment of correction");

            Vec3 later = predictor.UpdateDisplayPosition(533, 0f, 0.5f);
            Assert.True(later.ApproximatelyEquals(new Vec3(1f, 0f, 0f), 0.01f), $"converged, got {later}");
        }

        [Fact]
        public void LargeCorrectionsSnap()
        {
            var predictor = new RemoteCarPredictor(new PredictionSettings { SnapDistance = 5f });
            predictor.OnState(State(1, Vec3.Zero, Vec3.Zero), 0, 0f);
            predictor.OnState(State(2, new Vec3(50f, 0f, 0f), Vec3.Zero), 33, 0f);
            Assert.True(predictor.UpdateDisplayPosition(33, 0f, 0f).ApproximatelyEquals(new Vec3(50f, 0f, 0f)));
        }

        [Fact]
        public void PredictorIgnoresNonFiniteStates()
        {
            var predictor = new RemoteCarPredictor();
            Assert.True(predictor.OnState(State(1, Vec3.Zero, Vec3.Zero), 0, 0f));

            Assert.False(predictor.OnState(State(2, new Vec3(float.NaN, 0f, 0f), Vec3.Zero), 10, 0f));
            Assert.False(predictor.OnState(State(3, Vec3.Zero, new Vec3(0f, 0f, float.PositiveInfinity)), 20, 0f));
            var badHeading = State(4, Vec3.Zero, Vec3.Zero);
            badHeading.HeadingRadians = float.NaN;
            Assert.False(predictor.OnState(badHeading, 30, 0f));
            var badTurn = State(5, Vec3.Zero, Vec3.Zero);
            badTurn.KnockYawRate = float.PositiveInfinity;
            Assert.False(predictor.OnState(badTurn, 35, 0f));

            // The car still follows the next good state.
            Assert.True(predictor.OnState(State(6, new Vec3(1f, 0f, 0f), Vec3.Zero), 40, 0f));
            Vec3 shown = predictor.UpdateDisplayPosition(1040, 0f, 1f);
            Assert.True(shown.ApproximatelyEquals(new Vec3(1f, 0f, 0f), 0.01f), $"got {shown}");
        }

        [Fact]
        public void PredictorIgnoresStatesThatOverflowWhenExtrapolated()
        {
            var predictor = new RemoteCarPredictor();
            Assert.True(predictor.OnState(State(1, Vec3.Zero, Vec3.Zero), 0, 0f));

            // Finite, but 250 ms ahead is past float range.
            var huge = new Vec3(3e38f, 0f, 0f);
            Assert.False(predictor.OnState(State(2, huge, huge), 10, 250f));
            Assert.False(predictor.OnState(State(3, huge, huge), 20, 250f));

            Vec3 shown = predictor.UpdateDisplayPosition(20, 250f, 0f);
            Assert.True(shown.ApproximatelyEquals(Vec3.Zero), $"got {shown}");
        }

        [Fact]
        public void PredictorSnapsWhenTheCorrectionOverflows()
        {
            var predictor = new RemoteCarPredictor();
            Assert.True(predictor.OnState(State(1, new Vec3(3e38f, 0f, 0f), Vec3.Zero), 0, 0f));

            // Each state is finite to draw, but the correction between them overflows to infinity, which must snap.
            Assert.True(predictor.OnState(State(2, new Vec3(-3e38f, 0f, 0f), Vec3.Zero), 10, 0f));

            Vec3 shown = predictor.UpdateDisplayPosition(10, 0f, 0f);
            Assert.True(shown.ApproximatelyEquals(new Vec3(-3e38f, 0f, 0f)), $"got {shown}");
        }

        [Fact]
        public void ABumpShowsAtOnceUntilTheCarsPhoneHasPushedIt()
        {
            var predictor = new RemoteCarPredictor();
            predictor.OnState(State(1, Vec3.Zero, Vec3.Zero), 0, 0f);

            // Along the ground: the pop is left to its phone.
            predictor.Push(new Vec3(5f, 1f, 0f), 0f, bump: true, nowMs: 100);
            Assert.Equal(new Vec3(5f, 0f, 0f), predictor.Velocity);
            Assert.True(predictor.PredictRaw(200, 0f).ApproximatelyEquals(new Vec3(0.5f, 0f, 0f)));

            // Its phone sent this before it saw the bump, which is still to come on top of it.
            Assert.True(predictor.OnState(State(2, new Vec3(0f, 0f, 1f), Vec3.Zero), 200, 0f));
            Assert.Equal(new Vec3(5f, 0f, 0f), predictor.Velocity);
            Assert.True(predictor.PredictRaw(200, 0f).ApproximatelyEquals(new Vec3(0.5f, 0f, 1f)));

            // Once its phone has pushed it, its state has the bump in it.
            var pushed = State(3, new Vec3(0.6f, 0f, 1f), new Vec3(4f, 0f, 0f));
            pushed.Pushes = 1;
            Assert.True(predictor.OnState(pushed, 230, 0f));
            Assert.Equal(new Vec3(4f, 0f, 0f), predictor.Velocity);
            Assert.True(predictor.PredictRaw(330, 0f).ApproximatelyEquals(new Vec3(1f, 0f, 1f)));
        }

        [Fact]
        public void ALeanShowsUntilAStateSentAfterItArrives()
        {
            var predictor = new RemoteCarPredictor();
            predictor.OnState(State(1, Vec3.Zero, Vec3.Zero), 0, 20f);
            predictor.Push(new Vec3(1f, 0f, 0f), 0f, bump: false, nowMs: 100);

            // Sent 20 ms before it arrived at 110, so before the lean.
            Assert.True(predictor.OnState(State(2, Vec3.Zero, Vec3.Zero), 110, 20f));
            Assert.Equal(new Vec3(1f, 0f, 0f), predictor.Velocity);

            // Sent at 110, after it, so it has the lean in it.
            Assert.True(predictor.OnState(State(3, Vec3.Zero, new Vec3(0.9f, 0f, 0f)), 130, 20f));
            Assert.Equal(new Vec3(0.9f, 0f, 0f), predictor.Velocity);
        }

        [Fact]
        public void APushItsPhoneNeverShowsWearsOffWithoutAJump()
        {
            var predictor = new RemoteCarPredictor(new PredictionSettings { MaxPushMs = 250f });
            predictor.OnState(State(1, Vec3.Zero, Vec3.Zero), 0, 0f);
            predictor.Push(new Vec3(4f, 0f, 0f), 0f, bump: true, nowMs: 0);
            Assert.True(predictor.UpdateDisplayPosition(250, 0f, 0f).ApproximatelyEquals(new Vec3(1f, 0f, 0f)));

            Vec3 dropped = predictor.UpdateDisplayPosition(260, 0f, 0f);
            Assert.Equal(Vec3.Zero, predictor.Velocity);
            Assert.True(dropped.ApproximatelyEquals(new Vec3(1.04f, 0f, 0f)), $"no jump, got {dropped}");

            Vec3 later = predictor.UpdateDisplayPosition(1260, 0f, 1f);
            Assert.True(later.ApproximatelyEquals(Vec3.Zero, 0.01f), $"back where its phone has it, got {later}");
        }

        [Fact]
        public void ABumpsTurnCarriesOnBetweenStates()
        {
            var predictor = new RemoteCarPredictor();
            var turning = State(1, Vec3.Zero, Vec3.Zero);
            turning.HeadingRadians = 1f;
            turning.KnockYawRate = 2f;
            predictor.OnState(turning, 0, 0f);

            // Dying away as the car's own does (CarTuning.KnockYawDecay, 5/s): (1 - e^(-5t)) / 5 per rad/s.
            static float Turned(float seconds) => (1f - MathF.Exp(-5f * seconds)) / 5f;
            Assert.Equal(1f + 2f * Turned(0.1f), predictor.Heading(100, 0f), 4);

            // A bump this phone gives it turns it from then too.
            predictor.Push(Vec3.Zero, -1f, bump: true, nowMs: 100);
            Assert.Equal(1f + 2f * Turned(0.2f) - Turned(0.1f), predictor.Heading(200, 0f), 4);
        }

        [Fact]
        public void ASquashedCarTakesNoPush()
        {
            var predictor = new RemoteCarPredictor();
            var squashed = State(1, Vec3.Zero, Vec3.Zero);
            squashed.Flags = CarStateFlags.Squashed;
            predictor.OnState(squashed, 0, 0f);

            predictor.Push(new Vec3(5f, 0f, 0f), 1f, bump: true, nowMs: 0);
            Assert.Equal(Vec3.Zero, predictor.Velocity);
            Assert.Equal(0f, predictor.Heading(100, 0f));
        }

        [Fact]
        public void ACarPutSomewhereElseLosesItsPush()
        {
            var predictor = new RemoteCarPredictor(new PredictionSettings { SnapDistance = 5f });
            predictor.OnState(State(1, Vec3.Zero, Vec3.Zero), 0, 0f);
            predictor.Push(new Vec3(5f, 0f, 0f), 0f, bump: true, nowMs: 0);

            // Respawned, before its phone had seen the bump.
            Assert.True(predictor.OnState(State(2, new Vec3(50f, 0f, 0f), Vec3.Zero), 33, 0f));
            Assert.Equal(Vec3.Zero, predictor.Velocity);
            Assert.True(predictor.UpdateDisplayPosition(133, 0f, 0f).ApproximatelyEquals(new Vec3(50f, 0f, 0f)));
        }
    }
}
