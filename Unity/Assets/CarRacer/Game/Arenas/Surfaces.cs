using System;
using System.Collections.Generic;
using CarRacer.Core.Art;
using CarRacer.Core.Track;
using UnityEngine;

namespace CarRacer.Game.Arenas
{
    /// <summary>
    /// The tracks' and arenas' textured surfaces (design doc §13), drawn by <see cref="SurfaceTextures"/>: asphalt, the
    /// painted barrier walls (each in an Earth and a space paint, and the water course and its floating booms), grass
    /// and the lake, the arenas' concrete and dirt floors and padded walls, and the marks tyres and explosions leave on
    /// them all and the oil spilt on them; and the puffs of smoke and fire and the glow of sparks, flames and lightning
    /// that cars and items give off. Each texture is made once, mipmapped and filtered at grazing angles so it stays
    /// smooth into the distance, and each material scales its texture to the size it should be in metres. The water is
    /// glossy and rippled, so the sun glints off it, and it moves (<see cref="DriftWater"/>).
    /// </summary>
    public static class Surfaces
    {
        /// <summary>How far an arena floor's texture reaches before it repeats.</summary>
        public const float FloorTileMetres = 5f;

        private const float GrassTileMetres = 12f;

        /// <summary>
        /// How far the city's asphalt reaches before it repeats, and its paving, two slabs either way.
        /// </summary>
        private const float StreetTileMetres = 6f;

        private const float PavingTileMetres = 1.2f;

        /// <summary>
        /// How smooth the water is: smooth enough that the sun makes a path of glints across the ripples and the sky
        /// sheens off it towards the horizon, rough enough that the glints spread a little.
        /// </summary>
        private const float WaterSmoothness = 0.85f;

        /// <summary>
        /// How many times finer the drifting ripples are than the ones that stay put: a lake tile's 12 m is 3 m of
        /// them.
        /// </summary>
        private const float FinerRipples = 4f;

        /// <summary>
        /// Every water material made, the lake's and the course's, for <see cref="DriftWater"/> to move.
        /// </summary>
        private static readonly List<Material> WaterMaterials = new List<Material>();

        private static Material _road;
        private static Material _wall;
        private static Material _spaceRoad;
        private static Material _spaceWall;
        private static Material _waterRoad;
        private static Material _waterWall;
        private static Material _bowlWall;
        private static Material _stadiumWall;
        private static Material _skidMark;
        private static Material _wake;
        private static Material _smokePuff;
        private static Material _firePuff;
        private static Material _glow;
        private static Material _scorch;
        private static Material _oil;
        private static Material _oilSheen;
        private static Material _bolt;
        private static Material _shield;
        private static Texture2D _puff;
        private static Texture2D _mark;
        private static Texture2D _grass;
        private static Texture2D _water;
        private static Texture2D _ripples;
        private static Texture2D _concrete;
        private static Texture2D _dirt;
        private static Texture2D _street;
        private static Texture2D _paving;

        /// <summary>
        /// The road's asphalt for a track in <paramref name="setting"/>, which <c>RoadMeshBuilder</c> maps across the
        /// road and a tile every road width along it.
        /// </summary>
        public static Material Road(TrackSetting setting)
        {
            ref var road = ref setting == TrackSetting.Space ? ref _spaceRoad
                : ref setting == TrackSetting.Water ? ref _waterRoad
                : ref _road;
            if (road == null)
            {
                const int size = SurfaceTextures.AsphaltSize;
                var asphalt = Make(setting + " asphalt", SurfaceTextures.Asphalt(setting), size, size);
                road = setting == TrackSetting.Water ? Rippled(asphalt) : SimpleMaterials.Textured(asphalt);
            }

            return road;
        }

