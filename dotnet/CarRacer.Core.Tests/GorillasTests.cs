using System;
using System.Collections.Generic;
using System.Linq;
using CarRacer.Core.Numerics;
using CarRacer.Core.Track;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class GorillasTests
    {
        public static IEnumerable<object[]> Tracks =>
            Enumerable.Range(0, TrackCatalog.Count).Select(i => new object[] { i });

        private static TrackLayout Oval => TrackCatalog.Layouts[0];

        /// <summary>Where a car's sphere is centred when it sits on the road at <paramref name="spot"/>.</summary>
        private static Vec3 CarAt(Vec3 spot) => spot + new Vec3(0f, 0.6f, 0f);

        /// <summary>A time on the host's clock when <paramref name="gorilla"/>'s hammer lands.</summary>
        private static long ImpactTime(Gorilla gorilla) => 10 * Gorillas.PeriodMs + Gorillas.ImpactMs - gorilla.PhaseMs;

        [Fact]
        public void EveryTrackGetsTwoToFourGorillasSwingingOneAfterAnother()
        {
            foreach (var layout in TrackCatalog.Layouts)
            {
                var all = layout.Gorillas.All;
                Assert.InRange(all.Count, 2, 4);
                Assert.Equal(all.Count, all.Select(g => g.PhaseMs).Distinct().Count());
            }
        }

        [Fact]
        public void ThePlacementIsTheSameEveryTime()
        {
            foreach (var layout in TrackCatalog.Layouts)
            {
                var again = Gorillas.Place(layout).All;
                Assert.Equal(layout.Gorillas.All.Count, again.Count);
                for (int i = 0; i < again.Count; i++)
                {
                    Assert.Equal(layout.Gorillas.All[i].Stand, again[i].Stand);
                    Assert.Equal(layout.Gorillas.All[i].Strike, again[i].Strike);
                    Assert.Equal(layout.Gorillas.All[i].PhaseMs, again[i].PhaseMs);
                }
            }
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void AGorillaStandsOnTheGroundBesideItsRoadAndStrikesTheNearHalf(int track)
        {
            var layout = TrackCatalog.Layouts[track];
            var spline = layout.Spline;
            foreach (var gorilla in layout.Gorillas.All)
            {
                var road = spline.SampleAtDistance(spline.FindNearestDistance(gorilla.Strike));
                float strike = Vec3.Dot(gorilla.Strike - road.Position, road.Right);
                float stand = Vec3.Dot((gorilla.Stand - road.Position).Flattened, road.Right.Flattened.Normalized);
                string where = $"{layout.Definition.DisplayName} gorilla at {gorilla.Stand}";

                Assert.Equal(0f, gorilla.Stand.Y);
                Assert.Equal(Math.Sign(stand), Math.Sign(strike));
                Assert.True(Math.Abs(stand) > road.Width / 2f + 1f, $"{where} stands beyond the wall");
                float fromMiddle = Math.Abs(Math.Abs(strike) - road.Width / 4f);
                Assert.True(fromMiddle < 0.01f, $"{where} strikes the middle of its half");
                float clear = Math.Abs(strike) - Gorillas.StrikeRadius;
                Assert.True(clear > 0f, $"{where} leaves the far half to dodge into");
                Assert.True(Vec3.Dot(gorilla.Up, road.Up) > 0.999f);

                // Its hammer can't reach further than its own road: no other stretch is near where it stands.
                foreach (var other in spline.SampleEvenly(4f))
                {
                    if (spline.Gap(other.Distance, road.Distance) > 40f)
                    {
                        bool beside = Vec3.WithinFlat(gorilla.Stand, other.Position, other.Width / 2f + 5f);
                        Assert.False(beside, $"{where} is beside another stretch of road");
                    }
                }
            }
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void GorillasKeepClearOfTheStartTheBoxesAndEachOther(int track)
        {
            var layout = TrackCatalog.Layouts[track];
            var spline = layout.Spline;
            var distances = layout.Gorillas.All.Select(g => spline.FindNearestDistance(g.Strike)).ToList();
            foreach (float d in distances)
            {
                Assert.InRange(d, 30f, spline.Length - 40f);
                foreach (float row in layout.Definition.ItemBoxRows ?? Array.Empty<float>())
                {
                    float boxes = row * spline.Length;
                    string where = $"{layout.Definition.DisplayName} gorilla at {d:0} m by the boxes at {boxes:0} m";
                    Assert.True(spline.Gap(d, boxes) > 12f, where);
                }

                foreach (float other in distances.Where(o => o != d))
                {
                    Assert.True(spline.Gap(d, other) >= 70f);
                }
            }
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void GorillasKeepClearOfTheRampsAndPads(int track)
        {
            var layout = TrackCatalog.Layouts[track];
            var extras = layout.RampsAndBoosts;
            foreach (var gorilla in layout.Gorillas.All)
            {
                foreach (var pad in extras.Pads)
                {
                    Assert.False(Vec3.WithinFlat(gorilla.Strike, pad.Centre, 12f));
                }

                foreach (var ramp in extras.Ramps)
                {
                    // Not on the run-up, and not where a jump comes down.
                    float along = Vec3.Dot(gorilla.Strike - ramp.Centre, ramp.Forward);
                    bool clear = along < -25f || along > 55f || !Vec3.WithinFlat(gorilla.Strike, ramp.Centre, 60f);
                    Assert.True(clear, $"{layout.Definition.DisplayName} gorilla {along:0} m along a ramp");
                }
            }
        }

        [Theory]
        [MemberData(nameof(Tracks))]
        public void GorillasKeepClearOfThePitLane(int track)
        {
            var layout = TrackCatalog.Layouts[track];
            var pit = layout.PitLane;
            foreach (var gorilla in layout.Gorillas.All)
            {
                foreach (var spot in new[] { gorilla.Stand, gorilla.Strike })
                {
                    float along = pit.Along(layout.Spline.FindNearestDistance(spot));
                    Assert.InRange(along, pit.Length + 5f, layout.Spline.Length - 5f);
                }
            }
        }

        [Fact]
        public void TheHammerLiftsHoldsThenSlamsDown()
        {
            Assert.Equal(0f, Gorillas.Lift(0));
            Assert.Equal(1f, Gorillas.Lift(Gorillas.RaiseMs));
            Assert.Equal(1f, Gorillas.Lift(Gorillas.SlamMs));
            Assert.Equal(0f, Gorillas.Lift(Gorillas.ImpactMs));
            Assert.Equal(0f, Gorillas.Lift(Gorillas.PeriodMs - 1));

            for (long ms = 0; ms < Gorillas.RaiseMs; ms += 50)
            {
                Assert.True(Gorillas.Lift(ms + 50) >= Gorillas.Lift(ms), "rises");
            }

            // Falls faster and faster: further in the last half of the slam than the first.
            long middle = (Gorillas.SlamMs + Gorillas.ImpactMs) / 2;
            float secondHalf = Gorillas.Lift(middle) - Gorillas.Lift(Gorillas.ImpactMs - 1);
            float firstHalf = Gorillas.Lift(Gorillas.SlamMs) - Gorillas.Lift(middle);
            Assert.True(secondHalf > firstHalf);
        }

        [Fact]
        public void ThePatchLightsUpFromWhenTheHammerIsUpUntilItLands()
        {
            Assert.False(Gorillas.Warning(0));
            Assert.False(Gorillas.Warning(Gorillas.RaiseMs - 1));
            Assert.True(Gorillas.Warning(Gorillas.RaiseMs));
            Assert.True(Gorillas.Warning(Gorillas.ImpactMs - 1));
            Assert.False(Gorillas.Warning(Gorillas.ImpactMs));
        }

        [Fact]
        public void TheSwingRunsOnTheClockWhateverItReads()
        {
            var gorilla = Oval.Gorillas.All[1];
            Assert.Equal(Gorillas.ImpactMs, Gorillas.SwingMs(gorilla, ImpactTime(gorilla)));
            Assert.Equal(Gorillas.SwingMs(gorilla, 123), Gorillas.SwingMs(gorilla, 123 + 7 * Gorillas.PeriodMs));
            Assert.InRange(Gorillas.SwingMs(gorilla, -1), 0, Gorillas.PeriodMs - 1);
        }

        [Fact]
        public void AHammerCrushesACarUnderItOnceAsItLands()
        {
            var gorillas = Oval.Gorillas;
            for (int i = 0; i < gorillas.All.Count; i++)
            {
                var gorilla = gorillas.All[i];
                var car = CarAt(gorilla.Strike);
                long impact = ImpactTime(gorilla);
                Assert.Equal(i, gorillas.HitBy(car, impact - 20, impact));
                Assert.Equal(-1, gorillas.HitBy(car, impact - 40, impact - 20));
                Assert.Equal(-1, gorillas.HitBy(car, impact, impact + 20));

                // Checked every physics step, it lands once a swing, however the steps fall.
                for (long offset = 0; offset < 20; offset += 7)
                {
                    int hits = 0;
                    for (long ms = offset; ms < 3 * Gorillas.PeriodMs; ms += 20)
                    {
                        hits += gorillas.HitBy(car, impact + ms - 20, impact + ms) == i ? 1 : 0;
                    }

                    Assert.Equal(3, hits);
                }
            }
        }

        [Fact]
        public void ACarBesideThePatchOrFlyingOverItIsSpared()
        {
            var gorillas = Oval.Gorillas;
            var gorilla = gorillas.All[0];
            var road = Oval.Spline.SampleAtDistance(Oval.Spline.FindNearestDistance(gorilla.Strike));
            long impact = ImpactTime(gorilla);

            var onTheEdge = CarAt(gorilla.Strike + road.Forward * (Gorillas.StrikeRadius - 0.1f));
            var past = CarAt(gorilla.Strike + road.Forward * (Gorillas.StrikeRadius + 0.1f));
            float across = Vec3.Dot(gorilla.Strike - road.Position, road.Right);
            var farHalf = CarAt(gorilla.Strike - road.Right * (2f * across));
            var flying = CarAt(gorilla.Strike) + new Vec3(0f, 3f, 0f);

            Assert.Equal(0, gorillas.HitBy(onTheEdge, impact - 20, impact));
            Assert.Equal(-1, gorillas.HitBy(past, impact - 20, impact));
            Assert.Equal(-1, gorillas.HitBy(farHalf, impact - 20, impact));
            Assert.Equal(-1, gorillas.HitBy(flying, impact - 20, impact));
        }
    }
}
