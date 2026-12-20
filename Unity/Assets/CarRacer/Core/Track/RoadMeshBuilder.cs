using System;
using System.Collections.Generic;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Track
{
    /// <summary>Engine-independent mesh buffers; the Unity layer copies these into a UnityEngine.Mesh.</summary>
    public sealed class MeshData
    {
        public readonly List<Vec3> Vertices = new List<Vec3>();
        public readonly List<Vec3> Normals = new List<Vec3>();
        public readonly List<Vec2> Uvs = new List<Vec2>();

        /// <summary>Clockwise winding when viewed from the visible side (Unity's front-face convention).</summary>
        public readonly List<int> Triangles = new List<int>();

        public int TriangleCount => Triangles.Count / 3;
    }

    public sealed class TrackMesh
    {
        public MeshData Road;
        public MeshData LeftWall;
        public MeshData RightWall;

        /// <summary>
        /// The pit lane's surface; its outer wall and the back of the pit wall, so that shows from the lane too; and
        /// its service box. All null on a track without a pit lane.
        /// </summary>
        public MeshData PitRoad;

        public MeshData PitWalls;
        public MeshData PitBox;

        /// <summary>
        /// The road's wall across the pit lane's mouths, which its own wall leaves out, to close the pits.
        /// </summary>
        public MeshData PitMouths;

        /// <summary>
        /// Invisible fences on top of every wall but <see cref="PitMouths"/>, for colliding only (design doc §13).
        /// </summary>
        public MeshData Fences;

        /// <summary>The fence on top of <see cref="PitMouths"/>, up only while they are.</summary>
        public MeshData PitMouthFences;
    }

    /// <summary>
    /// Generates the road surface and inward-facing barrier walls along a track spline, and the track's pit lane beside
    /// them. The road's u runs 0..1 across it and its v a unit per road width along it; a wall's u runs a unit per
    /// <see cref="WallTileMetres"/> along it and its v 0..1 up it. Each is stretched by under half a unit a lap so the
    /// lap holds a whole number of units, and a tiling texture meets itself where the lap closes. The pit lane's floor
    /// and walls are mapped the same way, its floor's v a unit per lane width. An invisible fence stands on every wall.
    /// </summary>
    public static class RoadMeshBuilder
    {
        /// <summary>How far along a wall one tile of its texture reaches: a red and a white 2 m block.</summary>
        public const float WallTileMetres = 4f;

        /// <summary>
        /// How tall the invisible fence on top of every wall stands, the arenas' too: far higher than a car is ever
        /// thrown, so nothing goes over a wall, whatever jumps or hits it.
        /// </summary>
        public const float FenceHeight = 5f;

        /// <summary>
        /// The service box is painted this far in from the lane's sides, and this far above its surface.
        /// </summary>
        private const float BoxInset = 0.5f;

        private const float BoxRaise = 0.02f;

        public static TrackMesh Build(TrackSpline spline, float wallHeight, float spacing = 2f, PitLane pit = null)
        {
            var samples = spline.SampleEvenly(spacing);
            // Repeat the first ring (at full lap distance) so UVs run continuously round the loop.
            var closing = samples[0];
            closing.Distance = spline.Length;
            samples.Add(closing);

            // Where the road's wall on the pit lane's side opens into it, between sample i and the next.
            bool Mouth(int i) => pit.InMouth(samples[i].Distance) || pit.InMouth(samples[i + 1].Distance);
            var mesh = new TrackMesh
            {
                Road = BuildRoad(samples),
                LeftWall = BuildWall(samples, wallHeight, leftSide: true, kept: null),
                RightWall = BuildWall(samples, wallHeight, leftSide: false, kept: pit == null ? null : i => !Mouth(i)),
            };
            if (pit != null)
            {
                BuildPitLane(mesh, samples, wallHeight, pit, Mouth);
                mesh.PitMouths = BuildWall(samples, wallHeight, leftSide: false, kept: Mouth);
                mesh.PitMouthFences = FenceOn(mesh.PitMouths);
            }

            mesh.Fences = FenceOn(mesh.LeftWall, mesh.RightWall, mesh.PitWalls);
            return mesh;
        }

        /// <summary>
        /// One fence on top of all of <paramref name="walls"/> (leaving out a null one): each wall's quads raised onto
        /// its top and stretched <see cref="FenceHeight"/> upright, facing the same way. Every wall's vertices come in
        /// pairs, each foot followed by the top above it, so each pair becomes the top and the point above it.
        /// </summary>
        private static MeshData FenceOn(params MeshData[] walls)
        {
            var fence = new MeshData();
            foreach (var wall in walls)
            {
                if (wall == null)
                {
                    continue;
                }

                int start = fence.Vertices.Count;
                for (int i = 0; i < wall.Vertices.Count; i += 2)
                {
                    var top = wall.Vertices[i + 1];
                    fence.Vertices.Add(top);
                    fence.Vertices.Add(top + Vec3.Up * FenceHeight);
                    fence.Normals.Add(wall.Normals[i]);
                    fence.Normals.Add(wall.Normals[i + 1]);
                    fence.Uvs.Add(wall.Uvs[i]);
                    fence.Uvs.Add(wall.Uvs[i + 1]);
                }

                foreach (int index in wall.Triangles)
                {
                    fence.Triangles.Add(start + index);
                }
            }

            return fence;
        }

        private static MeshData BuildRoad(List<TrackSample> samples)
        {
            var mesh = new MeshData();

            // V advances by each step's length over the local width (one texture tile is roughly square), accumulated
            // so a change in width can't make it run backwards.
            var vs = new float[samples.Count];
            for (int i = 1; i < samples.Count; i++)
            {
                var previous = samples[i - 1];
                vs[i] = vs[i - 1] + (samples[i].Distance - previous.Distance) / ((samples[i].Width + previous.Width) / 2f);
            }

            float stretch = WholeLapStretch(vs[vs.Length - 1]);
            for (int i = 0; i < samples.Count; i++)
            {
                var s = samples[i];
                Vec3 half = s.Right * (s.Width / 2f);
                mesh.Vertices.Add(s.Position - half);
                mesh.Vertices.Add(s.Position + half);
                mesh.Normals.Add(s.Up);
                mesh.Normals.Add(s.Up);
                mesh.Uvs.Add(new Vec2(0f, vs[i] * stretch));
                mesh.Uvs.Add(new Vec2(1f, vs[i] * stretch));
            }

            for (int i = 0; i < samples.Count - 1; i++)
            {
                int left = i * 2;
                int right = left + 1;
                int nextLeft = left + 2;
                int nextRight = left + 3;
                mesh.Triangles.AddRange(new[] { left, nextLeft, nextRight, left, nextRight, right });
            }

            return mesh;
        }

        /// <summary>
        /// A wall along one side of the road, leaving out the stretches <paramref name="kept"/> turns down.
        /// </summary>
        private static MeshData BuildWall(List<TrackSample> samples, float height, bool leftSide, Func<int, bool> kept)
        {
            var mesh = new MeshData();
            float stretch = WholeLapStretch(samples[samples.Count - 1].Distance / WallTileMetres);
            foreach (var s in samples)
            {
                Vec3 edge = s.Position + s.Right * (leftSide ? -s.Width / 2f : s.Width / 2f);
                Vec3 inward = leftSide ? s.Right : -s.Right;
                float u = s.Distance / WallTileMetres * stretch;
                mesh.Vertices.Add(edge);
                mesh.Vertices.Add(edge + s.Up * height);
                mesh.Normals.Add(inward);
                mesh.Normals.Add(inward);
                mesh.Uvs.Add(new Vec2(u, 0f));
                mesh.Uvs.Add(new Vec2(u, 1f));
            }

            for (int i = 0; i < samples.Count - 1; i++)
            {
                if (kept != null && !kept(i))
                {
                    continue;
                }

                int bottom = i * 2;
                int top = bottom + 1;
                int nextBottom = bottom + 2;
                int nextTop = bottom + 3;
                if (leftSide)
                {
                    mesh.Triangles.AddRange(new[] { bottom, top, nextTop, bottom, nextTop, nextBottom });
                }
                else
                {
                    mesh.Triangles.AddRange(new[] { bottom, nextTop, top, bottom, nextBottom, nextTop });
                }
            }

            return mesh;
        }

        /// <summary>
        /// The lane's surface and outer wall beside each stretch of road it runs along, from the same samples as the
        /// road's own wall so they meet it exactly, and the back of the pit wall.
        /// </summary>
        private static void BuildPitLane(
            TrackMesh mesh, List<TrackSample> samples, float wallHeight, PitLane pit, Func<int, bool> mouth)
        {
            mesh.PitRoad = new MeshData();
            mesh.PitWalls = new MeshData();
            var rise = Vec3.Up * wallHeight;
            float lap = samples[samples.Count - 1].Distance;
            float floorStretch = WholeLapStretch(lap / PitLane.Width) / PitLane.Width;
            float wallStretch = WholeLapStretch(lap / WallTileMetres) / WallTileMetres;
            for (int i = 0; i < samples.Count - 1; i++)
            {
                var a = samples[i];
                var b = samples[i + 1];
                bool pitWall = pit.Open(a.Distance) >= 1f && pit.Open(b.Distance) >= 1f;
                if (!pitWall && !mouth(i))
                {
                    continue;
                }

                var innerA = pit.Edge(a);
                var innerB = pit.Edge(b);
                var outerA = innerA + pit.Across(a) * pit.WidthAt(a.Distance);
                var outerB = innerB + pit.Across(b) * pit.WidthAt(b.Distance);
                AddFloor(
                    mesh.PitRoad, innerA, outerA, innerB, outerB, a.Distance * floorStretch, b.Distance * floorStretch);

                // Walls face the lane: its outer one back towards the road, and the pit wall's back away from it.
                float u = a.Distance * wallStretch;
                float nextU = b.Distance * wallStretch;
                AddWall(
                    mesh.PitWalls, outerA, outerA + rise, outerB, outerB + rise, -a.Right, facesRight: false, u, nextU);
                if (pitWall)
                {
                    var edgeA = a.Position + a.Right * (a.Width / 2f);
                    var edgeB = b.Position + b.Right * (b.Width / 2f);
                    AddWall(
                        mesh.PitWalls, edgeA, edgeA + a.Up * wallHeight, edgeB, edgeB + b.Up * wallHeight, a.Right,
                        facesRight: true, u, nextU);
                }
            }

            mesh.PitBox = BuildBox(pit);
        }

        /// <summary>The service box, painted on the lane a metre at a time.</summary>
        private static MeshData BuildBox(PitLane pit)
        {
            var box = new MeshData();
            var (left, right) = BoxSides(pit, pit.BoxStart);
            for (int metre = 1; metre <= (int)MathF.Ceiling(PitLane.BoxLength); metre++)
            {
                float along = pit.BoxStart + Math.Min(metre, PitLane.BoxLength);
                var (nextLeft, nextRight) = BoxSides(pit, along);
                AddFloor(box, left, right, nextLeft, nextRight, 0f, 1f);
                (left, right) = (nextLeft, nextRight);
            }

            return box;
        }

        /// <summary>
        /// The box's left and right sides (looking along the road), <paramref name="along"/> the lane.
        /// </summary>
        private static (Vec3 Left, Vec3 Right) BoxSides(PitLane pit, float along)
        {
            var road = pit.Road(along);
            var lift = Vec3.Up * BoxRaise;
            var inner = pit.Edge(road) + pit.Across(road) * BoxInset + lift;
            var outer = pit.Edge(road) + pit.Across(road) * (PitLane.Width - BoxInset) + lift;
            return (inner, outer);
        }

        /// <summary>
        /// A quad of floor facing up, between its <paramref name="left"/> and <paramref name="right"/> sides (looking
        /// along the road) at one end and theirs at the next, its u 0..1 across and its v from <paramref name="v"/> to
        /// <paramref name="nextV"/>.
        /// </summary>
        private static void AddFloor(
            MeshData mesh, Vec3 left, Vec3 right, Vec3 nextLeft, Vec3 nextRight, float v, float nextV)
        {
            int start = mesh.Vertices.Count;
            mesh.Vertices.AddRange(new[] { left, right, nextLeft, nextRight });
            mesh.Normals.AddRange(new[] { Vec3.Up, Vec3.Up, Vec3.Up, Vec3.Up });
            mesh.Uvs.AddRange(new[] { new Vec2(0f, v), new Vec2(1f, v), new Vec2(0f, nextV), new Vec2(1f, nextV) });
            mesh.Triangles.AddRange(new[] { start, start + 2, start + 3, start, start + 3, start + 1 });
        }

        /// <summary>
        /// A quad of wall from <paramref name="bottom"/> to <paramref name="nextBottom"/> along the road and up to
        /// their tops, seen from the side <paramref name="normal"/> points to: the road's right if
        /// <paramref name="facesRight"/>, as a left-hand wall is. Its u runs from <paramref name="u"/> to
        /// <paramref name="nextU"/> and its v 0..1 up it.
        /// </summary>
        private static void AddWall(
            MeshData mesh, Vec3 bottom, Vec3 top, Vec3 nextBottom, Vec3 nextTop, Vec3 normal, bool facesRight, float u,
            float nextU)
        {
            int start = mesh.Vertices.Count;
            mesh.Vertices.AddRange(new[] { bottom, top, nextBottom, nextTop });
            mesh.Normals.AddRange(new[] { normal, normal, normal, normal });
            mesh.Uvs.AddRange(new[] { new Vec2(u, 0f), new Vec2(u, 1f), new Vec2(nextU, 0f), new Vec2(nextU, 1f) });
            mesh.Triangles.AddRange(facesRight
                ? new[] { start, start + 1, start + 3, start, start + 3, start + 2 }
                : new[] { start, start + 3, start + 1, start, start + 2, start + 3 });
        }

        /// <summary>
        /// What to multiply a texture coordinate by so a lap of <paramref name="units"/> becomes the nearest whole number
        /// of them, at least one.
        /// </summary>
        private static float WholeLapStretch(float units) => units > 0f ? Math.Max(1f, MathF.Round(units)) / units : 1f;
    }
}
