using System;
using System.Collections.Generic;
using CarRacer.Core.Net;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Items
{
    /// <summary>Where item effects land and how hard they hit (design doc §8). The host decides every hit with these.</summary>
    public static class ItemEffects
    {
        /// <summary>A Shockwave hits every other car whose centre is within this distance of the user.</summary>
        public const float ShockwaveRadius = 9f;

        /// <summary>
        /// The change of speed (m/s) a Shockwave gives a car right by the user, pushing it straight away from them.
        /// </summary>
        public const float ShockwavePush = 14f;

        /// <summary>The small upward pop every item hit gives, so a hit reads as a hit.</summary>
        public const float HitPop = 3f;

        /// <summary>
        /// A blast's push at the edge of its reach, as a share of its push at its centre: it weakens as it spreads.
        /// </summary>
        public const float BlastEdgeShare = 0.4f;

        /// <summary>How much faster than the pop a blast throws up a car right over its centre (m/s).</summary>
        public const float BlastThrow = 4f;

        /// <summary>An Oil slick lands this far behind the car that dropped it.</summary>
        public const float OilDropBehind = 3f;

        /// <summary>A car whose centre comes this close to an oil slick's or Nails' centre runs onto it.</summary>
        public const float OilRadius = 2f;

        /// <summary>
        /// An oil slick, Fake box or Nails is harmless for this long after landing, so the dropper is clear of it.
        /// </summary>
        public const long OilArmMs = 500;

        public const long OilLifetimeMs = 20000;

        /// <summary>
        /// A car whose centre comes this close to a Fake box's centre sets it off: the same reach as
        /// a real box, so it can't be told apart by how close it lets you get.
        /// </summary>
        public const float FakeBoxRadius = ItemBoxField.PickupRadius;

        /// <summary>The items that leave a hazard on the track: an Oil slick, a Fake box or Nails.</summary>
        public static bool IsDropped(ItemKind item) =>
            item == ItemKind.OilSlick || item == ItemKind.FakeBox || item == ItemKind.Nails;

        /// <summary>How close a car must come to a dropped hazard to be caught by it.</summary>
        public static float HazardRadius(ItemKind item) => item == ItemKind.FakeBox ? FakeBoxRadius : OilRadius;

        /// <summary>
        /// Where an oil slick, Fake box or Nails dropped by a car at <paramref name="carPosition"/> facing
        /// <paramref name="headingRadians"/> lands.
        /// </summary>
        public static Vec3 OilPosition(Vec3 carPosition, float headingRadians)
        {
            var forward = Angles.Forward(headingRadians);
            return carPosition - forward * OilDropBehind;
        }

        /// <summary>The push a Shockwave from <paramref name="centre"/> gives a car at <paramref name="target"/>.</summary>
        public static Vec3 ShockwaveImpulse(Vec3 centre, Vec3 target) =>
            Blast(centre, target, ShockwaveRadius, ShockwavePush);

        /// <summary>
        /// The push a blast at <paramref name="centre"/> that reaches <paramref name="reach"/> gives a car at
        /// <paramref name="target"/>. It pushes straight away from the centre, <paramref name="push"/> right by it,
        /// falling off evenly to <see cref="BlastEdgeShare"/> of that at its reach, as a blast weakens spreading out. It
        /// throws the car up, with the pop at its reach and <see cref="BlastThrow"/> more right by it, as a blast throws
        /// up whatever is over it.
        /// </summary>
        public static Vec3 Blast(Vec3 centre, Vec3 target, float reach, float push)
        {
            var away = (target - centre).Flattened;
            var direction = away.LengthSquared > 1e-4f ? away.Normalized : Vec3.Forward;
            float near = 1f - Math.Clamp(away.Length / reach, 0f, 1f);
            float strength = BlastEdgeShare + (1f - BlastEdgeShare) * near;
            return direction * (push * strength) + Vec3.Up * (HitPop + BlastThrow * near);
        }

        /// <summary>The push an oil slick or Nails give: just the pop; the slip or the flat tyre does the rest.</summary>
        public static Vec3 OilImpulse => Vec3.Up * HitPop;

        /// <summary>A Fake box goes off right under the car, throwing it up as a blast does, and the spin-out.</summary>
        public static Vec3 FakeBoxImpulse => Vec3.Up * (HitPop + BlastThrow);

        /// <summary>A Lightning strike: the pop and the spin-out, wherever the car is.</summary>
        public static Vec3 LightningImpulse => Vec3.Up * HitPop;
    }

    /// <summary>
    /// A hazard left on the track by an item (an oil slick, a Fake box or Nails), in this phone's clock.
    /// </summary>
    public struct Hazard
    {
        public ushort EffectId;
        public byte OwnerId;
        public ItemKind Item;
        public Vec3 Position;
        public long ArmedAtMs;
        public long ExpiresAtMs;
    }

    /// <summary>The hazards on the track. Every phone keeps one to draw them; the host's also decides which car each catches.</summary>
    public sealed class HazardField
    {
        private readonly List<Hazard> _hazards = new List<Hazard>();

        public IReadOnlyList<Hazard> Active => _hazards;

        /// <summary>
        /// Adds the hazard item use <paramref name="used"/> drops (an oil slick, a Fake box or Nails), which
        /// happened at <paramref name="usedAtMs"/> in this phone's clock. They all arm and expire alike.
        /// </summary>
        public void AddDropped(ItemUsedMessage used, long usedAtMs)
        {
            Remove(used.EffectId);
            _hazards.Add(new Hazard
            {
                EffectId = used.EffectId,
                OwnerId = used.PlayerId,
                Item = used.Item,
                Position = ItemEffects.OilPosition(used.Position, used.HeadingRadians),
                ArmedAtMs = usedAtMs + ItemEffects.OilArmMs,
                ExpiresAtMs = usedAtMs + ItemEffects.OilLifetimeMs,
            });
        }

        public bool Remove(ushort effectId)
        {
            for (int i = 0; i < _hazards.Count; i++)
            {
                if (_hazards[i].EffectId == effectId)
                {
                    _hazards.RemoveAt(i);
                    return true;
                }
            }

            return false;
        }

        /// <summary>Drops hazards that have run their time.</summary>
        public void Expire(long nowMs) => _hazards.RemoveAll(h => nowMs >= h.ExpiresAtMs);

        /// <summary>An armed hazard within reach of a car at <paramref name="carPosition"/>, if any.</summary>
        public bool TryFindTouched(Vec3 carPosition, long nowMs, out Hazard hazard)
        {
            foreach (var h in _hazards)
            {
                if (nowMs >= h.ArmedAtMs && nowMs < h.ExpiresAtMs
                    && Vec3.WithinFlat(h.Position, carPosition, ItemEffects.HazardRadius(h.Item)))
                {
                    hazard = h;
                    return true;
                }
            }

            hazard = default;
            return false;
        }

        public void Clear() => _hazards.Clear();
    }

    public enum ItemHitOutcome
    {
        /// <summary>Not an item hit: a car-to-car bump, handled as before.</summary>
        NotAnItemHit,

        /// <summary>The car is in the pit lane, or its shield soaked it up: nothing happens to it.</summary>
        Blocked,

        /// <summary>The car takes the push and spins out.</summary>
        SpinOut,

        /// <summary>The car takes the push and a tyre pops (Nails).</summary>
        FlatTyre,

        /// <summary>The car takes the push and its tyres slip (an Oil slick).</summary>
        Slip,
    }

    /// <summary>What an item hit from the host does to this phone's car (design doc §8).</summary>
    public static class ItemHitResponse
    {
        /// <summary>
        /// What <paramref name="hit"/> does to a car with <paramref name="shield"/>, <paramref name="inPits"/> if it is
        /// in the pit lane, where no item hit lands and a raised shield stays up.
        /// </summary>
        public static ItemHitOutcome Resolve(HitMessage hit, Shield shield, bool inPits)
        {
            if (!hit.IsItemHit)
            {
                return ItemHitOutcome.NotAnItemHit;
            }

            if (inPits || shield.Absorb())
            {
                return ItemHitOutcome.Blocked;
            }

            switch (hit.Item)
            {
                case ItemKind.Nails:
                    return ItemHitOutcome.FlatTyre;
                case ItemKind.OilSlick:
                    return ItemHitOutcome.Slip;
                default:
                    return ItemHitOutcome.SpinOut;
            }
        }
    }

    /// <summary>Where the host sees a player's car: its own, or another phone's predicted position.</summary>
    public delegate bool CarPositionLookup(byte playerId, out Vec3 position);
}
