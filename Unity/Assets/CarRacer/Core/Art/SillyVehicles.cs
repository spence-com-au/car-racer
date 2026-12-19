using System;
using CarRacer.Core.Driving;
using CarRacer.Core.Numerics;
using CarRacer.Core.Physics;

namespace CarRacer.Core.Art
{
    /// <summary>
    /// The silly vehicles (design doc §11): with the host's Vehicles rule on, every car is drawn as a golf buggy, an
    /// army tank, a semi trailer, a toilet or a bus instead of its garage body, painted in its player's colour. Which
    /// one is dealt from the player and their garage body, so every phone draws the same without being told, and
    /// changing car in the lobby changes vehicle. Each has its own handling ratings and <see cref="CarModel.Weight"/>:
    /// the buggy is nimble and gets knocked about, the tank shrugs off bumps and blasts, and the rest sit between
    /// them. They are built in code from boxes and cylinders, each face one flat cell of the cars' shared palette, to
    /// real sizes rather than the garage bodies' common length, and the tank, semi and bus bump with a
    /// <see cref="CarModel.Footprint"/> to match.
    /// </summary>
    public static class SillyVehicles
    {
        private const int CylinderSides = 12;

        // The paint strip the garage's race car uses, recoloured to each player's colour; and flat cells of the
        // palette.
        private static readonly UvRect Paint = UvRect.Cells(CarModels.PaletteCells, 13, 4, 1, 4);
        private static readonly Vec2 PaintLight = Cell(13, 4);
        private static readonly Vec2 PaintDark = Cell(13, 6);
        private static readonly Vec2 Glass = Cell(0, 0);
        private static readonly Vec2 Seat = Cell(2, 4);
        private static readonly Vec2 Tyre = Cell(2, 8);
        private static readonly Vec2 Steel = Cell(8, 8);
        private static readonly Vec2 Chrome = Cell(10, 8);
        private static readonly Vec2 White = Cell(12, 8);
        private static readonly Vec2 Red = Cell(4, 12);

        public static readonly CarModel GolfBuggy = new CarModel(
            "golf-buggy", Paint, 1f, new CarStats(topSpeed: 1, steering: 5, acceleration: 3), "Golf buggy",
            BuildGolfBuggy, weight: 0.6f);

        // Its footprint is round the hull: a bump off the thin gun barrel would come out of nowhere.
        public static readonly CarModel ArmyTank = new CarModel(
            "army-tank", Paint, 1f, new CarStats(topSpeed: 2, steering: 2, acceleration: 5), "Army tank", BuildArmyTank,
            weight: 3f, footprint: new Footprint(1.55f, 0.95f));

        public static readonly CarModel SemiTrailer = new CarModel(
            "semi-trailer", Paint, 1f, new CarStats(topSpeed: 5, steering: 1, acceleration: 3), "Semi trailer",
            BuildSemiTrailer, weight: 2f, footprint: new Footprint(2.8f, 0.8f));

        public static readonly CarModel Toilet = new CarModel(
            "toilet", Paint, 1f, new CarStats(topSpeed: 3, steering: 4, acceleration: 2), "Toilet", BuildToilet,
            weight: 1.2f);

        public static readonly CarModel Bus = new CarModel(
            "bus", Paint, 1f, new CarStats(topSpeed: 4, steering: 2, acceleration: 3), "Bus", BuildBus, weight: 2.5f,
            footprint: new Footprint(2.65f, 0.9f));

        public static readonly CarModel[] All = { GolfBuggy, ArmyTank, SemiTrailer, Toilet, Bus };

        /// <summary>
        /// The vehicle dealt to <paramref name="playerId"/> driving garage body <paramref name="bodyIndex"/>.
        /// </summary>
        public static CarModel For(int playerId, int bodyIndex) =>
            All[(((playerId + bodyIndex) % All.Length) + All.Length) % All.Length];

