using CarRacer.Core.Driving;
using CarRacer.Core.Numerics;
using CarRacer.Core.Track;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class PitStopTests
    {
        private const float Dt = 0.02f;

        private static PitLane Lane => TrackCatalog.Layouts[0].PitLane;

        /// <summary>A car's sphere in the middle of the lane, <paramref name="along"/> metres past its entry.</summary>
        private static Vec3 InLane(float along) => Lane.CentreAt(Lane.Entry + along) + new Vec3(0f, 0.6f, 0f);

        private static Vec3 InBox => InLane(Lane.BoxStart + PitLane.BoxLength / 2f);

        private static CarDamage Damaged(float value)
        {
            var damage = new CarDamage { MendsItself = false };
            damage.Add(value);
            return damage;
        }

        [Fact]
        public void TheLaneHoldsACarToItsLimitAndTheRoadDoesNot()
        {
            var stop = new PitStop();
            var damage = Damaged(0f);
            stop.Step(Lane, InLane(PitLane.MouthLength + 1f), 20f, damage, Dt);
            Assert.True(stop.InLane);
            Assert.False(stop.Holding);
            Assert.Equal(PitLane.SpeedLimit, stop.SpeedLimit);
            Assert.Equal("Pit lane: 43 km/h", stop.Text);

            var road = Lane.Road(PitLane.MouthLength + 1f).Position + new Vec3(0f, 0.6f, 0f);
            stop.Step(Lane, road, 20f, damage, Dt);
            Assert.False(stop.InLane);
            Assert.Equal(float.PositiveInfinity, stop.SpeedLimit);
            Assert.Equal(string.Empty, stop.Text);

            stop.Step(null, InBox, 20f, damage, Dt);
            Assert.False(stop.InLane, "with the pits closed there is no lane");
            Assert.Equal(float.PositiveInfinity, stop.SpeedLimit);
        }

        [Fact]
        public void ACarInTheLaneWhenThePitsCloseIsMovedOutOnce()
        {
            var stop = new PitStop();
            var damage = Damaged(0.5f);
            Assert.Null(stop.WalledIn(Lane, InBox));
            stop.Step(Lane, InBox, 0f, damage, Dt);
            stop.Step(Lane, InBox, 0f, damage, Dt);
            Assert.True(stop.Servicing);
            Assert.Null(stop.WalledIn(Lane, InBox));

            var way = stop.WalledIn(null, InBox);
            Assert.NotNull(way);
            Assert.False(Lane.Locate(way.Value.Position + new Vec3(0f, 0.6f, 0f)).PastEdge);
            stop.Step(null, InBox, 0f, damage, Dt);
            Assert.False(stop.Holding, "let go as it is moved");
            Assert.Equal(0.5f, damage.Value, 1);
            Assert.Null(stop.WalledIn(null, InBox));
        }

        [Fact]
        public void ACarOutOfTheLaneStaysPutWhenThePitsOpenOrClose()
        {
            var stop = new PitStop();
            var road = Lane.Road(Lane.BoxStart).Position + new Vec3(0f, 0.6f, 0f);
            Assert.Null(stop.WalledIn(null, road));
            Assert.Null(stop.WalledIn(Lane, road));
            Assert.Null(stop.WalledIn(null, road));

            // The lane opening round a car shuts nothing in.
            Assert.Null(stop.WalledIn(Lane, InBox));
        }

        [Fact]
        public void AnUndamagedCarDrivesThroughTheBox()
        {
            var stop = new PitStop();
            var damage = Damaged(0f);
            Assert.False(stop.Step(Lane, InBox, 1f, damage, Dt));
            Assert.False(stop.Step(Lane, InBox, 0f, damage, Dt));
            Assert.False(stop.Holding);
            Assert.False(stop.Servicing);
            Assert.Equal(PitLane.SpeedLimit, stop.SpeedLimit);
        }

        [Fact]
        public void ADamagedCarIsStoppedInTheBoxMendedThenLetGo()
        {
            var stop = new PitStop();
            var damage = Damaged(0.5f);
            Assert.False(stop.Step(Lane, InLane(PitLane.MouthLength + 1f), 12f, damage, Dt));
            Assert.False(stop.Holding, "not before the box");

            Assert.False(stop.Step(Lane, InBox, 12f, damage, Dt));
            Assert.True(stop.Holding);
            Assert.False(stop.Servicing, "the crew wait for the car to stop");
            Assert.Equal(0f, stop.SpeedLimit);
            Assert.Equal("Pit stop", stop.Text);

            Assert.False(stop.Step(Lane, InBox, PitStop.StoppedSpeed, damage, Dt));
            Assert.True(stop.Servicing);
            float seconds = PitStop.BaseSeconds + PitStop.SecondsPerDamage * 0.5f;
            Assert.Equal(seconds, stop.SecondsLeft, 4);
            Assert.Equal("Pit stop 3", stop.Text);

            // Mended steadily: halfway through, half the damage is gone.
            float elapsed = 0f;
            for (; elapsed < seconds / 2f - Dt / 2f; elapsed += Dt)
            {
                Assert.False(stop.Step(Lane, InBox, 0f, damage, Dt));
            }

            Assert.Equal(0.25f, damage.Value, 2);
            Assert.True(stop.Holding);

            bool released = false;
            for (int i = 0; i < 200 && !released; i++)
            {
                released = stop.Step(Lane, InBox, 0f, damage, Dt);
            }

            Assert.True(released);
            Assert.Equal(0f, damage.Value);
            Assert.False(stop.Holding);
            Assert.Equal(PitLane.SpeedLimit, stop.SpeedLimit);

            // Hit again on the way out, it isn't stopped a second time until it has left the lane.
            damage.Add(0.25f);
            Assert.False(stop.Step(Lane, InBox, 1f, damage, Dt));
            Assert.False(stop.Holding);

            stop.Step(Lane, Lane.Road(0f).Position, 12f, damage, Dt);
            stop.Step(Lane, InBox, 1f, damage, Dt);
            Assert.True(stop.Holding, "next time round it is stopped again");
        }

        [Fact]
        public void AWreckTakesTheLongestStopAndClearingForgetsIt()
        {
            var stop = new PitStop();
            var damage = Damaged(1f);
            stop.Step(Lane, InBox, 0f, damage, Dt);
            Assert.Equal(PitStop.BaseSeconds + PitStop.SecondsPerDamage, stop.SecondsLeft, 4);

            stop.Clear();
            Assert.False(stop.Holding);
            Assert.False(stop.Servicing);
            Assert.False(stop.InLane);
        }

        [Theory]
        [InlineData(0.6f, 0, 3, true)]
        [InlineData(0.5f, 1, 3, true)]
        [InlineData(0.4f, 0, 3, false)]
        [InlineData(0.9f, 2, 3, false)]
        [InlineData(0.9f, 0, 1, false)]
        public void ABotPitsWhenBadlyDamagedUnlessOnItsLastLap(float damage, int laps, int lapCount, bool pits)
        {
            Assert.Equal(pits, PitStop.BotWants(damage, laps, lapCount));
        }
    }
}
