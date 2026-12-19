using CarRacer.Core.Platform;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using QualityLevel = CarRacer.Core.Platform.QualityLevel;

namespace CarRacer.Game.Platform
{
    /// <summary>
    /// Applies the quality level (design doc §14): picked automatically from the GPU and memory
    /// (<see cref="QualityPresets"/>) unless the player has chosen one in the main menu. It sets the render pipeline's
    /// resolution as a share of the screen's, which leaves the UI sharp, its MSAA level and the sun's shadows.
    /// </summary>
    public static class GraphicsQuality
    {
        public const string ChoiceKey = "quality";

        /// <summary>The player's choice: -1 for automatic, or a <see cref="QualityLevel"/>.</summary>
        public static int Choice
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(ChoiceKey, -1), -1, (int)QualityLevel.High);
            private set => PlayerPrefs.SetInt(ChoiceKey, value);
        }

        /// <summary>The level automatic picks on this phone.</summary>
        public static QualityLevel Automatic => QualityPresets.Pick(SystemInfo.graphicsDeviceName, SystemInfo.systemMemorySize);

        public static QualityLevel Current => Choice < 0 ? Automatic : (QualityLevel)Choice;

        /// <summary>For the menu button, e.g. "Graphics: auto (Low)".</summary>
        public static string Label => Choice < 0 ? $"Graphics: auto ({Automatic})" : $"Graphics: {Current}";

        /// <summary>Steps through auto, Low, Medium and High, and applies the new level.</summary>
        public static void Cycle()
        {
            Choice = Choice >= (int)QualityLevel.High ? -1 : Choice + 1;
            Apply();
        }

        /// <summary>
        /// The sun's shadows at the current level, which <see cref="Apply"/> also sets on the sun there is.
        /// </summary>
        public static LightShadows SunShadows => QualityPresets.For(Current).Shadows switch
        {
            ShadowLevel.Soft => LightShadows.Soft,
            ShadowLevel.Hard => LightShadows.Hard,
            _ => LightShadows.None,
        };

        public static void Apply()
        {
            var values = QualityPresets.For(Current);
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Enable;
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline)
            {
                pipeline.renderScale = values.RenderScale;
                pipeline.msaaSampleCount = Mathf.Max(1, values.Msaa);
                pipeline.shadowDistance = values.ShadowDistance;
                pipeline.mainLightShadowmapResolution = values.Shadows == ShadowLevel.Soft ? 2048 : 1024;

                // Phones draw a single cascade; the editor and desktop players match them.
                pipeline.shadowCascadeCount = 1;
            }

            if (RenderSettings.sun != null)
            {
                RenderSettings.sun.shadows = SunShadows;
            }
        }
    }
}
