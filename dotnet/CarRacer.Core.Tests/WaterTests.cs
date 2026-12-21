using System;
using System.IO;
using System.Linq;
using CarRacer.Core.Art;
using CarRacer.Core.Driving;
using CarRacer.Core.Numerics;
using CarRacer.Core.Track;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class WaterTests
    {
        public static TheoryData<string> Bodies()
        {
            var names = new TheoryData<string>();
            foreach (var body in CarModels.Bodies.Concat(SillyVehicles.All))
            {
                names.Add(body.Name);
            }

            return names;
        }

        [Theory]
        [MemberData(nameof(Bodies))]
        public void EveryBodyRidesInAHullInItsOwnPaint(string name)
        {
            var body = CarModels.Bodies.Concat(SillyVehicles.All).Single(b => b.Name == name);
            var car = body.Build != null
                ? body.Build()
                : ObjModel.Parse(File.ReadAllText(ModelFiles.Resolve(name + ".obj.bytes")));
            var boat = Boat.Build(car, body.Paint);

            // Its wheels go, and the rest keeps its UVs, so it is painted as before.
            var kept = car.Parts.Where(p => !Boat.IsWheel(p) && p.Positions.Count > 0).ToList();
            Assert.Contains(car.Parts, Boat.IsWheel);
            Assert.Equal(kept.Select(p => p.Name).Append("hull"), boat.Parts.Select(p => p.Name));
            for (int i = 0; i < kept.Count; i++)
            {
                Assert.Equal(kept[i].Uvs, boat.Parts[i].Uvs);
            }

            // The hull's paint is the body's own strip, recoloured to its player's colour.
            var hull = boat.Parts.Last();
            var paint = body.Paint;
            Assert.Contains(
                hull.Uvs, uv => uv.X > paint.UMin && uv.X < paint.UMax && uv.Y > paint.VMin && uv.Y < paint.VMax);

            // It reaches below the water line, where the wheels stood, with its bow ahead of the car and the whole boat
            // about where the car was.
            var carBody = kept.SelectMany(p => p.Positions).ToList();
            var boatBody = boat.Parts.Take(kept.Count).SelectMany(p => p.Positions).ToList();
            float length = car.Max.Z - car.Min.Z;
            Assert.True(hull.Positions.Min(p => p.Y) < 0f);
            Assert.True(hull.Positions.Max(p => p.Z) > boatBody.Max(p => p.Z) + 0.2f * length);
            float centre = (car.Min.Z + car.Max.Z) / 2f;
            Assert.InRange((boat.Min.Z + boat.Max.Z) / 2f, centre - 0.1f * length, centre + 0.1f * length);
            Assert.Equal(carBody.Max(p => p.Y), boatBody.Max(p => p.Y), 3);

            // The hull's sides rise above where the wheels reached, so no empty arch shows over them, and nothing of
            // the car pokes out through them.
            float gunwale = Boat.GunwaleHeight(car);
            float beam = hull.Positions.Max(p => p.X);
            Assert.True(gunwale > car.Parts.Where(Boat.IsWheel).SelectMany(p => p.Positions).Max(p => p.Y));
            Assert.Equal(gunwale, hull.Positions.Where(p => p.X == beam).Max(p => p.Y), 3);
            Assert.All(
                boatBody.Where(p => p.Y < gunwale), p => Assert.True(Math.Abs(p.X) < 0.9f * beam, $"{name}: {p}"));

            // Over the car the hull is open down to the cockpit's deck, so even a race car, no taller than its wheels,
            // shows from above.
            float deck = Boat.DeckShare * carBody.Max(p => p.Y);
            float front = boatBody.Max(p => p.Z) - 0.01f;
            float back = boatBody.Min(p => p.Z) + 0.01f;
            for (int i = 0; i < hull.Triangles.Count; i += 3)
            {
                var corners = hull.Triangles.Skip(i).Take(3).Select(t => hull.Positions[t]).ToList();
                var middle = (corners[0] + corners[1] + corners[2]) / 3f;
                if (Math.Abs(middle.X) < 0.5f * beam && middle.Z > back && middle.Z < front)
                {
                    Assert.True(middle.Y <= deck + 0.001f, $"{name}: a face of the hull over the car at {middle}");
                }
            }
        }

        [Fact]
        public void ABoatSwingsItsTailOutThroughATurnThatACarCarves()
        {
            float MostSlide(float gripShare)
            {
                var tuning = new CarTuning();
                var state = new CarState { Velocity = new Vec3(0f, 0f, 20f) };
                float most = 0f;
                for (int i = 0; i < 100; i++)
                {
                    state = Driving.CarModel.Step(
                        state, new CarInput(1f, 1f), grounded: true, 0.02f, tuning, gripShare: gripShare);
                    var right = new Vec3(state.Forward.Z, 0f, -state.Forward.X);
                    most = Math.Max(most, Math.Abs(Vec3.Dot(state.Velocity.Normalized, right)));
                }

                return most;
            }

            Assert.True(MostSlide(1f) < 0.01f);
            Assert.InRange(MostSlide(WaterRules.GripShare), 0.05f, 0.3f);
        }

        [Fact]
        public void ABoatUnderWayLeavesAWakeWithoutSliding()
        {
            Assert.Equal(0f, SkidMarks.Wake(new Vec3(0f, 0f, SkidMarks.MinSpeed)));
            Assert.InRange(SkidMarks.Wake(new Vec3(0f, -5f, 10f)), 0.2f, 0.8f);
            Assert.Equal(1f, SkidMarks.Wake(new Vec3(SkidMarks.WakeSpeed, 0f, 0f)));
            Assert.Equal(1f, SkidMarks.Wake(new Vec3(30f, 0f, 0f)));
        }

        [Fact]
        public void OnTheWaterACarLeavesAWakeAndElsewhereSkidMarks()
        {
            var water = new Vec3(WaterRules.EndX - 500f, 0f, 0f);
            var land = new Vec3(0f, 0f, 0f);
            var straightOn = new Vec3(0f, 0f, 12f);
            Assert.Equal(SkidMarks.Wake(straightOn), SkidMarks.Trail(water, 0f, straightOn, drifting: false));
            Assert.True(SkidMarks.Trail(water, 0f, straightOn, drifting: false) > 0f);
            Assert.Equal(0f, SkidMarks.Trail(land, 0f, straightOn, drifting: false));
            Assert.Equal(SkidMarks.DriftSlide, SkidMarks.Trail(land, 0f, straightOn, drifting: true));
            Assert.Equal(SkidMarks.Wake(straightOn), SkidMarks.Trail(water, 0f, straightOn, drifting: true));
        }

        [Fact]
        public void OnlyTheWaterTakesAwayGrip()
        {
            Assert.Equal(WaterRules.GripShare, WaterRules.GripAt(new Vec3(WaterRules.EndX - 1f, 0f, 0f)));
            Assert.Equal(1f, WaterRules.GripAt(Vec3.Zero));
            Assert.Equal(1f, WaterRules.GripAt(new Vec3(3000f, 0f, 0f)));
        }

        [Fact]
        public void ABoatBobsGentlyAndRaisesItsBowWithSpeed()
        {
            for (float t = 0f; t < 20f; t += 0.1f)
            {
                var idle = WaterRules.Ride(t, 0f, 0f);
                Assert.InRange(idle.Lift, -WaterRules.Heave, WaterRules.Heave);
                Assert.InRange(idle.RollDegrees, -WaterRules.RockDegrees, WaterRules.RockDegrees);
                Assert.InRange(idle.BowUpDegrees, -1f, 1f);
                Assert.Equal(idle.BowUpDegrees + WaterRules.BowLiftDegrees, WaterRules.Ride(t, 1f, 0f).BowUpDegrees, 3);
                Assert.Equal(WaterRules.Ride(t, 1f, 0f), WaterRules.Ride(t, 2f, 0f));
            }

            // Each boat rides its own way, so a grid of them don't bob in step.
            Assert.NotEqual(WaterRules.Ride(1f, 0f, 0f), WaterRules.Ride(1f, 0f, 2f));
        }

        [Fact]
        public void TheSwellsDriftSlowlyAndTheRipplesFasterWithinATile()
        {
            Assert.Equal((new Vec2(0f, 0f), new Vec2(0f, 0f)), WaterRules.Drift(0f));
            var (swell, ripples) = WaterRules.Drift(1f);

            // A second in, an offset just under 1 is a short step back across the wrap.
            float Unwrap(float offset) => offset > 0.5f ? offset - 1f : offset;
            ripples = new Vec2(Unwrap(ripples.X), Unwrap(ripples.Y));
            float swellSpeed = MathF.Sqrt(swell.X * swell.X + swell.Y * swell.Y);
            float rippleSpeed = MathF.Sqrt(ripples.X * ripples.X + ripples.Y * ripples.Y);
            Assert.InRange(swellSpeed, 0.001f, 0.01f);
            Assert.True(rippleSpeed > 10f * swellSpeed, $"ripples {ripples}, swell {swell}");

            // Hours in, each is still within a tile, where a float keeps its precision.
            for (float t = 0f; t < 36000f; t += 97.3f)
            {
                var drift = WaterRules.Drift(t);
                foreach (float offset in new[] { drift.Swell.X, drift.Swell.Y, drift.Ripples.X, drift.Ripples.Y })
                {
                    Assert.InRange(offset, 0f, 1f);
                }
            }
        }
    }
}
