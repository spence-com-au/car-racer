using System;
using CarRacer.Core.Numerics;
using CarRacer.Core.Physics;
using CarRacer.Core.Track;

namespace CarRacer.Core.Driving
{
    /// <summary>
    /// The tyre marks one car leaves where it slides (design doc §13): a strip behind each of its rear wheels while it
    /// drifts or skids sideways, darker the harder it slides, fading away some seconds later; or on the water a boat's
    /// foaming wake (<see cref="Wake"/>). The strips are quads in a ring of fixed size, ready to draw as one mesh: a
    /// long slide overwrites the oldest marks rather than growing it.
    /// </summary>
    public sealed class SkidMarks
    {
        /// <summary>How wide a tyre's mark is, in metres.</summary>
        public const float Width = 0.26f;

        /// <summary>How long a mark lasts in seconds, fading away over the last <see cref="FadeSeconds"/>.</summary>
        public const float LifeSeconds = 10f;

        public const float FadeSeconds = 4f;

        /// <summary>How far a wheel moves between the ends of one quad of its strip, in metres.</summary>
        public const float StepMetres = 0.5f;

        /// <summary>How far along a strip its texture runs before it repeats, in metres.</summary>
        public const float TextureMetres = 1.5f;

        /// <summary>
        /// The fastest a wheel moves, in m/s, well over any car's top speed: one that seems to have gone faster since
        /// its last step has been put somewhere new, as a respawn does, so its strip starts again there rather than
        /// drawing a line across. A speed rather than a distance, so a slow frame doesn't break a strip.
        /// </summary>
        public const float JumpSpeed = 60f;

        /// <summary>How slowly a car can slide and still mark the ground, in m/s.</summary>
        public const float MinSpeed = 4f;

        /// <summary>How fast a car must slip sideways to mark the ground, and to mark it fully (m/s).</summary>
        public const float SlipFrom = 1.5f;

        public const float SlipTo = 6f;

        /// <summary>How hard a drift marks the ground however little it slips: a kart drift is a slide.</summary>
        public const float DriftSlide = 0.6f;

        /// <summary>How fast a boat must go to foam its wake fully, in m/s.</summary>
        public const float WakeSpeed = 16f;

        /// <summary>Where the rear wheels sit: shares of a footprint's half length behind and half width out.</summary>
        private const float RearAxleShare = 0.55f;

        private const float TrackShare = 0.65f;

        private readonly float[] _born;
        private readonly float[] _strength;
        private readonly Wheel[] _wheels;
        private int _next;
        private float _newest;

        public SkidMarks(int quads, int wheels)
        {
            Positions = new Vec3[quads * 4];
            Uvs = new Vec2[quads * 4];
            Triangles = new int[quads * 6];
            _born = new float[quads * 4];
            _strength = new float[quads * 4];
            _wheels = new Wheel[wheels];
            for (int q = 0; q < quads; q++)
            {
                int v = q * 4;
                int t = q * 6;
                Triangles[t] = v;
                Triangles[t + 1] = v + 2;
                Triangles[t + 2] = v + 1;
                Triangles[t + 3] = v + 1;
                Triangles[t + 4] = v + 2;
                Triangles[t + 5] = v + 3;
            }
        }

        public int Capacity => _born.Length / 4;

        /// <summary>Each quad's corners: left then right where it starts, then left then right where it ends.</summary>
        public Vec3[] Positions { get; }

        /// <summary>Each corner's texture position: u from 0 at the left edge to 1 at the right, v along.</summary>
        public Vec2[] Uvs { get; }

        /// <summary>The quads' two triangles each, facing up; the same for good.</summary>
        public int[] Triangles { get; }

        /// <summary>
        /// Counts the quads laid, so whoever draws them knows when <see cref="Positions"/> and <see cref="Uvs"/>
        /// change.
        /// </summary>
        public int Version { get; private set; }

        /// <summary>Whether any mark is still to be seen at <paramref name="now"/>.</summary>
        public bool Showing(float now) => Version > 0 && now - _newest < LifeSeconds;

        /// <summary>How dark corner <paramref name="vertex"/> is at <paramref name="now"/>: 0 to 1.</summary>
        public float Opacity(int vertex, float now) =>
            _strength[vertex] * Math.Clamp((LifeSeconds - (now - _born[vertex])) / FadeSeconds, 0f, 1f);

        /// <summary>
        /// How hard a car facing <paramref name="heading"/> and moving at <paramref name="velocity"/> slides, 0 to 1:
        /// by how fast it slips sideways, and at least <see cref="DriftSlide"/> while <paramref name="drifting"/>;
        /// 0 below <see cref="MinSpeed"/>.
        /// </summary>
        public static float Slide(float heading, Vec3 velocity, bool drifting)
        {
            var flat = velocity.Flattened;
            if (flat.LengthSquared < MinSpeed * MinSpeed)
            {
                return 0f;
            }

            float sideways = Math.Abs(Vec3.Dot(flat, RightOf(Angles.Forward(heading))));
            float slide = Math.Clamp((sideways - SlipFrom) / (SlipTo - SlipFrom), 0f, 1f);
            return drifting ? Math.Max(slide, DriftSlide) : slide;
        }

