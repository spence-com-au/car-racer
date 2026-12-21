using System.Collections;
using System.Linq;
using CarRacer.Core.Driving;
using CarRacer.Core.Items;
using CarRacer.Core.Net;
using CarRacer.Core.Numerics;
using CarRacer.Core.Physics;
using CarRacer.Core.Track;
using CarRacer.Game;
using CarRacer.Game.Arenas;
using CarRacer.Game.Driving;
using CarRacer.Game.Net;
using CarRacer.Game.Screens;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using CarModels = CarRacer.Core.Art.CarModels;
using SillyVehicles = CarRacer.Core.Art.SillyVehicles;

namespace CarRacer.Tests
{
    /// <summary>
    /// Drives the real Unity car (rigidbody, colliders, generated track) to check the glue between
    /// <see cref="CarModel"/> and the physics engine: driving, collisions, landings and respawns.
    /// The handling itself is tested by `dotnet test`.
    /// </summary>
    public class TrackScreenTests
    {
        private sealed class ScriptedInput : ICarInputSource
        {
            public CarInput Input;

            public CarInput Read() => Input;
        }

        private ScriptedInput _input;
        private TrackScreen _screen;

        private CarController Car => _screen.Car;

        [SetUp]
        public void SetUp()
        {
            _input = new ScriptedInput();
            _screen = TrackScreen.Create(_input);
        }

        [TearDown]
        public void TearDown()
        {
            Object.Destroy(_screen.gameObject);
        }

        [UnityTest]
        public IEnumerator TheCarSettlesOnTheRoad()
        {
            yield return new WaitForSeconds(1f);
            Assert.IsTrue(Car.Grounded);
            Assert.That(Car.transform.position.y, Is.InRange(0f, 1.5f));
            Assert.That(Car.ForwardSpeed, Is.EqualTo(0f).Within(0.3f));
        }

        [UnityTest]
        public IEnumerator AWreckedCarStopsThenDrivesAgainOnceMended()
        {
            yield return new WaitForSeconds(0.5f);
            _input.Input = new CarInput(0f, 1f);
            yield return new WaitForSeconds(1f);
            Assert.That(Car.ForwardSpeed, Is.GreaterThan(8f));

            // Practice takes damage; four item hits wreck the car.
            Assert.IsTrue(Car.DamageEnabled);
            for (int i = 0; i < 4; i++)
            {
                Car.TakeItemHit();
            }

            Assert.IsTrue(Car.Damage.Wrecked);
            yield return new WaitForSeconds(1.5f);
            Assert.That(Car.ForwardSpeed, Is.LessThan(3f), "a wreck takes no throttle and slides to a stop");

            float giveUp = Time.time + CarDamage.WreckSeconds;
            while (Car.Damage.Wrecked && Time.time < giveUp)
            {
                yield return null;
            }

            Assert.IsFalse(Car.Damage.Wrecked);
            Assert.That(Car.Damage.Value, Is.EqualTo(0f));
            yield return new WaitForSeconds(0.5f);
            Assert.That(Car.ForwardSpeed, Is.GreaterThan(3f), "mended, it pulls away again");
        }

        [UnityTest]
        public IEnumerator FullThrottleDrivesDownTheStraight()
        {
            yield return new WaitForSeconds(0.5f);
            Vector3 start = Car.transform.position;
            Vector3 forward = Car.State.Forward.ToUnity();

            _input.Input = new CarInput(0f, 1f);
            yield return new WaitForSeconds(2f);

            // 16 m/s² for 2 s covers about 32 m with nothing in the way; allow for frame timing.
            float travelled = Vector3.Dot(Car.transform.position - start, forward);
            Assert.That(travelled, Is.GreaterThan(20f));
            Assert.That(Car.ForwardSpeed, Is.GreaterThan(20f));
            Assert.IsTrue(Car.Grounded);
        }

        [UnityTest]
        public IEnumerator BrakingBringsTheCarToAStop()
        {
            _input.Input = new CarInput(0f, 1f);
            yield return new WaitForSeconds(1.5f);
            Assert.That(Car.ForwardSpeed, Is.GreaterThan(10f));

            // Hold the brake until the car stops (holding it longer would start reversing).
            float startSpeed = Car.ForwardSpeed;
            float startTime = Time.fixedTime;
            _input.Input = new CarInput(0f, -1f);
            while (Car.ForwardSpeed > 0.5f && Time.fixedTime - startTime < 3f)
            {
                yield return new WaitForFixedUpdate();
            }

            _input.Input = default;
            float expected = startSpeed / Car.Tuning.Braking;
            Assert.That(Time.fixedTime - startTime, Is.LessThan(expected + 0.2f), $"braking from {startSpeed:0.0} m/s");

            yield return new WaitForSeconds(0.3f);
            Assert.That(Car.ForwardSpeed, Is.EqualTo(0f).Within(0.5f));
        }

