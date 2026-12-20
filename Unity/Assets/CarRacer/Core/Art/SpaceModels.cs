using System;
using System.Collections.Generic;
using System.Linq;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Art
{
    /// <summary>
    /// The space tracks' scenery (design doc §13), modelled in code rather than shipped as files: lumpy, faceted
    /// asteroids and three spacecraft, a dart, a hauler and a shuttle. Each is an <see cref="ObjModel"/> like the
    /// Racing Kit's, so <see cref="SceneryMesh"/> bakes it the same way, coloured by its parts' materials from
    /// <see cref="Colours"/>. The spacecraft face +z, as the kit's models do, and fly with their engines behind.
    /// </summary>
    public static class SpaceModels
    {
        public const string Asteroid = "asteroid";
        public const string RoundAsteroid = "asteroid-round";

        /// <summary>How far an asteroid's furthest point is from its middle.</summary>
        public const float AsteroidRadius = 5f;

        /// <summary>How far a spacecraft reaches from its middle, nose, tail and wingtips.</summary>
        public const float SpacecraftRadius = 6f;

        private const string Rock = "space-rock";
        private const string Hull = "space-hull";
        private const string Glass = "space-glass";
        private const string Engine = "space-engine";
        private const string Red = "space-red";
        private const string Blue = "space-blue";
        private const string Yellow = "space-yellow";

        public static readonly string[] Spacecraft = { "space-dart", "space-hauler", "space-shuttle" };

        public static readonly string[] All = { Asteroid, RoundAsteroid, Spacecraft[0], Spacecraft[1], Spacecraft[2] };

        public static readonly IReadOnlyDictionary<string, Vec3> Colours = new Dictionary<string, Vec3>
        {
            [Rock] = new Vec3(0.45f, 0.4f, 0.37f),
            [Hull] = new Vec3(0.85f, 0.86f, 0.9f),
            [Glass] = new Vec3(0.2f, 0.55f, 0.85f),
            [Engine] = new Vec3(1f, 0.55f, 0.15f),
            [Red] = new Vec3(0.85f, 0.2f, 0.2f),
            [Blue] = new Vec3(0.2f, 0.4f, 0.85f),
            [Yellow] = new Vec3(0.95f, 0.75f, 0.2f),
        };

        /// <summary>Builds <paramref name="name"/>, one of <see cref="All"/>; the same every time.</summary>
        public static ObjModel Build(string name)
        {
            var model = new ObjModel();
            switch (name)
            {
                case Asteroid:
                    AddAsteroid(model, 0.35f, 7);
                    break;
                case RoundAsteroid:
                    AddAsteroid(model, 0.15f, 13);
                    break;
                case "space-dart":
                    AddDart(model);
                    break;
                case "space-hauler":
                    AddHauler(model);
                    break;
                case "space-shuttle":
                    AddShuttle(model);
                    break;
                default:
                    throw new ArgumentException($"No space model '{name}'.", nameof(name));
            }

            (model.Min, model.Max) = Bounds(model.Parts.SelectMany(part => part.Positions));
            return model;
        }

        /// <summary>
        /// An icosahedron split once into 80 faces, each corner pushed in by up to <paramref name="lumpiness"/> of its
        /// radius, and shaded flat so the faces show.
        /// </summary>
        private static void AddAsteroid(ObjModel model, float lumpiness, int seed)
        {
            float t = (1f + MathF.Sqrt(5f)) / 2f;
            var corners = new List<Vec3>
            {
                new Vec3(-1f, t, 0f), new Vec3(1f, t, 0f), new Vec3(-1f, -t, 0f), new Vec3(1f, -t, 0f),
                new Vec3(0f, -1f, t), new Vec3(0f, 1f, t), new Vec3(0f, -1f, -t), new Vec3(0f, 1f, -t),
                new Vec3(t, 0f, -1f), new Vec3(t, 0f, 1f), new Vec3(-t, 0f, -1f), new Vec3(-t, 0f, 1f),
            };
            int[] faces =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };

            // Each edge's midpoint, made once so the faces either side of it share it.
            var middles = new Dictionary<(int, int), int>();
            int Middle(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                if (!middles.TryGetValue(key, out int index))
                {
                    index = corners.Count;
                    corners.Add((corners[a] + corners[b]) / 2f);
                    middles[key] = index;
                }

                return index;
            }

            var split = new List<int>();
            for (int i = 0; i < faces.Length; i += 3)
            {
                int a = faces[i];
                int b = faces[i + 1];
                int c = faces[i + 2];
                int ab = Middle(a, b);
                int bc = Middle(b, c);
                int ca = Middle(c, a);
                split.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
            }

            var random = new Random(seed);
            var points = corners.ConvertAll(p => p.Normalized * (1f - lumpiness * (float)random.NextDouble()));

            // Centred on its bounds, where SceneryMesh puts it, and sized to reach AsteroidRadius from there.
            var (low, high) = Bounds(points);
            var middle = (low + high) / 2f;
            float reach = points.Max(p => (p - middle).Length);
            points = points.ConvertAll(p => (p - middle) * (AsteroidRadius / reach));
            var part = Part(model, Rock);
            for (int i = 0; i < split.Count; i += 3)
            {
                AddTriangle(part, points[split[i]], points[split[i + 1]], points[split[i + 2]], Vec3.Zero);
            }
        }

        /// <summary>A fighter: a pointed fuselage, a delta wing, a tail fin, a canopy and two engines.</summary>
        private static void AddDart(ObjModel model)
        {
            Block(Part(model, Hull), new Vec3(0f, 0.6f, -4f), 1.4f, 1.2f, new Vec3(0f, 0.5f, 4.8f), 0.3f, 0.3f);
            Block(Part(model, Glass), new Vec3(0f, 1.3f, -0.5f), 0.9f, 0.5f, new Vec3(0f, 1f, 2.2f), 0.3f, 0.2f);
            var trim = Part(model, Red);
            Block(trim, new Vec3(0f, 0.5f, -3.5f), 8f, 0.2f, new Vec3(0f, 0.5f, 0.8f), 1.4f, 0.2f);
            Block(trim, new Vec3(0f, 1.8f, -3.9f), 0.2f, 1.6f, new Vec3(0f, 1.3f, -1.8f), 0.2f, 0.4f);
            var engine = Part(model, Engine);
            foreach (float x in new[] { -0.5f, 0.5f })
            {
                Block(engine, new Vec3(x, 0.6f, -4.6f), 0.6f, 0.6f, new Vec3(x, 0.6f, -4f), 0.6f, 0.6f);
            }
        }

        /// <summary>A freighter: a cab with a wide window, a long spine and three pairs of coloured boxes.</summary>
        private static void AddHauler(ObjModel model)
        {
            var hull = Part(model, Hull);
            Block(hull, new Vec3(0f, 1.2f, 2.8f), 2.6f, 2.4f, new Vec3(0f, 1f, 5.4f), 1.8f, 1.6f);
            Block(hull, new Vec3(0f, 1f, -5f), 0.8f, 0.8f, new Vec3(0f, 1f, 2.8f), 0.8f, 0.8f);
            Block(Part(model, Glass), new Vec3(0f, 1.8f, 4.4f), 1.8f, 0.7f, new Vec3(0f, 1.5f, 5.5f), 1.2f, 0.4f);
            string[] cargo = { Red, Blue, Yellow };
            for (int i = 0; i < cargo.Length; i++)
            {
                float z = -4.4f + 2.4f * i;
                foreach (float x in new[] { -1.3f, 1.3f })
                {
                    Block(Part(model, cargo[i]), new Vec3(x, 1f, z), 1.7f, 1.7f, new Vec3(x, 1f, z + 2.1f), 1.7f, 1.7f);
                }
            }

            Block(Part(model, Engine), new Vec3(0f, 1f, -5.8f), 1.6f, 1.6f, new Vec3(0f, 1f, -5f), 1.2f, 1.2f);
        }

        /// <summary>A shuttle: a stout body with a blunt nose, swept wings, a tall fin and three engines.</summary>
        private static void AddShuttle(ObjModel model)
        {
            var hull = Part(model, Hull);
            Block(hull, new Vec3(0f, 1.2f, -4.5f), 2.2f, 2.2f, new Vec3(0f, 1.1f, 3.2f), 1.7f, 1.7f);
            Block(hull, new Vec3(0f, 1.1f, 3.2f), 1.7f, 1.7f, new Vec3(0f, 0.8f, 5.4f), 0.5f, 0.5f);
            Block(Part(model, Glass), new Vec3(0f, 1.9f, 2.4f), 1.4f, 0.6f, new Vec3(0f, 1.6f, 4.4f), 0.6f, 0.3f);
            var trim = Part(model, Blue);
            Block(trim, new Vec3(0f, 0.5f, -4f), 8.6f, 0.3f, new Vec3(0f, 0.5f, 1.5f), 2f, 0.3f);
            Block(trim, new Vec3(0f, 3f, -4.6f), 0.25f, 2.4f, new Vec3(0f, 2.4f, -2.4f), 0.25f, 0.6f);
            var engine = Part(model, Engine);
            foreach (float x in new[] { -0.6f, 0f, 0.6f })
            {
                Block(engine, new Vec3(x, 1.2f, -5.2f), 0.55f, 0.55f, new Vec3(x, 1.2f, -4.5f), 0.55f, 0.55f);
            }
        }

        private static (Vec3 Min, Vec3 Max) Bounds(IEnumerable<Vec3> points)
        {
            var min = new Vec3(float.MaxValue, float.MaxValue, float.MaxValue);
            var max = new Vec3(float.MinValue, float.MinValue, float.MinValue);
            foreach (var p in points)
            {
                min = new Vec3(MathF.Min(min.X, p.X), MathF.Min(min.Y, p.Y), MathF.Min(min.Z, p.Z));
                max = new Vec3(MathF.Max(max.X, p.X), MathF.Max(max.Y, p.Y), MathF.Max(max.Z, p.Z));
            }

            return (min, max);
        }

        private static ObjPart Part(ObjModel model, string material)
        {
            var part = new ObjPart { Name = material, Material = material };
            model.Parts.Add(part);
            return part;
        }

        /// <summary>
        /// A six-sided block from a rectangle round <paramref name="back"/> to another round <paramref name="front"/>
        /// (each its width across x and height up y), so it can taper to a point, a swept edge or a fin.
        /// </summary>
        private static void Block(
            ObjPart part, Vec3 back, float backWidth, float backHeight, Vec3 front, float frontWidth, float frontHeight)
        {
            Vec3 Corner(Vec3 centre, float width, float height, int x, int y) =>
                centre + new Vec3(x * width / 2f, y * height / 2f, 0f);

            var b = new[]
            {
                Corner(back, backWidth, backHeight, -1, -1), Corner(back, backWidth, backHeight, 1, -1),
                Corner(back, backWidth, backHeight, 1, 1), Corner(back, backWidth, backHeight, -1, 1),
            };
            var f = new[]
            {
                Corner(front, frontWidth, frontHeight, -1, -1), Corner(front, frontWidth, frontHeight, 1, -1),
                Corner(front, frontWidth, frontHeight, 1, 1), Corner(front, frontWidth, frontHeight, -1, 1),
            };
            var middle = (back + front) / 2f;
            Quad(part, b[0], b[1], b[2], b[3], middle);
            Quad(part, f[0], f[1], f[2], f[3], middle);
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                Quad(part, b[i], b[j], f[j], f[i], middle);
            }
        }

        private static void Quad(ObjPart part, Vec3 a, Vec3 b, Vec3 c, Vec3 d, Vec3 inside)
        {
            AddTriangle(part, a, b, c, inside);
            AddTriangle(part, a, c, d, inside);
        }

        /// <summary>
        /// Adds a flat-shaded triangle facing away from <paramref name="inside"/>: its corners clockwise seen from
        /// outside, Unity's front face, which is the way the cross product of its first two edges points.
        /// </summary>
        private static void AddTriangle(ObjPart part, Vec3 a, Vec3 b, Vec3 c, Vec3 inside)
        {
            var normal = Vec3.Cross(b - a, c - a);
            if (normal.LengthSquared < 1e-8f)
            {
                return;
            }

            if (Vec3.Dot(normal, (a + b + c) / 3f - inside) < 0f)
            {
                (b, c) = (c, b);
                normal = -normal;
            }

            int start = part.Positions.Count;
            foreach (var corner in new[] { a, b, c })
            {
                part.Positions.Add(corner);
                part.Normals.Add(normal.Normalized);
                part.Uvs.Add(new Vec2(0f, 0f));
            }

            part.Triangles.AddRange(new[] { start, start + 1, start + 2 });
        }
    }
}