        /// <summary>
        /// The body <paramref name="playerId"/> drives: their garage pick (<paramref name="bodyIndex"/>), or, when the
        /// silly vehicles are out (<see cref="Race.EventCars.SillyVehiclesOut"/>), the vehicle dealt them for it.
        /// </summary>
        public static CarModel BodyFor(int playerId, int bodyIndex, bool silly) =>
            silly ? For(playerId, bodyIndex) : CarModels.ForIndex(bodyIndex);

        /// <summary>A two-seater with a white canopy on posts and a golf bag on the back.</summary>
        private static ObjModel BuildGolfBuggy()
        {
            var model = new Blocks();
            model.Box(new Vec3(-0.6f, 0.3f, -1.1f), new Vec3(0.6f, 0.65f, 1.1f), PaintDark, PaintLight);
            model.Box(new Vec3(-0.55f, 0.65f, 0.6f), new Vec3(0.55f, 0.85f, 1.1f), PaintDark, PaintLight);
            model.Box(new Vec3(-0.5f, 0.65f, -0.5f), new Vec3(0.5f, 0.85f, 0.2f), Seat);
            model.Box(new Vec3(-0.5f, 0.85f, -0.6f), new Vec3(0.5f, 1.25f, -0.45f), Seat);
            model.Box(new Vec3(-0.5f, 0.85f, 0.6f), new Vec3(0.5f, 1.4f, 0.65f), Glass);
            foreach (float side in new[] { -1f, 1f })
            {
                float post = side * 0.53f;
                model.Box(new Vec3(post - 0.03f, 0.85f, 0.6f), new Vec3(post + 0.03f, 1.48f, 0.66f), White);
                model.Box(new Vec3(post - 0.03f, 0.65f, -0.8f), new Vec3(post + 0.03f, 1.48f, -0.74f), White);
                foreach (float z in new[] { -0.75f, 0.75f })
                {
                    model.Cylinder(new Vec3(side * 0.5f, 0.28f, z), new Vec3(side * 0.7f, 0.28f, z), 0.28f, Tyre);
                }
            }

            model.Box(new Vec3(-0.62f, 1.48f, -0.9f), new Vec3(0.62f, 1.56f, 0.7f), White);

            // The bag stands on the back, clubs up.
            model.Cylinder(new Vec3(0f, 0.65f, -0.95f), new Vec3(0f, 1.3f, -1.05f), 0.2f, Red);
            foreach (float x in new[] { -0.08f, 0f, 0.08f })
            {
                model.Cylinder(new Vec3(x, 1.2f, -1.02f), new Vec3(x * 1.5f, 1.55f, -1.1f), 0.03f, Chrome);
            }

            return model.Finish();
        }

        /// <summary>A hull on two tracks of road wheels, with a turret and its long gun.</summary>
        private static ObjModel BuildArmyTank()
        {
            var model = new Blocks();
            foreach (float side in new[] { -1f, 1f })
            {
                model.Box(new Vec3(side * 0.55f, 0f, -1.45f), new Vec3(side * 0.85f, 0.5f, 1.45f), Tyre);
                foreach (float z in new[] { -1.05f, -0.35f, 0.35f, 1.05f })
                {
                    model.Cylinder(new Vec3(side * 0.85f, 0.26f, z), new Vec3(side * 0.9f, 0.26f, z), 0.2f, Steel);
                }
            }

            model.Box(new Vec3(-0.55f, 0.15f, -1.4f), new Vec3(0.55f, 0.55f, 1.4f), PaintDark);
            model.Box(new Vec3(-0.9f, 0.5f, -1.5f), new Vec3(0.9f, 0.72f, 1.3f), PaintDark, PaintLight);
            model.Box(new Vec3(-0.5f, 0.72f, -0.75f), new Vec3(0.5f, 1.12f, 0.4f), PaintDark, PaintLight);
            model.Cylinder(new Vec3(0.22f, 1.12f, -0.35f), new Vec3(0.22f, 1.2f, -0.35f), 0.18f, Steel);
            model.Cylinder(new Vec3(0f, 0.92f, 0.4f), new Vec3(0f, 0.95f, 2.05f), 0.08f, Steel);
            model.Cylinder(new Vec3(0f, 0.95f, 2.05f), new Vec3(0f, 0.95f, 2.25f), 0.11f, Steel);
            return model.Finish();
        }

