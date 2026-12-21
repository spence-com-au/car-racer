using System;
using System.Collections.Generic;
using CarRacer.Core.Arena;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Bots
{
    /// <summary>
    /// The shortest ways round a city of Tag's by road (design doc §7.0), over its map (<see cref="CityLayout.Nodes"/>
    /// and <see cref="CityLayout.Roads"/>), for its bots to chase and flee by. A point off the map counts as on the
    /// road nearest it, at the spot on that road nearest it, but a point in the streets never on a way into a gap.
    /// </summary>
    public sealed class CityRoutes
    {
        private readonly CityLayout _city;
        private readonly float[,] _distances;
        private readonly float[,] _widths;
        private readonly List<int>[] _links;
        private readonly bool[] _deadEnds;

        public CityRoutes(CityLayout city)
        {
            _city = city;
            var nodes = city.Nodes;
            int count = nodes.Count;
            _distances = new float[count, count];
            _widths = new float[count, count];
            _links = new List<int>[count];
            for (int a = 0; a < count; a++)
            {
                _links[a] = new List<int>();
                for (int b = 0; b < count; b++)
                {
                    _distances[a, b] = a == b ? 0f : float.PositiveInfinity;
                }
            }

            foreach (var road in city.Roads)
            {
                float length = Length(road);
                _distances[road.From, road.To] = _distances[road.To, road.From] = length;
                _widths[road.From, road.To] = _widths[road.To, road.From] = road.Width;
                _links[road.From].Add(road.To);
                _links[road.To].Add(road.From);
            }

            _deadEnds = new bool[city.Roads.Count];
            for (int i = 0; i < _deadEnds.Length; i++)
            {
                var road = city.Roads[i];
                _deadEnds[i] = _links[road.From].Count == 1 || _links[road.To].Count == 1;
            }

            // Floyd–Warshall: few enough nodes to work out every pair once.
            for (int via = 0; via < count; via++)
            {
                for (int a = 0; a < count; a++)
                {
                    for (int b = 0; b < count; b++)
                    {
                        float through = _distances[a, via] + _distances[via, b];
                        if (through < _distances[a, b])
                        {
                            _distances[a, b] = through;
                        }
                    }
                }
            }
        }

        /// <summary>The nodes a road joins <paramref name="node"/> to.</summary>
        public IReadOnlyList<int> Neighbours(int node) => _links[node];

        /// <summary>
        /// The width of the road between neighbouring nodes <paramref name="a"/> and <paramref name="b"/>.
        /// </summary>
        public float Width(int a, int b) => _widths[a, b];

        /// <summary>How far node <paramref name="to"/> is from node <paramref name="from"/> by road.</summary>
        public float Between(int from, int to) => _distances[from, to];

        /// <summary>
        /// Whether road <paramref name="index"/> is a way into a gap, ending at a node no other road meets.
        /// </summary>
        public bool IsDeadEnd(int index) => _deadEnds[index];

        /// <summary>
        /// Whether <paramref name="point"/> is off the streets, on one of <see cref="CityLayout.Buildings"/>.
        /// </summary>
        public bool OnALot(Vec3 point)
        {
            foreach (var lot in _city.Buildings)
            {
                if (lot.Contains(point))
                {
                    return true;
                }
            }

            return false;
        }

        public float Length(CityRoad road) => (_city.Nodes[road.To] - _city.Nodes[road.From]).Flattened.Length;

        /// <summary>
        /// The road nearest <paramref name="point"/>, by index, and how far along it from its From node the spot
        /// nearest the point is. A way into a gap crosses half the street it opens onto, so a point in the streets is
        /// never on one: only a car that has turned in off the street is in the gap.
        /// </summary>
        public int NearestRoad(Vec3 point, out float along)
        {
            int nearest = 0;
            float best = float.MaxValue;
            along = 0f;
            bool onALot = OnALot(point);
            for (int i = 0; i < _city.Roads.Count; i++)
            {
                if (_deadEnds[i] && !onALot)
                {
                    continue;
                }

                float off = Offset(i, point, out float t);
                if (off < best)
                {
                    best = off;
                    nearest = i;
                    along = t;
                }
            }

            return nearest;
        }

        /// <summary>
        /// The road a car at <paramref name="point"/> heading along <paramref name="forward"/> is driving: of those it
        /// is on, within half the road's width of it, or a street's and its pavement, the one most nearly along its
        /// heading, either way. A road narrower than a street ends in the middle of the street it opens onto, so a car
        /// past either end of one is in that street, not on it: where a street passes an alley's mouth, or a car
        /// crosses one towards it, the car is on the street. A road the car is past the end of, heading on away from
        /// it, it has left; if it is on none, or has left every one, it is on the nearest.
        /// </summary>
        public int RoadAlong(Vec3 point, Vec3 forward, out float along)
        {
            int best = NearestRoad(point, out along);
            var heading = forward.Flattened.Normalized;
            float bestAlignment = -1f;
            float bestOffset = float.MaxValue;
            for (int i = 0; i < _city.Roads.Count; i++)
            {
                var road = _city.Roads[i];
                float offset = Offset(i, point, out float t);
                bool street = road.Width >= CityLayout.StreetWidth;
                bool pastAnEnd = t <= 0f || t >= Length(road);
                if (offset > road.Width / 2f + (street ? CityLayout.PavementWidth : 0f) || (pastAnEnd && !street))
                {
                    continue;
                }

                var direction = (_city.Nodes[road.To] - _city.Nodes[road.From]).Flattened.Normalized;
                float onward = Vec3.Dot(heading, direction);
                if ((t <= 0f && onward < 0f) || (t >= Length(road) && onward > 0f))
                {
                    continue;
                }

                // Two stretches of one street, meeting at a node, lie the same way: the car is on the nearer.
                float alignment = Math.Abs(onward);
                bool sameWay = Math.Abs(alignment - bestAlignment) < 1e-3f;
                if (sameWay ? offset < bestOffset : alignment > bestAlignment)
                {
                    bestAlignment = alignment;
                    bestOffset = offset;
                    best = i;
                    along = t;
                }
            }

            return best;
        }

        /// <summary>
        /// How far <paramref name="point"/> is from road <paramref name="index"/>, and how far along it from its From
        /// node.
        /// </summary>
        private float Offset(int index, Vec3 point, out float along)
        {
            var road = _city.Roads[index];
            return Offset(point, _city.Nodes[road.From], _city.Nodes[road.To], out along);
        }

        /// <summary>
        /// How far <paramref name="point"/> is from the road from <paramref name="from"/> to <paramref name="to"/>, and
        /// how far along it from <paramref name="from"/> the spot on it nearest the point is.
        /// </summary>
        public static float Offset(Vec3 point, Vec3 from, Vec3 to, out float along)
        {
            var line = (to - from).Flattened;
            float length = Math.Max(1e-4f, line.Length);
            var offset = (point - from).Flattened;
            along = Math.Max(0f, Math.Min(length, Vec3.Dot(offset, line / length)));
            return (offset - line * (along / length)).Length;
        }

        /// <summary>
        /// How far <paramref name="node"/> is from <paramref name="point"/> by road: to an end of the point's road,
        /// then on.
        /// </summary>
        public float ToNode(Vec3 point, int node)
        {
            var road = _city.Roads[NearestRoad(point, out float along)];
            return Math.Min(along + _distances[road.From, node], Length(road) - along + _distances[road.To, node]);
        }

        /// <summary>
        /// How far apart <paramref name="a"/> and <paramref name="b"/> are by road: along it if they are on the same
        /// one, else from <paramref name="a"/> to an end of its road, by road to an end of <paramref name="b"/>'s and
        /// along that.
        /// </summary>
        public float Apart(Vec3 a, Vec3 b)
        {
            int roadA = NearestRoad(a, out float alongA);
            int roadB = NearestRoad(b, out float alongB);
            if (roadA == roadB)
            {
                return Math.Abs(alongA - alongB);
            }

            var first = _city.Roads[roadA];
            var second = _city.Roads[roadB];
            float toFirstsFrom = alongA;
            float toFirstsTo = Length(first) - alongA;
            float fromSecondsFrom = alongB;
            float fromSecondsTo = Length(second) - alongB;
            return Math.Min(
                Math.Min(
                    toFirstsFrom + _distances[first.From, second.From] + fromSecondsFrom,
                    toFirstsFrom + _distances[first.From, second.To] + fromSecondsTo),
                Math.Min(
                    toFirstsTo + _distances[first.To, second.From] + fromSecondsFrom,
                    toFirstsTo + _distances[first.To, second.To] + fromSecondsTo));
        }
    }
}
