using System.Collections;
using CarRacer.Core.Art;
using CarRacer.Core.Items;
using CarRacer.Core.Numerics;
using CarRacer.Game;
using CarRacer.Game.Items;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace CarRacer.Tests
{
    /// <summary>
    /// Explosions burn, smoke and clear, and scorch the ground under them; rockets trail exhaust, and a Bomb's fuse
    /// burns down; lightning strikes a car from the sky; oil and nails lie on the ground; and a Shield is a bubble.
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

        [UnityTest]
        public IEnumerator ALightningBoltStrikesACarFromTheSkyAndStaysOnItUntilItIsGone()
        {
            var particles = new ItemParticles(_root);
            var car = new Vector3(0f, 0.6f, 0f);
            CarPositionLookup cars = (byte playerId, out Vec3 position) =>
            {
                position = car.ToCore();
                return playerId == 3;
            };
            var lightning = new LightningStrikes(_root, cars, particles);

            // Nowhere to strike a car this phone doesn't know.
            lightning.Strike(7);
            Assert.IsNull(_root.Find("Lightning bolt"));

            lightning.Strike(3);
            var bolt = _root.Find("Lightning bolt/Core").GetComponent<LineRenderer>();
            var path = new Vector3[bolt.positionCount];
            bolt.GetPositions(path);
            Assert.IsTrue(bolt.enabled);
            Assert.Greater(path[0].y, 30f);
            Assert.Less(Vector3.Distance(path[path.Length - 1], car + Vector3.up * 0.6f), 0.01f);
            Assert.Greater(Count("Explosion flash"), 0);

            // Jagged, not straight.
            float strays = 0f;
            for (int i = 1; i < path.Length - 1; i++)
            {
                var straight = Vector3.Lerp(path[0], path[path.Length - 1], i / (path.Length - 1f));
                strays = Mathf.Max(strays, Vector3.Distance(path[i], straight));
            }

            Assert.Greater(strays, 0.2f);

            car = new Vector3(5f, 0.6f, 0f);
            lightning.Tick(0.05f);
            Assert.Less(Vector3.Distance(bolt.GetPosition(bolt.positionCount - 1), car + Vector3.up * 0.6f), 0.01f);

            lightning.Tick(LightningBolt.Seconds);
            foreach (var line in _root.Find("Lightning bolt").GetComponentsInChildren<LineRenderer>())
            {
                Assert.IsFalse(line.enabled, line.name);
            }

            yield return null;
        }

        [UnityTest]
        public IEnumerator OilAndNailsLieOnTheGroundTheSameWayOnEveryPhone()
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.SetParent(_root, false);
            Physics.SyncTransforms();

            // Dropped from a car, so at the height it rides.
            var hazard = new Hazard { EffectId = 5, Item = ItemKind.OilSlick, Position = new Vec3(1f, 0.6f, 2f) };
            var slick = HazardModels.OilSlick(_root, hazard);
            var puddle = slick.GetComponent<MeshRenderer>();
            Assert.AreEqual(0f, puddle.bounds.center.y, 0.05f);
            Assert.Less(puddle.bounds.size.y, 0.01f);
            Assert.Greater(puddle.bounds.size.x, 2f * ItemEffects.OilRadius);
            Assert.AreEqual(2, puddle.sharedMaterials.Length);

            var again = HazardModels.OilSlick(_root, hazard);
            Assert.AreEqual(slick.rotation, again.rotation);
            Assert.AreEqual(slick.localScale, again.localScale);

            hazard.Item = ItemKind.Nails;
            var nails = HazardModels.Nails(_root, hazard);
            var lying = nails.GetComponent<MeshRenderer>().bounds;
            Assert.That(lying.min.y, Is.InRange(0f, 0.05f));
            Assert.Less(lying.max.y, 0.4f);

            // Measured on the mesh: the renderer's box is the world's, which turning the patch widens.
            var spread = nails.GetComponent<MeshFilter>().sharedMesh.bounds.size.x;
            Assert.That(spread, Is.InRange(ItemEffects.OilRadius, 2f * ItemEffects.OilRadius + 1f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator ACarSplashesThroughOilAndBurstsATyreOnNails()
        {
            var particles = new ItemParticles(_root);
            particles.Splash(Vector3.zero);
            Assert.Greater(Count("Explosion dirt"), 0);
            particles.BlowTyre(Vector3.zero);
            Assert.Greater(Count("Explosion smoke"), 0);
            yield return null;
        }

        [UnityTest]
        public IEnumerator AShieldIsABubbleClearWhereItFacesTheCameraAndGlowingAtItsOutlineThatBurstsWhenItGoes()
        {
            var eye = new GameObject("Camera") { tag = "MainCamera" };
            eye.transform.SetParent(_root, false);
            eye.transform.position = new Vector3(0f, 1f, -10f);
            eye.AddComponent<Camera>();
            var car = new GameObject("Car").transform;
            car.SetParent(_root, false);
            var bubble = ShieldBubble.Build(car);
            Assert.IsFalse(bubble.gameObject.activeSelf);

            bubble.Up = true;
            yield return Seconds(0.3f);
            var mesh = bubble.GetComponent<MeshFilter>().sharedMesh;
            var vertices = mesh.vertices;
            var glows = mesh.colors32;

            // Of the vertices half way up, the one facing the camera and the one at the outline the camera sees.
            int facing = -1;
            int outline = -1;
            float halfWay = ClosestHeight(vertices, mesh.bounds.max.y / 2f);
            for (int i = 0; i < vertices.Length; i++)
            {
                if (Mathf.Abs(vertices[i].y - halfWay) > 1e-4f)
                {
                    continue;
                }

                facing = facing < 0 || vertices[i].z < vertices[facing].z ? i : facing;
                outline = outline < 0 || vertices[i].x > vertices[outline].x ? i : outline;
            }

            Assert.Greater(glows[outline].a, 3 * glows[facing].a);

            bubble.Up = false;
            yield return Seconds(0.4f);
            Assert.IsFalse(bubble.gameObject.activeSelf);
        }

        private static float ClosestHeight(Vector3[] vertices, float height)
        {
            float closest = vertices[0].y;
            foreach (var vertex in vertices)
            {
                closest = Mathf.Abs(vertex.y - height) < Mathf.Abs(closest - height) ? vertex.y : closest;
            }

            return closest;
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
