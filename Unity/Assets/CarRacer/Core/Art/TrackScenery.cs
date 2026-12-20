using System;
using System.Collections.Generic;
using System.Linq;
using CarRacer.Core.Numerics;
using CarRacer.Core.Track;

namespace CarRacer.Core.Art
{
    /// <summary>
    /// One Racing Kit, <see cref="SpaceModels"/> or <see cref="LakeModels"/> piece placed in the world.
    /// </summary>
    public struct PropPlacement
    {
        /// <summary>
        /// The model's file in <c>Resources/Models</c>, without <c>.obj.bytes</c>, or one of
        /// <see cref="SpaceModels.All"/>.
        /// </summary>
        public string Model;

        /// <summary>Where the middle of the model's footprint, at its base, goes.</summary>
        public Vec3 Position;

        /// <summary>Turn about the vertical, the way headings turn: the model's +z ends up facing (sin, 0, cos).</summary>
        public float Yaw;

        public float Scale;
    }

    /// <summary>
    /// Dresses a track with Kenney Racing Kit pieces (design doc §13): a gantry over the start line and the pit lane
    /// beside it, banner towers either side of the gantry, grandstands facing the start straight and trees scattered
    /// outside the walls. A track in space has no ground for stands and trees: asteroids float beside it instead
    /// (<see cref="SpaceModels"/>), above and below the road, and spacecraft further out fly the way it runs. On the
    /// water rocks rise out of the lake instead, and a lighthouse (<see cref="LakeModels"/>) stands in its most open
    /// water. Nothing goes near any part of the road (a figure-eight's crossing, an oval's infield, the pit lane) and
    /// nothing overlaps. Scenery is for show only, behind the walls.
    /// </summary>
    public static class TrackScenery
    {
        public const string Gantry = "overhead";
        public const string StandModel = "grandStand";
        public const string TreeLarge = "treeLarge";
        public const string TreeSmall = "treeSmall";
        public const string TowerRed = "bannerTowerRed";
        public const string TowerGreen = "bannerTowerGreen";

        /// <summary>The Racing Kit models, read from <c>Resources/Models</c>; space's are made in code.</summary>
        public static readonly string[] Models = { Gantry, StandModel, TreeLarge, TreeSmall, TowerRed, TowerGreen };

        /// <summary>The Racing Kit is built on 1 m tiles; a stand and a tree are scaled up to these sizes.</summary>
        public const float StandScale = 9f;

        public const float TreeMinScale = 6f;
        public const float TreeMaxScale = 9f;
        public const float TowerScale = 6f;

        /// <summary>How much room a stand (9 m square, kept side-on to the road) and a tower take.</summary>
        public const float StandRadius = StandScale / 2f;

        public const float TowerRadius = 1.5f;

        /// <summary>A tree's footprint radius per unit of its scale.</summary>
        public const float TreeRadiusPerScale = 0.25f;

        /// <summary>How far apart trees are tried, along each side.</summary>
        public const float TreeSpacing = 14f;

        /// <summary>Scenery keeps at least this far beyond the edge of any road.</summary>
        public const float Clearance = 3f;

        /// <summary>Scenery stays on the flat: none where the road is more than this far above or below the ground.</summary>
        public const float MaxRoadHeight = 1.5f;

        /// <summary>The asteroids' sizes, from a boulder to a rock 11 m across.</summary>
        public const float AsteroidMinScale = 0.25f;

        public const float AsteroidMaxScale = 1.1f;

        /// <summary>How far apart spacecraft are tried, along the lap.</summary>
        public const float SpacecraftSpacing = 90f;

        /// <summary>The sizes of the rocks in the lake, from a boulder to one 6 m across.</summary>
        public const float RockMinScale = 0.15f;

        public const float RockMaxScale = 0.6f;

        /// <summary>How far down a rock's lowest point is, in rock radii, so a little under half of it shows.</summary>
        public const float RockSink = 1.1f;

