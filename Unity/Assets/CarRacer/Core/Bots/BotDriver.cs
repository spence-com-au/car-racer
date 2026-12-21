using System;
using System.Collections.Generic;
using CarRacer.Core.Driving;
using CarRacer.Core.Numerics;
using CarRacer.Core.Track;

namespace CarRacer.Core.Bots
{
    /// <summary>
    /// The host's choice of bot difficulty in the lobby (design doc §9). The values travel in network messages and are
    /// saved on the host, so a new one goes on the end; <see cref="Session.LobbySettings.BotDifficulties"/> puts them in
    /// order.
    /// </summary>
    public enum BotDifficulty : byte
    {
        Easy = 0,
        Normal = 1,
        Hard = 2,
        VeryEasy = 3,
    }

    /// <summary>What difficulty changes about a bot (design doc §9): top speed, how hard it corners, how far it wanders off its line, and how quickly it uses items.</summary>
    public sealed class BotSkill
    {
        /// <summary>The share of the car's top speed the bot drives at on straights.</summary>
        public float TopSpeedFactor;

        /// <summary>The sideways acceleration (m/s²) the bot is willing to corner at; it slows down to keep under it.</summary>
        public float CornerAcceleration;

        /// <summary>How far (m) the bot drifts either side of the centre line as it drives.</summary>
        public float Wander;

        /// <summary>How long the bot holds an item before it will use it.</summary>
        public float ItemDelaySeconds;

        public static BotSkill For(BotDifficulty difficulty)
        {
            switch (difficulty)
            {
                case BotDifficulty.VeryEasy:
                    return new BotSkill { TopSpeedFactor = 0.6f, CornerAcceleration = 7f, Wander = 2.5f, ItemDelaySeconds = 5f };
                case BotDifficulty.Easy:
                    return new BotSkill { TopSpeedFactor = 0.82f, CornerAcceleration = 10f, Wander = 2f, ItemDelaySeconds = 2.5f };
                case BotDifficulty.Hard:
                    return new BotSkill { TopSpeedFactor = 1f, CornerAcceleration = 16f, Wander = 0.5f, ItemDelaySeconds = 0.4f };
                default:
                    return new BotSkill { TopSpeedFactor = 0.92f, CornerAcceleration = 13f, Wander = 1.2f, ItemDelaySeconds = 1.2f };
            }
        }
    }

    /// <summary>
    /// A bot's driving (design doc §9): it chases a point on the track a speed-dependent distance
    /// ahead, wandering a little either side of the centre line; slows down for the bends coming
    /// up so it corners within its skill; and swerves into a rival close in front of it to ram.
    /// When it <see cref="WantsPit"/> it turns into the pit lane on its way past and queues behind any car ahead of it
    /// there (design doc §13).
    /// It produces the same <see cref="CarInput"/> a player's controls do, so a bot's car is driven
    /// by the same model and physics as everyone else's.
    /// </summary>
    public sealed class BotDriver
    {
        /// <summary>A rival this close, and roughly in front, gets rammed.</summary>
        public const float RamRange = 10f;

        /// <summary>How far either side of straight ahead (radians) a rival can be and still be rammed.</summary>
        public const float RamCone = 0.6f;

        /// <summary>The steering angle (radians) to the target that means full lock.</summary>
        public const float FullLockAngle = 0.5f;

        /// <summary>How many seconds of driving ahead the bot looks to judge the next bend.</summary>
        public const float BrakeLookSeconds = 1.2f;

        /// <summary>Stay at least this far from the edge of the road when wandering.</summary>
        public const float EdgeMargin = 2f;

        /// <summary>
        /// A bot that wants to pit heads for the entry from this far before it and slows to the lane's limit, then
        /// turns in unless it is already halfway through the mouth.
        /// </summary>
        public const float PitApproach = 40f;

        /// <summary>
        /// How far ahead a pitting bot aims: near enough that it follows the lane round the mouths' walls rather than
        /// cutting across them.
        /// </summary>
        public const float PitLookahead = 5f;

        /// <summary>
        /// How close behind another car in the pit lane a pitting bot stops, middle to middle: a car's length and a
        /// little more, so it never runs into the car ahead, and one queued behind a car in the service box is in the
        /// box too (<see cref="PitLane.BoxStop"/>).
        /// </summary>
        public const float QueueGap = 4.5f;

        /// <summary>How hard (m/s²) a pitting bot plans to brake for a car ahead of it in the lane.</summary>
        public const float QueueBraking = 8f;

        /// <summary>
        /// The least a bot lets its speed run over the speed it wants before braking: more than a physics step's
        /// braking takes off, so braking for a stop never takes it backwards, and it coasts the last 10 cm or so.
        /// </summary>
        private const float StoppedSlack = 1f;

        private readonly TrackSpline _spline;
        private readonly PitLane _pits;
        private readonly BotSkill _skill;
        private readonly CarTuning _tuning;
        private readonly float _wanderPhase;
        private float _trackDistance;
        private bool _hasTrackDistance;
        private float _clock;

        /// <param name="seed">Varies the bot's wander, so bots don't all drive the same line.</param>
        /// <param name="pits">The track's pit lane, if it has one.</param>
        public BotDriver(TrackSpline spline, BotSkill skill, CarTuning tuning, int seed, PitLane pits = null)
        {
            _spline = spline;
            _pits = pits;
            _skill = skill;
            _tuning = tuning;
            _wanderPhase = (seed * 2.399963f) % (2f * MathF.PI);
        }

        /// <summary>How far round the lap the bot last was, in metres.</summary>
        public float TrackDistance => _trackDistance;

        /// <summary>How sharp the track is just ahead of the bot (radians per metre); low means a straight.</summary>
        public float CurvatureAhead { get; private set; }

