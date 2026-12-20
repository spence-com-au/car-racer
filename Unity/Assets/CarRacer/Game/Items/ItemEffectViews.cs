using System.Collections.Generic;
using CarRacer.Core.Audio;
using CarRacer.Core.Items;
using CarRacer.Core.Net;
using CarRacer.Core.Race;
using CarRacer.Game.Audio;
using UnityEngine;

namespace CarRacer.Game.Items
{
    /// <summary>
    /// Shows what items leave on the track (design doc §8): a puddle for each oil slick and a scatter of nails for each
    /// Nails (<see cref="HazardModels"/>) and a spinning box for each Fake box, kept in step with the session's
    /// hazards; Missiles, Seekers and Bombs in flight (<see cref="ProjectileView"/>), eased towards the positions the
    /// host sends; an explosion where a Missile or Seeker ends, a Bomb goes off or a Fake box catches a car, scorching
    /// the ground under it; a splash where oil catches a car and a burst tyre where Nails do; a ring of dust thrown out
    /// where a Shockwave goes off; a bolt onto each car Lightning strikes (<see cref="LightningStrikes"/>); and each
    /// item's sound where it is used (Lightning's everywhere at once), plus a bang with each explosion.
    /// </summary>
    public sealed class ItemEffectViews : MonoBehaviour
    {
        /// <summary>How quickly a drawn projectile closes on its latest known position (per second, exponential).</summary>
        private const float ProjectileSharpness = 20f;

        /// <summary>How far each explosion's fireball reaches: about as far as its blast, or a car's length.</summary>
        private const float MissileFire = 2f;

        private const float SeekerFire = 3f;
        private const float BombFire = 4f;
        private const float FakeBoxFire = 1.6f;

        /// <summary>A Fake box is a shade more orange than a real one (<see cref="ItemBoxes"/>): easy to miss at speed, fair once you know.</summary>
        private static readonly Color FakeBoxColour = new Color(0.98f, 0.62f, 0.15f);

        private readonly Dictionary<ushort, Transform> _hazards = new Dictionary<ushort, Transform>();
        private readonly HashSet<ushort> _fakes = new HashSet<ushort>();
        private readonly Dictionary<ushort, ProjectileView> _projectiles = new Dictionary<ushort, ProjectileView>();
        private readonly HashSet<ushort> _seen = new HashSet<ushort>();
        private readonly List<ushort> _gone = new List<ushort>();
        private ItemParticles _particles;
        private ScorchMarks _scorches;
        private LightningStrikes _lightning;
        private IItemView _items;
        private IRaceView _race;

        /// <param name="cars">Where this phone sees each player's car, for Lightning to strike it.</param>
        public void Initialise(IItemView items, IRaceView race, CarPositionLookup cars)
        {
            _items = items;
            _race = race;
            _items.ItemUsed += OnItemUsed;
            _items.ProjectileEnded += OnProjectileEnded;
            _items.HazardCaught += OnHazardCaught;
            _particles = new ItemParticles(transform);
            _scorches = new ScorchMarks(transform);
            _lightning = new LightningStrikes(transform, cars, _particles, _scorches);
        }

        private void OnDestroy()
        {
            if (_items != null)
            {
                _items.ItemUsed -= OnItemUsed;
                _items.ProjectileEnded -= OnProjectileEnded;
                _items.HazardCaught -= OnHazardCaught;
            }
        }

        private void OnItemUsed(ItemUsedMessage used)
        {
            if (used.Item == ItemKind.Shockwave)
            {
                // It goes off from the car, which rides a little above the ground.
                ScorchMarks.FindGround(used.Position.ToUnity(), out var ground, out _);
                _particles.KickUpDust(ground, ItemEffects.ShockwaveRadius);
            }

            // Lightning strikes everyone ahead wherever they are, so every phone hears it at full volume.
            if (used.Item == ItemKind.Lightning)
            {
                Strike(used.PlayerId);
                GameAudio.Play(Sfx.Explosion);
                return;
            }

            if (UseSound(used.Item) is Sfx sound)
            {
                GameAudio.PlayAt(sound, used.Position.ToUnity());
            }
        }

        /// <summary>
        /// Strikes the cars ahead of <paramref name="playerId"/> in the latest standings, as the host does.
        /// </summary>
        private void Strike(byte playerId)
        {
            var standings = _race.Standings;
            if (standings == null)
            {
                return;
            }

            foreach (byte target in standings.RacingAhead(playerId))
            {
                _lightning.Strike(target);
            }
        }

