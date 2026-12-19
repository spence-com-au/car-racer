using System;
using System.Collections.Generic;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Track
{
    /// <summary>A point on the track centre line with its local frame.</summary>
    public struct TrackSample
    {
        /// <summary>Distance along the centre line from the start/finish line, in metres.</summary>
        public float Distance;

        /// <summary>
        /// The middle of the road's surface: on the curve through the track's points, but raised where the road is
        /// banked, if it must be, so its low edge stays above the ground.
        /// </summary>
        public Vec3 Position;

        /// <summary>Unit racing direction.</summary>
        public Vec3 Forward;

        /// <summary>Unit vector across the road towards the right edge (includes banking).</summary>
        public Vec3 Right;

        /// <summary>Unit road-surface normal (includes banking).</summary>
        public Vec3 Up;

        public float Width;
    }

    /// <summary>
    /// Closed Catmull-Rom spline through a track's control points, re-parameterised by arc length so callers work in
    /// metres along the track. The ground is at height 0, and a road whose points are on or above it never dips into
    /// it: its height between two points never goes past either, and a banked road is raised to keep its low edge out
    /// of it.
    /// </summary>
    public sealed class TrackSpline
    {
        private const int SamplesPerSegment = 32;

        private const float RadiansPerDegree = MathF.PI / 180f;

        private readonly TrackPoint[] _points;
        private readonly Vec3[] _tangents;
        private readonly float[] _tableT;
        private readonly float[] _tableDistance;
        private readonly Vec3[] _tablePosition;

        public TrackSpline(TrackDefinition definition)
        {
            var problems = definition.Validate();
            if (problems.Count > 0)
            {
                throw new ArgumentException($"Invalid track '{definition.Id}': {string.Join(" ", problems)}");
            }

            _points = definition.Points;
            _tangents = CatmullRomTangents(_points);
            int count = _points.Length * SamplesPerSegment;
            _tableT = new float[count + 1];
            _tableDistance = new float[count + 1];
            _tablePosition = new Vec3[count + 1];

            Vec3 previous = Evaluate(0f).Position;
            _tablePosition[0] = previous;
            float total = 0f;
            for (int i = 1; i <= count; i++)
            {
                float t = (float)i / SamplesPerSegment;
                Vec3 p = Evaluate(t).Position;
                total += Vec3.Distance(previous, p);
                _tableT[i] = t;
                _tableDistance[i] = total;
                _tablePosition[i] = p;
                previous = p;
            }

            Length = total;
        }

        /// <summary>Lap length in metres along the centre line.</summary>
        public float Length { get; }

        public float WrapDistance(float distance)
        {
            float d = distance % Length;
            return d < 0f ? d + Length : d;
        }

        /// <summary>How far apart two distances along the lap are, the shorter way round.</summary>
        public float Gap(float a, float b)
        {
            float gap = WrapDistance(a - b);
            return Math.Min(gap, Length - gap);
        }

        public TrackSample SampleAtDistance(float distance)
        {
            float d = WrapDistance(distance);
            var road = Evaluate(DistanceToT(d));
            Vec3 forward = road.Tangent.Normalized;

            // Banking turns the road about its direction of travel, lowering its right edge.
            Vec3 flatRight = Vec3.Cross(Vec3.Up, forward).Normalized;
            Vec3 level = Vec3.Cross(forward, flatRight);
            Vec3 right = (flatRight * MathF.Cos(road.Bank) - level * MathF.Sin(road.Bank)).Normalized;
            Vec3 up = Vec3.Cross(forward, right).Normalized;

            return new TrackSample
            {
                Distance = d,
                Position = road.Position,
                Forward = forward,
                Right = right,
                Up = up,
                Width = road.Width,
            };
        }

        /// <summary>
        /// Distance along the track of the centre-line point nearest to <paramref name="position"/>,
        /// measured in 3D so a car under a bridge matches the road it is on, not the one overhead.
        /// Pass the car's previous distance as <paramref name="hintDistance"/> to search only
        /// nearby, which is faster.
        /// </summary>
        public float FindNearestDistance(Vec3 position, float? hintDistance = null, float searchWindow = 40f)
        {
            int count = _tableDistance.Length - 1;
            int best = 0;
            float bestSq = float.MaxValue;

            if (hintDistance.HasValue && searchWindow * 2f < Length)
            {
                int center = IndexAtDistance(WrapDistance(hintDistance.Value));
                int span = (int)MathF.Ceiling(searchWindow / Length * count) + 1;
                for (int k = -span; k <= span; k++)
                {
                    int i = ((center + k) % count + count) % count;
                    Consider(i);
                }
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    Consider(i);
                }
            }

            // Refine on the segments either side of the best table entry.
            float bestDistance = _tableDistance[best];
            int prev = (best - 1 + count) % count;
            int next = (best + 1) % count;
            foreach (var (a, b) in new[] { (prev, best), (best, next) })
            {
                Vec3 pa = _tablePosition[a];
                Vec3 pb = _tablePosition[b];
                Vec3 seg = pb - pa;
                float segLenSq = seg.LengthSquared;
                if (segLenSq < 1e-8f)
                {
                    continue;
                }

                float u = Math.Clamp(Vec3.Dot(position - pa, seg) / segLenSq, 0f, 1f);
                Vec3 p = pa + seg * u;
                float sq = (position - p).LengthSquared;
                if (sq < bestSq)
                {
                    bestSq = sq;
                    float da = _tableDistance[a];
                    float db = b == 0 ? Length : _tableDistance[b];
                    bestDistance = da + (db - da) * u;
                }
            }

            return WrapDistance(bestDistance);

            void Consider(int i)
            {
                float sq = (position - _tablePosition[i]).LengthSquared;
                if (sq < bestSq)
                {
                    bestSq = sq;
                    best = i;
                }
            }
        }

        /// <summary>Evenly spaced samples around the lap (the last one stops short of wrapping to the first).</summary>
        public List<TrackSample> SampleEvenly(float spacing)
        {
            int count = Math.Max(8, (int)MathF.Ceiling(Length / spacing));
            var samples = new List<TrackSample>(count);
            for (int i = 0; i < count; i++)
            {
                samples.Add(SampleAtDistance(Length * i / count));
            }

            return samples;
        }

        private int IndexAtDistance(float d)
        {
            int index = Array.BinarySearch(_tableDistance, d);
            if (index < 0)
            {
                index = ~index - 1;
            }

            return Math.Max(0, Math.Min(index, _tableDistance.Length - 2));
        }

        private float DistanceToT(float d)
        {
            int i = IndexAtDistance(d);
            float d0 = _tableDistance[i];
            float d1 = _tableDistance[i + 1];
            float u = d1 > d0 ? (d - d0) / (d1 - d0) : 0f;
            return _tableT[i] + (_tableT[i + 1] - _tableT[i]) * u;
        }

        /// <summary>
        /// Each control point's Catmull-Rom tangent, half the way from the point before it to the one after.
        /// </summary>
        private static Vec3[] CatmullRomTangents(TrackPoint[] points)
        {
            int n = points.Length;
            var tangents = new Vec3[n];
            for (int i = 0; i < n; i++)
            {
                tangents[i] = (points[(i + 1) % n].Position - points[(i - 1 + n) % n].Position) / 2f;
            }

            return tangents;
        }

        /// <summary>
        /// The middle of the road's surface at <paramref name="t"/>, and its tangent, width and bank in radians. Where
        /// the road is banked its middle is raised, if it must be, to <see cref="Drop"/> above the ground, so its low
        /// edge never dips below it.
        /// </summary>
        private (Vec3 Position, Vec3 Tangent, float Width, float Bank) Evaluate(float t)
        {
            Vec3 position = EvaluatePosition(t);
            Vec3 tangent = EvaluateTangent(t);
            var width = InterpolateScalar(t, p => p.Width);
            var bank = InterpolateScalar(t, p => p.BankDegrees * RadiansPerDegree);
            var drop = Drop(t, width, bank);
            if (drop.Value > position.Y)
            {
                position.Y = drop.Value;
                tangent.Y = drop.Rate;
            }

            return (position, tangent, width.Value, bank.Value);
        }

        /// <summary>
        /// How far a banked road's low edge is below its middle, and how fast that changes with <paramref name="t"/>.
        /// Between two points banked opposite ways it eases from one's to the other's instead, so where the bank turns
        /// over the road isn't dropped to the ground and straight back up.
        /// </summary>
        private (float Value, float Rate) Drop(float t, (float Value, float Rate) width, (float Value, float Rate) bank)
        {
            GetSegment(t, out int i, out int j, out _);
            if (_points[i].BankDegrees * _points[j].BankDegrees < 0f)
            {
                return InterpolateScalar(t, p => p.Width / 2f * MathF.Abs(MathF.Sin(p.BankDegrees * RadiansPerDegree)));
            }

            float sin = MathF.Abs(MathF.Sin(bank.Value));
            float sinRate = MathF.Sign(bank.Value) * MathF.Cos(bank.Value) * bank.Rate;
            return (width.Value / 2f * sin, (width.Rate * sin + width.Value * sinRate) / 2f);
        }

        private Vec3 EvaluatePosition(float t)
        {
            GetSegment(t, out int i, out int j, out float u);
            SegmentTangents(i, j, out var leaving, out var arriving);
            float u2 = u * u;
            float u3 = u2 * u;
            return _points[i].Position * (2f * u3 - 3f * u2 + 1f) + leaving * (u3 - 2f * u2 + u)
                + _points[j].Position * (3f * u2 - 2f * u3) + arriving * (u3 - u2);
        }

        private Vec3 EvaluateTangent(float t)
        {
            GetSegment(t, out int i, out int j, out float u);
            SegmentTangents(i, j, out var leaving, out var arriving);
            float u2 = u * u;
            return (_points[j].Position - _points[i].Position) * (6f * u - 6f * u2)
                + leaving * (3f * u2 - 4f * u + 1f) + arriving * (3f * u2 - 2f * u);
        }

        /// <summary>
        /// The curve's tangents leaving point <paramref name="i"/> and arriving at the next, <paramref name="j"/>:
        /// their Catmull-Rom ones, but rising the way the segment does and by no more than three times as much
        /// (Fritsch and Carlson's condition for a monotone cubic), so its height never goes past either point's. A
        /// segment between points at the same height is level, even where the road climbs either side of it.
        /// </summary>
        private void SegmentTangents(int i, int j, out Vec3 leaving, out Vec3 arriving)
        {
            float rise = _points[j].Position.Y - _points[i].Position.Y;
            float low = Math.Min(0f, 3f * rise);
            float high = Math.Max(0f, 3f * rise);
            leaving = _tangents[i];
            arriving = _tangents[j];
            leaving.Y = Math.Clamp(leaving.Y, low, high);
            arriving.Y = Math.Clamp(arriving.Y, low, high);
        }

        /// <summary>
        /// Smoothstep between the two control points of the current segment (no Catmull-Rom overshoot), and how fast
        /// it changes with <paramref name="t"/>.
        /// </summary>
        private (float Value, float Rate) InterpolateScalar(float t, Func<TrackPoint, float> selector)
        {
            GetSegment(t, out int i, out int j, out float u);
            float change = selector(_points[j]) - selector(_points[i]);
            return (selector(_points[i]) + change * u * u * (3f - 2f * u), change * 6f * u * (1f - u));
        }

        /// <summary>The control points <paramref name="t"/> lies between, and how far it is from the first.</summary>
        private void GetSegment(float t, out int i, out int j, out float u)
        {
            int n = _points.Length;
            float wrapped = t % n;
            if (wrapped < 0f)
            {
                wrapped += n;
            }

            i = Math.Min((int)MathF.Floor(wrapped), n - 1);
            u = wrapped - i;
            j = (i + 1) % n;
        }
    }
}