        /// <param name="modelWidth">A model's width (x extent) before scaling, to fit the gantry across the road.</param>
        /// <param name="treeShare">The share of the trees to keep, from 0 to 1 (fewer on Low quality, design doc §14).</param>
        /// <param name="pit">The track's pit lane, kept clear like the road, if it has one.</param>
        /// <param name="setting">
        /// Where the track is: on the grass, in space or on the water, each with its own pieces.
        /// </param>
        public static List<PropPlacement> Place(
            TrackSpline spline,
            Func<string, float> modelWidth,
            float treeShare = 1f,
            PitLane pit = null,
            TrackSetting setting = TrackSetting.Earth)
        {
            bool earth = setting == TrackSetting.Earth;
            var placements = new List<PropPlacement>();
            var footprints = new List<(Vec3 Centre, float Radius)>();
            var road = spline.SampleEvenly(4f);
            for (float along = 0f; pit != null && along <= pit.Length; along += 4f)
            {
                float distance = pit.Entry + along;
                road.Add(new TrackSample { Position = pit.CentreAt(distance), Width = pit.WidthAt(distance) });
            }

            // A fixed seed, so the placement is the same every time.
            var random = new Random(1);

            // The gantry spans the start line, and the pit lane beside it, at the road's height, its posts just outside
            // the walls.
            var start = spline.SampleAtDistance(0f);
            float pitWidth = pit?.WidthAt(0f) ?? 0f;
            var towardsPit = pit?.Across(start) ?? Vec3.Zero;
            float heading = Angles.Heading(start.Forward);
            float gantryWidth = modelWidth(Gantry);
            if (gantryWidth > 0f)
            {
                var middle = start.Position + towardsPit * (pitWidth / 2f);
                float scale = (start.Width + pitWidth + 2f) / gantryWidth;
                placements.Add(new PropPlacement { Model = Gantry, Position = middle, Yaw = heading, Scale = scale });
            }

            // Banner towers beside the gantry, and grandstands along the straight, facing the road.
            foreach (int side in new[] { -1, 1 })
            {
                float beyond = start.Width / 2f + Clearance + TowerRadius + 0.5f + (side > 0 ? pitWidth : 0f);
                var spot = start.Position + start.Right * (side * beyond);
                TryAdd(placements, footprints, road, side < 0 ? TowerRed : TowerGreen, spot, heading, TowerScale, TowerRadius);
            }

            for (int i = -1; i <= 1 && earth; i++)
            {
                var s = spline.SampleAtDistance(spline.WrapDistance(i * (StandScale + 1f)));

                // Set back behind the towers, or the red one leaves no room for the stand at the start line.
                var spot = s.Position - s.Right * (s.Width / 2f + Clearance + 2f * TowerRadius + StandRadius + 1f);

                // A stand's seats face its -z, so its +z points away from the road (to the left).
                TryAdd(placements, footprints, road, StandModel, spot, Angles.Heading(s.Forward) - MathF.PI / 2f, StandScale, StandRadius);
            }

            for (float d = TreeSpacing / 2f; d < spline.Length && earth; d += TreeSpacing)
            {
                foreach (int side in new[] { -1, 1 })
                {
                    if (random.NextDouble() > 0.65)
                    {
                        continue;
                    }

                    var s = spline.SampleAtDistance(spline.WrapDistance(d + ((float)random.NextDouble() - 0.5f) * 8f));
                    float offset = s.Width / 2f + Clearance + 3f + (float)random.NextDouble() * 14f;
                    float scale = TreeMinScale + (float)random.NextDouble() * (TreeMaxScale - TreeMinScale);
                    string model = random.NextDouble() < 0.5 ? TreeLarge : TreeSmall;
                    float yaw = (float)random.NextDouble() * 2f * MathF.PI;
                    TryAdd(placements, footprints, road, model, s.Position + s.Right * (side * offset), yaw, scale, scale * TreeRadiusPerScale);
                }
            }

            if (setting == TrackSetting.Space)
            {
                FloatSpaceScenery(spline, placements, footprints, road, random);
            }
            else if (setting == TrackSetting.Water)
            {
                LakeScenery(spline, placements, footprints, road, random);
            }

            return treeShare >= 1f ? placements : KeepShareOfTrees(placements, treeShare);
        }

        /// <summary>
        /// Asteroids tried every <see cref="TreeSpacing"/> along each side, each floating with its lowest point from
        /// 22 m below the road to 16 m above it, the bigger ones further out; and a spacecraft every
        /// <see cref="SpacecraftSpacing"/> or so, further out still and above the road, its nose pointing the way the
        /// road runs.
        /// </summary>
        private static void FloatSpaceScenery(
            TrackSpline spline,
            List<PropPlacement> placements,
            List<(Vec3 Centre, float Radius)> footprints,
            List<TrackSample> road,
            Random random)
        {
            ScatterAsteroids(
                spline, placements, footprints, road, random, AsteroidMinScale, AsteroidMaxScale, 30f,
                _ => -22f + (float)random.NextDouble() * 38f);

            int craft = 0;
            for (float d = SpacecraftSpacing / 2f; d < spline.Length; d += SpacecraftSpacing)
            {
                var s = spline.SampleAtDistance(d);
                int first = random.NextDouble() < 0.5 ? -1 : 1;
                float radius = SpaceModels.SpacecraftRadius;
                float offset = s.Width / 2f + Clearance + radius + 12f + (float)random.NextDouble() * 25f;
                float height = 6f + (float)random.NextDouble() * 14f;
                string model = SpaceModels.Spacecraft[craft % SpaceModels.Spacecraft.Length];

                // The other side when one is taken, as on a road that runs beside or under another.
                foreach (int side in new[] { first, -first })
                {
                    var spot = s.Position + s.Right.Flattened.Normalized * (side * offset) + Vec3.Up * height;
                    if (TryFloat(placements, footprints, road, model, spot, Angles.Heading(s.Forward), 1f, radius))
                    {
                        craft++;
                        break;
                    }
                }
            }
        }

