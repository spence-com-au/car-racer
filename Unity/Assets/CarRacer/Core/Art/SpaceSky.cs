using System;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Art
{
    /// <summary>
    /// The sky round the space tracks (design doc §13), drawn in code like <see cref="SurfaceTextures"/>: stars, a band
    /// of nebula slanting round the horizon, a ringed planet lit from one side, and the sun where the sun's light comes
    /// from. It is a panorama mapped as Unity's panoramic skybox maps one, RGBA bytes with rows from the bottom up:
    /// <see cref="Texel"/> gives where each way out from the middle lands, and <see cref="Direction"/> the reverse.
    /// </summary>
    public static class SpaceSky
    {
        public const int Width = 2048;
        public const int Height = 1024;

        /// <summary>The sun's light, as Unity's Euler angles in degrees: tipped this far down…</summary>
        public const float SunPitch = 40f;

        /// <summary>…and turned this far about the up axis.</summary>
        public const float SunYaw = -30f;

        /// <summary>How big the sun and the planet look, in degrees from the middle to the edge.</summary>
        public const float SunRadiusDegrees = 1.6f;

        public const float PlanetRadiusDegrees = 13f;

        /// <summary>The planet's rings, from and to this many of its radii from its middle.</summary>
        public const float RingFrom = 1.35f;

        public const float RingTo = 2.3f;

        private const int NebulaSeed = 191;
        private const int StarSeed = 211;
        private const int BandSeed = 229;

        /// <summary>The share of a patch of sky that is a star, where a texel covers the most of it.</summary>
        private const float StarShare = 0.005f;

        /// <summary>The way to the sun: back up its light.</summary>
        public static readonly Vec3 TowardsSun = new Vec3(
            -MathF.Sin(Radians(SunYaw)) * MathF.Cos(Radians(SunPitch)),
            MathF.Sin(Radians(SunPitch)),
            -MathF.Cos(Radians(SunYaw)) * MathF.Cos(Radians(SunPitch)));

        /// <summary>The way to the planet: 18° up, just over a right angle round from the sun, so half lit.</summary>
        public static readonly Vec3 TowardsPlanet = new Vec3(0.61f, 0.31f, 0.73f).Normalized;

        /// <summary>The planet's axis, the rings' plane square to it, tipped so they show as a wide ellipse.</summary>
        private static readonly Vec3 PlanetAxis = new Vec3(0.3f, 0.93f, -0.2f).Normalized;

        /// <summary>The nebula follows the great circle square to this, slanting round the horizon.</summary>
        private static readonly Vec3 NebulaAxis = new Vec3(0.25f, 0.95f, 0.15f).Normalized;

        private static readonly Vec3 Void = new Vec3(0.01f, 0.012f, 0.035f);
        private static readonly Vec3 Magenta = new Vec3(0.5f, 0.1f, 0.45f);
        private static readonly Vec3 Teal = new Vec3(0.05f, 0.32f, 0.48f);
        private static readonly Vec3 Cream = new Vec3(0.92f, 0.82f, 0.62f);
        private static readonly Vec3 Rust = new Vec3(0.72f, 0.42f, 0.24f);
        private static readonly Vec3 RingDust = new Vec3(0.85f, 0.78f, 0.66f);
        private static readonly Vec3 Sunlight = new Vec3(1f, 0.96f, 0.86f);

        /// <summary>Draws the sky, <see cref="Width"/> by <see cref="Height"/>; the same every time.</summary>
        public static byte[] Draw()
        {
            var rgba = new byte[Width * Height * 4];
            var cosLongitude = new float[Width];
            var sinLongitude = new float[Width];
            for (int x = 0; x < Width; x++)
            {
                float longitude = (0.5f - (x + 0.5f) / Width) * 2f * MathF.PI;
                cosLongitude[x] = MathF.Cos(longitude);
                sinLongitude[x] = MathF.Sin(longitude);
            }

            float planetRadius = MathF.Sin(Radians(PlanetRadiusDegrees));
            float reach = MathF.Cos(MathF.Min(MathF.PI / 2f, MathF.Asin(MathF.Min(1f, planetRadius * RingTo)) + 0.05f));
            float sunEdge = MathF.Cos(Radians(SunRadiusDegrees));
            for (int y = 0; y < Height; y++)
            {
                float v = (y + 0.5f) / Height;
                float polar = (1f - v) * MathF.PI;
                float up = MathF.Cos(polar);
                float across = MathF.Sin(polar);
                for (int x = 0; x < Width; x++)
                {
                    float u = (x + 0.5f) / Width;
                    var direction = new Vec3(across * cosLongitude[x], up, across * sinLongitude[x]);
                    var colour = Background(direction, u, v, x, y, across);
                    if (Vec3.Dot(direction, TowardsPlanet) > reach)
                    {
                        colour = Planet(direction, colour, planetRadius);
                    }

                    // The sun's disc, and the glare round it.
                    float toSun = Vec3.Dot(direction, TowardsSun);
                    float glare = 0.5f * MathF.Exp((toSun - 1f) * 300f) + 0.12f * MathF.Exp((toSun - 1f) * 25f);
                    colour = toSun >= sunEdge ? Sunlight : colour + Sunlight * glare;
                    SurfaceTextures.Put(rgba, (y * Width + x) * 4, colour);
                }
            }

            return rgba;
        }

        /// <summary>
        /// Where the way <paramref name="direction"/> lands on the sky: u round from -x, v up from straight down.
        /// </summary>
        public static (float U, float V) Texel(Vec3 direction)
        {
            var d = direction.Normalized;
            float u = 0.5f - MathF.Atan2(d.Z, d.X) / (2f * MathF.PI);
            float v = 1f - MathF.Acos(Math.Clamp(d.Y, -1f, 1f)) / MathF.PI;
            return (u - MathF.Floor(u), v);
        }

        /// <summary>The way out to <paramref name="u"/>, <paramref name="v"/>: <see cref="Texel"/> reversed.</summary>
        public static Vec3 Direction(float u, float v)
        {
            float polar = (1f - v) * MathF.PI;
            float longitude = (0.5f - u) * 2f * MathF.PI;
            float across = MathF.Sin(polar);
            return new Vec3(across * MathF.Cos(longitude), MathF.Cos(polar), across * MathF.Sin(longitude));
        }

        /// <summary>
        /// Black space, the nebula and the stars. A texel near the top or bottom covers less sky than one round the
        /// horizon, <paramref name="across"/> as much, so it is that much less likely to hold a star and they are
        /// spread evenly over the sky.
        /// </summary>
        private static Vec3 Background(Vec3 direction, float u, float v, int x, int y, float across)
        {
            var colour = Void;
            float off = Vec3.Dot(direction, NebulaAxis);
            float band = MathF.Exp(-off * off / 0.12f);
            if (band > 0.01f)
            {
                float cloud = SurfaceTextures.Fractal(u, v, 10, 5, 5, NebulaSeed);
                float density = SurfaceTextures.SmoothStep(0.3f, 0.72f, cloud) * band;
                float mix = SurfaceTextures.Fractal(u, v, 4, 2, 3, BandSeed);
                var nebula = Vec3.Lerp(Magenta, Teal, SurfaceTextures.SmoothStep(0.35f, 0.65f, mix));
                colour += nebula * (0.2f * band + density * density);
            }

            if (SurfaceTextures.Hash(x, y, Width, Height, StarSeed) < StarShare * across)
            {
                float brightness = SurfaceTextures.Hash(x, y, Width, Height, StarSeed + 1);
                float warmth = SurfaceTextures.Hash(x, y, Width, Height, StarSeed + 2);
                var tint = Vec3.Lerp(new Vec3(0.75f, 0.85f, 1f), new Vec3(1f, 0.9f, 0.72f), warmth);
                colour += tint * (0.25f + 0.75f * brightness * brightness * brightness);
            }

            return colour;
        }

        /// <summary>
        /// The ringed planet over <paramref name="behind"/>, seen from the middle: its banded globe lit from the sun's
        /// side, and the rings, in front of it below its middle and hidden by it above, with its shadow across them.
        /// </summary>
        private static Vec3 Planet(Vec3 direction, Vec3 behind, float radius)
        {
            var centre = TowardsPlanet;
            var colour = behind;
            float globe = HitSphere(Vec3.Zero, direction, centre, radius);
            if (globe > 0f)
            {
                var normal = (direction * globe - centre) / radius;
                float latitude = Vec3.Dot(normal, PlanetAxis);
                float bands = 0.5f + 0.5f * MathF.Sin(latitude * 22f + 2f * MathF.Sin(latitude * 7f));
                float light = MathF.Max(0f, Vec3.Dot(normal, TowardsSun));
                colour = Vec3.Lerp(Cream, Rust, bands) * (0.04f + 0.96f * MathF.Pow(light, 0.8f));
            }

            float across = Vec3.Dot(direction, PlanetAxis);
            if (MathF.Abs(across) < 1e-4f)
            {
                return colour;
            }

            float ring = Vec3.Dot(centre, PlanetAxis) / across;
            if (ring <= 0f || (globe > 0f && ring > globe))
            {
                return colour;
            }

            var point = direction * ring;
            float fromMiddle = (point - centre).Length / radius;
            if (fromMiddle < RingFrom || fromMiddle > RingTo)
            {
                return colour;
            }

            // Rings of dust, thicker and thinner, with a dark gap two thirds of the way out.
            float density = 0.55f + 0.3f * MathF.Sin(fromMiddle * 37f) + 0.15f * MathF.Sin(fromMiddle * 91f);
            density *= SurfaceTextures.SmoothStep(0f, 0.04f, MathF.Abs(fromMiddle - 1.95f));
            density *= SurfaceTextures.SmoothStep(RingFrom, RingFrom + 0.1f, fromMiddle);
            density *= SurfaceTextures.SmoothStep(RingTo, RingTo - 0.1f, fromMiddle);
            bool shaded = HitSphere(point, TowardsSun, centre, radius) > 0f;
            float lit = shaded ? 0.06f : 0.3f + 0.7f * MathF.Abs(Vec3.Dot(PlanetAxis, TowardsSun));
            return Vec3.Lerp(colour, RingDust * lit, 0.85f * Math.Clamp(density, 0f, 1f));
        }

        /// <summary>
        /// How far the ray from <paramref name="from"/> the way <paramref name="direction"/> goes before it first meets
        /// the sphere, or 0 if it misses.
        /// </summary>
        private static float HitSphere(Vec3 from, Vec3 direction, Vec3 centre, float radius)
        {
            var toCentre = centre - from;
            float along = Vec3.Dot(toCentre, direction);
            float missBy = toCentre.LengthSquared - along * along;
            float inside = radius * radius - missBy;
            if (inside < 0f)
            {
                return 0f;
            }

            float near = along - MathF.Sqrt(inside);
            return near > 1e-4f ? near : 0f;
        }

        private static float Radians(float degrees) => degrees * MathF.PI / 180f;
    }
}
