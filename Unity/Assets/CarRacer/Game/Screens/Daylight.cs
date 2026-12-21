using CarRacer.Core.Art;
using CarRacer.Core.Track;
using CarRacer.Game.Platform;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRacer.Game.Screens
{
    /// <summary>
    /// A clear afternoon over the tracks and arenas (design doc §13): a procedural sky with the sun in it, a warm sun
    /// that casts shadows as far as the quality level allows (<see cref="Platform.GraphicsQuality"/>), light from the
    /// sky above and the grass below, and a haze that thickens with distance, so the far grass fades into the horizon
    /// rather than ending at an edge. Out at the space tracks (<see cref="SpaceRules"/>) the sky is
    /// <see cref="SpaceSky"/>'s, the light the same sun's but whiter, with only a dim glow from all round and no haze.
    /// In Tag the city's <see cref="CityLook"/> tints the sun, the light from all round, the haze and the sky, and
    /// sets how high the sun stands. Unity's lighting settings are global, so this sets them for the whole app; the
    /// menus draw nothing far enough away for the haze to show.
    /// </summary>
    public static class Daylight
    {
        /// <summary>Only code asks for the skies' shaders, so <c>ProjectConfigurator</c> includes them.</summary>
        public const string SkyShaderName = "Skybox/Procedural";

        public const string SpaceSkyShaderName = "Skybox/Panoramic";

        /// <summary>
        /// How the haze thickens. A build keeps this mode's fog variants and no others (<c>ProjectConfigurator</c>):
        /// automatic stripping keeps only the fog the build's scenes use, and the haze is turned on from code.
        /// </summary>
        public const FogMode Haze = FogMode.Exponential;

        /// <summary>A third of the light is lost to the haze 80 m away, and nine tenths 460 m away.</summary>
        private const float HazeDensity = 0.005f;

        private static readonly Color SunColour = new Color(1f, 0.95f, 0.86f);
        private static readonly Color HazeColour = new Color(0.74f, 0.81f, 0.89f);
        private static readonly Color SkyLight = new Color(0.56f, 0.66f, 0.82f);
        private static readonly Color HorizonLight = new Color(0.62f, 0.64f, 0.62f);
        private static readonly Color GroundLight = new Color(0.3f, 0.32f, 0.24f);

        /// <summary>Below the horizon the sky shows where the grass runs out, so it is the grass seen through the haze.</summary>
        private static readonly Color DistantGround = new Color(0.4f, 0.47f, 0.38f);

        /// <summary>Above one half a channel scatters more, so this tints the sky a deeper blue than Unity's default grey.</summary>
        private static readonly Color SkyTint = new Color(0.45f, 0.5f, 0.62f);

        private static readonly Color SpaceSunColour = new Color(1f, 0.98f, 0.94f);
        private static readonly Color SpaceSkyLight = new Color(0.32f, 0.32f, 0.46f);
        private static readonly Color SpaceHorizonLight = new Color(0.26f, 0.24f, 0.36f);
        private static readonly Color SpaceGroundLight = new Color(0.18f, 0.15f, 0.26f);

        private static Material _sky;
        private static Material _spaceSky;
        private static bool _inSpace;
        private static CityLook _city;

        /// <summary>Puts the sun under <paramref name="parent"/>, and sets the sky, the ambient light and the haze.</summary>
        public static void Set(Transform parent)
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.1f;

            sun.shadows = GraphicsQuality.SunShadows;
            sun.shadowStrength = 0.8f;
            sun.transform.SetParent(parent, false);
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fogMode = Haze;
            RenderSettings.fogDensity = HazeDensity;
            _inSpace = false;
            _city = null;
            Apply(false);
        }

        /// <summary>
        /// Draws the sky behind everything <paramref name="camera"/> sees, or the haze's colour if the sky's shader is
        /// missing; and draws space's sky now, so going out there later doesn't stall.
        /// </summary>
        public static void Show(Camera camera)
        {
            camera.clearFlags = RenderSettings.skybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            camera.backgroundColor = HazeColour;
            SpaceSkyMaterial();
        }

        /// <summary>Lights the world as space while the camera at <paramref name="cameraPosition"/> is there.</summary>
        public static void Follow(Vector3 cameraPosition)
        {
            bool space = SpaceRules.Contains(cameraPosition.ToCore());
            if (space != _inSpace)
            {
                _inSpace = space;
                Apply(space);
            }
        }

        /// <summary>
        /// Lights the world as <paramref name="city"/> looks while Tag is in it, or with null as the afternoon again.
        /// </summary>
        public static void InCity(CityLook city)
        {
            if (city != _city)
            {
                _city = city;
                Apply(_inSpace);
            }
        }

        private static void Apply(bool space)
        {
            var look = !space && _city != null ? _city : CityLook.Afternoon;
            var ambient = look.Ambient.ToColour();
            var sky = Sky();
            if (sky != null)
            {
                sky.SetColor("_SkyTint", SkyTint * look.Sky.ToColour());
            }

            var spaceSky = space ? SpaceSkyMaterial() : null;
            RenderSettings.skybox = spaceSky != null ? spaceSky : sky;
            RenderSettings.sun.color = space ? SpaceSunColour : SunColour * look.Sun.ToColour();
            RenderSettings.sun.transform.rotation = Quaternion.Euler(look.SunPitch, SpaceSky.SunYaw, 0f);
            RenderSettings.ambientSkyColor = space ? SpaceSkyLight : SkyLight * ambient;
            RenderSettings.ambientEquatorColor = space ? SpaceHorizonLight : HorizonLight * ambient;
            RenderSettings.ambientGroundColor = space ? SpaceGroundLight : GroundLight * ambient;
            RenderSettings.fogColor = HazeColour * look.Haze.ToColour();
            RenderSettings.fog = !space;
        }

        private static Material Sky()
        {
            if (_sky == null)
            {
                var shader = Shader.Find(SkyShaderName);
                if (shader == null)
                {
                    Debug.LogError($"Shader '{SkyShaderName}' is missing from the build; the sky will be plain.");
                    return null;
                }

                _sky = new Material(shader) { name = "Sky" };

                // A material made in code doesn't turn on its enum's keyword, so without this the sky has no sun.
                _sky.SetFloat("_SunDisk", 1f);
                _sky.EnableKeyword("_SUNDISK_SIMPLE");
                _sky.SetFloat("_SunSize", 0.035f);
                _sky.SetFloat("_AtmosphereThickness", 1f);
                _sky.SetFloat("_Exposure", 1.3f);
                _sky.SetColor("_GroundColor", DistantGround);
            }

            return _sky;
        }

        /// <summary>
        /// <see cref="SpaceSky"/>'s panorama on Unity's panoramic skybox, which maps one the way it is drawn. It has no
        /// mipmaps: the skybox reads it at a jump in u where it wraps, which would pick the smallest and draw a seam.
        /// </summary>
        private static Material SpaceSkyMaterial()
        {
            if (_spaceSky == null)
            {
                var shader = Shader.Find(SpaceSkyShaderName);
                if (shader == null)
                {
                    Debug.LogError($"Shader '{SpaceSkyShaderName}' is missing from the build; space has Earth's sky.");
                    return null;
                }

                var panorama = new Texture2D(SpaceSky.Width, SpaceSky.Height, TextureFormat.RGBA32, mipChain: false)
                {
                    name = "Space",
                    wrapModeU = TextureWrapMode.Repeat,
                    wrapModeV = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
                panorama.SetPixelData(SpaceSky.Draw(), 0);
                panorama.Apply(updateMipmaps: false, makeNoLongerReadable: true);
                _spaceSky = new Material(shader) { name = "Space sky", mainTexture = panorama };
            }

            return _spaceSky;
        }
    }
}