        /// <summary>
        /// How strongly a boat moving at <paramref name="velocity"/> foams the water behind it, 0 to 1, for
        /// <see cref="Roll"/> as a slide: whenever it is under way rather than only when it slides, from nothing at
        /// <see cref="MinSpeed"/> to fully at <see cref="WakeSpeed"/>.
        /// </summary>
        public static float Wake(Vec3 velocity) =>
            Math.Clamp((velocity.Flattened.Length - MinSpeed) / (WakeSpeed - MinSpeed), 0f, 1f);

        /// <summary>
        /// How hard a car at <paramref name="position"/> marks what is under it, 0 to 1, for <see cref="Roll"/>: on the
        /// water (<see cref="WaterRules.Contains"/>) a boat's <see cref="Wake"/>, anywhere else its tyres'
        /// <see cref="Slide"/>.
        /// </summary>
        public static float Trail(Vec3 position, float heading, Vec3 velocity, bool drifting) =>
            WaterRules.Contains(position) ? Wake(velocity) : Slide(heading, velocity, drifting);

        /// <summary>
        /// Where the rear wheels of a car with <paramref name="footprint"/> meet the ground, left then right, when the
        /// middle of its underside is at <paramref name="ground"/> and its body faces <paramref name="yaw"/>.
        /// </summary>
        public static (Vec3 Left, Vec3 Right) RearWheels(Vec3 ground, float yaw, Footprint footprint)
        {
            var forward = Angles.Forward(yaw);
            var axle = ground - forward * (footprint.HalfLength * RearAxleShare);
            var across = RightOf(forward) * (footprint.HalfWidth * TrackShare);
            return (axle - across, axle + across);
        }

        /// <summary>
        /// Moves wheel <paramref name="wheel"/> to <paramref name="contact"/>, where it meets the ground, sliding as
        /// hard as <paramref name="slide"/> says (<see cref="Slide"/>; 0 lifts it and ends its strip). Lays a quad
        /// each <see cref="StepMetres"/> it moves; a strip's first quad darkens from nothing, so it starts softly.
        /// </summary>
        public void Roll(int wheel, Vec3 contact, float slide, float now)
        {
            ref var w = ref _wheels[wheel];
            var step = (contact - w.At).Flattened;
            float reach = JumpSpeed * (now - w.Time);
            if (slide <= 0f || !w.Down || step.LengthSquared > reach * reach)
            {
                w = new Wheel { Down = slide > 0f, At = contact, Time = now };
                return;
            }

            float length = step.Length;
            if (length < StepMetres)
            {
                return;
            }

            var half = RightOf(step / length) * (Width / 2f);
            if (!w.Laid)
            {
                w.Left = w.At - half;
                w.Right = w.At + half;
            }

            var left = contact - half;
            var right = contact + half;
            float v = w.V + length / TextureMetres;
            int i = _next * 4;
            Corner(i, w.Left, 0f, w.V, w.Time, w.Strength);
            Corner(i + 1, w.Right, 1f, w.V, w.Time, w.Strength);
            Corner(i + 2, left, 0f, v, now, slide);
            Corner(i + 3, right, 1f, v, now, slide);
            _next = (_next + 1) % Capacity;
            _newest = now;
            Version++;

            // v carries on where this quad ends, less whole repeats: the texture is the same there, and v stays small.
            w = new Wheel
            {
                Down = true,
                Laid = true,
                At = contact,
                Left = left,
                Right = right,
                V = v - (float)Math.Floor(v),
                Time = now,
                Strength = slide,
            };
        }

        private static Vec3 RightOf(Vec3 forward) => new Vec3(forward.Z, 0f, -forward.X);

        private void Corner(int vertex, Vec3 position, float u, float v, float born, float strength)
        {
            Positions[vertex] = position;
            Uvs[vertex] = new Vec2(u, v);
            _born[vertex] = born;
            _strength[vertex] = strength;
        }

        /// <summary>Where a wheel's strip has reached, and how it looked there.</summary>
        private struct Wheel
        {
            /// <summary>Whether it was sliding on the ground at its last step.</summary>
            public bool Down;

            /// <summary>Whether its strip has a quad yet, so the next starts at that one's end.</summary>
            public bool Laid;

            public Vec3 At;
            public Vec3 Left;
            public Vec3 Right;
            public float V;
            public float Time;
            public float Strength;
        }
    }
}
