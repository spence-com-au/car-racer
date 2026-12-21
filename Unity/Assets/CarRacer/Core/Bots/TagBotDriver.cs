using System;
using System.Collections.Generic;
using CarRacer.Core.Arena;
using CarRacer.Core.Driving;
using CarRacer.Core.Numerics;
using CarRacer.Core.Physics;

namespace CarRacer.Core.Bots
{
    /// <summary>
    /// A bot's driving in Tag (design doc §7.0, §9), along the city's streets by <see cref="CityRoutes"/>. As It it
    /// chases the runner nearest by road, going straight for it once it is close ahead with nothing in the way. As a
    /// runner it cruises the streets at random until It comes within <see cref="FleeRange"/>, then drives flat out,
    /// taking the way furthest from It at each junction. In Reverse Tag the roles swap: the others chase It, and It
    /// runs from the nearest of them. It follows the middle of the road, looking a little ahead and on round the
    /// corner, so it lines up with a narrow alley rather than cut a corner into a building; it slows for each
    /// junction's turn to within its skill, as on the track, and backs off anything it has stuck against. Difficulty
    /// scales its speed as on the track.
    /// </summary>
    public sealed class TagBotDriver
    {
        /// <summary>A runner flees once It is this close as the crow flies.</summary>
        public const float FleeRange = 40f;

        /// <summary>A runner cruises at this share of its top speed.</summary>
        public const float CruiseSpeedFactor = 0.7f;

        /// <summary>
        /// It goes straight for a runner this close and ahead, within <see cref="RamCone"/>, with nothing in the way.
        /// </summary>
        public const float RamRange = 25f;

        /// <summary>
        /// How far either side of straight ahead (radians) a runner can be for It to go straight for it.
        /// </summary>
        public const float RamCone = 0.5f;

        /// <summary>
        /// Half the width of the way a bot needs clear to go straight for a runner: a car's and room to spare, as it
        /// steers round to the runner rather than along the line.
        /// </summary>
        public const float RamHalfWidth = 2.5f;

        /// <summary>
        /// A bot keeps slow enough to be down to <see cref="TightTurnSpeed"/>, braking at <see cref="BrakingShare"/>,
        /// this short of anything straight ahead: slow enough to turn away from it rather than stop.
        /// </summary>
        public const float StopShort = 4f;

        /// <summary>How far ahead a bot looks for anything in its way.</summary>
        public const float LookForWalls = 40f;

        /// <summary>This close to the node it is driving for, a bot is there and drives for the next.</summary>
        public const float ArriveRadius = 5f;

        /// <summary>
        /// A bot steers for the spot this many seconds of driving ahead along its way, within these bounds (m).
        /// </summary>
        public const float LookAheadSeconds = 0.5f;

        public const float MinLookAhead = 5f;
        public const float MaxLookAhead = 12f;

        /// <summary>A bot slows to this for a turn of more than a radian towards where it is going.</summary>
        public const float TightTurnSpeed = 9f;

        /// <summary>How fast (m/s) a bot backs out of a courtyard.</summary>
        public const float BackOutSpeed = 3f;

        /// <summary>How fast (m/s) a bot drives into a courtyard after a car there.</summary>
        public const float CourtyardSpeed = 4f;

        /// <summary>The room a bot wants from its middle to anything either side, driving up a gap.</summary>
        private static readonly float GapRoom = Footprint.Car.HalfWidth + CityLayout.GapClearance;

        /// <summary>
        /// A bot finding its way onto a road heads for whichever end suits it only if it is slower than this, on a road
        /// as wide as a street: turning back takes room. Otherwise it carries on the way it is facing.
        /// </summary>
        public const float TurnBackSpeed = 2f;

        /// <summary>A bot keeps to the speed of a turn until this far past the junction.</summary>
        public const float TurnExit = 8f;

        /// <summary>
        /// Within this of the junction ahead, a bot keeps to the way on it chose there, so it doesn't swing between two
        /// as It moves. A cruising bot chooses once.
        /// </summary>
        public const float CommitDistance = 20f;

        /// <summary>
        /// The radius a bot takes a right-angled turn between streets at; a gentler one it takes wider.
        /// </summary>
        public const float CornerRadius = 9f;

        /// <summary>The share of its brakes a bot plans to slow for a turn with.</summary>
        public const float BrakingShare = 0.5f;

