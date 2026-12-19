using System;

namespace CarRacer.Core.Driving
{
    /// <summary>
    /// How far the phone's own steering goes for full lock (design doc §5), chosen in Settings: the steering thumb's
    /// drag and, with tilt steering, how far the phone turns. Higher is more sensitive, needing less of either. Every
    /// step still reaches full lock, so none limits how hard the car can turn. A gamepad's stick is left alone, since
    /// its full lock is the end of its travel.
    /// </summary>
    public static class SteeringSensitivity
    {
        public const string PreferenceKey = "steeringSensitivity";

        /// <summary>Normal.</summary>
        public const int DefaultStep = 1;

        private static readonly string[] Names = { "Low", "Normal", "High" };

        /// <summary>
        /// The drag or turn for full lock at each step, as a share of Normal's: Low's thumb drags 0.8 inches and its
        /// phone turns 40°, High's 0.45 inches and 22.5°.
        /// </summary>
        private static readonly float[] FullLockScales = { 4f / 3f, 1f, 0.75f };

        /// <summary>Keeps a remembered step in range, should a later version store one this one doesn't know.</summary>
        public static int Clamp(int step) => Math.Clamp(step, 0, Names.Length - 1);

        /// <summary>The next step for the Settings button, wrapping from High back to Low.</summary>
        public static int Next(int step) => (Clamp(step) + 1) % Names.Length;

        public static string Name(int step) => Names[Clamp(step)];

        /// <summary>Multiplies <see cref="TouchControlLayout.SteerRangeInches"/> and <see cref="TiltSteering.FullLockDegrees"/>.</summary>
        public static float FullLockScale(int step) => FullLockScales[Clamp(step)];
    }
}
