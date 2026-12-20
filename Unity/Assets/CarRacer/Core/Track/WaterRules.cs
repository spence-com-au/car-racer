using System;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Track
{
    /// <summary>
    /// Where the water tracks are and how they drive (design doc §13). They sit together past <see cref="EndX"/>, west
    /// of the grass and out of sight of it, on a lake that reaches the horizon, and anything there is on the water:
    /// every car is a boat (<see cref="Art.Boat"/>), which grips only <see cref="GripShare"/> of what a car's tyres do,
    /// so it swings its tail out through the bends, and which rides the ripples (<see cref="Ride"/>).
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
    }
}
