using System;
using System.Collections.Generic;
using CarRacer.Core.Net;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Physics
{
    /// <summary>Another car as this phone sees it: another phone's at its predicted position, or one this phone also simulates.</summary>
    public struct OtherCar
    {
        public byte PlayerId;
        public Vec3 Position;
        public Vec3 Velocity;
        public float Heading;

        /// <summary>
        /// What it weighs where it is simulated (<see cref="Art.CarModel.Weight"/>, or
        /// <see cref="BumpMonitor.CarMass"/> with car stats off), which every phone knows from the roster and the
        /// event's rules.
        /// </summary>
        public float Mass;

        /// <summary>
        /// Its body's outline for bumps (<see cref="Art.CarModel.Footprint"/>), also known from the roster.
        /// </summary>
        public Footprint Footprint;

        public OtherCar(
            byte playerId,
            Vec3 position,
            Vec3 velocity,
            float heading = 0f,
            float mass = BumpMonitor.CarMass,
            Footprint? footprint = null)
        {
            PlayerId = playerId;
            Position = position;
            Velocity = velocity;
            Heading = heading;
            Mass = mass;
            Footprint = footprint ?? Footprint.Car;
        }

        /// <summary><paramref name="playerId"/>'s car as <paramref name="body"/> has it.</summary>
        public OtherCar(byte playerId, CarBody body)
            : this(playerId, body.Position, body.Velocity, body.Heading, body.Mass, body.Footprint)
        {
        }

        /// <summary>The car as <see cref="BumpResolver"/> takes it.</summary>
        public CarBody Body => new CarBody(Position, Velocity, Mass, Heading, Footprint);
    }

    /// <summary>A bump this phone's car takes: push and turn itself by <see cref="Self"/>, and tell the other phone with <see cref="Fallback"/>.</summary>
    public struct Bump
    {
        public byte OtherPlayerId;
        public BumpResponse Self;
        public HitMessage Fallback;
    }

    /// <summary>
    /// Car-to-car contact for a car this phone simulates (design doc §2.2). Each physics step it
    /// checks the car against every other car: other phones' at their predicted positions, and any
    /// others this phone simulates. A contact pushes and turns this car by its own share from
    /// <see cref="BumpResolver"/>, whose push is antisymmetric, so the other car's own monitor pushes
    /// it the opposite way when it sees the same contact. A <see cref="HitMessage"/> carries the
    /// other car's share in case its phone missed the contact. <see cref="HitDeduplicator"/> makes
    /// sure each bump moves a car only once either way.
    /// </summary>
    public sealed class BumpMonitor
    {
        /// <summary>A garage car's mass: only the silly vehicles weigh more or less (design doc §11).</summary>
        public const float CarMass = 1f;

        /// <summary>
        /// Reduced mass of two garage cars in a bump: half a car's. A car measures how hard a bump was, for its damage,
        /// crunch and haptic pulse, per unit of this, after scaling the push to its own mass, so a heavy car is jolted
        /// as much less as it is moved less.
        /// </summary>
        public const float ReducedMass = CarMass / 2f;

        /// <summary>
        /// How far from this car on the ground plane another car can be, as this phone last saw it, and still have its
        /// fallback bump apply: well past the contact reach, since the two phones' views disagree a little and the cars
        /// part while the hit is on its way, but nowhere near across the track (design doc §2.2).
        /// </summary>
        public const float FallbackReach = 8f;

        /// <summary>
        /// How long after this car takes a fallback bump from another it ignores the next from that one. By then the
        /// hardest bump has worn off: the car has landed from its pop, grip has taken out a sideways push,
        /// <see cref="Driving.CarTuning.OverSpeedDeceleration"/> a forward one and
        /// <see cref="Driving.CarTuning.KnockYawDecay"/> its turn, so a modified phone sending it over and over can't
        /// build up speed to fling the car off the map or spin it round and round (design doc §2.2).
        /// </summary>
        public const long FallbackCooldownMs = 1500;

        private readonly BumpSettings _settings;
        private readonly HitDeduplicator _dedupe = new HitDeduplicator();

        /// <summary>
        /// The other cars within <see cref="FallbackReach"/> at the last <see cref="Step"/>, each with the reduced mass
        /// of it and this car, which a bump between them is clamped per unit of.
        /// </summary>
        private readonly Dictionary<byte, float> _withinReach = new Dictionary<byte, float>();

        /// <summary>When this car last took a fallback bump from each other car.</summary>
        private readonly Dictionary<byte, long> _lastFallbackMs = new Dictionary<byte, long>();

        public BumpMonitor(BumpSettings settings = null)
        {
            _settings = settings ?? new BumpSettings();
        }

        /// <summary>
        /// Checks this car, <paramref name="self"/>, against the others, noting which are near enough for
        /// <see cref="OnHit"/> to take their fallback bumps; appends a <see cref="Bump"/> for each new contact.
        /// </summary>
        public void Step(byte selfId, CarBody self, IReadOnlyList<OtherCar> others, long nowMs, List<Bump> bumps)
        {
            _withinReach.Clear();
            foreach (var otherCar in others)
            {
                var other = otherCar.Body;
                if (Vec3.WithinFlat(otherCar.Position, self.Position, FallbackReach))
                {
                    _withinReach[otherCar.PlayerId] = BumpResolver.ReducedMass(self, other);
                }

                var response = BumpResolver.Resolve(self, other, _settings);
                if (response.Impulse == Vec3.Zero || !_dedupe.TryApplyLocalContact(otherCar.PlayerId, nowMs))
                {
                    continue;
                }

                var theirs = BumpResolver.Resolve(other, self, _settings);
                bumps.Add(new Bump
                {
                    OtherPlayerId = otherCar.PlayerId,
                    Self = response,
                    Fallback = new HitMessage
                    {
                        AttackerId = selfId,
                        TargetId = otherCar.PlayerId,
                        SentAtMs = nowMs,
                        Impulse = theirs.Impulse,
                        Spin = theirs.Spin,
                    },
                });
            }
        }

        /// <summary>
        /// A hit addressed to this car arrived. Returns true (with the push and turn to apply) unless its numbers are
        /// not finite, or it is a car-to-car bump that this phone already applied from its own view, from a car that
        /// was not within <see cref="FallbackReach"/> at the last <see cref="Step"/>, or within
        /// <see cref="FallbackCooldownMs"/> of the last one this car took from it. Item hits always apply, and turn
        /// nothing. A bump is clamped to what <see cref="BumpResolver"/> could have produced, because it comes from
        /// another phone.
        /// </summary>
        public bool OnHit(HitMessage hit, byte selfId, long nowMs, out BumpResponse response)
        {
            response = default;
            if (hit.TargetId != selfId || !hit.Impulse.IsFinite || !float.IsFinite(hit.Spin))
            {
                return false;
            }

            if (hit.IsItemHit)
            {
                response = new BumpResponse(hit.Impulse, 0f);
                return true;
            }

            // Both checks come before the dedupe window, so a dropped hit doesn't stop this phone's own view of the
            // contact from applying it.
            bool tooSoon = _lastFallbackMs.TryGetValue(hit.AttackerId, out long last)
                && nowMs - last < FallbackCooldownMs;
            if (tooSoon
                || !_withinReach.TryGetValue(hit.AttackerId, out float reducedMass)
                || !_dedupe.TryApplyRemoteHit(hit.AttackerId, nowMs))
            {
                return false;
            }

            _lastFallbackMs[hit.AttackerId] = nowMs;
            float spin = Math.Clamp(hit.Spin, -_settings.MaxSpin, _settings.MaxSpin);
            response = new BumpResponse(LimitBump(hit.Impulse, reducedMass), spin);
            return true;
        }

        private Vec3 LimitBump(Vec3 impulse, float reducedMass)
        {
            float maxHorizontal = _settings.MaxImpulsePerMass * reducedMass;
            Vec3 horizontal = impulse.Flattened;
            if (horizontal.Length > maxHorizontal)
            {
                horizontal = horizontal.Normalized * maxHorizontal;
            }

            return horizontal + Vec3.Up * Math.Clamp(impulse.Y, 0f, maxHorizontal * _settings.LiftFraction);
        }
    }
}