        [UnityTest]
        public IEnumerator SteeringRightTurnsClockwise()
        {
            _input.Input = new CarInput(0f, 1f);
            yield return new WaitForSeconds(0.8f);
            float heading = Car.State.Heading;

            _input.Input = new CarInput(1f, 1f);
            yield return new WaitForSeconds(0.3f);
            Assert.That(Mathf.DeltaAngle(heading * Mathf.Rad2Deg, Car.State.Heading * Mathf.Rad2Deg), Is.GreaterThan(10f));
        }

        [UnityTest]
        public IEnumerator ALandingReportsTheTimeInTheAir()
        {
            yield return new WaitForSeconds(0.5f);
            float? airSeconds = null;
            Car.Landed += seconds => airSeconds = seconds;

            Lift(Car, 4f);
            yield return WaitUntil(() => airSeconds.HasValue, 5f);

            Assert.IsNotNull(airSeconds, "the car landed");
            Assert.That(airSeconds.Value, Is.InRange(0.2f, 2f));
        }

        [UnityTest]
        public IEnumerator AMonsterTruckHangsInTheAirLongerThanACar()
        {
            float car = 0f;
            yield return MeasureDrop(seconds => car = seconds);

            Car.MonsterTruck = true;
            float truck = 0f;
            yield return MeasureDrop(seconds => truck = seconds);

            Assert.That(car, Is.GreaterThan(0f));
            Assert.That(truck, Is.GreaterThan(car), "a truck feels less gravity in the air");
        }

        [UnityTest]
        public IEnumerator InSpaceACarFloatsUnderTheStarsAndBackOnEarthTheSkyComesBack()
        {
            float earth = 0f;
            yield return MeasureDrop(seconds => earth = seconds);
            var sky = RenderSettings.skybox;
            Assert.IsTrue(RenderSettings.fog, "haze on Earth");

            var inSpace = Enumerable.Range(0, TrackCatalog.Count)
                .First(i => TrackCatalog.Layouts[i].Definition.Setting == TrackSetting.Space);
            _screen.UseTrack(inSpace);
            _screen.PlaceLocalCarOnGrid(0);
            float space = 0f;
            yield return MeasureDrop(seconds => space = seconds);

            // Falling feels 40% of the pull, so takes over 1.5 times as long.
            Assert.That(space, Is.GreaterThan(1.4f * earth), "a car in the air floats in space");
            Assert.AreNotEqual(sky, RenderSettings.skybox, "space has its own sky");
            Assert.IsFalse(RenderSettings.fog, "no haze in space");

            _screen.UseTrack(0);
            _screen.PlaceLocalCarOnGrid(0);
            yield return null;
            yield return null;
            Assert.AreEqual(sky, RenderSettings.skybox, "Earth's sky");
            Assert.IsTrue(RenderSettings.fog, "haze on Earth");
        }

        [UnityTest]
        public IEnumerator OnTheWaterACarSwingsItsTailOutAndRidesTheRipples()
        {
            var onRoad = (Slide: 0f, Ripple: 0f);
            yield return MeasureTurn(result => onRoad = result);

            var lagoon = Enumerable.Range(0, TrackCatalog.Count)
                .First(i => TrackCatalog.Layouts[i].Definition.Setting == TrackSetting.Water);
            _screen.UseTrack(lagoon);
            _screen.PlaceLocalCarOnGrid(0);
            var onWater = (Slide: 0f, Ripple: 0f);
            yield return MeasureTurn(result => onWater = result);

            Assert.That(onRoad.Slide, Is.LessThan(0.03f), "a car carves through a turn");
            Assert.That(onWater.Slide, Is.GreaterThan(onRoad.Slide + 0.05f), "a boat swings its tail out");
            Assert.AreEqual(0f, onRoad.Ripple, "a car sits on the road");
            Assert.That(onWater.Ripple, Is.GreaterThan(0.01f), "a boat rides the ripples");
        }