        /// <summary>
        /// Further than this from the road it is driving, a bot finds its way again from the nearest one.
        /// </summary>
        public const float OffRoad = 12f;

        /// <summary>A bot that has wanted to go but stayed under <see cref="StuckSpeed"/> this long is stuck.</summary>
        public const float StuckSeconds = 1.5f;

        public const float StuckSpeed = 1f;

        /// <summary>How long a stuck bot backs off for.</summary>
        public const float ReverseSeconds = 1f;

        /// <summary>The step (radians) a bot checks the ground round a tight turn in.</summary>
        private const float TurnStep = 0.2f;

        private enum Goal
        {
            Cruise,
            Chase,
            Flee,
        }

        private readonly CityLayout _city;
        private readonly CityRoutes _routes;
        private readonly BotSkill _skill;
        private readonly CarTuning _tuning;
        private readonly Random _random;
        private int _from = -1;
        private int _to = -1;

        /// <summary>The ways on <see cref="Choose"/> chooses between, kept to save making a list each frame.</summary>
        private readonly List<int> _ways = new List<int>();

        /// <summary>The way on from <see cref="_to"/>, chosen for it (<see cref="_afterFor"/>).</summary>
        private int _after = -1;

        private int _afterFor = -1;

        /// <summary>The speed of the turn at <see cref="_from"/>, to keep to until clear of it.</summary>
        private float _turnSpeed = float.MaxValue;

        private float _stuckSeconds;
        private float _reverseSeconds;

        public TagBotDriver(CityLayout city, BotSkill skill, CarTuning tuning, int seed)
        {
            _city = city;
            _routes = city.Routes;
            _skill = skill;
            _tuning = tuning;
            _random = new Random(seed);
        }

        /// <summary>The node the bot is driving for, or -1 before it sets off.</summary>
        public int NextNode => _to;

        /// <summary>
        /// Drives as It after the nearest by road of <paramref name="runners"/>, every other car, through the gaps
        /// between buildings too. Reverse Tag's chasers drive this way after It. The car's tuning carries It's speed
        /// edge (<see cref="TagRules.ItSpeedFactor"/>).
        /// </summary>
        public CarInput Chase(CarState state, Vec3 position, float deltaSeconds, IReadOnlyList<Vec3> runners)
        {
            float top = TopSpeed(1f);
            if (!TryNearestByRoad(position, runners, out var quarry))
            {
                return Drive(state, position, deltaSeconds, Goal.Cruise, default, top);
            }

            // Never down a gap into a courtyard, too narrow to come at a car fast.
            float bearing = Angles.WrapSigned(Angles.Heading(quarry - position) - state.Heading);
            if (!OnDeadEnd
                && Vec3.WithinFlat(position, quarry, RamRange)
                && Math.Abs(bearing) < RamCone
                && _city.ClearBetween(position, quarry, RamHalfWidth))
            {
                // Off its way along the map: it finds it again when this ends.
                _to = -1;
                return Steer(state, position, deltaSeconds, quarry, top);
            }

            return Drive(state, position, deltaSeconds, Goal.Chase, quarry, top);
        }

        /// <summary>Drives as a runner, from It at <paramref name="it"/>.</summary>
        public CarInput Flee(CarState state, Vec3 position, float deltaSeconds, Vec3 it) =>
            Vec3.WithinFlat(position, it, FleeRange)
                ? Drive(state, position, deltaSeconds, Goal.Flee, it, TopSpeed(1f))
                : Cruise(state, position, deltaSeconds);

        /// <summary>
        /// Drives as Reverse Tag's It, running from the nearest by road of <paramref name="chasers"/>, every other car,
        /// once it comes within <see cref="FleeRange"/>.
        /// </summary>
        public CarInput KeepAway(CarState state, Vec3 position, float deltaSeconds, IReadOnlyList<Vec3> chasers) =>
            TryNearestByRoad(position, chasers, out var chaser)
                ? Flee(state, position, deltaSeconds, chaser)
                : Cruise(state, position, deltaSeconds);

        /// <summary>Drives as a runner with It nowhere near, or nowhere to be seen.</summary>
        public CarInput Cruise(CarState state, Vec3 position, float deltaSeconds) =>
            Drive(state, position, deltaSeconds, Goal.Cruise, default, TopSpeed(CruiseSpeedFactor));

