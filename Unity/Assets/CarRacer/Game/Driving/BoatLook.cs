using CarRacer.Core.Track;
using CarRacer.Game.Platform;
using UnityEngine;

namespace CarRacer.Game.Driving
{
    /// <summary>
    /// How a boat sits on the water (design doc §13): its body rides <see cref="WaterRules.Ride"/>, rising and falling,
    /// lifting its bow with speed and rocking from side to side, unless reduced motion is on (design doc §6).
    /// </summary>
    public static class BoatLook
    {
        /// <summary>
        /// Sets the car body <paramref name="visual"/> of a car at <paramref name="at"/> facing
        /// <paramref name="yawDegrees"/> and rolled <paramref name="rollDegrees"/> by its own lean: on the water riding
        /// the ripples, at <paramref name="speedShare"/> of its top speed and its own way by its player
        /// <paramref name="playerId"/>, so a grid of boats don't bob together; elsewhere as a car sits.
        /// </summary>
        public static void Pose(
            Transform visual, Vector3 at, float yawDegrees, float rollDegrees, float speedShare, byte playerId)
        {
            float lift = 0f;
            float pitch = 0f;
            if (WaterRules.Contains(at.ToCore()) && !Accessibility.ReducedMotion)
            {
                var ride = WaterRules.Ride(Time.time, speedShare, playerId * 1.9f);
                lift = ride.Lift;
                pitch = -ride.BowUpDegrees;
                rollDegrees += ride.RollDegrees;
            }

            visual.localPosition = new Vector3(0f, lift - CarController.SphereRadius, 0f);
            visual.rotation = Quaternion.Euler(pitch, yawDegrees, rollDegrees);
        }
    }
}
