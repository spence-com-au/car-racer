using System.Collections.Generic;
using UnityEngine;

namespace CarRacer.Game
{
    /// <summary>
    /// Flat-coloured and textured materials, and collider-free primitive parts for placeholder geometry, for the
    /// Universal Render Pipeline to draw. A build keeps only the shaders and shader variants its assets use, and these
    /// materials are made in code, so <c>RenderPipelineSetup</c> saves a template of each shader's into the build's
    /// resources (<see cref="NewTemplate"/>).
    /// </summary>
    public static class SimpleMaterials
    {
        /// <summary>A cheap lit shader: the sun and the sky light it, with no highlight.</summary>
        public const string ShaderName = "Universal Render Pipeline/Simple Lit";

        /// <summary>
        /// The cars' shader, physically based: the paint catches the sun and the tyres barely do, as the texture's
        /// alpha says how smooth each part is (<c>PaintRecolour.Gloss</c>).
        /// </summary>
        public const string GlossyShaderName = "Universal Render Pipeline/Lit";

        /// <summary>
        /// The tyre marks' shader: it darkens what is already drawn by its vertices' colour, as strongly as their alpha
        /// and the texture's say, and fades out into the fog. It is the built-in pipeline's, which URP draws as an
        /// unlit pass: URP's own particle shader multiplies the same way but needs its blend set up by hand.
        /// </summary>
        public const string DarkeningShaderName = "Legacy Shaders/Particles/Multiply";

        /// <summary>
        /// The smoke's shader: it blends its particles' colour, times the texture's, over what is already drawn, as
        /// strongly as their alpha says, unlit and fading into the fog. It is the built-in pipeline's too, for the same
        /// reason as <see cref="DarkeningShaderName"/>.
        /// </summary>
        public const string BlendedShaderName = "Legacy Shaders/Particles/Alpha Blended";

        /// <summary>
        /// Fire's and sparks' shader: it adds its particles' colour, times the texture's and as strongly as their
        /// alpha says, to what is already drawn, so they glow. It is the built-in pipeline's too, for the same reason
        /// as <see cref="DarkeningShaderName"/>.
        /// </summary>
        public const string GlowingShaderName = "Legacy Shaders/Particles/Additive";

        /// <summary>Every shader these materials use.</summary>
        public static readonly string[] ShaderNames =
        {
            ShaderName,
            GlossyShaderName,
            DarkeningShaderName,
            BlendedShaderName,
            GlowingShaderName,
        };

        private static readonly Dictionary<Color, Material> Cache = new Dictionary<Color, Material>();
        private static readonly Dictionary<string, Material> Templates = new Dictionary<string, Material>();

        public static Material Get(Color colour)
        {
            if (Cache.TryGetValue(colour, out var material) && material != null)
            {
                return material;
            }

            material = new Material(Template(ShaderName)) { name = "Colour " + ColorUtility.ToHtmlStringRGB(colour), color = colour };
            Cache[colour] = material;
            return material;
        }

        /// <summary>A new material showing <paramref name="texture"/> untinted, e.g. a track's asphalt.</summary>
        public static Material Textured(Texture2D texture) =>
            new Material(Template(ShaderName)) { name = texture.name, color = Color.white, mainTexture = texture };

        /// <summary>
        /// A new material that darkens what is drawn under it by its vertices' colour, as strongly as their alpha and
        /// <paramref name="texture"/>'s say, e.g. the tyre marks.
        /// </summary>
        public static Material Darkening(Texture2D texture) =>
            new Material(Template(DarkeningShaderName)) { name = texture.name, mainTexture = texture };

        /// <summary>
        /// A new material that blends <paramref name="texture"/>, tinted by its vertices' colour, over what is drawn
        /// under it, as strongly as their alpha and the texture's say, e.g. the smoke.
        /// </summary>
        public static Material Blended(Texture2D texture) =>
            new Material(Template(BlendedShaderName)) { name = texture.name, mainTexture = texture };

        /// <summary>
        /// A new material that adds <paramref name="texture"/>, tinted by its vertices' colour, to what is drawn under
        /// it, as strongly as their alpha and the texture's say, e.g. an explosion's fire.
        /// </summary>
        public static Material Glowing(Texture2D texture) =>
            new Material(Template(GlowingShaderName)) { name = texture.name + " glowing", mainTexture = texture };

        /// <summary>
        /// A new material showing <paramref name="texture"/> untinted, as smooth as <paramref name="smoothness"/> (0–1)
        /// where its alpha is 1 and rougher where it is lower.
        /// </summary>
        public static Material Glossy(Texture2D texture, float smoothness)
        {
            var material = new Material(Template(GlossyShaderName)) { name = texture.name, color = Color.white, mainTexture = texture };
            material.SetFloat("_Smoothness", smoothness);
            return material;
        }

        /// <summary>
        /// A material of <paramref name="shaderName"/>'s set up as all of this class's are, or null if the shader is
        /// missing. A material made in code gets no keywords from its properties, as one made in the editor's material
        /// inspector would, so this turns on the ones it needs.
        /// </summary>
        public static Material NewTemplate(string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null)
            {
                return null;
            }

            var material = new Material(shader) { name = shaderName };
            if (shaderName == GlossyShaderName)
            {
                material.SetFloat("_Metallic", 0f);
                material.SetFloat("_SmoothnessTextureChannel", 1f);
                material.EnableKeyword("_SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A");

                // Nothing draws a reflection of a sky made in code, so the paint reflects the ambient light's colour.
                material.SetFloat("_EnvironmentReflections", 0f);
                material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            }

            return material;
        }

        private static Material Template(string shaderName)
        {
            if (Templates.TryGetValue(shaderName, out var template) && template != null)
            {
                return template;
            }

            template = NewTemplate(shaderName);
            if (template == null && shaderName != ShaderName)
            {
                Debug.LogError($"Shader '{shaderName}' is missing from the build; falling back to '{ShaderName}'.");
                template = Template(ShaderName);
            }
            else if (template == null)
            {
                Debug.LogError($"Shader '{ShaderName}' is missing from the build; falling back to the default material.");
                var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
                template = probe.GetComponent<Renderer>().sharedMaterial;
                Object.DestroyImmediate(probe);
            }

            Templates[shaderName] = template;
            return template;
        }

        /// <summary>A primitive shape for show only (no collider), parented under <paramref name="parent"/>.</summary>
        public static Transform Part(PrimitiveType type, Transform parent, Vector3 localPosition, Vector3 localScale, Material material)
        {
            var part = GameObject.CreatePrimitive(type);

            // The collider can be missing if a build strips its class (see link.xml); there's nothing to remove then.
            var collider = part.GetComponent<Collider>();
            if (collider != null)
            {
                Object.DestroyImmediate(collider);
            }

            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localScale = localScale;
            part.GetComponent<Renderer>().sharedMaterial = material;
            return part.transform;
        }
    }
}