        /// <summary>
        /// The lighthouse, as far from the road as anywhere within its extent, its islet's foot under the water; and a
        /// rock tried every <see cref="TreeSpacing"/> along each side, an asteroid sunk <see cref="RockSink"/> radii in
        /// the lake, the bigger ones further out.
        /// </summary>
        private static void LakeScenery(
            TrackSpline spline,
            List<PropPlacement> placements,
            List<(Vec3 Centre, float Radius)> footprints,
            List<TrackSample> road,
            Random random)
        {
            float minX = road.Min(s => s.Position.X);
            float maxX = road.Max(s => s.Position.X);
            float minZ = road.Min(s => s.Position.Z);
            float maxZ = road.Max(s => s.Position.Z);
            var open = Vec3.Zero;
            float clearest = float.NegativeInfinity;
            for (float x = minX; x <= maxX; x += 4f)
            {
                for (float z = minZ; z <= maxZ; z += 4f)
                {
                    var spot = new Vec3(x, 0f, z);
                    float clear = road.Min(s => (s.Position - spot).Flattened.Length - s.Width / 2f);
                    if (clear > clearest)
                    {
                        clearest = clear;
                        open = spot;
                    }
                }
            }

            var foot = open - Vec3.Up * LakeModels.IsletDepth;
            TryFloat(placements, footprints, road, LakeModels.Lighthouse, foot, 0f, 1f, LakeModels.LighthouseRadius);

            ScatterAsteroids(
                spline, placements, footprints, road, random, RockMinScale, RockMaxScale, 20f,
                radius => -RockSink * radius);
        }

        /// <summary>
        /// An asteroid tried every <see cref="TreeSpacing"/> along each side, from <paramref name="minScale"/> to
        /// <paramref name="maxScale"/>, the bigger ones further out, up to <paramref name="spread"/> metres more, with
        /// its lowest point <paramref name="height"/> of its radius above the road: in space the asteroids, and on the
        /// water the rocks. Both are thinned as trees are (<see cref="KeepShareOfTrees"/>).
        /// </summary>
        private static void ScatterAsteroids(
            TrackSpline spline,
            List<PropPlacement> placements,
            List<(Vec3 Centre, float Radius)> footprints,
            List<TrackSample> road,
            Random random,
            float minScale,
            float maxScale,
            float spread,
            Func<float, float> height)
        {
            for (float d = TreeSpacing / 2f; d < spline.Length; d += TreeSpacing)
            {
                foreach (int side in new[] { -1, 1 })
                {
                    if (random.NextDouble() > 0.6)
                    {
                        continue;
                    }

                    var s = spline.SampleAtDistance(spline.WrapDistance(d + ((float)random.NextDouble() - 0.5f) * 8f));
                    float far = (float)random.NextDouble();
                    float scale = minScale + far * (maxScale - minScale);
                    float radius = scale * SpaceModels.AsteroidRadius;
                    float offset = s.Width / 2f + Clearance + radius + 2f + far * spread;
                    float rise = height(radius);
                    string model = random.NextDouble() < 0.6 ? SpaceModels.Asteroid : SpaceModels.RoundAsteroid;
                    float yaw = (float)random.NextDouble() * 2f * MathF.PI;
                    var spot = s.Position + s.Right.Flattened.Normalized * (side * offset) + Vec3.Up * rise;
                    TryFloat(placements, footprints, road, model, spot, yaw, scale, radius);
                }
            }
        }

        /// <summary>
        /// Keeps an even <paramref name="share"/> of the trees, or of the asteroids in space and the rocks on the
        /// water, so a lower quality's are some of the higher one's, in the same spots.
        /// </summary>
        private static List<PropPlacement> KeepShareOfTrees(List<PropPlacement> placements, float share)
        {
            var kept = new List<PropPlacement>();
            int tree = 0;
            foreach (var p in placements)
            {
                if (p.Model is TreeLarge or TreeSmall or SpaceModels.Asteroid or SpaceModels.RoundAsteroid)
                {
                    // Keeps tree k when the running total of the share passes a whole number.
                    bool keep = (int)MathF.Floor((tree + 1) * share) > (int)MathF.Floor(tree * share);
                    tree++;
                    if (!keep)
                    {
                        continue;
                    }
                }

                kept.Add(p);
            }

            return kept;
        }

