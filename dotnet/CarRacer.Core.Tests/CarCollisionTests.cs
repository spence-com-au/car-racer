using System;
using System.Collections.Generic;
using CarRacer.Core.Driving;
using CarRacer.Core.Numerics;
using CarRacer.Core.Physics;
using Xunit;

namespace CarRacer.Core.Tests
{
    /// <summary>
    /// Two cars driven by <see cref="CarModel"/> into each other, each pushed and turned by its own
    /// <see cref="BumpMonitor"/> as the game does every physics step, wherever the car is simulated.
    /// </summary>
    public class CarCollisionTests
    {
        private const float Dt = 0.02f;

        private static readonly CarTuning Tuning = new CarTuning();

        private sealed class Car
        {
            public readonly BumpMonitor Monitor = new BumpMonitor();
            public byte Id;
            public Vec3 Position;
            public CarState State;
            public CarInput Input;
            public float Mass;
            public Footprint Footprint;
            public int Bumps;

            /// <summary>Where the car was when it first bumped another, if it has.</summary>
            public Vec3? FirstBumpedAt;

            public Car(
                byte id,
                Vec3 position,
                float speed,
                CarInput input = default,
                float heading = 0f,
                float mass = BumpMonitor.CarMass,
                Footprint? footprint = null)
            {
                Id = id;
                Position = position;
                State = new CarState { Heading = heading, Velocity = Angles.Forward(heading) * speed };
                Input = input;
                Mass = mass;
                Footprint = footprint ?? Footprint.Car;
            }

            public CarBody Body => new CarBody(Position, State.Velocity, Mass, State.Heading, Footprint);

            /// <summary>Which way the car points, from straight up the road (+Z), in radians: negative to the left.</summary>
            public float Heading => Angles.WrapSigned(State.Heading);

            /// <summary>Which way the car is going, the same way.</summary>
            public float Course => Angles.WrapSigned(Angles.Heading(State.Velocity));
        }

        private static void Drive(Car a, Car b, float seconds)
        {
            var bumps = new List<Bump>();
            int steps = (int)MathF.Round(seconds / Dt);
            for (int i = 0; i < steps; i++)
            {
                long now = i * (long)(Dt * 1000f);

                // Both look before either moves, as two phones (or the host, for two cars it simulates) would.
                var onA = Look(a, b, now, bumps);
                var onB = Look(b, a, now, bumps);
                Move(a, onA);
                Move(b, onB);
            }
        }

        private static BumpResponse Look(Car self, Car other, long now, List<Bump> bumps)
        {
            bumps.Clear();
            self.Monitor.Step(self.Id, self.Body, new[] { new OtherCar(other.Id, other.Body) }, now, bumps);
            if (bumps.Count == 0)
            {
                return default;
            }

            self.Bumps++;
            self.FirstBumpedAt ??= self.Position;
            return bumps[0].Self;
        }

        private static void Move(Car car, BumpResponse bump)
        {
            car.State.Velocity += bump.Impulse.Flattened / car.Mass;
            car.State.KnockYawRate += bump.Spin;
            car.State = CarModel.Step(car.State, car.Input, grounded: true, Dt, Tuning);
            car.Position += car.State.Velocity * Dt;
        }

        [Fact]
        public void RunningIntoOneSideOfACarsTailMakesItVeerAwayFromThatSide()
        {
            // Coming up behind at 24 m/s, half a car to the right of one doing 15.
            var ahead = new Car(1, Vec3.Zero, 15f);
            var behind = new Car(2, new Vec3(0.6f, 0f, -5f), 24f, new CarInput(0f, 1f));

            Drive(ahead, behind, 1.5f);

            Assert.True(ahead.Bumps > 0, "they met");
            Assert.True(ahead.Heading < -0.2f, $"turned left by {-ahead.Heading} rad");
            Assert.True(ahead.Course < -0.15f, $"and drove off to the left, by {-ahead.Course} rad");
        }

