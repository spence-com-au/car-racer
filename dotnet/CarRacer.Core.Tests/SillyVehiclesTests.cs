using System;
using System.IO;
using System.Linq;
using CarRacer.Core.Art;
using CarRacer.Core.Driving;
using CarRacer.Core.Numerics;
using CarRacer.Core.Physics;
using CarRacer.Core.Session;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class SillyVehiclesTests
    {
        public static TheoryData<string> Vehicles()
        {
            var data = new TheoryData<string>();
            foreach (var vehicle in SillyVehicles.All)
            {
                data.Add(vehicle.Name);
            }

            return data;
        }

        [Fact]
        public void TheSillyVehiclesAreDealtRoundTheLobby()
        {
            var names = SillyVehicles.All.Select(CarModels.DisplayName);
            Assert.Equal(new[] { "Golf buggy", "Army tank", "Semi trailer", "Toilet", "Bus" }, names);
            Assert.Equal(LobbyRoster.SillyVehicleCount, SillyVehicles.All.Length);

            // The first five players, bots too, get different vehicles whatever their cars; a sixth matches the first.
            var roster = new LobbyRoster();
            roster.Add("Host", isHost: true, new CarChoice(3, 0));
            roster.Add("Alice", car: new CarChoice(3, 1));
            for (int i = roster.Count; i < LobbyRoster.MaxPlayers; i++)
            {
                roster.AddBot();
            }

            var dealt = roster.Players
                .Select(p => SillyVehicles.BodyFor(p.BodyIndex, p.SillyVehicle, silly: true))
                .ToList();
            Assert.Equal(LobbyRoster.MaxPlayers, dealt.Count);
            Assert.Equal(SillyVehicles.All, dealt.Take(SillyVehicles.All.Length));
            Assert.Same(dealt[0], dealt[5]);
        }

        [Fact]
        public void APlayerDrivesTheirSillyVehicleWhileTheyAreOutUnlessTheyPickedTheirOwnCar()
        {
            Assert.Same(CarModels.ForIndex(4), SillyVehicles.BodyFor(4, 1, silly: false));
            Assert.Same(SillyVehicles.ArmyTank, SillyVehicles.BodyFor(4, 1, silly: true));
            Assert.Same(CarModels.ForIndex(4), SillyVehicles.BodyFor(4, CarChoice.OwnCar, silly: true));
            byte stray = LobbyRoster.SillyVehicleCount + 1;
            Assert.Same(SillyVehicles.ArmyTank, SillyVehicles.BodyFor(4, stray, silly: true));
        }

        [Fact]
        public void EachHandlesFairlyButTheTankIsHeaviestAndTheBuggyLightest()
        {
            Assert.All(SillyVehicles.All, v => Assert.Equal(CarStats.Total, v.Stats.Sum));
            Assert.All(CarModels.Bodies, b => Assert.Equal(1f, b.Weight));
            Assert.True(SillyVehicles.GolfBuggy.Weight < 1f);
            Assert.True(SillyVehicles.SemiTrailer.Weight > 1f);
            Assert.True(SillyVehicles.ArmyTank.Weight > SillyVehicles.SemiTrailer.Weight);
            float lightest = SillyVehicles.GolfBuggy.Weight;
            float heaviest = SillyVehicles.ArmyTank.Weight;
            Assert.All(SillyVehicles.All, v => Assert.InRange(v.Weight, lightest, heaviest));
            Assert.Equal(SillyVehicles.SemiTrailer.Stats.TopSpeed, SillyVehicles.All.Max(v => v.Stats.TopSpeed));
            Assert.Equal(SillyVehicles.GolfBuggy.Stats.Steering, SillyVehicles.All.Max(v => v.Stats.Steering));
        }

        [Fact]
        public void TheyAreBuiltInCodeUnderNamesNoGarageBodyHas()
        {
            Assert.All(SillyVehicles.All, v => Assert.NotNull(v.Build));
            Assert.All(CarModels.Bodies, b => Assert.Null(b.Build));
            var names = SillyVehicles.All.Select(v => v.Name).Concat(CarModels.Bodies.Select(b => b.Name)).ToList();
            Assert.Equal(names.Count, names.Distinct().Count());
        }

        [Theory]
        [MemberData(nameof(Vehicles))]
        public void EachSitsOnTheGroundFacingForwardAndLowEnoughToSeeOver(string name)
        {
            var vehicle = SillyVehicles.All.Single(v => v.Name == name);
            var model = vehicle.Build();
            Assert.Equal(1f, vehicle.Scale);
            Assert.Equal(0f, model.Min.Y, 3);
            Assert.InRange(model.Max.Y, 1f, 1.7f);
            Assert.InRange(model.Max.X - model.Min.X, 1.1f, 1.85f);
            Assert.InRange(model.Max.Z - model.Min.Z, 2.2f, 5.5f);

            // Left and right alike, and about the middle front to back, so the sphere is under it.
            Assert.Equal(-model.Min.X, model.Max.X, 2);
            Assert.InRange(model.Min.Z + model.Max.Z, -1f, 1f);
        }

        [Theory]
        [MemberData(nameof(Vehicles))]
        public void EachBumpsAsBigAsItIsDrawn(string name)
        {
            var vehicle = SillyVehicles.All.Single(v => v.Name == name);
            var model = vehicle.Build();
            var footprint = vehicle.Footprint;

            // Out to its sides and ends or a little past, as a garage car's is, but for the tank's gun barrel.
            Assert.InRange(footprint.HalfWidth, model.Max.X - 0.01f, model.Max.X + 0.15f);
            float nearerEnd = MathF.Min(-model.Min.Z, model.Max.Z);
            float fartherEnd = MathF.Max(-model.Min.Z, model.Max.Z);
            Assert.InRange(footprint.HalfLength, nearerEnd, fartherEnd + 0.15f);
            if (vehicle != SillyVehicles.ArmyTank)
            {
                Assert.True(footprint.HalfLength >= fartherEnd, $"{name}'s ends are inside it");
            }
        }

        [Fact]
        public void GarageCarsAndTheSmallVehiclesShareAFootprint()
        {
            Assert.All(CarModels.Bodies, b => Assert.Equal(Footprint.Car, b.Footprint));
            Assert.Equal(Footprint.Car, SillyVehicles.GolfBuggy.Footprint);
            Assert.Equal(Footprint.Car, SillyVehicles.Toilet.Footprint);
            Assert.Equal(1f, Footprint.Car.TurnResistance);
            Assert.True(SillyVehicles.Bus.Footprint.TurnResistance > 3f);
        }

        [Fact]
        public void TheGarageTurntableStandsBackForTheLongVehiclesOnly()
        {
            foreach (var body in CarModels.Bodies)
            {
                var model = ObjModel.Parse(File.ReadAllText(ModelFiles.Resolve(body.Name + ".obj.bytes")));
                Assert.Equal(1f, Turntable.CameraDistance(model.Min, model.Max, body.Scale));
            }

            float Distance(Art.CarModel vehicle)
            {
                var model = vehicle.Build();
                return Turntable.CameraDistance(model.Min, model.Max, vehicle.Scale);
            }

            Assert.Equal(1f, Distance(SillyVehicles.GolfBuggy));
            Assert.Equal(1f, Distance(SillyVehicles.Toilet));
            Assert.InRange(Distance(SillyVehicles.ArmyTank), 1.3f, Distance(SillyVehicles.Bus));
            Assert.InRange(Distance(SillyVehicles.Bus), 1.5f, Distance(SillyVehicles.SemiTrailer));

            // The reach is from the turntable's middle, which the model turns round, not from its own.
            var ahead = new Vec3(0f, 1f, 2f * Turntable.CarReach);
            Assert.Equal(2f, Turntable.CameraDistance(Vec3.Zero, ahead, 1f), 3);
            Assert.Equal(1f, Turntable.CameraDistance(Vec3.Zero, ahead, 0.5f), 3);
        }

        [Theory]
        [MemberData(nameof(Vehicles))]
        public void EveryFaceFacesOutwardAsTheFilesDo(string name)
        {
            // Its wheels are a part of their own, which a boat leaves off.
            var model = SillyVehicles.All.Single(v => v.Name == name).Build();
            Assert.Equal(new[] { "body", "wheels" }, model.Parts.Select(p => p.Name));
            foreach (var part in model.Parts)
            {
                Assert.Equal(part.Positions.Count, part.Normals.Count);
                Assert.Equal(part.Positions.Count, part.Uvs.Count);
                Assert.Equal(0, part.Triangles.Count % 3);
                for (int i = 0; i < part.Triangles.Count; i += 3)
                {
                    var a = part.Positions[part.Triangles[i]];
                    var b = part.Positions[part.Triangles[i + 1]];
                    var c = part.Positions[part.Triangles[i + 2]];

                    // Clockwise seen from outside, as ObjModelTests.RewindsTrianglesSoTheyStillFaceOutward has it.
                    var facing = Vec3.Cross(b - a, c - a);
                    Assert.True(
                        Vec3.Dot(facing, part.Normals[part.Triangles[i]]) > 0f,
                        $"triangle {i / 3} of {name}'s {part.Name}");
                }
            }
        }

        [Theory]
        [MemberData(nameof(Vehicles))]
        public void EachIsDrawnInWholePaletteCellsWithSomeOfItInThePlayersPaint(string name)
        {
            var vehicle = SillyVehicles.All.Single(v => v.Name == name);
            var uvs = vehicle.Build().Parts.SelectMany(p => p.Uvs).ToList();
            foreach (var uv in uvs)
            {
                // The middle of a cell, well clear of its neighbours however the texture is filtered.
                Assert.Equal(0.5f, uv.X * CarModels.PaletteCells % 1f, 3);
                Assert.Equal(0.5f, uv.Y * CarModels.PaletteCells % 1f, 3);
            }

            var paint = vehicle.Paint;
            bool Painted(Vec2 uv) => uv.X >= paint.UMin && uv.X < paint.UMax && uv.Y >= paint.VMin && uv.Y < paint.VMax;
            Assert.Contains(uvs, Painted);
            Assert.Contains(uvs, uv => !(uv.X >= paint.UMin && uv.X < paint.UMax));
        }
    }
}