        /// <summary>
        /// A bonneted cab towing a white box trailer: longer than any garage car, and kept low enough for the chase
        /// camera to see the road over it.
        /// </summary>
        private static ObjModel BuildSemiTrailer()
        {
            var model = new Blocks();
            model.Box(new Vec3(-0.45f, 0.3f, -2.6f), new Vec3(0.45f, 0.45f, 2.3f), Steel);

            // The cab, its bonnet, grille and windows.
            model.Box(new Vec3(-0.65f, 0.35f, 0.6f), new Vec3(0.65f, 1.55f, 1.85f), PaintDark, PaintLight);
            model.Box(new Vec3(-0.6f, 0.35f, 1.85f), new Vec3(0.6f, 0.95f, 2.35f), PaintDark, PaintLight);
            model.Box(new Vec3(-0.45f, 0.4f, 2.35f), new Vec3(0.45f, 0.9f, 2.42f), Chrome);
            model.Box(new Vec3(-0.58f, 1.0f, 1.85f), new Vec3(0.58f, 1.45f, 1.88f), Glass);
            model.Box(new Vec3(-0.68f, 1.0f, 1.3f), new Vec3(0.68f, 1.4f, 1.75f), Glass);
            foreach (float x in new[] { -0.55f, 0.55f })
            {
                model.Cylinder(new Vec3(x, 0.9f, 0.52f), new Vec3(x, 1.68f, 0.52f), 0.06f, Chrome);
            }

            // The trailer, with a stripe of paint down each side.
            model.Box(new Vec3(-0.68f, 0.55f, -2.75f), new Vec3(0.68f, 1.6f, 0.45f), White);
            model.Box(new Vec3(-0.69f, 0.85f, -2.65f), new Vec3(0.69f, 1.0f, 0.35f), PaintDark);
            foreach (float z in new[] { 2.0f, 0.1f, -0.55f, -1.8f, -2.35f })
            {
                model.Cylinder(new Vec3(-0.72f, 0.3f, z), new Vec3(-0.5f, 0.3f, z), 0.3f, Tyre);
                model.Cylinder(new Vec3(0.5f, 0.3f, z), new Vec3(0.72f, 0.3f, z), 0.3f, Tyre);
            }

            return model.Finish();
        }

        /// <summary>
        /// A white toilet bolted to a go-kart: its seat in the player's paint and its lid up, a spare roll on the
        /// cistern, a steering column to drive it by and a plunger stuck on the back.
        /// </summary>
        private static ObjModel BuildToilet()
        {
            var model = new Blocks();
            model.Box(new Vec3(-0.5f, 0.15f, -1.15f), new Vec3(0.5f, 0.3f, 1.1f), PaintDark, PaintLight);
            model.Box(new Vec3(-0.45f, 0.17f, 1.1f), new Vec3(0.45f, 0.27f, 1.16f), Chrome);
            foreach (float side in new[] { -1f, 1f })
            {
                foreach (float z in new[] { -0.8f, 0.8f })
                {
                    model.Cylinder(new Vec3(side * 0.5f, 0.2f, z), new Vec3(side * 0.68f, 0.2f, z), 0.2f, Tyre);
                }
            }

            // The pan on its pedestal, the seat round the water, and the lid up against the cistern.
            model.Cylinder(new Vec3(0f, 0.3f, 0.25f), new Vec3(0f, 0.45f, 0.25f), 0.26f, White);
            model.Cylinder(new Vec3(0f, 0.45f, 0.25f), new Vec3(0f, 0.78f, 0.25f), 0.4f, White);
            model.Cylinder(new Vec3(0f, 0.78f, 0.25f), new Vec3(0f, 0.84f, 0.25f), 0.44f, PaintDark);
            model.Cylinder(new Vec3(0f, 0.84f, 0.27f), new Vec3(0f, 0.86f, 0.27f), 0.3f, Glass);
            model.Cylinder(new Vec3(0f, 1.24f, -0.15f), new Vec3(0f, 1.24f, -0.11f), 0.38f, PaintLight);

            // The cistern, its flush lever and the spare roll on top.
            model.Box(new Vec3(-0.4f, 0.7f, -0.5f), new Vec3(0.4f, 1.4f, -0.16f), White);
            model.Box(new Vec3(-0.43f, 1.4f, -0.53f), new Vec3(0.43f, 1.47f, -0.13f), White);
            model.Box(new Vec3(0.22f, 1.3f, -0.16f), new Vec3(0.36f, 1.34f, -0.12f), Chrome);
            model.Cylinder(new Vec3(-0.2f, 1.47f, -0.33f), new Vec3(-0.2f, 1.6f, -0.33f), 0.11f, White);

            // A steering column up from the nose, and the plunger.
            model.Cylinder(new Vec3(0f, 0.3f, 1.0f), new Vec3(0f, 0.95f, 0.8f), 0.03f, Steel);
            model.Cylinder(new Vec3(0f, 0.94f, 0.79f), new Vec3(0f, 0.99f, 0.76f), 0.17f, Steel);
            model.Cylinder(new Vec3(0f, 0.3f, -0.95f), new Vec3(0f, 0.42f, -0.95f), 0.13f, Red);
            model.Cylinder(new Vec3(0f, 0.42f, -0.95f), new Vec3(0f, 1.2f, -1.1f), 0.035f, Seat);
            return model.Finish();
        }