        /// <summary>
        /// The painted barrier for a track in <paramref name="setting"/>, which <c>RoadMeshBuilder</c> maps up each
        /// wall and a tile, two blocks, every <c>RoadMeshBuilder.WallTileMetres</c> along it.
        /// </summary>
        public static Material Wall(TrackSetting setting)
        {
            ref var wall = ref setting == TrackSetting.Space ? ref _spaceWall
                : ref setting == TrackSetting.Water ? ref _waterWall
                : ref _wall;
            if (wall == null)
            {
                const int width = SurfaceTextures.BarrierWidth;
                const int height = SurfaceTextures.BarrierHeight;
                var barrier = Make(setting + " barrier", SurfaceTextures.Barrier(setting), width, height);
                wall = SimpleMaterials.Textured(barrier);
            }

            return wall;
        }

        /// <summary>
        /// A new grass material for a patch <paramref name="width"/> by <paramref name="depth"/> metres, for the caller
        /// to destroy. Unity's plane spreads its texture once across, so this repeats it every few metres instead.
        /// </summary>
        public static Material Grass(float width, float depth) =>
            Tiled(ref _grass, "Grass", SurfaceTextures.Grass, width, depth);

        /// <summary>
        /// A new material of the lake's water for a patch <paramref name="width"/> by <paramref name="depth"/> metres,
        /// as <see cref="Grass"/>, rippled as the course is. Its mesh needs tangents.
        /// </summary>
        public static Material Water(float width, float depth)
        {
            if (_water == null)
            {
                _water = Make("Water", SurfaceTextures.Water(), SurfaceTextures.GrassSize, SurfaceTextures.GrassSize);
            }

            var material = Rippled(_water);
            material.mainTextureScale = new Vector2(width / GrassTileMetres, depth / GrassTileMetres);
            return material;
        }

        /// <summary>Whether <paramref name="material"/> is water, whose meshes need tangents for its ripples.</summary>
        public static bool IsWater(Material material) => WaterMaterials.Contains(material);

        /// <summary>
        /// Moves the water to where it is <paramref name="seconds"/> in (<see cref="WaterRules.Drift"/>): the lake's
        /// swells, and the finer ripples on the lake and the course. The course's own texture stays put, as its floats
        /// are painted on it.
        /// </summary>
        public static void DriftWater(float seconds)
        {
            var (swell, ripples) = WaterRules.Drift(seconds);
            WaterMaterials.RemoveAll(material => material == null);
            foreach (var material in WaterMaterials)
            {
                if (material != _waterRoad)
                {
                    material.mainTextureOffset = swell.ToUnity();
                }

                material.SetTextureOffset(SimpleMaterials.DetailTexture, ripples.ToUnity());
            }
        }

        /// <summary>A new material of the bowl's concrete, to size with <see cref="FitDisc"/> and destroy.</summary>
        public static Material Concrete() =>
            SimpleMaterials.Textured(Floor(ref _concrete, "Concrete", SurfaceTextures.Concrete));

        /// <summary>A new material of the stadium's dirt, to size with <see cref="FitDisc"/> and destroy.</summary>
        public static Material Dirt() => SimpleMaterials.Textured(Floor(ref _dirt, "Dirt", SurfaceTextures.Dirt));

        /// <summary>A new material of the city's asphalt, for its ground's metre-mapped streets, to destroy.</summary>
        public static Material StreetAsphalt() =>
            TiledEvery(Floor(ref _street, "Street", SurfaceTextures.StreetAsphalt), StreetTileMetres);

        /// <summary>A new material of the city's paving, for its ground's metre-mapped pavements, to destroy.</summary>
        public static Material Paving() =>
            TiledEvery(Floor(ref _paving, "Paving", SurfaceTextures.Paving), PavingTileMetres);

        /// <summary>The Battle bowl's padded wall, a panel to each face of a wall segment's cube.</summary>
        public static Material BowlWall() => Panel(ref _bowlWall, "Bowl wall", SurfaceTextures.BowlWall);

        /// <summary>The Monster Jam stadium's padded wall, a board to each face of a wall segment's cube.</summary>
        public static Material StadiumWall() => Panel(ref _stadiumWall, "Stadium wall", SurfaceTextures.StadiumWall);

