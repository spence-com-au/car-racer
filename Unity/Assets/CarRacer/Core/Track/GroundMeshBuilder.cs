using System;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Track
{
    /// <summary>
    /// A flat grid of ground facing up, for the grass under the whole scene (design doc §13). Its u and v are metres
    /// along X and Z, so a material's tiling sets how big its texture is and every cell's texture meets its
    /// neighbours'. Its cells are small because phones work the haze out at each vertex and blend it across a triangle:
    /// across a big one, the grass near the camera would take on the haze of its far corners.
    /// </summary>
    public static class GroundMeshBuilder
    {
        /// <summary>The largest a cell gets along X or Z, in metres.</summary>
        public const float CellMetres = 30f;

        /// <summary>
        /// A grid at <paramref name="height"/> over <paramref name="minX"/>..<paramref name="maxX"/> by
        /// <paramref name="minZ"/>..<paramref name="maxZ"/>.
        /// </summary>
        public static MeshData Build(float minX, float maxX, float minZ, float maxZ, float height)
        {
            var mesh = new MeshData();
            AddGrid(mesh, minX, maxX, minZ, maxZ, height);
            return mesh;
        }

        /// <summary>Adds the grid <see cref="Build"/> makes to <paramref name="mesh"/>.</summary>
        public static void AddGrid(MeshData mesh, float minX, float maxX, float minZ, float maxZ, float height)
        {
            int cellsX = Math.Max(1, (int)Math.Ceiling((maxX - minX) / CellMetres));
            int cellsZ = Math.Max(1, (int)Math.Ceiling((maxZ - minZ) / CellMetres));
            int first = mesh.Vertices.Count;
            for (int j = 0; j <= cellsZ; j++)
            {
                float z = Interpolation.Lerp(minZ, maxZ, (float)j / cellsZ);
                for (int i = 0; i <= cellsX; i++)
                {
                    float x = Interpolation.Lerp(minX, maxX, (float)i / cellsX);
                    mesh.Vertices.Add(new Vec3(x, height, z));
                    mesh.Normals.Add(Vec3.Up);
                    mesh.Uvs.Add(new Vec2(x, z));
                }
            }

            int row = cellsX + 1;
            for (int j = 0; j < cellsZ; j++)
            {
                for (int i = 0; i < cellsX; i++)
                {
                    int corner = first + j * row + i;
                    int above = corner + row;
                    mesh.Triangles.AddRange(new[] { corner, above, corner + 1, corner + 1, above, above + 1 });
                }
            }
        }
    }
}
