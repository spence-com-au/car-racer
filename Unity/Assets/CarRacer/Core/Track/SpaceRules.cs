using CarRacer.Core.Numerics;

namespace CarRacer.Core.Track
{
    /// <summary>
    /// Where the space tracks are and how they drive (design doc §13). They sit together past <see cref="StartX"/>, so
    /// far from the grass that no camera on them sees it, and anything there is in space: under the stars, with
    /// nothing below the road. A car on the road drives as it does on Earth, but in the air it feels only
    /// <see cref="AirPull"/> of the pull, so it floats off every crest.
    /// </summary>
    public static class SpaceRules
    {
        /// <summary>Everything at or past this x is in space.</summary>
        public const float StartX = 2500f;

        /// <summary>The share of Earth's pull a car in the air feels in space.</summary>
        public const float AirPull = 0.4f;

        public static bool Contains(Vec3 position) => position.X >= StartX;

        /// <summary>
        /// The push up that leaves a car in the air in space feeling only <see cref="AirPull"/> of
        /// <paramref name="pull"/>.
        /// </summary>
        public static float AirLift(float pull) => pull * (1f - AirPull);
    }
}
