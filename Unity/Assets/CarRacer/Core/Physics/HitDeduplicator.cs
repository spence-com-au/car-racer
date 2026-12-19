using System.Collections.Generic;

namespace CarRacer.Core.Physics
{
    /// <summary>
    /// Tells a new car-to-car contact from one still going on, so each contact bumps the local car once, whether this
    /// phone saw it for itself or learned of it from the other phone's fallback <c>HitMessage</c>. Cars that touch
    /// again within the window of last touching, a scrape or a shove that has them parting and meeting again, are
    /// still in the same contact.
    /// </summary>
    public sealed class HitDeduplicator
    {
        public const long DefaultWindowMs = 250;

        private readonly Dictionary<int, long> _lastContactMs = new Dictionary<int, long>();
        private readonly long _windowMs;

        public HitDeduplicator(long windowMs = DefaultWindowMs)
        {
            _windowMs = windowMs;
        }

        /// <summary>Whether the local car touched <paramref name="otherPlayerId"/>'s within the window.</summary>
        public bool InContact(int otherPlayerId, long nowMs) =>
            _lastContactMs.TryGetValue(otherPlayerId, out long last) && nowMs - last < _windowMs;

        /// <summary>Local physics saw the local car touching <paramref name="otherPlayerId"/>'s.</summary>
        public void Touch(int otherPlayerId, long nowMs) => _lastContactMs[otherPlayerId] = nowMs;

        /// <summary>
        /// A fallback hit arrived from <paramref name="attackerId"/>. Returns true if it should be applied: the cars
        /// weren't already in contact.
        /// </summary>
        public bool TryApplyRemoteHit(int attackerId, long nowMs)
        {
            if (InContact(attackerId, nowMs))
            {
                return false;
            }

            Touch(attackerId, nowMs);
            return true;
        }
    }
}
