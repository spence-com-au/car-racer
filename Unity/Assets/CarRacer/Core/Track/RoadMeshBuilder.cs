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
    }

    /// <summary>
    /// Generates the road surface and inward-facing barrier walls along a track spline. The road's u runs 0..1 across it
    /// and its v a unit per road width along it; a wall's u runs a unit per <see cref="WallTileMetres"/> along it and its
    /// v 0..1 up it. Each is stretched by under half a unit a lap so the lap holds a whole number of units, and a tiling
    /// texture meets itself where the lap closes.
    /// </summary>
    public static class RoadMeshBuilder
    {
        /// <summary>How far along a wall one tile of its texture reaches: a red and a white 2 m block.</summary>
        public const float WallTileMetres = 4f;

        public static TrackMesh Build(TrackSpline spline, float wallHeight, float spacing = 2f)
        {
            var samples = spline.SampleEvenly(spacing);
            // Repeat the first ring (at full lap distance) so UVs run continuously round the loop.
            var closing = samples[0];
            closing.Distance = spline.Length;
            samples.Add(closing);

            return new TrackMesh
            {
                Road = BuildRoad(samples),
                LeftWall = BuildWall(samples, wallHeight, leftSide: true),
                RightWall = BuildWall(samples, wallHeight, leftSide: false),
            };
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

        private static MeshData BuildWall(List<TrackSample> samples, float height, bool leftSide)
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
        /// What to multiply a texture coordinate by so a lap of <paramref name="units"/> becomes the nearest whole number
        /// of them, at least one.
        /// </summary>
        private static float WholeLapStretch(float units) => units > 0f ? Math.Max(1f, MathF.Round(units)) / units : 1f;
    }
}
