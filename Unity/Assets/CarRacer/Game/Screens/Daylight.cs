using UnityEngine;
using UnityEngine.Rendering;

namespace CarRacer.Game.Screens
{
    /// <summary>
    /// A clear afternoon over the tracks and arenas (design doc §13): a procedural sky with the sun in it, a warm sun
    /// that casts shadows as far as the quality level allows (<see cref="Platform.GraphicsQuality"/>), light from the
    /// sky above and the grass below, and a haze that thickens with distance, so the far grass fades into the horizon
    /// rather than ending at an edge. Unity's lighting settings are global, so this sets them for the whole app; the
    /// menus draw nothing far enough away for the haze to show.
    /// </summary>
    public static class Daylight
    {
        /// <summary>Only code asks for it, so <c>ProjectConfigurator</c> adds it to the always-included shaders.</summary>
        public const string SkyShaderName = "Skybox/Procedural";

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

        private static Material _sky;

        /// <summary>Puts the sun under <paramref name="parent"/>, and sets the sky, the ambient light and the haze.</summary>
        public static void Set(Transform parent)
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = SunColour;
            sun.intensity = 1.1f;

            // Soft, but the quality level has the last word: hard ones, or none.
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.8f;
            sun.transform.SetParent(parent, false);
            sun.transform.rotation = Quaternion.Euler(40f, -30f, 0f);

            RenderSettings.sun = sun;
            RenderSettings.skybox = Sky();
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = SkyLight;
            RenderSettings.ambientEquatorColor = HorizonLight;
            RenderSettings.ambientGroundColor = GroundLight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = Haze;
            RenderSettings.fogColor = HazeColour;
            RenderSettings.fogDensity = HazeDensity;
        }

        /// <summary>Draws the sky behind everything <paramref name="camera"/> sees, or the haze's colour if the sky's shader is missing.</summary>
        public static void Show(Camera camera)
        {
            camera.clearFlags = RenderSettings.skybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            camera.backgroundColor = HazeColour;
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
                _sky.SetColor("_SkyTint", SkyTint);
                _sky.SetColor("_GroundColor", DistantGround);
            }

            return _sky;
        }
    }
}
