using System;
using System.Collections.Generic;
using System.Linq;
using CarRacer.Core.Arena;
using CarRacer.Core.Bots;
using CarRacer.Core.Driving;
using CarRacer.Core.Numerics;
using Xunit;

namespace CarRacer.Core.Tests
{
    public class CityRoutesTests
    {
        private static CityLayout Downtown => CityCatalog.Downtown;

        private static CityRoutes Routes => Downtown.Routes;

        private static Vec3 At(float x, float z) => Downtown.Centre + new Vec3(x, 0f, z);

        [Fact]
        public void RoutesFollowTheRoadsAndNeverBeatTheCrowFlies()
        {
            var nodes = Downtown.Nodes;
            for (int a = 0; a < nodes.Count; a++)
            {
                for (int b = 0; b < nodes.Count; b++)
                {
                    float between = Routes.Between(a, b);
                    Assert.Equal(between, Routes.Between(b, a), 3);
                    Assert.True(between >= Vec3.Distance(nodes[a], nodes[b]) - 1e-3f);

                    float walked = 0f;
                    int at = a;
                    for (int steps = 0; at != b; steps++)
                    {
                        Assert.True(steps < nodes.Count, $"no way from {a} to {b}");
                        int from = at;
                        int next = Routes.Neighbours(from).FirstOrDefault(n =>
                            Math.Abs(Vec3.Distance(nodes[from], nodes[n]) + Routes.Between(n, b)
                                - Routes.Between(from, b)) < 1e-2f, -1);
                        Assert.NotEqual(-1, next);
                        walked += Vec3.Distance(nodes[at], nodes[next]);
                        at = next;
                    }

                    Assert.Equal(between, walked, 2);
                }
            }
        }

        [Fact]
        public void ThePlazaIsAShortCutAcrossTheCity()
        {
            int southWest = Downtown.Junction(0, 0);
            int northEast = Downtown.Junction(3, 3);
            float pitch = Downtown.BlockWidth + CityLayout.StreetWidth;
            Assert.Equal(pitch, Routes.Between(southWest, Downtown.Junction(1, 0)), 3);
            Assert.True(Routes.Between(southWest, northEast) < 6f * pitch);
        }

        [Fact]
        public void ACarJustPastWhereTwoStretchesOfAStreetMeetIsOnTheOneAhead()
        {
            // The street east of the plaza meets the alley's mouth halfway along.
            var south = Downtown.Nodes[Downtown.Junction(2, 1)];
            var north = Downtown.Nodes[Downtown.Junction(2, 2)];
            var heading = (north - south).Flattened.Normalized;
            var road = Downtown.Roads[Routes.RoadAlong((south + north) / 2f + heading * 4f, heading, out _)];
            Assert.Contains(Downtown.Junction(2, 2), new[] { road.From, road.To });
        }

        [Fact]
        public void ACarOutOfAnAlleysEndIsOnTheStreetItCameOutOnto()
        {
            // The alley east of the plaza ends at the outer street, 66 m east; the car is 2 m past it, turning north.
            var heading = new Vec3(1f, 0f, 0.3f).Normalized;
            var road = Downtown.Roads[Routes.RoadAlong(At(68f, 1f), heading, out _)];
            Assert.Equal(CityLayout.StreetWidth, road.Width);
        }

        /// <summary>
        /// The alley west of the plaza opens onto the street 22 m west, its end in the middle of the street: a car past
        /// that end, or beside the alley's line at the street's edge, is in the street though it heads more nearly
        /// along the alley. So is a car on the pavement across the alley's mouth, heading along the street.
        /// </summary>
        [Theory]
        [InlineData(-20f, -2.5f, -0.8f, -0.6f)]
        [InlineData(-28f, 1f, -0.5f, 0.87f)]
        [InlineData(-30.5f, -2f, -0.4f, 0.92f)]
        public void ACarInTheStreetBesideAnAlleysMouthIsOnTheStreet(float x, float z, float headingX, float headingZ)
        {
            var heading = new Vec3(headingX, 0f, headingZ).Normalized;
            var road = Downtown.Roads[Routes.RoadAlong(At(x, z), heading, out _)];
            Assert.Equal(CityLayout.StreetWidth, road.Width);
        }