        /// <summary>Adds a piece on the ground at <paramref name="spot"/> unless it would be near the road, on a slope, or on another piece.</summary>
        private static void TryAdd(
            List<PropPlacement> placements,
            List<(Vec3 Centre, float Radius)> footprints,
            List<TrackSample> road,
            string model,
            Vec3 spot,
            float yaw,
            float scale,
            float radius)
        {
            var ground = new Vec3(spot.X, 0f, spot.Z);
            if (!IsClear(footprints, road, ground, radius))
            {
                return;
            }

            foreach (var s in road)
            {
                // Near a raised or sunken stretch the flat ground would look wrong.
                float near = s.Width / 2f + Clearance + radius + 10f;
                bool raised = Math.Abs(s.Position.Y) > MaxRoadHeight;
                if (raised && (s.Position - ground).Flattened.LengthSquared < near * near)
                {
                    return;
                }
            }

            footprints.Add((ground, radius));
            placements.Add(new PropPlacement { Model = model, Position = ground, Yaw = yaw, Scale = scale });
        }

        /// <summary>
        /// Adds a floating piece at <paramref name="spot"/> unless it would be over or near the road, or on another
        /// piece, seen from above; returns whether it went in.
        /// </summary>
        private static bool TryFloat(
            List<PropPlacement> placements,
            List<(Vec3 Centre, float Radius)> footprints,
            List<TrackSample> road,
            string model,
            Vec3 spot,
            float yaw,
            float scale,
            float radius)
        {
            if (!IsClear(footprints, road, spot, radius))
            {
                return false;
            }

            footprints.Add((spot, radius));
            placements.Add(new PropPlacement { Model = model, Position = spot, Yaw = yaw, Scale = scale });
            return true;
        }

        /// <summary>
        /// Whether a piece of <paramref name="radius"/> at <paramref name="spot"/>, seen from above, is
        /// <see cref="Clearance"/> clear of the road's edge and clear of every other piece.
        /// </summary>
        private static bool IsClear(
            List<(Vec3 Centre, float Radius)> footprints, List<TrackSample> road, Vec3 spot, float radius)
        {
            foreach (var s in road)
            {
                float reach = s.Width / 2f + Clearance + radius;
                if ((s.Position - spot).Flattened.LengthSquared < reach * reach)
                {
                    return false;
                }
            }

            foreach (var (centre, r) in footprints)
            {
                if ((centre - spot).Flattened.LengthSquared < (r + radius) * (r + radius))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// Bakes placed pieces into one mesh per colour (design doc §13), so a whole track's scenery is
    /// a handful of draw calls. Each model is moved so its footprint's middle, at its base, sits at
    /// the placement, then scaled, turned and put in place.
    /// </summary>
    public static class SceneryMesh
    {
        public static List<(Vec3 Colour, MeshData Mesh)> Build(IEnumerable<PropPlacement> placements, IReadOnlyDictionary<string, ObjModel> models, IReadOnlyDictionary<string, Vec3> colours)
        {
            var byColour = new Dictionary<Vec3, MeshData>();
            var order = new List<Vec3>();
            foreach (var placement in placements)
            {
                if (!models.TryGetValue(placement.Model, out var model))
                {
                    continue;
                }

                var pivot = new Vec3((model.Min.X + model.Max.X) / 2f, model.Min.Y, (model.Min.Z + model.Max.Z) / 2f);
                float sin = MathF.Sin(placement.Yaw);
                float cos = MathF.Cos(placement.Yaw);
                foreach (var part in model.Parts)
                {
                    var colour = colours.TryGetValue(part.Material, out var c) ? c : new Vec3(1f, 1f, 1f);
                    if (!byColour.TryGetValue(colour, out var mesh))
                    {
                        mesh = new MeshData();
                        byColour[colour] = mesh;
                        order.Add(colour);
                    }

                    int start = mesh.Vertices.Count;
                    for (int i = 0; i < part.Positions.Count; i++)
                    {
                        var local = (part.Positions[i] - pivot) * placement.Scale;
                        mesh.Vertices.Add(placement.Position + Turn(local, sin, cos));
                        mesh.Normals.Add(Turn(part.Normals[i], sin, cos));
                        mesh.Uvs.Add(part.Uvs[i]);
                    }

                    foreach (int index in part.Triangles)
                    {
                        mesh.Triangles.Add(start + index);
                    }
                }
            }

            var result = new List<(Vec3, MeshData)>();
            foreach (var colour in order)
            {
                result.Add((colour, byColour[colour]));
            }

            return result;
        }

        /// <summary>Turns about the vertical so +z goes to (sin, 0, cos) and +x to (cos, 0, -sin).</summary>
        private static Vec3 Turn(Vec3 v, float sin, float cos) => new Vec3(v.X * cos + v.Z * sin, v.Y, -v.X * sin + v.Z * cos);
    }
}