        /// <summary>Whether the bot wants to stop at the pits as it comes past them; its owner decides.</summary>
        public bool WantsPit { get; set; }

        /// <summary>The bot is in the pit lane, or heading for its entry.</summary>
        public bool Pitting { get; private set; }

        /// <summary>Forgets where the bot was on the track, after it is put back on the grid or respawns.</summary>
        public void Reset()
        {
            _hasTrackDistance = false;
        }

        /// <summary>
        /// The controls for one physics step. <paramref name="rivals"/> are the other cars'
        /// positions, for ramming and for queuing in the pit lane.
        /// </summary>
        public CarInput Drive(CarState state, Vec3 position, float deltaSeconds, IReadOnlyList<Vec3> rivals)
        {
            _clock += deltaSeconds;
            _trackDistance = _hasTrackDistance ? _spline.FindNearestDistance(position, _trackDistance) : _spline.FindNearestDistance(position);
            _hasTrackDistance = true;

            Pitting = _pits != null && (_pits.Locate(position).InLane || (WantsPit && NearingPitEntry()));
            float speed = Vec3.Dot(state.Velocity, state.Forward);
            float lookahead = Pitting ? PitLookahead : 6f + Math.Max(0f, speed) * 0.45f;
            var ahead = _spline.SampleAtDistance(_trackDistance + lookahead);
            float maxWander = Math.Max(0f, ahead.Width / 2f - EdgeMargin);
            float wander = Math.Min(_skill.Wander, maxWander) * MathF.Sin(_wanderPhase + _clock * 0.35f);
            var target = ahead.Position + ahead.Right * wander;
            if (Pitting)
            {
                target = _pits.Line(ahead, EdgeMargin);
            }
            else if (TryFindRamTarget(state, position, rivals, out var rival))
            {
                target = rival;
            }

            float turn = Angles.WrapSigned(Angles.Heading(target - position) - state.Heading);
            float steer = Math.Max(-1f, Math.Min(1f, turn / FullLockAngle));

            CurvatureAhead = MeasureCurvature(speed);
            float targetSpeed = TargetSpeed(CurvatureAhead);
            if (Pitting)
            {
                targetSpeed = Math.Min(Math.Min(PitLane.SpeedLimit, targetSpeed), QueueSpeed(rivals));
            }

            // It brakes once 2 m/s over the speed it wants, or less as it slows to a stop behind a car.
            float slack = Math.Min(2f, Math.Max(StoppedSlack, targetSpeed / 4f));
            float throttle = speed < targetSpeed ? 1f : speed > targetSpeed + slack ? -1f : 0f;
            return new CarInput(steer, throttle);
        }

        /// <summary>
        /// Whether the bot is on its way to the pit lane's entry and can still turn in, or has already turned in and is
        /// on its way through the mouth.
        /// </summary>
        private bool NearingPitEntry()
        {
            float along = _pits.Along(_trackDistance);
            float turnIn = Pitting ? PitLane.MouthLength : PitLane.MouthLength / 2f;
            return along <= turnIn || along >= _spline.Length - PitApproach;
        }

        /// <summary>
        /// The fastest a pitting bot can go and still stop <see cref="QueueGap"/> behind the nearest of
        /// <paramref name="rivals"/> ahead of it in the pit lane; no limit with none there.
        /// </summary>
        private float QueueSpeed(IReadOnlyList<Vec3> rivals)
        {
            if (rivals == null)
            {
                return float.PositiveInfinity;
            }

            // Measured past the lane's entry, which a bot still on its way to it is short of.
            float along = _pits.Along(_trackDistance);
            if (along > _pits.Length)
            {
                along -= _spline.Length;
            }

            float gap = float.PositiveInfinity;
            for (int i = 0; i < rivals.Count; i++)
            {
                var spot = _pits.Locate(rivals[i]);
                if (spot.InLane && spot.Along > along)
                {
                    gap = Math.Min(gap, spot.Along - along);
                }
            }

            return MathF.Sqrt(2f * QueueBraking * Math.Max(0f, gap - QueueGap));
        }

        /// <summary>The track's curvature over the distance the bot needs to brake in, in radians per metre.</summary>
        private float MeasureCurvature(float speed)
        {
            var here = _spline.SampleAtDistance(_trackDistance);
            float span = 10f + Math.Max(0f, speed) * BrakeLookSeconds;
            var there = _spline.SampleAtDistance(_trackDistance + span);
            return Math.Abs(Angles.WrapSigned(Angles.Heading(there.Forward) - Angles.Heading(here.Forward))) / span;
        }

        /// <summary>The speed the bot wants now: its share of top speed, or slower for the bend coming up.</summary>
        private float TargetSpeed(float curvature)
        {
            float straight = _tuning.MaxSpeed * _skill.TopSpeedFactor;
            if (curvature < 1e-4f)
            {
                return straight;
            }

            // Cornering at speed v round curvature k needs v²k of sideways acceleration.
            float corner = MathF.Sqrt(_skill.CornerAcceleration / curvature);
            return Math.Min(straight, corner);
        }

        private static bool TryFindRamTarget(CarState state, Vec3 position, IReadOnlyList<Vec3> rivals, out Vec3 target)
        {
            target = default;
            float best = RamRange * RamRange;
            bool found = false;
            if (rivals == null)
            {
                return false;
            }

            for (int i = 0; i < rivals.Count; i++)
            {
                var rival = rivals[i];
                var offset = (rival - position).Flattened;
                float distance = offset.LengthSquared;
                if (distance < best && distance > 1e-4f && Math.Abs(Angles.WrapSigned(Angles.Heading(offset) - state.Heading)) <= RamCone)
                {
                    best = distance;
                    target = rival;
                    found = true;
                }
            }

            return found;
        }
    }
}
