using System;
using System.Collections.Generic;
using CarRacer.Core.Driving;
using CarRacer.Core.Net;
using CarRacer.Core.Numerics;
using CarRacer.Core.Physics;
using Xunit;

namespace CarRacer.Core.Tests
{
    /// <summary>
    /// Two cars driven by <see cref="CarModel"/> into each other, each on its own phone as the game plays it (design
    /// doc §2.2): a phone bumps its car off the other where its <see cref="RemoteCarPredictor"/> shows it, from states
    /// sent 30 times a second that arrive a latency late, and pushes the other there too, which its own phone does
    /// when it sees the contact. A bump's fallback goes to the other phone. Compared with one phone simulating both.
    /// </summary>
    public class TwoPhoneCollisionTests
    {
        private const long StepMs = 20;
        private const float Dt = StepMs / 1000f;
        private const float SendSeconds = 1f / 30f;

        private static readonly CarTuning Tuning = new CarTuning();

        private sealed class Car
        {
            public readonly BumpMonitor Monitor = new BumpMonitor();
            public readonly RemoteCarPredictor Other = new RemoteCarPredictor();
            public readonly List<(long At, CarStateMessage State, HitMessage Hit)> Inbox =
                new List<(long, CarStateMessage, HitMessage)>();

            public byte Id;
            public Vec3 Position;
            public CarState State;
            public CarInput Input;
            public byte Pushes;
            public uint Sequence;
            public float SendTimer;

            /// <summary>Where this car's phone shows the other car, as of its last frame.</summary>
            public Vec3 OtherShownAt;

            public Car(byte id, Vec3 position, float speed, float throttle = 0f, float heading = 0f)
            {
                Id = id;
                Position = position;
                State = new CarState { Heading = heading, Velocity = Angles.Forward(heading) * speed };
                Input = new CarInput(0f, throttle);
            }

            public CarBody Body =>
                new CarBody(Position, State.Velocity, BumpMonitor.CarMass, State.Heading, Footprint.Car);

            public CarStateMessage Sent(long nowMs) => new CarStateMessage
            {
                PlayerId = Id,
                Sequence = ++Sequence,
                SentAtMs = nowMs,
                Position = Position,
                Velocity = State.Velocity,
                HeadingRadians = State.Heading,
                KnockYawRate = State.KnockYawRate,
                Pushes = Pushes,
            };
        }

        private static void OnOnePhone(Car a, Car b, float seconds)
        {
            var bumps = new List<Bump>();
            for (long now = 0; now < seconds * 1000f; now += StepMs)
            {
                var onA = Look(a, new OtherCar(b.Id, b.Body), now, bumps);
                var onB = Look(b, new OtherCar(a.Id, a.Body), now, bumps);
                Move(a, onA);
                Move(b, onB);
            }
        }

        private static void OnTwoPhones(Car a, Car b, float seconds, long latencyMs)
        {
            // Each phone has the other's state from a latency ago, as from then on.
            foreach (var (self, other) in new[] { (a, b), (b, a) })
            {
                var first = other.Sent(-latencyMs);
                first.Position -= first.Velocity * (latencyMs / 1000f);
                self.Other.OnState(first, 0, latencyMs);
                self.OtherShownAt = self.Other.UpdateDisplayPosition(0, latencyMs, 0f);
            }

            var bumps = new List<Bump>();
            for (long now = 0; now < seconds * 1000f; now += StepMs)
            {
                var onA = TakeMessagesAndLook(a, b, now, latencyMs, bumps);
                var onB = TakeMessagesAndLook(b, a, now, latencyMs, bumps);
                Move(a, onA);
                Move(b, onB);
                foreach (var (self, other) in new[] { (a, b), (b, a) })
                {
                    self.OtherShownAt = self.Other.UpdateDisplayPosition(now, latencyMs, Dt);
                    self.SendTimer += Dt;
                    if (self.SendTimer >= SendSeconds)
                    {
                        self.SendTimer -= SendSeconds;
                        other.Inbox.Add((now + latencyMs, self.Sent(now), null));
                    }
                }
            }
        }

