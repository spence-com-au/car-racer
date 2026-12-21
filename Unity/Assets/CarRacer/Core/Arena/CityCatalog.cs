using System.Collections.Generic;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Arena
{
    /// <summary>
    /// Tag's cities (design doc §7.0), each on its own patch of ground clear of the tracks: Downtown south of the track
    /// scene, Old Town and Uptown north of it, between the Sweepers and the Ridge.
    /// </summary>
    public static class CityCatalog
    {
        /// <summary>
        /// 3×3 blocks 30 m square, the middle one a plaza with a fountain to circle, and an alley through each block
        /// either side of it, on the fountain's line.
        /// </summary>
        public static readonly CityLayout Downtown = new CityLayout(
            "Downtown",
            new Vec3(350f, 0f, -380f),
            columns: 3,
            rows: 3,
            blockWidth: 30f,
            blockDepth: 30f,
            plazas: new[] { (1, 1) },
            alleys: new[] { new CityAlley(0, 1, alongX: true), new CityAlley(2, 1, alongX: true) },
            towerShare: 0.2f);

        /// <summary>
        /// 4×4 small blocks of low shops, more streets to dodge down than Downtown: two plazas on a diagonal, and four
        /// alleys turning round them like a pinwheel, each leading towards a plaza.
        /// </summary>
        public static readonly CityLayout OldTown = new CityLayout(
            "Old Town",
            new Vec3(330f, 0f, 290f),
            columns: 4,
            rows: 4,
            blockWidth: 30f,
            blockDepth: 30f,
            plazas: new[] { (1, 1), (2, 2) },
            alleys: new[]
            {
                new CityAlley(0, 1, alongX: true),
                new CityAlley(1, 0, alongX: false),
                new CityAlley(3, 2, alongX: true),
                new CityAlley(2, 3, alongX: false),
            },
            towerShare: 0f);

        /// <summary>
        /// 3×3 long blocks of towers, 48 m along X and 30 m along Z, so the streets along X are long and fast: a plaza
        /// in the middle, an alley along Z through the block either side of it, and one along X through two corners.
        /// </summary>
        public static readonly CityLayout Uptown = new CityLayout(
            "Uptown",
            new Vec3(330f, 0f, 570f),
            columns: 3,
            rows: 3,
            blockWidth: 48f,
            blockDepth: 30f,
            plazas: new[] { (1, 1) },
            alleys: new[]
            {
                new CityAlley(1, 0, alongX: false),
                new CityAlley(1, 2, alongX: false),
                new CityAlley(0, 2, alongX: true),
                new CityAlley(2, 0, alongX: true),
            },
            towerShare: 0.5f);

        /// <summary>The cities, by index, in the order the lobby offers them.</summary>
        public static readonly IReadOnlyList<CityLayout> Layouts = new[] { Downtown, OldTown, Uptown };

        public static int Count => Layouts.Count;

        /// <summary>
        /// <paramref name="index"/> if it is a city's, else 0, so a bad value from a phone can't break one.
        /// </summary>
        public static int Clamp(int index) => index >= 0 && index < Count ? index : 0;
    }
}