        [UnityTest]
        public IEnumerator TheLakeAndTheCourseOnItAreRippledWaterThatDrifts()
        {
            var water = _screen.GetComponentsInChildren<MeshRenderer>(includeInactive: true)
                .Where(r => r.name == "Lake" || r.name == "Lighthouse Lagoon road")
                .ToList();
            Assert.AreEqual(2, water.Count, "the lake and the lagoon's course");
            foreach (var renderer in water)
            {
                var material = renderer.sharedMaterial;
                Assert.IsTrue(Surfaces.IsWater(material), renderer.name);
                Assert.AreEqual(SimpleMaterials.GlossyShaderName, material.shader.name, renderer.name);
                Assert.IsNotNull(material.GetTexture("_BumpMap"), renderer.name);
                Assert.IsTrue(material.IsKeywordEnabled("_NORMALMAP"), renderer.name);
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                Assert.AreEqual(mesh.vertexCount, mesh.tangents.Length, renderer.name + "'s tangents, for its ripples");
            }

            var lake = water.Single(r => r.name == "Lake").sharedMaterial;
            var ripples = lake.GetTextureOffset(SimpleMaterials.DetailTexture);
            var swell = lake.mainTextureOffset;
            yield return new WaitForSeconds(0.5f);
            Assert.AreNotEqual(ripples, lake.GetTextureOffset(SimpleMaterials.DetailTexture), "the ripples drift");
            Assert.AreNotEqual(swell, lake.mainTextureOffset, "the swells drift");
        }

        [UnityTest]
        public IEnumerator ACarThatFallsOffTheWorldIsPutBackAtTheStart()
        {
            yield return new WaitForSeconds(0.5f);
            Vector3 start = Car.transform.position;

            var body = Car.GetComponent<Rigidbody>();
            body.position = start + Vector3.down * (start.y - CarController.FallLimit + 5f);
            yield return new WaitForSeconds(0.2f);

            Assert.That(Car.transform.position.y, Is.GreaterThan(CarController.FallLimit));
            Vector3 offset = Car.transform.position - start;
            offset.y = 0f;
            Assert.That(offset.magnitude, Is.LessThan(1f));
        }

        [UnityTest]
        public IEnumerator AHardHitOnAWallDamagesTheCar()
        {
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(Car.DamageEnabled);
            Assert.That(Car.Damage.Value, Is.EqualTo(0f));

            Vector3 forward = Car.State.Forward.ToUnity();
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.SetParent(_screen.transform, true);
            wall.transform.position = Car.transform.position + forward * 15f;
            wall.transform.rotation = Quaternion.LookRotation(forward);
            wall.transform.localScale = new Vector3(30f, 6f, 1f);

            _input.Input = new CarInput(0f, 1f);
            yield return WaitUntil(() => Car.Damage.Value > 0f, 4f);

            Assert.That(Car.Damage.Value, Is.GreaterThan(0f), "ran into the wall at speed");
        }

        [UnityTest]
        public IEnumerator ACarThrownOverAWallIsCaughtByItsFenceAndComesDownOnTheRoad()
        {
            yield return new WaitForSeconds(0.5f);
            var spline = _screen.Track.Spline;
            var start = Car.BodyPosition;
            var road = spline.SampleAtDistance(spline.FindNearestDistance(start.ToCore()));
            var towardsWall = -road.Right.Flattened.Normalized.ToUnity();

            Car.AddImpulse((towardsWall * 12f + Vector3.up * 14f) * Car.Mass);
            float highest = start.y;
            for (float t = 0f; t < 2f; t += Time.fixedDeltaTime)
            {
                yield return new WaitForFixedUpdate();
                highest = Mathf.Max(highest, Car.BodyPosition.y);
            }

            float clears = _screen.Track.Definition.WallHeight + CarController.SphereRadius;
            Assert.That(highest - start.y, Is.GreaterThan(clears + 1f), "thrown high enough to clear the wall");
            var position = Car.BodyPosition.ToCore();
            road = spline.SampleAtDistance(spline.FindNearestDistance(position));
            var offset = position - road.Position;
            Assert.That(Mathf.Abs(Vec3.Dot(offset, road.Right)), Is.LessThan(road.Width / 2f), "inside the walls");
            Assert.That(Vec3.Dot(offset, road.Up), Is.InRange(0f, 2f), "down on the road");
        }

