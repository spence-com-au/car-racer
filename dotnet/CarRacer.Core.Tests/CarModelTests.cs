using System;
using CarRacer.Core.Driving;
using CarRacer.Core.Numerics;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class CarModelTests
    {
        private const float Dt = 0.02f; // fixed 50 Hz physics

        private static readonly CarTuning Tuning = new CarTuning();

        private static CarState Run(CarState state, CarInput input, float seconds, bool grounded = true, float dt = Dt)
        {
            int steps = (int)MathF.Round(seconds / dt);
            for (int i = 0; i < steps; i++)
            {
                state = CarModel.Step(state, input, grounded, dt, Tuning);
            }

            return state;
        }

        private static CarState Moving(float speed) => new CarState { Velocity = new Vec3(0f, 0f, speed) };

        private static float ForwardSpeed(CarState s) => Vec3.Dot(s.Velocity, s.Forward);

        private static void AssertFacing(float heading, CarState s) =>
            Assert.Equal(0f, Angles.WrapSigned(s.Heading - heading), 4);

        [Fact]
        public void AcceleratesToTopSpeedAndNoFurther()
        {
            var s = Run(default, new CarInput(0f, 1f), 1f);
            Assert.Equal(Tuning.Acceleration, ForwardSpeed(s), 1);

            s = Run(s, new CarInput(0f, 1f), 10f);
            Assert.Equal(Tuning.MaxSpeed, ForwardSpeed(s), 3);
            Assert.Equal(0f, s.Heading, 5);
        }

        [Fact]
        public void BrakesToAStopThenReverses()
        {
            var s = Run(Moving(20f), new CarInput(0f, -1f), 20f / Tuning.Braking);
            Assert.InRange(ForwardSpeed(s), -0.5f, 0.5f);

            s = Run(s, new CarInput(0f, -1f), 10f);
            Assert.Equal(-Tuning.MaxReverseSpeed, ForwardSpeed(s), 3);
        }

        [Fact]
        public void CoastsToAStopWithoutThrottle()
        {
            var s = Run(Moving(10f), new CarInput(0f, 0f), 10f / Tuning.Coasting + 0.1f);
            Assert.Equal(0f, ForwardSpeed(s), 3);
        }

        [Fact]
        public void PositiveSteerTurnsRightAndCannotSpinOnTheSpot()
        {
            var stopped = Run(default, new CarInput(1f, 0f), 1f);
            Assert.Equal(0f, stopped.Heading, 5);

            var s = Run(Moving(10f), new CarInput(1f, 1f), 0.5f);
            Assert.InRange(s.Heading, 0.1f, MathF.PI / 2f);
            Assert.True(s.Velocity.X > 0f, "moving towards +X after turning right");

            var left = Run(Moving(10f), new CarInput(-1f, 1f), 0.5f);
            Assert.InRange(left.Heading, 3f * MathF.PI / 2f, 2f * MathF.PI - 0.1f);
        }

        [Fact]
        public void SteeringIsReducedAtTopSpeed()
        {
            var mid = CarModel.Step(Moving(Tuning.FullSteerSpeed), new CarInput(1f, 0f), true, Dt, Tuning);
            var fast = CarModel.Step(Moving(Tuning.MaxSpeed), new CarInput(1f, 0f), true, Dt, Tuning);
            Assert.True(fast.Heading < mid.Heading);
            // Coasting slows the car a little within the step, so the ratio is slightly above the factor.
            Assert.InRange(fast.Heading / mid.Heading, Tuning.TopSpeedSteerFactor, Tuning.TopSpeedSteerFactor + 0.03f);
        }

        [Fact]
        public void ReversingSteersTheOtherWay()
        {
            var s = Run(Moving(-6f), new CarInput(1f, 0f), 0.2f);
            Assert.True(s.Heading > MathF.PI, "heading decreased (wrapped) while reversing with right steer");
        }

        [Fact]
        public void GripRemovesSidewaysSlide()
        {
            // A sideways slide, e.g. off a wall, decays instead of persisting.
            var s = new CarState { Velocity = new Vec3(8f, 0f, 10f) };
            s = Run(s, new CarInput(0f, 0f), 0.5f);
            Assert.InRange(s.Velocity.X, 0f, 0.1f);
            Assert.True(s.Velocity.Z > 5f, "forward momentum mostly kept");
        }

        [Fact]
        public void ABumpsShoveSlidesOnUntilTheTyresCatchUp()
        {
            var sideways = new CarState { Velocity = new Vec3(15f, 0f, 10f) };
            var gripped = Run(sideways, default, 0.2f);
            var shoved = Run(CarModel.Shove(sideways), default, 0.2f);

            Assert.True(gripped.Velocity.X < 2.5f, $"grip alone takes it down to {gripped.Velocity.X} m/s");
            Assert.Equal(15f - Tuning.SlideDeceleration * 0.2f, shoved.Velocity.X, 2);

            shoved = Run(shoved, default, 1f);
            Assert.InRange(shoved.Velocity.X, 0f, 0.1f);
            Assert.Equal(0f, shoved.SlideSpeed);
        }

        [Fact]
        public void AGentleShoveIsGrippedAsBefore()
        {
            var sideways = new CarState { Velocity = new Vec3(2f, 0f, 10f) };
            var gripped = Run(sideways, default, 0.5f);
            var shoved = Run(CarModel.Shove(sideways), default, 0.5f);
            Assert.Equal(gripped.Velocity.X, shoved.Velocity.X, 5);
        }

        [Fact]
        public void ASlideWearsOffWhileTheCarSpinsOut()
        {
            // An item hit pushes the car, then spins it out for longer than its slide lasts.
            var s = CarModel.Shove(new CarState { Velocity = new Vec3(10f, 0f, 10f) });
            s = CarModel.SpinOut(s, Tuning, wrongWayRound: false);
            s = Run(s, default, Tuning.SpinOutSeconds + 0.1f);
            Assert.False(s.SpunOut);
            Assert.Equal(0f, s.SlideSpeed);
        }

        [Fact]
        public void ASlideStoppedShortStaysStopped()
        {
            // Shoved into a wall, which takes the slide away.
            var s = CarModel.Shove(new CarState { Velocity = new Vec3(15f, 0f, 10f) });
            s.Velocity = new Vec3(0f, 0f, 10f);
            s = Run(s, default, 0.1f);
            Assert.Equal(0f, s.Velocity.X);
        }

        [Fact]
        public void DriftNeedsSpeedSteerAndButton()
        {
            Assert.False(Run(Moving(5f), new CarInput(1f, 0f, drift: true), 0.1f).Drifting, "too slow");
            Assert.False(Run(Moving(15f), new CarInput(0.1f, 1f, drift: true), 0.1f).Drifting, "not steering");
            Assert.False(Run(Moving(15f), new CarInput(1f, 1f, drift: false), 0.1f).Drifting, "button not held");

            var s = Run(Moving(15f), new CarInput(-1f, 1f, drift: true), 0.1f);
            Assert.True(s.Drifting);
            Assert.Equal(-1, s.DriftDirection);
        }

        [Fact]
        public void DriftKeepsTurningIntoTheDriftEvenWhenCounterSteering()
        {
            var s = Run(Moving(15f), new CarInput(1f, 1f, drift: true), 0.1f);
            float before = s.Heading;
            s = Run(s, new CarInput(-1f, 1f, drift: true), 0.3f);
            Assert.True(s.Drifting);
            Assert.True(s.Heading > before, "still turning right, just more gently");
        }

        [Theory]
        [InlineData(0.5f, 0)]
        [InlineData(1.0f, 1)]
        [InlineData(1.8f, 2)]
        [InlineData(3.0f, 3)]
        public void ReleasingADriftGivesTheEarnedBoostTier(float driftSeconds, int expectedTier)
        {
            var s = Run(Moving(20f), new CarInput(1f, 1f, drift: true), driftSeconds);
            Assert.Equal(expectedTier, s.DriftTier(Tuning));

            s = CarModel.Step(s, new CarInput(0f, 1f), true, Dt, Tuning);
            Assert.False(s.Drifting);
            if (expectedTier == 0)
            {
                Assert.Equal(0f, s.BoostSecondsLeft);
            }
            else
            {
                Assert.Equal(Tuning.BoostSpeeds[expectedTier - 1], s.BoostSpeed);
                Assert.InRange(s.BoostSecondsLeft, Tuning.BoostDurations[expectedTier - 1] - Dt * 2, Tuning.BoostDurations[expectedTier - 1]);
            }
        }

        [Fact]
        public void BoostRaisesTopSpeedThenSettlesBack()
        {
            var s = Moving(Tuning.MaxSpeed);
            s.BoostSpeed = 8f;
            s.BoostSecondsLeft = 1f;
            s = Run(s, new CarInput(0f, 1f), 0.9f);
            Assert.Equal(Tuning.MaxSpeed + 8f, ForwardSpeed(s), 2);

            s = Run(s, new CarInput(0f, 1f), 5f);
            Assert.Equal(0f, s.BoostSecondsLeft);
            Assert.Equal(Tuning.MaxSpeed, ForwardSpeed(s), 2);
        }

        [Fact]
        public void ASpeedLimitBrakesTheCarDownAndCapsABoost()
        {
            const float limit = 12f;
            var s = Moving(Tuning.MaxSpeed);
            s = CarModel.Step(s, new CarInput(0f, 1f), true, Dt, Tuning, speedLimit: limit);
            Assert.Equal(Tuning.MaxSpeed - Tuning.Braking * Dt, ForwardSpeed(s), 3);

            for (int i = 0; i < 200; i++)
            {
                s = CarModel.Step(s, new CarInput(0f, 1f), true, Dt, Tuning, speedLimit: limit);
            }

            Assert.Equal(limit, ForwardSpeed(s), 3);

            s.BoostSpeed = 8f;
            s.BoostSecondsLeft = 1f;
            s = CarModel.Step(s, new CarInput(0f, 1f), true, Dt, Tuning, speedLimit: limit);
            Assert.Equal(limit, ForwardSpeed(s), 3);

            var held = Moving(5f);
            for (int i = 0; i < 100; i++)
            {
                held = CarModel.Step(held, new CarInput(0f, 1f), true, Dt, Tuning, speedLimit: 0f);
            }

            Assert.Equal(0f, ForwardSpeed(held), 3);
        }

        [Fact]
        public void AnItemBoostStartsAtOnceAndAWeakerBoostNeverCutsItShort()
        {
            var s = CarModel.Boost(new CarState(), Tuning.ItemBoostSpeed, Tuning.ItemBoostDuration);
            Assert.Equal(Tuning.ItemBoostSpeed, s.BoostSpeed);
            Assert.Equal(Tuning.ItemBoostDuration, s.BoostSecondsLeft);

            var weaker = CarModel.Boost(s, Tuning.BoostSpeeds[0], Tuning.BoostDurations[0]);
            Assert.Equal(Tuning.ItemBoostSpeed, weaker.BoostSpeed);
            Assert.Equal(Tuning.ItemBoostDuration, weaker.BoostSecondsLeft);

            var expired = s;
            expired.BoostSecondsLeft = 0f;
            Assert.Equal(Tuning.BoostSpeeds[0], CarModel.Boost(expired, Tuning.BoostSpeeds[0], 1f).BoostSpeed);
        }

        [Fact]
        public void ASpinOutTakesControlAwayThenGivesItBack()
        {
            var s = new CarState { Velocity = new Vec3(0f, 0f, 20f), BoostSpeed = 8f, BoostSecondsLeft = 1f, Drifting = true, DriftDirection = 1, DriftSeconds = 2f };
            s = CarModel.SpinOut(s, Tuning, wrongWayRound: false);
            Assert.True(s.SpunOut);
            Assert.False(s.Drifting);
            Assert.Equal(0f, s.BoostSecondsLeft);

            // Full throttle and steering do nothing; the car turns and slows on its own.
            float headingBefore = s.Heading;
            var input = new CarInput(1f, 1f);
            int steps = (int)(Tuning.SpinOutSeconds / Dt) - 1;
            for (int i = 0; i < steps; i++)
            {
                s = CarModel.Step(s, input, grounded: true, Dt, Tuning);
            }

            Assert.True(s.SpunOut);
            Assert.True(s.Velocity.Length < 20f * 0.4f);
            Assert.NotEqual(headingBefore, s.Heading);

            s = CarModel.Step(s, input, grounded: true, Dt, Tuning);
            s = CarModel.Step(s, input, grounded: true, Dt, Tuning);
            Assert.False(s.SpunOut);
            float speedBefore = Vec3.Dot(s.Velocity, s.Forward);
            s = CarModel.Step(s, input, grounded: true, Dt, Tuning);
            Assert.True(Vec3.Dot(s.Velocity, s.Forward) > speedBefore, "accelerates again once back in control");
        }

        [Theory]
        [InlineData(false, 0f)]
        [InlineData(true, MathF.PI)]
        public void ASpinOutEndsFacingTheWayTheCarWasOrTheWrongWayRound(bool wrongWayRound, float turnedBy)
        {
            var s = CarModel.SpinOut(new CarState { Heading = 1f, Velocity = new Vec3(0f, 0f, 20f) }, Tuning, wrongWayRound);
            s = Run(s, default, Tuning.SpinOutSeconds + 0.1f);
            Assert.False(s.SpunOut);
            AssertFacing(1f + turnedBy, s);
        }

        [Fact]
        public void TwoWrongWayHitsInOneSpinLeaveTheCarTheRightWayRound()
        {
            var s = CarModel.SpinOut(Moving(20f), Tuning, wrongWayRound: true);
            s = Run(s, default, Tuning.SpinOutSeconds / 2f);
            s = CarModel.SpinOut(s, Tuning, wrongWayRound: true);
            s = Run(s, default, Tuning.SpinOutSeconds + 0.1f);
            Assert.False(s.SpunOut);
            AssertFacing(0f, s);
        }

        [Fact]
        public void ASquashStopsTheCarDeadAndHoldsItUntilItPopsUp()
        {
            var s = new CarState
            {
                Velocity = new Vec3(0f, 0f, 20f),
                BoostSpeed = 8f,
                BoostSecondsLeft = 1f,
                Drifting = true,
                DriftDirection = 1,
                DriftSeconds = 2f,
                SpinSecondsLeft = 0.5f,
                SpinRadiansLeft = MathF.PI,
            };
            s = CarModel.Squash(s, Tuning);
            Assert.True(s.Squashed);
            Assert.False(s.SpunOut);
            Assert.Equal(0f, s.SpinRadiansLeft);
            Assert.False(s.Drifting);
            Assert.Equal(0f, s.BoostSecondsLeft);
            Assert.Equal(Vec3.Zero, s.Velocity);

            // Full throttle and steering do nothing until it pops back up.
            float heading = s.Heading;
            var input = new CarInput(1f, 1f);
            s = Run(s, input, Tuning.SquashSeconds - 2f * Dt);
            Assert.True(s.Squashed);
            Assert.Equal(Vec3.Zero, s.Velocity);
            Assert.Equal(heading, s.Heading);

            s = Run(s, input, 4f * Dt);
            Assert.False(s.Squashed);
            Assert.True(ForwardSpeed(s) > 0f, "drives off once it pops up");
        }

        [Fact]
        public void AFlatTyreSlowsTheCarAndPullsItToItsSideUntilItIsGoodAgain()
        {
            var s = new CarState { Velocity = new Vec3(0f, 0f, Tuning.MaxSpeed), BoostSpeed = 8f, BoostSecondsLeft = 1f, Drifting = true, DriftDirection = 1, DriftSeconds = 2f };
            s = CarModel.PopTyre(s, Tuning, -1);
            Assert.True(s.FlatTyre);
            Assert.Equal(-1, s.FlatSide);
            Assert.False(s.Drifting);
            Assert.Equal(0f, s.BoostSecondsLeft);

            // Flat out with the wheel straight, it pulls left (towards the flat) and slows to its limp.
            s = Run(s, new CarInput(0f, 1f), Tuning.FlatTyreSeconds - 0.1f);
            Assert.True(s.FlatTyre);
            Assert.True(Angles.WrapSigned(s.Heading) < -1f, "pulled round to the left");
            Assert.Equal(Tuning.MaxSpeed * Tuning.FlatTyrePerformance, s.Velocity.Length, 1);

            // Then the tyre is good: no pull, and the car gets back up to its top speed.
            s = Run(s, new CarInput(0f, 1f), 0.2f);
            Assert.False(s.FlatTyre);
            Assert.Equal(0, s.FlatSide);
            float heading = s.Heading;
            s = Run(s, new CarInput(0f, 1f), 5f);
            Assert.Equal(heading, s.Heading, 4);
            Assert.Equal(Tuning.MaxSpeed, s.Velocity.Length, 1);
        }

        [Fact]
        public void OilSendsTheCarSkatingOnTheWayItWasGoingAndSlewingRoundUntilItsTyresBiteAgain()
        {
            var s = new CarState { Velocity = new Vec3(0f, 0f, 20f), BoostSpeed = 8f, BoostSecondsLeft = 1f, Drifting = true, DriftDirection = 1, DriftSeconds = 2f };
            s = CarModel.Slip(s, Tuning, 1);
            Assert.True(s.Slipping);
            Assert.False(s.Drifting);
            Assert.Equal(0f, s.BoostSecondsLeft);

            // Braking hard all the way, it skates on the way it was going, slewing round to the right as it goes, where
            // on good tyres it would have stopped and be backing away.
            var braking = new CarInput(0f, -1f);
            Assert.True(Run(Moving(20f), braking, Tuning.SlipSeconds - 0.1f).Velocity.Z < 0f);
            s = Run(s, braking, Tuning.SlipSeconds - 0.1f);
            Assert.True(s.Slipping);
            Assert.True(s.Velocity.Z > 10f, $"skated on at {s.Velocity}");
            Assert.True(MathF.Abs(s.Velocity.X) < 0.2f * s.Velocity.Z, $"the way it was going: {s.Velocity}");
            Assert.True(Angles.WrapSigned(s.Heading) > 0.5f, $"slewed round to the right, to {s.Heading}");

            // Then its tyres bite: its slide is soon gripped away, and it goes where it points.
            s = Run(s, default, 0.6f);
            Assert.False(s.Slipping);
            float sideways = Vec3.Dot(s.Velocity, new Vec3(s.Forward.Z, 0f, -s.Forward.X));
            Assert.True(MathF.Abs(sideways) < 0.1f * s.Velocity.Length, $"gripping again at {s.Velocity}");
        }

        [Fact]
        public void OilSlewsTheCarToTheSideItIsGiven()
        {
            var left = Run(CarModel.Slip(Moving(20f), Tuning, -1), default, Tuning.SlipSeconds);
            var right = Run(CarModel.Slip(Moving(20f), Tuning, 1), default, Tuning.SlipSeconds);
            Assert.True(Angles.WrapSigned(left.Heading) < -0.5f);
            Assert.Equal(-Angles.WrapSigned(left.Heading), Angles.WrapSigned(right.Heading), 4);
        }

        [Fact]
        public void SteeringAgainstAFlatTyreHoldsTheLine()
        {
            var s = CarModel.PopTyre(Moving(15f), Tuning, 1);
            s = Run(s, new CarInput(-Tuning.FlatTyrePull, 1f), 2f);
            Assert.Equal(0f, s.Heading, 4);
            Assert.True(s.FlatTyre);
        }

        [Fact]
        public void BeingHitAgainDoesNotShortenASpin()
        {
            var s = CarModel.SpinOut(new CarState(), Tuning, wrongWayRound: false);
            s.SpinSecondsLeft = 2f;
            Assert.Equal(2f, CarModel.SpinOut(s, Tuning, wrongWayRound: false).SpinSecondsLeft);
        }

        [Fact]
        public void GasPullsAwayFromACarRollingBackSlowly()
        {
            // A slope (or a wall pushing back) takes a little forward speed away every physics step.
            var s = new CarState { Velocity = new Vec3(0f, 0f, -0.3f) };
            var gas = new CarInput(0f, 1f);
            for (int i = 0; i < 50; i++)
            {
                s = CarModel.Step(s, gas, grounded: true, Dt, Tuning);
                s.Velocity += new Vec3(0f, 0f, -0.1f);
            }

            Assert.True(s.Velocity.Z > 5f, $"expected the car to pull away, but its speed is {s.Velocity.Z}");
        }

        [Fact]
        public void BrakeReversesACarCreepingForwardSlowly()
        {
            var s = new CarState { Velocity = new Vec3(0f, 0f, 0.3f) };
            var reverse = new CarInput(0f, -1f);
            for (int i = 0; i < 50; i++)
            {
                s = CarModel.Step(s, reverse, grounded: true, Dt, Tuning);
                s.Velocity += new Vec3(0f, 0f, 0.1f);
            }

            Assert.True(s.Velocity.Z < -2f, $"expected the car to reverse, but its speed is {s.Velocity.Z}");
        }

        [Fact]
        public void BrakingWorksDuringABoost()
        {
            var s = Moving(Tuning.MaxSpeed);
            s.BoostSpeed = 8f;
            s.BoostSecondsLeft = 1.5f;
            s = Run(s, new CarInput(0f, -1f), 0.5f);
            Assert.Equal(Tuning.MaxSpeed - Tuning.Braking * 0.5f, ForwardSpeed(s), 1);
        }

        [Fact]
        public void BrakingAboveTopSpeedUsesFullBraking()
        {
            // Just after a boost ends: over the normal top speed with no boost left.
            var s = Moving(Tuning.MaxSpeed + 8f);
            for (int i = 0; i < 10; i++)
            {
                s = CarModel.Step(s, new CarInput(0f, -1f), true, Dt, Tuning);
            }

            Assert.Equal(Tuning.MaxSpeed + 8f - Tuning.Braking * Dt * 10, ForwardSpeed(s), 2);
        }

        [Fact]
        public void AWeakerBoostDoesNotCutAStrongerOneShort()
        {
            // Mid tier-3 boost at its top speed, the player releases a short (tier-1) drift.
            var s = Moving(Tuning.MaxSpeed + Tuning.BoostSpeeds[2]);
            s.BoostSpeed = Tuning.BoostSpeeds[2];
            s.BoostSecondsLeft = 1.2f;
            s = Run(s, new CarInput(1f, 1f, drift: true), Tuning.DriftTierSeconds[0] + 0.1f);
            Assert.Equal(1, s.DriftTier(Tuning));

            float before = ForwardSpeed(s);
            s = CarModel.Step(s, new CarInput(0f, 1f), true, Dt, Tuning);
            Assert.Equal(Tuning.BoostSpeeds[2], s.BoostSpeed);
            Assert.True(before - ForwardSpeed(s) < 0.5f, $"no sudden drop: {before} -> {ForwardSpeed(s)}");
        }

        [Fact]
        public void SpeedAboveABoostEasesOffRatherThanSnapping()
        {
            var s = Moving(Tuning.MaxSpeed + 11f);
            s.BoostSpeed = 5f;
            s.BoostSecondsLeft = 1f;
            var next = CarModel.Step(s, new CarInput(0f, 1f), true, Dt, Tuning);
            Assert.Equal(Tuning.MaxSpeed + 11f - Tuning.OverSpeedDeceleration * Dt, ForwardSpeed(next), 3);
        }

        [Fact]
        public void ReverseSpeedPastTheCapEasesOffRatherThanSnapping()
        {
            // A head-on bump knocks a car held on brake backwards faster than it can reverse.
            var brake = new CarInput(0f, -1f);
            var s = CarModel.Step(Moving(-12.5f), brake, true, Dt, Tuning);
            Assert.Equal(-12.5f + Tuning.OverSpeedDeceleration * Dt, ForwardSpeed(s), 3);

            s = Run(s, brake, 1f);
            Assert.Equal(-Tuning.MaxReverseSpeed, ForwardSpeed(s), 3);
        }

        [Fact]
        public void SlowingDownCancelsADriftWithoutBoost()
        {
            var s = Run(Moving(15f), new CarInput(1f, 0f, drift: true), 0.1f);
            Assert.True(s.Drifting);
            s = Run(s, new CarInput(1f, -1f, drift: true), 1.5f);
            Assert.False(s.Drifting);
            Assert.Equal(0f, s.BoostSecondsLeft);
        }

        [Fact]
        public void NoControlInTheAir()
        {
            var start = Moving(15f);
            start.Velocity = new Vec3(3f, 0f, 15f);
            var s = Run(start, new CarInput(1f, -1f), 0.5f, grounded: false);
            Assert.Equal(0f, s.Heading);
            Assert.Equal(start.Velocity, s.Velocity);

            var drifting = Run(Moving(15f), new CarInput(1f, 1f, drift: true), 1f);
            drifting = CarModel.Step(drifting, new CarInput(1f, 1f, drift: true), false, Dt, Tuning);
            Assert.False(drifting.Drifting);
            Assert.Equal(0f, drifting.BoostSecondsLeft);
        }

        [Fact]
        public void HandlingIsConsistentAcrossStepSizes()
        {
            var input = new CarInput(0.6f, 1f);
            var at50 = Run(Moving(10f), input, 2f, dt: 0.02f);
            var at100 = Run(Moving(10f), input, 2f, dt: 0.01f);
            Assert.True(Vec3.Distance(at50.Velocity, at100.Velocity) < 0.5f, $"{at50.Velocity} vs {at100.Velocity}");
            Assert.Equal(at50.Heading, at100.Heading, 1);
        }

        [Fact]
        public void HeadingStaysWrapped()
        {
            var s = Run(Moving(10f), new CarInput(1f, 1f), 10f);
            Assert.InRange(s.Heading, 0f, 2f * MathF.PI);
        }

        private static CarState Knocked(float speed, float yawRate)
        {
            var state = Moving(speed);
            state.KnockYawRate = yawRate;
            return state;
        }

        /// <summary>How far the way the car is travelling lags behind the way it points, in radians.</summary>
        private static float Slide(CarState s) => Angles.WrapSigned(s.Heading - Angles.Heading(s.Velocity));

        [Fact]
        public void AKnockTurnsTheCarThenDiesAway()
        {
            var s = Run(Knocked(20f, 2f), new CarInput(0f, 1f), 2f);

            // An exponential decay turns the car by the starting rate over the decay rate, all told.
            Assert.Equal(2f / Tuning.KnockYawDecay, Angles.WrapSigned(s.Heading), 1);
            Assert.True(Math.Abs(s.KnockYawRate) < 0.01f, $"still turning at {s.KnockYawRate} rad/s");
            Assert.True(Math.Abs(Slide(s)) < 0.01f, "and once it has stopped turning, grip has it driving where it points");
        }

        [Fact]
        public void AKnockSwingsTheCarBeforeItsMomentum()
        {
            var s = Run(Knocked(20f, 3f), default, 0.2f);
            Assert.True(Slide(s) > 0.05f, $"sliding by {Slide(s)} rad");
            Assert.True(Angles.Heading(s.Velocity) > 0.05f, "but already veering the way it was turned");
        }

        [Fact]
        public void AHardKnockBreaksTheTyresLoose()
        {
            var gripping = new CarTuning { KnockLooseYawRate = float.MaxValue };
            var loose = Knocked(20f, 3f);
            var held = loose;
            for (int i = 0; i < 10; i++)
            {
                loose = CarModel.Step(loose, default, true, Dt, Tuning);
                held = CarModel.Step(held, default, true, Dt, gripping);
            }

            Assert.Equal(loose.Heading, held.Heading, 5);
            Assert.True(Slide(loose) > Slide(held) + 0.02f, $"{Slide(loose)} vs {Slide(held)} rad");
        }

        [Fact]
        public void SteeringAgainstAKnockHoldsTheLine()
        {
            var letGo = Run(Knocked(20f, 2f), new CarInput(0f, 1f), 1f);
            var caught = Run(Knocked(20f, 2f), new CarInput(-1f, 1f), 0.3f);
            caught = Run(caught, new CarInput(0f, 1f), 0.7f);
            Assert.True(Math.Abs(Angles.WrapSigned(caught.Heading)) < Math.Abs(Angles.WrapSigned(letGo.Heading)) / 2f);
        }

        [Fact]
        public void AKnockTurnsACarInTheAirOrSpunOutToo()
        {
            var flying = CarModel.Step(Knocked(20f, 2f), default, false, Dt, Tuning);
            Assert.True(flying.Heading > 0f);

            var spinning = CarModel.SpinOut(Knocked(20f, -2f), Tuning, wrongWayRound: false);
            float before = spinning.Heading;
            spinning = CarModel.Step(spinning, default, true, Dt, Tuning);
            float spinOnly = Tuning.SpinTurns * 2f * MathF.PI * Dt / Tuning.SpinOutSeconds;
            Assert.True(Angles.WrapSigned(spinning.Heading - before) < spinOnly);
        }

        [Fact]
        public void ASquashedCarIsNotTurnedByAKnock()
        {
            var s = CarModel.Squash(new CarState(), Tuning);
            s.KnockYawRate = 2f;
            s = Run(s, default, Tuning.SquashSeconds + 0.5f);
            Assert.Equal(0f, s.Heading);
        }
    }
}