        private float TopSpeed(float factor) => _tuning.MaxSpeed * _skill.TopSpeedFactor * factor;

        /// <summary>Along the map for <paramref name="goal"/>, slowing for the turn at the node ahead.</summary>
        private CarInput Drive(CarState state, Vec3 position, float deltaSeconds, Goal goal, Vec3 point, float top)
        {
            var nodes = _city.Nodes;
            if (_to < 0 || CityRoutes.Offset(position, nodes[_from], nodes[_to], out _) > OffRoad)
            {
                Join(state, position, goal, point);
            }

            if (_routes.Neighbours(_to).Count == 1)
            {
                if (goal == Goal.Chase && IsRoad(WayDownTo(point), _from, _to))
                {
                    // Down a gap after a car in the courtyard: along it, slowly, until the car is in clear sight.
                    var into = _city.ClearBetween(position, point, GapRoom)
                        ? point
                        : Ahead(position, nodes[_from], nodes[_to], nodes[_to], MinLookAhead);
                    return Steer(state, position, deltaSeconds, into, CourtyardSpeed);
                }

                // Nobody to chase in the courtyard: back out the way it came.
                (_from, _to) = (_to, _from);
                _afterFor = -1;
            }

            float speed = Math.Max(0f, Vec3.Dot(state.Velocity, state.Forward));
            if (Vec3.WithinFlat(position, nodes[_to], ArriveRadius) || Along(position, nodes[_from], nodes[_to]) >= 1f)
            {
                int next = WayOn(position, speed, goal, point);
                _turnSpeed = CornerSpeed(_from, _to, next, top);
                _from = _to;
                _to = next;
            }

            int after = WayOn(position, speed, goal, point);
            float toTurn = Math.Max(0f, (nodes[_to] - position).Flattened.Length - ArriveRadius);
            float corner = CornerSpeed(_from, _to, after, top);
            float allowed = Math.Min(top, MathF.Sqrt(corner * corner + 2f * _tuning.Braking * BrakingShare * toTurn));
            if (Vec3.WithinFlat(position, nodes[_from], ArriveRadius + TurnExit))
            {
                allowed = Math.Min(allowed, _turnSpeed);
            }

            float lookAhead = Math.Max(MinLookAhead, Math.Min(MaxLookAhead, speed * LookAheadSeconds));
            var target = Ahead(position, nodes[_from], nodes[_to], nodes[after], lookAhead);
            return Steer(state, position, deltaSeconds, target, allowed);
        }

        /// <summary>
        /// The spot <paramref name="lookAhead"/> along the road from <paramref name="from"/> to <paramref name="to"/>
        /// past the one nearest <paramref name="position"/>, carrying on round the corner towards
        /// <paramref name="after"/>.
        /// </summary>
        private static Vec3 Ahead(Vec3 position, Vec3 from, Vec3 to, Vec3 after, float lookAhead)
        {
            var road = (to - from).Flattened;
            float length = road.Length;
            float spot = Math.Max(0f, Along(position, from, to)) * length + lookAhead;
            if (spot <= length)
            {
                return from + road * (spot / length);
            }

            var onward = (after - to).Flattened;
            float onwardLength = onward.Length;
            return onwardLength < 1e-3f ? to : to + onward * (Math.Min(spot - length, onwardLength) / onwardLength);
        }

        /// <summary>
        /// How far along the road from <paramref name="from"/> to <paramref name="to"/> the spot nearest
        /// <paramref name="position"/> is, 0 to 1 between them.
        /// </summary>
        private static float Along(Vec3 position, Vec3 from, Vec3 to)
        {
            var road = (to - from).Flattened;
            return Vec3.Dot((position - from).Flattened, road) / Math.Max(1e-4f, road.LengthSquared);
        }