        [Fact]
        public void RunningSquareIntoACarsTailPushesItOnStraight()
        {
            var ahead = new Car(1, Vec3.Zero, 15f);
            var behind = new Car(2, new Vec3(0f, 0f, -5f), 24f, new CarInput(0f, 1f));

            Drive(ahead, behind, 1.5f);

            Assert.True(ahead.Bumps > 0, "they met");
            Assert.True(ahead.State.Velocity.Z > 15f, "pushed on");
            Assert.Equal(0f, ahead.Heading, 3);
            Assert.Equal(0f, ahead.Course, 3);
        }

        [Fact]
        public void SteeringIntoTheSideOfACarsTailSpinsItTowardsYou()
        {
            // Alongside on the right with its nose by the other's tail, steering in: a PIT.
            var target = new Car(1, Vec3.Zero, 20f);
            var pusher = new Car(2, new Vec3(1.8f, 0f, -2f), 20f, new CarInput(-0.5f, 0f));

            Drive(target, pusher, 1.5f);

            Assert.True(target.Bumps > 0, "they met");
            Assert.True(target.Heading > 0.3f, $"its tail went left, so it turned right by {target.Heading} rad");
            Assert.True(target.Course > 0.1f, $"and veered right, by {target.Course} rad");
        }

        [Fact]
        public void AHeadOnHitThroughTheMiddleTurnsNeitherCar()
        {
            var one = new Car(1, Vec3.Zero, 10f);
            var other = new Car(2, new Vec3(0f, 0f, 5f), 10f, heading: MathF.PI);

            Drive(one, other, 0.5f);

            Assert.True(one.Bumps > 0, "they met");
            Assert.True(one.State.Velocity.Z < 0f, "bounced back");
            Assert.Equal(0f, one.Heading, 4);
            Assert.Equal(MathF.PI, Math.Abs(other.Heading), 4);
        }

        [Fact]
        public void ACarRunningUpTheBackOfABusBumpsItWhereTheyLookToTouch()
        {
            var vehicle = Art.SillyVehicles.Bus;
            var bus = new Car(1, Vec3.Zero, 0f, mass: vehicle.Weight, footprint: vehicle.Footprint);
            var car = new Car(2, new Vec3(0f, 0f, -6f), 10f);

            Drive(bus, car, 0.5f);

            // The bus's drawn tail is 2.58 m behind its middle and a garage car's drawn nose 1.21 m ahead of its.
            Assert.True(bus.State.Velocity.Z > 0f, "the bus was shoved on");
            float apart = -car.FirstBumpedAt.Value.Z;
            Assert.InRange(apart, 2.58f + 1.21f - 0.05f, vehicle.Footprint.HalfLength + Footprint.Car.HalfLength);
        }

        [Fact]
        public void TwoHeavyCarsBounceApartAsHardAsTwoGarageCars()
        {
            float BounceOf(float mass)
            {
                var one = new Car(1, Vec3.Zero, 10f, mass: mass);
                var other = new Car(2, new Vec3(0f, 0f, 5f), 10f, heading: MathF.PI, mass: mass);
                Drive(one, other, 0.5f);
                Assert.True(one.Bumps > 0, "they met");
                return one.State.Velocity.Z;
            }

            float garage = BounceOf(BumpMonitor.CarMass);
            Assert.True(garage < 0f, "bounced back");
            Assert.Equal(garage, BounceOf(3f), 3);
        }

        [Fact]
        public void AHeavyCarHeadOnIntoALightOneDrivesOnAndThrowsItBack()
        {
            var tank = new Car(1, Vec3.Zero, 10f, mass: 3f);
            var buggy = new Car(2, new Vec3(0f, 0f, 5f), 10f, heading: MathF.PI, mass: 0.6f);

            Drive(tank, buggy, 0.5f);

            Assert.True(tank.Bumps > 0, "they met");
            Assert.True(tank.State.Velocity.Z > 0f, $"the tank drove on at {tank.State.Velocity.Z} m/s");
            float buggyBack = buggy.State.Velocity.Z;
            Assert.True(buggyBack > tank.State.Velocity.Z, $"the buggy went back at {buggyBack} m/s");
        }
    }
}
