using CarRacer.Game;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CarRacer.Editor
{
    /// <summary>
    /// Sets the project up to draw with the Universal Render Pipeline (design doc §14), from code like the rest of
    /// <see cref="ProjectConfigurator"/>: the pipeline and renderer assets, and a template of each shader's
    /// <see cref="SimpleMaterials"/> for builds. They go under <see cref="Folder"/>, which isn't committed: every build
    /// makes them afresh.
    /// </summary>
    public static class RenderPipelineSetup
    {
        public const string Folder = "Assets/Rendering";
        public const string PipelinePath = Folder + "/Pipeline.asset";
        public const string RendererPath = Folder + "/Renderer.asset";

        /// <summary>
        /// Where the material templates go. A build keeps only the shaders and shader variants its assets use, and
        /// builds take everything in a Resources folder, so a template there keeps each shader that
        /// <see cref="SimpleMaterials"/> makes materials from in code, with the keywords it turns on.
        /// </summary>
        public const string TemplateFolder = Folder + "/Resources";

        public static void Apply()
        {
            EnsureFolder("Assets", "Rendering");
            EnsureFolder(Folder, "Resources");
            GraphicsSettings.defaultRenderPipeline = Pipeline();
            foreach (string shaderName in SimpleMaterials.ShaderNames)
            {
                SaveTemplate(shaderName);
            }
        }

        public static string TemplatePath(string shaderName) => $"{TemplateFolder}/{shaderName.Replace('/', ' ')}.mat";

        private static UniversalRenderPipelineAsset Pipeline()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, RendererPath);
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }

            // GraphicsQuality sets the rest by quality level as the game runs, but these only the editor can set. The
            // sun's shadows, soft ones included, are supported so that builds keep their shader variants; the quality
            // level then turns them down or off. Nothing else lights the scene, and nothing needs HDR's bandwidth.
            var settings = new SerializedObject(pipeline);
            settings.FindProperty("m_MainLightShadowsSupported").boolValue = true;
            settings.FindProperty("m_AnyShadowsSupported").boolValue = true;
            settings.FindProperty("m_SoftShadowsSupported").boolValue = true;
            settings.FindProperty("m_AdditionalLightsRenderingMode").intValue = (int)LightRenderingMode.Disabled;
            settings.FindProperty("m_SupportsHDR").boolValue = false;
            settings.ApplyModifiedPropertiesWithoutUndo();
            return pipeline;
        }

        private static void SaveTemplate(string shaderName)
        {
            string path = TemplatePath(shaderName);
            AssetDatabase.DeleteAsset(path);
            var template = SimpleMaterials.NewTemplate(shaderName);
            if (template == null)
            {
                Debug.LogError($"Couldn't find shader '{shaderName}' to keep in builds.");
                return;
            }

            AssetDatabase.CreateAsset(template, path);
        }

        private static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder($"{parent}/{name}"))
            {
                AssetDatabase.CreateFolder(parent, name);
            }
        }
    }
}