        /// <summary>
        /// The tyre marks, which <c>SkidMarks</c> maps across each strip and every <c>SkidMarks.TextureMetres</c> along
        /// it, darkening the ground under them.
        /// </summary>
        public static Material SkidMark()
        {
            if (_skidMark == null)
            {
                _skidMark = SimpleMaterials.Darkening(Mark());
            }

            return _skidMark;
        }

        /// <summary>
        /// A boat's foaming wake: the tyre marks' strips, blended over the water in their colour instead.
        /// </summary>
        public static Material Wake()
        {
            if (_wake == null)
            {
                _wake = SimpleMaterials.Blended(Mark());
            }

            return _wake;
        }

        /// <summary>
        /// A puff of smoke, which <c>CarSmoke</c> draws facing the camera, tinted by each puff's colour and blended
        /// over what is behind it.
        /// </summary>
        public static Material SmokePuff()
        {
            if (_smokePuff == null)
            {
                _smokePuff = SimpleMaterials.Blended(Puff());
            }

            return _smokePuff;
        }

        /// <summary>A puff of an explosion's fire: the smoke's billow, tinted by each puff's colour, glowing.</summary>
        public static Material FirePuff()
        {
            if (_firePuff == null)
            {
                _firePuff = SimpleMaterials.Glowing(Puff());
            }

            return _firePuff;
        }

        /// <summary>A soft round glow, tinted by each particle's colour: a spark, a rocket's flame, a flash.</summary>
        public static Material Glow()
        {
            if (_glow == null)
            {
                const int size = SurfaceTextures.GlowSize;
                _glow = SimpleMaterials.Glowing(Make("Glow", SurfaceTextures.Glow(), size, size));
            }

            return _glow;
        }

        /// <summary>The scorch an explosion leaves, darkening the ground under it by each one's colour.</summary>
        public static Material Scorch()
        {
            if (_scorch == null)
            {
                const int size = SurfaceTextures.ScorchSize;
                _scorch = SimpleMaterials.Darkening(Make("Scorch", SurfaceTextures.Scorch(), size, size));
            }

            return _scorch;
        }

        /// <summary>A puddle of spilt oil, darkening the ground under it.</summary>
        public static Material Oil()
        {
            if (_oil == null)
            {
                const int size = SurfaceTextures.OilSize;
                _oil = SimpleMaterials.Darkening(Make("Oil slick", SurfaceTextures.OilSlick(), size, size));
            }

            return _oil;
        }

        /// <summary>The sky's glint and the rainbow on <see cref="Oil"/>'s puddle, added over it.</summary>
        public static Material OilSheen()
        {
            if (_oilSheen == null)
            {
                const int size = SurfaceTextures.OilSize;
                _oilSheen = SimpleMaterials.Glowing(Make("Oil sheen", SurfaceTextures.OilSheen(), size, size));
            }

            return _oilSheen;
        }

        /// <summary>
        /// A lightning bolt's glow, for a line drawn along the bolt and tinted by its colour: <see cref="Glow"/>'s
        /// texture read only across its middle, so it is bright along the line and fades out to either side, all the
        /// way along.
        /// </summary>
        public static Material Bolt()
        {
            if (_bolt == null)
            {
                _bolt = new Material(Glow())
                {
                    name = "Bolt",
                    mainTextureScale = new Vector2(0f, 1f),
                    mainTextureOffset = new Vector2(0.5f, 0f),
                };
            }

            return _bolt;
        }

        /// <summary>
        /// A Shield's bubble, glowing by each vertex's colour: <see cref="Glow"/>'s texture read only at its middle, so
        /// it is the same everywhere.
        /// </summary>
        public static Material Shield()
        {
            if (_shield == null)
            {
                _shield = new Material(Glow())
                {
                    name = "Shield",
                    mainTextureScale = Vector2.zero,
                    mainTextureOffset = new Vector2(0.5f, 0.5f),
                };
            }

            return _shield;
        }

