using System;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Track
{
    /// <summary>Where a car is, as far as a track's pit lane is concerned.</summary>
    public struct PitSpot
    {
        /// <summary>The car is in the lane: between its mouths, and past the road's edge on the lane's side.</summary>
        public bool InLane;

        /// <summary>The car is in the lane alongside the service box.</summary>
        public bool InBox;

        /// <summary>
        /// The car's middle is past the road's edge between the mouths: it is in the lane, or so nearly in it that the
        /// mouths' walls would shut it in with the lane if the pits closed.
        /// </summary>
        public bool PastEdge;

        /// <summary>
        /// How far past the lane's entry the car is, in metres along the lap; past the lane's length once it is beyond
        /// the exit.
        /// </summary>
        public float Along;
    }

    /// <summary>
    /// A track's pit lane (design doc §13): a lane on the road's right around the start line, which leaves the road
    /// through a mouth in its wall, runs behind the wall (the pit wall) past the service box and comes back through
    /// another mouth. Every track has one, built from its definition's <see cref="TrackDefinition.PitEntry"/> and
    /// <see cref="TrackDefinition.PitExit"/>; the mouths are walled off while the pits are closed.
    /// </summary>
    public sealed class PitLane
    {
        public const float Width = 6f;

        /// <summary>
        /// How far along the road each mouth runs, as the lane opens out from the road's edge to its width: far enough
        /// that its wall is never more than about 17° off the road's line, so a player can turn in and out of the lane
        /// without steering hard.
        /// </summary>
        public const float MouthLength = 30f;

        /// <summary>How long the service box is, halfway along the lane.</summary>
        public const float BoxLength = 10f;

        /// <summary>
        /// How far into the service box a car must be before the crew stop it, unless it has stopped already: halfway,
        /// so one brought to a stop from the lane's limit still leaves room behind it in the box for another.
        /// </summary>
        public const float BoxStop = BoxLength / 2f;

        /// <summary>A lane needs room for both mouths and the box between them.</summary>
        public const float MinLength = 2f * MouthLength + BoxLength;

        /// <summary>The lane's speed limit in m/s (about 43 km/h), which every car in it is held to.</summary>
        public const float SpeedLimit = 12f;

        /// <summary>
        /// A car is in the lane once its centre is this far past the road's edge, so its whole sphere is; one brushing
        /// past a mouth isn't.
        /// </summary>
        public const float EdgeClear = 0.6f;

        /// <summary>
        /// A car this far below or above the lane is on other road (under or over a bridge), not in it.
        /// </summary>
        private const float BelowReach = 2f;

        private const float AboveReach = 5f;

        private readonly TrackSpline _spline;

        private PitLane(TrackSpline spline, float entry, float exit)
        {
            _spline = spline;
            Entry = entry;
            Exit = exit;
        }

        /// <summary>
        /// Where the lane leaves the road, in metres along the lap from the start line (negative before it).
        /// </summary>
        public float Entry { get; }

        /// <summary>Where the lane rejoins the road, further along the lap than <see cref="Entry"/>.</summary>
        public float Exit { get; }

        public float Length => Exit - Entry;

        /// <summary>Where the service box starts, in metres along the lane from its entry.</summary>
        public float BoxStart => (Length - BoxLength) / 2f;

        /// <summary>The pit lane <paramref name="layout"/>'s definition asks for, or null if it has none.</summary>
        public static PitLane Place(TrackLayout layout)
        {
            var definition = layout.Definition;
            return definition.PitExit > definition.PitEntry
                ? new PitLane(layout.Spline, definition.PitEntry, definition.PitExit)
                : null;
        }

        /// <summary>
        /// How far open the lane is at <paramref name="distance"/> along the lap, from 0 (no lane: outside it, or at
        /// either end) to 1 (its full width, along the pit wall), easing in and out over each mouth.
        /// </summary>
        public float Open(float distance)
        {
            float along = Along(distance);
            if (along > Length)
            {
                return 0f;
            }

            float t = Math.Min(1f, Math.Min(along, Length - along) / MouthLength);
            return t * t * (3f - 2f * t);
        }

        /// <summary>How wide the lane is at <paramref name="distance"/> along the lap.</summary>
        public float WidthAt(float distance) => Width * Open(distance);

        /// <summary>
        /// Whether <paramref name="distance"/> along the lap is in a mouth, where the road's wall opens.
        /// </summary>
        public bool InMouth(float distance) => Along(distance) <= Length && Open(distance) < 1f;

        /// <summary>The middle of the lane's surface at <paramref name="distance"/> along the lap.</summary>
        public Vec3 CentreAt(float distance)
        {
            var road = _spline.SampleAtDistance(distance);
            return Edge(road) + Across(road) * (WidthAt(distance) / 2f);
        }

        /// <summary>
        /// Where the lane's surface meets the road at <paramref name="road"/>: at the road's right edge. The lane is
        /// level across from there.
        /// </summary>
        public Vec3 Edge(TrackSample road) => road.Position + road.Right * (road.Width / 2f);

        /// <summary>Flat and across the road, from the road towards the lane, at <paramref name="road"/>.</summary>
        public Vec3 Across(TrackSample road) => road.Right.Flattened.Normalized;

        /// <summary>
        /// The line through the lane beside <paramref name="road"/>: the lane's middle where it is open, and
        /// <paramref name="margin"/> inside the road's edge where it isn't, easing between the two over the mouths.
        /// </summary>
        public Vec3 Line(TrackSample road, float margin)
        {
            float open = Open(road.Distance);
            return Edge(road) + Across(road) * (open * Width / 2f - (1f - open) * margin);
        }

        /// <summary>
        /// Whether a car whose sphere is centred at <paramref name="position"/> is in the lane or its box.
        /// </summary>
        public PitSpot Locate(Vec3 position)
        {
            float distance = Nearest(position);
            var road = _spline.SampleAtDistance(distance);
            var offset = position - road.Position;
            float along = Along(distance);
            float past = Vec3.Dot(position - Edge(road), Across(road));
            float above = offset.Y;
            bool pastEdge = along <= Length
                && past > 0f && past <= WidthAt(distance) + EdgeClear
                && above >= -BelowReach && above <= AboveReach;
            bool inLane = pastEdge && past >= EdgeClear;
            return new PitSpot
            {
                InLane = inLane,
                InBox = inLane && along >= BoxStart && along <= BoxStart + BoxLength,
                PastEdge = pastEdge,
                Along = along,
            };
        }

        /// <summary>
        /// Where to put a car whose sphere is centred at <paramref name="position"/> to get it out of the lane, as when
        /// the pits close round it: on the road's surface beside it, halfway from the road's middle to its edge on the
        /// lane's side, facing along the lap.
        /// </summary>
        public TrackSample WayOut(Vec3 position)
        {
            var road = _spline.SampleAtDistance(Nearest(position));
            road.Position += road.Right * (road.Width / 4f);
            return road;
        }

        /// <summary>The road beside the lane, <paramref name="along"/> metres past its entry.</summary>
        public TrackSample Road(float along) => _spline.SampleAtDistance(Entry + along);

        /// <summary>
        /// How far past the entry <paramref name="distance"/> along the lap is, wrapping round the lap.
        /// </summary>
        public float Along(float distance) => _spline.WrapDistance(distance - Entry);

        /// <summary>
        /// How far along the lap the road nearest <paramref name="position"/> is. It searches only the lane and a
        /// mouth's length either side, so a car elsewhere on the lap matches a point past the lane's ends, which is out
        /// of it.
        /// </summary>
        private float Nearest(Vec3 position) =>
            _spline.FindNearestDistance(position, Entry + Length / 2f, Length / 2f + MouthLength);
    }
}
