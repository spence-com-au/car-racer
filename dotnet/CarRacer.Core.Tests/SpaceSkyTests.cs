using System;
using System.Linq;
using CarRacer.Core.Art;
using CarRacer.Core.Numerics;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class SpaceSkyTests
    {
        private const int Width = SpaceSky.Width;
        private const int Height = SpaceSky.Height;

        private static readonly byte[] Sky = SpaceSky.Draw();

        [Fact]
        public void TheSkyIsOpaqueTheSizeItSaysAndTheSameEveryTime()
        {
            Assert.Equal(Width * Height * 4, Sky.Length);
            Assert.True(Enumerable.Range(0, Width * Height).All(i => Sky[i * 4 + 3] == 255));
            Assert.Equal(Sky, SpaceSky.Draw());
        }

        // Unity's panoramic skybox: u = 0.5 - atan2(z, x) / 2π round the horizon, v = 1 - acos(y) / π up it.
        [Fact]
        public void EachWayLandsWhereUnitysPanoramicSkyboxLooksForIt()
        {
            AssertTexel(0.5f, 0.5f, Vec3.Right);
            AssertTexel(0.25f, 0.5f, Vec3.Forward);
            AssertTexel(0.75f, 0.5f, -Vec3.Forward);
            AssertTexel(0f, 0.5f, -Vec3.Right);
            Assert.Equal(1f, SpaceSky.Texel(Vec3.Up).V, 4);
            Assert.Equal(0f, SpaceSky.Texel(-Vec3.Up).V, 4);

            var way = new Vec3(0.3f, -0.4f, -0.8f).Normalized;
            var (u, v) = SpaceSky.Texel(way);
            Assert.True(Vec3.Distance(way, SpaceSky.Direction(u, v)) < 1e-4f);
        }

        // Daylight's sun is Quaternion.Euler(SunPitch, SunYaw, 0), whose light shines down (-0.383, -0.643, 0.663).
        [Fact]
        public void TheSunIsDrawnWhereTheSunlightComesFrom()
        {
            Assert.True(Vec3.Distance(new Vec3(0.383f, 0.643f, -0.663f), SpaceSky.TowardsSun) < 1e-3f);
            Assert.True(Luma(SpaceSky.TowardsSun) > 0.95, $"sun {Luma(SpaceSky.TowardsSun):F2}");
        }

        [Fact]
        public void ThePlanetIsLitOnTheSunsSideAndDarkOnTheOther()
        {
            var planet = SpaceSky.TowardsPlanet;
            float near = MathF.Sin(SpaceSky.PlanetRadiusDegrees * MathF.PI / 180f) * 0.7f;
            var sunwards = (SpaceSky.TowardsSun - planet * Vec3.Dot(SpaceSky.TowardsSun, planet)).Normalized;
            double lit = Luma((planet + sunwards * near).Normalized);
            double dark = Luma((planet - sunwards * near).Normalized);
            Assert.True(lit > 0.4 && dark < 0.1, $"lit {lit:F2}, dark {dark:F2}");
        }

        // Stars are the brightest texels; across the sky's top and its bottom, which the band and the planet keep off,
        // there are about as many to the patch of sky as round the horizon.
        [Fact]
        public void SpaceIsDarkWithStarsSpreadEvenlyOverIt()
        {
            int Stars(int fromRow, int toRow) => Enumerable.Range(fromRow * Width, (toRow - fromRow) * Width)
                .Count(i => Sky[i * 4] + Sky[i * 4 + 1] + Sky[i * 4 + 2] > 3 * 60);
            double SolidAngle(int fromRow, int toRow) =>
                Math.Cos(Math.PI * (1.0 - (double)toRow / Height))
                - Math.Cos(Math.PI * (1.0 - (double)fromRow / Height));

            int top = Height * 7 / 8;
            double nearPole = Stars(top, Height) / -SolidAngle(top, Height);
            double bottom = Stars(0, Height / 8) / -SolidAngle(0, Height / 8);
            Assert.InRange(nearPole / bottom, 0.8, 1.25);
            Assert.True(Stars(top, Height) > 200, $"{Stars(top, Height)} stars");

            double meanLuma = Enumerable.Range(top * Width, (Height - top) * Width)
                .Average(i => Sky[i * 4 + 1] / 255.0);
            Assert.True(meanLuma < 0.05, $"mean {meanLuma:F3}");
        }

        private static void AssertTexel(float u, float v, Vec3 direction)
        {
            var texel = SpaceSky.Texel(direction);
            float off = MathF.Abs(texel.U - u);
            Assert.True(off < 1e-4f || MathF.Abs(off - 1f) < 1e-4f, $"u {texel.U}");
            Assert.Equal(v, texel.V, 4);
        }

        private static double Luma(Vec3 direction)
        {
            var (u, v) = SpaceSky.Texel(direction);
            int x = Math.Min(Width - 1, (int)(u * Width));
            int y = Math.Min(Height - 1, (int)(v * Height));
            int i = (y * Width + x) * 4;
            return (0.299 * Sky[i] + 0.587 * Sky[i + 1] + 0.114 * Sky[i + 2]) / 255.0;
        }
    }
}
