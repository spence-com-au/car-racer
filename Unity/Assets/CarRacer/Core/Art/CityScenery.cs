using System;
using System.Collections.Generic;
using CarRacer.Core.Arena;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Art
{
    /// <summary>
    /// The buildings of Tag's cities (design doc §7.0, §13), from Kenney's City Kit (Commercial): rows of shops and
    /// offices, with a tower here and there, their shopfronts to the street. On a block's lot a row runs along each
    /// side, each taking the corner ahead of it, so the four leave a hidden courtyard in the middle; on a lot beside an
    /// alley one row faces the street, its back to the alley; and the fronts round the outer street face in. A row's
    /// buildings stand front to the lot's edge and side by side, any length left over pooled into gaps a car can
    /// squeeze through. The placement is the same every time, and comes in <see cref="Chunks"/> to bake one mesh
    /// each, so a camera in one street doesn't draw the far side of the city.
    /// </summary>
    public static class CityScenery
    {
        /// <summary>The kit's models and their shared texture, in <c>Resources/Models/City</c>.</summary>
        public const string Folder = "City";

        public const string Texture = "colormap";

        /// <summary>Shops and offices of two to four storeys.</summary>
        public static readonly string[] Houses =
        {
            "building-a", "building-b", "building-c", "building-d", "building-e",
            "building-f", "building-g", "building-h", "building-i", "building-k",
        };

        /// <summary>Towers of seven to thirteen storeys.</summary>
        public static readonly string[] Towers =
        {
            "building-skyscraper-a", "building-skyscraper-b", "building-skyscraper-c", "building-skyscraper-d",
            "building-skyscraper-e",
        };

        /// <summary>
        /// Each model's extent before scaling, as its file has it, so the placement, and the bots' map of the gaps
        /// between buildings, need no models loaded.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, Vec3> Extents = new Dictionary<string, Vec3>
        {
            ["building-a"] = new Vec3(0.8836f, 1.293f, 0.94f),
            ["building-b"] = new Vec3(0.97f, 1.293f, 0.94f),
            ["building-c"] = new Vec3(0.8836f, 0.893f, 1.09f),
            ["building-d"] = new Vec3(0.84f, 1.293f, 0.9f),
            ["building-e"] = new Vec3(1.64f, 0.893f, 1.0079f),
            ["building-f"] = new Vec3(0.84f, 1.693f, 1.03f),
            ["building-g"] = new Vec3(0.97f, 1.693f, 0.922f),
            ["building-h"] = new Vec3(0.8836f, 1.293f, 1.0079f),
            ["building-i"] = new Vec3(1.24f, 1.68f, 1.302f),
            ["building-k"] = new Vec3(2.0836f, 1.47f, 0.942f),
            ["building-skyscraper-a"] = new Vec3(1.36f, 2.88f, 1.36f),
            ["building-skyscraper-b"] = new Vec3(1.36f, 4.48f, 1.36f),
            ["building-skyscraper-c"] = new Vec3(1.28f, 4.08f, 1.3879f),
            ["building-skyscraper-d"] = new Vec3(1.28f, 5.47f, 1.3879f),
            ["building-skyscraper-e"] = new Vec3(1.295f, 4.08f, 1.242f),
        };

        /// <summary>
        /// The kit's storey is about 0.4 of its units; this makes it 2.9 m, the buildings narrow enough that what is
        /// left of a row more often makes a gap a car can squeeze through.
        /// </summary>
        public const float Scale = 7.2f;

        /// <summary>How deep each row on a block's lot is: a building deeper than this is scaled down to fit.</summary>
        public const float BlockRowDepth = 9f;

        /// <summary>The narrowest gap left between two buildings in a row, room for a car to squeeze through.</summary>
        public const float SqueezeGap = 2.5f;

        /// <summary>
        /// The fronts round the outer street come in chunks no longer than this, about a block and a street.
        /// </summary>
        public const float FrontsChunkLength = 44f;

        /// <summary>
        /// <paramref name="city"/>'s buildings, in chunks: one for each lot in <see cref="CityLayout.Buildings"/>, then
        /// the fronts a stretch at a time.
        /// </summary>
        public static List<List<PropPlacement>> Chunks(CityLayout city) => Chunks(city, out _);

        /// <summary>
        /// <see cref="Chunks(CityLayout)"/>, and in <paramref name="gaps"/> the gaps left between the buildings on each
        /// lot: the middle of each one's mouth, on the line of the row's fronts, the way the row faces, and how wide it
        /// is.
        /// </summary>
        public static List<List<PropPlacement>> Chunks(
            CityLayout city, out List<List<(Vec3 Front, Vec3 Facing, float Width)>> gaps)
        {
            float towerShare = city.TowerShare;

            // A fixed seed, so the placement is the same every time.
            var random = new Random(1);
            var chunks = new List<List<PropPlacement>>();
            gaps = new List<List<(Vec3, Vec3, float)>>();
            foreach (var lot in city.Buildings)
            {
                var chunk = new List<PropPlacement>();
                var lotGaps = new List<(Vec3, Vec3, float)>();
                chunks.Add(chunk);
                gaps.Add(lotGaps);
                if (Math.Min(lot.Width, lot.Depth) >= 2f * BlockRowDepth)
                {
                    AddPinwheel(chunk, lotGaps, lot, towerShare, random);
                    continue;
                }

                // Beside an alley: one row, facing the street rather than the alley.
                var (alley, ground) = AlleyBeside(city, lot);
                if (alley.AlongX)
                {
                    bool south = lot.Middle.Z < ground.Middle.Z;
                    float edge = south ? lot.MinZ : lot.MaxZ;
                    var outward = new Vec3(0f, 0f, south ? -1f : 1f);
                    var from = new Vec3(lot.MinX, 0f, edge);
                    AddRow(chunk, lotGaps, from, new Vec3(lot.MaxX, 0f, edge), outward, lot.Depth, towerShare, random);
                }
                else
                {
                    bool west = lot.Middle.X < ground.Middle.X;
                    float edge = west ? lot.MinX : lot.MaxX;
                    var outward = new Vec3(west ? -1f : 1f, 0f, 0f);
                    var from = new Vec3(edge, 0f, lot.MinZ);
                    AddRow(chunk, lotGaps, from, new Vec3(edge, 0f, lot.MaxZ), outward, lot.Width, towerShare, random);
                }
            }

            foreach (var strip in city.Fronts)
            {
                // Facing in, across the outer street, from the strip's side nearest the city.
                var towards = city.Centre - strip.Middle;
                bool alongX = strip.Width > strip.Depth;
                var inward = alongX ? new Vec3(0f, 0f, Math.Sign(towards.Z)) : new Vec3(Math.Sign(towards.X), 0f, 0f);
                float depth = alongX ? strip.Depth : strip.Width;
                var start = alongX
                    ? new Vec3(strip.MinX, 0f, inward.Z > 0f ? strip.MaxZ : strip.MinZ)
                    : new Vec3(inward.X > 0f ? strip.MaxX : strip.MinX, 0f, strip.MinZ);
                var along = alongX ? new Vec3(1f, 0f, 0f) : new Vec3(0f, 0f, 1f);
                float length = alongX ? strip.Width : strip.Depth;
                int pieces = (int)MathF.Ceiling(length / FrontsChunkLength - 0.01f);
                for (int i = 0; i < pieces; i++)
                {
                    var chunk = new List<PropPlacement>();
                    chunks.Add(chunk);
                    var from = start + along * (length * i / pieces);
                    var to = start + along * (length * (i + 1) / pieces);
                    AddRow(chunk, null, from, to, inward, depth, towerShare, random);
                }
            }

            return chunks;
        }

        /// <summary>
        /// The ground a placed building stands on, turned as it is: buildings are only ever turned square to the
        /// streets.
        /// </summary>
        public static GroundRect Footprint(PropPlacement building)
        {
            var scaled = Extents[building.Model] * building.Scale;
            bool turned = MathF.Abs(MathF.Sin(building.Yaw)) > 0.5f;
            float halfX = (turned ? scaled.Z : scaled.X) / 2f;
            float halfZ = (turned ? scaled.X : scaled.Z) / 2f;
            var at = building.Position;
            return new GroundRect(at.X - halfX, at.X + halfX, at.Z - halfZ, at.Z + halfZ);
        }

        /// <summary>The way a placed building's shopfront faces: the kit's -z, turned.</summary>
        public static Vec3 Facing(PropPlacement building) =>
            -new Vec3(MathF.Sin(building.Yaw), 0f, MathF.Cos(building.Yaw));

        /// <summary>
        /// The alley whose block <paramref name="lot"/> stands in, and the ground it takes: a lot too narrow to build
        /// round a courtyard is only ever one side of an alley.
        /// </summary>
        private static (CityAlley Alley, GroundRect Ground) AlleyBeside(CityLayout city, GroundRect lot)
        {
            foreach (var alley in city.Alleys)
            {
                if (city.Block(alley.Column, alley.Row).Contains(lot.Middle))
                {
                    return (alley, city.Ground(alley));
                }
            }

            throw new InvalidOperationException(
                $"The lot {lot} in {city.Name} is too narrow for a courtyard and beside no alley to face away from.");
        }

        /// <summary>
        /// A row along each side of <paramref name="lot"/>, each starting at a corner and stopping a row's depth short
        /// of the next, so the four meet without overlapping round a courtyard.
        /// </summary>
        private static void AddPinwheel(
            List<PropPlacement> chunk, List<(Vec3, Vec3, float)> gaps, GroundRect lot, float towerShare, Random random)
        {
            const float d = BlockRowDepth;
            var south = new Vec3(0f, 0f, -1f);
            var east = new Vec3(1f, 0f, 0f);
            var southWest = new Vec3(lot.MinX, 0f, lot.MinZ);
            var southEast = new Vec3(lot.MaxX, 0f, lot.MinZ);
            var northEast = new Vec3(lot.MaxX, 0f, lot.MaxZ);
            var northWest = new Vec3(lot.MinX, 0f, lot.MaxZ);
            AddRow(chunk, gaps, southWest, southEast - east * d, south, d, towerShare, random);
            AddRow(chunk, gaps, southEast, northEast + south * d, east, d, towerShare, random);
            AddRow(chunk, gaps, northEast, northWest + east * d, -south, d, towerShare, random);
            AddRow(chunk, gaps, northWest, southWest - south * d, -east, d, towerShare, random);
        }

        /// <summary>
        /// Buildings side by side from <paramref name="from"/> to <paramref name="to"/>, along the edge of a lot, their
        /// fronts on it facing <paramref name="facing"/> and none deeper than <paramref name="depth"/>. Each is picked
        /// at random from those that still fit, until none does, a tower about <paramref name="towerShare"/> of the
        /// time; what is left of the edge is pooled into gaps of <see cref="SqueezeGap"/> or more, the rest flush, each
        /// added to <paramref name="gaps"/> if it is given.
        /// </summary>
        private static void AddRow(
            List<PropPlacement> chunk,
            List<(Vec3, Vec3, float)> gaps,
            Vec3 from,
            Vec3 to,
            Vec3 facing,
            float depth,
            float towerShare,
            Random random)
        {
            float length = (to - from).Length;
            var along = (to - from) / length;
            var picked = new List<(string Model, float Scale, float Width, float Depth)>();
            var fits = new List<(string Model, float Scale, float Width, float Depth)>();
            float used = 0f;
            while (true)
            {
                // A tower where one fits, or else a house.
                bool tower = random.NextDouble() < towerShare;
                Fitting(tower ? Towers : Houses, length - used, depth, fits);
                if (fits.Count == 0 && tower)
                {
                    Fitting(Houses, length - used, depth, fits);
                }

                if (fits.Count == 0)
                {
                    break;
                }

                var pick = fits[random.Next(fits.Count)];
                picked.Add(pick);
                used += pick.Width;
            }

            // What is left goes into as many gaps a car can squeeze through as it makes, spread along the row, and
            // the buildings either side of the rest stand flush; too little for one, it all goes into the middle
            // gap.
            int slots = picked.Count - 1;
            int wide = slots == 0 ? 0 : Math.Max(1, Math.Min(slots, (int)((length - used) / SqueezeGap)));
            float gap = wide == 0 ? 0f : (length - used) / wide;
            float at = 0f;
            int slot = 0;
            int nextWide = 0;

            // The kit's shopfronts face its -z, so a building's +z goes away from the street.
            float yaw = Angles.Heading(-facing);
            foreach (var (model, scale, width, deep) in picked)
            {
                var middle = from + along * (at + width / 2f) - facing * (deep / 2f);
                chunk.Add(new PropPlacement { Model = model, Position = middle, Yaw = yaw, Scale = scale });
                at += width;

                // The k-th of the wide gaps is the one in the middle of the k-th of as many equal stretches of row.
                if (nextWide < wide && slot == (2 * nextWide + 1) * slots / (2 * wide))
                {
                    gaps?.Add((from + along * (at + gap / 2f), facing, gap));
                    at += gap;
                    nextWide++;
                }

                slot++;
            }
        }

        /// <summary>
        /// Fills <paramref name="fits"/> with those of <paramref name="models"/> that fit in a
        /// <paramref name="length"/> of row.
        /// </summary>
        private static void Fitting(
            string[] models,
            float length,
            float depth,
            List<(string, float, float, float)> fits)
        {
            fits.Clear();
            foreach (string model in models)
            {
                var extent = Extents[model];
                float scale = Math.Min(Scale, depth / extent.Z);
                if (extent.X * scale <= length)
                {
                    fits.Add((model, scale, extent.X * scale, extent.Z * scale));
                }
            }
        }
    }
}
