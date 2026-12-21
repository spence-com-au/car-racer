using System;
using CarRacer.Core.Numerics;
using CarRacer.Core.Track;

namespace CarRacer.Core.Art
{
    /// <summary>
    /// The tracks' and arenas' surface textures (design doc §13), drawn in code so no image files ship: asphalt with
    /// white edge lines, grass, the red and white painted blocks of the barrier walls (and space's bluer road and
    /// violet and ice walls, and the lake's water, buoy lines and floating booms), the arenas' floors and their padded
    /// walls, and the marks tyres leave; a puff of a damaged car's smoke or of an explosion's fire; a glow for sparks,
    /// flames and flashes; the scorch an explosion leaves; and an oil slick and its sheen. Each is RGBA bytes, 4 a
    /// pixel with rows from the bottom up as Unity loads them; each is the same every time, and each tiles without a
    /// seam but the wall panels, the skid mark, which repeats only along its length, and the puff, glow, scorch and
    /// slick, which never repeat. The water's ripples (<see cref="WaterRipples"/>) are normals rather than colours.
    /// </summary>
    public static class SurfaceTextures
    {
        public const int AsphaltSize = 512;
        public const int GrassSize = 512;
        public const int BarrierWidth = 256;
        public const int BarrierHeight = 64;
        public const int FloorSize = 256;
        public const int PanelWidth = 256;
        public const int PanelHeight = 64;
        public const int SkidMarkWidth = 32;
        public const int SkidMarkHeight = 64;
        public const int SmokeSize = 64;
        public const int GlowSize = 32;
        public const int ScorchSize = 64;
        public const int OilSize = 128;
        public const int RippleSize = 256;

        /// <summary>Where each white edge line runs, as a share of the road's width in from that edge.</summary>
        public const float EdgeLineFrom = 0.025f;

        public const float EdgeLineTo = 0.04f;

        private const int AsphaltSeed = 11;
        private const int PaintSeed = 23;
        private const int GrassSeed = 37;
        private const int BarrierSeed = 53;
        private const int SkidMarkSeed = 67;
        private const int ConcreteSeed = 89;
        private const int DirtSeed = 107;
        private const int BowlWallSeed = 131;
        private const int StadiumWallSeed = 151;
        private const int SmokeSeed = 173;
        private const int ScorchSeed = 191;
        private const int OilSeed = 211;
        private const int StreetSeed = 227;
        private const int WaterSeed = 229;
        private const int PavingSeed = 239;

        /// <summary>How far a unit of the ripples' height a tile tilts their normals.</summary>
        private const float RippleSteepness = 0.012f;

        /// <summary>
        /// The waves that make up the ripples: how many cross a tile along u and along v, and where each starts. Most
        /// run along v, as if before a wind, and a few across them.
        /// </summary>
        private static readonly (int AlongU, int AlongV, float Phase)[] RippleWaves =
        {
            (0, 5, 0.3f), (1, 6, 2.1f), (-1, 7, 4.4f), (2, 9, 1.2f), (-2, 11, 5.0f), (3, 4, 3.3f), (-4, 5, 0.8f),
            (1, 13, 2.7f), (-3, 14, 4.0f), (5, -2, 1.7f),
        };