        /// <summary>
        /// A single-decker city bus, squashed to the semi's height so the chase camera still sees over it: windows all
        /// round, a white roof, a door on the kerb side and a destination sign over the windscreen.
        /// </summary>
        private static ObjModel BuildBus()
        {
            var model = new Blocks();
            model.Box(new Vec3(-0.8f, 0.25f, -2.5f), new Vec3(0.8f, 0.95f, 2.5f), PaintDark, PaintLight);
            model.Box(new Vec3(-0.78f, 0.95f, -2.46f), new Vec3(0.78f, 1.38f, 2.46f), Glass);
            model.Box(new Vec3(-0.8f, 1.38f, -2.5f), new Vec3(0.8f, 1.55f, 2.5f), PaintDark, White);
            model.Box(new Vec3(-0.5f, 1.4f, 2.5f), new Vec3(0.5f, 1.52f, 2.53f), Tyre);
            model.Box(new Vec3(-0.81f, 0.3f, 1.8f), new Vec3(-0.79f, 1.38f, 2.4f), Glass);
            foreach (float z in new[] { -1.65f, -0.85f, -0.05f, 0.75f })
            {
                model.Box(new Vec3(-0.8f, 0.95f, z), new Vec3(0.8f, 1.38f, z + 0.1f), PaintDark);
            }

            foreach (float side in new[] { -1f, 1f })
            {
                model.Box(new Vec3(side * 0.42f, 0.5f, 2.5f), new Vec3(side * 0.66f, 0.62f, 2.53f), White);
                foreach (float z in new[] { -1.55f, 1.3f })
                {
                    model.Cylinder(new Vec3(side * 0.6f, 0.32f, z), new Vec3(side * 0.82f, 0.32f, z), 0.32f, Tyre);
                }
            }

            model.Box(new Vec3(-0.78f, 0.25f, 2.5f), new Vec3(0.78f, 0.4f, 2.58f), Chrome);
            model.Box(new Vec3(-0.78f, 0.25f, -2.58f), new Vec3(0.78f, 0.4f, -2.5f), Chrome);
            return model.Finish();
        }

        /// <summary>
        /// The middle of a palette cell, counted from the top-left as <see cref="UvRect.Cells"/> counts them.
        /// </summary>
        private static Vec2 Cell(int column, int row) =>
            new Vec2((column + 0.5f) / CarModels.PaletteCells, 1f - (row + 0.5f) / CarModels.PaletteCells);

        /// <summary>
        /// A model made of boxes and cylinders in one part, each face flat-shaded in one palette cell and wound
        /// clockwise seen from outside, as <see cref="ObjModel"/> leaves a file's.
        /// </summary>
        private sealed class Blocks
        {
            private readonly ObjPart _part = new ObjPart { Name = "body" };

