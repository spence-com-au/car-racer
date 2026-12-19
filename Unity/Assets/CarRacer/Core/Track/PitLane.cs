using System;
using System.Collections.Generic;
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
    }

    /// <summary>
    /// A track's pit lane (design doc §13): a lane beside the road around the start line, which leaves the road
    /// through a mouth in its wall, runs behind the wall (the pit wall) past the service box, and comes back through
    /// another mouth. Every track has one, built from its definition's <see cref="TrackDefinition.PitEntry"/>,
    /// <see cref="TrackDefinition.PitExit"/> and <see cref="TrackDefinition.PitSide"/>; the mouths are walled off
    /// while the pits are closed.
    /// </summary>
    public sealed class PitLane
    {
        public const float Width = 6f;

        /// <summary>
        /// How far along the road each mouth runs, as the lane opens out from the road's edge to its width.
        /// </summary>
        public const float MouthLength = 12f;

        /// <summary>How long the service box is, halfway along the lane.</summary>
        public const float BoxLength = 10f;

        /// <summary>A lane needs room for both mouths and the box between them.</summary>
        public const float MinLength = 2f * MouthLength + BoxLength;

        /// <summary>The lane's speed limit in m/s (about 43 km/h), which every car in it is held to.</summary>
        public const float SpeedLimit = 12f;

        /// <summary>
        /// The lane never dips below this height, so the scene's grass (just under it) never covers it, even where the
        /// road's edge beside it does.
        /// </summary>
        public const float Floor = 0f;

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

        /// <summary>How far apart along the lane <see cref="Locate"/> looks for the road beside a car.</summary>
        private const float LocateStep = 1f;

        private readonly TrackSpline _spline;
        private readonly List<TrackSample> _road = new List<TrackSample>();

        private PitLane(TrackSpline spline, float entry, float exit, int side)
        {
            _spline = spline;
            Entry = entry;
            Exit = exit;
            Side = side;
            for (float along = 0f; along <= Length; along += LocateStep)
            {
                _road.Add(spline.SampleAtDistance(entry + along));
            }
        }

        /// <summary>
        /// Where the lane leaves the road, in metres along the lap from the start line (negative before it).
        /// </summary>
        public float Entry { get; }

        /// <summary>Where the lane rejoins the road, further along the lap than <see cref="Entry"/>.</summary>
        public float Exit { get; }

        /// <summary>Which side of the road the lane runs on: 1 for the right, -1 for the left.</summary>
        public int Side { get; }

        public float Length => Exit - Entry;

        /// <summary>Where the service box starts, in metres along the lane from its entry.</summary>
        public float BoxStart => (Length - BoxLength) / 2f;

        /// <summary>The pit lane <paramref name="layout"/>'s definition asks for, or null if it has none.</summary>
        public static PitLane Place(TrackLayout layout)
        {
            var definition = layout.Definition;
            return definition.PitExit > definition.PitEntry
                ? new PitLane(layout.Spline, definition.PitEntry, definition.PitExit, definition.PitSide)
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
        /// Where the lane's surface meets the road at <paramref name="road"/>: at the road's edge on the lane's side,
        /// but no lower than <see cref="Floor"/>. The lane is level across from there.
        /// </summary>
        public Vec3 Edge(TrackSample road)
        {
            var edge = road.Position + road.Right * (Side * road.Width / 2f);
            return new Vec3(edge.X, Math.Max(edge.Y, Floor), edge.Z);
        }

        /// <summary>Flat and across the road, from the road towards the lane, at <paramref name="road"/>.</summary>
        public Vec3 Across(TrackSample road) => road.Right.Flattened.Normalized * Side;

        /// <summary>
        /// Whether a car whose sphere is centred at <paramref name="position"/> is in the lane or its box.
        /// </summary>
        public PitSpot Locate(Vec3 position)
        {
            int nearest = 0;
            float best = float.MaxValue;
            for (int i = 0; i < _road.Count; i++)
            {
                float distance = (position - _road[i].Position).Flattened.LengthSquared;
                if (distance < best)
                {
                    best = distance;
                    nearest = i;
                }
            }

            var road = _road[nearest];
            var offset = position - road.Position;
            float along = nearest * LocateStep + Vec3.Dot(offset, road.Forward.Flattened.Normalized);
            float past = Vec3.Dot(offset, Across(road)) - road.Width / 2f;
            float above = offset.Y;
            bool inLane = along >= 0f && along <= Length
                && past >= EdgeClear && past <= WidthAt(Entry + along) + EdgeClear
                && above >= -BelowReach && above <= AboveReach;
            return new PitSpot
            {
                InLane = inLane,
                InBox = inLane && along >= BoxStart && along <= BoxStart + BoxLength,
            };
        }

        /// <summary>The road beside the lane, <paramref name="along"/> metres past its entry.</summary>
        public TrackSample Road(float along) => _spline.SampleAtDistance(Entry + along);

        /// <summary>
        /// How far past the entry <paramref name="distance"/> along the lap is, wrapping round the lap.
        /// </summary>
        public float Along(float distance) => _spline.WrapDistance(distance - Entry);
    }
}
