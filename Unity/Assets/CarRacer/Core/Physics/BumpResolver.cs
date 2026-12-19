using System;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Physics
{
    /// <summary>
    /// A car's outline on the ground plane for bumps (design doc §2.2), centred on it and turned to its heading: a
    /// little larger than its drawn body.
    /// </summary>
    public readonly struct Footprint
    {
        /// <summary>A garage car's: the drawn bodies are 2.43 m long and most 1.1–1.4 m wide.</summary>
        public static readonly Footprint Car = new Footprint(1.3f, 0.7f);

        public Footprint(float halfLength, float halfWidth)
        {
            HalfLength = halfLength;
            HalfWidth = halfWidth;
        }

        public float HalfLength { get; }
        public float HalfWidth { get; }

        /// <summary>
        /// How hard the car is to turn for its mass, against a garage car's: a box's moment of inertia grows with the
        /// square of its size.
        /// </summary>
        public float TurnResistance => Spread / Car.Spread;

        private float Spread => HalfLength * HalfLength + HalfWidth * HalfWidth;
    }

    /// <summary>A car's physical state as one phone sees it at the moment of contact.</summary>
    public struct CarBody
    {
        public Vec3 Position;
        public Vec3 Velocity;
        public float Mass;
        public Footprint Footprint;

        /// <summary>Which way the car faces, in radians like <see cref="Driving.CarState.Heading"/>; its footprint turns with it.</summary>
        public float Heading;

        public CarBody(Vec3 position, Vec3 velocity, float mass = 1f, float heading = 0f, Footprint? footprint = null)
        {
            Position = position;
            Velocity = velocity;
            Mass = mass;
            Heading = heading;
            Footprint = footprint ?? Footprint.Car;
        }

        public Vec3 Forward => Angles.Forward(Heading);

        public Vec3 Right
        {
            get
            {
                Vec3 forward = Forward;
                return new Vec3(forward.Z, 0f, -forward.X);
            }
        }
    }

    /// <summary>What a bump does to one car.</summary>
    public struct BumpResponse
    {
        /// <summary>The push (mass × Δv), with a small upward pop.</summary>
        public Vec3 Impulse;

        /// <summary>How much faster the car turns afterwards (rad/s), clockwise from above like a heading.</summary>
        public float Spin;

        public BumpResponse(Vec3 impulse, float spin)
        {
            Impulse = impulse;
            Spin = spin;
        }
    }

    [Serializable]
    public sealed class BumpSettings
    {
        /// <summary>Bounciness of car-to-car contact (0 = dead stop, 1 = perfectly elastic).</summary>
        public float Restitution = 0.8f;

        /// <summary>Multiplier on the physical impulse; above 1 makes bumps more dramatic (arcade feel).</summary>
        public float Exaggeration = 1.4f;

        /// <summary>Smallest horizontal impulse per unit of reduced mass for any approaching contact, so gentle touches still nudge.</summary>
        public float MinImpulsePerMass = 1.5f;

        /// <summary>Largest horizontal impulse per unit of reduced mass; stops head-on boosts launching cars off the map.</summary>
        public float MaxImpulsePerMass = 25f;

        /// <summary>Upward "pop" as a fraction of the horizontal impulse. Applied equally to both cars.</summary>
        public float LiftFraction = 0.15f;

        /// <summary>
        /// A garage car's moment of inertia about its upright axis per unit of mass (m²): how hard an off-centre hit
        /// finds it to turn the car. A solid box the size of <see cref="Footprint.Car"/> has (2.6² + 1.4²) ÷ 12 ≈
        /// 0.73; a little more keeps a light tap from twitching the car. A bigger footprint's is as much more as
        /// <see cref="Footprint.TurnResistance"/>.
        /// </summary>
        public float YawInertia = 1.2f;

        /// <summary>Most a single bump changes how fast a car turns (rad/s), so a glancing hit at full speed doesn't spin it like a top.</summary>
        public float MaxSpin = 5f;

        /// <summary>
        /// How hard a bump of <paramref name="impulsePerMass"/>, its impulse per unit of the two cars' reduced mass,
        /// was: 0 at <see cref="MinImpulsePerMass"/> or less, 1 at <see cref="MaxImpulsePerMass"/> or more. Its crunch,
        /// haptic pulse and damage all scale with this.
        /// </summary>
        public float Severity(float impulsePerMass)
        {
            float range = MaxImpulsePerMass - MinImpulsePerMass;
            float t = range > 0f ? (impulsePerMass - MinImpulsePerMass) / range : 1f;
            return Math.Clamp(t, 0f, 1f);
        }
    }

    /// <summary>
    /// Arcade car-to-car collision response for owner-authoritative cars (design doc §2.2).
    ///
    /// Each car is a rectangle on the ground plane (<see cref="Footprint"/>), turned to its heading. Two
    /// cars meet across the side they overlap least on, and the push lands where they touch, so a hit away from a car's
    /// middle turns it as well as pushing it: run into one corner of a car's tail and it slews away from that side, or
    /// shove its tail sideways and it swings round.
    ///
    /// Each phone detects contact between its own car and a (predicted) remote car and calls <see cref="Resolve"/>
    /// for its own car only. The push is antisymmetric in the horizontal plane: when both phones see the same contact,
    /// each applies an equal and opposite push, with no network message needed.
    /// </summary>
    public static class BumpResolver
    {
        /// <summary>
        /// What touching <paramref name="other"/> does to <paramref name="self"/>, or nothing if the cars aren't
        /// touching or aren't approaching.
        /// </summary>
        public static BumpResponse Resolve(CarBody self, CarBody other, BumpSettings settings)
        {
            if (!TryFindContact(self, other, out Vec3 normal, out Vec3 point))
            {
                return default;
            }

            Vec3 relativeVelocity = (self.Velocity - other.Velocity).Flattened;
            float approachSpeed = -Vec3.Dot(relativeVelocity, normal);

            // Two finite but huge velocities can overflow to infinity when subtracted, and infinity times a zero
            // component of the normal is a NaN speed, which would pass through the clamp below as a NaN impulse.
            if (approachSpeed <= 0f || float.IsNaN(approachSpeed))
            {
                return default;
            }

            // Pushing a car anywhere but straight through its middle turns it too, which takes some of the push.
            float selfTurn = Turn(point - self.Position, normal);
            float otherTurn = Turn(point - other.Position, normal);
            float selfInertia = Inertia(self, settings);
            float otherInertia = Inertia(other, settings);
            float reducedMass = ReducedMass(self, other);
            float resistance = 1f / reducedMass
                + selfTurn * selfTurn / selfInertia
                + otherTurn * otherTurn / otherInertia;
            float physical = (1f + settings.Restitution) * approachSpeed / resistance * settings.Exaggeration;

            // Clamp using the reduced mass so the clamped value is the same from both sides.
            float impulse = Math.Clamp(physical, settings.MinImpulsePerMass * reducedMass, settings.MaxImpulsePerMass * reducedMass);

            // The least push is only there to part two cars that barely touched, so it turns neither of them.
            float spin = selfTurn * Math.Min(physical, impulse) / selfInertia;
            return new BumpResponse(
                normal * impulse + Vec3.Up * (impulse * settings.LiftFraction),
                Math.Clamp(spin, -settings.MaxSpin, settings.MaxSpin));
        }

        /// <summary>
        /// The mass that sizes a bump between two cars, 1 ÷ (1/m₁ + 1/m₂): half a car's for two of the same weight, and
        /// near the lighter one's when the other is far heavier.
        /// </summary>
        public static float ReducedMass(CarBody a, CarBody b) => 1f / (1f / a.Mass + 1f / b.Mass);

        /// <summary>How hard <paramref name="car"/> is to turn about its upright axis (kg·m²).</summary>
        private static float Inertia(CarBody car, BumpSettings settings) =>
            car.Mass * settings.YawInertia * car.Footprint.TurnResistance;

        /// <summary>True if two cars' footprints overlap on the ground plane.</summary>
        public static bool AreTouching(CarBody a, CarBody b) => TryFindAxis(a, b, out _, out _);

        /// <summary>How much a push along <paramref name="direction"/>, <paramref name="arm"/> from a car's centre, turns it clockwise from above.</summary>
        private static float Turn(Vec3 arm, Vec3 direction) => arm.Z * direction.X - arm.X * direction.Z;

        /// <summary>
        /// Where two overlapping cars touch: <paramref name="normal"/> is the flat unit direction that pushes
        /// <paramref name="self"/> away from <paramref name="other"/>, and <paramref name="point"/> is in the middle of
        /// where they overlap, the same from either car. False if they don't overlap, or have no side both would agree
        /// to part across.
        /// </summary>
        private static bool TryFindContact(CarBody self, CarBody other, out Vec3 normal, out Vec3 point)
        {
            normal = default;
            point = default;
            if (!TryFindAxis(self, other, out Vec3 axis, out bool selfOwnsAxis))
            {
                return false;
            }

            // Part the cars the way the axis runs from other to self, or, with their centres level along it, against
            // the way they are closing along it; with neither, the two phones could pick opposite ways, so neither does.
            float side = Vec3.Dot(self.Position - other.Position, axis);
            if (MathF.Abs(side) < 1e-6f)
            {
                side = -Vec3.Dot(self.Velocity - other.Velocity, axis);
                if (MathF.Abs(side) < 1e-6f)
                {
                    return false;
                }
            }

            normal = side > 0f ? axis : -axis;

            // The car whose side the axis is across is the reference; the other's edge facing it is clipped to that side.
            CarBody reference = selfOwnsAxis ? self : other;
            CarBody incident = selfOwnsAxis ? other : self;
            Vec3 outwards = selfOwnsAxis ? -normal : normal;
            point = ContactPoint(reference, incident, outwards);
            return true;
        }

        /// <summary>
        /// Separating axis test: false if the footprints don't overlap along some car's length or width, or else the
        /// unit axis they met across, and whether it is one of <paramref name="a"/>'s. That is the last axis they
        /// began to overlap along, judged by how fast they are closing along each, rather than the one they overlap
        /// least along: a car that runs into the back of another half a car to the side can be in deeper along the
        /// road than across it by the time a step catches it, yet it hit the tail, not the side. With the cars
        /// closing along none, it is the axis they overlap least along.
        /// </summary>
        private static bool TryFindAxis(CarBody a, CarBody b, out Vec3 axis, out bool ownedByA)
        {
            axis = default;
            ownedByA = false;
            Vec3 apart = (a.Position - b.Position).Flattened;
            Vec3 closing = (b.Velocity - a.Velocity).Flattened;
            Vec3 aForward = a.Forward;
            Vec3 aRight = a.Right;
            Vec3 bForward = b.Forward;
            Vec3 bRight = b.Right;
            if (!apart.IsFinite || !aForward.IsFinite || !bForward.IsFinite)
            {
                return false;
            }

            float latest = float.MaxValue;
            float least = float.MaxValue;
            for (int i = 0; i < 4; i++)
            {
                Vec3 candidate = i switch
                {
                    0 => aForward,
                    1 => aRight,
                    2 => bForward,
                    _ => bRight,
                };
                float side = Vec3.Dot(apart, candidate);
                float overlap = Extent(a.Footprint, aForward, aRight, candidate)
                    + Extent(b.Footprint, bForward, bRight, candidate)
                    - MathF.Abs(side);
                if (overlap <= 0f)
                {
                    return false;
                }

                // Seconds since they began to overlap along this axis, if they are closing along it.
                float closingSpeed = MathF.Abs(side) < 1e-6f ? 0f : MathF.Sign(side) * Vec3.Dot(closing, candidate);
                float since = closingSpeed > 0f ? overlap / closingSpeed : float.MaxValue;
                if (since < latest || (since == latest && overlap < least))
                {
                    latest = since;
                    least = overlap;
                    axis = candidate;
                    ownedByA = i < 2;
                }
            }

            return true;
        }

        /// <summary>How far a car's footprint reaches from its centre along <paramref name="axis"/>.</summary>
        private static float Extent(Footprint footprint, Vec3 forward, Vec3 right, Vec3 axis) =>
            footprint.HalfLength * MathF.Abs(Vec3.Dot(forward, axis))
            + footprint.HalfWidth * MathF.Abs(Vec3.Dot(right, axis));

        /// <summary>
        /// Clips the edge of <paramref name="incident"/> that faces <paramref name="reference"/>'s side
        /// <paramref name="outwards"/> to that side's length, and returns the middle of what reaches past it, weighted
        /// by how far, halfway between the edge and the side: the middle of where the two cars overlap.
        /// </summary>
        private static Vec3 ContactPoint(CarBody reference, CarBody incident, Vec3 outwards)
        {
            Side(reference, outwards, out Vec3 faceCentre, out Vec3 faceAlong, out float faceHalf);
            Side(incident, -outwards, out Vec3 edgeCentre, out Vec3 edgeAlong, out float edgeHalf);
            Vec3 start = edgeCentre - edgeAlong * edgeHalf;
            Vec3 end = edgeCentre + edgeAlong * edgeHalf;

            // Keep the part of the edge between the side's two ends.
            float startAlong = Vec3.Dot(start - faceCentre, faceAlong);
            float endAlong = Vec3.Dot(end - faceCentre, faceAlong);
            float low = 0f;
            float high = 1f;
            float change = endAlong - startAlong;
            if (MathF.Abs(change) > 1e-6f)
            {
                float atMinus = (-faceHalf - startAlong) / change;
                float atPlus = (faceHalf - startAlong) / change;
                low = Math.Max(low, Math.Min(atMinus, atPlus));
                high = Math.Min(high, Math.Max(atMinus, atPlus));
            }

            if (low > high)
            {
                low = high = 0.5f;
            }

            Vec3 first = Vec3.Lerp(start, end, low);
            Vec3 second = Vec3.Lerp(start, end, high);
            float firstDepth = Math.Max(0f, -Vec3.Dot(first - faceCentre, outwards));
            float secondDepth = Math.Max(0f, -Vec3.Dot(second - faceCentre, outwards));
            Vec3 firstPoint = first + outwards * (firstDepth / 2f);
            Vec3 secondPoint = second + outwards * (secondDepth / 2f);
            float depth = firstDepth + secondDepth;
            return depth > 1e-6f
                ? (firstPoint * firstDepth + secondPoint * secondDepth) / depth
                : (firstPoint + secondPoint) / 2f;
        }

        /// <summary>The side of <paramref name="car"/>'s footprint that faces most nearly along <paramref name="direction"/>: its middle, the unit way along it, and half its length.</summary>
        private static void Side(CarBody car, Vec3 direction, out Vec3 centre, out Vec3 along, out float halfLength)
        {
            Vec3 forward = car.Forward;
            Vec3 right = car.Right;
            float ahead = Vec3.Dot(direction, forward);
            float across = Vec3.Dot(direction, right);
            Vec3 middle = car.Position.Flattened;
            if (MathF.Abs(ahead) >= MathF.Abs(across))
            {
                centre = middle + forward * (MathF.Sign(ahead) * car.Footprint.HalfLength);
                along = right;
                halfLength = car.Footprint.HalfWidth;
            }
            else
            {
                centre = middle + right * (MathF.Sign(across) * car.Footprint.HalfWidth);
                along = forward;
                halfLength = car.Footprint.HalfLength;
            }
        }
    }
}
