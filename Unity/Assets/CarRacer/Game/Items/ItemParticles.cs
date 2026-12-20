using CarRacer.Game.Arenas;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRacer.Game.Items
{
    /// <summary>
    /// The fire, smoke, sparks, flung dirt and dust that items throw about (design doc §8). A few particle systems
    /// hold every burst, each emitted where it happens and left in the world to play out while the cars drive on, so
    /// an explosion costs no new objects. Each system's particles all behave alike over their lives, which are set as
    /// each is emitted: a fireball's flames billow out and burn from white through orange to dark red as they rise;
    /// its smoke thickens as the flames die, then climbs, swells and thins on the breeze; its sparks streak out and arc
    /// down; and clods of dirt tumble up and fall back. A Shockwave throws a ring of dust out across the ground, a
    /// rocket leaves a pale trail of exhaust, a car splashes through oil and bursts a tyre on Nails, and lightning
    /// flashes where it strikes.
    /// </summary>
    public sealed class ItemParticles
    {
        /// <summary>How hard the air slows the dust a Shockwave throws out (per second, exponential).</summary>
        private const float DustDrag = 4f;

        /// <summary>A rocket's exhaust leaves a puff every this many metres, so its trail stays joined.</summary>
        private const float ExhaustSpacing = 0.7f;

        /// <summary>A rocket this far from where it was last drawn has jumped, not flown: no trail.</summary>
        private const float MaxExhaustGap = 15f;

        /// <summary>A Bomb's burning fuse throws this many sparks a second.</summary>
        private const float FuseSparksPerSecond = 40f;

        private static readonly Color Smoke = new Color(0.2f, 0.19f, 0.18f, 0.9f);
        private static readonly Color Dirt = new Color(0.17f, 0.14f, 0.11f, 1f);
        private static readonly Color Dust = new Color(0.68f, 0.63f, 0.56f, 0.7f);
        private static readonly Color Exhaust = new Color(0.86f, 0.86f, 0.85f, 0.7f);
        private static readonly Color Flash = new Color(1f, 0.85f, 0.6f, 1f);
        private static readonly Color Oil = new Color(0.04f, 0.04f, 0.05f, 1f);
        private static readonly Color TyreSmoke = new Color(0.78f, 0.77f, 0.75f, 0.6f);
        private static readonly Color Rubber = new Color(0.06f, 0.06f, 0.06f, 1f);
        private static readonly Color LightningFlash = new Color(0.75f, 0.85f, 1f, 1f);

        private readonly ParticleSystem _fire;
        private readonly ParticleSystem _smoke;
        private readonly ParticleSystem _sparks;
        private readonly ParticleSystem _dirt;
        private readonly ParticleSystem _flash;
        private readonly ParticleSystem _dust;
        private readonly ParticleSystem _exhaust;

        public ItemParticles(Transform parent)
        {
            // Smoke and dust behind, then the fire, then sparks and the flash on top, as each glows through the last.
            _smoke = System(parent, "Explosion smoke", Surfaces.SmokePuff(), 160, 0);
            _dirt = System(parent, "Explosion dirt", Surfaces.SmokePuff(), 100, 0);
            _dust = System(parent, "Shockwave dust", Surfaces.SmokePuff(), 120, 0);
            _exhaust = System(parent, "Rocket exhaust", Surfaces.SmokePuff(), 400, 0);
            _fire = System(parent, "Explosion fire", Surfaces.FirePuff(), 120, 1);
            _sparks = System(parent, "Sparks", Surfaces.Glow(), 300, 2);
            _flash = System(parent, "Explosion flash", Surfaces.Glow(), 8, 3);

            Drag(_fire, 3f);
            Force(_fire, new Vector3(0f, 3f, 0f));
            Grow(_fire, 0.4f);
            Spin(_fire, 1f);
            Fade(_fire, Burn(), Alphas((1f, 0f), (0.9f, 0.3f), (0f, 1f)));

            // Smoke appears as the flames die, then pales a little as it thins.
            Drag(_smoke, 1.5f);
            Force(_smoke, new Vector3(0.35f, 1.6f, 0.2f));
            Eddies(_smoke);
            Grow(_smoke, 0.35f);
            Spin(_smoke, 0.5f);
            Fade(_smoke, Shades(0.7f, 1f), Alphas((0f, 0f), (1f, 0.15f), (0.65f, 0.5f), (0f, 1f)));

            var sparks = _sparks.main;
            sparks.gravityModifier = 1f;
            Drag(_sparks, 0.8f);
            Fade(_sparks, Burn(), Alphas((1f, 0f), (1f, 0.6f), (0f, 1f)));
            var streaks = _sparks.GetComponent<ParticleSystemRenderer>();
            streaks.renderMode = ParticleSystemRenderMode.Stretch;
            streaks.velocityScale = 0.04f;
            streaks.lengthScale = 1.5f;

            var dirt = _dirt.main;
            dirt.gravityModifier = 1.2f;
            Drag(_dirt, 0.3f);
            Fade(_dirt, Shades(1f, 1f), Alphas((1f, 0f), (1f, 0.7f), (0f, 1f)));

            Grow(_flash, 0.6f);
            Fade(_flash, Shades(1f, 1f), Alphas((1f, 0f), (0f, 1f)));

            Drag(_dust, DustDrag);
            Force(_dust, new Vector3(0f, 0.8f, 0f));
            Grow(_dust, 0.5f);
            Spin(_dust, 0.6f);
            Fade(_dust, Shades(1f, 1f), Alphas((0f, 0f), (1f, 0.1f), (0.55f, 0.5f), (0f, 1f)));

            Drag(_exhaust, 1f);
            Force(_exhaust, new Vector3(0.2f, 0.6f, 0.1f));
            Eddies(_exhaust);
            Grow(_exhaust, 0.3f);
            Spin(_exhaust, 0.5f);
            Fade(_exhaust, Shades(1f, 1f), Alphas((0f, 0f), (1f, 0.08f), (0.5f, 0.5f), (0f, 1f)));
        }

        /// <summary>
        /// An explosion at <paramref name="centre"/>, its fireball reaching about <paramref name="radius"/> metres: a
        /// flash, billowing flames, sparks, clods of dirt and then a column of dark smoke.
        /// </summary>
        public void Explode(Vector3 centre, float radius)
        {
            var emit = new ParticleSystem.EmitParams
            {
                position = centre,
                startColor = Flash,
                startSize = 2.5f * radius,
                startLifetime = 0.15f,
            };
            _flash.Emit(emit, 1);

            int flames = Mathf.RoundToInt(8f + 3f * radius);
            for (int i = 0; i < flames; i++)
            {
                var where = centre + Random.insideUnitSphere * (0.25f * radius);
                emit = Puff(where, Upwards(0.7f) * (radius * Random.Range(1.5f, 3f)));
                emit.startColor = Color.white;
                emit.startSize = radius * Random.Range(0.5f, 0.9f);
                emit.startLifetime = Random.Range(0.45f, 0.8f);
                _fire.Emit(emit, 1);
            }

            int puffs = Mathf.RoundToInt(5f + 2f * radius);
            for (int i = 0; i < puffs; i++)
            {
                var drift = Random.onUnitSphere * (radius * Random.Range(0.3f, 0.8f));
                drift += Vector3.up * Random.Range(1f, 2f);
                emit = Puff(centre + Random.insideUnitSphere * (0.4f * radius), drift);
                emit.startColor = Smoke;
                emit.startSize = radius * Random.Range(0.7f, 1.1f);
                emit.startLifetime = Random.Range(2.5f, 4f);
                _smoke.Emit(emit, 1);
            }

            int sparks = Mathf.RoundToInt(12f + 4f * radius);
            float flung = 0.6f + 0.1f * radius;
            for (int i = 0; i < sparks; i++)
            {
                emit = new ParticleSystem.EmitParams
                {
                    position = centre,
                    velocity = Upwards(0.8f) * (Random.Range(6f, 14f) * flung),
                    startColor = Color.white,
                    startSize = Random.Range(0.06f, 0.12f),
                    startLifetime = Random.Range(0.4f, 0.9f),
                };
                _sparks.Emit(emit, 1);
            }

            int clods = Mathf.RoundToInt(6f + 2f * radius);
            float thrown = Mathf.Sqrt(radius / 3f);
            for (int i = 0; i < clods; i++)
            {
                var across = Random.insideUnitCircle.normalized * Random.Range(2f, 6f);
                var toss = new Vector3(across.x, Random.Range(5f, 10f), across.y) * thrown;
                emit = Puff(centre + Random.insideUnitSphere * 0.3f, toss);
                emit.startColor = Dirt;
                emit.startSize = Random.Range(0.12f, 0.3f);
                emit.startLifetime = Random.Range(1f, 1.6f);
                emit.angularVelocity = Random.Range(-400f, 400f);
                _dirt.Emit(emit, 1);
            }
        }

        /// <summary>
        /// A Shockwave from <paramref name="ground"/>: a ring of dust thrown out across the ground that slows to a stop
        /// about <paramref name="radius"/> metres out, and a billow left where it started.
        /// </summary>
        public void KickUpDust(Vector3 ground, float radius)
        {
            const int ring = 36;
            const float start = 0.6f;
            for (int i = 0; i < ring; i++)
            {
                float angle = (i + Random.value) * (2f * Mathf.PI / ring);
                var outwards = new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                var speed = (radius - start) * DustDrag * Random.Range(0.9f, 1.1f);
                var velocity = outwards * speed + Vector3.up * Random.Range(0.5f, 1.5f);
                var emit = Puff(ground + outwards * start + Vector3.up * 0.3f, velocity);
                emit.startColor = Dust;
                emit.startSize = Random.Range(1.2f, 2f);
                emit.startLifetime = Random.Range(1f, 1.5f);
                _dust.Emit(emit, 1);
            }

            for (int i = 0; i < 8; i++)
            {
                var emit = Puff(ground + Random.insideUnitSphere, Upwards(0.5f) * Random.Range(1f, 3f));
                emit.startColor = Dust;
                emit.startSize = Random.Range(1.5f, 2.5f);
                emit.startLifetime = Random.Range(1.2f, 1.8f);
                _dust.Emit(emit, 1);
            }
        }

        /// <summary>
        /// A car splashing through oil on the ground at <paramref name="ground"/>: black drops flung up.
        /// </summary>
        public void Splash(Vector3 ground)
        {
            for (int i = 0; i < 16; i++)
            {
                var across = Random.insideUnitCircle * 3f;
                var emit = Puff(ground + Vector3.up * 0.1f, new Vector3(across.x, Random.Range(2f, 5f), across.y));
                emit.startColor = Oil;
                emit.startSize = Random.Range(0.08f, 0.2f);
                emit.startLifetime = Random.Range(0.6f, 1f);
                _dirt.Emit(emit, 1);
            }
        }

        /// <summary>
        /// A tyre bursting on Nails at <paramref name="ground"/>: a puff of pale smoke and shreds of rubber.
        /// </summary>
        public void BlowTyre(Vector3 ground)
        {
            for (int i = 0; i < 6; i++)
            {
                var emit = Puff(ground + Random.insideUnitSphere * 0.4f, Upwards(0.3f) * Random.Range(1f, 3f));
                emit.startColor = TyreSmoke;
                emit.startSize = Random.Range(1f, 1.6f);
                emit.startLifetime = Random.Range(1.2f, 2f);
                _smoke.Emit(emit, 1);
            }

            for (int i = 0; i < 8; i++)
            {
                var emit = Puff(ground + Vector3.up * 0.3f, Upwards(0.5f) * Random.Range(3f, 6f));
                emit.startColor = Rubber;
                emit.startSize = Random.Range(0.1f, 0.2f);
                emit.startLifetime = Random.Range(0.8f, 1.2f);
                emit.angularVelocity = Random.Range(-600f, 600f);
                _dirt.Emit(emit, 1);
            }
        }

        /// <summary>Lightning striking at <paramref name="point"/>: a blue-white flash and a spray of sparks.</summary>
        public void Strike(Vector3 point)
        {
            var emit = new ParticleSystem.EmitParams
            {
                position = point,
                startColor = LightningFlash,
                startSize = 7f,
                startLifetime = 0.25f,
            };
            _flash.Emit(emit, 1);

            for (int i = 0; i < 24; i++)
            {
                emit = new ParticleSystem.EmitParams
                {
                    position = point,
                    velocity = Upwards(0.4f) * Random.Range(4f, 9f),
                    startColor = Color.white,
                    startSize = Random.Range(0.05f, 0.1f),
                    startLifetime = Random.Range(0.3f, 0.7f),
                };
                _sparks.Emit(emit, 1);
            }
        }

        /// <summary>
        /// A rocket's exhaust, left along its flight from <paramref name="from"/> to <paramref name="to"/>: a puff
        /// every <see cref="ExhaustSpacing"/>, carrying on from <paramref name="travelled"/> metres past the last one,
        /// which this updates.
        /// </summary>
        public void LeaveExhaust(Vector3 from, Vector3 to, ref float travelled)
        {
            float distance = Vector3.Distance(from, to);
            if (distance > MaxExhaustGap)
            {
                travelled = 0f;
                return;
            }

            float next = ExhaustSpacing - travelled;
            for (; next <= distance; next += ExhaustSpacing)
            {
                var emit = Puff(Vector3.Lerp(from, to, next / distance), Random.insideUnitSphere * 0.5f);
                emit.startColor = Exhaust;
                emit.startSize = Random.Range(0.5f, 0.8f);
                emit.startLifetime = Random.Range(1.2f, 1.8f);
                _exhaust.Emit(emit, 1);
            }

            travelled = distance - (next - ExhaustSpacing);
        }

        /// <summary>
        /// A burning fuse at <paramref name="tip"/> for <paramref name="deltaSeconds"/>: sparks spitting out, carrying
        /// on from the share of a spark in <paramref name="owed"/>, which this updates.
        /// </summary>
        public void SpitSparks(Vector3 tip, float deltaSeconds, ref float owed)
        {
            owed += FuseSparksPerSecond * deltaSeconds;
            for (; owed >= 1f; owed -= 1f)
            {
                var emit = new ParticleSystem.EmitParams
                {
                    position = tip,
                    velocity = Upwards(0.5f) * Random.Range(1.5f, 3.5f),
                    startColor = Color.white,
                    startSize = Random.Range(0.04f, 0.07f),
                    startLifetime = Random.Range(0.2f, 0.4f),
                };
                _sparks.Emit(emit, 1);
            }
        }

        /// <summary>
        /// A rocket's flame, under <paramref name="rocket"/> at <paramref name="tail"/> and blowing backwards: a
        /// flickering jet of glowing puffs, white-hot at the nozzle and orange at its tip, that moves with it.
        /// </summary>
        public static ParticleSystem Flame(Transform rocket, Vector3 tail)
        {
            var flame = System(rocket, "Flame", Surfaces.Glow(), 40, 2);
            flame.transform.localPosition = tail;
            flame.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            var main = flame.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.06f, 0.12f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 12f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.45f);

            var emission = flame.emission;
            emission.enabled = true;
            emission.rateOverTime = 150f;

            var shape = flame.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 4f;
            shape.radius = 0.05f;

            var shrink = flame.sizeOverLifetime;
            shrink.enabled = true;
            shrink.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));
            Fade(flame, Burn(), Alphas((1f, 0f), (0f, 1f)));
            return flame;
        }

        private static ParticleSystem.EmitParams Puff(Vector3 position, Vector3 velocity)
        {
            return new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                rotation = Random.Range(0f, 360f),
            };
        }

        /// <summary>A random direction, tilted up at least <paramref name="lift"/> of the way.</summary>
        private static Vector3 Upwards(float lift)
        {
            var direction = Random.onUnitSphere;
            direction.y = lift + (1f - lift) * Mathf.Abs(direction.y);
            return direction.normalized;
        }

        /// <summary>
        /// A world-space particle system under <paramref name="parent"/> that emits nothing of its own accord, drawn as
        /// camera-facing quads of <paramref name="material"/> and over other transparent things by
        /// <paramref name="order"/>, as its particles are spread too widely to sort it by distance.
        /// </summary>
        private static ParticleSystem System(Transform parent, string name, Material material, int most, int order)
        {
            var emitter = new GameObject(name);
            emitter.transform.SetParent(parent, false);
            var particles = emitter.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.loop = true;
            main.maxParticles = most;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            // Keep each burst playing out while no camera sees it, so it hasn't stopped mid-air when one turns back.
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;

            var renderer = emitter.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            renderer.sortingOrder = order;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            // A puff the chase camera flies through would otherwise fill the screen, and every layer of it costs a
            // phone.
            renderer.maxParticleSize = 0.4f;

            particles.Play();
            return particles;
        }

        /// <summary>Slows each particle as the air would (per second, exponential).</summary>
        private static void Drag(ParticleSystem particles, float drag)
        {
            var air = particles.limitVelocityOverLifetime;
            air.enabled = true;
            air.limit = 100f;
            air.drag = drag;
            air.multiplyDragByParticleSize = false;
            air.multiplyDragByParticleVelocity = false;
        }

        /// <summary>A steady pull on each particle, in m/s² across the world: hot air rising, or a breeze.</summary>
        private static void Force(ParticleSystem particles, Vector3 pull)
        {
            var force = particles.forceOverLifetime;
            force.enabled = true;
            force.space = ParticleSystemSimulationSpace.World;
            force.x = pull.x;
            force.y = pull.y;
            force.z = pull.z;
        }

        /// <summary>Wanders each particle on slow eddies, as smoke does.</summary>
        private static void Eddies(ParticleSystem particles)
        {
            var eddies = particles.noise;
            eddies.enabled = true;
            eddies.strength = 0.5f;
            eddies.frequency = 0.6f;
            eddies.scrollSpeed = 0.3f;
            eddies.quality = ParticleSystemNoiseQuality.Medium;
        }

        /// <summary>Swells each particle from <paramref name="from"/> of its size, quickly at first, to full.</summary>
        private static void Grow(ParticleSystem particles, float from)
        {
            var swell = particles.sizeOverLifetime;
            swell.enabled = true;
            var growth = new AnimationCurve(
                new Keyframe(0f, from, 1.5f, 1.5f),
                new Keyframe(1f, 1f, 0f, 0f));
            swell.size = new ParticleSystem.MinMaxCurve(1f, growth);
        }

        /// <summary>Turns each particle at random, up to <paramref name="most"/> radians a second either way.</summary>
        private static void Spin(ParticleSystem particles, float most)
        {
            var turn = particles.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-most, most);
        }

        private static void Fade(ParticleSystem particles, GradientColorKey[] colours, GradientAlphaKey[] alphas)
        {
            var gradient = new Gradient();
            gradient.SetKeys(colours, alphas);
            var fade = particles.colorOverLifetime;
            fade.enabled = true;
            fade.color = gradient;
        }

        /// <summary>Burning: white-hot, then orange, then dark red as it cools.</summary>
        private static GradientColorKey[] Burn() => new[]
        {
            new GradientColorKey(new Color(1f, 0.95f, 0.75f), 0f),
            new GradientColorKey(new Color(1f, 0.6f, 0.15f), 0.2f),
            new GradientColorKey(new Color(0.8f, 0.25f, 0.05f), 0.5f),
            new GradientColorKey(new Color(0.25f, 0.05f, 0.02f), 1f),
        };

        /// <summary>
        /// The particles' own colour, times <paramref name="from"/> at first and <paramref name="to"/> at last.
        /// </summary>
        private static GradientColorKey[] Shades(float from, float to) => new[]
        {
            new GradientColorKey(new Color(from, from, from), 0f),
            new GradientColorKey(new Color(to, to, to), 1f),
        };

        private static GradientAlphaKey[] Alphas(params (float Alpha, float Time)[] keys)
        {
            var alphas = new GradientAlphaKey[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                alphas[i] = new GradientAlphaKey(keys[i].Alpha, keys[i].Time);
            }

            return alphas;
        }
    }
}
