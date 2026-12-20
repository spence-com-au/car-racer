using System;
using System.Collections.Generic;
using System.Linq;
using CarRacer.Core.Arena;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Track
{
    /// <summary>
    /// The built-in tracks as they sit in the game's one scene (design doc §13): each is moved to
    /// its own patch of ground, clear of the others and of the arenas, so the scene builds them all
    /// once and an event only has to say which one it uses (by index, in the countdown).
    /// </summary>
    public static class TrackCatalog
    {
        /// <summary>Each track's grass reaches this far beyond its road.</summary>
        public const float GroundMargin = 60f;

        /// <summary>How far the cameras see, in metres, so how far the grass under the scene reaches past it.</summary>
        public const float ViewDistance = 600f;

        /// <summary>Where each of <see cref="SampleTracks.All"/> is moved to, in the same order.</summary>
        private static readonly Vec3[] Offsets =
        {
            Vec3.Zero,
            new Vec3(-450f, 0f, 0f),
            new Vec3(550f, 0f, 30f),

            // North of the Battle bowl, side by side.
            new Vec3(-20f, 0f, 520f),
            new Vec3(-450f, 0f, 520f),

            // South of the first track, and east of the bowl.
            new Vec3(-450f, 0f, -520f),
            new Vec3(-30f, 0f, -560f),
            new Vec3(550f, 0f, 520f),

            // In space, past SpaceRules.StartX and out of sight of the grass.
            new Vec3(3000f, 0f, 0f),
            new Vec3(3000f, 0f, 400f),

            // On the lake, past WaterRules.EndX the other way.
            new Vec3(-3000f, 0f, 0f),
        };

        /// <summary>
        /// Built on first use, and read from more than one thread (the TV viewer renders on its own), so
        /// <see cref="Lazy{T}"/> publishes it only once it is complete.
        /// </summary>
        private static readonly Lazy<IReadOnlyList<TrackLayout>> BuiltLayouts =
            new Lazy<IReadOnlyList<TrackLayout>>(BuildLayouts);

        public static int Count => Offsets.Length;

        /// <summary>The tracks, placed in the scene, by index.</summary>
        public static IReadOnlyList<TrackLayout> Layouts => BuiltLayouts.Value;

        private static IReadOnlyList<TrackLayout> BuildLayouts()
        {
            var definitions = SampleTracks.All();
            var layouts = new List<TrackLayout>(definitions.Length);
            for (int i = 0; i < definitions.Length; i++)
            {
                layouts.Add(new TrackLayout(Moved(definitions[i], Offsets[i])));
            }

            return layouts;
        }

        /// <summary>
        /// The patch of grass the scene lays under <paramref name="layout"/>: the extent of its road's
        /// centre line, <see cref="GroundMargin"/> wider all round. It stays clear of every other
        /// track's ground and of the arenas'.
        /// </summary>
        public static (float MinX, float MaxX, float MinZ, float MaxZ) Ground(TrackLayout layout)
        {
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var sample in layout.Spline.SampleEvenly(4f))
            {
                minX = Math.Min(minX, sample.Position.X);
                maxX = Math.Max(maxX, sample.Position.X);
                minZ = Math.Min(minZ, sample.Position.Z);
                maxZ = Math.Max(maxZ, sample.Position.Z);
            }

            return (minX - GroundMargin, maxX + GroundMargin, minZ - GroundMargin, maxZ + GroundMargin);
        }

        /// <summary>
        /// The grass under the whole scene: past every track's <see cref="Ground"/> on Earth and every arena's by
        /// <see cref="ViewDistance"/>, so wherever a camera is there, the ground runs out of sight before it runs out.
        /// The space and water tracks are further off than that, with none under them.
        /// </summary>
        public static (float MinX, float MaxX, float MinZ, float MaxZ) WorldGround()
        {
            var (minX, maxX, minZ, maxZ) = GroundUnder(TrackSetting.Earth);

            foreach (var mode in new[] { GameMode.Battle, GameMode.Monster })
            {
                var centre = ArenaLayout.CentreFor(mode);
                float reach = ArenaLayout.GroundReach(mode);
                minX = Math.Min(minX, centre.X - reach);
                maxX = Math.Max(maxX, centre.X + reach);
                minZ = Math.Min(minZ, centre.Z - reach);
                maxZ = Math.Max(maxZ, centre.Z + reach);
            }

            return (minX - ViewDistance, maxX + ViewDistance, minZ - ViewDistance, maxZ + ViewDistance);
        }

        /// <summary>
        /// The lake round the water tracks: past every one's <see cref="Ground"/> by <see cref="ViewDistance"/>, like
        /// <see cref="WorldGround"/>, so it reaches the horizon wherever a camera on the water looks.
        /// </summary>
        public static (float MinX, float MaxX, float MinZ, float MaxZ) Lake()
        {
            var (minX, maxX, minZ, maxZ) = GroundUnder(TrackSetting.Water);
            return (minX - ViewDistance, maxX + ViewDistance, minZ - ViewDistance, maxZ + ViewDistance);
        }

        /// <summary>
        /// The rectangle round every <see cref="Ground"/> of the tracks in <paramref name="setting"/>, not padded, so
        /// <see cref="WorldGround"/> can take in the arenas before it pads them all.
        /// </summary>
        private static (float MinX, float MaxX, float MinZ, float MaxZ) GroundUnder(TrackSetting setting)
        {
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var layout in Layouts.Where(l => l.Definition.Setting == setting))
            {
                var ground = Ground(layout);
                minX = Math.Min(minX, ground.MinX);
                maxX = Math.Max(maxX, ground.MaxX);
                minZ = Math.Min(minZ, ground.MinZ);
                maxZ = Math.Max(maxZ, ground.MaxZ);
            }

            return (minX, maxX, minZ, maxZ);
        }

        /// <summary>A valid track index: <paramref name="index"/>, or 0 if it is out of range (e.g. from a newer host).</summary>
        public static int Clamp(int index) => index >= 0 && index < Count ? index : 0;

        /// <summary>A copy of <paramref name="definition"/> with every control point moved by <paramref name="offset"/>.</summary>
        public static TrackDefinition Moved(TrackDefinition definition, Vec3 offset)
        {
            var points = new TrackPoint[definition.Points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                var p = definition.Points[i];
                points[i] = new TrackPoint { Position = p.Position + offset, Width = p.Width, BankDegrees = p.BankDegrees };
            }

            return new TrackDefinition
            {
                Id = definition.Id,
                DisplayName = definition.DisplayName,
                Points = points,
                CheckpointCount = definition.CheckpointCount,
                WallHeight = definition.WallHeight,
                ItemBoxRows = definition.ItemBoxRows,
                PitEntry = definition.PitEntry,
                PitExit = definition.PitExit,
                Setting = definition.Setting,
            };
        }
    }
}