        [Fact]
        public void PointsAreApartByRoadNotAsTheCrowFlies()
        {
            // Either side of a block: round it by road, either way.
            Assert.Equal(88f, Routes.Apart(At(-66f, -44f), At(-22f, -44f)), 2);
            Assert.Equal(10f, Routes.Apart(At(-66f, -60f), At(-66f, -50f)), 2);
            Assert.Equal(
                Routes.Apart(At(-66f, -44f), At(-22f, -44f)), Routes.Apart(At(-22f, -44f), At(-66f, -44f)), 2);
        }
    }

    public class TagBotDriverTests
    {
        public static IEnumerable<object[]> CitiesAndDifficulties =>
            from city in TestCities.All
            from difficulty in new[] { BotDifficulty.Normal, BotDifficulty.Hard, BotDifficulty.VeryEasy }
            select new object[] { city.Name, difficulty };

        private static CityLayout Downtown => CityCatalog.Downtown;

        private static CityRoutes Routes => Downtown.Routes;

        private const float Step = 0.02f;

        private static Vec3 At(float x, float z) => Downtown.Centre + new Vec3(x, 0f, z);

        private static CarState Facing(Vec3 forward) => new CarState { Heading = MathF.Atan2(forward.X, forward.Z) };

        private static TagBotDriver Bot(int seed = 0) =>
            new TagBotDriver(Downtown, BotSkill.For(BotDifficulty.Normal), new CarTuning(), seed);

        [Fact]
        public void ItGoesForTheRunnerNearestByRoadNotAsTheCrowFlies()
        {
            var it = At(-22f, -44f);
            var state = Facing(Vec3.Forward);
            var behindABlock = At(-66f, -50f);
            var upTheStreet = At(-22f, 20f);
            Assert.True(Vec3.Distance(it, behindABlock) < Vec3.Distance(it, upTheStreet));

            var bot = Bot();
            bot.Chase(state, it, Step, new[] { behindABlock, upTheStreet });
            Assert.Equal(Downtown.Junction(1, 1), bot.NextNode);

            bot = Bot();
            bot.Chase(state, it, Step, new[] { behindABlock });
            Assert.Equal(Downtown.Junction(1, 0), bot.NextNode);
        }

        [Theory]
        [MemberData(nameof(TestCities.Names), MemberType = typeof(TestCities))]
        public void ARunnerPassingAGapIsInTheStreetUntilItTurnsIn(string name)
        {
            var city = TestCities.Named(name);
            var routes = city.Routes;
            for (int end = 0; end < city.Nodes.Count; end++)
            {
                if (routes.Neighbours(end).Count != 1)
                {
                    continue;
                }

                var mouth = city.Nodes[routes.Neighbours(end)[0]];
                var inward = (city.Nodes[end] - mouth).Flattened.Normalized;
                var passing = mouth + inward * (CityLayout.StreetWidth / 2f - 1f);
                var turnedIn = mouth + inward * (CityLayout.StreetWidth / 2f + CityLayout.PavementWidth + 1f);
                Assert.False(routes.IsDeadEnd(routes.NearestRoad(passing, out _)), $"{passing - city.Centre}");
                Assert.True(routes.IsDeadEnd(routes.NearestRoad(turnedIn, out _)), $"{turnedIn - city.Centre}");
            }
        }

        [Fact]
        public void ItLeavesARunnerItCannotReachForOneItCan()
        {
            // In among the buildings on the block west of It, nearer by road than the runner up the street.
            var it = At(-22f, -44f);
            var state = Facing(Vec3.Forward);
            var offTheMap = At(-44f, -54f);
            var upTheStreet = At(-22f, 20f);
            Assert.True(Routes.OnALot(offTheMap));
            Assert.False(Routes.IsDeadEnd(Routes.NearestRoad(offTheMap, out _)));
            Assert.True(Routes.Apart(it, offTheMap) < Routes.Apart(it, upTheStreet));

            var bot = Bot();
            bot.Chase(state, it, Step, new[] { offTheMap, upTheStreet });
            Assert.Equal(Downtown.Junction(1, 1), bot.NextNode);

            // With nobody else to chase, as Reverse Tag's chasers have only It, it makes for the street nearest it.
            bot = Bot();
            bot.Chase(state, it, Step, new[] { offTheMap });
            Assert.Equal(Downtown.Junction(1, 0), bot.NextNode);
        }

