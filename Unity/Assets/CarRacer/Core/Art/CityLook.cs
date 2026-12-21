using CarRacer.Core.Numerics;

namespace CarRacer.Core.Art
{
    /// <summary>
    /// How one of Tag's cities looks (design doc §7.0, §13), so no two are alike: tints over its street asphalt, its
    /// paving and its buildings' shared texture, and the light it stands in. Each tint multiplies what it covers, so
    /// white leaves it as it is; the light's tints multiply the clear afternoon's sun, sky light, haze and sky.
    /// </summary>
    public sealed class CityLook
    {
        public static readonly Vec3 White = new Vec3(1f, 1f, 1f);

        /// <summary>The tracks' clear afternoon, untinted, with the sun where <see cref="SpaceSky"/> has it.</summary>
        public static readonly CityLook Afternoon = new CityLook(
            asphalt: White,
            paving: White,
            buildings: White,
            sun: White,
            ambient: White,
            haze: White,
            sky: White,
            sunPitch: SpaceSky.SunPitch);

        public CityLook(
            Vec3 asphalt,
            Vec3 paving,
            Vec3 buildings,
            Vec3 sun,
            Vec3 ambient,
            Vec3 haze,
            Vec3 sky,
            float sunPitch)
        {
            Asphalt = asphalt;
            Paving = paving;
            Buildings = buildings;
            Sun = sun;
            Ambient = ambient;
            Haze = haze;
            Sky = sky;
            SunPitch = sunPitch;
        }

        public Vec3 Asphalt { get; }

        /// <summary>Over the pavements and plazas.</summary>
        public Vec3 Paving { get; }

        public Vec3 Buildings { get; }

        /// <summary>Over the sun's colour.</summary>
        public Vec3 Sun { get; }

        /// <summary>Over the light from the sky, the horizon and the ground alike.</summary>
        public Vec3 Ambient { get; }

        public Vec3 Haze { get; }

        /// <summary>Over the procedural sky's tint, which says how much of each colour the air scatters.</summary>
        public Vec3 Sky { get; }

        /// <summary>How high the sun stands, in degrees: a low one brings a sunset and long shadows.</summary>
        public float SunPitch { get; }

        /// <summary><paramref name="colour"/> under <paramref name="tint"/>.</summary>
        public static Rgb Tinted(Rgb colour, Vec3 tint) =>
            Rgb.FromFloats(colour.R / 255f * tint.X, colour.G / 255f * tint.Y, colour.B / 255f * tint.Z);
    }
}