        [UnityTest]
        public IEnumerator ACarShovedAgainstAWallIsNotMovedThroughIt()
        {
            yield return new WaitForSeconds(0.5f);
            Vector3 forward = Car.State.Forward.ToUnity();
            forward.y = 0f;
            forward.Normalize();
            Vector3 start = Car.BodyPosition;

            // As thick as a city's barrier, with its near face 1 m ahead of the car's middle.
            const float thickness = 0.6f;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.SetParent(_screen.transform, true);
            wall.transform.position = start + forward * (1f + thickness / 2f);
            wall.transform.rotation = Quaternion.LookRotation(forward);
            wall.transform.localScale = new Vector3(30f, 6f, thickness);
            yield return new WaitForFixedUpdate();

            // One long shove, and then small ones that would creep through it.
            Car.Shift(forward * 3f);
            for (int i = 0; i < 20; i++)
            {
                yield return new WaitForFixedUpdate();
                float ahead = Vector3.Dot(Car.BodyPosition - start, forward);
                Assert.That(ahead, Is.LessThan(1f), "this side of the wall");
                Car.Shift(forward * 0.4f);
            }

            float reached = Vector3.Dot(Car.BodyPosition - start, forward);
            Assert.That(reached, Is.GreaterThan(0.2f), "moved up to the wall");
        }

        [UnityTest]
        public IEnumerator CarsPassThroughEachOtherInThePhysicsEngine()
        {
            // Their bump monitors resolve car-to-car contact, as rectangles that push and turn each other, wherever the
            // cars are simulated; a physics contact as well would bump them twice, as the spheres they ride on.
            yield return new WaitForSeconds(0.5f);
            Vector3 forward = Car.State.Forward.ToUnity();
            var other = CarFactory.Build("Parked car", Color.red, _screen.transform, haptics: false);
            other.Place(Car.transform.position + forward * 6f, Car.State.Heading);
            yield return new WaitForSeconds(0.3f);
            Vector3 parked = other.BodyPosition;

            _input.Input = new CarInput(0f, 1f);
            yield return new WaitForSeconds(1.5f);

            Vector3 moved = other.BodyPosition - parked;
            moved.y = 0f;
            Assert.That(moved.magnitude, Is.LessThan(0.1f), "the parked car wasn't pushed");
            Assert.That(Vector3.Dot(Car.BodyPosition - parked, forward), Is.GreaterThan(2f), "the other drove on through it");
        }

        [UnityTest]
        public IEnumerator ABumpFromAnotherPhoneDamagesTheCarByItsHorizontalPush()
        {
            yield return new WaitForSeconds(0.5f);
            Assert.IsTrue(Car.DamageEnabled);
            Assert.That(Car.Damage.Value, Is.EqualTo(0f));

            // The car has a mass of 1, so the damage is sized by the horizontal impulse over half of that;
            // the upward pop in the impulse must not count.
            Car.TakeBump(new Vector3(0f, 100f, 6f));

            float expected = BumpDamage(6f / 0.5f);
            Assert.That(expected, Is.GreaterThan(CarDamage.BumpMinDamage).And.LessThan(CarDamage.BumpMaxDamage));
            Assert.That(Car.Damage.Value, Is.EqualTo(expected).Within(1e-4f));
        }

        [UnityTest]
        public IEnumerator ABumpDoesNothingWhereDamageIsOff()
        {
            yield return new WaitForSeconds(0.5f);
            Car.DamageEnabled = false;

            Car.TakeBump(new Vector3(0f, 0f, 20f));

            Assert.That(Car.Damage.Value, Is.EqualTo(0f));
        }

        [Test]
        public void OnlyTheTrackCarsAreOnIsDrawnButEveryTrackStaysSolid()
        {
            AssertOnlyTrackDrawn(0);

            Assert.IsTrue(_screen.UseTrack(3));
            Assert.AreEqual(3, _screen.TrackIndex);
            AssertOnlyTrackDrawn(3);

            Assert.IsFalse(_screen.UseTrack(3), "already there");
            AssertOnlyTrackDrawn(3);

            Assert.IsTrue(_screen.UseTrack(TrackCatalog.Count), "an unknown track falls back to the first");
            Assert.AreEqual(0, _screen.TrackIndex);
            AssertOnlyTrackDrawn(0);
        }

        [Test]
        public void RampsAndBoostsAreOutOnlyOnTheCurrentTrackAndOnlyWhenAsked()
        {
            Assert.IsNull(_screen.RampsAndBoosts, "practice has none");
            AssertOut("Ramps and boosts", -1);

            _screen.ShowRampsAndBoosts(true);
            Assert.AreSame(_screen.Track.RampsAndBoosts, _screen.RampsAndBoosts);
            AssertOut("Ramps and boosts", 0);

            Assert.IsTrue(_screen.UseTrack(3));
            Assert.AreSame(_screen.Track.RampsAndBoosts, _screen.RampsAndBoosts, "they move with the track");
            AssertOut("Ramps and boosts", 3);

            _screen.ShowRampsAndBoosts(false);
            Assert.IsNull(_screen.RampsAndBoosts);
            AssertOut("Ramps and boosts", -1);
        }

