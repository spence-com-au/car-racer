using System;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Track
{
    /// <summary>
    /// Where the water tracks are and how they drive (design doc §13). They sit together past <see cref="EndX"/>, west
    /// of the grass and out of sight of it, on a lake that reaches the horizon, and anything there is on the water:
    /// every car is a boat (<see cref="Art.Boat"/>), which grips only <see cref="GripShare"/> of what a car's tyres do,
    /// so it swings its tail out through the bends, and which rides the ripples (<see cref="Ride"/>). The water's
    /// surface drifts (<see cref="Drift"/>).
    /// </summary>
    public static class WaterRules
    {
        /// <summary>Everything at or before this x is on the water.</summary>
        public const float EndX = -2500f;

        /// <summary>The share of a car's grip a boat has.</summary>
        public const float GripShare = 0.5f;

        /// <summary>How far a boat's bow lifts at top speed, in degrees.</summary>
        public const float BowLiftDegrees = 4f;

        /// <summary>How far a boat rises and falls on the ripples, in metres.</summary>
        public const float Heave = 0.05f;

        /// <summary>How far a boat rocks from side to side, in degrees.</summary>
        public const float RockDegrees = 2f;

        /// <summary>
        /// How fast the lake's swells drift, in tiles of its texture a second: about 5 cm a second over 12 m tiles.
        /// </summary>
        private static readonly Vec2 SwellDrift = new Vec2(0.003f, 0.0025f);

        /// <summary>
        /// How fast the ripples over them run, in tiles of the ripples a second, another way and faster: about 25 cm a
        /// second over 3 m tiles.
        /// </summary>
        private static readonly Vec2 RippleDrift = new Vec2(-0.05f, 0.07f);

        public static bool Contains(Vec3 position) => position.X <= EndX;

        /// <summary>
        /// The share of its grip a car at <paramref name="position"/> has: a boat's on the water, else all.
        /// </summary>
        public static float GripAt(Vec3 position) => Contains(position) ? GripShare : 1f;

        /// <summary>
        /// How a boat sits on the water <paramref name="seconds"/> in: how far it is lifted, how far its bow is raised,
        /// more the more of its top speed it is doing (<paramref name="speedShare"/>), and how far it rocks to its
        /// right. Each boat rides its own way, by <paramref name="phase"/>, so a grid of them don't bob together.
        /// </summary>
        public static (float Lift, float BowUpDegrees, float RollDegrees) Ride(
            float seconds, float speedShare, float phase)
        {
            float lift = Heave * MathF.Sin(2.3f * seconds + phase);
            float bow = BowLiftDegrees * Math.Clamp(speedShare, 0f, 1f);
            float bowUp = bow + 0.5f * MathF.Sin(1.7f * seconds + 2f * phase);
            float roll = RockDegrees * MathF.Sin(1.3f * seconds + 3f * phase);
            return (lift, bowUp, roll);
        }

        /// <summary>
        /// How the water's surface has moved <paramref name="seconds"/> in: how far into a tile the lake's swells, and
        /// the coarse ripples that ride on them, have drifted, and the fine ripples over the lake and the course, so
        /// the sun's glints shimmer as the fine ripples cross the coarse ones. Each is 0..1 either way, as the tiles
        /// repeat.
        /// </summary>
        public static (Vec2 Swell, Vec2 Ripples) Drift(float seconds) =>
            (Wrap(SwellDrift, seconds), Wrap(RippleDrift, seconds));

        private static Vec2 Wrap(Vec2 tilesPerSecond, float seconds) =>
            new Vec2(Fraction(tilesPerSecond.X * seconds), Fraction(tilesPerSecond.Y * seconds));

        private static float Fraction(float tiles) => tiles - MathF.Floor(tiles);
    }
}