            /// <summary>
            /// A box between opposite corners <paramref name="a"/> and <paramref name="b"/>, its top in
            /// <paramref name="top"/> if given.
            /// </summary>
            public void Box(Vec3 a, Vec3 b, Vec2 sides, Vec2? top = null)
            {
                var min = new Vec3(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));
                var max = new Vec3(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));
                Vec3 Corner(int x, int y, int z) =>
                    new Vec3(x == 0 ? min.X : max.X, y == 0 ? min.Y : max.Y, z == 0 ? min.Z : max.Z);

                Quad(Corner(0, 1, 0), Corner(1, 1, 0), Corner(1, 1, 1), Corner(0, 1, 1), Vec3.Up, top ?? sides);
                Quad(Corner(0, 0, 0), Corner(1, 0, 0), Corner(1, 0, 1), Corner(0, 0, 1), -Vec3.Up, sides);
                Quad(Corner(1, 0, 0), Corner(1, 1, 0), Corner(1, 1, 1), Corner(1, 0, 1), Vec3.Right, sides);
                Quad(Corner(0, 0, 0), Corner(0, 1, 0), Corner(0, 1, 1), Corner(0, 0, 1), -Vec3.Right, sides);
                Quad(Corner(0, 0, 1), Corner(1, 0, 1), Corner(1, 1, 1), Corner(0, 1, 1), Vec3.Forward, sides);
                Quad(Corner(0, 0, 0), Corner(1, 0, 0), Corner(1, 1, 0), Corner(0, 1, 0), -Vec3.Forward, sides);
            }

            /// <summary>
            /// A closed cylinder of <paramref name="radius"/> from <paramref name="from"/> to <paramref name="to"/>. A
            /// level one, like a wheel, has a corner straight down, so a wheel at its radius's height touches the
            /// ground.
            /// </summary>
            public void Cylinder(Vec3 from, Vec3 to, float radius, Vec2 cell)
            {
                var axis = (to - from).Normalized;
                var across = Vec3.Cross(axis, Math.Abs(axis.Y) < 0.9f ? Vec3.Up : Vec3.Right).Normalized;
                var other = Vec3.Cross(axis, across);
                var ring = new Vec3[CylinderSides];
                for (int i = 0; i < CylinderSides; i++)
                {
                    float angle = 2f * MathF.PI * i / CylinderSides;
                    ring[i] = (across * MathF.Cos(angle) + other * MathF.Sin(angle)) * radius;
                }

                for (int i = 0; i < CylinderSides; i++)
                {
                    var a = ring[i];
                    var b = ring[(i + 1) % CylinderSides];
                    Quad(from + a, from + b, to + b, to + a, (a + b).Normalized, cell);
                    Triangle(from, from + a, from + b, -axis, cell);
                    Triangle(to, to + a, to + b, axis, cell);
                }
            }

            public ObjModel Finish()
            {
                var model = new ObjModel();
                model.Parts.Add(_part);
                (model.Min, model.Max) = ObjModel.BoundsOf(_part.Positions);
                return model;
            }

            private void Quad(Vec3 a, Vec3 b, Vec3 c, Vec3 d, Vec3 outward, Vec2 cell)
            {
                Triangle(a, b, c, outward, cell);
                Triangle(a, c, d, outward, cell);
            }

            /// <summary>
            /// One flat triangle facing <paramref name="outward"/>, whichever way round its corners come.
            /// </summary>
            private void Triangle(Vec3 a, Vec3 b, Vec3 c, Vec3 outward, Vec2 cell)
            {
                if (Vec3.Dot(Vec3.Cross(b - a, c - a), outward) < 0f)
                {
                    (b, c) = (c, b);
                }

                foreach (var corner in new[] { a, b, c })
                {
                    _part.Triangles.Add(_part.Positions.Count);
                    _part.Positions.Add(corner);
                    _part.Normals.Add(outward);
                    _part.Uvs.Add(cell);
                }
            }
        }
    }
}
