using UnityEngine;

namespace CarRacer.Game.Driving
{
    /// <summary>
    /// How flat a car looks: pancaked the moment a gorilla's hammer lands, springing back once it pops up.
    /// </summary>
    public static class SquashLook
    {
        private const float FlatHeight = 0.25f;
        private const float FlatSpread = 1.3f;
        private const float PopSharpness = 10f;

        /// <summary>
        /// The body's scale, its origin on the ground so it flattens onto the road. <paramref name="flatness"/> runs
        /// from 0 (its own shape) to 1 (flat) and is kept between frames.
        /// </summary>
        public static Vector3 Scale(bool squashed, ref float flatness, float deltaSeconds)
        {
            flatness = squashed ? 1f : flatness * Mathf.Exp(-PopSharpness * deltaSeconds);
            float spread = Mathf.Lerp(1f, FlatSpread, flatness);
            return new Vector3(spread, Mathf.Lerp(1f, FlatHeight, flatness), spread);
        }
    }
}
