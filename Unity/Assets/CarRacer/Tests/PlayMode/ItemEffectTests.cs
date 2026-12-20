using System.Collections;
using CarRacer.Core.Items;
using CarRacer.Game.Items;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CarRacer.Tests
{
    /// <summary>
    /// Explosions burn, smoke and clear, and scorch the ground under them; rockets trail exhaust, and a Bomb's fuse
    /// burns down.
    /// </summary>
    public class ItemEffectTests
    {
        private Transform _root;

        [SetUp]
        public void SetUp() => _root = new GameObject("Item effects").transform;

        [TearDown]
        public void TearDown() => Object.Destroy(_root.gameObject);

        [UnityTest]
        public IEnumerator AnExplosionFlashesBurnsSparksAndSmokesThenClears()
        {
            var particles = new ItemParticles(_root);
            particles.Explode(new Vector3(0f, 1f, 0f), 3f);
            var bursts = new[] { "Explosion flash", "Explosion fire", "Sparks", "Explosion dirt", "Explosion smoke" };
            foreach (string burst in bursts)
            {
                Assert.Greater(Count(burst), 0, burst);
            }

            // Longer than any of it lasts.
            yield return Seconds(4.5f);
            foreach (var system in _root.GetComponentsInChildren<ParticleSystem>())
            {
                Assert.AreEqual(0, system.particleCount, system.name);
            }
        }

        [UnityTest]
        public IEnumerator AShockwaveThrowsDustOutAcrossTheGround()
        {
            var particles = new ItemParticles(_root);
            particles.KickUpDust(Vector3.zero, ItemEffects.ShockwaveRadius);
            yield return Seconds(0.8f);

            var dust = new ParticleSystem.Particle[Count("Shockwave dust")];
            int count = System("Shockwave dust").GetParticles(dust);
            int far = 0;
            for (int i = 0; i < count; i++)
            {
                var across = dust[i].position;
                across.y = 0f;
                far += across.magnitude > 0.7f * ItemEffects.ShockwaveRadius ? 1 : 0;
            }

            Assert.Greater(far, count / 2);
        }

        [UnityTest]
        public IEnumerator ARocketPointsAlongItsFlightAndLeavesATrail()
        {
            var particles = new ItemParticles(_root);
            var missile = ProjectileView.Build(ItemKind.Missile, _root, Vector3.zero, particles);
            for (int step = 1; step <= 30; step++)
            {
                missile.MoveTo(new Vector3(step, 0f, 0f), 0.025f);
            }

            // Long enough for the flame to have blown some puffs however short the frames, and too short for any
            // exhaust to have cleared.
            yield return Seconds(0.2f);
            Assert.Greater(Vector3.Dot(missile.transform.forward, Vector3.right), 0.99f);

            // A puff every 0.7 m of the 30 m it flew, and a flame at its tail.
            Assert.That(Count("Rocket exhaust"), Is.InRange(38, 44));
            Assert.Greater(missile.GetComponentInChildren<ParticleSystem>().particleCount, 0);
        }

        [UnityTest]
        public IEnumerator ABombsFuseBurnsDownAndSpitsSparks()
        {
            var particles = new ItemParticles(_root);
            var bomb = ProjectileView.Build(ItemKind.Bomb, _root, Vector3.zero, particles);
            var fuse = bomb.transform.Find("Rolling/Fuse");
            float thrown = fuse.localScale.y;
            float fuseSeconds = ProjectileRules.BombFuseMs / 1000f;
            for (int step = 1; step <= 10; step++)
            {
                bomb.MoveTo(new Vector3(step, 0f, 0f), fuseSeconds / 10f);
            }

            Assert.Less(fuse.localScale.y, thrown / 4f);
            Assert.Greater(Count("Sparks"), 0);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AnExplosionScorchesTheGroundUnderItLyingAlongItAndTheScorchFades()
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.SetParent(_root, false);
            ground.transform.rotation = Quaternion.Euler(20f, 0f, 0f);
            Physics.SyncTransforms();
            var particles = new ItemParticles(_root);

            // Too high above the ground to reach it.
            particles.Scorch(new Vector3(0f, 10f, 0f), 2f);
            Assert.AreEqual(0, Count("Scorches"));

            particles.Scorch(new Vector3(0f, 0.6f, 0f), 2f);
            var scorch = new ParticleSystem.Particle[1];
            Assert.AreEqual(1, System("Scorches").GetParticles(scorch));
            Assert.AreEqual(0f, scorch[0].position.y, 0.05f);
            Assert.AreEqual(4f, scorch[0].startSize, 0.001f);

            // Drawn as a quad facing the world's z, turned to lie along the slope.
            var facing = Quaternion.Euler(scorch[0].rotation3D) * Vector3.forward;
            Assert.Greater(Mathf.Abs(Vector3.Dot(facing, ground.transform.up)), 0.99f);

            System("Scorches").Simulate(13f, false, false);
            Assert.AreEqual(0, Count("Scorches"));
            yield return null;
        }

        private ParticleSystem System(string name) => _root.Find(name).GetComponent<ParticleSystem>();

        private int Count(string name) => System(name).particleCount;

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
