using System.Collections;
using CarRacer.Core.Physics;
using CarRacer.Game.Driving;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CarRacer.Tests
{
    /// <summary>A damaged car smokes, more thickly the worse it is, and the smoke clears once it is mended.</summary>
    public class CarSmokeTests
    {
        [UnityTest]
        public IEnumerator HeavierDamageSmokesMoreAndMendingClearsIt()
        {
            var none = Car("Undamaged", 0);
            var light = Car("Lightly damaged", 1);
            var heavy = Car("Heavily damaged", 2);
            try
            {
                yield return Seconds(1f);
                Assert.AreEqual(0, Puffs(none));
                Assert.Greater(Puffs(light), 0);
                Assert.Greater(Puffs(heavy), Puffs(light));

                light.Level = 0;
                heavy.Level = 0;

                // Longer than any puff lasts.
                yield return Seconds(3.5f);
                Assert.AreEqual(0, Puffs(light));
                Assert.AreEqual(0, Puffs(heavy));
            }
            finally
            {
                foreach (var smoke in new[] { none, light, heavy })
                {
                    Object.Destroy(smoke.gameObject);
                }
            }
        }

        private static CarSmoke Car(string name, int level)
        {
            var root = new GameObject(name).transform;
            var body = new GameObject("Body").transform;
            body.SetParent(root, false);
            var smoke = CarSmoke.Build(root, body, Footprint.Car);
            smoke.Level = level;
            return smoke;
        }

        private static int Puffs(CarSmoke smoke) => smoke.GetComponentInChildren<ParticleSystem>().particleCount;

        private static IEnumerator Seconds(float seconds)
        {
            float until = Time.time + seconds;
            while (Time.time < until)
            {
                yield return null;
            }
        }
    }
}
