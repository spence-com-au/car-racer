using System.Collections;
using CarRacer.Core.Physics;
using CarRacer.Game.Driving;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CarRacer.Tests
{
    /// <summary>A boosting car shoots flame out of its exhaust, behind it, until the boost ends.</summary>
    public class CarExhaustTests
    {
        [UnityTest]
        public IEnumerator ABoostingCarShootsFlameOutBehindItUntilTheBoostEnds()
        {
            var car = new GameObject("Car").transform;
            var body = new GameObject("Body").transform;
            body.SetParent(car, false);
            body.localRotation = Quaternion.Euler(0f, 90f, 0f);
            var exhaust = CarExhaust.Build(car, body, Footprint.Car);
            var flame = car.GetComponentInChildren<ParticleSystem>();
            try
            {
                yield return Seconds(0.2f);
                Assert.AreEqual(0, flame.particleCount);

                exhaust.Burning = true;
                yield return Seconds(0.2f);
                var puffs = new ParticleSystem.Particle[flame.particleCount];
                int count = flame.GetParticles(puffs);
                Assert.Greater(count, 0);

                // The car faces +X, so its exhaust is behind it, towards -X.
                for (int i = 0; i < count; i++)
                {
                    var at = flame.transform.TransformPoint(puffs[i].position);
                    Assert.Less(at.x, -Footprint.Car.HalfLength + 0.1f);
                }

                // Longer than any puff lasts.
                exhaust.Burning = false;
                yield return Seconds(0.3f);
                Assert.AreEqual(0, flame.particleCount);
            }
            finally
            {
                Object.Destroy(car.gameObject);
            }
        }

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
