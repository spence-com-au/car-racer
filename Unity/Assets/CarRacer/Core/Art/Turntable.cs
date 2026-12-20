using System;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Art
{
    /// <summary>
    /// How far back the garage's turntable camera stands (design doc §11). Its place is set for the garage bodies; a
    /// silly vehicle that sweeps a wider circle as the turntable turns, like the semi trailer or the bus, moves it back
    /// in proportion, so its ends stay in shot.
    /// </summary>
    public static class Turntable
    {
        /// <summary>
        /// The circle round the turntable's middle, in metres, that the camera frames from its place for a garage car.
        /// Every garage body turns inside it: the kart and its driver sweep the widest, at about 1.63 m.
        /// </summary>
        public const float CarReach = 1.65f;

        /// <summary>
        /// How many times its distance for a garage car the camera stands back to keep a model between
        /// <paramref name="min"/> and <paramref name="max"/>, drawn at <paramref name="scale"/>, in shot as it turns.
        /// </summary>
        public static float CameraDistance(Vec3 min, Vec3 max, float scale)
        {
            float x = Math.Max(Math.Abs(min.X), Math.Abs(max.X)) * scale;
            float z = Math.Max(Math.Abs(min.Z), Math.Abs(max.Z)) * scale;
            return Math.Max(1f, MathF.Sqrt(x * x + z * z) / CarReach);
        }
    }
}