        private static readonly Vec3 Lush = new Vec3(0.23f, 0.39f, 0.13f);
        private static readonly Vec3 Meadow = new Vec3(0.32f, 0.48f, 0.17f);
        private static readonly Vec3 Straw = new Vec3(0.5f, 0.49f, 0.27f);
        private static readonly Vec3 BarrierRed = new Vec3(0.7f, 0.14f, 0.12f);
        private static readonly Vec3 BarrierWhite = new Vec3(0.88f, 0.88f, 0.85f);
        private static readonly Vec3 BarrierViolet = new Vec3(0.45f, 0.18f, 0.75f);
        private static readonly Vec3 BarrierIce = new Vec3(0.6f, 0.86f, 0.95f);
        private static readonly Vec3 WornWhite = new Vec3(0.9f, 0.9f, 0.88f);
        private static readonly Vec3 GlowingCyan = new Vec3(0.35f, 0.95f, 1f);
        private static readonly Vec3 DampDirt = new Vec3(0.34f, 0.24f, 0.16f);
        private static readonly Vec3 DryDirt = new Vec3(0.5f, 0.38f, 0.26f);
        private static readonly Vec3 PaddingOrange = new Vec3(0.9f, 0.5f, 0.13f);
        private static readonly Vec3 PaddingBlue = new Vec3(0.15f, 0.33f, 0.68f);
        private static readonly Vec3 Rubber = new Vec3(0.07f, 0.07f, 0.07f);
        private static readonly Vec3 SkyGlint = new Vec3(0.55f, 0.6f, 0.7f);
        private static readonly Vec3 DeepWater = new Vec3(0.05f, 0.24f, 0.36f);
        private static readonly Vec3 ShallowWater = new Vec3(0.1f, 0.4f, 0.5f);
        private static readonly Vec3 Sparkle = new Vec3(0.8f, 0.92f, 0.97f);
        private static readonly Vec3 BuoyOrange = new Vec3(0.95f, 0.42f, 0.08f);
        private static readonly Vec3 Rope = new Vec3(0.85f, 0.78f, 0.45f);

        /// <summary>
        /// A square of asphalt as wide as the road: <c>RoadMeshBuilder</c> maps u across the road and v along it, a
        /// tile every road width. Fine grain over broader blotches, dustier near the edges where fewer tyres run, and a
        /// worn white line near each edge; in space a bluer grey, and a glowing cyan line. On the water the course is
        /// the lake's own water (<see cref="Water"/>), with a line of orange floats on a rope near each edge.
        /// </summary>
        public static byte[] Asphalt(TrackSetting setting = TrackSetting.Earth)
        {
            if (setting == TrackSetting.Water)
            {
                return Course();
            }

            bool space = setting == TrackSetting.Space;
            const int size = AsphaltSize;
            var rgba = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float edge = Math.Min(u, 1f - u);
                    float grain = Hash(x, y, size, size, AsphaltSeed + 1);
                    float grey = 0.27f + 0.07f * (Fractal(u, v, 8, 8, 4, AsphaltSeed) - 0.5f) + 0.04f * (grain - 0.5f);
                    grey += 0.04f * (1f - SmoothStep(0.06f, 0.25f, edge));
                    var colour = space
                        ? new Vec3(grey * 0.8f, grey * 0.85f, grey * 1.2f)
                        : new Vec3(grey, grey, grey * 1.03f);
                    if (edge >= EdgeLineFrom && edge < EdgeLineTo)
                    {
                        // Worn paint: patchy, with the asphalt showing through in places.
                        float wear = Fractal(u, v, 64, 64, 2, PaintSeed);
                        var paint = space ? GlowingCyan : WornWhite;
                        colour = Vec3.Lerp(paint, colour, 0.6f * SmoothStep(0.55f, 0.8f, wear));
                    }

                    Put(rgba, (y * size + x) * 4, colour);
                }
            }

