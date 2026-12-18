using System;
using System.Collections.Generic;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Track
{
    /// <summary>
    /// The road's own frame at a spot: the racing direction, across to the right and out of the surface, so a ramp or
    /// pad built in it lies flush on a banked or sloping road.
    /// </summary>
    public struct RoadSpot
    {
        /// <summary>The middle of the ramp's foot or the pad, on the road.</summary>
        public Vec3 Centre;

        public Vec3 Forward;
        public Vec3 Right;
        public Vec3 Up;

        public static RoadSpot At(TrackSample sample, float lateral) => new RoadSpot
        {
            Centre = sample.Position + sample.Right * lateral,
            Forward = sample.Forward,
            Right = sample.Right,
            Up = sample.Up,
        };
    }

    /// <summary>
    /// An invisible fence <see cref="RampsAndBoosts.FenceHeight"/> tall, standing on a wall where cars land from a
    /// ramp, so a car that takes off at an angle comes down on the road rather than outside the walls, where it would
    /// be stuck.
    /// </summary>
    public struct CatchFence
    {
        /// <summary>Its bottom edge, along the top of the wall.</summary>
        public Vec3 Start;

        public Vec3 End;
    }

    /// <summary>
    /// The silly extras a host can put on the tracks (design doc §13): kicker ramps to jump off and boost pads that
    /// give a car a boost as it drives over them. A ramp goes in the middle of the road where it is straight enough to
    /// line up on and the road beyond bends gently enough to land on, with a pad before it to boost into the jump; more
    /// pads go to one side of other straight stretches. All of them keep clear of the start, of the item boxes and of
    /// any other stretch of road (a crossing, a hairpin's other side). The placement is the same every time, so every
    /// phone builds the same ones.
    /// </summary>
    public sealed class RampsAndBoosts
    {
        public const float RampLength = 5.5f;
        public const float RampWidth = 5f;
        public const float RampHeight = 1f;
        public const float PadLength = 5f;
        public const float PadWidth = 4f;

        /// <summary>
        /// A pad tops the car's boost up to this tier of a drift boost's, for as long as it is on it and that tier's
        /// duration after.
        /// </summary>
        public const int PadBoostTier = 2;

        /// <summary>How tall a <see cref="CatchFence"/> stands above its wall.</summary>
        public const float FenceHeight = 5f;

        /// <summary>
        /// A pad reaches a car whose centre is this far beyond its sides, as the car is wider than a point.
        /// </summary>
        public const float PadReach = 0.3f;

        /// <summary>How far apart along the road the spots are judged.</summary>
        private const float Step = 2f;

        /// <summary>
        /// Clear of the start line ahead of it, and of the grid (three rows of two,
        /// <see cref="TrackLayout.StartGrid"/>) behind it.
        /// </summary>
        private const float StartAhead = 12f;

        private const float GridBehind = 40f;

        /// <summary>Clear of an item box row either side, so boxes don't float over a ramp or a pad.</summary>
        private const float BoxClear = 10f;

        /// <summary>How far either side of a spot the road's turn is measured over.</summary>
        private const float BendSpan = 8f;

        /// <summary>
        /// Where a ramp or pad goes: no more turn, slope (rise per metre) or bank (rise per metre across) than these.
        /// </summary>
        private const float PlainTurnDegrees = 6f;

        private const float PlainSlope = 0.06f;
        private const float PlainBank = 0.1f;

        /// <summary>
        /// Where a jump lands, the road can bend and slope more, as the fences catch a car that drifts wide.
        /// </summary>
        private const float LandingTurnDegrees = 9f;

        private const float LandingSlope = 0.12f;

        /// <summary>
        /// Another stretch of road (further away along the lap than <see cref="OtherRoadAlong"/>) keeps this far beyond
        /// both roads' edges.
        /// </summary>
        private const float OtherRoadClear = 15f;

        private const float OtherRoadAlong = 50f;

        /// <summary>
        /// A ramp needs this much plain road before its foot, and this much to land on after its lip: a car at top
        /// speed comes down about 13 m on, and one boosting about 20 m.
        /// </summary>
        private const float RunUp = 12f;

        private const float Landing = 24f;

        /// <summary>The fences reach this far past a ramp's lip.</summary>
        private const float FenceReach = 40f;

        /// <summary>The pad lined up before a ramp ends this far before its foot.</summary>
        private const float PadBeforeRamp = 6f;

        /// <summary>A pad needs this much plain road either side of its own length.</summary>
        private const float PadMargin = 2f;

        private const int MaxRamps = 2;
        private const int MaxPads = 4;
        private const float RampSpacing = 100f;
        private const float PadSpacing = 50f;

        /// <summary>How far apart along the wall a fence's posts are.</summary>
        private const float FenceStep = 8f;

        private readonly List<RoadSpot> _ramps = new List<RoadSpot>();
        private readonly List<RoadSpot> _pads = new List<RoadSpot>();
        private readonly List<CatchFence> _fences = new List<CatchFence>();

        private RampsAndBoosts()
        {
        }

        /// <summary>
        /// The ramps, by their foot: each runs <see cref="RampLength"/> forward and rises <see cref="RampHeight"/>.
        /// </summary>
        public IReadOnlyList<RoadSpot> Ramps => _ramps;

        public IReadOnlyList<RoadSpot> Pads => _pads;
        public IReadOnlyList<CatchFence> Fences => _fences;

        /// <summary>The middle of a ramp's top edge, where cars take off.</summary>
        public static Vec3 Lip(RoadSpot ramp) => ramp.Centre + ramp.Forward * RampLength + ramp.Up * RampHeight;

        /// <summary>Finds where <paramref name="layout"/>'s ramps and pads go.</summary>
        public static RampsAndBoosts Place(TrackLayout layout)
        {
            var spline = layout.Spline;
            var road = Judge(spline, layout.Definition.ItemBoxRows ?? Array.Empty<float>());
            int count = road.Length;
            var feet = new List<int>();
            var pads = new List<(int Index, float Lateral)>();

            // The ramps with the straightest landings first.
            var candidates = new List<(int Index, float Turn)>();
            for (int i = 0; i < count; i++)
            {
                if (CanTakeRamp(road, i, out float turn))
                {
                    candidates.Add((i, turn));
                }
            }

            candidates.Sort((a, b) => a.Turn != b.Turn ? a.Turn.CompareTo(b.Turn) : a.Index.CompareTo(b.Index));
            foreach (var (index, _) in candidates)
            {
                if (feet.Count < MaxRamps && FarFromAll(count, index, feet, RampSpacing))
                {
                    feet.Add(index);
                    pads.Add((index - Samples(PadBeforeRamp + PadLength / 2f), 0f));
                }
            }

            // Then a pad in the middle of each other plain stretch, the longest first, to one side, alternating.
            var runs = PlainRuns(road);
            runs.Sort((a, b) => b.Length != a.Length ? b.Length.CompareTo(a.Length) : a.Start.CompareTo(b.Start));
            foreach (var (start, length) in runs)
            {
                int middle = start + length / 2;
                if (pads.Count >= MaxPads
                    || length * Step < PadLength + 2f * PadMargin
                    || !FarFromAll(count, middle, feet, PadSpacing)
                    || !FarFromAll(count, middle, pads.ConvertAll(pad => pad.Index), PadSpacing))
                {
                    continue;
                }

                float side = pads.Count % 2 == 0 ? -1f : 1f;
                pads.Add((middle, side * road[Wrap(count, middle)].Sample.Width / 4f));
            }

            var placed = new RampsAndBoosts();
            feet.Sort();
            foreach (int foot in feet)
            {
                placed.AddRamp(spline, road[foot].Sample, layout.Definition.WallHeight);
            }

            pads.Sort((a, b) => a.Index.CompareTo(b.Index));
            foreach (var (index, lateral) in pads)
            {
                placed._pads.Add(RoadSpot.At(road[Wrap(count, index)].Sample, lateral));
            }

            return placed;
        }

        /// <summary>
        /// The index of the pad a car whose sphere is centred at <paramref name="position"/> is on, or -1.
        /// </summary>
        public int PadAt(Vec3 position)
        {
            for (int i = 0; i < _pads.Count; i++)
            {
                var pad = _pads[i];
                var offset = position - pad.Centre;
                float above = Vec3.Dot(offset, pad.Up);
                if (Math.Abs(Vec3.Dot(offset, pad.Forward)) <= PadLength / 2f
                    && Math.Abs(Vec3.Dot(offset, pad.Right)) <= PadWidth / 2f + PadReach
                    && above >= -0.5f && above <= 2f)
                {
                    return i;
                }
            }

            return -1;
        }

        private struct Spot
        {
            public TrackSample Sample;

            /// <summary>How far the road turns, in degrees, over <see cref="BendSpan"/> either side.</summary>
            public float Turn;

            /// <summary>A ramp or pad can go here.</summary>
            public bool Plain;

            /// <summary>A jump can land here.</summary>
            public bool Landable;
        }

        /// <summary>
        /// Every <see cref="Step"/> metres round the lap, whether a ramp or pad can go there and whether a jump can
        /// land there.
        /// </summary>
        private static Spot[] Judge(TrackSpline spline, float[] boxRows)
        {
            var road = spline.SampleEvenly(4f);
            var spots = new Spot[(int)MathF.Floor(spline.Length / Step)];
            for (int i = 0; i < spots.Length; i++)
            {
                float distance = i * Step;
                var s = spline.SampleAtDistance(distance);
                var before = spline.SampleAtDistance(distance - BendSpan).Forward.Flattened.Normalized;
                var after = spline.SampleAtDistance(distance + BendSpan).Forward.Flattened.Normalized;
                float turn = MathF.Acos(Math.Clamp(Vec3.Dot(before, after), -1f, 1f)) * 180f / MathF.PI;
                bool clear = ClearOfOtherRoad(spline, road, s);
                bool awayFromStart = distance >= StartAhead && distance <= spline.Length - GridBehind;
                bool awayFromBoxes = true;
                foreach (float row in boxRows)
                {
                    awayFromBoxes &= Gap(spline, distance, row * spline.Length) >= BoxClear;
                }

                spots[i] = new Spot
                {
                    Sample = s,
                    Turn = turn,
                    Plain = clear && awayFromStart && awayFromBoxes && turn <= PlainTurnDegrees
                        && Math.Abs(s.Forward.Y) <= PlainSlope && Math.Abs(s.Right.Y) <= PlainBank,
                    Landable = clear && turn <= LandingTurnDegrees && Math.Abs(s.Forward.Y) <= LandingSlope,
                };
            }

            return spots;
        }

        private static bool ClearOfOtherRoad(TrackSpline spline, List<TrackSample> road, TrackSample s)
        {
            foreach (var other in road)
            {
                if (Gap(spline, s.Distance, other.Distance) > OtherRoadAlong
                    && Vec3.WithinFlat(s.Position, other.Position, (s.Width + other.Width) / 2f + OtherRoadClear))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Whether a ramp can have its foot at spot <paramref name="foot"/>: plain road from its run-up to its lip, and
        /// road to land on beyond, whose turn adds up to <paramref name="landingTurn"/>.
        /// </summary>
        private static bool CanTakeRamp(Spot[] road, int foot, out float landingTurn)
        {
            landingTurn = 0f;
            int lip = foot + Samples(RampLength);
            for (int i = foot - Samples(RunUp); i <= lip; i++)
            {
                if (!road[Wrap(road.Length, i)].Plain)
                {
                    return false;
                }
            }

            for (int i = lip; i <= lip + Samples(Landing); i++)
            {
                var spot = road[Wrap(road.Length, i)];
                if (!spot.Landable)
                {
                    return false;
                }

                landingTurn += spot.Turn;
            }

            return true;
        }

        /// <summary>The unbroken stretches of plain road, as their first spot and how many spots long.</summary>
        private static List<(int Start, int Length)> PlainRuns(Spot[] road)
        {
            // Begin just after a spot that isn't plain, so a stretch that wraps past the end of the lap stays whole.
            int first = Array.FindIndex(road, spot => !spot.Plain);
            var runs = new List<(int, int)>();
            if (first < 0)
            {
                return runs;
            }

            int start = -1;
            for (int k = 1; k <= road.Length; k++)
            {
                int i = first + k;
                bool plain = road[Wrap(road.Length, i)].Plain;
                if (plain && start < 0)
                {
                    start = i;
                }
                else if (!plain && start >= 0)
                {
                    runs.Add((start, i - start));
                    start = -1;
                }
            }

            return runs;
        }

        private static int Samples(float metres) => (int)MathF.Round(metres / Step);

        private static int Wrap(int count, int index) => ((index % count) + count) % count;

        /// <summary>How far apart two distances along the lap are, the shorter way round.</summary>
        private static float Gap(TrackSpline spline, float a, float b)
        {
            float gap = spline.WrapDistance(a - b);
            return Math.Min(gap, spline.Length - gap);
        }

        private static bool FarFromAll(int count, int index, List<int> others, float spacing)
        {
            foreach (int other in others)
            {
                int gap = Wrap(count, index - other);
                if (Math.Min(gap, count - gap) * Step < spacing)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// A ramp up from the middle of the road at <paramref name="foot"/>, and the fences over both walls from there
        /// to well past where it lands.
        /// </summary>
        private void AddRamp(TrackSpline spline, TrackSample foot, float wallHeight)
        {
            _ramps.Add(RoadSpot.At(foot, 0f));
            float reach = RampLength + FenceReach;
            int posts = (int)MathF.Ceiling(reach / FenceStep);
            foreach (int side in new[] { -1, 1 })
            {
                var previous = WallTop(foot, side, wallHeight);
                for (int i = 1; i <= posts; i++)
                {
                    var next = WallTop(spline.SampleAtDistance(foot.Distance + reach * i / posts), side, wallHeight);
                    _fences.Add(new CatchFence { Start = previous, End = next });
                    previous = next;
                }
            }
        }

        private static Vec3 WallTop(TrackSample s, int side, float wallHeight) =>
            s.Position + s.Right * (side * s.Width / 2f) + s.Up * wallHeight;
    }
}
