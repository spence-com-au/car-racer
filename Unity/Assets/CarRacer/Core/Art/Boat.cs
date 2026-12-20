using System;
using System.Linq;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Art
{
    /// <summary>
    /// Turns any body, a garage car or a silly vehicle, into a speedboat for the water tracks (design doc §13): its
    /// wheels (<see cref="IsWheel"/>) go, and it rides in a hull painted in its player's colour. The hull's sides rise
    /// to its gunwales (<see cref="GunwaleHeight"/>), over the arches the wheels leave, and between them the car sits
    /// in an open cockpit with a white deck at <see cref="DeckShare"/> of its height, so it shows from above even when
    /// it is no taller than its wheels, as a race car is. A foredeck comes to a point ahead of it, and an outboard
    /// motor hangs on the transom. The water line is the ground the car stood on, and the hull reaches below it, out of
    /// sight under the water. The boat is moved back so its hull is centred where the car was. UVs are kept, so the
    /// paint and its recolouring work as before.
    /// </summary>
    public static class Boat
    {
        /// <summary>The cockpit's deck's height, and the gunwales' lowest, as a share of the body's.</summary>
        public const float DeckShare = 0.33f;

        /// <summary>
        /// How far above the wheels' tops the gunwales are, as a share of their height, to cover their arches.
        /// </summary>
        public const float ArchShare = 0.15f;

        /// <summary>How far the bow reaches ahead of the body, as a share of its length.</summary>
        public const float BowShare = 0.25f;

        /// <summary>How far the transom is behind the body, as a share of its length.</summary>
        public const float SternShare = 0.05f;

        /// <summary>How much wider than the body the hull is at its gunwales.</summary>
        public const float Beam = 1.15f;

        private static readonly Vec2 White = Blocks.Cell(12, 8);
        private static readonly Vec2 Steel = Blocks.Cell(8, 8);
        private static readonly Vec2 Cowl = Blocks.Cell(2, 8);

        /// <summary>
        /// A garage car's road wheel (<see cref="MonsterTruck.IsRoadWheel"/>), or a silly vehicle's wheels.
        /// </summary>
        public static bool IsWheel(ObjPart part) => MonsterTruck.IsRoadWheel(part) || part.Name == Blocks.Wheels;

        /// <summary>
        /// The height of the hull's sides on <paramref name="car"/>: above the tops of its wheels by
        /// <see cref="ArchShare"/>, so no empty arch shows over them, and at least at its deck.
        /// </summary>
        public static float GunwaleHeight(ObjModel car)
        {
            float wheels = car.Parts.Where(IsWheel).SelectMany(part => part.Positions).Select(p => p.Y)
                .DefaultIfEmpty(0f).Max();
            return Math.Max(DeckHeight(car), (1f + ArchShare) * wheels);
        }

        /// <param name="paint">
        /// The strip of the palette <paramref name="car"/>'s paint uses (<see cref="CarModel.Paint"/>).
        /// </param>
        public static ObjModel Build(ObjModel car, UvRect paint)
        {
            var kept = car.Parts.Where(part => !IsWheel(part) && part.Positions.Count > 0).ToList();
            var (min, max) = ObjModel.BoundsOf(kept.SelectMany(part => part.Positions));
            float length = max.Z - min.Z;
            float deck = DeckHeight(car);
            float gunwale = GunwaleHeight(car);
            float sheer = 1.15f * gunwale;
            float draught = 0.5f * gunwale;
            float beam = Beam * Math.Max(-min.X, max.X);
            float stern = min.Z - SternShare * length;
            float bow = max.Z;
            float tip = max.Z + BowShare * length;

            // The hull's cross-section, the same from the transom to where the bow starts to narrow: the gunwales, the
            // chines on the water line and the keel.
            Vec3[] Section(float z) => new[]
            {
                new Vec3(-beam, gunwale, z), new Vec3(beam, gunwale, z), new Vec3(0.9f * beam, 0f, z),
                new Vec3(0f, -draught, z), new Vec3(-0.9f * beam, 0f, z),
            };

            var light = new Vec2((paint.UMin + paint.UMax) / 2f, paint.VMax - (paint.VMax - paint.VMin) / 8f);
            var dark = new Vec2(light.X, paint.VMax - 5f * (paint.VMax - paint.VMin) / 8f);
            var faces = new[] { White, light, dark, dark, light };
            var aft = Section(stern);
            var fore = Section(bow);
            var point = new Vec3(0f, sheer, tip);
            var inside = new Vec3(0f, 0.3f * gunwale, bow);
            var hull = new Blocks("hull");
            for (int i = 0; i < aft.Length; i++)
            {
                int next = (i + 1) % aft.Length;
                hull.Face(fore[i], fore[next], point, inside, faces[i]);

                // Between the gunwales the hull is open, down to the cockpit.
                if (i > 0)
                {
                    hull.Face(aft[i], aft[next], fore[next], inside, faces[i]);
                    hull.Face(aft[i], fore[next], fore[i], inside, faces[i]);
                }
            }

            for (int i = 1; i < aft.Length - 1; i++)
            {
                hull.Face(aft[0], aft[i], aft[i + 1], inside, dark);
            }

            // The cockpit's deck, sides and ends, facing in: each faces away from its corner mirrored through the
            // cockpit's middle, so towards it.
            if (gunwale > deck)
            {
                var middle = new Vec3(0f, (deck + gunwale) / 2f, (stern + bow) / 2f);
                Vec3 At(int x, float y, float z) => new Vec3(x * beam, y, z);
                void Inward(Vec3 a, Vec3 b, Vec3 c, Vec3 d)
                {
                    hull.Face(a, b, c, 2f * a - middle, White);
                    hull.Face(a, c, d, 2f * a - middle, White);
                }

                Inward(At(-1, deck, stern), At(1, deck, stern), At(1, deck, bow), At(-1, deck, bow));
                foreach (float end in new[] { stern, bow })
                {
                    Inward(At(-1, deck, end), At(1, deck, end), At(1, gunwale, end), At(-1, gunwale, end));
                }

                foreach (int side in new[] { -1, 1 })
                {
                    Inward(
                        At(side, deck, stern), At(side, gunwale, stern), At(side, gunwale, bow), At(side, deck, bow));
                }
            }

            float motor = 0.08f * length;
            hull.Box(
                new Vec3(-0.3f * motor, -draught, stern - 0.6f * motor), new Vec3(0.3f * motor, gunwale, stern), Steel);
            hull.Box(
                new Vec3(-motor, gunwale, stern - 1.3f * motor),
                new Vec3(motor, gunwale + 1.2f * motor, stern + 0.2f * motor),
                Cowl);

            var back = new Vec3(0f, 0f, -(BowShare - SternShare) / 2f * length);
            var boat = new ObjModel();
            foreach (var part in kept.Append(hull.Finish().Parts[0]))
            {
                var copy = new ObjPart { Name = part.Name, Material = part.Material };
                copy.Positions.AddRange(part.Positions.Select(p => p + back));
                copy.Normals.AddRange(part.Normals);
                copy.Uvs.AddRange(part.Uvs);
                copy.Triangles.AddRange(part.Triangles);
                boat.Parts.Add(copy);
            }

            (boat.Min, boat.Max) = ObjModel.BoundsOf(boat.Parts.SelectMany(part => part.Positions));
            return boat;
        }

        private static float DeckHeight(ObjModel car) =>
            DeckShare * car.Parts.Where(part => !IsWheel(part)).SelectMany(part => part.Positions).Max(p => p.Y);
    }
}
