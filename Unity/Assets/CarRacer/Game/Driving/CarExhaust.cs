using CarRacer.Core.Physics;
using UnityEngine;

namespace CarRacer.Game.Driving
{
    /// <summary>
    /// The flame out of a car's exhaust while it boosts (design doc §13), whatever boosts it: a jet out of the back of
    /// the car, blue where it leaves the pipe and burning orange at its tip, as nitrous burns, with a ball of flame
    /// popping out as it lights. Whoever owns the car sets <see cref="Burning"/> each frame.
    /// </summary>
    public sealed class CarExhaust : MonoBehaviour
    {
        /// <summary>The flame's puffs a second and how big they are, in metres.</summary>
        private const float PerSecond = 160f;

        private const float Size = 0.45f;

        /// <summary>How many puffs pop out as it lights, how much bigger they are and how long they last.</summary>
        private const int PopPuffs = 6;

        private const float PopGrowth = 2.2f;
        private const float PopSeconds = 0.12f;

        /// <summary>How high the pipe is off the ground, in metres.</summary>
        private const float PipeHeight = 0.35f;

        private static readonly Quaternion Backwards = Quaternion.Euler(0f, 180f, 0f);

        /// <summary>Burning nitrous: white-blue, then blue, then orange and red as it cools.</summary>
        private static readonly GradientColorKey[] Nitrous =
        {
            new GradientColorKey(new Color(0.8f, 0.9f, 1f), 0f),
            new GradientColorKey(new Color(0.3f, 0.5f, 1f), 0.3f),
            new GradientColorKey(new Color(1f, 0.55f, 0.2f), 0.6f),
            new GradientColorKey(new Color(0.7f, 0.2f, 0.05f), 1f),
        };

        private ParticleSystem _flame;
        private Transform _visual;
        private bool _burning;

        public bool Burning
        {
            get => _burning;
            set
            {
                if (value == _burning)
                {
                    return;
                }

                _burning = value;
                var emission = _flame.emission;
                emission.rateOverTime = value ? PerSecond : 0f;
                if (value)
                {
                    var pop = new ParticleSystem.EmitParams
                    {
                        startSize = PopGrowth * Size,
                        startLifetime = PopSeconds,
                    };
                    _flame.Emit(pop, PopPuffs);
                }
            }
        }

        /// <summary>The outline of the car's body, which places its pipe.</summary>
        public Footprint Footprint { get; set; } = Footprint.Car;

        /// <param name="visual">The car's body, whose turn places its pipe.</param>
        public static CarExhaust Build(Transform car, Transform visual, Footprint footprint)
        {
            var exhaust = car.gameObject.AddComponent<CarExhaust>();
            exhaust._visual = visual;
            exhaust.Footprint = footprint;
            exhaust._flame = ParticleSetup.Jet(car, "Exhaust", Size, 0f, Nitrous);
            return exhaust;
        }

        private void Update()
        {
            // As with the smoke, the emitter moves with the car, and where on the car it sits and which way it points
            // come from the body's turn.
            var pipe = _visual.TransformPoint(new Vector3(0f, PipeHeight, -Footprint.HalfLength));
            _flame.transform.SetPositionAndRotation(pipe, _visual.rotation * Backwards);
        }
    }
}