        /// <summary>
        /// Each way into a courtyard: It, from the street beside the gap, chases a runner parked at its end, through
        /// the gap, then cruises back out to the streets, on open ground all the while.
        /// </summary>
        [Theory]
        [MemberData(nameof(TestCities.Names), MemberType = typeof(TestCities))]
        public void ItChasesARunnerIntoACourtyardAndComesOutAgain(string name)
        {
            var city = TestCities.Named(name);
            var routes = city.Routes;
            var tuning = new CarTuning();
            int ends = 0;
            for (int end = 0; end < city.Nodes.Count; end++)
            {
                if (routes.Neighbours(end).Count != 1)
                {
                    continue;
                }

                ends++;
                var runner = city.Nodes[end];

                // On the street, a node back from the gap's mouth, heading for it.
                int mouth = routes.Neighbours(end)[0];
                var position = city.Nodes[routes.Neighbours(mouth).First(n => routes.Neighbours(n).Count > 1)];
                var state = Facing((city.Nodes[mouth] - position).Flattened.Normalized);
                var bot = new TagBotDriver(city, BotSkill.For(BotDifficulty.Normal), tuning, end);
                float closest = float.MaxValue;
                for (float t = 0f; t < 30f && closest > 2.5f; t += Step)
                {
                    var input = bot.Chase(state, position, Step, new[] { runner });
                    state = CarModel.Step(state, input, true, Step, tuning);
                    position += state.Velocity * Step;
                    closest = Math.Min(closest, Vec3.Distance(position, runner));
                    Assert.True(city.IsOpen(position), $"{position - city.Centre} after {t:0.00} s, chasing");
                }

                Assert.True(closest <= 2.5f, $"It came no closer than {closest:0.0} m to {runner - city.Centre}");
                bool outside = false;
                for (float t = 0f; t < 30f && !outside; t += Step)
                {
                    state = CarModel.Step(state, bot.Cruise(state, position, Step), true, Step, tuning);
                    position += state.Velocity * Step;
                    outside = !city.Buildings.Any(lot => lot.Contains(position));
                    Assert.True(city.IsOpen(position), $"{position - city.Centre} after {t:0.00} s, coming out");
                }

                Assert.True(outside, $"It never came out from {runner - city.Centre}");
            }

            Assert.True(ends > 0, "no way into a courtyard");
        }

        /// <summary>
        /// A runner parked just inside each gap a car fits, mapped or not: It, from the street outside, either reaches
        /// it or keeps to the streets, never waiting among the buildings for a car it cannot see.
        /// </summary>
        [Theory]
        [MemberData(nameof(TestCities.Names), MemberType = typeof(TestCities))]
        public void ItReachesACarInAGapOrLeavesIt(string name)
        {
            var city = TestCities.Named(name);
            var tuning = new CarTuning();
            Art.CityScenery.Chunks(city, out var gaps);
            int parked = 0;
            foreach (var (front, facing, width) in gaps.SelectMany(lot => lot))
            {
                var runner = new Vec3(front.X, city.Centre.Y, front.Z) - facing * 2f;
                if (width < 2f * Physics.Footprint.Car.HalfWidth || !city.IsOpen(runner))
                {
                    continue;
                }

                parked++;
                var position = runner + facing * (2f + CityLayout.PavementWidth + CityLayout.StreetWidth / 2f);
                var state = Facing(new Vec3(facing.Z, 0f, -facing.X));
                var bot = new TagBotDriver(city, BotSkill.For(BotDifficulty.Normal), tuning, parked);
                float closest = float.MaxValue;
                float amongBuildings = 0f;
                for (float t = 0f; t < 30f && closest > 2.5f; t += Step)
                {
                    var input = bot.Chase(state, position, Step, new[] { runner });
                    state = CarModel.Step(state, input, true, Step, tuning);
                    position += state.Velocity * Step;
                    closest = Math.Min(closest, Vec3.Distance(position, runner));
                    bool onALot = city.Buildings.Any(lot => lot.Contains(position));
                    amongBuildings = onALot ? amongBuildings + Step : 0f;

                    // Turning round on the outer street, it may touch the fence, which a car bumps off in the game.
                    Assert.True(!onALot || city.IsOpen(position), $"{position - city.Centre} after {t:0.00} s");
                }

                Assert.True(
                    closest <= 2.5f || amongBuildings < 10f,
                    $"It waited {amongBuildings:0} s among the buildings for {runner - city.Centre}");
            }

            Assert.True(parked > 0, "no gap a car fits");
        }

