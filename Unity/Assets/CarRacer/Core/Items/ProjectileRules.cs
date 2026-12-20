using System;
using CarRacer.Core.Net;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Items
{
    /// <summary>A Missile, Seeker or Bomb in flight. Only the host simulates them; other phones draw the positions it sends.</summary>
    public struct Projectile
    {
        public ushort EffectId;
        public byte OwnerId;
        public ItemKind Kind;
        public Vec3 Position;
        public Vec3 Velocity;

        /// <summary>The player a Missile or Seeker chases, or <see cref="ProjectileRules.NoTarget"/>.</summary>
        public byte TargetId;

        /// <summary>
        /// The height a Bomb bounces at and a Missile or Seeker flies at: its launch height, or on a
        /// <see cref="ProjectileCourse"/> <see cref="ProjectileRules.RideHeight"/> above the ground under it.
        /// </summary>
        public float GroundY;

        public long LaunchedAtMs;
        public long ExpiresAtMs;
    }

    /// <summary>How Missiles, Seekers and Bombs fly and hit (design doc §8).</summary>
    public static class ProjectileRules
    {
        public const byte NoTarget = byte.MaxValue;

        public const float MissileSpeed = 40f;
        public const float MissileTurnDegreesPerSecond = 220f;
        public const long MissileLifetimeMs = 5000;

        /// <summary>A Missile starts this far ahead of the car that fired it.</summary>
        public const float MissileLaunchAhead = 2.5f;

        /// <summary>A Missile's push along its flight, plus the usual pop.</summary>
        public const float MissilePush = 10f;

        /// <summary>
        /// A Seeker hunts the leader: faster and nimbler than a Missile and longer-lived, so it can
        /// come from the back of the pack, catching a leader half a lap ahead along the longest track's
        /// road. It flies past every other car and blows up on reaching its target, catching anyone
        /// close to the leader too.
        /// </summary>
        public const float SeekerSpeed = 55f;
        public const float SeekerTurnDegreesPerSecond = 360f;
        public const long SeekerLifetimeMs = 14000;
        public const float SeekerBlastRadius = 5f;
        public const float SeekerPush = 12f;

        /// <summary>A Missile or Seeker: a projectile that steers towards a target.</summary>
        public static bool IsHoming(ItemKind kind) => kind == ItemKind.Missile || kind == ItemKind.Seeker;

        /// <summary>A Bomb is thrown this fast forwards (on top of the car's own speed) and upwards.</summary>
        public const float BombThrowSpeed = 14f;
        public const float BombThrowUp = 9f;
        public const float Gravity = 25f;

        /// <summary>
        /// The share of a Bomb's speed into the ground or a wall kept when it bounces off it, and of its rolling speed
        /// when it bounces on the ground.
        /// </summary>
        public const float BombBounce = 0.5f;
        public const float BombRoll = 0.8f;

        public const long BombFuseMs = 2500;

        /// <summary>A Bomb ignores the car that threw it for this long, so it doesn't go off in their face.</summary>
        public const long BombSafeMs = 500;

        public const float BombBlastRadius = 6f;
        public const float BombPush = 12f;

        /// <summary>A projectile meets a car when their centres come this close.</summary>
        public const float HitRadius = 1.6f;

        /// <summary>On a course, a projectile rides this high over the ground, as high as a car's middle.</summary>
        public const float RideHeight = 0.6f;

        /// <summary>On a course, a projectile keeps this far inside the walls.</summary>
        public const float Radius = 0.4f;

        /// <summary>A projectile moves at most this far at a time, so it meets every wall in its way.</summary>
        private const float MaxMove = 1f;

        public static Projectile LaunchMissile(ItemUsedMessage used, byte targetId, long nowMs) =>
            LaunchHoming(ItemKind.Missile, used, targetId, nowMs);

        public static Projectile LaunchSeeker(ItemUsedMessage used, byte targetId, long nowMs) =>
            LaunchHoming(ItemKind.Seeker, used, targetId, nowMs);

        private static Projectile LaunchHoming(ItemKind kind, ItemUsedMessage used, byte targetId, long nowMs)
        {
            var (speed, _, lifetimeMs) = HomingStats(kind);
            var forward = Angles.Forward(used.HeadingRadians);
            return new Projectile
            {
                EffectId = used.EffectId,
                OwnerId = used.PlayerId,
                Kind = kind,
                Position = used.Position + forward * MissileLaunchAhead,
                Velocity = forward * speed,
                TargetId = targetId,
                GroundY = used.Position.Y,
                LaunchedAtMs = nowMs,
                ExpiresAtMs = nowMs + lifetimeMs,
            };
        }

        private static (float Speed, float TurnDegreesPerSecond, long LifetimeMs) HomingStats(ItemKind kind) =>
            kind == ItemKind.Seeker
                ? (SeekerSpeed, SeekerTurnDegreesPerSecond, SeekerLifetimeMs)
                : (MissileSpeed, MissileTurnDegreesPerSecond, MissileLifetimeMs);

        public static Projectile LaunchBomb(ItemUsedMessage used, long nowMs)
        {
            var forward = Angles.Forward(used.HeadingRadians);
            return new Projectile
            {
                EffectId = used.EffectId,
                OwnerId = used.PlayerId,
                Kind = ItemKind.Bomb,
                Position = used.Position,
                Velocity = used.Velocity.Flattened + forward * BombThrowSpeed + Vec3.Up * BombThrowUp,
                TargetId = NoTarget,
                GroundY = used.Position.Y,
                LaunchedAtMs = nowMs,
                ExpiresAtMs = nowMs + BombFuseMs,
            };
        }

        /// <summary>
        /// Moves a projectile on by <paramref name="deltaSeconds"/>. A Missile or Seeker turns towards its target (no
        /// faster than its turn rate) and skims at its height; a Bomb falls and bounces. On a
        /// <paramref name="course"/> they ride over its ground and stay within its walls, a Missile or Seeker sliding
        /// along a wall it meets and steering along the road for its target, and a Bomb bouncing off it. Without one,
        /// they fly over open ground at their launch height.
        /// </summary>
        public static Projectile Step(
            Projectile p, float deltaSeconds, bool hasTarget, Vec3 targetPosition, ProjectileCourse course = null)
        {
            int moves = Math.Max(1, (int)MathF.Ceiling(p.Velocity.Length * deltaSeconds / MaxMove));
            float dt = deltaSeconds / moves;
            for (int i = 0; i < moves; i++)
            {
                p = IsHoming(p.Kind) ? Fly(p, dt, hasTarget, targetPosition, course) : Lob(p, dt, course);
            }

            return p;
        }

        private static Projectile Fly(Projectile p, float dt, bool hasTarget, Vec3 target, ProjectileCourse course)
        {
            var (speed, turnRate, _) = HomingStats(p.Kind);
            var direction = p.Velocity.Flattened.Normalized;
            var aim = course != null ? course.Aim(p.Position, direction, hasTarget, target)
                : hasTarget ? target : (Vec3?)null;
            var toAim = aim.HasValue ? (aim.Value - p.Position).Flattened : Vec3.Zero;
            if (toAim.LengthSquared > 1e-4f)
            {
                float turn = Angles.WrapSigned(Angles.Heading(toAim) - Angles.Heading(direction));
                float maxTurn = turnRate * (MathF.PI / 180f) * dt;
                direction = Vec3.RotateAroundUp(direction, Math.Max(-maxTurn, Math.Min(maxTurn, turn)));
            }

            p.Velocity = direction * speed;
            p.Position = new Vec3(p.Position.X, p.GroundY, p.Position.Z) + p.Velocity * dt;
            if (course == null)
            {
                return p;
            }

            var footing = course.Keep(p.Position, Radius);
            p.GroundY = footing.GroundY + RideHeight;
            p.Position = new Vec3(footing.Position.X, p.GroundY, footing.Position.Z);

            // It slides along a wall it meets, at full speed.
            float into = Vec3.Dot(p.Velocity, footing.Wall);
            var along = (p.Velocity - footing.Wall * into).Normalized;
            if (into < 0f && along != Vec3.Zero)
            {
                p.Velocity = along * speed;
            }

            return p;
        }

        private static Projectile Lob(Projectile p, float dt, ProjectileCourse course)
        {
            var velocity = p.Velocity - Vec3.Up * (Gravity * dt);
            var position = p.Position + velocity * dt;
            if (course != null)
            {
                var footing = course.Keep(position, Radius);
                position = new Vec3(footing.Position.X, position.Y, footing.Position.Z);
                p.GroundY = footing.GroundY + RideHeight;

                // It bounces off a wall as off the ground.
                float into = Vec3.Dot(velocity, footing.Wall);
                if (into < 0f)
                {
                    velocity -= footing.Wall * ((1f + BombBounce) * into);
                }
            }

            if (position.Y < p.GroundY)
            {
                position.Y = p.GroundY;
                velocity = new Vec3(velocity.X * BombRoll, -velocity.Y * BombBounce, velocity.Z * BombRoll);
            }

            p.Position = position;
            p.Velocity = velocity;
            return p;
        }

        /// <summary>A Missile's push on the car it hits: along its flight, plus the pop.</summary>
        public static Vec3 MissileImpulse(Projectile missile) =>
            missile.Velocity.Flattened.Normalized * MissilePush + Vec3.Up * ItemEffects.HitPop;

        /// <summary>A Bomb blast's push on a car at <paramref name="target"/>: straight away from the blast, plus the pop.</summary>
        public static Vec3 BlastImpulse(Vec3 blast, Vec3 target) => Blast(blast, target, BombPush);

        /// <summary>A Seeker blast's push on a car at <paramref name="target"/>: away from the blast, plus the pop.</summary>
        public static Vec3 SeekerImpulse(Vec3 blast, Vec3 target) => Blast(blast, target, SeekerPush);

        private static Vec3 Blast(Vec3 blast, Vec3 target, float push)
        {
            var away = (target - blast).Flattened;
            var direction = away.LengthSquared > 1e-4f ? away.Normalized : Vec3.Forward;
            return direction * push + Vec3.Up * ItemEffects.HitPop;
        }
    }
}