        [Test]
        public void GorillasAreOutOnlyOnTheCurrentTrackAndOnlyWhenAsked()
        {
            Assert.IsNull(_screen.Gorillas, "practice has none");
            AssertOut("Gorillas", -1);

            _screen.ShowGorillas(true);
            Assert.AreSame(_screen.Track.Gorillas, _screen.Gorillas);
            AssertOut("Gorillas", 0);

            Assert.IsTrue(_screen.UseTrack(3));
            Assert.AreSame(_screen.Track.Gorillas, _screen.Gorillas, "they move with the track");
            AssertOut("Gorillas", 3);

            _screen.ShowGorillas(false);
            Assert.IsNull(_screen.Gorillas);
            AssertOut("Gorillas", -1);
        }

        [Test]
        public void ThePitLaneIsWalledOffUntilItOpensAndOnlyOnTheCurrentTrack()
        {
            Assert.IsNull(_screen.PitLane, "practice has the pits closed");
            AssertPitsOpen(-1);

            _screen.ShowPits(true);
            Assert.AreSame(_screen.Track.PitLane, _screen.PitLane);
            AssertPitsOpen(0);

            Assert.IsTrue(_screen.UseTrack(3));
            Assert.AreSame(_screen.Track.PitLane, _screen.PitLane, "it opens on the new track instead");
            AssertPitsOpen(3);

            _screen.ShowPits(false);
            Assert.IsNull(_screen.PitLane);
            AssertPitsOpen(-1);
        }

        [UnityTest]
        public IEnumerator ADamagedCarInThePitsIsSlowedStoppedMendedAndLetGo()
        {
            _screen.ShowPits(true);
            var lane = _screen.PitLane;
            float start = lane.Entry + lane.BoxStart - 9f;
            var road = _screen.Track.Spline.SampleAtDistance(start);
            var at = lane.CentreAt(start) + Vec3.Up;
            Car.Place(at.ToUnity(), Angles.Heading(road.Forward), road.Forward.ToUnity() * 20f);
            Car.Damage.MendsItself = false;
            Car.Damage.Add(0.5f);
            _input.Input = new CarInput(0f, 1f);

            yield return new WaitForSeconds(0.4f);
            Assert.IsTrue(Car.PitStop.InLane);
            Assert.That(Car.ForwardSpeed, Is.LessThan(PitLane.SpeedLimit + 0.2f), "held to the lane's limit");

            yield return WaitUntil(() => Car.PitStop.Servicing, 3f);
            Assert.IsTrue(Car.PitStop.Servicing, "stopped in the box, though the driver is still on the gas");
            Assert.That(Car.ForwardSpeed, Is.LessThan(PitStop.StoppedSpeed + 0.1f));

            float seconds = PitStop.BaseSeconds + PitStop.SecondsPerDamage * 0.5f;
            yield return WaitUntil(() => !Car.PitStop.Holding, seconds + 0.5f);
            Assert.IsFalse(Car.PitStop.Holding);
            Assert.That(Car.Damage.Value, Is.EqualTo(0f));

            yield return new WaitForSeconds(0.5f);
            Assert.That(Car.ForwardSpeed, Is.GreaterThan(3f), "let go, it drives off");
        }

        [UnityTest]
        public IEnumerator NoItemHitOrBumpDamagesACarInThePitLane()
        {
            _screen.ShowPits(true);
            var lane = _screen.PitLane;
            float middle = lane.Entry + lane.Length / 2f;
            var road = _screen.Track.Spline.SampleAtDistance(middle);
            Car.Place((lane.CentreAt(middle) + Vec3.Up).ToUnity(), Angles.Heading(road.Forward));
            var hit = new HitMessage { AttackerId = 1, Impulse = new Vec3(0f, 3f, 10f), Item = ItemKind.Missile };
            var shield = new Shield();
            shield.Raise();

            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(Car.PitStop.InLane);
            Assert.IsFalse(NetworkedCars.TakeHit(Car, shield, new BumpMonitor(), 0, hit), "a hit that doesn't land");
            Assert.IsFalse(Car.State.SpunOut);
            Assert.That(Car.Damage.Value, Is.EqualTo(0f));
            Assert.IsTrue(shield.IsUp, "nor spends a shield");
            var bump = new Vector3(0f, 0f, 10f);
            Car.TakeBump(bump);
            Assert.That(Car.Damage.Value, Is.EqualTo(0f), "nor does a bump, as from a car queuing behind it");

            Car.Place((road.Position + Vec3.Up).ToUnity(), Angles.Heading(road.Forward));
            yield return new WaitForSeconds(0.3f);
            Assert.IsFalse(Car.PitStop.InLane);
            Assert.IsTrue(NetworkedCars.TakeHit(Car, new Shield(), new BumpMonitor(), 0, hit), "on the road it lands");
            Assert.IsTrue(Car.State.SpunOut);
            Assert.That(Car.Damage.Value, Is.EqualTo(CarDamage.ItemHitDamage));
            Car.TakeBump(bump);
            Assert.That(Car.Damage.Value, Is.GreaterThan(CarDamage.ItemHitDamage), "and a bump damages it");
        }

