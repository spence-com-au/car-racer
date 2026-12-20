using System;
using System.Linq;
using CarRacer.Core.Art;
using CarRacer.Core.Numerics;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class LightningBoltTests
    {
        private const float Roughness = 0.3f;

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void ABoltRunsFromOneEndOfItsLineToTheOtherAndNeverStraysFurtherThanItsRoughness(int seed)
        {
            var kinks = Kinked(33, new Random(seed).NextDouble);
            Assert.Equal(default, kinks[0]);
            Assert.Equal(default, kinks[^1]);
            Assert.All(kinks, k => Assert.InRange(Math.Max(Math.Abs(k.X), Math.Abs(k.Y)), 0f, Roughness));
        }

        [Theory]
        [InlineData(0.0)]
        [InlineData(0.999999)]
        public void EvenStrayingAsFarAsItCanEveryTimeItStaysWithinItsRoughness(double extreme)
        {
            var kinks = Kinked(33, () => extreme);
            Assert.All(kinks, k => Assert.InRange(Math.Max(Math.Abs(k.X), Math.Abs(k.Y)), 0f, Roughness));
            Assert.True(Math.Abs(kinks[16].X) > Roughness / 3f);
        }

        [Fact]
        public void ItZigzagsAtEveryScaleWithTheFinerKinksTheSmaller()
        {
            var kinks = Kinked(33, new Random(7).NextDouble);

            // How far the points halfway between others stray from those others' middle, at each scale.
            double Stray(int step) => Enumerable.Range(0, 32 / step)
                .Select(i => i * step)
                .Average(from => Distance(kinks[from + step / 2], kinks[from], kinks[from + step]));

            Assert.True(Stray(32) > Stray(8));
            Assert.True(Stray(8) > Stray(2));
            Assert.True(Stray(2) > 0);
        }

        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(10)]
        public void ABoltNeedsAPowerOfTwoPlusOnePoints(int points)
        {
            Assert.Throws<ArgumentException>(() => Kinked(points, () => 0.5));
        }

        [Fact]
        public void ABoltFlaresWithEachStrokeAndFadesFastBetweenThem()
        {
            Assert.Equal(1f, LightningBolt.Brightness(0f, 3));
            Assert.InRange(LightningBolt.Brightness(0.1f, 3), 0f, 0.2f);
            Assert.Equal(1f, LightningBolt.Brightness(0.12f, 3));
            Assert.Equal(1f, LightningBolt.Brightness(0.27f, 3));

            // A fork shows only with the first stroke.
            Assert.InRange(LightningBolt.Brightness(0.12f, 1), 0f, 0.2f);
        }

        [Fact]
        public void ABoltIsDarkBeforeItStrikesAndOnceItsTimeIsUp()
        {
            Assert.Equal(0f, LightningBolt.Brightness(-0.01f, 3));
            Assert.Equal(0f, LightningBolt.Brightness(LightningBolt.Seconds, 3));
            Assert.InRange(LightningBolt.Brightness(LightningBolt.Seconds - 0.01f, 3), 0f, 0.02f);
        }

        private static Vec2[] Kinked(int points, Func<double> random01)
        {
            var kinks = new Vec2[points];
            LightningBolt.Kink(kinks, Roughness, random01);
            return kinks;
        }

        private static double Distance(Vec2 point, Vec2 from, Vec2 to)
        {
            double x = point.X - (from.X + to.X) / 2;
            double y = point.Y - (from.Y + to.Y) / 2;
            return Math.Sqrt(x * x + y * y);
        }
    }
}