        [Fact]
        public void ItGoesStraightForARunnerCloseByInTheOpen()
        {
            var input = Bot().Chase(Facing(Vec3.Forward), At(-22f, -44f), Step, new[] { At(-18f, -30f) });
            Assert.True(input.Steer > 0f, "turns right for the runner ahead and to the right");
            Assert.Equal(1f, input.Throttle);
        }

        [Fact]
        public void ARunnerCruisesUntilItIsCloseThenFlees()
        {
            var start = Downtown.StartSlot(1);
            var tuning = new CarTuning();
            var bot = Bot();
            var state = Facing(start.Forward);
            var position = start.Position;
            float cruise =
                tuning.MaxSpeed * BotSkill.For(BotDifficulty.Normal).TopSpeedFactor * TagBotDriver.CruiseSpeedFactor;
            float fastest = 0f;
            for (float t = 0f; t < 6f; t += Step)
            {
                var input = bot.Flee(state, position, Step, At(66f, 66f));
                state = CarModel.Step(state, input, grounded: true, Step, tuning);
                position += state.Velocity * Step;
                fastest = Math.Max(fastest, state.Velocity.Length);
            }

            Assert.InRange(fastest, cruise * 0.8f, cruise + 1f);
            for (float t = 0f; t < 3f; t += Step)
            {
                var it = position - state.Forward * 20f;
                state = CarModel.Step(state, bot.Flee(state, position, Step, it), grounded: true, Step, tuning);
                position += state.Velocity * Step;
                fastest = Math.Max(fastest, state.Velocity.Length);
            }

            Assert.True(fastest > cruise + 2f, $"flees at {fastest:0.0} m/s, cruising at {cruise:0.0}");
        }

        [Fact]
        public void ARunnerTurnsAtAJunctionForTheWayFurthestFromIt()
        {
            var tuning = new CarTuning();
            var bot = Bot();
            var state = Facing(Vec3.Right);
            var position = At(-36f, -22f);
            var it = At(-60f, -22f);
            int junction = Downtown.Junction(1, 1);
            for (float t = 0f; t < 5f && bot.NextNode != junction; t += Step)
            {
                state = CarModel.Step(state, bot.Flee(state, position, Step, it), grounded: true, Step, tuning);
                position += state.Velocity * Step;
            }

            Assert.Equal(junction, bot.NextNode);
            for (float t = 0f; t < 5f && bot.NextNode == junction; t += Step)
            {
                state = CarModel.Step(state, bot.Flee(state, position, Step, it), grounded: true, Step, tuning);
                position += state.Velocity * Step;
            }

            // South, where It would have to go round a block; east and north it would only have to cut through the
            // plaza.
            Assert.Equal(Downtown.Junction(1, 0), bot.NextNode);
        }

        [Fact]
        public void ReverseTagsItRunsFromTheChaserNearestByRoad()
        {
            var tuning = new CarTuning();
            var bot = Bot();
            var state = Facing(Vec3.Right);
            var position = At(-36f, -22f);
            var chasers = new[] { At(66f, 66f), At(-60f, -22f) };
            for (float t = 0f; t < 10f && bot.NextNode != Downtown.Junction(1, 0); t += Step)
            {
                var input = bot.KeepAway(state, position, Step, chasers);
                state = CarModel.Step(state, input, grounded: true, Step, tuning);
                position += state.Velocity * Step;
            }

            // As a runner turns from It, from where the chaser nearer by road is
            // (ARunnerTurnsAtAJunctionForTheWayFurthestFromIt), rather than cruising on as it would from the further.
            Assert.Equal(Downtown.Junction(1, 0), bot.NextNode);
        }