        private static Sfx? UseSound(ItemKind item)
        {
            switch (item)
            {
                case ItemKind.Boost:
                    return Sfx.Boost;
                case ItemKind.Shield:
                    return Sfx.Shield;
                case ItemKind.Shockwave:
                    return Sfx.Shockwave;
                case ItemKind.Missile:
                case ItemKind.Seeker:
                    return Sfx.Missile;
                case ItemKind.OilSlick:
                case ItemKind.FakeBox:
                case ItemKind.Nails:
                    return Sfx.Oil;
                case ItemKind.Bomb:
                    return Sfx.BombThrow;
                default:
                    return null;
            }
        }

        /// <summary>A Missile or Seeker hit someone or ran out of time, or a Bomb went off: it explodes.</summary>
        private void OnProjectileEnded(ItemKind kind, CarRacer.Core.Numerics.Vec3 position)
        {
            float fire = kind == ItemKind.Bomb ? BombFire : kind == ItemKind.Seeker ? SeekerFire : MissileFire;
            Explode(position.ToUnity(), fire);
            GameAudio.PlayAt(Sfx.Explosion, position.ToUnity(), kind == ItemKind.Bomb ? 1f : 0.8f);
        }

        /// <summary>
        /// A Fake box blows up under the car that found it, oil splashes up from under its wheels and Nails burst its
        /// tyre.
        /// </summary>
        private void OnHazardCaught(ItemKind kind, CarRacer.Core.Numerics.Vec3 position)
        {
            ScorchMarks.FindGround(position.ToUnity(), out var ground, out _);
            switch (kind)
            {
                case ItemKind.FakeBox:
                    Explode(position.ToUnity(), FakeBoxFire);
                    GameAudio.PlayAt(Sfx.Explosion, position.ToUnity(), 0.6f);
                    break;
                case ItemKind.OilSlick:
                    _particles.Splash(ground);
                    break;
                case ItemKind.Nails:
                    _particles.BlowTyre(ground);
                    break;
            }
        }

        private void Explode(Vector3 centre, float fire)
        {
            _particles.Explode(centre, fire);
            _scorches.Leave(centre, fire);
        }

        private void Update()
        {
            if (_items == null)
            {
                return;
            }

            SyncHazards();
            SyncProjectiles();
            _scorches.Tick(Time.deltaTime);
            _lightning.Tick(Time.deltaTime);
        }

        private void SyncProjectiles()
        {
            _seen.Clear();
            float blend = 1f - Mathf.Exp(-ProjectileSharpness * Time.deltaTime);
            foreach (var snapshot in _items.Projectiles)
            {
                _seen.Add(snapshot.EffectId);
                var target = snapshot.Position.ToUnity();
                if (_projectiles.TryGetValue(snapshot.EffectId, out var view))
                {
                    view.MoveTo(Vector3.Lerp(view.transform.position, target, blend), Time.deltaTime);
                }
                else
                {
                    _projectiles[snapshot.EffectId] = ProjectileView.Build(
                        snapshot.Kind, transform, target, _particles);
                }
            }

            RemoveUnseen(_projectiles);
        }

        private void SyncHazards()
        {
            _seen.Clear();
            var spin = ItemBoxes.Spin();
            foreach (var hazard in _items.Hazards.Active)
            {
                _seen.Add(hazard.EffectId);
                if (!_hazards.TryGetValue(hazard.EffectId, out var view))
                {
                    view = hazard.Item == ItemKind.FakeBox ? FakeBox(hazard)
                        : hazard.Item == ItemKind.Nails ? HazardModels.Nails(transform, hazard)
                        : HazardModels.OilSlick(transform, hazard);
                    _hazards[hazard.EffectId] = view;
                }

                if (_fakes.Contains(hazard.EffectId))
                {
                    view.rotation = spin * view.rotation;
                }
            }

            RemoveUnseen(_hazards);
            _fakes.IntersectWith(_hazards.Keys);
        }

        /// <summary>A Fake box, drawn like the real ones (<see cref="ItemBoxes.Box"/>) but for its colour.</summary>
        private Transform FakeBox(Hazard hazard)
        {
            var box = ItemBoxes.Box($"Fake box {hazard.EffectId}", transform, hazard.Position.ToUnity() + Vector3.up * 0.15f, FakeBoxColour);
            _fakes.Add(hazard.EffectId);
            return box;
        }

        /// <summary>Destroys the views in <paramref name="views"/> whose ids weren't seen this frame.</summary>
        private void RemoveUnseen<T>(Dictionary<ushort, T> views)
            where T : Component
        {
            _gone.Clear();
            foreach (var id in views.Keys)
            {
                if (!_seen.Contains(id))
                {
                    _gone.Add(id);
                }
            }

            foreach (var id in _gone)
            {
                Destroy(views[id].gameObject);
                views.Remove(id);
            }
        }
    }
}