        [UnityTest]
        public IEnumerator AGorillasHammerSquashesACarParkedUnderItThenItDrivesOff()
        {
            _screen.ShowGorillas(true);
            var gorilla = _screen.Gorillas.All[0];
            var spline = _screen.Track.Spline;
            var road = spline.SampleAtDistance(spline.FindNearestDistance(gorilla.Strike));
            Car.Place((gorilla.Strike + gorilla.Up).ToUnity(), Angles.Heading(road.Forward));
            var body = Car.transform.Find("Body");

            bool squashed = false;
            Car.SquashedNow += () => squashed = true;
            yield return WaitUntil(() => squashed, Gorillas.PeriodMs / 1000f + 0.5f);
            Assert.IsTrue(squashed, "the hammer comes down on it within a swing");
            Assert.IsTrue(Car.State.Squashed);
            yield return null;
            Assert.That(body.localScale.y, Is.LessThan(0.5f), "squashed flat");

            _input.Input = new CarInput(0f, 1f);
            yield return new WaitForSeconds(Car.Tuning.SquashSeconds / 2f);
            Assert.That(Car.ForwardSpeed, Is.LessThan(0.5f), "stuck while flat");

            yield return new WaitForSeconds(Car.Tuning.SquashSeconds / 2f + 0.6f);
            Assert.IsFalse(Car.State.Squashed);
            Assert.That(Car.ForwardSpeed, Is.GreaterThan(3f), "drives off once it pops up");
            Assert.That(body.localScale.y, Is.GreaterThan(0.9f), "back in shape");
        }

        [UnityTest]
        public IEnumerator ABoostPadAndARampOnTheOvalLaunchTheCarBackOntoTheRoad()
        {
            _screen.ShowRampsAndBoosts(true);
            var extras = _screen.Track.RampsAndBoosts;
            var ramp = extras.Ramps[0];
            Vector3 forward = ramp.Forward.ToUnity();
            Car.Place((ramp.Centre - ramp.Forward * 30f + ramp.Up).ToUnity(), Angles.Heading(ramp.Forward));
            yield return new WaitForSeconds(0.3f);

            int boostTier = 0;
            float longestJump = 0f;
            Car.BoostReleased += tier => boostTier = tier;
            Car.Landed += seconds => longestJump = Mathf.Max(longestJump, seconds);
            _input.Input = new CarInput(0f, 1f);
            float Past() => Vector3.Dot(Car.transform.position - ramp.Centre.ToUnity(), forward);
            yield return WaitUntil(() => Past() > 40f, 5f);

            Assert.AreEqual(RampsAndBoosts.PadBoostTier, boostTier, "the pad before the ramp boosts the car");
            Assert.That(longestJump, Is.GreaterThan(0.4f), "the ramp throws the car into the air");
            yield return new WaitForSeconds(0.3f);
            Assert.IsTrue(Car.Grounded);
            var position = Car.transform.position.ToCore();
            var spline = _screen.Track.Spline;
            var road = spline.SampleAtDistance(spline.FindNearestDistance(position));
            var offset = position - road.Position;
            float across = Mathf.Abs(Vec3.Dot(offset, road.Right));
            Assert.That(across, Is.LessThan(road.Width / 2f), "back on the road, not over a wall");
            Assert.That(Vec3.Dot(offset, road.Up), Is.InRange(0f, 2f), "on the road, not under or above it");
            Assert.That(Past(), Is.GreaterThan(40f), "still going, not respawned");
        }

        [Test]
        public void ReplacingABodySwapsTheModelAndTheHandlingWithIt()
        {
            var car = CarFactory.Build("Spare car", Color.red, _screen.transform, haptics: false);
            var visual = car.transform.Find("Body");
            Assert.AreEqual(CarModels.Race.Name, visual.GetChild(0).name);
            float raceSpeed = car.Tuning.MaxSpeed;

            var hatchback = CarModels.Bodies[3];
            CarFactory.ReplaceBody(car.gameObject, Color.blue, hatchback);

            Assert.AreEqual(1, visual.childCount, "the old body is detached, not left under the new one");
            Assert.AreEqual(hatchback.Name, visual.GetChild(0).name);
            Assert.AreNotEqual(raceSpeed, car.Tuning.MaxSpeed);
            Assert.AreEqual(hatchback.Stats.Tuning().MaxSpeed, car.Tuning.MaxSpeed);
        }