        [Fact]
        public void AStuckBotBacksOff()
        {
            var bot = Bot();
            var state = Facing(Vec3.Forward);
            var position = At(-22f, -44f);
            var runner = new[] { At(-22f, 20f) };
            CarInput input = default;
            for (float t = 0f; t <= TagBotDriver.StuckSeconds + 0.1f; t += Step)
            {
                input = bot.Chase(state, position, Step, runner);
            }

            Assert.Equal(-1f, input.Throttle);
        }

        /// <summary>A street at least 40 m long: the road, its From node and the way along it.</summary>
        private static (CityRoad Road, Vec3 From, Vec3 Along) LongStreet()
        {
            var road = Downtown.Roads.First(r => r.Width >= CityLayout.StreetWidth && Routes.Length(r) >= 40f);
            var from = Downtown.Nodes[road.From];
            return (road, from, (Downtown.Nodes[road.To] - from).Flattened.Normalized);
        }

        [Fact]
        public void AStillRunnerSetsOffAlongItsStreetAwayFromIt()
        {
            var (road, from, along) = LongStreet();
            var bot = Bot();
            bot.Flee(Facing(along), from + along * 8f, Step, from + along * 20f);
            Assert.Equal(road.From, bot.NextNode);
        }

        [Fact]
        public void AStillItSetsOffAlongItsStreetTowardsARunnerOnIt()
        {
            var (road, from, along) = LongStreet();
            var bot = Bot();

            // Facing away, so it finds its way along the street rather than going straight for the runner.
            bot.Chase(Facing(-along), from + along * 8f, Step, new[] { from + along * 20f });
            Assert.Equal(road.To, bot.NextNode);
        }

        /// <summary>
        /// A car 20 m south of the plaza's south-west corner, heading north for it, where the two ways on round the
        /// plaza are half a street long and the way west a whole one.
        /// </summary>
        private static (CarState State, Vec3 Position, Vec3 West) SouthOfThePlazaCorner(float speed)
        {
            int corner = Downtown.Junction(1, 1);
            var at = Downtown.Nodes[corner];
            var north = (at - Downtown.Nodes[Downtown.Junction(1, 0)]).Flattened.Normalized;
            var state = Facing(north);
            state.Velocity = north * speed;
            return (state, at - north * 20f, (Downtown.Nodes[Downtown.Junction(0, 1)] - at).Flattened.Normalized);
        }

        [Fact]
        public void ItTurnsAtAJunctionOntoTheRoadARunnerIsOn()
        {
            var (state, position, west) = SouthOfThePlazaCorner(0f);

            // Far enough round the corner that It can't go straight for it until it has turned.
            var runner = Downtown.Nodes[Downtown.Junction(1, 1)] + west * 15f;

            var tuning = new CarTuning();
            var bot = Bot();
            float closest = float.MaxValue;
            for (float t = 0f; t < 5f; t += Step)
            {
                var input = bot.Chase(state, position, Step, new[] { runner });
                state = CarModel.Step(state, input, grounded: true, Step, tuning);
                position += state.Velocity * Step;
                closest = Math.Min(closest, (runner - position).Flattened.Length);
            }

            Assert.True(closest < 3f, $"It came no closer than {closest} m");
        }

        [Fact]
        public void TooFastForEveryWayOnItTakesTheGentlest()
        {
            // Off the way across the plaza's corner onto the street west of it, at the alley's mouth, with a runner
            // down the alley: too fast to slow for any turn there, it carries on south rather than into the alley.
            var heading = new Vec3(-1f, 0f, -1f).Normalized;
            var state = Facing(heading);
            state.Velocity = heading * 25f;
            var bot = Bot();
            bot.Chase(state, At(-20f, 2f), Step, new[] { At(-40f, 0f) });
            Assert.Equal(Downtown.Junction(1, 1), bot.NextNode);
        }

