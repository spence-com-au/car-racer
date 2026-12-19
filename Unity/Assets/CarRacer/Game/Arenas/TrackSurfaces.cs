using CarRacer.Core.Art;
using UnityEngine;

namespace CarRacer.Game.Arenas
{
    /// <summary>
    /// The race tracks' textured surfaces (design doc §13), drawn by <see cref="SurfaceTextures"/>: asphalt, the painted
    /// barrier walls, grass and the marks tyres leave on them. Each texture is made once, mipmapped and filtered at
    /// grazing angles so the road stays smooth into the distance, and each material scales its texture to the size it
    /// should be in metres.
    /// </summary>
    public static class TrackSurfaces
    {
        private const float GrassTileMetres = 12f;

        private static Material _road;
        private static Material _wall;
        private static Texture2D _grass;
        private static Material _skidMark;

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
        /// The painted barrier, which <c>RoadMeshBuilder</c> maps up each wall and a tile, a red block and a white one,
        /// every <c>RoadMeshBuilder.WallTileMetres</c> along it.
        /// </summary>
        public static Material Wall()
        {
            if (_wall == null)
            {
                var barrier = Make("Barrier", SurfaceTextures.Barrier(), SurfaceTextures.BarrierWidth, SurfaceTextures.BarrierHeight);
                _wall = SimpleMaterials.Textured(barrier);
            }

            return _wall;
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

        /// <summary>
        /// The tyre marks, which <c>SkidMarks</c> maps across each strip and every <c>SkidMarks.TextureMetres</c> along
        /// it, darkening the ground under them.
        /// </summary>
        public static Material SkidMark()
        {
            if (_skidMark == null)
            {
                var texture = SurfaceTextures.SkidMark();
                var mark = Make("Skid mark", texture, SurfaceTextures.SkidMarkWidth, SurfaceTextures.SkidMarkHeight);
                _skidMark = SimpleMaterials.Darkening(mark);
            }

            return _skidMark;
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