        [UnityTest]
        public IEnumerator AHeavySillyVehicleTakesTheSameShoveLessFarUnlessCarStatsAreOff()
        {
            Vector3 forward = Car.State.Forward.ToUnity();
            var parent = _screen.transform;
            var tank = CarFactory.Build("Tank", Color.green, parent, haptics: false, body: SillyVehicles.ArmyTank);
            var buggy = CarFactory.Build("Buggy", Color.white, parent, haptics: false, body: SillyVehicles.GolfBuggy);
            tank.Place(Car.transform.position + forward * 10f, Car.State.Heading);
            buggy.Place(Car.transform.position + forward * 20f, Car.State.Heading);
            Assert.AreEqual(SillyVehicles.ArmyTank.Name, tank.transform.Find("Body").GetChild(0).name);
            Assert.AreEqual(SillyVehicles.ArmyTank.Weight, tank.GetComponent<Rigidbody>().mass);
            yield return new WaitForSeconds(0.3f);

            Vector3 tankJolt = Vector3.zero;
            Vector3 buggyJolt = Vector3.zero;
            tank.Pushed += jolt => tankJolt = jolt;
            buggy.Pushed += jolt => buggyJolt = jolt;
            tank.AddImpulse(forward * 6f);
            buggy.AddImpulse(forward * 6f);

            // Their crunch and buzz go by how far the shove moves each.
            Assert.AreEqual(6f / SillyVehicles.ArmyTank.Weight, tankJolt.magnitude, 1e-4f);
            Assert.AreEqual(6f / SillyVehicles.GolfBuggy.Weight, buggyJolt.magnitude, 1e-4f);
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();

            float tankSpeed = Vector3.Dot(tank.BodyVelocity, forward);
            float buggySpeed = Vector3.Dot(buggy.BodyVelocity, forward);
            Assert.Greater(tankSpeed, 1f);
            Assert.Greater(buggySpeed, 3f * tankSpeed, $"buggy {buggySpeed} m/s, tank {tankSpeed} m/s");

            // With car stats off every car weighs the same, and a garage body always weighs 1.
            tank.UseBodyStats(false);
            Assert.AreEqual(1f, tank.Mass);
            tank.UseBodyStats(true);
            Assert.AreEqual(SillyVehicles.ArmyTank.Weight, tank.Mass);
            CarFactory.ReplaceBody(tank.gameObject, Color.green, CarModels.Race);
            Assert.AreEqual(1f, tank.GetComponent<Rigidbody>().mass);
        }

        /// <summary>The damage a single bump of <paramref name="impulsePerMass"/> does to an undamaged car.</summary>
        private static float BumpDamage(float impulsePerMass)
        {
            var damage = new CarDamage();
            damage.AddBump(impulsePerMass, new BumpSettings());
            return damage.Value;
        }

        /// <summary>
        /// Asserts that only track <paramref name="drawn"/> has its road, walls and scenery drawn, that every
        /// track's road, walls and ground collide, and that the grass under them all is drawn while each track's own
        /// ground is not; a space track has none.
        /// </summary>
        private void AssertOnlyTrackDrawn(int drawn)
        {
            for (int i = 0; i < TrackCatalog.Count; i++)
            {
                string name = TrackCatalog.Layouts[i].Definition.DisplayName;
                var track = _screen.transform.Find(name);
                Assert.IsNotNull(track, name);

                var renderers = track.GetComponentsInChildren<Renderer>(true);
                Assert.That(renderers, Is.Not.Empty, name);
                foreach (var renderer in renderers)
                {
                    Assert.AreEqual(i == drawn, IsDrawn(renderer), $"{renderer.name} with track {drawn} drawn");
                }

                var colliders = track.GetComponentsInChildren<Collider>(true);
                Assert.That(colliders, Is.Not.Empty, name);
                foreach (var collider in colliders)
                {
                    bool solid = collider.enabled && collider.gameObject.activeInHierarchy;
                    Assert.IsTrue(solid, $"{collider.name} collides");
                }

                var ground = _screen.transform.Find(name + " ground");
                if (TrackCatalog.Layouts[i].Definition.Setting == TrackSetting.Space)
                {
                    Assert.IsNull(ground, $"{name} has ground in space");
                    continue;
                }

                Assert.IsFalse(IsDrawn(ground.GetComponent<Renderer>()), $"{name} ground is drawn");
                Assert.IsTrue(ground.GetComponent<Collider>().enabled, $"{name} ground collides");
            }

            var grass = _screen.transform.Find("World ground").GetComponent<Renderer>();
            Assert.IsTrue(IsDrawn(grass), "the grass under every track is drawn");
        }

