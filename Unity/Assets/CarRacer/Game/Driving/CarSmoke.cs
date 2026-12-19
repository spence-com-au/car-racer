using CarRacer.Core.Art;
using CarRacer.Core.Physics;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRacer.Game.Driving
{
    /// <summary>
    /// Smoke from a damaged car (design doc §4), so everyone can see who is hurting: thin pale wisps at light damage,
    /// thick dark billows at heavy damage or while wrecked. Unity's particle system draws it as soft puffs facing the
    /// camera, rising off the bonnet. The puffs are left in the world, so a moving car trails a plume: each keeps a little
    /// of the car's speed, slows in the air, swells, turns and wanders as it rises on a light breeze, and thins away.
    /// Whoever owns the car sets <see cref="Level"/> each frame.
    /// </summary>
    public sealed class CarSmoke : MonoBehaviour
    {
        /// <summary>The most puffs a car has at once: heavy smoke at top speed needs about 70.</summary>
        private const int MaxPuffs = 80;

        /// <summary>Where the puffs rise from: this high off the ground, and this share of the car's half length ahead.</summary>
        private const float BonnetHeight = 0.7f;

        private const float BonnetShare = 0.5f;

        /// <summary>How much of the car's speed a puff keeps, and how quickly the air takes that away (per second).</summary>
        private const float CarriedShare = 0.25f;

        private const float Drag = 1.5f;

        /// <summary>
        /// The pull on each puff in m/s², up and across the world: with <see cref="Drag"/>, a puff rises at 0.8 m/s and
        /// drifts at under 0.3 m/s.
        /// </summary>
        private static readonly Vector3 Lift = new Vector3(0.35f, 1.2f, 0.2f);

        private static readonly Look Light = new Look(new Color(0.8f, 0.8f, 0.82f, 0.4f), 6f, 0.3f, 1.8f, 1.4f);
        private static readonly Look Heavy = new Look(new Color(0.2f, 0.19f, 0.18f, 0.7f), 12f, 0.6f, 2.4f, 2.2f);

        private static Material _material;

        private ParticleSystem _puffs;
        private Transform _visual;
        private int _level;

        /// <summary>0 for no smoke, 1 for light, 2 for heavy.</summary>
        public int Level
        {
            get => _level;
            set
            {
                if (value != _level)
                {
                    _level = value;
                    Show(value);
                }
            }
        }

        /// <summary>The outline of the car's body, which places its bonnet.</summary>
        public Footprint Footprint { get; set; } = Footprint.Car;

        /// <param name="visual">The car's body, whose turn places its bonnet.</param>
        public static CarSmoke Build(Transform car, Transform visual, Footprint footprint)
        {
            var smoke = car.gameObject.AddComponent<CarSmoke>();
            smoke._visual = visual;
            smoke.Footprint = footprint;
            var emitter = new GameObject("Smoke");
            emitter.transform.SetParent(car, false);
            smoke._puffs = Puffs(emitter);
            smoke.Show(0);
            return smoke;
        }

        private void Update()
        {
            // The emitter hangs under the car, so it moves with the car wherever this frame puts it; only its place on the
            // body comes from the body's turn, which may be a frame behind.
            var bonnet = _visual.TransformPoint(new Vector3(0f, BonnetHeight, Footprint.HalfLength * BonnetShare));
            _puffs.transform.localPosition = transform.InverseTransformPoint(bonnet);
        }

        private void Show(int level)
        {
            var emission = _puffs.emission;
            if (level <= 0)
            {
                emission.rateOverTime = 0f;
                emission.rateOverDistance = 0f;
                return;
            }

            var look = level >= 2 ? Heavy : Light;
            emission.rateOverTime = look.PerSecond;
            emission.rateOverDistance = look.PerMetre;
            var main = _puffs.main;
            main.startColor = look.Colour;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f * look.Seconds, 1.2f * look.Seconds);
            main.startSize = new ParticleSystem.MinMaxCurve(0.75f * look.Size, 1.25f * look.Size);
        }

        /// <summary>A particle system on <paramref name="emitter"/> that puffs smoke, emitting nothing until shown.</summary>
        private static ParticleSystem Puffs(GameObject emitter)
        {
            var puffs = emitter.AddComponent<ParticleSystem>();
            var main = puffs.main;
            main.loop = true;
            main.maxParticles = MaxPuffs;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.emitterVelocityMode = ParticleSystemEmitterVelocityMode.Transform;
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);

            // Keep the plume drifting while no camera sees it, so it hasn't stopped mid-air when one turns back to it.
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

            var shape = puffs.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.25f;

            var carried = puffs.inheritVelocity;
            carried.enabled = true;
            carried.mode = ParticleSystemInheritVelocityMode.Initial;
            carried.curve = CarriedShare;

            var air = puffs.limitVelocityOverLifetime;
            air.enabled = true;
            air.limit = 30f;
            air.drag = Drag;
            air.multiplyDragByParticleSize = false;
            air.multiplyDragByParticleVelocity = false;

            var lift = puffs.forceOverLifetime;
            lift.enabled = true;
            lift.space = ParticleSystemSimulationSpace.World;
            lift.x = Lift.x;
            lift.y = Lift.y;
            lift.z = Lift.z;

            var eddies = puffs.noise;
            eddies.enabled = true;
            eddies.strength = 0.5f;
            eddies.frequency = 0.6f;
            eddies.scrollSpeed = 0.3f;
            eddies.quality = ParticleSystemNoiseQuality.Medium;

            // Each puff swells quickly at first, then more slowly, to its full start size.
            var swell = puffs.sizeOverLifetime;
            swell.enabled = true;
            swell.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.25f, 1.5f, 1.5f), new Keyframe(1f, 1f, 0f, 0f)));

            var turn = puffs.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);

            // Each puff appears quickly, then thins away, paling as it spreads.
            var thin = new Gradient();
            thin.SetKeys(
                new[] { new GradientColorKey(new Color(0.8f, 0.8f, 0.8f), 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.55f, 0.5f), new GradientAlphaKey(0f, 1f) });
            var fade = puffs.colorOverLifetime;
            fade.enabled = true;
            fade.color = thin;

            var renderer = emitter.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = PuffMaterial();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            // A puff the chase camera flies through would otherwise fill the screen, and every layer of it costs a phone.
            renderer.maxParticleSize = 0.35f;
            return puffs;
        }

        private static Material PuffMaterial()
        {
            if (_material == null)
            {
                const int size = SurfaceTextures.SmokeSize;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: true)
                {
                    name = "Smoke puff",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
                texture.SetPixelData(SurfaceTextures.SmokePuff(), 0);
                texture.Apply(updateMipmaps: true, makeNoLongerReadable: true);
                _material = SimpleMaterials.Blended(texture);
            }

            return _material;
        }

        /// <summary>
        /// How one level of smoke looks: the puffs' colour and opacity, how many come a second and a metre driven, and
        /// about how long each lasts and how big it grows.
        /// </summary>
        private readonly struct Look
        {
            public readonly Color Colour;
            public readonly float PerSecond;
            public readonly float PerMetre;
            public readonly float Seconds;
            public readonly float Size;

            public Look(Color colour, float perSecond, float perMetre, float seconds, float size)
            {
                Colour = colour;
                PerSecond = perSecond;
                PerMetre = perMetre;
                Seconds = seconds;
                Size = size;
            }
        }
    }
}
