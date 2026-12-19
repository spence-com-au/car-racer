namespace CarRacer.Game.Driving
{
    /// <summary>How a car on a flat tyre looks (design doc §8): its body sags onto the flat's side.</summary>
    public static class FlatTyreLook
    {
        private const float SagDegrees = 6f;

        /// <summary>
        /// The body's roll (degrees about its forward axis) for a flat on <paramref name="side"/>: -1 left, 1 right, 0
        /// for none. A positive roll lifts the right side, so a flat on the left takes a positive one.
        /// </summary>
        public static float Roll(int side) => -side * SagDegrees;
    }
}
