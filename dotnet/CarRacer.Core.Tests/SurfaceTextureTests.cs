using System;
using System.Collections.Generic;
using System.Linq;
using CarRacer.Core.Art;
using CarRacer.Core.Numerics;
using CarRacer.Core.Track;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class SurfaceTextureTests
    {
        private const int AsphaltSize = SurfaceTextures.AsphaltSize;
        private const int GrassSize = SurfaceTextures.GrassSize;
        private const int BarrierWidth = SurfaceTextures.BarrierWidth;
        private const int BarrierHeight = SurfaceTextures.BarrierHeight;
        private const int FloorSize = SurfaceTextures.FloorSize;
        private const int PanelWidth = SurfaceTextures.PanelWidth;
        private const int PanelHeight = SurfaceTextures.PanelHeight;
        private const int SkidMarkWidth = SurfaceTextures.SkidMarkWidth;
        private const int SkidMarkHeight = SurfaceTextures.SkidMarkHeight;
        private const int SmokeSize = SurfaceTextures.SmokeSize;
        private const int GlowSize = SurfaceTextures.GlowSize;
        private const int ScorchSize = SurfaceTextures.ScorchSize;
        private const int OilSize = SurfaceTextures.OilSize;

        private static readonly byte[] Asphalt = SurfaceTextures.Asphalt();
        private static readonly byte[] Grass = SurfaceTextures.Grass();
        private static readonly byte[] Barrier = SurfaceTextures.Barrier();
        private static readonly byte[] Concrete = SurfaceTextures.Concrete();
        private static readonly byte[] Dirt = SurfaceTextures.Dirt();
        private static readonly byte[] Street = SurfaceTextures.StreetAsphalt();
        private static readonly byte[] Paving = SurfaceTextures.Paving();
        private static readonly byte[] BowlWall = SurfaceTextures.BowlWall();
        private static readonly byte[] StadiumWall = SurfaceTextures.StadiumWall();
        private static readonly byte[] SkidMark = SurfaceTextures.SkidMark();
        private static readonly byte[] SmokePuff = SurfaceTextures.SmokePuff();
        private static readonly byte[] SpaceRoad = SurfaceTextures.Asphalt(TrackSetting.Space);
        private static readonly byte[] SpaceBarrier = SurfaceTextures.Barrier(TrackSetting.Space);
        private static readonly byte[] Lake = SurfaceTextures.Water();
        private static readonly byte[] WaterCourse = SurfaceTextures.Asphalt(TrackSetting.Water);
        private static readonly byte[] Boom = SurfaceTextures.Barrier(TrackSetting.Water);
        private static readonly byte[] Ripples = SurfaceTextures.WaterRipples();
        private static readonly byte[] Glow = SurfaceTextures.Glow();
        private static readonly byte[] Scorch = SurfaceTextures.Scorch();
        private static readonly byte[] OilSlick = SurfaceTextures.OilSlick();
        private static readonly byte[] OilSheen = SurfaceTextures.OilSheen();

        [Fact]
        public void EachTextureIsOpaqueAndTheSizeItSays()
        {
            Assert.Equal(AsphaltSize * AsphaltSize * 4, Asphalt.Length);
            Assert.Equal(GrassSize * GrassSize * 4, Grass.Length);
            Assert.Equal(BarrierWidth * BarrierHeight * 4, Barrier.Length);
            foreach (var floor in new[] { Concrete, Dirt, Street, Paving })
            {
                Assert.Equal(FloorSize * FloorSize * 4, floor.Length);
            }

            foreach (var panel in new[] { BowlWall, StadiumWall })
            {
                Assert.Equal(PanelWidth * PanelHeight * 4, panel.Length);
            }

            var textures = new[] { Asphalt, Grass, Barrier, Concrete, Dirt, Street, Paving, BowlWall, StadiumWall };
            foreach (var texture in textures)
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
            Assert.Equal(Concrete, SurfaceTextures.Concrete());
            Assert.Equal(Dirt, SurfaceTextures.Dirt());
            Assert.Equal(Street, SurfaceTextures.StreetAsphalt());
            Assert.Equal(Paving, SurfaceTextures.Paving());
            Assert.Equal(BowlWall, SurfaceTextures.BowlWall());
            Assert.Equal(StadiumWall, SurfaceTextures.StadiumWall());
            Assert.Equal(SkidMark, SurfaceTextures.SkidMark());
            Assert.Equal(SmokePuff, SurfaceTextures.SmokePuff());
            Assert.Equal(Glow, SurfaceTextures.Glow());
            Assert.Equal(Scorch, SurfaceTextures.Scorch());
            Assert.Equal(OilSlick, SurfaceTextures.OilSlick());
            Assert.Equal(OilSheen, SurfaceTextures.OilSheen());
        }

        // The road repeats along its length and the grass and arena floors both ways; a seam would show every few
        // metres. (The barrier wraps at a joint between blocks, where the colour changes anyway, and each wall panel
        // covers a wall segment's face once.)
        [Fact]
        public void TheRoadGrassAndArenaFloorsTileWithoutASeam()
        {
            AssertSeamless(Asphalt, AsphaltSize, AsphaltSize);
            AssertSeamless(SpaceRoad, AsphaltSize, AsphaltSize);
            var tiling = new[]
            {
                (Grass, GrassSize), (Concrete, FloorSize), (Dirt, FloorSize), (Street, FloorSize), (Paving, FloorSize),
            };
            foreach (var (texture, size) in tiling)
            {
                AssertSeamless(texture, size, size);
                AssertSeamless(Transpose(texture, size, size), size, size);
            }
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
        public void SpacesRoadIsBlueGreyWithACyanLineAndItsWallsVioletAndIce()
        {
            Assert.Equal(SpaceRoad, SurfaceTextures.Asphalt(TrackSetting.Space));
            Assert.Equal(SpaceBarrier, SurfaceTextures.Barrier(TrackSetting.Space));
            int from = (int)Math.Ceiling(SurfaceTextures.EdgeLineFrom * AsphaltSize);
            int to = (int)Math.Floor(SurfaceTextures.EdgeLineTo * AsphaltSize);
            var line = MeanColour(SpaceRoad, AsphaltSize, from, to, 0, AsphaltSize);
            Assert.True(line.G > 0.7 && line.B > 0.7 && line.R < 0.6, $"line {line}");
            var deck = MeanColour(SpaceRoad, AsphaltSize, AsphaltSize / 4, AsphaltSize * 3 / 4, 0, AsphaltSize);
            Assert.True(deck.B > 1.3 * deck.R && deck.B < 0.4, $"deck {deck}");

            int half = BarrierWidth / 2;
            int top = BarrierHeight / 2;
            var violet = MeanColour(SpaceBarrier, BarrierWidth, 0, half, top, BarrierHeight);
            Assert.True(violet.B > violet.R && violet.R > 1.5 * violet.G, $"violet block {violet}");
            var ice = MeanColour(SpaceBarrier, BarrierWidth, half, BarrierWidth, top, BarrierHeight);
            Assert.True(ice.B > ice.G && ice.G > ice.R && ice.R > 0.4, $"ice block {ice}");
        }

        [Fact]
        public void TheLakeIsBlueGreenWaterThatTilesAndTheCourseOnItHasALineOfOrangeFloatsNearEachEdge()
        {
            Assert.Equal(Lake, SurfaceTextures.Water());
            Assert.Equal(WaterCourse, SurfaceTextures.Asphalt(TrackSetting.Water));
            AssertSeamless(Lake, GrassSize, GrassSize);
            AssertSeamless(Transpose(Lake, GrassSize, GrassSize), GrassSize, GrassSize);
            AssertSeamless(WaterCourse, AsphaltSize, AsphaltSize);

            var lake = MeanColour(Lake, GrassSize, 0, GrassSize, 0, GrassSize);
            Assert.True(lake.B > lake.G && lake.G > 2 * lake.R && lake.B < 0.6, $"lake {lake}");
            var course = MeanColour(WaterCourse, AsphaltSize, AsphaltSize / 4, AsphaltSize * 3 / 4, 0, AsphaltSize);
            Assert.True(course.B > course.G && course.G > 2 * course.R, $"course {course}");

            // A float sits on each line every quarter of the tile, the first an eighth of the way along.
            int line = (int)((SurfaceTextures.EdgeLineFrom + SurfaceTextures.EdgeLineTo) / 2f * AsphaltSize);
            foreach (int x in new[] { line, AsphaltSize - 1 - line })
            {
                var buoy = MeanColour(WaterCourse, AsphaltSize, x - 1, x + 2, AsphaltSize / 8 - 1, AsphaltSize / 8 + 2);
                Assert.True(buoy.R > 0.7 && buoy.R > 1.5 * buoy.G && buoy.G > 2 * buoy.B, $"float at {x}: {buoy}");
            }

            int half = BarrierWidth / 2;
            int top = BarrierHeight / 2;
            var orange = MeanColour(Boom, BarrierWidth, 0, half, top, BarrierHeight);
            Assert.True(orange.R > 1.5 * orange.G && orange.G > 2 * orange.B, $"orange boom {orange}");
            var white = MeanColour(Boom, BarrierWidth, half, BarrierWidth, top, BarrierHeight);
            Assert.True(white.R > 0.7 && white.G > 0.7 && white.B > 0.7, $"white boom {white}");
        }

        [Fact]
        public void TheWatersRipplesAreUnitNormalsTiltedAFewDegreesThatTile()
        {
            const int size = SurfaceTextures.RippleSize;
            Assert.Equal(size * size * 4, Ripples.Length);
            Assert.Equal(Ripples, SurfaceTextures.WaterRipples());

            Vec3 NormalAt(int x, int y)
            {
                int i = (((y % size) + size) % size * size + ((x % size) + size) % size) * 4;
                return new Vec3(Ripples[i], Ripples[i + 1], Ripples[i + 2]) / 127.5f - new Vec3(1f, 1f, 1f);
            }

            var tilts = new List<double>();
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var normal = NormalAt(x, y);
                    Assert.InRange(normal.Length, 0.98f, 1.02f);
                    Assert.Equal(255, Ripples[(y * size + x) * 4 + 3]);
                    tilts.Add(Math.Acos(Math.Min(1f, normal.Z)) * 180 / Math.PI);
                }
            }

            // Enough to scatter the sun into glints, never so steep the water looks like rock.
            Assert.InRange(tilts.Average(), 4, 15);
            Assert.InRange(tilts.Max(), 10, 35);

            AssertSeamless(Ripples, size, size);
            AssertSeamless(Transpose(Ripples, size, size), size, size);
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
        public void TheArenaFloorsAreGreyConcreteInSlabsAndBrownDirt()
        {
            var dirt = MeanColour(Dirt, FloorSize, 0, FloorSize, 0, FloorSize);
            Assert.True(dirt.R > dirt.G && dirt.G > dirt.B, $"dirt {dirt}");

            var concrete = MeanColour(Concrete, FloorSize, 1, FloorSize - 1, 1, FloorSize - 1);
            bool grey = Math.Abs(concrete.R - concrete.G) < 0.03 && Math.Abs(concrete.G - concrete.B) < 0.03;
            Assert.True(grey, $"concrete {concrete}");

            // The joints run round the edge of each tile.
            double slab = MeanLuma(Concrete, FloorSize, 1, FloorSize - 1, 1, FloorSize - 1);
            Assert.True(MeanLuma(Concrete, FloorSize, 0, 1, 0, FloorSize) < 0.7 * slab);
            Assert.True(MeanLuma(Concrete, FloorSize, 0, FloorSize, FloorSize - 1, FloorSize) < 0.7 * slab);
        }

        [Fact]
        public void TheCitysStreetsAreDarkAsphaltAndItsPavementsPaleSlabs()
        {
            double street = MeanLuma(Street, FloorSize, 0, FloorSize, 0, FloorSize);
            Assert.InRange(street, 0.2, 0.35);
            Assert.InRange(MeanLuma(Street, FloorSize, 0, FloorSize, 0, FloorSize / 8), 0.2, 0.35);

            // Two by two slabs, with a joint round each.
            int half = FloorSize / 2;
            double slab = MeanLuma(Paving, FloorSize, 2, half - 2, 2, half - 2);
            Assert.True(slab > 1.8 * street, $"paving {slab} against the street's {street}");
            Assert.True(MeanLuma(Paving, FloorSize, half - 1, half + 1, 0, FloorSize) < 0.75 * slab);
            Assert.True(MeanLuma(Paving, FloorSize, 0, FloorSize, half - 1, half + 1) < 0.75 * slab);
        }

        [Fact]
        public void TheWallPanelsAreOrangeAndBluePaddingScuffedAtBumperHeightWithADarkSeam()
        {
            var orange = MeanColour(BowlWall, PanelWidth, 2, PanelWidth - 2, 2, PanelHeight - 2);
            Assert.True(orange.R > orange.G && orange.G > 1.5 * orange.B, $"bowl wall {orange}");
            var blue = MeanColour(StadiumWall, PanelWidth, 2, PanelWidth - 2, 2, PanelHeight - 2);
            Assert.True(blue.B > 1.5 * blue.G && blue.G > blue.R, $"stadium wall {blue}");

            foreach (var panel in new[] { BowlWall, StadiumWall })
            {
                // Scuffs are streaks a few pixels tall, so look for the darkest 8 by 4 patch at bumper height (from
                // three sixteenths of the way up to seven) rather than the band's mean, which the panel's shading
                // darkens anyway.
                double top = MeanLuma(panel, PanelWidth, 2, PanelWidth - 2, PanelHeight * 6 / 10, PanelHeight * 9 / 10);
                int bumper = PanelHeight * 3 / 16;
                double scuff = Enumerable.Range(0, (PanelWidth - 4) / 8 * 4)
                    .Min(i =>
                    {
                        int x = 2 + i / 4 * 8;
                        int y = bumper + i % 4 * 4;
                        return MeanLuma(panel, PanelWidth, x, x + 8, y, y + 4);
                    });
                Assert.True(scuff < 0.7 * top, $"darkest patch at bumper height {scuff:F2}, top {top:F2}");
                Assert.True(MeanLuma(panel, PanelWidth, 0, 2, 0, PanelHeight) < 0.7 * top);
            }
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

        [Fact]
        public void TheSmokePuffIsAGreyBillowDenseInTheMiddleLumpyAtItsEdgeAndClearAtTheBorder()
        {
            Assert.Equal(SmokeSize * SmokeSize * 4, SmokePuff.Length);
            for (int i = 0; i < SmokePuff.Length; i += 4)
            {
                Assert.True(SmokePuff[i] == SmokePuff[i + 1] && SmokePuff[i + 1] == SmokePuff[i + 2], $"pixel {i / 4}");
            }

            double Alpha(double x, double y) => SmokePuff[((int)y * SmokeSize + (int)x) * 4 + 3] / 255.0;

            // Drawn turned any way, the square's edge must never show.
            for (int i = 0; i < SmokeSize; i++)
            {
                Assert.Equal(0, Alpha(i, 0) + Alpha(i, SmokeSize - 1) + Alpha(0, i) + Alpha(SmokeSize - 1, i));
            }

            const double middle = SmokeSize / 2.0;
            Assert.InRange(Alpha(middle, middle), 0.7, 1.0);
            Assert.InRange(MeanLuma(SmokePuff, SmokeSize, 24, 40, 24, 40), 0.7, 1.0);

            // A billow, not a disc: halfway out, it is thick in some directions and thin in others.
            const double halfway = 0.3 * SmokeSize;
            var ring = Enumerable.Range(0, 32)
                .Select(k => k * Math.PI / 16)
                .Select(angle => Alpha(middle + halfway * Math.Cos(angle), middle + halfway * Math.Sin(angle)))
                .ToArray();
            Assert.True(ring.Max() - ring.Min() > 0.3, $"halfway out {ring.Min():F2} to {ring.Max():F2}");
        }

        [Fact]
        public void TheGlowIsWhiteBrightestInTheMiddleAndFadesEvenlyToNothingAtTheBorder()
        {
            Assert.Equal(GlowSize * GlowSize * 4, Glow.Length);
            Assert.True(Enumerable.Range(0, Glow.Length).Where(i => i % 4 != 3).All(i => Glow[i] == 255));

            double Alpha(double x, double y) => Glow[((int)y * GlowSize + (int)x) * 4 + 3] / 255.0;
            AssertClearBorder(Alpha, GlowSize);

            const double middle = GlowSize / 2.0;
            Assert.InRange(Alpha(middle, middle), 0.95, 1.0);

            // Round, and dimmer at every step out from the middle.
            double previous = 1.0;
            foreach (double fraction in new[] { 0.2, 0.4, 0.6, 0.8 })
            {
                var ring = Ring(Alpha, GlowSize, fraction);
                Assert.True(ring.Max() - ring.Min() < 0.1, $"at {fraction}: {ring.Min():F2} to {ring.Max():F2}");
                Assert.True(ring.Max() < previous, $"at {fraction}: {ring.Max():F2}, inside {previous:F2}");
                previous = ring.Min();
            }
        }

        [Fact]
        public void TheScorchIsWhiteStrongestInTheMiddleStreakedOutwardsAndClearAtTheBorder()
        {
            Assert.Equal(ScorchSize * ScorchSize * 4, Scorch.Length);
            Assert.True(Enumerable.Range(0, Scorch.Length).Where(i => i % 4 != 3).All(i => Scorch[i] == 255));

            double Alpha(double x, double y) => Scorch[((int)y * ScorchSize + (int)x) * 4 + 3] / 255.0;
            AssertClearBorder(Alpha, ScorchSize);

            const double middle = ScorchSize / 2.0;
            Assert.InRange(Alpha(middle, middle), 0.75, 1.0);

            // Flung out in streaks: halfway out, it reaches further in some directions than others.
            var halfway = Ring(Alpha, ScorchSize, 0.5);
            Assert.True(halfway.Max() - halfway.Min() > 0.3, $"halfway out {halfway.Min():F2} to {halfway.Max():F2}");
            Assert.True(Ring(Alpha, ScorchSize, 0.2).Average() > halfway.Average());
        }

        [Fact]
        public void TheOilSlickIsADarkPuddleSpreadInLobesAndClearAtTheBorder()
        {
            Assert.Equal(OilSize * OilSize * 4, OilSlick.Length);

            double Alpha(double x, double y) => OilSlick[((int)y * OilSize + (int)x) * 4 + 3] / 255.0;
            AssertClearBorder(Alpha, OilSize);

            const int middle = OilSize / 2;
            Assert.Equal(1.0, Alpha(middle, middle));
            Assert.InRange(MeanLuma(OilSlick, OilSize, middle - 4, middle + 4, middle - 4, middle + 4), 0.0, 0.06);

            // Spread in lobes: two-thirds of the way out it is oil one way and clear road another.
            var lobes = Ring(Alpha, OilSize, 0.67);
            Assert.Equal(1.0, lobes.Max());
            Assert.Equal(0.0, lobes.Min());
        }

        [Fact]
        public void TheOilSheenGlintsOnlyOnTheOilWithRainbowStreaksStrongestTowardsItsEdge()
        {
            Assert.Equal(OilSize * OilSize * 4, OilSheen.Length);
            var pixels = Enumerable.Range(0, OilSize * OilSize).ToArray();
            Assert.All(pixels.Where(p => OilSlick[p * 4 + 3] == 0), p => Assert.Equal(0, OilSheen[p * 4 + 3]));

            // Faint over the deep middle, brighter where the film thins.
            double Alpha(double x, double y) => OilSheen[((int)y * OilSize + (int)x) * 4 + 3] / 255.0;
            Assert.True(Ring(Alpha, OilSize, 0.55).Average() > 1.5 * Ring(Alpha, OilSize, 0.1).Average());

            // A rainbow: where it shows strongly, red is the strongest colour in places, green in others and blue in
            // others.
            var strongest = pixels
                .Where(p => OilSheen[p * 4 + 3] > 0.4 * 255)
                .Select(p => Enumerable.Range(0, 3).OrderByDescending(c => OilSheen[p * 4 + c]).First())
                .Distinct();
            Assert.Equal(new[] { 0, 1, 2 }, strongest.OrderBy(c => c));
        }

        /// <summary>Asserts a texture drawn turned any way shows no square: its outermost pixels are clear.</summary>
        private static void AssertClearBorder(Func<double, double, double> alpha, int size)
        {
            for (int i = 0; i < size; i++)
            {
                Assert.Equal(0, alpha(i, 0) + alpha(i, size - 1) + alpha(0, i) + alpha(size - 1, i));
            }
        }

        /// <summary>The alpha at 64 points round a circle <paramref name="fraction"/> of the way out.</summary>
        private static double[] Ring(Func<double, double, double> alpha, int size, double fraction)
        {
            double middle = size / 2.0;
            double radius = fraction * middle;
            return Enumerable.Range(0, 64)
                .Select(k => k * Math.PI / 32)
                .Select(angle => alpha(middle + radius * Math.Cos(angle), middle + radius * Math.Sin(angle)))
                .ToArray();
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
