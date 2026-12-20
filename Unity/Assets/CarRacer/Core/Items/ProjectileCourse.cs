using System;
using System.Linq;
using CarRacer.Core.Arena;
using CarRacer.Core.Numerics;
using CarRacer.Core.Track;

namespace CarRacer.Core.Items
{
    /// <summary>Where a projectile is on a <see cref="ProjectileCourse"/>.</summary>
    public struct Footing
    {
        /// <summary>Where it was, or the nearest point back inside the walls if it was past them.</summary>
        public Vec3 Position;

        /// <summary>The height of the ground under <see cref="Position"/>.</summary>
        public float GroundY;

        /// <summary>The level normal into the course of the wall it was moved back off, or zero if it wasn't.</summary>
        public Vec3 Wall;
    }

    /// <summary>
    /// The ground Missiles, Seekers and Bombs fly over in an event and the walls that keep them on it (design doc §8):
    /// a track's road between its walls, leaving out the pit lane, or the Battle bowl's floor. On a track a Missile or
    /// Seeker follows the road to its target rather than cut across to it.
    /// </summary>
    public sealed class ProjectileCourse
    {
        /// <summary>On a track, a Missile or Seeker steers for the middle of the road this far on along it.</summary>
        public const float Lookahead = 12f;

        /// <summary>Once its target is this close along the road, it steers straight for it.</summary>
        public const float DirectReach = 20f;

        private static readonly Lazy<ProjectileCourse[]> Roads =
            new Lazy<ProjectileCourse[]>(() => TrackCatalog.Layouts.Select(layout => Road(layout.Spline)).ToArray());

        private static readonly ProjectileCourse Bowl = Arena(ArenaLayout.BattleCentre, BattleRules.BowlRadius);

        private readonly TrackSpline _road;
        private readonly Vec3 _centre;
        private readonly float _radius;

        private ProjectileCourse(TrackSpline road, Vec3 centre, float radius)
        {
            _road = road;
            _centre = centre;
            _radius = radius;
        }

        /// <summary>A track's road, between its walls.</summary>
        public static ProjectileCourse Road(TrackSpline road) => new ProjectileCourse(road, default, 0f);

        /// <summary>A round floor at <paramref name="centre"/>'s height, walled at <paramref name="radius"/>.</summary>
        public static ProjectileCourse Arena(Vec3 centre, float radius) => new ProjectileCourse(null, centre, radius);

        /// <summary>
        /// The course of a <paramref name="mode"/> event on track <paramref name="trackIndex"/> of
        /// <see cref="TrackCatalog"/>: its road in a race, the bowl in Battle, and none in the arenas without items.
        /// </summary>
        public static ProjectileCourse For(GameMode mode, int trackIndex) =>
            mode == GameMode.Race ? Roads.Value[TrackCatalog.Clamp(trackIndex)]
            : mode == GameMode.Battle ? Bowl
            : null;

        /// <summary>
        /// Where a projectile at <paramref name="position"/> is: moved level back inside the walls if it is less than
        /// <paramref name="margin"/> inside them, and the ground under it.
        /// </summary>
        public Footing Keep(Vec3 position, float margin) =>
            _road != null ? KeepOnRoad(position, margin) : KeepInArena(position, margin);

        /// <summary>
        /// The point a Missile or Seeker at <paramref name="position"/> flying along <paramref name="heading"/> should
        /// steer for, to reach <paramref name="target"/> if it has one, or null to fly straight on. On a track it
        /// follows the road the shorter way round to its target, or on the way it is flying without one, until the
        /// target is within <see cref="DirectReach"/> along it.
        /// </summary>
        public Vec3? Aim(Vec3 position, Vec3 heading, bool hasTarget, Vec3 target)
        {
            if (_road == null)
            {
                return hasTarget ? target : (Vec3?)null;
            }

            float from = _road.FindNearestDistance(position);
            float way;
            if (hasTarget)
            {
                float ahead = _road.WrapDistance(_road.FindNearestDistance(target) - from);
                if (ahead > _road.Length / 2f)
                {
                    ahead -= _road.Length;
                }

                if (Math.Abs(ahead) <= DirectReach)
                {
                    return target;
                }

                way = Math.Sign(ahead);
            }
            else
            {
                way = Vec3.Dot(heading, _road.SampleAtDistance(from).Forward) < 0f ? -1f : 1f;
            }

            return _road.SampleAtDistance(from + way * Lookahead).Position;
        }

        private Footing KeepOnRoad(Vec3 position, float margin)
        {
            var road = _road.SampleAtDistance(_road.FindNearestDistance(position));

            // Level across the road, and how much it rises along that, where it is banked.
            var flatRight = road.Right.Flattened;
            float levelWidth = flatRight.Length;
            var across = flatRight / levelWidth;
            float lateral = Vec3.Dot(position - road.Position, across);
            float limit = road.Width / 2f * levelWidth - margin;
            var footing = new Footing { Position = position };
            if (Math.Abs(lateral) > limit)
            {
                float side = Math.Sign(lateral);
                footing.Position = position - across * (lateral - side * limit);
                footing.Wall = across * -side;
                lateral = side * limit;
            }

            footing.GroundY = road.Position.Y + lateral * road.Right.Y / levelWidth;
            return footing;
        }

        private Footing KeepInArena(Vec3 position, float margin)
        {
            var footing = new Footing { Position = position, GroundY = _centre.Y };
            var outward = (position - _centre).Flattened;
            float limit = _radius - margin;
            if (outward.LengthSquared > limit * limit)
            {
                outward = outward.Normalized;
                var inside = _centre + outward * limit;
                footing.Position = new Vec3(inside.X, position.Y, inside.Z);
                footing.Wall = -outward;
            }

            return footing;
        }
    }
}
