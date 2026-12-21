using System.Collections.Generic;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Arena
{
    /// <summary>Tag's cities (design doc §7.0), each on its own patch of ground south of the track scene.</summary>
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
            alleys: new[] { new CityAlley(0, 1, alongX: true), new CityAlley(2, 1, alongX: true) });

        /// <summary>The cities, by index.</summary>
        public static readonly IReadOnlyList<CityLayout> Layouts = new[] { Downtown };
    }
}
