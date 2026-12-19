using System.Collections.Generic;
using CarRacer.Core.Art;
using UnityEngine;

namespace CarRacer.Game.Arenas
{
    /// <summary>
    /// The race tracks' textured surfaces (design doc §13), drawn by <see cref="SurfaceTextures"/>: asphalt, the painted
    /// barrier walls and grass. Each texture is made once, mipmapped and filtered at grazing angles so the road stays
    /// smooth into the distance, and each material scales its texture to the size it should be in metres.
    /// </summary>
    public static class TrackSurfaces
    {
        private const float BarrierBlockMetres = 2f;
        private const float GrassTileMetres = 12f;

        private static readonly Dictionary<float, Material> Walls = new Dictionary<float, Material>();
        private static Material _road;
        private static Texture2D _barrier;
        private static Texture2D _grass;

        /// <summary>The road's asphalt, which <c>RoadMeshBuilder</c> maps across the road and a tile every road width along it.</summary>
        public static Material Road()
        {
            if (_road == null)
            {
                const int size = SurfaceTextures.AsphaltSize;
                _road = SimpleMaterials.Textured(Make("Asphalt", SurfaceTextures.Asphalt(), size, size));
            }

            return _road;
        }

        /// <summary>
        /// The barrier for walls <paramref name="height"/> metres tall. <c>RoadMeshBuilder</c> maps a unit of u to each
        /// wall height along the wall, and the texture holds two blocks.
        /// </summary>
        public static Material Wall(float height)
        {
            if (Walls.TryGetValue(height, out var wall) && wall != null)
            {
                return wall;
            }

            if (_barrier == null)
            {
                _barrier = Make("Barrier", SurfaceTextures.Barrier(), SurfaceTextures.BarrierWidth, SurfaceTextures.BarrierHeight);
            }

            wall = SimpleMaterials.Textured(_barrier);
            wall.mainTextureScale = new Vector2(height / (2f * BarrierBlockMetres), 1f);
            Walls[height] = wall;
            return wall;
        }

        /// <summary>
        /// A new grass material for a patch <paramref name="width"/> by <paramref name="depth"/> metres, for the caller
        /// to destroy. Unity's plane spreads its texture once across, so this repeats it every few metres instead.
        /// </summary>
        public static Material Grass(float width, float depth)
        {
            if (_grass == null)
            {
                const int size = SurfaceTextures.GrassSize;
                _grass = Make("Grass", SurfaceTextures.Grass(), size, size);
            }

            var grass = SimpleMaterials.Textured(_grass);
            grass.mainTextureScale = new Vector2(width / GrassTileMetres, depth / GrassTileMetres);
            return grass;
        }

        private static Texture2D Make(string name, byte[] rgba, int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: true)
            {
                name = name,
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            texture.SetPixelData(rgba, 0);
            texture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            return texture;
        }
    }
}
