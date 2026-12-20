using System;
using System.Collections.Generic;

namespace CarRacer.Core.Arena
{
    /// <summary>
    /// Tag (design doc §7.0): one car is It, and the first touch of any contact between It and another car makes that
    /// car It. The least time as It when the time runs out wins.
    /// </summary>
    public static class TagRules
    {
        public const long TimeLimitMs = 180_000;

        /// <summary>It is held still this long after GO while the runners scatter. Its time as It starts after it.</summary>
        public const long StartHoldMs = 3000;

        /// <summary>A new It can't tag anyone for this long, so it can't tag straight back or flick It round a pile-up.</summary>
        public const long CooldownMs = 2000;

        /// <summary>The host only believes a tag if it sees the two cars within this distance (m).</summary>
        public const float Reach = 6f;

        /// <summary>It's top speed and acceleration are this many times its car's own, so a chase can end.</summary>
        public const float ItSpeedFactor = 1.1f;

        /// <summary>Tag needs this many cars: with fewer, It has nobody to chase.</summary>
        public const int MinCars = 2;

        /// <summary>Bots fill the grid to this many cars when there would be too few for Tag.</summary>
        public const int LoneBotFill = 4;

        /// <summary>
        /// How many cars bots fill a Tag grid to, from the lobby's <paramref name="fill"/> and the
        /// <paramref name="players"/> in the room: the lobby's, unless that leaves fewer than <see cref="MinCars"/>.
        /// </summary>
        public static int BotFill(int fill, int players) => Math.Max(fill, players) < MinCars ? LoneBotFill : fill;
    }

    /// <summary>One player's place when a Tag event ends.</summary>
    public struct TagPlacing
    {
        public int PlayerId;

        /// <summary>1 for the least time as It.</summary>
        public int Position;

        public long ItMs;
    }

    /// <summary>
    /// Who is It, and how long each player has been It (host side, design doc §7.0). Either phone of a touch may report
    /// it, so the host only believes a touch between It and another car that it sees close by, once It is free to tag:
    /// after the start hold and after each tag's cooldown. A second report of the same touch falls in that cooldown.
    /// Times are from the event's start.
    /// </summary>
    public sealed class TagTracker
    {
        private readonly Dictionary<int, long> _itMs = new Dictionary<int, long>();
        private readonly List<int> _order = new List<int>();
        private long _itSinceMs = TagRules.StartHoldMs;

        public TagTracker(IEnumerable<int> playerIds, int firstIt)
        {
            foreach (int id in playerIds)
            {
                _itMs[id] = 0;
                _order.Add(id);
            }

            ItId = firstIt;
        }

        /// <summary>Who is It now.</summary>
        public int ItId { get; private set; }

        /// <summary>When It can next tag: once it is let go at the start, and then each tag's cooldown later.</summary>
        public long CanTagFromMs { get; private set; } = TagRules.StartHoldMs;

        /// <summary>How long <paramref name="playerId"/> has been It by <paramref name="nowMs"/>.</summary>
        public long ItMs(int playerId, long nowMs)
        {
            long ms = _itMs.TryGetValue(playerId, out long done) ? done : 0;
            return playerId == ItId ? ms + Math.Max(0, nowMs - _itSinceMs) : ms;
        }

        /// <summary>
        /// <paramref name="a"/> and <paramref name="b"/> touched at <paramref name="nowMs"/>, with the host seeing them
        /// <paramref name="distance"/> apart. Returns true if that was a tag, making whichever of them wasn't It the new
        /// It. A touch once time is up is no tag, as it would charge the old It past the end.
        /// </summary>
        public bool Touch(int a, int b, long nowMs, float distance)
        {
            if (a == b || !_itMs.ContainsKey(a) || !_itMs.ContainsKey(b) || (a != ItId && b != ItId)
                || nowMs < CanTagFromMs || nowMs >= TagRules.TimeLimitMs || distance > TagRules.Reach)
            {
                return false;
            }

            _itMs[ItId] = ItMs(ItId, nowMs);
            ItId = a == ItId ? b : a;
            _itSinceMs = nowMs;
            CanTagFromMs = nowMs + TagRules.CooldownMs;
            return true;
        }

        /// <summary>Least time as It first by <paramref name="nowMs"/>; a tie keeps the order players joined the event in.</summary>
        public List<TagPlacing> Placings(long nowMs)
        {
            var ids = new List<int>(_order);
            ids.Sort((x, y) =>
            {
                int byTime = ItMs(x, nowMs).CompareTo(ItMs(y, nowMs));
                return byTime != 0 ? byTime : _order.IndexOf(x).CompareTo(_order.IndexOf(y));
            });

            var placings = new List<TagPlacing>(ids.Count);
            foreach (int id in ids)
            {
                placings.Add(new TagPlacing { PlayerId = id, Position = placings.Count + 1, ItMs = ItMs(id, nowMs) });
            }

            return placings;
        }
    }
}
