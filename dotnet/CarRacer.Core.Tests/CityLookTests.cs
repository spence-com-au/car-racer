using System;
using System.Linq;
using CarRacer.Core.Arena;
using CarRacer.Core.Art;
using CarRacer.Core.Numerics;
using CarRacer.Core.Viewer;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class CityLookTests
    {
        [Fact]
        public void ATintMultipliesEachChannelAndWhiteLeavesAColourAsItIs()
        {
            var colour = new Rgb(200, 100, 50);
            Assert.Equal(colour, CityLook.Tinted(colour, CityLook.White));
            Assert.Equal(new Rgb(100, 100, 75), CityLook.Tinted(colour, new Vec3(0.5f, 1f, 1.5f)));
            Assert.Equal(new Rgb(255, 0, 50), CityLook.Tinted(colour, new Vec3(2f, 0f, 1f)));
        }

        [Fact]
        public void DowntownKeepsTheTracksAfternoon()
        {
            Assert.Same(CityLook.Afternoon, CityCatalog.Downtown.Look);
        }

        /// <summary>
        /// Every city's streets, pavements and buildings on the TV's map differ from every other city's by more than
        /// a player could miss, and each stands under a sun of its own height.
        /// </summary>
        [Fact]
        public void NoTwoCitiesLookAlike()
        {
            var cities = CityCatalog.Layouts;
            foreach (var a in cities)
            {
                foreach (var b in cities.Where(b => b != a))
                {
                    string pair = $"{a.Name} and {b.Name}";
                    Assert.True(Apart(ViewerRenderer.StreetOf, a, b) >= 30, pair + "' streets");
                    Assert.True(Apart(ViewerRenderer.PavementOf, a, b) >= 30, pair + "' pavements");
                    Assert.True(Apart(ViewerRenderer.BuildingOf, a, b) >= 30, pair + "' buildings");
                    Assert.True(Math.Abs(a.Look.SunPitch - b.Look.SunPitch) >= 10f, pair + "' suns");
                }
            }
        }

        /// <summary>How far apart in colour <paramref name="colour"/> puts two cities.</summary>
        private static int Apart(Func<CityLayout, Rgb> colour, CityLayout a, CityLayout b)
        {
            Rgb x = colour(a);
            Rgb y = colour(b);
            return Math.Abs(x.R - y.R) + Math.Abs(x.G - y.G) + Math.Abs(x.B - y.B);
        }
    }
}
