using System.Collections.Generic;
using System.Linq;
using CarRacer.Core.Arena;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Tests
{
    /// <summary>
    /// Every city in the game, and one more that lays out what none of those has, for the tests to check.
    /// </summary>
    internal static class TestCities
    {
        /// <summary>
        /// Blocks wider than they are deep, an even number of them across, two plazas, an alley along Z and one along
        /// X beside each, and a plaza on the outer street.
        /// </summary>
        public static readonly CityLayout Crossroads = new CityLayout(
            "Crossroads",
            new Vec3(0f, 0f, -3000f),
            columns: 4,
            rows: 2,
            blockWidth: 36f,
            blockDepth: 30f,
            plazas: new[] { (1, 0), (2, 1) },
            alleys: new[]
            {
                new CityAlley(0, 0, alongX: false),
                new CityAlley(0, 1, alongX: true),
                new CityAlley(3, 0, alongX: true),
                new CityAlley(3, 1, alongX: false),
            },
            towerShare: 0.2f);

        public static IEnumerable<CityLayout> All => CityCatalog.Layouts.Append(Crossroads);

        /// <summary>The names of <see cref="All"/>, for a theory to run over.</summary>
        public static IEnumerable<object[]> Names => All.Select(city => new object[] { city.Name });

        public static CityLayout Named(string name) => All.Single(city => city.Name == name);
    }
}
