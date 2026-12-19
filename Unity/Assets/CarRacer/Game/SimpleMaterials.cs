using System.Collections.Generic;
using UnityEngine;

namespace CarRacer.Game
{
    /// <summary>
    /// Flat-coloured and textured materials, and collider-free primitive parts for placeholder geometry.
    /// </summary>
    public static class SimpleMaterials
    {
        /// <summary>
        /// A cheap lit shader that is always in the build: <c>ProjectConfigurator</c> adds it to the
        /// always-included shaders. A build only keeps shaders that some asset references, so the
        /// default primitive material's Standard shader was stripped and everything rendered pink.
        /// </summary>
        public const string ShaderName = "Legacy Shaders/Diffuse";

        /// <summary>
        /// The cars' shader: <see cref="ShaderName"/>'s lighting plus a highlight from the sun, as strong as the
        /// texture's alpha says (<c>PaintRecolour.Gloss</c>). Always included in builds too.
        /// </summary>
        public const string GlossyShaderName = "Legacy Shaders/Specular";

        /// <summary>
        /// The tyre marks' shader: it darkens what is already drawn by its vertices' colour, as strongly as their alpha
        /// and the texture's say, and fades out into the fog. Always included in builds too.
        /// </summary>
        public const string DarkeningShaderName = "Legacy Shaders/Particles/Multiply";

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
        /// A new material showing <paramref name="texture"/> untinted and glossy where its alpha is high, with a
        /// <paramref name="highlight"/>-coloured highlight from the sun, tighter the higher <paramref name="shininess"/> (0.03–1).
        /// </summary>
        public static Material Glossy(Texture2D texture, Color highlight, float shininess)
        {
            var material = new Material(Template(GlossyShaderName)) { name = texture.name, color = Color.white, mainTexture = texture };
            material.SetColor("_SpecColor", highlight);
            material.SetFloat("_Shininess", shininess);
            return material;
        }

        private static Material Template(string shaderName)
        {
            if (Templates.TryGetValue(shaderName, out var template) && template != null)
            {
                return template;
            }

            var shader = Shader.Find(shaderName);
            if (shader != null)
            {
                template = new Material(shader);
            }
            else if (shaderName != ShaderName)
            {
                Debug.LogError($"Shader '{shaderName}' is missing from the build; falling back to '{ShaderName}'.");
                template = Template(ShaderName);
            }
            else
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
