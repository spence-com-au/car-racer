using System;
using System.Collections.Generic;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Track
{
    /// <summary>A gorilla on the grass beside the road, and the patch of road its hammer comes down on.</summary>
    public struct Gorilla
    {
        /// <summary>Where it stands, on the ground just beyond the wall.</summary>
        public Vec3 Stand;

        /// <summary>The middle of the patch of road its hammer hits, on the road's surface.</summary>
        public Vec3 Strike;

        /// <summary>Out of the road's surface at <see cref="Strike"/>, which leans where the road is banked.</summary>
        public Vec3 Up;

        /// <summary>
        /// How far into its swing it is when the shared clock reads zero, so neighbours don't all swing together.
        /// </summary>
        public long PhaseMs;

        /// <summary>Which way it faces: flat, from where it stands towards where it strikes.</summary>
        public Vec3 Facing => (Strike - Stand).Flattened.Normalized;
    }

    /// <summary>
    /// The gorillas a host can put beside the tracks (design doc §13): each stands on the grass just beyond a wall and
    /// swings a big hammer down onto the near half of the road, over and over, crushing any car under it. Each swing
    /// telegraphs itself: the gorilla lifts the hammer, holds it up while the patch it will hit lights up, then slams
    /// it down. The swings run on the host's clock, so every phone sees them in step, and the placement is the same
    /// every time, so every phone builds the same gorillas.
    /// </summary>
    public sealed class Gorillas
    {
        /// <summary>One whole swing, from the hammer resting on the road to the next time it is.</summary>
        public const long PeriodMs = 4000;

        /// <summary>The hammer is lifted from the road over this long at the start of each swing...</summary>
        public const long RaiseMs = 1400;

        /// <summary>...held up until this far into it, while the patch it will hit lights up...</summary>
        public const long SlamMs = 2600;

        /// <summary>
        /// ...and slammed down, hitting the road this far into the swing, where it rests until the next one.
        /// </summary>
        public const long ImpactMs = 2900;

        /// <summary>
        /// A car whose middle is this close (on the flat) to the <see cref="Gorilla.Strike"/> point when the hammer
        /// lands is crushed.
        /// </summary>
        public const float StrikeRadius = 2.8f;

        /// <summary>How far beyond the road's edge a gorilla stands.</summary>
        public const float StandOut = 2.2f;

        /// <summary>
        /// How high a gorilla's shoulders, which its hammer swings from, are above the ground it stands on.
        /// </summary>
        public const float ShoulderHeight = 3.2f;

        /// <summary>A car this far above the strike point when the hammer lands has jumped clear of it.</summary>
        private const float StrikeHeight = 2.5f;

        private const float Step = 2f;

        /// <summary>
        /// Keep this far from the start line, ahead of it, and behind it, where the grid, gantry and stands are.
        /// </summary>
        private const float StartAhead = 30f;

        private const float GridBehind = 40f;

        /// <summary>
        /// A gorilla stands on the ground, so only where the road's edge is this close to the ground's height.
        /// </summary>
        private const float MaxEdgeHeight = 0.8f;

        /// <summary>
        /// A gorilla keeps this far from any other stretch of road (a crossing, a hairpin's other side), past its edge.
        /// </summary>
        private const float OtherRoadClear = 5f;

        private const float OtherRoadAlong = 40f;

        /// <summary>Keep this far along the road from an item box row and a boost pad.</summary>
        private const float BoxClear = 12f;

        private const float PadClear = 12f;

        /// <summary>
        /// Keep out of a ramp's run-up and where a jump off it comes down, within <see cref="RampReach"/> of it: from
        /// this far before it to this far past it, measured straight on from it, as a car flies whichever way the road
        /// bends.
        /// </summary>
        private const float RampRunUpClear = 25f;

        private const float RampLandingClear = 55f;
        private const float RampReach = 60f;

        /// <summary>Keep this far along the road from either end of the pit lane.</summary>
        private const float PitClear = 5f;

        /// <summary>
        /// One gorilla for about every this much of a lap, at least two and at most four, and never closer together
        /// than <see cref="Spacing"/>.
        /// </summary>
        private const float LapPerGorilla = 150f;

        private const int MinCount = 2;
        private const int MaxCount = 4;
        private const float Spacing = 70f;

        /// <summary>
        /// The swing each gorilla starts on, after the one before it, so their slams come one after another.
        /// </summary>
        private const long PhaseStepMs = 1500;

        private readonly List<Gorilla> _all = new List<Gorilla>();

        private Gorillas()
        {
        }

        public IReadOnlyList<Gorilla> All => _all;

        /// <summary>
        /// How far into its swing <paramref name="gorilla"/> is when the host's clock reads <paramref name="hostMs"/>.
        /// </summary>
        public static long SwingMs(Gorilla gorilla, long hostMs) => PositiveModulo(hostMs + gorilla.PhaseMs, PeriodMs);

        /// <summary>
        /// How high the hammer is <paramref name="swingMs"/> into a swing: 0 resting on the road, 1 held up. It rises
        /// smoothly, holds, then falls faster and faster until it hits the road at <see cref="ImpactMs"/>.
        /// </summary>
        public static float Lift(long swingMs)
        {
            if (swingMs < RaiseMs)
            {
                float t = swingMs / (float)RaiseMs;
                return t * t * (3f - 2f * t);
            }

            if (swingMs < SlamMs)
            {
                return 1f;
            }

            if (swingMs < ImpactMs)
            {
                float t = (swingMs - SlamMs) / (float)(ImpactMs - SlamMs);
                return 1f - t * t;
            }

            return 0f;
        }

        /// <summary>
        /// Whether the patch the hammer will hit is lit up as a warning, <paramref name="swingMs"/> into a swing: from
        /// when the hammer is up until it lands.
        /// </summary>
        public static bool Warning(long swingMs) => swingMs >= RaiseMs && swingMs < ImpactMs;

        /// <summary>
        /// The gorilla whose hammer landed on a car whose sphere is centred at <paramref name="position"/> after the
        /// host's clock read <paramref name="fromMs"/> and by when it read <paramref name="toMs"/>, or -1. Checked each
        /// physics step with the clock then and before, a car is crushed once per slam however the steps fall.
        /// </summary>
        public int HitBy(Vec3 position, long fromMs, long toMs)
        {
            for (int i = 0; i < _all.Count; i++)
            {
                var gorilla = _all[i];
                float above = position.Y - gorilla.Strike.Y;
                if (Landed(gorilla, fromMs, toMs)
                    && Vec3.WithinFlat(position, gorilla.Strike, StrikeRadius)
                    && above >= -1f && above <= StrikeHeight)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Whether <paramref name="gorilla"/>'s hammer hit the road after <paramref name="fromMs"/> and by
        /// <paramref name="toMs"/> on the host's clock.
        /// </summary>
        public static bool Landed(Gorilla gorilla, long fromMs, long toMs) =>
            Slams(gorilla, toMs) > Slams(gorilla, fromMs);

        /// <summary>Finds where <paramref name="layout"/>'s gorillas stand.</summary>
        public static Gorillas Place(TrackLayout layout)
        {
            var spline = layout.Spline;
            var road = spline.SampleEvenly(4f);
            var keepClear = KeepClear(layout);
            var ramps = layout.RampsAndBoosts.Ramps;
            float first = StartAhead;
            float usable = spline.Length - GridBehind - first;
            int count = Math.Clamp((int)MathF.Round(spline.Length / LapPerGorilla), MinCount, MaxCount);
            var chosen = new List<float>();
            var placed = new Gorillas();
            for (int k = 0; k < count; k++)
            {
                // Spread them evenly round the lap, nearest the even spot that will take one, on alternate sides.
                float target = first + usable * (k + 0.5f) / count;
                int preferred = k % 2 == 0 ? -1 : 1;
                float reach = usable / count / 2f;
                for (float offset = 0f; offset <= reach; offset += Step)
                {
                    bool Try(float at) => TryPlace(placed, spline, road, keepClear, ramps, chosen, at, preferred);
                    if (Try(target + offset) || (offset > 0f && Try(target - offset)))
                    {
                        break;
                    }
                }
            }

            for (int i = 0; i < placed._all.Count; i++)
            {
                var gorilla = placed._all[i];
                gorilla.PhaseMs = i * PhaseStepMs % PeriodMs;
                placed._all[i] = gorilla;
            }

            return placed;
        }

        /// <summary>
        /// The spans of the lap (as a start distance and length) a gorilla keeps out of: the item box rows, the pads
        /// and the pit lane.
        /// </summary>
        private static List<(float From, float Length)> KeepClear(TrackLayout layout)
        {
            var spline = layout.Spline;
            var spans = new List<(float, float)>();
            foreach (float row in layout.Definition.ItemBoxRows ?? Array.Empty<float>())
            {
                spans.Add((row * spline.Length - BoxClear, 2f * BoxClear));
            }

            var extras = layout.RampsAndBoosts;
            foreach (var pad in extras.Pads)
            {
                spans.Add((spline.FindNearestDistance(pad.Centre) - PadClear, 2f * PadClear));
            }

            var pits = layout.PitLane;
            if (pits != null)
            {
                spans.Add((pits.Entry - PitClear, pits.Length + 2f * PitClear));
            }

            return spans;
        }

        /// <summary>
        /// Places a gorilla at <paramref name="distance"/> on side <paramref name="preferred"/> of the road, or else
        /// the other side, if either will take one.
        /// </summary>
        private static bool TryPlace(
            Gorillas placed,
            TrackSpline spline,
            List<TrackSample> road,
            List<(float From, float Length)> keepClear,
            IReadOnlyList<RoadSpot> ramps,
            List<float> chosen,
            float distance,
            int preferred)
        {
            distance = spline.WrapDistance(distance);
            foreach (var (from, length) in keepClear)
            {
                if (spline.WrapDistance(distance - from) <= length)
                {
                    return false;
                }
            }

            foreach (float other in chosen)
            {
                if (spline.Gap(distance, other) < Spacing)
                {
                    return false;
                }
            }

            var s = spline.SampleAtDistance(distance);
            foreach (int side in new[] { preferred, -preferred })
            {
                var edge = s.Position + s.Right * (side * s.Width / 2f);
                if (Math.Abs(edge.Y) > MaxEdgeHeight)
                {
                    continue;
                }

                var stand = edge.Flattened + s.Right.Flattened.Normalized * (side * StandOut);
                var strike = s.Position + s.Right * (side * s.Width / 4f);
                if (!ClearOfOtherRoad(spline, road, distance, stand) || !ClearOfRamps(ramps, strike))
                {
                    continue;
                }

                placed._all.Add(new Gorilla { Stand = stand, Strike = strike, Up = s.Up });
                chosen.Add(distance);
                return true;
            }

            return false;
        }

        private static bool ClearOfRamps(IReadOnlyList<RoadSpot> ramps, Vec3 strike)
        {
            foreach (var ramp in ramps)
            {
                float along = Vec3.Dot(strike - ramp.Centre, ramp.Forward);
                bool onItsLine = along >= -RampRunUpClear && along <= RampLandingClear;
                if (onItsLine && Vec3.WithinFlat(strike, ramp.Centre, RampReach))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool ClearOfOtherRoad(TrackSpline spline, List<TrackSample> road, float distance, Vec3 stand)
        {
            foreach (var other in road)
            {
                if (spline.Gap(other.Distance, distance) > OtherRoadAlong
                    && Vec3.WithinFlat(stand, other.Position, other.Width / 2f + OtherRoadClear))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// How many times <paramref name="gorilla"/>'s hammer has landed by <paramref name="hostMs"/>, counting from an
        /// arbitrary first slam.
        /// </summary>
        private static long Slams(Gorilla gorilla, long hostMs) =>
            FloorDivide(hostMs + gorilla.PhaseMs - ImpactMs, PeriodMs);

        private static long PositiveModulo(long value, long divisor) => ((value % divisor) + divisor) % divisor;

        private static long FloorDivide(long value, long divisor) => (value - PositiveModulo(value, divisor)) / divisor;
    }
}