        [Fact]
        public void ItCountsTheRoomToBrakeForATurnOnlyUntilItStartsTurning()
        {
            // Coming south down the street west of the plaza at 10 m/s, 4 m short of the alley's mouth and so already
            // turning, with a runner down the alley: it has no room left to slow for the alley, so it carries on south.
            var state = Facing(new Vec3(0f, 0f, -1f));
            state.Velocity = new Vec3(0f, 0f, -10f);
            var bot = Bot();
            bot.Chase(state, At(-22f, 4f), Step, new[] { At(-44f, 0f) });
            Assert.Equal(Downtown.Junction(1, 1), bot.NextNode);
        }

        /// <summary>
        /// Stopped on the pavement 2 m from the middle of a shopfront facing the street east of it, and facing it, a
        /// bot turns round for the street: going forwards, even its tightest turn would take it into the building, so
        /// it backs round first.
        /// </summary>
        [Theory]
        [InlineData(-44f)]
        [InlineData(44f)]
        public void ACarTooCloseToABuildingToTurnRoundGoingForwardsBacksRoundFirst(float z)
        {
            int lot = Enumerable.Range(0, Downtown.Buildings.Count)
                .First(i => Downtown.Buildings[i].Contains(At(-44f, z)));
            var widest = Enumerable.Range(0, Downtown.Scenery[lot].Count)
                .Where(i => Art.CityScenery.Facing(Downtown.Scenery[lot][i]).X > 0.99f)
                .OrderByDescending(i => Downtown.Solids[lot][i].Depth)
                .First();
            var shop = Downtown.Solids[lot][widest];
            var state = Facing(new Vec3(-1f, 0f, 0f));
            var position = new Vec3(shop.MaxX + 2f, 0f, shop.Middle.Z);
            var runner = new[] { At(-22f, 20f) };
            var tuning = new CarTuning();
            var bot = Bot();
            bool backed = false;
            for (float t = 0f; t < 6f; t += Step)
            {
                state = CarModel.Step(state, bot.Chase(state, position, Step, runner), grounded: true, Step, tuning);
                position += state.Velocity * Step;
                backed |= Vec3.Dot(state.Velocity, state.Forward) < 0f;
                Assert.True(Downtown.IsOpen(position), $"at {position - Downtown.Centre} after {t} s");
            }

            Assert.True(backed, "it never backed off");
        }

        [Fact]
        public void ARunnerTurnsAtAJunctionAwayFromTheRoadItIsOn()
        {
            var (state, position, west) = SouthOfThePlazaCorner(10f);
            var it = Downtown.Nodes[Downtown.Junction(1, 1)] + west * 9f;
            var tuning = new CarTuning();
            var bot = Bot();
            float closest = float.MaxValue;
            for (float t = 0f; t < 4f; t += Step)
            {
                state = CarModel.Step(state, bot.Flee(state, position, Step, it), grounded: true, Step, tuning);
                position += state.Velocity * Step;
                closest = Math.Min(closest, (it - position).Flattened.Length);
            }

            Assert.True(closest > 5f, $"the runner came within {closest} m of It");
        }

