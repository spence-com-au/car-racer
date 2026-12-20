using System;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Art
{
    /// <summary>
    /// The jagged path a lightning bolt takes from the sky to what it strikes, and how it flickers (design doc §8).
    /// </summary>
    public static class LightningBolt
    {
        /// <summary>How long a bolt shows, from its first stroke to its last fading out.</summary>
        public const float Seconds = 0.5f;

        /// <summary>How quickly each stroke fades (seconds, exponential).</summary>
        private const float StrokeFadeSeconds = 0.05f;

        /// <summary>When each of a bolt's strokes flares, in seconds after the first.</summary>
        private static readonly float[] StrokeStarts = { 0f, 0.12f, 0.27f };

        /// <summary>
        /// Fills <paramref name="kinks"/> with how far a bolt strays from the straight line between its ends at each of
        /// its points, spaced evenly along it, as shares of its length in two directions square to it. It strays
        /// nowhere at either end. Between them, each point halfway between two others strays from their middle by up to
        /// half as much as they did, as midpoint displacement does, so it zigzags at every scale as lightning does and
        /// never strays further than <paramref name="roughness"/> either way. <paramref name="kinks"/> needs a power of
        /// two plus one points.
        /// </summary>
        public static void Kink(Vec2[] kinks, float roughness, Func<double> random01)
        {
            int last = kinks.Length - 1;
            if (last < 1 || (last & (last - 1)) != 0)
            {
                throw new ArgumentException("A bolt needs a power of two plus one points.", nameof(kinks));
            }

            kinks[0] = kinks[last] = default;
            float stray = roughness / 2f;
            for (int step = last; step > 1; step /= 2)
            {
                for (int from = 0; from < last; from += step)
                {
                    var start = kinks[from];
                    var end = kinks[from + step];
                    kinks[from + step / 2] = new Vec2(
                        (start.X + end.X) / 2f + stray * Spread(random01),
                        (start.Y + end.Y) / 2f + stray * Spread(random01));
                }

                stray /= 2f;
            }
        }

        /// <summary>
        /// How bright a bolt is, 0 to 1, <paramref name="seconds"/> after it strikes, flashing with the first
        /// <paramref name="strokes"/> of its strokes. A flash of lightning is a few strokes down the same path a
        /// fraction of a second apart, each flaring at once and fading fast, so it flickers; its forks mostly show only
        /// with the first. Dark before it strikes and from <see cref="Seconds"/> on.
        /// </summary>
        public static float Brightness(float seconds, int strokes)
        {
            if (seconds < 0f || seconds >= Seconds)
            {
                return 0f;
            }

            float brightness = 0f;
            for (int i = 0; i < Math.Min(strokes, StrokeStarts.Length); i++)
            {
                float since = seconds - StrokeStarts[i];
                if (since >= 0f)
                {
                    brightness = Math.Max(brightness, (float)Math.Exp(-since / StrokeFadeSeconds));
                }
            }

            return brightness;
        }

        private static float Spread(Func<double> random01) => (float)(2.0 * random01() - 1.0);
    }
}