            return rgba;
        }

        /// <summary>Grass: lush and paler patches a metre or two across, the odd dry one, and blade-sized speckle.</summary>
        public static byte[] Grass()
        {
            const int size = GrassSize;
            var rgba = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float patches = Fractal(u, v, 6, 6, 3, GrassSeed);
                    float dry = SmoothStep(0.62f, 0.8f, Fractal(u, v, 8, 8, 2, GrassSeed + 1));
                    var colour = Vec3.Lerp(Lush, Meadow, SmoothStep(0.3f, 0.7f, patches));
                    colour = Vec3.Lerp(colour, Straw, 0.45f * dry);
                    float blades = 0.5f * Hash(x, y, size, size, GrassSeed + 3) + 0.5f * Fractal(u, v, 96, 96, 1, GrassSeed + 2);
                    Put(rgba, (y * size + x) * 4, colour * (0.78f + 0.4f * blades));
                }
            }

            return rgba;
        }

        /// <summary>
        /// The lake (design doc §13): deep and lighter blue-green swells some metres across, ripples running across
        /// them, and the sun glinting off the ripples' crests.
        /// </summary>
        public static byte[] Water()
        {
            const int size = GrassSize;
            var rgba = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    Put(rgba, (y * size + x) * 4, WaterAt((x + 0.5f) / size, v));
                }
            }

            return rgba;
        }

        /// <summary>
        /// Two painted concrete blocks side by side, red then white (violet then ice in space, orange then white
        /// floating booms on the water), for the wall material to repeat along the wall (u); v runs from the foot of
        /// the wall to its top. Weathering stains the paint, road grime darkens the foot (the lake wets it), and a dark
        /// joint separates the blocks.
        /// </summary>
        public static byte[] Barrier(TrackSetting setting = TrackSetting.Earth)
        {
            bool space = setting == TrackSetting.Space;
            bool water = setting == TrackSetting.Water;
            const int width = BarrierWidth;
            const int height = BarrierHeight;
            var rgba = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
            {
                float v = (y + 0.5f) / height;
                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width;
                    var colour = u < 0.5f
                        ? (space ? BarrierViolet : water ? BuoyOrange : BarrierRed)
                        : (space ? BarrierIce : BarrierWhite);
                    colour *= 0.8f + 0.12f * Fractal(u, v, 16, 4, 3, BarrierSeed) + 0.08f * Hash(x, y, width, height, BarrierSeed + 2);

                    float grime = (1f - SmoothStep(0f, 0.35f, v)) * (0.6f + 0.4f * Fractal(u, v, 16, 4, 2, BarrierSeed + 1));
                    colour = water ? Vec3.Lerp(colour, DeepWater, 0.6f * grime) : colour * (1f - 0.45f * grime);

                    // The joints at the ends of each block, two pixels wide.
                    float joint = Math.Min(Math.Abs(x + 0.5f - width / 2f), Math.Min(x + 0.5f, width - x - 0.5f));
                    if (joint < 1f)
                    {
                        colour *= 0.45f;
                    }

                    Put(rgba, (y * width + x) * 4, colour);
                }
            }

            return rgba;
        }

        /// <summary>
        /// The course on the water, as <see cref="Asphalt"/> maps it: the lake's water, and near each edge a rope with
        /// an orange float on it every quarter of a road width.
        /// </summary>
        private static byte[] Course()
        {
            const int size = AsphaltSize;
            const float line = (EdgeLineFrom + EdgeLineTo) / 2f;
            const float radius = EdgeLineTo - EdgeLineFrom;
            var rgba = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float across = Math.Abs(Math.Min(u, 1f - u) - line);
                    float along = Math.Abs(v * 4f - (float)Math.Floor(v * 4f) - 0.5f) / 4f;
                    float buoy = (float)Math.Sqrt(across * across + along * along) / radius;
                    var colour = WaterAt(u, v);
                    if (across < 0.002f)
                    {
                        colour = Rope;
                    }

                    if (buoy < 1f)
                    {
                        // Lit from above: brightest on top, darker towards its waterline.
                        colour = BuoyOrange * (1.1f - 0.35f * buoy);
                    }

                    Put(rgba, (y * size + x) * 4, colour);
                }
            }

            return rgba;
        }

        /// <summary>
        /// The water's ripples as a tangent-space normal map, for the sun to glint off (design doc §13): wavelets
        /// before a wind, crossing a few that aren't. Each pixel's red, green and blue are the normal's x, y and z from
        /// −1..1 to 0..255, tilted from straight up by the slope of the ripples' height, and the tile repeats.
        /// </summary>
        public static byte[] WaterRipples()
        {
            const int size = RippleSize;
            const float step = 1f / size;
            var rgba = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float slopeU = (RippleHeight(u + step, v) - RippleHeight(u - step, v)) / (2f * step);
                    float slopeV = (RippleHeight(u, v + step) - RippleHeight(u, v - step)) / (2f * step);
                    var normal = new Vec3(-RippleSteepness * slopeU, -RippleSteepness * slopeV, 1f).Normalized;
                    int i = (y * size + x) * 4;
                    rgba[i] = ToByte(normal.X);
                    rgba[i + 1] = ToByte(normal.Y);
                    rgba[i + 2] = ToByte(normal.Z);
                    rgba[i + 3] = 255;
                }
            }

            return rgba;
        }

        /// <summary>
        /// How high the ripples stand at <paramref name="u"/>, <paramref name="v"/> of a tile: the sum of
        /// <see cref="RippleWaves"/>, each a whole number of waves across the tile so that it repeats, with lumpy noise
        /// over them so that they don't look combed.
        /// </summary>
        private static float RippleHeight(float u, float v)
        {
            float height = 0.3f * Noise(u * 8f + 0.5f, v * 8f + 0.5f, 8, 8, WaterSeed + 3);
            foreach (var (alongU, alongV, phase) in RippleWaves)
            {
                float waves = (float)Math.Sqrt(alongU * alongU + alongV * alongV);
                height += MathF.Sin(2f * MathF.PI * (alongU * u + alongV * v) + phase) / waves;
            }

            return height;
        }

        private static byte ToByte(float signed) => (byte)Math.Round((signed * 0.5f + 0.5f) * 255f);

        /// <summary>
        /// The colour of the water at <paramref name="u"/>, <paramref name="v"/> of a tile, which repeats.
        /// </summary>
        private static Vec3 WaterAt(float u, float v)
        {
            float swell = Fractal(u, v, 4, 4, 3, WaterSeed);
            float ripples = Fractal(u, v, 12, 48, 2, WaterSeed + 1);
            var colour = Vec3.Lerp(DeepWater, ShallowWater, SmoothStep(0.25f, 0.75f, swell));
            colour *= 0.8f + 0.4f * ripples;
            float flecks = SmoothStep(0.68f, 0.8f, Fractal(u, v, 24, 96, 2, WaterSeed + 2));
            float glint = flecks * SmoothStep(0.5f, 0.7f, ripples);
            return Vec3.Lerp(colour, Sparkle, 0.8f * glint);
        }

        /// <summary>
        /// The Battle bowl's concrete: a mid grey, mottled and stained, with an expansion joint round each tile so
        /// the floor reads as slabs.
        /// </summary>
        public static byte[] Concrete()
        {
            const int size = FloorSize;
            return Floor(ConcreteSeed, (u, v, grain) =>
            {
                float grey = 0.52f + 0.1f * (Fractal(u, v, 4, 4, 4, ConcreteSeed) - 0.5f) + 0.05f * (grain - 0.5f);
                grey *= 1f - 0.12f * SmoothStep(0.6f, 0.8f, Fractal(u, v, 6, 6, 2, ConcreteSeed + 1));

                // The joints are a pixel either side of the wrap, so two pixels wide where tiles meet.
                float x = u * size;
                float y = v * size;
                if (Math.Min(Math.Min(x, size - x), Math.Min(y, size - y)) < 1f)
                {
                    grey *= 0.55f;
                }

                return new Vec3(grey, grey, grey * 1.02f);
            });
        }

        /// <summary>
        /// The city's streets (design doc §7.0): the road's asphalt, without its edge lines, as a floor's tile.
        /// </summary>
        public static byte[] StreetAsphalt()
        {
            return Floor(StreetSeed, (u, v, grain) =>
            {
                float grey = 0.27f + 0.07f * (Fractal(u, v, 8, 8, 4, StreetSeed) - 0.5f) + 0.04f * (grain - 0.5f);
                return new Vec3(grey, grey, grey * 1.03f);
            });
        }

        /// <summary>
        /// The city's pavements: pale, warm slabs, two by two to a tile, with a dark joint round each.
        /// </summary>
        public static byte[] Paving()
        {
            const float half = FloorSize / 2f;
            return Floor(PavingSeed, (u, v, grain) =>
            {
                float grey = 0.66f + 0.05f * (Fractal(u, v, 4, 4, 3, PavingSeed) - 0.5f) + 0.04f * (grain - 0.5f);

                // As the concrete's: a pixel either side of each slab's edge.
                float x = u * FloorSize % half;
                float y = v * FloorSize % half;
                if (Math.Min(Math.Min(x, half - x), Math.Min(y, half - y)) < 1f)
                {
                    grey *= 0.6f;
                }

                return new Vec3(grey * 1.02f, grey, grey * 0.95f);
            });
        }

        /// <summary>The Monster Jam stadium's dirt: damp and dry patches broken up into clods.</summary>
        public static byte[] Dirt()
        {
            return Floor(DirtSeed, (u, v, grain) =>
            {
                var colour = Vec3.Lerp(DampDirt, DryDirt, SmoothStep(0.2f, 0.8f, Fractal(u, v, 5, 5, 3, DirtSeed)));
                float clods = Fractal(u, v, 24, 24, 3, DirtSeed + 1);
                return colour * (0.72f + 0.4f * clods + 0.14f * (grain - 0.5f));
            });
        }

        /// <summary>
        /// One orange padded panel of the Battle bowl's wall, for the material to stretch over each wall segment: u
        /// runs along the wall and v up it.
        /// </summary>
        public static byte[] BowlWall() => Panel(PaddingOrange, BowlWallSeed);

        /// <summary>The Monster Jam stadium's wall: a blue padded board, laid out as <see cref="BowlWall"/>.</summary>
        public static byte[] StadiumWall() => Panel(PaddingBlue, StadiumWallSeed);

        /// <summary>
        /// A tyre's mark, for <c>SkidMarks</c> to repeat along each strip (v), across it from edge to edge (u). It is
        /// white, as the strip's own colour darkens the ground, and its alpha is how strongly: softly at the edges,
        /// streaked along the strip by the tread and grained by the ground.
        /// </summary>
        public static byte[] SkidMark()
        {
            const int width = SkidMarkWidth;
            const int height = SkidMarkHeight;
            var rgba = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
            {
                float v = (y + 0.5f) / height;
                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width;
                    float edges = SmoothStep(0f, 0.25f, u) * SmoothStep(0f, 0.25f, 1f - u);
                    float streaks = 0.55f + 0.45f * Fractal(u, v, 8, 2, 2, SkidMarkSeed);
                    float grain = 0.8f + 0.2f * Hash(x, y, width, height, SkidMarkSeed + 1);
                    int i = (y * width + x) * 4;
                    rgba[i] = rgba[i + 1] = rgba[i + 2] = 255;
                    rgba[i + 3] = (byte)Math.Round(255f * edges * streaks * grain);
                }
            }

            return rgba;
        }

        /// <summary>
        /// A puff of smoke, for <c>CarSmoke</c> to draw facing the camera at any turn: a soft round billow, densest in
        /// its middle and lumpy at its edge, that thins to nothing before the texture's edge, so no square shows. It is
        /// pale grey, mottled lighter and darker across its billows, as the smoke's own colour tints it; its alpha is
        /// how dense it is.
        /// </summary>
        public static byte[] SmokePuff()
        {
            const int size = SmokeSize;
            var rgba = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float fromMiddle = 2f * (float)Math.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f));
                    float lumps = Fractal(u, v, 4, 4, 3, SmokeSeed);
                    float density = 1f - SmoothStep(0.2f, 0.95f, fromMiddle + 0.6f * (lumps - 0.5f));
                    density *= 1f - SmoothStep(0.75f, 0.97f, fromMiddle);
                    density *= 0.75f + 0.25f * Fractal(u, v, 8, 8, 2, SmokeSeed + 1);
                    float shade = 0.72f + 0.28f * Fractal(u, v, 6, 6, 2, SmokeSeed + 2);
                    int i = (y * size + x) * 4;
                    rgba[i] = rgba[i + 1] = rgba[i + 2] = (byte)Math.Round(255f * shade);
                    rgba[i + 3] = (byte)Math.Round(255f * density);
                }
            }

            return rgba;
        }

        /// <summary>
        /// A soft round glow, for sparks, a rocket's flame and an explosion's flash, which add their light to what is
        /// behind them: white, as each particle's colour tints it, with its alpha how bright: full in the middle,
        /// falling away smoothly to nothing before the texture's edge.
        /// </summary>
        public static byte[] Glow()
        {
            const int size = GlowSize;
            var rgba = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float fromMiddle = FromMiddle(x, y, size);
                    float glow = 1f - SmoothStep(0f, 0.95f, fromMiddle);
                    int i = (y * size + x) * 4;
                    rgba[i] = rgba[i + 1] = rgba[i + 2] = 255;
                    rgba[i + 3] = (byte)Math.Round(255f * glow * glow);
                }
            }

            return rgba;
        }

        /// <summary>
        /// The scorch an explosion leaves on the ground, for <c>ItemParticles</c> to lay flat and darken it by: white,
        /// as the mark's own colour darkens, with its alpha how strongly. It is darkest in the middle, thinning
        /// outwards in streaks flung out from the blast and grained by the ground, and clear before the texture's edge.
        /// </summary>
        public static byte[] Scorch()
        {
            const int size = ScorchSize;
            var rgba = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float fromMiddle = FromMiddle(x, y, size);
                    float around = (float)(Math.Atan2(v - 0.5f, u - 0.5f) / (2 * Math.PI)) + 0.5f;
                    float streaks = Fractal(around, fromMiddle, 16, 1, 2, ScorchSeed);
                    float lumps = Fractal(u, v, 4, 4, 2, ScorchSeed + 1);
                    float reach = fromMiddle + 0.9f * (0.5f - streaks) * fromMiddle + 0.15f * (lumps - 0.5f);
                    float strength = 1f - SmoothStep(0.1f, 0.85f, reach);
                    strength *= 1f - SmoothStep(0.8f, 0.97f, fromMiddle);
                    strength *= 0.8f + 0.2f * Hash(x, y, size, size, ScorchSeed + 2);
                    int i = (y * size + x) * 4;
                    rgba[i] = rgba[i + 1] = rgba[i + 2] = 255;
                    rgba[i + 3] = (byte)Math.Round(255f * strength);
                }
            }

            return rgba;
        }

        /// <summary>
        /// A puddle of spilt oil, for an oil slick to darken the road by: near black where it is deep, paler where it
        /// thins at its edge, with its alpha how much is oil. It spreads in lobes to a ragged edge, clear well before
        /// the texture's.
        /// </summary>
        public static byte[] OilSlick()
        {
            const int size = OilSize;
            var rgba = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float oil = Puddle(x, y, out float thinning);
                    float shade = 0.04f + 0.2f * SmoothStep(0.7f, 1f, thinning);
                    int i = (y * size + x) * 4;
                    Put(rgba, i, new Vec3(shade, 0.95f * shade, 0.9f * shade));
                    rgba[i + 3] = (byte)Math.Round(255f * oil);
                }
            }

            return rgba;
        }

        /// <summary>
        /// The sheen on <see cref="OilSlick"/>, the same puddle, for it to add over the dark: the sky's grey glinting
        /// off the whole of it, with streaks of muted rainbow where the film of oil is thin, as on a wet road, and its
        /// alpha how bright. The film is thinnest towards the edge, so the streaks are strongest there; it is clear
        /// wherever there is no oil.
        /// </summary>
        public static byte[] OilSheen()
        {
            const int size = OilSize;
            var rgba = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    float oil = Puddle(x, y, out float thinning);
                    float swirl = Fractal(u, v, 6, 6, 3, OilSeed + 2);
                    float rainbow = SmoothStep(0.4f, 0.65f, swirl) * (0.3f + 0.7f * SmoothStep(0.3f, 1f, thinning));

                    // The film's colour cycles with its thickness, which thins towards the edge and swirls.
                    double film = 2 * Math.PI * (1.5f * thinning + 3f * swirl);
                    var bands = new Vec3(
                        0.5f + 0.25f * (float)Math.Cos(film),
                        0.5f + 0.25f * (float)Math.Cos(film - 2 * Math.PI / 3),
                        0.5f + 0.25f * (float)Math.Cos(film - 4 * Math.PI / 3));
                    int i = (y * size + x) * 4;
                    Put(rgba, i, Vec3.Lerp(SkyGlint, bands, rainbow));
                    rgba[i + 3] = (byte)Math.Round(255f * oil * (0.15f + 0.45f * rainbow));
                }
            }

            return rgba;
        }

        /// <summary>
        /// How much of pixel (x, y) of the oil puddle <see cref="OilSize"/> across is oil, and in
        /// <paramref name="thinning"/> how far out towards its edge it lies, 0 in the middle to 1 at the edge.
        /// </summary>
        private static float Puddle(int x, int y, out float thinning)
        {
            const int size = OilSize;
            float u = (x + 0.5f) / size;
            float v = (y + 0.5f) / size;
            float fromMiddle = FromMiddle(x, y, size);

            // Lobes where it ran further one way than another, and a ragged edge where it soaked into the grain.
            float around = (float)(Math.Atan2(v - 0.5f, u - 0.5f) / (2 * Math.PI)) + 0.5f;
            float edge = 0.45f + 0.6f * Fractal(around, 0.5f, 5, 1, 3, OilSeed);
            edge += 0.06f * (Fractal(u, v, 16, 16, 2, OilSeed + 1) - 0.5f);
            edge = Math.Min(edge, 0.92f);
            thinning = Math.Min(1f, fromMiddle / edge);
            return 1f - SmoothStep(edge - 0.03f, edge, fromMiddle);
        }

        /// <summary>
        /// How far pixel (x, y)'s middle is from the middle of a square <paramref name="size"/> across, as a share of
        /// half of it.
        /// </summary>
        private static float FromMiddle(int x, int y, int size)
        {
            float u = (x + 0.5f) / size - 0.5f;
            float v = (y + 0.5f) / size - 0.5f;
            return 2f * (float)Math.Sqrt(u * u + v * v);
        }

        /// <summary>
        /// A square floor texture <see cref="FloorSize"/> across, each pixel coloured by <paramref name="colour"/>
        /// from its u, v (each 0..1) and a per-pixel grain in [0, 1).
        /// </summary>
        private static byte[] Floor(int seed, Func<float, float, float, Vec3> colour)
        {
            const int size = FloorSize;
            var rgba = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    Put(rgba, (y * size + x) * 4, colour(u, v, Hash(x, y, size, size, seed + 7)));
                }
            }

            return rgba;
        }

        /// <summary>
        /// A padded wall panel in <paramref name="padding"/>: faintly mottled, rounded so its top catches more light,
        /// with streaks of black tyre rubber at bumper height, grime at its foot and a dark seam round its edge.
        /// </summary>
        private static byte[] Panel(Vec3 padding, int seed)
        {
            const int width = PanelWidth;
            const int height = PanelHeight;
            var rgba = new byte[width * height * 4];
            for (int y = 0; y < height; y++)
            {
                float v = (y + 0.5f) / height;
                for (int x = 0; x < width; x++)
                {
                    float u = (x + 0.5f) / width;
                    float grain = Hash(x, y, width, height, seed + 1);
                    float mottle = 0.84f + 0.1f * Fractal(u, v, 8, 2, 3, seed) + 0.06f * grain;
                    var colour = padding * mottle;
                    colour *= 0.88f + 0.16f * SmoothStep(0.2f, 1f, v);

                    float bumper = SmoothStep(0.1f, 0.2f, v) * (1f - SmoothStep(0.4f, 0.5f, v));
                    float scuff = bumper * SmoothStep(0.6f, 0.8f, Fractal(u, v, 10, 16, 2, seed + 2));
                    colour = Vec3.Lerp(colour, Rubber, 0.5f * scuff);
                    colour *= 1f - 0.35f * (1f - SmoothStep(0f, 0.2f, v));

                    float edge = Math.Min(Math.Min(x + 0.5f, width - x - 0.5f), Math.Min(y + 0.5f, height - y - 0.5f));
                    if (edge < 2f)
                    {
                        colour *= 0.5f;
                    }

                    Put(rgba, (y * width + x) * 4, colour);
                }
            }

            return rgba;
        }

        /// <summary>
        /// Smooth noise in [0, 1] at <paramref name="u"/>, <paramref name="v"/> (each 0..1), summed over
        /// <paramref name="octaves"/> each twice as fine as the last, starting from a lattice
        /// <paramref name="cellsU"/> by <paramref name="cellsV"/> cells. Whole cells, so it tiles.
        /// </summary>
        internal static float Fractal(float u, float v, int cellsU, int cellsV, int octaves, int seed)
        {
            float sum = 0f;
            float weight = 0f;
            float amplitude = 1f;
            for (int i = 0; i < octaves; i++)
            {
                int cu = cellsU << i;
                int cv = cellsV << i;
                sum += amplitude * Noise(u * cu, v * cv, cu, cv, seed + 101 * i);
                weight += amplitude;
                amplitude /= 2f;
            }

            return sum / weight;
        }

        /// <summary>Value noise in [0, 1]: random lattice values, eased between, repeating every <paramref name="periodX"/> by <paramref name="periodY"/>.</summary>
        private static float Noise(float x, float y, int periodX, int periodY, int seed)
        {
            int x0 = (int)Math.Floor(x);
            int y0 = (int)Math.Floor(y);
            float tx = SmoothStep(0f, 1f, x - x0);
            float ty = SmoothStep(0f, 1f, y - y0);
            float bottom = Interpolation.Lerp(Hash(x0, y0, periodX, periodY, seed), Hash(x0 + 1, y0, periodX, periodY, seed), tx);
            float top = Interpolation.Lerp(Hash(x0, y0 + 1, periodX, periodY, seed), Hash(x0 + 1, y0 + 1, periodX, periodY, seed), tx);
            return Interpolation.Lerp(bottom, top, ty);
        }

        /// <summary>A random value in [0, 1) for lattice point (x, y), wrapped to the period.</summary>
        internal static float Hash(int x, int y, int periodX, int periodY, int seed)
        {
            unchecked
            {
                uint h = (uint)Wrap(x, periodX) * 374761393u + (uint)Wrap(y, periodY) * 668265263u + (uint)seed * 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        private static int Wrap(int value, int period) => ((value % period) + period) % period;

        internal static float SmoothStep(float from, float to, float x)
        {
            float t = Math.Max(0f, Math.Min(1f, (x - from) / (to - from)));
            return t * t * (3f - 2f * t);
        }

        internal static void Put(byte[] rgba, int i, Vec3 colour)
        {
            var rgb = Rgb.FromFloats(colour.X, colour.Y, colour.Z);
            rgba[i] = rgb.R;
            rgba[i + 1] = rgb.G;
            rgba[i + 2] = rgb.B;
            rgba[i + 3] = 255;
        }
    }
}
