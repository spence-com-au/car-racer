using System;
using System.Collections.Generic;
using CarRacer.Core.Arena;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Bots
{
    /// <summary>
    /// The shortest ways round Tag's city by road (design doc §7.0), over its map (<see cref="CityLayout.Nodes"/> and
    /// <see cref="CityLayout.Roads"/>), for its bots to chase and flee by. A point off the map counts as on the road
    /// nearest it, at the spot on that road nearest it.
    /// </summary>
    public static class CityRoutes
    {
        private static readonly float[,] Distances;
        private static readonly float[,] Widths;
        private static readonly List<int>[] Links;

        static CityRoutes()
        {
            var nodes = CityLayout.Nodes;
            int count = nodes.Count;
            Distances = new float[count, count];
            Widths = new float[count, count];
            Links = new List<int>[count];
            for (int a = 0; a < count; a++)
            {
                Links[a] = new List<int>();
                for (int b = 0; b < count; b++)
                {
                    Distances[a, b] = a == b ? 0f : float.PositiveInfinity;
                }
            }

            foreach (var road in CityLayout.Roads)
            {
                float length = Length(road);
                Distances[road.From, road.To] = Distances[road.To, road.From] = length;
                Widths[road.From, road.To] = Widths[road.To, road.From] = road.Width;
                Links[road.From].Add(road.To);
                Links[road.To].Add(road.From);
            }

            // Floyd–Warshall: few enough nodes to work out every pair once.
            for (int via = 0; via < count; via++)
            {
                for (int a = 0; a < count; a++)
                {
                    for (int b = 0; b < count; b++)
                    {
                        float through = Distances[a, via] + Distances[via, b];
                        if (through < Distances[a, b])
                        {
                            Distances[a, b] = through;
                        }
                    }
                }
            }
        }

        /// <summary>The nodes a road joins <paramref name="node"/> to.</summary>
        public static IReadOnlyList<int> Neighbours(int node) => Links[node];

        /// <summary>
        /// The width of the road between neighbouring nodes <paramref name="a"/> and <paramref name="b"/>.
        /// </summary>
        public static float Width(int a, int b) => Widths[a, b];

        /// <summary>How far node <paramref name="to"/> is from node <paramref name="from"/> by road.</summary>
        public static float Between(int from, int to) => Distances[from, to];

        public static float Length(CityRoad road) =>
            (CityLayout.Nodes[road.To] - CityLayout.Nodes[road.From]).Flattened.Length;

        /// <summary>Roads up to this much further from a car than the nearest count as alongside it too.</summary>
        public const float AlongsideSlack = 4f;

        /// <summary>
        /// The road nearest <paramref name="point"/>, by index, and how far along it from its From node the spot
        /// nearest the point is.
        /// </summary>
        public static int NearestRoad(Vec3 point, out float along)
        {
            int nearest = 0;
            float best = float.MaxValue;
            along = 0f;
            for (int i = 0; i < CityLayout.Roads.Count; i++)
            {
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
        /// The road a car at <paramref name="point"/> heading along <paramref name="forward"/> is driving: of those
        /// within <see cref="AlongsideSlack"/> of the nearest, the one most nearly along its heading, either way. Where
        /// a street passes an alley's mouth, that is the street.
        /// </summary>
        public static int RoadAlong(Vec3 point, Vec3 forward, out float along)
        {
            float nearest = Offset(NearestRoad(point, out along), point, out _);
            var heading = forward.Flattened.Normalized;
            int best = -1;
            float bestAlignment = -1f;
            float bestOffset = float.MaxValue;
            for (int i = 0; i < CityLayout.Roads.Count; i++)
            {
                float offset = Offset(i, point, out float t);
                if (offset > nearest + AlongsideSlack)
                {
                    continue;
                }

                var road = CityLayout.Roads[i];
                var direction = (CityLayout.Nodes[road.To] - CityLayout.Nodes[road.From]).Flattened.Normalized;
                float alignment = Math.Abs(Vec3.Dot(heading, direction));

                // Two stretches of one street, meeting at a node, lie the same way: the car is on the nearer.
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
        private static float Offset(int index, Vec3 point, out float along)
        {
            var road = CityLayout.Roads[index];
            return Offset(point, CityLayout.Nodes[road.From], CityLayout.Nodes[road.To], out along);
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
        public static float ToNode(Vec3 point, int node)
        {
            var road = CityLayout.Roads[NearestRoad(point, out float along)];
            return Math.Min(along + Distances[road.From, node], Length(road) - along + Distances[road.To, node]);
        }

        /// <summary>
        /// How far apart <paramref name="a"/> and <paramref name="b"/> are by road: along it if they are on the same
        /// one, else from <paramref name="a"/> to an end of its road, by road to an end of <paramref name="b"/>'s and
        /// along that.
        /// </summary>
        public static float Apart(Vec3 a, Vec3 b)
        {
            int roadA = NearestRoad(a, out float alongA);
            int roadB = NearestRoad(b, out float alongB);
            if (roadA == roadB)
            {
                return Math.Abs(alongA - alongB);
            }

            var first = CityLayout.Roads[roadA];
            var second = CityLayout.Roads[roadB];
            float toFirstsFrom = alongA;
            float toFirstsTo = Length(first) - alongA;
            float fromSecondsFrom = alongB;
            float fromSecondsTo = Length(second) - alongB;
            return Math.Min(
                Math.Min(
                    toFirstsFrom + Distances[first.From, second.From] + fromSecondsFrom,
                    toFirstsFrom + Distances[first.From, second.To] + fromSecondsTo),
                Math.Min(
                    toFirstsTo + Distances[first.To, second.From] + fromSecondsFrom,
                    toFirstsTo + Distances[first.To, second.To] + fromSecondsTo));
        }
    }
}
