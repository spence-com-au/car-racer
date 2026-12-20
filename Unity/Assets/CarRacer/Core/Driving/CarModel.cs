using System;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Driving
{
    /// <summary>One physics step's worth of driver input.</summary>
    public struct CarInput
    {
        /// <summary>-1 (full left) to 1 (full right).</summary>
        public float Steer;

        /// <summary>-1 (brake, then reverse) to 1 (full throttle).</summary>
        public float Throttle;

        public bool Drift;

        public CarInput(float steer, float throttle, bool drift = false)
        {
            Steer = steer;
            Throttle = throttle;
            Drift = drift;
        }
    }

    /// <summary>Handling numbers. Defaults are a starting point for tuning on real phones.</summary>
    [Serializable]
    public sealed class CarTuning
    {
        /// <summary>The base tuning's top speed (m/s), which the camera zoom, engine note and wall damage scale to.</summary>
        public const float BaseMaxSpeed = 26f;

        /// <summary>
        /// Extra downward pull (m/s²) on top of the physics engine's gravity, so a car feels planted and lands quickly.
        /// </summary>
        public const float ExtraGravity = 12f;

        public float MaxSpeed = BaseMaxSpeed;
        public float MaxReverseSpeed = 8f;
        public float Acceleration = 16f;
        public float ReverseAcceleration = 9.6f;
        public float Braking = 32f;

        /// <summary>Deceleration with no throttle.</summary>
        public float Coasting = 5f;

        /// <summary>Deceleration while above top speed, e.g. when a boost ends.</summary>
        public float OverSpeedDeceleration = 10f;

        /// <summary>Peak turn rate, reached at <see cref="FullSteerSpeed"/>.</summary>
        public float SteerDegreesPerSecond = 150f;

        /// <summary>Below this speed turning scales down, so the car can't spin on the spot.</summary>
        public float FullSteerSpeed = 6f;

        /// <summary>Fraction of the peak turn rate left at top speed (high-speed stability).</summary>
        public float TopSpeedSteerFactor = 0.6f;

        /// <summary>How quickly sideways sliding is removed (per second). Higher is grippier.</summary>
        public float Grip = 10f;

        public float DriftGrip = 2.5f;

        /// <summary>While drifting the car always turns into the drift; steering varies how tightly, between these fractions of full lock.</summary>
        public float DriftMinTurn = 0.35f;
        public float DriftMaxTurn = 1.25f;

        public float DriftMinSpeed = 9f;

        /// <summary>A drift in progress ends, without a boost, if the car slows below this.</summary>
        public float DriftCancelSpeed = 5.4f;
        public float DriftMinSteer = 0.3f;

        /// <summary>Seconds of drifting needed for each boost tier (ascending).</summary>
        public float[] DriftTierSeconds = { 0.7f, 1.4f, 2.2f };

        /// <summary>Extra top speed for each boost tier, in m/s.</summary>
        public float[] BoostSpeeds = { 5f, 8f, 11f };

        /// <summary>Duration of each boost tier, in seconds.</summary>
        public float[] BoostDurations = { 0.6f, 1.0f, 1.5f };

        public float BoostAcceleration = 30f;

        /// <summary>The Boost item's extra top speed (m/s) and duration (s): a little stronger and longer than a top-tier drift boost.</summary>
        public float ItemBoostSpeed = 12f;
        public float ItemBoostDuration = 1.8f;

        /// <summary>How long an item hit spins the car out, during which the driver has no control.</summary>
        public float SpinOutSeconds = 1f;

        /// <summary>
        /// How many full turns a spin-out makes, leaving the car facing the way it was; one that leaves it the wrong way
        /// round makes half a turn more.
        /// </summary>
        public float SpinTurns = 1f;

        /// <summary>The chance that a spin-out leaves the car facing the wrong way round.</summary>
        public float SpinWrongWayChance = 0.25f;

        /// <summary>How quickly a spun-out car's slide dies away (per second, exponential).</summary>
        public float SpinDrag = 1.5f;

        /// <summary>How long an Oil slick leaves a car's tyres slipping.</summary>
        public float SlipSeconds = 1.5f;

        /// <summary>
        /// How hard tyres slipping on oil can push the car along or across (m/s²), a tenth of how hard its brakes stop
        /// it: it skates on its way, barely speeding up, slowing down or turning aside.
        /// </summary>
        public float SlipFriction = 3f;

        /// <summary>The share of their steering slipping tyres keep, and of how quickly they stop a slew.</summary>
        public float SlipSteerShare = 0.15f;

        /// <summary>
        /// How fast an Oil slick slews a car round as it skates onto it (rad/s), dying away only as its tyres bite.
        /// </summary>
        public float SlipSlew = 1f;

        /// <summary>How long a gorilla's hammer leaves a car squashed flat, stopped and out of control.</summary>
        public float SquashSeconds = 1.5f;

        /// <summary>How long a tyre Nails popped stays flat before it is good again.</summary>
        public float FlatTyreSeconds = 5f;

        /// <summary>
        /// The share of top speed, acceleration and turn rate a car on a flat tyre has left, on top of any damage.
        /// </summary>
        public float FlatTyrePerformance = 0.6f;

        /// <summary>
        /// How hard a flat tyre pulls the car towards its side, as a share of full lock added to the steering.
        /// </summary>
        public float FlatTyrePull = 0.3f;

        /// <summary>How quickly the turn a bump gave the car dies away as its tyres bite (per second, exponential).</summary>
        public float KnockYawDecay = 5f;

        /// <summary>A bump turning the car this fast (rad/s) breaks its tyres loose to drift grip; a gentler one loosens them in proportion.</summary>
        public float KnockLooseYawRate = 3f;

        /// <summary>
        /// How hard the tyres slow a car a bump sent sliding sideways (m/s², design doc §2.2): about three-quarters as
        /// hard as its brakes stop it, as a tyre skidding sideways grips less than a rolling one.
        /// </summary>
        public float SlideDeceleration = 24f;
    }

    /// <summary>The handling state that persists between steps (and is sent over the network as flags).</summary>
    public struct CarState
    {
        /// <summary>Facing direction in radians: 0 faces +Z, π/2 faces +X (clockwise from above, like Unity's yaw).</summary>
        public float Heading;

        /// <summary>Horizontal velocity in m/s (Y is ignored; gravity is the physics engine's job).</summary>
        public Vec3 Velocity;

        public bool Drifting;

        /// <summary>-1 for a left drift, 1 for a right drift, 0 when not drifting.</summary>
        public int DriftDirection;

        public float DriftSeconds;
        public float BoostSecondsLeft;
        public float BoostSpeed;

        /// <summary>Seconds left of an item hit's spin-out; 0 when in control.</summary>
        public float SpinSecondsLeft;

        /// <summary>How far the spin-out still has to turn the car (radians, clockwise from above).</summary>
        public float SpinRadiansLeft;

        /// <summary>
        /// How fast bumps are turning the car (rad/s, clockwise from above like <see cref="Heading"/>), on top of
        /// its steering; <see cref="CarTuning.KnockYawDecay"/> takes it away.
        /// </summary>
        public float KnockYawRate;

        /// <summary>
        /// How fast the car may still be sliding sideways from a bump (m/s, <see cref="CarModel.Shove"/>), falling at
        /// <see cref="CarTuning.SlideDeceleration"/> to 0: its tyres take away no more of its slide than this leaves.
        /// </summary>
        public float SlideSpeed;

        public bool SpunOut => SpinSecondsLeft > 0f;

        /// <summary>Seconds left of an Oil slick's slip; 0 when the tyres grip.</summary>
        public float SlipSecondsLeft;

        public bool Slipping => SlipSecondsLeft > 0f;

        /// <summary>Seconds left squashed flat by a gorilla's hammer; 0 when not.</summary>
        public float SquashSecondsLeft;

        public bool Squashed => SquashSecondsLeft > 0f;

        /// <summary>Seconds left on a tyre Nails popped; 0 when every tyre is good.</summary>
        public float FlatSecondsLeft;

        /// <summary>Which side the flat tyre is on and pulls towards: -1 left, 1 right.</summary>
        public int FlatSide;

        public bool FlatTyre => FlatSecondsLeft > 0f;

        public Vec3 Forward => Angles.Forward(Heading);

        /// <summary>
        /// How far the current drift has charged, for the HUD meter: 0 with no drift, rising to 1
        /// when the top boost tier is reached. Tier <c>n</c> is reached at
        /// <c>DriftTierSeconds[n-1] / DriftTierSeconds[last]</c>.
        /// </summary>
        public float DriftCharge(CarTuning tuning)
        {
            if (!Drifting || tuning.DriftTierSeconds.Length == 0)
            {
                return 0f;
            }

            float full = tuning.DriftTierSeconds[tuning.DriftTierSeconds.Length - 1];
            return full <= 0f ? 1f : Math.Min(1f, DriftSeconds / full);
        }

        /// <summary>Boost tier the current drift would release: 0 for none, then 1..3.</summary>
        public int DriftTier(CarTuning tuning)
        {
            if (!Drifting)
            {
                return 0;
            }

            int tier = 0;
            for (int i = 0; i < tuning.DriftTierSeconds.Length; i++)
            {
                if (DriftSeconds >= tuning.DriftTierSeconds[i])
                {
                    tier = i + 1;
                }
            }

            return tier;
        }
    }

    /// <summary>
    /// Arcade handling for the sphere-based car (design doc §4). Each fixed physics step the Unity layer feeds in the
    /// rigidbody's current horizontal velocity, applies the returned velocity and heading, and leaves vertical motion
    /// to gravity. Velocity is read back every step, so bumps and collisions change it naturally and grip then pulls
    /// the car straight again. A bump breaks the tyres loose (<see cref="Shove"/>), so a car it sends sideways slides
    /// on until they catch up. A bump off the car's middle also turns it (<see cref="CarState.KnockYawRate"/>),
    /// loosening its grip while it swings, so it veers off its line unless the driver steers against it. A flat tyre
    /// (<see cref="PopTyre"/>) slows it further and pulls it towards the flat's side until it is good again.
    /// </summary>
    public static class CarModel
    {
        /// <param name="performance">
        /// The share of top speed, acceleration and turn rate the car has left: 1 when undamaged, less as
        /// damage builds (<see cref="CarDamage.PerformanceFactor"/>). Boosts still add their full speed.
        /// </param>
        /// <param name="speedLimit">
        /// The most the car may do in m/s, boosts included: the pit lane's limit, or 0 while the pit crew holds it
        /// (design doc §13). Above it the car brakes as hard as its brakes would.
        /// </param>
        /// <param name="gripShare">
        /// The share of its tyres' grip the car has: 1 on a road, less for a boat on the water
        /// (<see cref="Track.WaterRules.GripShare"/>). With less, a slide wears off more slowly and a turn takes only
        /// that share of the car's momentum round with it, so it swings its tail out through every bend.
        /// </param>
        public static CarState Step(
            CarState state,
            CarInput input,
            bool grounded,
            float deltaSeconds,
            CarTuning tuning,
            float performance = 1f,
            float speedLimit = float.PositiveInfinity,
            float gripShare = 1f)
        {
            state.FlatSecondsLeft = Math.Max(0f, state.FlatSecondsLeft - deltaSeconds);
            if (!state.FlatTyre)
            {
                state.FlatSide = 0;
            }
            else
            {
                performance *= tuning.FlatTyrePerformance;
            }

            // Oil on the tyres: until it wears off they push the car no harder than SlipFriction any way and keep only
            // a share of their steering, and turning the car no longer turns its momentum with it.
            bool slipping = state.Slipping;
            float bite = slipping ? tuning.SlipSteerShare : 1f;
            float slip = tuning.SlipFriction * deltaSeconds;
            state.SlipSecondsLeft = Math.Max(0f, state.SlipSecondsLeft - deltaSeconds);

            float steer = Math.Clamp(input.Steer + state.FlatSide * tuning.FlatTyrePull, -1f, 1f);
            float throttle = Math.Clamp(input.Throttle, -1f, 1f);
            Vec3 velocity = state.Velocity.Flattened;

            state.BoostSecondsLeft = Math.Max(0f, state.BoostSecondsLeft - deltaSeconds);
            if (state.BoostSecondsLeft <= 0f)
            {
                state.BoostSpeed = 0f;
            }

            if (state.SquashSecondsLeft > 0f)
            {
                // Squashed flat: stuck where the hammer left it, whatever bumps it, until it pops back up.
                state.SquashSecondsLeft = Math.Max(0f, state.SquashSecondsLeft - deltaSeconds);
                state.Velocity = Vec3.Zero;
                state.KnockYawRate = 0f;
                state.SlideSpeed = 0f;
                return state;
            }

            // A bump's turn swings the car but not its momentum, so it slides off its line until grip catches up.
            state.Heading = Angles.WrapPositive(state.Heading + state.KnockYawRate * deltaSeconds);
            state.KnockYawRate *= MathF.Exp(-tuning.KnockYawDecay * bite * deltaSeconds);

            // A bump's slide wears off in the air or spun out too, so it can't outlast them and come back after.
            state.SlideSpeed = Math.Max(0f, state.SlideSpeed - tuning.SlideDeceleration * deltaSeconds);

            if (state.SpinSecondsLeft > 0f)
            {
                // Spun out: no control, the car turns on the spot of its slide and slows down. It turns what is left of
                // the spin evenly over the time left, so it comes out facing exactly the way the spin-out chose.
                float spin = state.SpinRadiansLeft * Math.Min(1f, deltaSeconds / state.SpinSecondsLeft);
                state.SpinRadiansLeft -= spin;
                state.SpinSecondsLeft = Math.Max(0f, state.SpinSecondsLeft - deltaSeconds);
                state.Heading = Angles.WrapPositive(state.Heading + spin);
                state.Velocity = velocity * MathF.Exp(-tuning.SpinDrag * deltaSeconds);
                return state;
            }

            if (!grounded)
            {
                // No traction in the air: keep momentum and heading; a drift in progress is lost.
                EndDrift(ref state, tuning, releaseBoost: false);
                state.Velocity = velocity;
                return state;
            }

            Vec3 forward = state.Forward;
            Vec3 right = new Vec3(forward.Z, 0f, -forward.X);
            float forwardSpeed = Vec3.Dot(velocity, forward);
            float sideSpeed = Vec3.Dot(velocity, right);

            UpdateDrift(ref state, input.Drift, steer, forwardSpeed, deltaSeconds, tuning);

            float driven = ApplyThrottle(forwardSpeed, throttle, state, deltaSeconds, tuning, performance, speedLimit);
            forwardSpeed = slipping ? forwardSpeed + Math.Clamp(driven - forwardSpeed, -slip, slip) : driven;

            float turn = state.Drifting
                ? state.DriftDirection * Interpolation.Lerp(tuning.DriftMinTurn, tuning.DriftMaxTurn, (steer * state.DriftDirection + 1f) / 2f)
                : steer;
            float yawRate = turn * tuning.SteerDegreesPerSecond * (MathF.PI / 180f) * SteerFactor(forwardSpeed, tuning)
                * performance * bite;
            state.Heading = Angles.WrapPositive(state.Heading + yawRate * Math.Sign(forwardSpeed) * deltaSeconds);

            float grip = (state.Drifting ? tuning.DriftGrip : tuning.Grip) * gripShare;
            float loose = Math.Min(1f, Math.Abs(state.KnockYawRate) / tuning.KnockLooseYawRate);
            grip = Interpolation.Lerp(grip, Math.Min(grip, tuning.DriftGrip * gripShare), loose);
            float gripped = sideSpeed * MathF.Exp(-grip * deltaSeconds);
            if (slipping)
            {
                // Once the oil wears off the slide is left to wear off as a bump's does, rather than snatched away.
                gripped = sideSpeed + Math.Clamp(gripped - sideSpeed, -slip, slip);
                state.SlideSpeed = Math.Abs(gripped);
            }

            // A bump's slide goes on until the tyres catch up with it, however much they could grip.
            float sliding = Math.Min(Math.Abs(sideSpeed), state.SlideSpeed);
            sideSpeed = Math.Sign(sideSpeed) * Math.Max(Math.Abs(gripped), sliding);

            // Re-express the kept momentum along the new heading so the car carves rather than skids; slipping tyres
            // can't carve, so a slipping car's momentum keeps its way, and looser ones carve only their share of it.
            Vec3 newForward = slipping ? forward : state.Forward;
            Vec3 newRight = new Vec3(newForward.Z, 0f, -newForward.X);
            Vec3 carved = newForward * forwardSpeed + newRight * sideSpeed;
            state.Velocity = Vec3.Lerp(forward * forwardSpeed + right * sideSpeed, carved, gripShare);
            return state;
        }

        private static float ApplyThrottle(
            float speed, float throttle, CarState state, float dt, CarTuning t, float performance, float speedLimit)
        {
            if (speed > speedLimit)
            {
                return Math.Max(speedLimit, speed - t.Braking * dt);
            }

            float topSpeed = Math.Min(t.MaxSpeed * performance + state.BoostSpeed, speedLimit);
            float acceleration = t.Acceleration * performance;
            // A boost drives the car up to the boosted top speed unless the player brakes, which always
            // takes priority. Anything above that top speed eases off below, rather than snapping down,
            // unless the player brakes, which uses the full braking rate.
            if (state.BoostSecondsLeft > 0f && throttle >= 0f && speed <= topSpeed)
            {
                return Math.Min(topSpeed, speed + t.BoostAcceleration * dt);
            }

            if (speed > topSpeed && throttle >= 0f)
            {
                return Math.Max(topSpeed, speed - t.OverSpeedDeceleration * dt);
            }

            // Gas while rolling backwards (or brake while rolling forwards) first brakes to a stop, and
            // may pull away in the same step. Stopping at exactly zero instead would leave a car that is
            // pushed back a little every step, by a slope or a wall, stuck: braked to zero, pushed back,
            // braked to zero again, never moving off.
            if (throttle > 0f)
            {
                if (speed < 0f)
                {
                    float braked = speed + t.Braking * throttle * dt;
                    return braked <= 0f ? braked : Math.Min(braked, acceleration * throttle * dt);
                }

                return Math.Min(topSpeed, speed + acceleration * throttle * dt);
            }

            if (throttle < 0f)
            {
                if (speed > 0f)
                {
                    float braked = speed + t.Braking * throttle * dt;
                    return braked >= 0f ? braked : Math.Max(braked, t.ReverseAcceleration * throttle * dt);
                }

                // A bump can knock a car backwards past its reverse top speed. That eases off like
                // forward over-speed does, so holding brake doesn't snap away the knock-back.
                if (speed < -t.MaxReverseSpeed)
                {
                    return Math.Min(-t.MaxReverseSpeed, speed + t.OverSpeedDeceleration * dt);
                }

                return Math.Max(-t.MaxReverseSpeed, speed + t.ReverseAcceleration * throttle * dt);
            }

            return speed > 0f
                ? Math.Max(0f, speed - t.Coasting * dt)
                : Math.Min(0f, speed + t.Coasting * dt);
        }

        private static void UpdateDrift(ref CarState state, bool driftHeld, float steer, float forwardSpeed, float dt, CarTuning t)
        {
            if (state.Drifting)
            {
                if (!driftHeld)
                {
                    EndDrift(ref state, t, releaseBoost: true);
                }
                else if (forwardSpeed < t.DriftCancelSpeed)
                {
                    EndDrift(ref state, t, releaseBoost: false);
                }
                else
                {
                    state.DriftSeconds += dt;
                }

                return;
            }

            if (driftHeld && forwardSpeed >= t.DriftMinSpeed && Math.Abs(steer) >= t.DriftMinSteer)
            {
                state.Drifting = true;
                state.DriftDirection = Math.Sign(steer);
                state.DriftSeconds = 0f;
            }
        }

        /// <summary>
        /// Starts a boost of <paramref name="speed"/> extra top speed for <paramref name="seconds"/>,
        /// from a drift or the Boost item. A weaker boost never cuts short a stronger one still running.
        /// </summary>
        public static CarState Boost(CarState state, float speed, float seconds)
        {
            bool boosting = state.BoostSecondsLeft > 0f;
            state.BoostSpeed = boosting ? Math.Max(state.BoostSpeed, speed) : speed;
            state.BoostSecondsLeft = Math.Max(state.BoostSecondsLeft, seconds);
            return state;
        }

        /// <summary>
        /// A bump just changed the car's <see cref="CarState.Velocity"/> (design doc §2.2): its tyres break loose, so
        /// it slides on sideways at the speed the bump left it, slowing at <see cref="CarTuning.SlideDeceleration"/>
        /// until they grip again, rather than having the slide snatched away in a fraction of a second. A shove too
        /// gentle to outrun the grip is gripped as before.
        /// </summary>
        public static CarState Shove(CarState state)
        {
            Vec3 forward = state.Forward;
            float sideSpeed = Vec3.Dot(state.Velocity.Flattened, new Vec3(forward.Z, 0f, -forward.X));
            state.SlideSpeed = Math.Max(state.SlideSpeed, Math.Abs(sideSpeed));
            return state;
        }

        /// <summary>
        /// A wreck (design doc §4): any drift ends without its boost, and any boost is cut, so the car
        /// can only slide to a stop. Without this, the drift a wreck ends would release a boost that
        /// keeps driving the car.
        /// </summary>
        public static CarState Wreck(CarState state, CarTuning tuning)
        {
            EndDrift(ref state, tuning, releaseBoost: false);
            state.BoostSecondsLeft = 0f;
            state.BoostSpeed = 0f;
            return state;
        }

        /// <summary>
        /// Squashes the car flat (a gorilla's hammer): it stops dead, and any drift, boost and spin are lost.
        /// </summary>
        public static CarState Squash(CarState state, CarTuning tuning)
        {
            EndDrift(ref state, tuning, releaseBoost: false);
            state.BoostSecondsLeft = 0f;
            state.BoostSpeed = 0f;
            state.SpinSecondsLeft = 0f;
            state.SpinRadiansLeft = 0f;
            state.Velocity = Vec3.Zero;
            state.SquashSecondsLeft = tuning.SquashSeconds;
            return state;
        }

        /// <summary>
        /// Pops a tyre on <paramref name="side"/> (-1 left, 1 right), as Nails do: any drift and boost are lost, and
        /// the car limps on the flat for <see cref="CarTuning.FlatTyreSeconds"/>, a fresh pop starting the time again.
        /// </summary>
        public static CarState PopTyre(CarState state, CarTuning tuning, int side)
        {
            EndDrift(ref state, tuning, releaseBoost: false);
            state.BoostSecondsLeft = 0f;
            state.BoostSpeed = 0f;
            state.FlatSecondsLeft = tuning.FlatTyreSeconds;
            state.FlatSide = side < 0 ? -1 : 1;
            return state;
        }

        /// <summary>
        /// Runs the car onto an Oil slick: any drift and boost are lost, and for <see cref="CarTuning.SlipSeconds"/>
        /// its tyres push it no harder than <see cref="CarTuning.SlipFriction"/>, so it skates on the way it was going,
        /// slewing round towards <paramref name="side"/> (-1 left, 1 right) as it goes, until they bite again.
        /// </summary>
        public static CarState Slip(CarState state, CarTuning tuning, int side)
        {
            EndDrift(ref state, tuning, releaseBoost: false);
            state.BoostSecondsLeft = 0f;
            state.BoostSpeed = 0f;
            state.SlipSecondsLeft = tuning.SlipSeconds;
            state.KnockYawRate += (side < 0 ? -1f : 1f) * tuning.SlipSlew;
            return state;
        }

        /// <summary>
        /// Spins the car out (an item hit): any drift and boost are lost, and it makes <see cref="CarTuning.SpinTurns"/>
        /// full turns, or half a turn more when <paramref name="wrongWayRound"/>, so it comes out facing back the way it
        /// came. A hit while already spun out adds its turns to those left and starts the time again.
        /// </summary>
        public static CarState SpinOut(CarState state, CarTuning tuning, bool wrongWayRound)
        {
            EndDrift(ref state, tuning, releaseBoost: false);
            state.BoostSecondsLeft = 0f;
            state.BoostSpeed = 0f;
            state.SpinSecondsLeft = Math.Max(state.SpinSecondsLeft, tuning.SpinOutSeconds);
            state.SpinRadiansLeft += (tuning.SpinTurns + (wrongWayRound ? 0.5f : 0f)) * 2f * MathF.PI;
            return state;
        }

        private static void EndDrift(ref CarState state, CarTuning t, bool releaseBoost)
        {
            if (state.Drifting && releaseBoost)
            {
                int tier = state.DriftTier(t);
                if (tier > 0)
                {
                    state = Boost(state, t.BoostSpeeds[tier - 1], t.BoostDurations[tier - 1]);
                }
            }

            state.Drifting = false;
            state.DriftDirection = 0;
            state.DriftSeconds = 0f;
        }

        /// <summary>0 at a standstill, rising to 1 at <see cref="CarTuning.FullSteerSpeed"/>, easing to the top-speed factor.</summary>
        private static float SteerFactor(float forwardSpeed, CarTuning t)
        {
            float speed = Math.Abs(forwardSpeed);
            if (speed < t.FullSteerSpeed)
            {
                return speed / t.FullSteerSpeed;
            }

            float fast = Math.Clamp((speed - t.FullSteerSpeed) / Math.Max(1f, t.MaxSpeed - t.FullSteerSpeed), 0f, 1f);
            return Interpolation.Lerp(1f, t.TopSpeedSteerFactor, fast);
        }
    }
}
