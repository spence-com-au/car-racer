using System.Collections.Generic;
using CarRacer.Core.Art;
using CarRacer.Core.Items;
using CarRacer.Core.Numerics;
using CarRacer.Game.Arenas;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRacer.Game.Items
{
    /// <summary>
    /// Lightning's bolts (design doc §8): one from high in the sky down onto each car struck, jagged at every scale
    /// (<see cref="LightningBolt"/>) and forked, flickering bright a few times down the same path and then gone, its
    /// foot kept on the car as it drives on. Each strike flashes, throws sparks and scorches the ground. A few bolts
    /// are kept and reused.
    /// </summary>
    public sealed class LightningStrikes
    {
        /// <summary>How far above the car each bolt starts, and how far to one side at most.</summary>
        private const float Height = 40f;

        private const float Lean = 10f;

        /// <summary>
        /// How far a bolt strays from straight, as a share of its length (<see cref="LightningBolt.Kink"/>).
        /// </summary>
        private const float Roughness = 0.12f;

        private const int Points = 33;
        private const int ForkPoints = 9;
        private const float CoreWidth = 0.35f;
        private const float HaloWidth = 3f;
        private const float ForkWidth = 0.2f;

        /// <summary>Where on a car a bolt strikes: its roof, above where it rides.</summary>
        private const float Roof = 0.6f;

        private const float ScorchRadius = 1.2f;

        private static readonly Color White = new Color(0.92f, 0.95f, 1f, 1f);
        private static readonly Color Halo = new Color(0.45f, 0.55f, 1f, 0.5f);

        private readonly Transform _parent;
        private readonly CarPositionLookup _cars;
        private readonly ItemParticles _particles;
        private readonly ScorchMarks _scorches;
        private readonly List<Bolt> _bolts = new List<Bolt>();

        public LightningStrikes(Transform parent, CarPositionLookup cars, ItemParticles particles, ScorchMarks scorches)
        {
            _parent = parent;
            _cars = cars;
            _particles = particles;
            _scorches = scorches;
        }

        /// <summary>Strikes <paramref name="playerId"/>'s car, if this phone knows where it is.</summary>
        public void Strike(byte playerId)
        {
            if (!_cars(playerId, out var position))
            {
                return;
            }

            var bolt = _bolts.Find(b => !b.Shown);
            if (bolt == null)
            {
                bolt = new Bolt(_parent);
                _bolts.Add(bolt);
            }

            var car = position.ToUnity();
            bolt.Strike(playerId, car + Vector3.up * Roof);
            _particles.Strike(car);
            _scorches.Leave(car, ScorchRadius);
        }

        public void Tick(float deltaSeconds)
        {
            foreach (var bolt in _bolts)
            {
                bolt.Tick(deltaSeconds, _cars);
            }
        }

        /// <summary>One bolt: a bright core and a wide blue halo along its path, and a fork off it.</summary>
        private sealed class Bolt
        {
            private readonly LineRenderer _halo;
            private readonly LineRenderer _core;
            private readonly LineRenderer _fork;
            private readonly Vec2[] _kinks = new Vec2[Points];
            private readonly Vec2[] _forkKinks = new Vec2[ForkPoints];
            private readonly Vector3[] _path = new Vector3[Points];
            private readonly Vector3[] _forkPath = new Vector3[ForkPoints];
            private Vector3 _top;
            private Vector3 _foot;
            private Vector3 _forkReach;
            private int _forkFrom;
            private byte _car;
            private float _age = LightningBolt.Seconds;

            public Bolt(Transform parent)
            {
                var bolt = new GameObject("Lightning bolt").transform;
                bolt.SetParent(parent, false);
                _halo = Line(bolt, "Halo", HaloWidth, Points, 2);
                _core = Line(bolt, "Core", CoreWidth, Points, 3);
                _fork = Line(bolt, "Fork", ForkWidth, ForkPoints, 3);
                _fork.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0.2f);
            }

            public bool Shown => _age < LightningBolt.Seconds;

            /// <summary>
            /// Strikes <paramref name="car"/> at <paramref name="foot"/>, down a new path from the sky.
            /// </summary>
            public void Strike(byte car, Vector3 foot)
            {
                _car = car;
                _foot = foot;
                var lean = Random.insideUnitCircle * Lean;
                _top = foot + new Vector3(lean.x, Height, lean.y);
                LightningBolt.Kink(_kinks, Roughness, () => Random.value);
                LightningBolt.Kink(_forkKinks, 2f * Roughness, () => Random.value);
                _forkFrom = Random.Range(Points / 4, Points / 2);
                var outwards = Random.insideUnitCircle.normalized * Random.Range(4f, 8f);
                _forkReach = new Vector3(outwards.x, -Random.Range(6f, 12f), outwards.y);
                _age = 0f;
                Show();
            }

            public void Tick(float deltaSeconds, CarPositionLookup cars)
            {
                if (!Shown)
                {
                    return;
                }

                _age += deltaSeconds;
                if (cars(_car, out var position))
                {
                    _foot = position.ToUnity() + Vector3.up * Roof;
                }

                Show();
            }

            private void Show()
            {
                Lay(_top, _foot, _kinks, _path);
                var forkFrom = _path[_forkFrom];
                Lay(forkFrom, forkFrom + _forkReach, _forkKinks, _forkPath);
                _halo.SetPositions(_path);
                _core.SetPositions(_path);
                _fork.SetPositions(_forkPath);

                float brightness = LightningBolt.Brightness(_age, 3);
                Glow(_halo, Halo, brightness);
                Glow(_core, White, brightness);
                Glow(_fork, White, LightningBolt.Brightness(_age, 1));
            }

            /// <summary>
            /// Lays <paramref name="path"/> from <paramref name="top"/> to <paramref name="foot"/>, kinked.
            /// </summary>
            private static void Lay(Vector3 top, Vector3 foot, Vec2[] kinks, Vector3[] path)
            {
                var line = foot - top;
                float length = line.magnitude;
                var across = Vector3.Cross(line, Vector3.forward).normalized;
                var other = Vector3.Cross(line / length, across);
                for (int i = 0; i < path.Length; i++)
                {
                    float along = i / (float)(path.Length - 1);
                    path[i] = top + line * along + (across * kinks[i].X + other * kinks[i].Y) * length;
                }
            }

            private static void Glow(LineRenderer line, Color colour, float brightness)
            {
                colour.a *= brightness;
                line.startColor = line.endColor = colour;
                line.enabled = brightness > 0.01f;
            }

            /// <summary>
            /// A line of <paramref name="points"/> facing the camera, drawn over other transparent things by
            /// <paramref name="order"/> as <see cref="ItemParticles"/>' are.
            /// </summary>
            private static LineRenderer Line(Transform parent, string name, float width, int points, int order)
            {
                var line = new GameObject(name).AddComponent<LineRenderer>();
                line.transform.SetParent(parent, false);
                line.useWorldSpace = true;
                line.positionCount = points;
                line.widthMultiplier = width;
                line.sharedMaterial = Surfaces.Bolt();
                line.alignment = LineAlignment.View;
                line.textureMode = LineTextureMode.Stretch;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.sortingOrder = order;
                line.enabled = false;
                return line;
            }
        }
    }
}