        /// <summary>
        /// Steers for <paramref name="target"/> at up to <paramref name="allowed"/>, backing off when stuck.
        /// </summary>
        private CarInput Steer(CarState state, Vec3 position, float deltaSeconds, Vec3 target, float allowed)
        {
            float turn = Angles.WrapSigned(Angles.Heading(target - position) - state.Heading);
            float steer = Math.Max(-1f, Math.Min(1f, turn / BotDriver.FullLockAngle));
            float speed = Vec3.Dot(state.Velocity, state.Forward);
            if (OnDeadEnd && Math.Abs(turn) > MathF.PI / 2f)
            {
                // Out of a courtyard the way it came in, backing straight down the gap with its tail to the target:
                // backing, the car turns the other way for the same steer.
                _reverseSeconds = 0f;
                _stuckSeconds = 0f;
                float tail = Angles.WrapSigned(turn - MathF.PI);
                float back = Math.Max(-1f, Math.Min(1f, tail / BotDriver.FullLockAngle));
                return new CarInput(-back, -speed < BackOutSpeed ? -1f : 0f);
            }

            if (_reverseSeconds <= 0f
                && Math.Abs(turn) > 1f
                && speed < _tuning.FullSteerSpeed
                && !CanReachForwards(state.Heading, position, target))
            {
                // Too close to something to turn that far going forwards: a three-point turn, backing off first.
                BackOff();
            }

            if (_reverseSeconds > 0f)
            {
                // Backing, the car turns the other way for the same steer.
                _reverseSeconds -= deltaSeconds;
                return new CarInput(-steer, -1f);
            }

            if (Math.Abs(turn) > 1f)
            {
                allowed = Math.Min(allowed, TightTurnSpeed);
            }

            float clear = Math.Max(0f, ClearAhead(position, state.Forward) - StopShort);
            float braking = 2f * _tuning.Braking * BrakingShare;
            allowed = Math.Min(allowed, MathF.Sqrt(TightTurnSpeed * TightTurnSpeed + braking * clear));

            float throttle = speed < allowed ? 1f : speed > allowed + 1f ? -1f : 0f;
            _stuckSeconds = throttle > 0f && speed < StuckSpeed ? _stuckSeconds + deltaSeconds : 0f;
            if (_stuckSeconds > StuckSeconds)
            {
                BackOff();
            }

            return new CarInput(steer, throttle);
        }

        /// <summary>Whether the bot is on a way into a courtyard, which ends there.</summary>
        private bool OnDeadEnd =>
            _to >= 0 && (_routes.Neighbours(_from).Count == 1 || _routes.Neighbours(_to).Count == 1);

        /// <summary>Backs off for <see cref="ReverseSeconds"/>, no longer stuck, to find its way again.</summary>
        private void BackOff()
        {
            _stuckSeconds = 0f;
            _reverseSeconds = ReverseSeconds;
            _to = -1;
        }

        /// <summary>
        /// Whether a car slow enough to turn its tightest (<see cref="CarTuning.FullSteerSpeed"/> or less) can reach
        /// <paramref name="target"/> from <paramref name="position"/>, heading <paramref name="heading"/>, going
        /// forwards: round at full lock until it faces it, then straight to it, its whole width on open ground. A
        /// target inside the circle it turns is out of reach.
        /// </summary>
        private bool CanReachForwards(float heading, Vec3 position, Vec3 target)
        {
            float radius = _tuning.FullSteerSpeed / (_tuning.SteerDegreesPerSecond * MathF.PI / 180f);
            float side = MathF.Sign(Angles.WrapSigned(Angles.Heading(target - position) - heading));
            var centre = position + Right(heading) * (side * radius);
            for (float swept = TurnStep; swept < 2f * MathF.PI; swept += TurnStep)
            {
                float facing = heading + side * swept;
                var right = Right(facing);
                var spot = centre - right * (side * radius);
                var halfWidth = right * Footprint.Car.HalfWidth;
                if (!_city.IsOpen(spot) || !_city.IsOpen(spot - halfWidth) || !_city.IsOpen(spot + halfWidth))
                {
                    return false;
                }

                if (side * Angles.WrapSigned(Angles.Heading(target - spot) - facing) <= 0f)
                {
                    return _city.ClearBetween(spot, target, Footprint.Car.HalfWidth);
                }
            }

            return false;
        }

        private static Vec3 Right(float heading) => new Vec3(MathF.Cos(heading), 0f, -MathF.Sin(heading));

