using CarRacer.Game.Arenas;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRacer.Game
{
    /// <summary>
    /// How the game's smoke, fire, sparks and dust behave and are drawn, shared by a damaged car's smoke and what items
    /// throw about: the air slowing and lifting each particle, eddies wandering it, and each swelling, turning and
    /// fading over its life.
    /// </summary>
    internal static class ParticleSetup
    {
        /// <summary>
        /// Slows each particle as the air would, <paramref name="perSecond"/> of its speed a second (exponential). The
        /// speed limit is one no particle reaches, so only the drag slows them.
        /// </summary>
        public static void Drag(ParticleSystem particles, float perSecond)
        {
            var air = particles.limitVelocityOverLifetime;
            air.enabled = true;
            air.limit = 100f;
            air.drag = perSecond;
            air.multiplyDragByParticleSize = false;
            air.multiplyDragByParticleVelocity = false;
        }

        /// <summary>A steady pull on each particle, in m/s² across the world: hot air rising, or a breeze.</summary>
        public static void Force(ParticleSystem particles, Vector3 pull)
        {
            var force = particles.forceOverLifetime;
            force.enabled = true;
            force.space = ParticleSystemSimulationSpace.World;
            force.x = pull.x;
            force.y = pull.y;
            force.z = pull.z;
        }

        /// <summary>Wanders each particle on slow eddies, as smoke does.</summary>
        public static void Eddies(ParticleSystem particles)
        {
            var eddies = particles.noise;
            eddies.enabled = true;
            eddies.strength = 0.5f;
            eddies.frequency = 0.6f;
            eddies.scrollSpeed = 0.3f;
            eddies.quality = ParticleSystemNoiseQuality.Medium;
        }

        /// <summary>Swells each particle from <paramref name="from"/> of its size, quickly at first, to full.</summary>
        public static void Grow(ParticleSystem particles, float from)
        {
            var swell = particles.sizeOverLifetime;
            swell.enabled = true;
            var growth = new AnimationCurve(
                new Keyframe(0f, from, 1.5f, 1.5f),
                new Keyframe(1f, 1f, 0f, 0f));
            swell.size = new ParticleSystem.MinMaxCurve(1f, growth);
        }

        /// <summary>Turns each particle at random, up to <paramref name="most"/> radians a second either way.</summary>
        public static void Spin(ParticleSystem particles, float most)
        {
            var turn = particles.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-most, most);
        }

        /// <summary>
        /// Tints each particle by <paramref name="colours"/> and fades it by <paramref name="alphas"/> as it ages.
        /// </summary>
        public static void Fade(ParticleSystem particles, GradientColorKey[] colours, GradientAlphaKey[] alphas)
        {
            var gradient = new Gradient();
            gradient.SetKeys(colours, alphas);
            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            fade.color = gradient;
        }

        /// <summary>
        /// The particles' own colour, times <paramref name="from"/> at first and <paramref name="to"/> at last.
        /// </summary>
        public static GradientColorKey[] Shades(float from, float to) => new[]
        {
            new GradientColorKey(new Color(from, from, from), 0f),
            new GradientColorKey(new Color(to, to, to), 1f),
        };

        public static GradientAlphaKey[] Alphas(params (float Alpha, float Time)[] keys)
        {
            var alphas = new GradientAlphaKey[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                alphas[i] = new GradientAlphaKey(keys[i].Alpha, keys[i].Time);
            }

            return alphas;
        }

        /// <summary>
        /// A jet of flame from a new emitter under <paramref name="parent"/>, blowing out along the emitter's +Z: a
        /// flickering stream of <paramref name="perSecond"/> glowing puffs a second, each about
        /// <paramref name="size"/> across, that shoots a metre out and shrinks as it cools through
        /// <paramref name="colours"/>. The puffs move in the emitter's own space, so the flame stays on its nozzle
        /// however fast that goes, as a jet's does.
        /// </summary>
        public static ParticleSystem Jet(
            Transform parent, string name, float size, float perSecond, GradientColorKey[] colours)
        {
            var emitter = new GameObject(name);
            emitter.transform.SetParent(parent, false);
            var jet = emitter.AddComponent<ParticleSystem>();
            var main = jet.main;
            main.loop = true;
            main.maxParticles = 40;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.06f, 0.12f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 12f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.8f * size, 1.2f * size);

            var emission = jet.emission;
            emission.rateOverTime = perSecond;

            var shape = jet.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 4f;
            shape.radius = 0.05f;

            var shrink = jet.sizeOverLifetime;
            shrink.enabled = true;
            shrink.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
            Fade(jet, colours, Alphas((1f, 0f), (0f, 1f)));
            Draw(jet, Surfaces.Glow(), 0.4f).sortingOrder = 2;
            return jet;
        }

        /// <summary>
        /// Draws each particle as a quad of <paramref name="material"/> facing the camera, sorted far to near, never
        /// bigger than <paramref name="mostOfScreen"/> of the screen: a puff the chase camera flies through would
        /// otherwise fill it, and every layer of it costs a phone.
        /// </summary>
        public static ParticleSystemRenderer Draw(ParticleSystem particles, Material material, float mostOfScreen)
        {
            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.maxParticleSize = mostOfScreen;
            return renderer;
        }
    }
}
