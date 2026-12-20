using CarRacer.Core.Driving;
using CarRacer.Core.Net;
using CarRacer.Core.Physics;
using CarRacer.Core.Track;
using CarRacer.Game.Driving;
using CarRacer.Game.Items;
using UnityEngine;

namespace CarRacer.Game.Net
{
    /// <summary>
    /// Another phone's car, shown where it probably is now (design doc §2): positioned and turned each frame by
    /// <see cref="RemoteCarPredictor"/> from that phone's latest <see cref="CarStateMessage"/> and the bumps this phone
    /// gave it since. Contact with it is resolved by <c>BumpMonitor</c> against that position, not by PhysX.
    /// </summary>
    public sealed class RemoteCar : MonoBehaviour
    {
        private const float HeadingSharpness = 20f;

        private readonly RemoteCarPredictor _predictor = new RemoteCarPredictor();
        private Transform _visual;
        private float _heading;
        private float _headingDegrees;
        private float _driftYaw;
        private ShieldBubble _shield;
        private CarSmoke _smoke;
        private CarSkids _skids;
        private CarExhaust _exhaust;
        private float _flatness;

        public byte PlayerId { get; private set; }
        public Color Colour { get; set; }
        public bool HasState => _predictor.HasState;

        /// <summary>The car's velocity, as last reported and pushed since, for bumps.</summary>
        public Vector3 Velocity => _predictor.Velocity.ToUnity();

        /// <summary>The car's heading as of the last frame, in radians.</summary>
        public float HeadingRadians => _heading;

        /// <param name="footprint">
        /// The outline of its body, which places its smoke, its tyres' marks and its exhaust's flame.
        /// </param>
        public void Initialise(byte playerId, Color colour, Transform visual, Footprint footprint)
        {
            PlayerId = playerId;
            Colour = colour;
            _visual = visual;
            _visual.gameObject.SetActive(false);
            _shield = ShieldBubble.Build(transform);
            _smoke = CarSmoke.Build(transform, visual, footprint);
            _skids = CarSkids.Build(transform, visual, footprint);
            _exhaust = CarExhaust.Build(transform, visual, footprint);
        }

        public void OnState(CarStateMessage state, long nowMs, float latencyMs)
        {
            bool first = !_predictor.HasState;
            if (_predictor.OnState(state, nowMs, latencyMs) && first)
            {
                _heading = state.HeadingRadians;
                _headingDegrees = state.HeadingRadians * Mathf.Rad2Deg;
                _visual.gameObject.SetActive(true);
            }
        }

        /// <summary>
        /// This phone's car bumped this one, or leaned on it after a bump (<paramref name="bump"/> false), sending it
        /// <paramref name="deltaVelocity"/> faster and turning it <paramref name="spin"/> rad/s faster: shows it so at
        /// once (<see cref="RemoteCarPredictor.Push"/>).
        /// </summary>
        public void Push(Vector3 deltaVelocity, float spin, bool bump, long nowMs)
        {
            _predictor.Push(deltaVelocity.ToCore(), spin, bump, nowMs);
        }

        public void Tick(long nowMs, float latencyMs, float deltaSeconds)
        {
            if (!_predictor.HasState)
            {
                return;
            }

            transform.position = _predictor.UpdateDisplayPosition(nowMs, latencyMs, deltaSeconds).ToUnity();
            _heading = _predictor.Heading(nowMs, latencyMs);

            var latest = _predictor.Latest;
            float blend = 1f - Mathf.Exp(-HeadingSharpness * deltaSeconds);
            _headingDegrees = Mathf.LerpAngle(_headingDegrees, _heading * Mathf.Rad2Deg, blend);

            // Drift direction isn't sent; lean the body into the slide by which side the car is sliding towards.
            float targetDrift = 0f;
            bool drifting = (latest.Flags & CarStateFlags.Drifting) != 0;
            if (drifting)
            {
                var forward = new Vector3(Mathf.Sin(_heading), 0f, Mathf.Cos(_heading));
                var right = new Vector3(forward.z, 0f, -forward.x);
                targetDrift = -Mathf.Sign(Vector3.Dot(Velocity, right)) * CarController.DriftVisualYawDegrees;
            }

            _shield.Up = (latest.Flags & CarStateFlags.Shielded) != 0;
            _smoke.Level = DamageFlags.SmokeLevel(latest.Flags);
            bool afloat = WaterRules.Contains(transform.position.ToCore());
            _skids.Slide = afloat
                ? SkidMarks.Wake(_predictor.Velocity)
                : SkidMarks.Slide(_heading, _predictor.Velocity, drifting);
            _exhaust.Burning = (latest.Flags & CarStateFlags.Boosting) != 0;
            _driftYaw = Mathf.Lerp(_driftYaw, targetDrift, blend);
            float roll = FlatTyreLook.Roll(CarFlags.FlatSide(latest.Flags));
            float speedShare = Mathf.Clamp01(_predictor.Velocity.Flattened.Length / CarTuning.BaseMaxSpeed);
            BoatLook.Pose(_visual, transform.position, _headingDegrees + _driftYaw, roll, speedShare, PlayerId);
            bool squashed = (latest.Flags & CarStateFlags.Squashed) != 0;
            _visual.localScale = SquashLook.Scale(squashed, ref _flatness, deltaSeconds);
        }
    }
}
