using System;
using System.Collections.Generic;
using CarRacer.Core.Driving;
using CarRacer.Core.Net;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Physics
{
    [Serializable]
    public sealed class PredictionSettings
    {
        /// <summary>Never extrapolate further than this past the last state (covers packet loss without wild overshoot).</summary>
        public float MaxExtrapolationMs = 250f;

        /// <summary>Time constant for blending away correction error after a new state arrives.</summary>
        public float SmoothingSeconds = 0.08f;

        /// <summary>Errors larger than this snap immediately (respawn, teleport) instead of sliding.</summary>
        public float SnapDistance = 5f;

        /// <summary>
        /// How long to go on showing a push this phone gave the car while no state shows it: by then a bump's fallback
        /// has been there and back too, so its phone felt no bump.
        /// </summary>
        public float MaxPushMs = 250f;

        /// <summary>How fast a bump's turn dies away, as <see cref="CarTuning.KnockYawDecay"/> takes it away.</summary>
        public float KnockYawDecay = new CarTuning().KnockYawDecay;
    }

    /// <summary>
    /// Shows a remote car where it most likely is <em>now</em> (extrapolated from its last state by velocity × age, and
    /// turned on by the bump still turning it), rather than interpolating in the past. Being close to the truth matters
    /// more than smoothness here, because local collisions are resolved against this position. When a new state
    /// corrects the prediction, the error is blended out over <see cref="PredictionSettings.SmoothingSeconds"/>. A car
    /// this phone's car bumps or leans on takes its share here at once (<see cref="Push"/>), rather than once its own
    /// phone's state shows it.
    /// </summary>
    public sealed class RemoteCarPredictor
    {
        private readonly PredictionSettings _settings;

        /// <summary>The pushes this phone gave the car that no state shows yet, oldest first.</summary>
        private readonly List<PendingPush> _pushes = new List<PendingPush>();
        private CarStateMessage _latest;
        private long _latestReceivedMs;
        private Vec3 _errorOffset;

        /// <summary>
        /// What <see cref="CarStateMessage.Pushes"/> was when this phone bumped the car, while a bump is pending.
        /// </summary>
        private byte _pushesBefore;

        public RemoteCarPredictor(PredictionSettings settings = null)
        {
            _settings = settings ?? new PredictionSettings();
        }

        public bool HasState => _latest != null;
        public CarStateMessage Latest => _latest;

        /// <summary>
        /// Accepts a state whose numbers, and whose furthest extrapolation, are all finite if it's newer than the
        /// current one (sequence numbers wrap safely), or if it comes from a different driver.
        /// <paramref name="oneWayLatencyMs"/> is the current estimate, typically RTT / 2.
        /// </summary>
        public bool OnState(CarStateMessage state, long receivedAtMs, float oneWayLatencyMs)
        {
            // The state comes from another phone. A NaN or infinity would be drawn, stick in the error offset,
            // freezing the car on screen, and reach this car's physics through bumps. A huge but finite state can
            // overflow once extrapolated, so the furthest prediction must be finite too.
            Vec3 furthest = state.Position + state.Velocity * (_settings.MaxExtrapolationMs / 1000f);
            if (!state.Position.IsFinite || !state.Velocity.IsFinite || !furthest.IsFinite
                || !float.IsFinite(state.HeadingRadians) || !float.IsFinite(state.KnockYawRate))
            {
                return false;
            }

            // A bot taking over a player's car, or handing it back (design doc §12), sends from its
            // own sequence counter, so the old driver's sequence says nothing about the new one's.
            bool sameDriver = _latest != null
                && (state.Flags & CarStateFlags.BotControlled) == (_latest.Flags & CarStateFlags.BotControlled);
            if (sameDriver && unchecked((int)(state.Sequence - _latest.Sequence)) <= 0)
            {
                return false;
            }

            if (_latest == null)
            {
                _latest = state;
                _latestReceivedMs = receivedAtMs;
                _errorOffset = Vec3.Zero;
                return true;
            }

            DropStalePushes(receivedAtMs);
            Vec3 shownBefore = PredictRaw(receivedAtMs, oneWayLatencyMs) + _errorOffset;
            _latest = state;
            _latestReceivedMs = receivedAtMs;
            if (!sameDriver)
            {
                _pushes.Clear();
            }

            // A bump shows in the first state its phone sent after taking it, which counts it; a lean, which isn't
            // counted, in the first sent after it. The state was sent a latency ago.
            long sentAtMs = receivedAtMs - (long)oneWayLatencyMs;
            for (int i = _pushes.Count - 1; i >= 0; i--)
            {
                if (_pushes[i].Bump ? state.Pushes != _pushesBefore : _pushes[i].AtMs <= sentAtMs)
                {
                    _pushes.RemoveAt(i);
                }
            }

            Vec3 predictedAfter = PredictRaw(receivedAtMs, oneWayLatencyMs);

            _errorOffset = shownBefore - predictedAfter;

            // A car put somewhere else, by a respawn, was put there after any push.
            if (_errorOffset.Length > _settings.SnapDistance)
            {
                _errorOffset = Vec3.Zero;
                _pushes.Clear();
            }

            return true;
        }

        /// <summary>
        /// This phone's car bumped the car, or leaned on it after a bump (<paramref name="bump"/> false): shows it
        /// going <paramref name="deltaVelocity"/> faster on the ground plane and turning <paramref name="spin"/> rad/s
        /// faster from <paramref name="nowMs"/>, as its own phone will make it once it sees the contact too, until a
        /// state shows that or <see cref="PredictionSettings.MaxPushMs"/> passes without one.
        /// </summary>
        public void Push(Vec3 deltaVelocity, float spin, bool bump, long nowMs)
        {
            // A squashed car stays where the hammer left it, whatever bumps it.
            if (_latest == null || (_latest.Flags & CarStateFlags.Squashed) != 0)
            {
                return;
            }

            if (bump && !_pushes.Exists(push => push.Bump))
            {
                _pushesBefore = _latest.Pushes;
            }

            _pushes.Add(new PendingPush(nowMs, deltaVelocity.Flattened, spin, bump));
        }

        /// <summary>Best estimate of the car's true current position, without smoothing.</summary>
        public Vec3 PredictRaw(long nowMs, float oneWayLatencyMs)
        {
            if (_latest == null)
            {
                return Vec3.Zero;
            }

            Vec3 position = _latest.Position + _latest.Velocity * (AheadMs(nowMs, oneWayLatencyMs) / 1000f);
            foreach (var push in _pushes)
            {
                position += push.DeltaVelocity * ((nowMs - push.AtMs) / 1000f);
            }

            return position;
        }

        /// <summary>Best estimate of the car's heading now, in radians, to draw it and check bumps against.</summary>
        public float Heading(long nowMs, float oneWayLatencyMs)
        {
            if (_latest == null)
            {
                return 0f;
            }

            float heading = _latest.HeadingRadians + _latest.KnockYawRate * Turned(AheadMs(nowMs, oneWayLatencyMs));
            foreach (var push in _pushes)
            {
                heading += push.Spin * Turned(nowMs - push.AtMs);
            }

            return Angles.WrapPositive(heading);
        }

        /// <summary>Position to render the remote car at and to check bumps against. Call once per frame.</summary>
        public Vec3 UpdateDisplayPosition(long nowMs, float oneWayLatencyMs, float deltaSeconds)
        {
            DropStalePushes(nowMs);
            if (_settings.SmoothingSeconds > 0f)
            {
                _errorOffset *= MathF.Exp(-deltaSeconds / _settings.SmoothingSeconds);
            }
            else
            {
                _errorOffset = Vec3.Zero;
            }

            return PredictRaw(nowMs, oneWayLatencyMs) + _errorOffset;
        }

        /// <summary>The remote car's velocity, for bump resolution.</summary>
        public Vec3 Velocity
        {
            get
            {
                if (_latest == null)
                {
                    return Vec3.Zero;
                }

                Vec3 velocity = _latest.Velocity;
                foreach (var push in _pushes)
                {
                    velocity += push.DeltaVelocity;
                }

                return velocity;
            }
        }

        /// <summary>
        /// How long after the latest state it is now, at most <see cref="PredictionSettings.MaxExtrapolationMs"/>.
        /// </summary>
        private float AheadMs(long nowMs, float oneWayLatencyMs) =>
            Math.Clamp(nowMs - _latestReceivedMs + oneWayLatencyMs, 0f, _settings.MaxExtrapolationMs);

        /// <summary>How far a turn of 1 rad/s turns the car in <paramref name="ms"/> as it dies away.</summary>
        private float Turned(float ms) =>
            (1f - MathF.Exp(-_settings.KnockYawDecay * ms / 1000f)) / _settings.KnockYawDecay;

        /// <summary>
        /// Stops showing pushes its phone evidently never felt, blending away how far they moved the car.
        /// </summary>
        private void DropStalePushes(long nowMs)
        {
            while (_pushes.Count > 0 && nowMs - _pushes[0].AtMs > _settings.MaxPushMs)
            {
                _errorOffset += _pushes[0].DeltaVelocity * ((nowMs - _pushes[0].AtMs) / 1000f);
                _pushes.RemoveAt(0);
            }
        }

        private readonly struct PendingPush
        {
            public readonly long AtMs;
            public readonly Vec3 DeltaVelocity;
            public readonly float Spin;

            /// <summary>A bump, rather than a lean on the car after one.</summary>
            public readonly bool Bump;

            public PendingPush(long atMs, Vec3 deltaVelocity, float spin, bool bump)
            {
                AtMs = atMs;
                DeltaVelocity = deltaVelocity;
                Spin = spin;
                Bump = bump;
            }
        }
    }
}