        private static bool IsDrawn(Renderer renderer) => renderer.enabled && renderer.gameObject.activeInHierarchy;

        /// <summary>
        /// Asserts that only track <paramref name="track"/>'s ramps and pads, or gorillas, are out (-1 for none): each
        /// track has some under the view named <paramref name="viewName"/>, and only that track's are drawn and solid.
        /// </summary>
        private void AssertOut(string viewName, int track)
        {
            var view = _screen.transform.Find(viewName);
            for (int i = 0; i < TrackCatalog.Count; i++)
            {
                string name = TrackCatalog.Layouts[i].Definition.DisplayName;
                var root = view.Find(name);
                Assert.IsNotNull(root, name);
                Assert.That(root.GetComponentsInChildren<Renderer>(true), Is.Not.Empty, name);
                bool on = root.gameObject.activeInHierarchy;
                Assert.AreEqual(i == track, on, $"{viewName} on {name} with track {track} out");
            }
        }

        /// <summary>
        /// Asserts that only track <paramref name="track"/>'s pit lane is open (-1 for none): every other track's has
        /// its mouths walled off.
        /// </summary>
        private void AssertPitsOpen(int track)
        {
            for (int i = 0; i < TrackCatalog.Count; i++)
            {
                string name = TrackCatalog.Layouts[i].Definition.DisplayName;
                var mouths = _screen.transform.Find(name).Find(name + " pit mouths");
                Assert.IsNotNull(mouths, name);
                Assert.AreEqual(i != track, mouths.gameObject.activeSelf, $"{name}'s pit mouths, track {track} open");
            }
        }

        /// <summary>Waits until <paramref name="done"/> or <paramref name="timeout"/> seconds have passed.</summary>
        private static IEnumerator WaitUntil(System.Func<bool> done, float timeout)
        {
            float giveUp = Time.time + timeout;
            while (!done() && Time.time < giveUp)
            {
                yield return null;
            }
        }

        /// <summary>Raises <paramref name="car"/> by <paramref name="height"/> metres, at rest, so it drops back down.</summary>
        private static void Lift(CarController car, float height)
        {
            var body = car.GetComponent<Rigidbody>();
            body.position += Vector3.up * height;
            body.linearVelocity = Vector3.zero;
        }

        /// <summary>
        /// Drives off and turns hard right, reporting the most the car slid sideways (the sine of the angle between
        /// its heading and its way) and its body rose or fell from where a car's sits.
        /// </summary>
        private IEnumerator MeasureTurn(System.Action<(float Slide, float Ripple)> report)
        {
            var body = Car.transform.Find("Body");
            _input.Input = new CarInput(0f, 1f);
            yield return new WaitForSeconds(0.6f);
            _input.Input = new CarInput(1f, 1f);
            float slide = 0f;
            float ripple = 0f;
            for (float t = 0f; t < 0.5f; t += Time.deltaTime)
            {
                var way = Car.BodyVelocity;
                way.y = 0f;
                var heading = new Vector3(Mathf.Sin(Car.State.Heading), 0f, Mathf.Cos(Car.State.Heading));
                if (way.magnitude > 5f)
                {
                    slide = Mathf.Max(slide, Vector3.Cross(heading, way.normalized).magnitude);
                }

                ripple = Mathf.Max(ripple, Mathf.Abs(body.localPosition.y + CarController.SphereRadius));
                yield return null;
            }

            _input.Input = default;
            report((slide, ripple));
        }

        /// <summary>Puts the car back at the start, drops it from a height and reports how long it was in the air.</summary>
        private IEnumerator MeasureDrop(System.Action<float> report)
        {
            Car.Place(Car.transform.position, Car.State.Heading);
            yield return new WaitForSeconds(0.5f);

            float? airSeconds = null;
            System.Action<float> onLanded = seconds => airSeconds = seconds;
            Car.Landed += onLanded;
            Lift(Car, 10f);
            yield return WaitUntil(() => airSeconds.HasValue, 5f);
            Car.Landed -= onLanded;

            Assert.IsNotNull(airSeconds, "the car landed");
            report(airSeconds.Value);
        }
    }
}
