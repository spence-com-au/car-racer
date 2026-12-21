using System;
using CarRacer.Core.Numerics;
using CarRacer.Core.Track;

namespace CarRacer.Core.Driving
{
    /// <summary>
    /// A car's pit stops (design doc §13), run each physics step where the car is simulated: its owner's phone, or the
    /// host for a bot. In the pit lane the car is held to the lane's speed limit. A damaged car is brought to a stop
    /// once it is halfway along the service box, or as soon as it stops in the box on its own, as one queued behind
    /// another does, and held there while the crew mends it, longer the more damage it has, then let go to drive out;
    /// it isn't stopped again until it has left the lane. So two cars can be mended at once, one behind the other.
    /// </summary>
    public sealed class PitStop
    {
        /// <summary>A car held in the box is stopped once it is slower than this, and the crew starts work.</summary>
        public const float StoppedSpeed = 0.5f;

        /// <summary>
        /// The crew take this long, and <see cref="SecondsPerDamage"/> more for a wreck's worth of damage.
        /// </summary>
        public const float BaseSeconds = 1f;

        public const float SecondsPerDamage = 3f;

        /// <summary>A bot pits once it has this much damage, unless it is on its last lap.</summary>
        public const float BotPitsAtDamage = 0.5f;

        private bool _served;
        private PitLane _open;

        /// <summary>The car is in the pit lane.</summary>
        public bool InLane { get; private set; }

        /// <summary>The crew are stopping the car in the box or working on it: its driver has no control.</summary>
        public bool Holding { get; private set; }

        /// <summary>How long the crew have left to work; 0 while they aren't.</summary>
        public float SecondsLeft { get; private set; }

        public bool Servicing => SecondsLeft > 0f;

        /// <summary>
        /// The most the car may do now, in m/s: 0 while held, the lane's limit in it and no limit outside.
        /// </summary>
        public float SpeedLimit => Holding ? 0f : InLane ? PitLane.SpeedLimit : float.PositiveInfinity;

        /// <summary>
        /// What the HUD says: "Pit stop 3" while the crew work (in whole seconds left) or "Pit stop" as they stop the
        /// car, "Pit lane: 43 km/h" with the limit while it drives through and nothing outside the lane.
        /// </summary>
        public string Text => Servicing ? $"Pit stop {Math.Ceiling(SecondsLeft):0}"
            : Holding ? "Pit stop"
            : InLane ? $"Pit lane: {PitLane.SpeedLimit * 3.6f:0} km/h"
            : string.Empty;

        /// <summary>
        /// Whether a bot with <paramref name="damage"/> should pit as it comes round, having completed
        /// <paramref name="lapsCompleted"/> of <paramref name="lapCount"/> laps: once it is badly damaged, unless this
        /// is its last lap, which the stop would end.
        /// </summary>
        public static bool BotWants(float damage, int lapsCompleted, int lapCount) =>
            damage >= BotPitsAtDamage && lapsCompleted + 1 < lapCount;

        /// <summary>
        /// Moves the stop on by <paramref name="deltaSeconds"/> for a car whose sphere is centred at
        /// <paramref name="position"/>, going at <paramref name="speed"/> m/s, with the pit lane
        /// <paramref name="lane"/> open (null while the pits are closed). The crew mend <paramref name="damage"/> as
        /// they work. True on the step they let the car go.
        /// </summary>
        public bool Step(PitLane lane, Vec3 position, float speed, CarDamage damage, float deltaSeconds)
        {
            var spot = lane?.Locate(position) ?? default;
            InLane = spot.InLane;
            if (!InLane)
            {
                Clear();
                return false;
            }

            if (Servicing)
            {
                // Mended in step with the time left, so the car is good as new just as the crew finish.
                damage.Mend(damage.Value * Math.Min(1f, deltaSeconds / SecondsLeft));
                SecondsLeft = Math.Max(0f, SecondsLeft - deltaSeconds);
                if (Servicing)
                {
                    return false;
                }

                Holding = false;
                _served = true;
                return true;
            }

            bool atStop = spot.Along >= lane.BoxStart + PitLane.BoxStop || Math.Abs(speed) <= StoppedSpeed;
            Holding |= !_served && damage.Value > 0f && spot.InBox && atStop;
            if (Holding && Math.Abs(speed) <= StoppedSpeed)
            {
                SecondsLeft = BaseSeconds + SecondsPerDamage * damage.Value;
            }

            return false;
        }

        /// <summary>
        /// Where to move a car whose sphere is centred at <paramref name="position"/>, now that <paramref name="lane"/>
        /// is open (null while the pits are closed), if the lane open at the last call has closed with the car past the
        /// road's edge in it, as when the host turns pit stops off in the lobby: the mouths' walls would shut it in.
        /// Null when it needn't move. Call it each physics step, before <see cref="Step"/>.
        /// </summary>
        public TrackSample? WalledIn(PitLane lane, Vec3 position)
        {
            var was = _open;
            _open = lane;
            bool shut = was != null && was != lane && was.Locate(position).PastEdge;
            return shut ? was.WayOut(position) : (TrackSample?)null;
        }

        /// <summary>Forgets any stop, e.g. when the car is put back on the grid.</summary>
        public void Clear()
        {
            InLane = false;
            Holding = false;
            SecondsLeft = 0f;
            _served = false;
        }
    }
}