        /// <summary>
        /// Onto the road the bot is driving (<see cref="CityRoutes.RoadAlong"/>), for whichever end suits
        /// <paramref name="goal"/>.
        /// </summary>
        private void Join(CarState state, Vec3 position, Goal goal, Vec3 point)
        {
            int index = _routes.RoadAlong(position, state.Forward, out float along);
            var road = _city.Roads[index];
            float length = _routes.Length(road);
            var nodes = _city.Nodes;
            bool toward = Vec3.Dot(state.Forward, nodes[road.To] - nodes[road.From]) >= 0f;
            bool canTurn = Vec3.Dot(state.Velocity, state.Forward) < TurnBackSpeed
                && road.Width >= CityLayout.StreetWidth;
            if (goal != Goal.Cruise && canTurn)
            {
                if (_routes.NearestRoad(point, out float pointAlong) == index)
                {
                    // On the same road, the way to the other car or away from it is along it, not through an end.
                    toward = goal == Goal.Chase ? pointAlong >= along : pointAlong <= along;
                }
                else if (goal == Goal.Chase)
                {
                    toward = length - along + _routes.ToNode(point, road.To)
                        <= along + _routes.ToNode(point, road.From);
                }
                else
                {
                    toward = _routes.ToNode(point, road.To) >= _routes.ToNode(point, road.From);
                }
            }

            // In a courtyard, out again unless after a car in it.
            if (_routes.IsDeadEnd(index) && !(goal == Goal.Chase && WayDownTo(point) == index))
            {
                toward = _routes.Neighbours(road.From).Count == 1;
            }

            _from = toward ? road.From : road.To;
            _to = toward ? road.To : road.From;
            _afterFor = -1;
            _turnSpeed = float.MaxValue;
        }

        /// <summary>
        /// The way on from the node ahead, <see cref="_to"/>: chosen afresh until the bot is close, then kept.
        /// </summary>
        private int WayOn(Vec3 position, float speed, Goal goal, Vec3 point)
        {
            bool settled = _afterFor == _to
                && (goal == Goal.Cruise || Vec3.WithinFlat(position, _city.Nodes[_to], CommitDistance));
            if (!settled)
            {
                _after = Choose(position, speed, goal, point);
                _afterFor = _to;
            }

            return _after;
        }

        /// <summary>
        /// Where to go on to from <see cref="_to"/>, arriving from <see cref="_from"/> at <paramref name="speed"/>. A
        /// turn the bot is too fast to slow for before it starts turning, <see cref="ArriveRadius"/> short of the node,
        /// is no way on, and too fast for all of them it takes the gentlest, whatever it is after: it comes to a node
        /// that fast after going straight for a runner, or finding its way again, with no turn planned.
        /// </summary>
        private int Choose(Vec3 position, float speed, Goal goal, Vec3 point)
        {
            var neighbours = _routes.Neighbours(_to);
            bool canTurnBack = neighbours.Count == 1;
            int chasedDown = goal == Goal.Chase ? WayDownTo(point) : -1;
            float toTurn = Math.Max(0f, (_city.Nodes[_to] - position).Flattened.Length - ArriveRadius);
            int gentlest = -1;
            float gentlestCorner = -1f;
            _ways.Clear();
            foreach (int next in neighbours)
            {
                if (!canTurnBack && next == _from)
                {
                    continue;
                }

                // Into a courtyard only after a car in it.
                if (_routes.Neighbours(next).Count == 1 && !IsRoad(chasedDown, _to, next))
                {
                    continue;
                }

                float corner = CornerSpeed(_from, _to, next, float.MaxValue);
                if (speed * speed <= corner * corner + 2f * _tuning.Braking * toTurn)
                {
                    _ways.Add(next);
                }

                if (corner > gentlestCorner)
                {
                    gentlestCorner = corner;
                    gentlest = next;
                }
            }

            if (_ways.Count == 0)
            {
                _ways.Add(gentlest);
            }

            if (goal == Goal.Cruise)
            {
                return _ways[_random.Next(_ways.Count)];
            }

            // Neither turns back at a junction, which would take more room than a street has at speed: a chaser goes
            // round the block instead.
            var pointRoad = _city.Roads[_routes.NearestRoad(point, out float pointAlong)];
            int best = -1;
            float bestScore = float.MinValue;
            foreach (int next in _ways)
            {
                float score;
                if (pointRoad.From == _to && pointRoad.To == next || pointRoad.From == next && pointRoad.To == _to)
                {
                    // The other car is on this way out, as far along it as this: a chaser reaches it that soon, and a
                    // runner would meet It on it.
                    float fromJunction = pointRoad.From == _to ? pointAlong : _routes.Length(pointRoad) - pointAlong;
                    score = goal == Goal.Chase ? -fromJunction : -(_routes.Length(pointRoad) - fromJunction);
                }
                else
                {
                    score = goal == Goal.Chase
                        ? -(_routes.Between(_to, next) + _routes.ToNode(point, next))
                        : _routes.ToNode(point, next);
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    best = next;
                }
            }

            return best;
        }