        private static Bump? TakeMessagesAndLook(Car self, Car other, long now, long latencyMs, List<Bump> bumps)
        {
            foreach (var (at, state, hit) in self.Inbox.FindAll(message => message.At <= now))
            {
                if (state != null)
                {
                    self.Other.OnState(state, now, latencyMs);
                }
                else if (self.Monitor.OnHit(hit, self.Id, now, out var response))
                {
                    Push(self, response, felt: true);
                }
            }

            self.Inbox.RemoveAll(message => message.At <= now);
            var seen = new OtherCar(
                other.Id, self.OtherShownAt, self.Other.Velocity, self.Other.Heading(now, latencyMs));
            var bump = Look(self, seen, now, bumps);
            if (bump is Bump b)
            {
                self.Other.Push(b.Other.Impulse / BumpMonitor.CarMass, b.Other.Spin, !b.Leaning, now);
                if (!b.Leaning)
                {
                    other.Inbox.Add((now + latencyMs, null, b.Fallback));
                }
            }

            return bump;
        }

        private static Bump? Look(Car self, OtherCar other, long now, List<Bump> bumps)
        {
            bumps.Clear();
            self.Monitor.Step(self.Id, self.Body, new[] { other }, now, bumps);
            return bumps.Count == 0 ? null : bumps[0];
        }

        private static void Move(Car car, Bump? bump)
        {
            if (bump is Bump b)
            {
                Push(car, b.Self, felt: !b.Leaning && b.Self.Impulse != Vec3.Zero);
                car.Position += b.Separation;
            }

            car.State = CarModel.Step(car.State, car.Input, grounded: true, Dt, Tuning);
            car.Position += car.State.Velocity * Dt;
        }

        private static void Push(Car car, BumpResponse response, bool felt)
        {
            car.State.Velocity += response.Impulse.Flattened / BumpMonitor.CarMass;
            car.State.KnockYawRate += response.Spin;
            if (felt)
            {
                car.State = CarModel.Shove(car.State);
                car.Pushes++;
            }
        }

        private static (Car A, Car B) RearEnd() =>
            (new Car(1, new Vec3(0f, 0f, -3f), 20f), new Car(2, Vec3.Zero, 0f));

        [Theory]
        [InlineData(40)]
        [InlineData(70)]
        public void ACarOnAnotherPhoneIsKnockedOnAsHardAsOnOne(long latencyMs)
        {
            var (a, b) = RearEnd();
            OnOnePhone(a, b, 1f);
            var (twoA, twoB) = RearEnd();
            OnTwoPhones(twoA, twoB, 1f, latencyMs);

            // Leaning on where the car was until its next state arrived would knock it on harder.
            Assert.Equal(b.State.Velocity.Z, twoB.State.Velocity.Z, 0.5f);
            Assert.Equal(a.State.Velocity.Z, twoA.State.Velocity.Z, 0.5f);
        }

        [Fact]
        public void CarsOnTwoPhonesHeadOnStopEachOtherAsOnOne()
        {
            static (Car, Car) HeadOn() =>
                (new Car(1, new Vec3(0f, 0f, -3f), 10f), new Car(2, Vec3.Zero, 10f, heading: MathF.PI));
            var (a, b) = HeadOn();
            OnOnePhone(a, b, 1f);
            var (twoA, twoB) = HeadOn();
            OnTwoPhones(twoA, twoB, 1f, 70);

            Assert.Equal(a.State.Velocity.Z, twoA.State.Velocity.Z, 0.3f);
            Assert.Equal(b.State.Velocity.Z, twoB.State.Velocity.Z, 0.3f);
        }

        [Fact]
        public void ACarOnAnotherPhoneIsShovedAlongNearlyAsFastAsOnOne()
        {
            // Nose to tail, the one behind flat out: it shoves the other along with it.
            static (Car, Car) NoseToTail() =>
                (new Car(1, new Vec3(0f, 0f, -2.62f), 8f, throttle: 1f), new Car(2, Vec3.Zero, 8f));
            var (a, b) = NoseToTail();
            OnOnePhone(a, b, 2f);
            var (twoA, twoB) = NoseToTail();
            OnTwoPhones(twoA, twoB, 2f, 70);

            // Without the leans shown at once, each phone leans its car on where the other was a latency ago, so the
            // one in front gets less of a shove than the one behind is held back by, and the pair gets going at under
            // half the speed. The rest is how its own driver speeds the shoving car up, which no state shows yet.
            Assert.InRange(twoB.State.Velocity.Z, 0.6f * b.State.Velocity.Z, b.State.Velocity.Z);
            Assert.InRange(twoA.State.Velocity.Z, 0.6f * a.State.Velocity.Z, a.State.Velocity.Z);
        }
    }
}
