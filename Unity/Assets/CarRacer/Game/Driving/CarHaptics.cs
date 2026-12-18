using CarRacer.Core.Driving;
using CarRacer.Core.Physics;
using CarRacer.Game.Net;
using CarRacer.Game.Platform;
using UnityEngine;

namespace CarRacer.Game.Driving
{
    /// <summary>
    /// Vibrates the phone when this phone's car is bumped, releases a drift boost or is squashed (design doc §5).
    /// </summary>
    [RequireComponent(typeof(CarController))]
    public sealed class CarHaptics : MonoBehaviour
    {
        private readonly HapticLimiter _limiter = new HapticLimiter();
        private readonly BumpSettings _bumpSettings = new BumpSettings();
        private CarController _car;

        private void OnEnable()
        {
            _car = GetComponent<CarController>();
            _car.Pushed += OnPushed;
            _car.BoostReleased += OnBoostReleased;
            _car.SquashedNow += OnSquashed;
        }

        private void OnDisable()
        {
            _car.Pushed -= OnPushed;
            _car.BoostReleased -= OnBoostReleased;
            _car.SquashedNow -= OnSquashed;
        }

        private void OnPushed(Vector3 impulse)
        {
            float horizontal = new Vector2(impulse.x, impulse.z).magnitude;
            Play(HapticPatterns.ForBump(horizontal, BumpMonitor.ReducedMass, _bumpSettings));
        }

        private void OnBoostReleased(int tier) => Play(HapticPatterns.ForBoost(tier));

        private void OnSquashed() => Play(HapticPatterns.Squash);

        private void Play(HapticPulse pulse)
        {
            if (_limiter.TryPlay(NetworkSession.NowMs))
            {
                Vibration.Play(pulse);
            }
        }
    }
}