        /// <summary>
        /// Four bots play Tag by the rules, from the starting spots, with cars' handling but no collisions: It tags a
        /// car it gets within a car's length of. Every car keeps to open ground, and It changes hands.
        /// </summary>
        [Theory]
        [MemberData(nameof(CitiesAndDifficulties))]
        public void BotsPassItRoundTheCityWithoutDrivingIntoAnything(string name, BotDifficulty difficulty)
        {
            var city = TestCities.Named(name);
            const int cars = 4;
            var tuning = new CarTuning();
            var tags = new TagTracker(Enumerable.Range(0, cars), 0);
            var bots = Enumerable.Range(0, cars)
                .Select(i => new TagBotDriver(city, BotSkill.For(difficulty), tuning, i))
                .ToArray();
            var states = new CarState[cars];
            var positions = new Vec3[cars];
            for (int i = 0; i < cars; i++)
            {
                var start = city.StartSlot(i);
                states[i] = Facing(start.Forward);
                positions[i] = start.Position;
            }

            int handed = 0;
            for (long ms = 0; ms < TagRules.TimeLimitMs; ms += 20)
            {
                int it = tags.ItId;
                for (int i = 0; i < cars; i++)
                {
                    CarInput input;
                    if (i != it)
                    {
                        input = bots[i].Flee(states[i], positions[i], Step, positions[it]);
                    }
                    else if (ms < TagRules.StartHoldMs)
                    {
                        input = default;
                    }
                    else
                    {
                        var others = positions.Where((_, j) => j != i).ToList();
                        input = bots[i].Chase(states[i], positions[i], Step, others);
                    }

                    states[i] = CarModel.Step(states[i], input, grounded: true, Step, tuning);
                    positions[i] += states[i].Velocity * Step;
                    Assert.True(city.IsOpen(positions[i]), $"car {i} at {positions[i]} after {ms} ms");
                }

                for (int i = 0; i < cars; i++)
                {
                    float apart = Vec3.Distance(positions[it], positions[i]);
                    if (i != it && apart < 2.5f && tags.Touch(it, i, ms, apart))
                    {
                        handed++;
                        break;
                    }
                }
            }

            Assert.True(handed >= 2, $"It changed hands {handed} times");
        }

        /// <summary>
        /// Four bots play Reverse Tag by the rules, as <see cref="BotsPassItRoundTheCityWithoutDrivingIntoAnything"/>
        /// plays Tag: the chasers, held at the start, go after It, slowed by its handicap, and take it off it.
        /// </summary>
        [Theory]
        [MemberData(nameof(CitiesAndDifficulties))]
        public void BotsTakeItOffEachOtherInReverseTagWithoutDrivingIntoAnything(string name, BotDifficulty difficulty)
        {
            var city = TestCities.Named(name);
            const int cars = 4;
            var standard = new CarTuning();
            var tunings = Enumerable.Range(0, cars).Select(_ => new CarTuning()).ToArray();
            var tags = new TagTracker(Enumerable.Range(0, cars), 0, mostWins: true);
            var bots = Enumerable.Range(0, cars)
                .Select(i => new TagBotDriver(city, BotSkill.For(difficulty), tunings[i], i))
                .ToArray();
            var states = new CarState[cars];
            var positions = new Vec3[cars];
            for (int i = 0; i < cars; i++)
            {
                var start = city.StartSlot(i);
                states[i] = Facing(start.Forward);
                positions[i] = start.Position;
            }

            int taken = 0;
            for (long ms = 0; ms < TagRules.TimeLimitMs; ms += 20)
            {
                int it = tags.ItId;
                for (int i = 0; i < cars; i++)
                {
                    // As the game's cars do, It's own tuning carries its handicap, which its driver sees.
                    float edge = i == it ? TagRules.ReverseItSpeedFactor : 1f;
                    tunings[i].MaxSpeed = standard.MaxSpeed * edge;
                    tunings[i].Acceleration = standard.Acceleration * edge;
                    CarInput input;
                    if (i == it)
                    {
                        var others = positions.Where((_, j) => j != i).ToList();
                        input = bots[i].KeepAway(states[i], positions[i], Step, others);
                    }
                    else if (ms < TagRules.StartHoldMs)
                    {
                        input = default;
                    }
                    else
                    {
                        input = bots[i].Chase(states[i], positions[i], Step, new[] { positions[it] });
                    }

                    states[i] = CarModel.Step(states[i], input, grounded: true, Step, tunings[i]);
                    positions[i] += states[i].Velocity * Step;
                    Assert.True(city.IsOpen(positions[i]), $"car {i} at {positions[i]} after {ms} ms");
                }

                for (int i = 0; i < cars; i++)
                {
                    float apart = Vec3.Distance(positions[it], positions[i]);
                    if (i != it && apart < 2.5f && tags.Touch(it, i, ms, apart))
                    {
                        taken++;
                        break;
                    }
                }
            }

            Assert.True(taken >= 2, $"It was taken {taken} times");
        }
    }
}
