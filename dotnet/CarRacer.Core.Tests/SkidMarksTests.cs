using System;
using System.Linq;
using CarRacer.Core.Driving;
using CarRacer.Core.Numerics;
using CarRacer.Core.Physics;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class SkidMarksTests
    {
        private const float Step = SkidMarks.StepMetres;

        /// <summary>How long a wheel takes to roll half a step: 12.5 m/s, a frame each at 50 frames a second.</summary>
        private const float Frame = 0.02f;

        [Fact]
        public void ACarMarksTheGroundOnlyWhenItSlipsSidewaysOrDrifts()
        {
            var ahead = new Vec3(0f, 0f, 20f);
            Assert.Equal(0f, SkidMarks.Slide(0f, ahead, drifting: false));
            Assert.Equal(0f, SkidMarks.Slide(0f, -ahead, drifting: false));
            Assert.Equal(SkidMarks.DriftSlide, SkidMarks.Slide(0f, ahead, drifting: true));

            float gentle = SkidMarks.Slide(0f, new Vec3(3f, 0f, 20f), drifting: false);
            float hard = SkidMarks.Slide(0f, new Vec3(-5f, 0f, 20f), drifting: false);
            Assert.InRange(gentle, 0.01f, hard - 0.1f);
            Assert.Equal(1f, SkidMarks.Slide(0f, new Vec3(SkidMarks.SlipTo, 0f, 20f), drifting: true));

            // Facing +X now, so the same velocity is all slip; but a car barely moving marks nothing.
            Assert.Equal(1f, SkidMarks.Slide(MathF.PI / 2f, ahead, drifting: false));
            var crawling = new Vec3(0f, 0f, SkidMarks.MinSpeed - 0.1f);
            Assert.Equal(0f, SkidMarks.Slide(MathF.PI / 2f, crawling, drifting: true));
        }

        [Fact]
        public void TheRearWheelsSitBehindTheMiddleOnEitherSide()
        {
            var ground = new Vec3(10f, 1f, 20f);
            var (left, right) = SkidMarks.RearWheels(ground, 0f, Footprint.Car);
            Assert.True(left.X < ground.X && right.X > ground.X, $"{left}, {right}");
            Assert.True(left.Z < ground.Z && left.Z == right.Z, $"{left}, {right}");
            Assert.Equal(ground.X - left.X, right.X - ground.X, 4);
            Assert.InRange(right.X - left.X, 0.8f, 1.2f);
            Assert.Equal(ground.Y, left.Y);

            // Facing +X: behind is -X, and its left side is +Z.
            (left, right) = SkidMarks.RearWheels(ground, MathF.PI / 2f, Footprint.Car);
            Assert.True(left.X < ground.X && left.Z > ground.Z && right.Z < ground.Z, $"{left}, {right}");
        }

        [Fact]
        public void ASlidingWheelLaysAStripOfJoinedQuadsATyreWide()
        {
            var marks = new SkidMarks(64, 1);
            Drive(marks, 0, from: 0f, to: 3f, slide: 1f, now: 0f);

            Assert.Equal(6, marks.Version);
            for (int q = 0; q < 6; q++)
            {
                var p = marks.Positions;
                int i = q * 4;
                Assert.Equal(SkidMarks.Width, Vec3.Distance(p[i], p[i + 1]), 4);
                Assert.Equal(SkidMarks.Width, Vec3.Distance(p[i + 2], p[i + 3]), 4);
                Assert.Equal(Step, p[i + 2].Z - p[i].Z, 4);
                Assert.True(p[i].X < p[i + 1].X, "left corner is left of right");
                if (q > 0)
                {
                    Assert.Equal(p[i - 2], p[i]);
                    Assert.Equal(p[i - 1], p[i + 1]);
                    Assert.Equal(marks.Uvs[i - 2].Y % 1f, marks.Uvs[i].Y, 4);
                }
            }

            Assert.Equal(new Vec2(0f, 0f), marks.Uvs[0]);
            Assert.Equal(new Vec2(1f, Step / SkidMarks.TextureMetres), marks.Uvs[3]);
        }

        [Fact]
        public void OnABendEachQuadStartsWhereTheLastEnded()
        {
            var marks = new SkidMarks(64, 1);
            for (int k = 0; k <= 24; k++)
            {
                float angle = k * Step / 2f / 5f;
                marks.Roll(0, new Vec3(5f * MathF.Cos(angle), 0f, 5f * MathF.Sin(angle)), 1f, k * Frame);
            }

            Assert.True(marks.Version >= 6, $"{marks.Version} quads");
            for (int i = 4; i < marks.Version * 4; i += 4)
            {
                Assert.Equal(marks.Positions[i - 2], marks.Positions[i]);
                Assert.Equal(marks.Positions[i - 1], marks.Positions[i + 1]);
            }
        }

        [Fact]
        public void EachQuadFacesUp()
        {
            var marks = new SkidMarks(8, 1);
            Drive(marks, 0, from: 0f, to: 2f, slide: 1f, now: 0f);
            var t = marks.Triangles;
            for (int k = 0; k < 4 * 6; k += 3)
            {
                var p = marks.Positions;
                var normal = Vec3.Cross(p[t[k + 1]] - p[t[k]], p[t[k + 2]] - p[t[k]]);
                Assert.True(normal.Y > 0f, $"triangle {k / 3} faces {normal}");
            }
        }

        [Fact]
        public void AStripStartsSoftlyThenFadesAwayWithAge()
        {
            var marks = new SkidMarks(64, 1);
            float laid = Drive(marks, 0, from: 0f, to: 1f, slide: 0.8f, now: 5f);

            Assert.Equal(0f, marks.Opacity(0, laid));
            Assert.Equal(0f, marks.Opacity(1, laid));
            Assert.Equal(0.8f, marks.Opacity(2, laid), 4);
            Assert.Equal(0.8f, marks.Opacity(6, laid + SkidMarks.LifeSeconds - SkidMarks.FadeSeconds), 4);
            Assert.Equal(0.4f, marks.Opacity(6, laid + SkidMarks.LifeSeconds - SkidMarks.FadeSeconds / 2f), 4);
            Assert.True(marks.Showing(laid + SkidMarks.LifeSeconds - 0.01f));

            Assert.Equal(0f, marks.Opacity(6, laid + SkidMarks.LifeSeconds));
            Assert.False(marks.Showing(laid + SkidMarks.LifeSeconds));
            Assert.False(new SkidMarks(8, 1).Showing(0f));
        }

        [Fact]
        public void AWheelThatStopsSlidingOrJumpsStartsANewStrip()
        {
            var marks = new SkidMarks(64, 1);
            float now = Drive(marks, 0, from: 0f, to: 1f, slide: 1f, now: 0f);
            marks.Roll(0, At(1.25f), 0f, now + Frame);
            now = Drive(marks, 0, from: 1.5f, to: 2.5f, slide: 1f, now: now + 2f * Frame);

            // Two quads a strip, and the second strip starts afresh where its wheel came down again.
            Assert.Equal(4, marks.Version);
            Assert.Equal(1.5f, marks.Positions[8].Z, 4);
            Assert.Equal(0f, marks.Opacity(8, now));

            // Further in a frame than any car could go: a respawn, say.
            marks.Roll(0, At(2.5f + SkidMarks.JumpSpeed * Frame + 1f), 1f, now + Frame);
            Assert.Equal(4, marks.Version);
        }

        [Fact]
        public void AFastSlideAtAFewFramesASecondStillLaysAStrip()
        {
            var marks = new SkidMarks(64, 1);
            for (int k = 0; k <= 4; k++)
            {
                marks.Roll(0, At(k * 9f), 1f, k / 3f);
            }

            Assert.Equal(4, marks.Version);
        }

        [Fact]
        public void EachWheelKeepsItsOwnStrip()
        {
            var marks = new SkidMarks(64, 2);
            for (int k = 0; k <= 4; k++)
            {
                marks.Roll(0, At(k * Step), 1f, k * 2f * Frame);
                marks.Roll(1, At(k * Step) + new Vec3(1f, 0f, 0f), 1f, k * 2f * Frame);
            }

            var quads = Enumerable.Range(0, marks.Version).Select(q => marks.Positions[q * 4]).ToArray();
            Assert.Equal(8, quads.Length);
            Assert.Equal(4, quads.Count(p => p.X < 0.5f));
        }

        [Fact]
        public void AFullRingGivesTheOldestQuadsToTheNewest()
        {
            var marks = new SkidMarks(4, 1);
            Drive(marks, 0, from: 0f, to: 3f, slide: 1f, now: 0f);

            Assert.Equal(6, marks.Version);
            var starts = Enumerable.Range(0, 4).Select(q => marks.Positions[q * 4].Z).OrderBy(z => z).ToArray();
            Assert.Equal(new[] { 1f, 1.5f, 2f, 2.5f }, starts);
        }

        private static Vec3 At(float z) => new Vec3(0f, 0f, z);

        /// <summary>
        /// Rolls <paramref name="wheel"/> along +Z in half steps, a <see cref="Frame"/> apart from
        /// <paramref name="now"/>, so it lays a quad each whole step; returns the time of the last.
        /// </summary>
        private static float Drive(SkidMarks marks, int wheel, float from, float to, float slide, float now)
        {
            for (float z = from; z <= to + 1e-4f; z += Step / 2f, now += Frame)
            {
                marks.Roll(wheel, At(z), slide, now);
            }

            return now - Frame;
        }
    }
}
