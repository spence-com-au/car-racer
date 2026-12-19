using System;
using System.Linq;
using CarRacer.Core.Art;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class SurfaceTextureTests
    {
        private const int AsphaltSize = SurfaceTextures.AsphaltSize;
        private const int GrassSize = SurfaceTextures.GrassSize;
        private const int BarrierWidth = SurfaceTextures.BarrierWidth;
        private const int BarrierHeight = SurfaceTextures.BarrierHeight;
        private const int SkidMarkWidth = SurfaceTextures.SkidMarkWidth;
        private const int SkidMarkHeight = SurfaceTextures.SkidMarkHeight;

        private static readonly byte[] Asphalt = SurfaceTextures.Asphalt();
        private static readonly byte[] Grass = SurfaceTextures.Grass();
        private static readonly byte[] Barrier = SurfaceTextures.Barrier();
        private static readonly byte[] SkidMark = SurfaceTextures.SkidMark();

        [Fact]
        public void EachTextureIsOpaqueAndTheSizeItSays()
        {
            Assert.Equal(AsphaltSize * AsphaltSize * 4, Asphalt.Length);
            Assert.Equal(GrassSize * GrassSize * 4, Grass.Length);
            Assert.Equal(BarrierWidth * BarrierHeight * 4, Barrier.Length);
            foreach (var texture in new[] { Asphalt, Grass, Barrier })
            {
                Assert.True(Enumerable.Range(0, texture.Length / 4).All(i => texture[i * 4 + 3] == 255));
            }
        }

        [Fact]
        public void EachTextureIsTheSameEveryTime()
        {
            Assert.Equal(Asphalt, SurfaceTextures.Asphalt());
            Assert.Equal(Grass, SurfaceTextures.Grass());
            Assert.Equal(Barrier, SurfaceTextures.Barrier());
            Assert.Equal(SkidMark, SurfaceTextures.SkidMark());
        }

        // The road repeats along its length and the grass both ways; a seam would show every few metres. (The barrier
        // wraps at a joint between blocks, where the colour changes anyway; its noise is the same.)
        [Fact]
        public void TheRoadAndGrassTileWithoutASeam()
        {
            AssertSeamless(Asphalt, AsphaltSize, AsphaltSize);
            AssertSeamless(Grass, GrassSize, GrassSize);
            AssertSeamless(Transpose(Grass, GrassSize, GrassSize), GrassSize, GrassSize);
        }

        [Fact]
        public void TheRoadIsDarkGreyWithAWhiteLineNearEachEdge()
        {
            int from = (int)Math.Ceiling(SurfaceTextures.EdgeLineFrom * AsphaltSize);
            int to = (int)Math.Floor(SurfaceTextures.EdgeLineTo * AsphaltSize);
            Assert.InRange(MeanLuma(Asphalt, AsphaltSize, from, to, 0, AsphaltSize), 0.7, 1.0);
            Assert.InRange(MeanLuma(Asphalt, AsphaltSize, AsphaltSize - to, AsphaltSize - from, 0, AsphaltSize), 0.7, 1.0);
            Assert.InRange(MeanLuma(Asphalt, AsphaltSize, AsphaltSize / 4, AsphaltSize * 3 / 4, 0, AsphaltSize), 0.2, 0.35);
        }

        [Fact]
        public void TheGrassIsGreenAndNotFlat()
        {
            var (r, g, b) = MeanColour(Grass, GrassSize, 0, GrassSize, 0, GrassSize);
            Assert.True(g > r && r > b, $"mean colour {r:F2}, {g:F2}, {b:F2}");

            // Patches a metre or two across: the luma of 16-pixel blocks varies, not just pixel to pixel.
            var blocks = Enumerable.Range(0, GrassSize / 16 * (GrassSize / 16))
                .Select(i => MeanLuma(Grass, GrassSize, i % (GrassSize / 16) * 16, i % (GrassSize / 16) * 16 + 16, i / (GrassSize / 16) * 16, i / (GrassSize / 16) * 16 + 16))
                .ToArray();
            double mean = blocks.Average();
            Assert.True(Math.Sqrt(blocks.Average(l => (l - mean) * (l - mean))) > 0.02);
        }

        [Fact]
        public void TheBarrierIsARedBlockThenAWhiteOneWithGrimeAtItsFoot()
        {
            int half = BarrierWidth / 2;
            int top = BarrierHeight / 2;
            var (r, g, _) = MeanColour(Barrier, BarrierWidth, 0, half, top, BarrierHeight);
            Assert.True(r > 2 * g, $"red block {r:F2}, {g:F2}");
            var white = MeanColour(Barrier, BarrierWidth, half, BarrierWidth, top, BarrierHeight);
            Assert.True(white.R > 0.7 && white.G > 0.7 && white.B > 0.7, $"white block {white}");

            double foot = MeanLuma(Barrier, BarrierWidth, half, BarrierWidth, 0, BarrierHeight / 10);
            Assert.True(foot < 0.8 * MeanLuma(Barrier, BarrierWidth, half, BarrierWidth, top, BarrierHeight));
        }

        [Fact]
        public void TheSkidMarkIsWhiteAndStrongestAlongItsMiddleInStreaks()
        {
            Assert.Equal(SkidMarkWidth * SkidMarkHeight * 4, SkidMark.Length);
            Assert.True(Enumerable.Range(0, SkidMark.Length).Where(i => i % 4 != 3).All(i => SkidMark[i] == 255));

            double Alpha(int x, int y) => SkidMark[(y * SkidMarkWidth + x) * 4 + 3] / 255.0;
            var columns = Enumerable.Range(0, SkidMarkWidth)
                .Select(x => Enumerable.Range(0, SkidMarkHeight).Average(y => Alpha(x, y)))
                .ToArray();
            double left = columns[0], right = columns[SkidMarkWidth - 1];
            Assert.True(left < 0.1 && right < 0.1, $"edges {left:F2}, {right:F2}");

            // The tread streaks the mark along its length, so its middle columns differ: grain alone would even out
            // down each.
            var middle = columns.Skip(SkidMarkWidth / 4).Take(SkidMarkWidth / 2).ToArray();
            Assert.InRange(middle.Average(), 0.5, 0.9);
            Assert.True(middle.Max() - middle.Min() > 0.15, $"middle columns {middle.Min():F2} to {middle.Max():F2}");
        }

        /// <summary>
        /// Asserts the step in brightness from the last rows to the first, where the texture wraps, is no bigger than the
        /// steps between neighbouring rows inside it. Rows are averaged in bands, and the bands in blocks, so the
        /// pixel-to-pixel grain evens out and a mismatch in the larger patches would stand out.
        /// </summary>
        private static void AssertSeamless(byte[] rgba, int width, int height)
        {
            double seam = BandStep(rgba, width, height, 0);
            double inside = Enumerable.Range(1, 15).Select(i => BandStep(rgba, width, height, i * height / 16)).Max();
            Assert.True(seam <= inside, $"seam step {seam:F4}, largest inside {inside:F4}");
        }

        /// <summary>The mean change in 16-pixel blocks' brightness from the 4 rows below <paramref name="row"/> to the 4 from it, wrapping.</summary>
        private static double BandStep(byte[] rgba, int width, int height, int row)
        {
            const int band = 4;
            const int block = 16;
            double total = 0;
            for (int x = 0; x < width; x += block)
            {
                double below = 0;
                double above = 0;
                for (int i = 0; i < band; i++)
                {
                    below += MeanLuma(rgba, width, x, x + block, (row - 1 - i + height) % height, (row - 1 - i + height) % height + 1);
                    above += MeanLuma(rgba, width, x, x + block, (row + i) % height, (row + i) % height + 1);
                }

                total += Math.Abs(below - above) / band;
            }

            return total / (width / block);
        }

        private static double MeanLuma(byte[] rgba, int width, int x0, int x1, int y0, int y1)
        {
            var (r, g, b) = MeanColour(rgba, width, x0, x1, y0, y1);
            return 0.299 * r + 0.587 * g + 0.114 * b;
        }

        /// <summary>The mean colour, 0..1 a channel, of columns <paramref name="x0"/> to <paramref name="x1"/> and rows <paramref name="y0"/> to <paramref name="y1"/> (ends excluded).</summary>
        private static (double R, double G, double B) MeanColour(byte[] rgba, int width, int x0, int x1, int y0, int y1)
        {
            double r = 0;
            double g = 0;
            double b = 0;
            for (int y = y0; y < y1; y++)
            {
                for (int x = x0; x < x1; x++)
                {
                    int i = (y * width + x) * 4;
                    r += rgba[i];
                    g += rgba[i + 1];
                    b += rgba[i + 2];
                }
            }

            double count = (x1 - x0) * (y1 - y0) * 255.0;
            return (r / count, g / count, b / count);
        }

        /// <summary>The texture with rows and columns swapped, so a check along rows runs along columns instead.</summary>
        private static byte[] Transpose(byte[] rgba, int width, int height)
        {
            var transposed = new byte[rgba.Length];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    Array.Copy(rgba, (y * width + x) * 4, transposed, (x * height + y) * 4, 4);
                }
            }

            return transposed;
        }
    }
}