        private static Texture2D Puff()
        {
            if (_puff == null)
            {
                const int size = SurfaceTextures.SmokeSize;
                _puff = Make("Smoke puff", SurfaceTextures.SmokePuff(), size, size);
            }

            return _puff;
        }

        /// <summary>The tyre marks' texture, shared by the skid marks and the wakes.</summary>
        private static Texture2D Mark()
        {
            if (_mark == null)
            {
                var texture = SurfaceTextures.SkidMark();
                _mark = Make("Skid mark", texture, SurfaceTextures.SkidMarkWidth, SurfaceTextures.SkidMarkHeight);
            }

            return _mark;
        }

        /// <summary>
        /// Sizes <paramref name="floor"/> for the top of a Unity cylinder <paramref name="diameter"/> metres across.
        /// The cylinder spreads its texture once across its top, so this repeats it every few metres instead, centred
        /// so the middle of the top shows the same spot whatever the diameter.
        /// </summary>
        public static void FitDisc(Material floor, float diameter)
        {
            float tiles = diameter / FloorTileMetres;
            floor.mainTextureScale = new Vector2(tiles, tiles);
            floor.mainTextureOffset = new Vector2((1f - tiles) / 2f, (1f - tiles) / 2f);
        }

        /// <summary>
        /// Spreads <paramref name="wall"/>'s panel across the middle <paramref name="shown"/> share of a face, the part
        /// that shows, so its ends meet the next segment's.
        /// </summary>
        public static void FitPanel(Material wall, float shown)
        {
            wall.mainTextureScale = new Vector2(1f / shown, 1f);
            wall.mainTextureOffset = new Vector2((shown - 1f) / 2f / shown, 0f);
        }

        /// <summary>
        /// A new material of water showing <paramref name="texture"/>, kept for <see cref="DriftWater"/>.
        /// </summary>
        private static Material Rippled(Texture2D texture)
        {
            if (_ripples == null)
            {
                const int size = SurfaceTextures.RippleSize;
                _ripples = Make("Ripples", SurfaceTextures.WaterRipples(), size, size, linear: true);
            }

            var material = SimpleMaterials.Water(texture, _ripples, WaterSmoothness, FinerRipples);
            WaterMaterials.Add(material);
            return material;
        }

        /// <summary>
        /// A new material repeating a ground texture of <see cref="SurfaceTextures.GrassSize"/> every
        /// <see cref="GrassTileMetres"/> across a patch <paramref name="width"/> by <paramref name="depth"/> metres.
        /// </summary>
        private static Material Tiled(ref Texture2D texture, string name, Func<byte[]> draw, float width, float depth)
        {
            if (texture == null)
            {
                texture = Make(name, draw(), SurfaceTextures.GrassSize, SurfaceTextures.GrassSize);
            }

            var material = SimpleMaterials.Textured(texture);
            material.mainTextureScale = new Vector2(width / GrassTileMetres, depth / GrassTileMetres);
            return material;
        }

        private static Texture2D Floor(ref Texture2D texture, string name, Func<byte[]> draw)
        {
            if (texture == null)
            {
                texture = Make(name, draw(), SurfaceTextures.FloorSize, SurfaceTextures.FloorSize);
            }

            return texture;
        }

        private static Material TiledEvery(Texture2D texture, float metres)
        {
            var material = SimpleMaterials.Textured(texture);
            material.mainTextureScale = new Vector2(1f / metres, 1f / metres);
            return material;
        }

        private static Material Panel(ref Material material, string name, Func<byte[]> draw)
        {
            if (material == null)
            {
                var panel = Make(name, draw(), SurfaceTextures.PanelWidth, SurfaceTextures.PanelHeight);
                material = SimpleMaterials.Textured(panel);
            }

            return material;
        }

        /// <summary>
        /// A texture of <paramref name="rgba"/>: colours, or data such as a normal map's if <paramref name="linear"/>,
        /// which the GPU must read as it is rather than as colours to light.
        /// </summary>
        private static Texture2D Make(string name, byte[] rgba, int width, int height, bool linear = false)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: true, linear: linear)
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