        /// <summary>
        /// The speed to take the turn at node <paramref name="at"/> from node <paramref name="from"/> on to node
        /// <paramref name="next"/>: slower the sharper it is, and slower again where either road is narrower than a
        /// street. The radius shrinks with the square of the narrowing, since a narrow road leaves less room both to
        /// swing wide on the way in and to straighten up on the way out.
        /// </summary>
        private float CornerSpeed(int from, int at, int next, float top)
        {
            var nodes = _city.Nodes;
            var into = (nodes[at] - nodes[from]).Flattened;
            var outOf = (nodes[next] - nodes[at]).Flattened;
            if (into.LengthSquared < 1e-4f || outOf.LengthSquared < 1e-4f)
            {
                return top;
            }

            float angle = MathF.Acos(Math.Max(-1f, Math.Min(1f, Vec3.Dot(into.Normalized, outOf.Normalized))));
            if (angle < 0.3f)
            {
                return top;
            }

            float narrowest = Math.Min(_routes.Width(from, at), _routes.Width(at, next));
            float narrowing = Math.Min(1f, narrowest / CityLayout.StreetWidth);
            float radius = CornerRadius * (MathF.PI / 2f) / angle * narrowing * narrowing;
            return Math.Min(top, MathF.Sqrt(_skill.CornerAcceleration * radius));
        }

        /// <summary>
        /// The way into a gap, by road index, a bot can take to reach a car at <paramref name="point"/> off the
        /// streets: the one nearest it, if the car is in clear sight from its end with room to drive up to it.
        /// Otherwise -1, as for a car in a gap too narrow or too crowded for a way in, or in a courtyard with none.
        /// </summary>
        private int WayDownTo(Vec3 point)
        {
            if (!_routes.OnALot(point))
            {
                return -1;
            }

            int index = _routes.NearestRoad(point, out _);
            if (!_routes.IsDeadEnd(index))
            {
                return -1;
            }

            var road = _city.Roads[index];
            int end = _routes.Neighbours(road.From).Count == 1 ? road.From : road.To;
            return _city.ClearBetween(_city.Nodes[end], point, GapRoom) ? index : -1;
        }

        /// <summary>
        /// Whether road <paramref name="index"/> joins nodes <paramref name="a"/> and <paramref name="b"/>.
        /// </summary>
        private bool IsRoad(int index, int a, int b)
        {
            if (index < 0)
            {
                return false;
            }

            var road = _city.Roads[index];
            return (road.From == a && road.To == b) || (road.From == b && road.To == a);
        }

        /// <summary>
        /// The nearest by road of <paramref name="runners"/>, and of those, one a bot can drive up to before one on a
        /// lot off any way into a gap, such as in a courtyard with no gap wide enough for a bot.
        /// </summary>
        private bool TryNearestByRoad(Vec3 position, IReadOnlyList<Vec3> runners, out Vec3 nearest)
        {
            nearest = default;
            float best = float.MaxValue;
            bool bestReachable = false;
            if (runners == null)
            {
                return false;
            }

            foreach (var runner in runners)
            {
                bool reachable = !_routes.OnALot(runner) || WayDownTo(runner) >= 0;
                float apart = _routes.Apart(position, runner);
                if (reachable != bestReachable ? reachable : apart < best)
                {
                    best = apart;
                    bestReachable = reachable;
                    nearest = runner;
                }
            }

            return best < float.MaxValue;
        }

        /// <summary>
        /// How far a car can go straight on from <paramref name="position"/> before it meets anything, up to
        /// <see cref="LookForWalls"/>.
        /// </summary>
        private float ClearAhead(Vec3 position, Vec3 forward)
        {
            var step = forward.Flattened.Normalized;
            for (float distance = 1f; distance < LookForWalls; distance += 1f)
            {
                if (!_city.IsOpen(position + step * distance))
                {
                    return distance - 1f;
                }
            }

            return LookForWalls;
        }
    }
}
