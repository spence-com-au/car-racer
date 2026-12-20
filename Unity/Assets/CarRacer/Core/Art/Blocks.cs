using System;
using System.Linq;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Art
{
    /// <summary>
    /// A model built in code (the silly vehicles, a boat's hull) from boxes, cylinders and triangles in one part, and
    /// its wheels in another (<see cref="Wheels"/>), each face flat-shaded in one cell of the cars' shared palette and
    /// wound clockwise seen from outside, as <see cref="ObjModel"/> leaves a file's.
    /// </summary>
    internal sealed class Blocks
    {
        /// <summary>The name of the part a model's wheels go in, which a boat leaves off.</summary>
        public const string Wheels = "wheels";

        private const int CylinderSides = 12;

        private readonly ObjPart _part;
        private readonly ObjPart _wheels = new ObjPart { Name = Wheels };

        public Blocks(string name = "body")
        {
            _part = new ObjPart { Name = name };
        }

        /// <summary>
        /// The middle of a palette cell, counted from the top-left as <see cref="UvRect.Cells"/> counts them.
        /// </summary>
        public static Vec2 Cell(int column, int row) =>
            new Vec2((column + 0.5f) / CarModels.PaletteCells, 1f - (row + 0.5f) / CarModels.PaletteCells);

        /// <summary>
        /// A box between opposite corners <paramref name="a"/> and <paramref name="b"/>, its top in
        /// <paramref name="top"/> if given; in the wheels' part if it is one, as a tank's track is.
        /// </summary>
        public void Box(Vec3 a, Vec3 b, Vec2 sides, Vec2? top = null, bool wheel = false)
        {
            var part = wheel ? _wheels : _part;
            var min = new Vec3(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Min(a.Z, b.Z));
            var max = new Vec3(Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Max(a.Z, b.Z));
            Vec3 Corner(int x, int y, int z) =>
                new Vec3(x == 0 ? min.X : max.X, y == 0 ? min.Y : max.Y, z == 0 ? min.Z : max.Z);

            Quad(part, Corner(0, 1, 0), Corner(1, 1, 0), Corner(1, 1, 1), Corner(0, 1, 1), Vec3.Up, top ?? sides);
            Quad(part, Corner(0, 0, 0), Corner(1, 0, 0), Corner(1, 0, 1), Corner(0, 0, 1), -Vec3.Up, sides);
            Quad(part, Corner(1, 0, 0), Corner(1, 1, 0), Corner(1, 1, 1), Corner(1, 0, 1), Vec3.Right, sides);
            Quad(part, Corner(0, 0, 0), Corner(0, 1, 0), Corner(0, 1, 1), Corner(0, 0, 1), -Vec3.Right, sides);
            Quad(part, Corner(0, 0, 1), Corner(1, 0, 1), Corner(1, 1, 1), Corner(0, 1, 1), Vec3.Forward, sides);
            Quad(part, Corner(0, 0, 0), Corner(1, 0, 0), Corner(1, 1, 0), Corner(0, 1, 0), -Vec3.Forward, sides);
        }

        /// <summary>
        /// A closed cylinder of <paramref name="radius"/> from <paramref name="from"/> to <paramref name="to"/>. A
        /// level one, like a wheel, has a corner straight down, so a wheel at its radius's height touches the
        /// ground. In the wheels' part if it is a wheel.
        /// </summary>
        public void Cylinder(Vec3 from, Vec3 to, float radius, Vec2 cell, bool wheel = false)
        {
            var part = wheel ? _wheels : _part;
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
                Quad(part, from + a, from + b, to + b, to + a, (a + b).Normalized, cell);
                Triangle(part, from, from + a, from + b, -axis, cell);
                Triangle(part, to, to + a, to + b, axis, cell);
            }
        }

        /// <summary>
        /// One flat triangle of a closed shape, facing away from <paramref name="inside"/>, a point in it.
        /// </summary>
        public void Face(Vec3 a, Vec3 b, Vec3 c, Vec3 inside, Vec2 cell)
        {
            var normal = Vec3.Cross(b - a, c - a).Normalized;
            Triangle(_part, a, b, c, Vec3.Dot(normal, a - inside) < 0f ? -normal : normal, cell);
        }

        public ObjModel Finish()
        {
            var model = new ObjModel();
            model.Parts.Add(_part);
            if (_wheels.Positions.Count > 0)
            {
                model.Parts.Add(_wheels);
            }

            (model.Min, model.Max) = ObjModel.BoundsOf(model.Parts.SelectMany(part => part.Positions));
            return model;
        }

        private static void Quad(ObjPart part, Vec3 a, Vec3 b, Vec3 c, Vec3 d, Vec3 outward, Vec2 cell)
        {
            Triangle(part, a, b, c, outward, cell);
            Triangle(part, a, c, d, outward, cell);
        }

        /// <summary>
        /// One flat triangle facing <paramref name="outward"/>, whichever way round its corners come.
        /// </summary>
        private static void Triangle(ObjPart part, Vec3 a, Vec3 b, Vec3 c, Vec3 outward, Vec2 cell)
        {
            if (Vec3.Dot(Vec3.Cross(b - a, c - a), outward) < 0f)
            {
                (b, c) = (c, b);
            }

            foreach (var corner in new[] { a, b, c })
            {
                part.Triangles.Add(part.Positions.Count);
                part.Positions.Add(corner);
                part.Normals.Add(outward);
                part.Uvs.Add(cell);
            }
        }
    }
}
