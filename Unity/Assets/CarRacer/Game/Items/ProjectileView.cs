using CarRacer.Core.Items;
using UnityEngine;

namespace CarRacer.Game.Items
{
    /// <summary>
    /// A Missile, Seeker or Bomb in flight as every phone draws it (design doc §8), moved each frame towards where the
    /// host last said it was. A Missile or Seeker is a finned rocket, red or blue, that points along its flight and
    /// rolls slowly about it, with a flame at its tail and a trail of exhaust behind. A Bomb is a black iron ball that
    /// rolls as it goes, its fuse burning down as it spits sparks.
    /// </summary>
    public sealed class ProjectileView : MonoBehaviour
    {
        private const float RollDegreesPerSecond = 360f;

        /// <summary>
        /// A rocket's body is a tube this long each way from its middle, with a rounded nose in front and a nozzle
        /// behind that ends <see cref="RocketTail"/> back, where its flame comes out.
        /// </summary>
        private const float TubeHalfLength = 0.55f;

        private const float RocketTail = TubeHalfLength + 0.1f;
        private const float RocketWidth = 0.28f;
        private const float BombRadius = 0.35f;

        /// <summary>A Bomb's fuse is this long when thrown, and burns down to the shortest as it goes off.</summary>
        private const float FuseLength = 0.3f;

        private const float BurntFuseLength = 0.04f;
        private const float FuseThickness = 0.035f;

        private static readonly Color MissileBody = new Color(0.85f, 0.13f, 0.1f);
        private static readonly Color SeekerBody = new Color(0.2f, 0.4f, 0.95f);
        private static readonly Color Nose = new Color(0.9f, 0.9f, 0.88f);
        private static readonly Color Gunmetal = new Color(0.2f, 0.2f, 0.22f);
        private static readonly Color Iron = new Color(0.08f, 0.08f, 0.09f);
        private static readonly Color Steel = new Color(0.45f, 0.45f, 0.48f);
        private static readonly Color Cord = new Color(0.78f, 0.66f, 0.45f);

        private ItemParticles _particles;
        private bool _rocket;
        private Transform _turning;
        private Transform _fuse;
        private float _burning;
        private float _exhaust;
        private float _sparks;

        /// <summary>
        /// A new view of a <paramref name="kind"/> at <paramref name="position"/>, leaving its exhaust or sparks in
        /// <paramref name="particles"/>.
        /// </summary>
        public static ProjectileView Build(ItemKind kind, Transform parent, Vector3 position, ItemParticles particles)
        {
            var root = new GameObject(kind.ToString());
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            var view = root.AddComponent<ProjectileView>();
            view._particles = particles;
            view._rocket = ProjectileRules.IsHoming(kind);
            view._turning = new GameObject(view._rocket ? "Airframe" : "Rolling").transform;
            view._turning.SetParent(root.transform, false);
            if (view._rocket)
            {
                view.BuildRocket(kind == ItemKind.Seeker ? SeekerBody : MissileBody);
            }
            else
            {
                view.BuildBomb();
            }

            return view;
        }

        /// <summary>Moves it to <paramref name="next"/>, <paramref name="deltaSeconds"/> after it last moved.</summary>
        public void MoveTo(Vector3 next, float deltaSeconds)
        {
            var travel = next - transform.position;
            if (_rocket)
            {
                var tail = transform.position - transform.forward * RocketTail;
                if (travel.sqrMagnitude > 1e-6f)
                {
                    transform.rotation = Quaternion.LookRotation(travel);
                }

                transform.position = next;
                _turning.Rotate(0f, 0f, RollDegreesPerSecond * deltaSeconds, Space.Self);
                _particles.LeaveExhaust(tail, next - transform.forward * RocketTail, ref _exhaust);
                return;
            }

            // It rolls along the ground as far as it goes, or spins as it flies.
            var across = new Vector3(travel.x, 0f, travel.z);
            if (across.sqrMagnitude > 1e-8f)
            {
                var axis = Vector3.Cross(Vector3.up, across).normalized;
                _turning.Rotate(axis, across.magnitude / BombRadius * Mathf.Rad2Deg, Space.World);
            }

            transform.position = next;
            _burning += deltaSeconds;
            float burnt = Mathf.Clamp01(_burning / (ProjectileRules.BombFuseMs / 1000f));
            float length = Mathf.Lerp(FuseLength, BurntFuseLength, burnt);
            _fuse.localScale = new Vector3(FuseThickness, length, FuseThickness);
            _particles.SpitSparks(_fuse.TransformPoint(Vector3.up), deltaSeconds, ref _sparks);
        }

        /// <summary>A finned rocket along +Z, nose first, painted <paramref name="body"/>, with its flame.</summary>
        private void BuildRocket(Color body)
        {
            var dark = SimpleMaterials.Get(Gunmetal);
            var tube = SimpleMaterials.Part(PrimitiveType.Cylinder, _turning, Vector3.zero,
                new Vector3(RocketWidth, TubeHalfLength, RocketWidth), SimpleMaterials.Get(body));
            tube.localRotation = Quaternion.Euler(90f, 0f, 0f);
            SimpleMaterials.Part(PrimitiveType.Sphere, _turning, new Vector3(0f, 0f, TubeHalfLength),
                new Vector3(RocketWidth, RocketWidth, 0.5f), SimpleMaterials.Get(Nose));

            // Four fins round the back of the tube, and the nozzle behind it.
            var fins = new Vector3(0f, 0f, 0.13f - TubeHalfLength);
            float span = RocketWidth + 0.22f;
            SimpleMaterials.Part(PrimitiveType.Cube, _turning, fins, new Vector3(span, 0.02f, 0.24f), dark);
            SimpleMaterials.Part(PrimitiveType.Cube, _turning, fins, new Vector3(0.02f, span, 0.24f), dark);
            var nozzle = SimpleMaterials.Part(
                PrimitiveType.Cylinder, _turning, new Vector3(0f, 0f, -TubeHalfLength - 0.05f),
                new Vector3(0.18f, 0.05f, 0.18f), dark);
            nozzle.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ItemParticles.Flame(transform, new Vector3(0f, 0f, -RocketTail));
        }

        /// <summary>An iron ball with a steel cap on top and a fuse sticking out of it.</summary>
        private void BuildBomb()
        {
            var ball = Vector3.one * (2f * BombRadius);
            SimpleMaterials.Part(PrimitiveType.Sphere, _turning, Vector3.zero, ball, SimpleMaterials.Get(Iron));
            var cap = new Vector3(0.18f, 0.04f, 0.18f);
            var steel = SimpleMaterials.Get(Steel);
            SimpleMaterials.Part(PrimitiveType.Cylinder, _turning, Vector3.up * BombRadius, cap, steel);

            // The fuse is a cylinder from its foot (0) to its tip (1) along the pivot's Y, so the pivot's scale sets
            // its length and thickness, and it leans out a little.
            _fuse = new GameObject("Fuse").transform;
            _fuse.SetParent(_turning, false);
            _fuse.localPosition = new Vector3(0f, BombRadius + 0.03f, 0f);
            _fuse.localRotation = Quaternion.Euler(20f, 0f, 0f);
            _fuse.localScale = new Vector3(FuseThickness, FuseLength, FuseThickness);
            var cord = SimpleMaterials.Get(Cord);
            SimpleMaterials.Part(PrimitiveType.Cylinder, _fuse, Vector3.up * 0.5f, new Vector3(1f, 0.5f, 1f), cord);
        }
    }
}
