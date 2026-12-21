using CarRacer.Core.Arena;
using CarRacer.Core.Driving;
using CarRacer.Core.Numerics;
using CarRacer.Core.Physics;
using CarRacer.Core.Track;
using CarRacer.Game.Platform;
using UnityEngine;

namespace CarRacer.Game.Driving
{
    /// <summary>Supplies the driver's input each physics step (the local player, a bot, or a test).</summary>
    public interface ICarInputSource
    {
        CarInput Read();
    }

    /// <summary>
    /// The sphere-based car (design doc §4). A frictionless, non-rotating sphere rigidbody carries
    /// the car; every fixed step its horizontal velocity goes through <see cref="CarModel"/> and
    /// back, while gravity and collisions stay with the physics engine. The visible body is a child
    /// that turns to the car's heading and leans for show. Where damage is on (a race or practice,
    /// design doc §4), bumps, item hits and hard wall hits add to <see cref="Damage"/>, which costs
    /// top speed and acceleration; a wrecked car stops, takes no input, and comes back mended.
    /// In Monster Jam (design doc §7.0) it handles as a monster truck: it feels less gravity in the
    /// air, and it reports its landings, for the stunt scores. Cars pass through each other in the
    /// physics engine (<see cref="Layer"/>): a <c>BumpMonitor</c> resolves every car-to-car contact,
    /// pushing and turning the car through <see cref="AddImpulse"/> and <see cref="Lean"/>, and moving it
    /// out of the other through <see cref="Shift"/>. It steps after the scripts that bump it, so both cars
    /// of a pair this phone simulates are judged on the velocities they met at, before either takes its push.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class CarController : MonoBehaviour
    {
        public const float SphereRadius = 0.6f;

        /// <summary>
        /// The physics layer every car is on, which doesn't collide with itself: cars meet only through their bump
        /// monitors, whichever phone simulates them, as rectangles that push and turn each other (design doc §2.2).
        /// </summary>
        public const int Layer = 8;

        /// <summary>How far below the sphere the ground can be and still count as touching it.</summary>
        public const float GroundProbe = 0.25f;

        /// <summary>
        /// How near a wall a <see cref="Shift"/> can bring the car's middle: a little inside the sphere, as a sweep
        /// misses anything it starts out touching and the car may be resting against the wall.
        /// </summary>
        private const float ShiftProbeRadius = SphereRadius - 0.1f;

        /// <summary>How far short of a wall a shift stops, so that the next one's sweep still meets it.</summary>
        private const float ShiftGap = 0.05f;

        /// <summary>How quickly a wreck slides to a stop (per second, exponential).</summary>
        private const float WreckDrag = 4f;

        /// <summary>
        /// The longest gap between two <see cref="FaceGorillas"/> checks that still counts the slams between them.
        /// </summary>
        private const long MaxGorillaGapMs = 1000;

        /// <summary>A contact whose normal points more upward than this is the ground, not a wall.</summary>
        private const float WallNormalMaxY = 0.5f;

        /// <summary>What the car can stand on: anything but another car, which it passes through.</summary>
        internal const int GroundLayers = Physics.DefaultRaycastLayers & ~(1 << Layer);

        private static readonly BumpSettings BumpScale = new BumpSettings();

        /// <summary>A car that falls below this height is put back where it started.</summary>
        public const float FallLimit = -20f;

        /// <summary>How far the body swings into a drift; <c>RemoteCar</c> swings other phones' cars as far.</summary>
        public const float DriftVisualYawDegrees = 22f;

        private const float MaxLeanDegrees = 5f;
        private const float VisualSharpness = 10f;

        public CarTuning Tuning = new CarTuning();
        public ICarInputSource InputSource;

        /// <summary>This car's damage; see <see cref="DamageEnabled"/>.</summary>
        public readonly CarDamage Damage = new CarDamage();

        /// <summary>This car's stops in the pit lane (design doc §13), while <see cref="PitLane"/> is open.</summary>
        public readonly PitStop PitStop = new PitStop();

        /// <summary>
        /// The open pit lane of the track the car is on, or null; whoever runs the car sets it each step.
        /// </summary>
        public PitLane PitLane;

        /// <summary>
        /// The city whose barrier holds the car in while Tag is played (design doc §7.0), or null; whoever runs the car
        /// sets it each step.
        /// </summary>
        public CityLayout City;

        /// <summary>The smoke that shows this car's damage, if it has any.</summary>
        public CarSmoke Smoke;

        /// <summary>The marks its tyres leave where it slides, if it leaves any.</summary>
        public CarSkids Skids;

        /// <summary>The flame out of its exhaust while it boosts, if it has one.</summary>
        public CarExhaust Exhaust;

        /// <summary>Its body's handling ratings (design doc §4), applied unless the host turns car stats off.</summary>
        public CarStats BodyStats = CarStats.Balanced;

        /// <summary>
        /// Its body's mass (<see cref="Core.Art.CarModel.Weight"/>), applied with <see cref="BodyStats"/>.
        /// </summary>
        public float BodyWeight = 1f;

        /// <summary>
        /// Its body's outline for bumps (<see cref="Core.Art.CarModel.Footprint"/>), whatever the rules.
        /// </summary>
        public Footprint Footprint { get; private set; } = Footprint.Car;

        /// <summary>Takes on a body's handling ratings, weight and footprint, as it drives in the lobby.</summary>
        public void Handle(Core.Art.CarModel body)
        {
            BodyStats = body.Stats;
            BodyWeight = body.Weight;
            Footprint = body.Footprint;
            UseBodyStats(true);
        }

        /// <summary>
        /// Drives with <see cref="BodyStats"/> and weighs <see cref="BodyWeight"/>, or, with car stats off for the
        /// event (design doc §11), like every other car. Mass divides every push the car takes
        /// (<see cref="AddImpulse"/>), so a heavy body is moved less by the same bump or blast.
        /// </summary>
        public void UseBodyStats(bool on)
        {
            _bodyStats = on;
            (on ? BodyStats : CarStats.Balanced).ApplyTo(Tuning);
            Tuning.MaxSpeed *= _speedEdge;
            Tuning.Acceleration *= _speedEdge;
            _body.mass = on ? BodyWeight : 1f;
        }

        /// <summary>
        /// How many times its own top speed and acceleration the car has: Tag's It has an edge and Reverse Tag's a
        /// handicap (<see cref="Core.Race.EventCars.SpeedEdge"/>), 1 otherwise.
        /// </summary>
        public float SpeedEdge
        {
            get => _speedEdge;
            set
            {
                if (value != _speedEdge)
                {
                    _speedEdge = value;
                    UseBodyStats(_bodyStats);
                }
            }
        }

        /// <summary>
        /// Whether hits damage the car: on in a race and in practice, off in the lobby and the arenas,
        /// which have their own rules. Turning it off mends the car.
        /// </summary>
        public bool DamageEnabled
        {
            get => _damageEnabled;
            set
            {
                if (!value)
                {
                    Damage.Reset();
                }

                _damageEnabled = value;
            }
        }

        /// <summary>While true the driver's input is ignored, e.g. on the grid before the start.</summary>
        public bool InputLocked;

        /// <summary>Whose car this is (set by whoever builds it in a session), so another car touching it knows who it hit.</summary>
        public byte PlayerId = byte.MaxValue;

        /// <summary>Monster truck handling for Monster Jam (design doc §7.0): big air and heavy hits.</summary>
        public bool MonsterTruck;

        private Rigidbody _body;
        private Transform _visual;
        private Vector3 _pendingImpulse;
        private float _pendingSpin;
        private bool _shoved;
        private Vector3 _pendingShift;
        private CarState _state;
        private Vector3 _spawnPosition;
        private float _spawnHeading;
        private float _visualDriftYaw;
        private float _visualLean;
        private bool _damageEnabled;
        private bool _bodyStats = true;
        private float _speedEdge = 1f;
        private bool _onBoostPad;
        private long? _gorillaClockMs;
        private float _flatness;
        private float _airSeconds;

        public CarState State => _state;

        /// <summary>The physics sphere's centre and velocity, as sent to other phones.</summary>
        public Vector3 BodyPosition => _body.position;
        public Vector3 BodyVelocity => _body.linearVelocity;

        public bool Grounded { get; private set; }
        public CarInput LastInput { get; private set; }

        /// <summary>
        /// How many pushes from <see cref="AddImpulse"/> the car has taken, wrapping round, counted as each moves it,
        /// for other phones showing it taking one they gave it (<see cref="Core.Net.CarStateMessage.Pushes"/>).
        /// </summary>
        public byte Pushes { get; private set; }

        /// <summary>
        /// The car was pushed by <see cref="AddImpulse"/> (a bump or a hit), by this impulse scaled to a garage car's
        /// weight, so a heavy car is jolted as much less as it is moved less.
        /// </summary>
        public event System.Action<Vector3> Pushed;

        /// <summary>A drift released a boost of this tier (1..3), or the car ran onto a boost pad.</summary>
        public event System.Action<int> BoostReleased;

        /// <summary>The car was just wrecked by damage.</summary>
        public event System.Action WreckedNow;

        /// <summary>A gorilla's hammer just squashed the car.</summary>
        public event System.Action SquashedNow;

        /// <summary>The car landed after this many seconds off the ground.</summary>
        public event System.Action<float> Landed;

        /// <summary>What the car weighs now: <see cref="BodyWeight"/>, or 1 with car stats off.</summary>
        public float Mass => _body.mass;

        /// <summary>The car as a <c>BumpMonitor</c> sees it.</summary>
        public CarBody BumpBody =>
            new CarBody(BodyPosition.ToCore(), BodyVelocity.ToCore(), Mass, _state.Heading, Footprint);

        /// <summary>Speed along the car's heading in m/s; negative when reversing.</summary>
        public float ForwardSpeed => _body == null ? 0f : Vector3.Dot(_body.linearVelocity, _state.Forward.ToUnity());

        public void Initialise(Transform visual)
        {
            _body = GetComponent<Rigidbody>();
            _visual = visual;
        }

        /// <summary>
        /// Puts the car at <paramref name="position"/> facing <paramref name="heading"/> (radians, 0 = +Z), moving at
        /// <paramref name="velocity"/>. Setting the speed is no bump, so unlike <see cref="AddImpulse"/> this raises no
        /// <see cref="Pushed"/>.
        /// </summary>
        public void Place(Vector3 position, float heading, Vector3 velocity = default)
        {
            _spawnPosition = position;
            _spawnHeading = heading;
            Respawn();
            _body.linearVelocity = velocity;
        }

        /// <summary>
        /// Pushes the car (mass × Δv) and turns it <paramref name="spin"/> rad/s faster, clockwise from above, e.g. a
        /// car-to-car bump. Applied at the start of the next physics step, before the handling model. It breaks the
        /// tyres loose, so a slide sideways goes on until they catch up (<see cref="CarModel.Shove"/>); grip then
        /// straightens the car up and its tyres take the turn away.
        /// </summary>
        public void AddImpulse(Vector3 impulse, float spin = 0f)
        {
            Lean(impulse, spin);
            _shoved = true;
            Pushed?.Invoke(impulse / _body.mass);
        }

        /// <summary>
        /// Pushes and turns the car like <see cref="AddImpulse"/>, but as it leans on a car it is still touching after
        /// a bump rather than bumps it: no <see cref="Pushed"/>, so no crunch or buzz, and its tyres keep their grip.
        /// </summary>
        public void Lean(Vector3 impulse, float spin)
        {
            _pendingImpulse += impulse;
            _pendingSpin += spin;
        }

        /// <summary>
        /// Moves the car by <paramref name="offset"/> at the start of the next physics step, out of another car it
        /// overlaps, but never through a wall. A squashed car stays where the hammer left it.
        /// </summary>
        public void Shift(Vector3 offset)
        {
            _pendingShift += offset;
        }

        /// <summary>Starts a boost (the Boost item) of <paramref name="speed"/> extra top speed for <paramref name="seconds"/>.</summary>
        public void Boost(float speed, float seconds)
        {
            _state = CarModel.Boost(_state, speed, seconds);
        }

        /// <summary>
        /// Boosts the car while it is on one of <paramref name="extras"/>' pads (design doc §13), as hard as a
        /// <see cref="RampsAndBoosts.PadBoostTier"/> drift, and raises <see cref="BoostReleased"/> as it runs on. A
        /// wrecked or spun-out car gets nothing; null means no pads are out.
        /// </summary>
        public void RideBoostPads(RampsAndBoosts extras)
        {
            bool onPad = extras != null && !Damage.Wrecked && !_state.SpunOut && !_state.Squashed
                && extras.PadAt(_body.position.ToCore()) >= 0;
            if (onPad)
            {
                int tier = RampsAndBoosts.PadBoostTier;
                Boost(Tuning.BoostSpeeds[tier - 1], Tuning.BoostDurations[tier - 1]);
                if (!_onBoostPad)
                {
                    BoostReleased?.Invoke(tier);
                }
            }

            _onBoostPad = onPad;
        }

        /// <summary>
        /// Squashes the car if one of <paramref name="gorillas"/>' hammers (design doc §13) landed on it since the last
        /// check, with the host's clock now reading <paramref name="hostMs"/>. Call it every physics step, with null
        /// when no gorillas are out. A check more than <see cref="MaxGorillaGapMs"/> after the last one (a bot's first
        /// step of a race) only starts the clock, so a slam long before can't land on the car where it is now.
        /// </summary>
        public void FaceGorillas(Gorillas gorillas, long hostMs)
        {
            long? before = _gorillaClockMs;
            _gorillaClockMs = hostMs;
            bool fresh = before.HasValue && hostMs - before.Value <= MaxGorillaGapMs;
            bool hit = gorillas != null && fresh && !_state.Squashed
                && gorillas.HitBy(_body.position.ToCore(), before.Value, hostMs) >= 0;
            if (hit)
            {
                Squash();
            }
        }

        /// <summary>Squashes the car flat (a gorilla's hammer): it stops dead, out of control for a moment.</summary>
        public void Squash()
        {
            _state = CarModel.Squash(_state, Tuning);
            _body.linearVelocity = new Vector3(0f, Mathf.Min(0f, _body.linearVelocity.y), 0f);
            SquashedNow?.Invoke();
        }

        /// <summary>
        /// Spins the car out (an item hit): no control for a moment, and by chance it comes out the wrong way round.
        /// </summary>
        public void SpinOut()
        {
            _state = CarModel.SpinOut(_state, Tuning, Random.value < Tuning.SpinWrongWayChance);
        }

        /// <summary>
        /// Oils its tyres (an Oil slick): the car skates on, slewing round to a random side, until they bite again.
        /// </summary>
        public void Slip()
        {
            _state = CarModel.Slip(_state, Tuning, Random.value < 0.5f ? -1 : 1);
        }

        /// <summary>
        /// Pops a tyre on a random side (Nails): the car limps on the flat for a while, pulling towards it.
        /// </summary>
        public void PopTyre()
        {
            _state = CarModel.PopTyre(_state, Tuning, Random.value < 0.5f ? -1 : 1);
        }

        /// <summary>
        /// Damage from a bump with another car that pushed this one by <paramref name="impulse"/>
        /// (mass × Δv), as <c>BumpMonitor</c> resolved it. <c>BumpResolver</c> sizes and clamps bumps
        /// per unit of reduced mass, which for two cars of equal mass is half a car's, so the impulse
        /// is measured the same way here; that puts it on the same scale as a closing speed and lets
        /// the hardest bump do the full damage. A heavier car takes as much less damage as it is
        /// pushed less. A car in the pit lane takes none, so cars queuing there can't undo the crew's work.
        /// </summary>
        public void TakeBump(Vector3 impulse)
        {
            impulse.y = 0f;
            float hit = impulse.magnitude / (BumpMonitor.ReducedMass * _body.mass);
            Damaged(_damageEnabled && !PitStop.InLane && Damage.AddBump(hit, BumpScale));
        }

        /// <summary>Damage from an item hit that landed (not one a Shield soaked up).</summary>
        public void TakeItemHit() => Damaged(_damageEnabled && Damage.AddItemHit());

        private void Damaged(bool wrecked)
        {
            if (wrecked)
            {
                _state = CarModel.Wreck(_state, Tuning);
                WreckedNow?.Invoke();
            }
        }

        /// <summary>
        /// Contacts the physics engine resolves: a hard hit on a wall damages the car by how fast it
        /// was going straight into it. Ground contacts don't count. Other cars never touch it here
        /// (<see cref="Layer"/>); <c>BumpMonitor</c> resolves those, and they call <see cref="TakeBump"/>.
        /// </summary>
        private void OnCollisionEnter(Collision collision)
        {
            if (!_damageEnabled || collision.contactCount == 0)
            {
                return;
            }

            var normal = collision.GetContact(0).normal;
            if (normal.y > WallNormalMaxY)
            {
                return;
            }

            Damaged(Damage.AddWallHit(Mathf.Abs(Vector3.Dot(collision.relativeVelocity, normal))));
        }

        private void Respawn()
        {
            _pendingImpulse = Vector3.zero;
            _pendingSpin = 0f;
            _pendingShift = Vector3.zero;
            _shoved = false;
            _airSeconds = 0f;
            _body.position = _spawnPosition;
            transform.position = _spawnPosition;
            _body.linearVelocity = Vector3.zero;
            _state = new CarState { Heading = _spawnHeading };
            Damage.Reset();
            PitStop.Clear();
            _visualDriftYaw = 0f;
            _visualLean = 0f;
            UpdateVisual(0f);
        }

        private void FixedUpdate()
        {
            if (_pendingShift != Vector3.zero && !_state.Squashed)
            {
                _body.position += ShortOfWalls(_pendingShift);
            }

            _pendingShift = Vector3.zero;
            bool wasGrounded = Grounded;
            Grounded = Physics.Raycast(_body.position, Vector3.down, SphereRadius + GroundProbe, GroundLayers, QueryTriggerInteraction.Ignore);
            if (!Grounded)
            {
                _airSeconds += Time.fixedDeltaTime;
            }
            else if (!wasGrounded && _airSeconds > 0f)
            {
                Landed?.Invoke(_airSeconds);
                _airSeconds = 0f;
            }
            Damage.Tick(Time.fixedDeltaTime);
            var wayOut = PitStop.WalledIn(PitLane, _body.position.ToCore());
            if (wayOut.HasValue)
            {
                MoveOut(wayOut.Value);
            }

            var inside = City?.BackInside(_body.position.ToCore());
            if (inside.HasValue)
            {
                PutAtRest(inside.Value);
            }

            PitStop.Step(PitLane, _body.position.ToCore(), ForwardSpeed, Damage, Time.fixedDeltaTime);
            bool wrecked = Damage.Wrecked;
            LastInput = InputLocked || wrecked || PitStop.Holding ? default : InputSource?.Read() ?? default;

            Vector3 velocity = _body.linearVelocity + _pendingImpulse / _body.mass;
            _pendingImpulse = Vector3.zero;
            _state.Velocity = velocity.ToCore();
            _state.KnockYawRate += _pendingSpin;
            _pendingSpin = 0f;
            if (_shoved)
            {
                _state = CarModel.Shove(_state);
                _shoved = false;
                Pushes++;
            }

            var before = _state;
            _state = CarModel.Step(
                _state,
                LastInput,
                Grounded,
                Time.fixedDeltaTime,
                Tuning,
                Damage.PerformanceFactor,
                PitStop.SpeedLimit,
                WaterRules.GripAt(_body.position.ToCore()));
            if (wrecked)
            {
                _state.Velocity *= Mathf.Exp(-WreckDrag * Time.fixedDeltaTime);
            }

            int boostTier = HapticPatterns.ReleasedBoostTier(before, _state, Time.fixedDeltaTime, Tuning);
            if (boostTier > 0)
            {
                BoostReleased?.Invoke(boostTier);
            }

            _body.linearVelocity = new Vector3(_state.Velocity.X, velocity.y, _state.Velocity.Z);
            _body.AddForce(Vector3.down * CarTuning.ExtraGravity, ForceMode.Acceleration);
            if (MonsterTruck && !Grounded)
            {
                _body.AddForce(Vector3.up * MonsterRules.AirLift, ForceMode.Acceleration);
            }

            if (!Grounded && SpaceRules.Contains(_body.position.ToCore()))
            {
                float pull = -Physics.gravity.y + CarTuning.ExtraGravity;
                _body.AddForce(Vector3.up * SpaceRules.AirLift(pull), ForceMode.Acceleration);
            }

            if (_body.position.y < FallLimit)
            {
                Respawn();
            }
        }

        /// <summary>
        /// As much of <paramref name="shift"/> as the car can move before it meets a wall. Setting a body's position
        /// skips the physics engine's own collision, so cars piling into one against a wall would push it through.
        /// </summary>
        private Vector3 ShortOfWalls(Vector3 shift)
        {
            float distance = shift.magnitude;
            bool blocked = Physics.SphereCast(
                _body.position,
                ShiftProbeRadius,
                shift,
                out var hit,
                distance + ShiftGap,
                GroundLayers,
                QueryTriggerInteraction.Ignore);
            return blocked ? shift * (Mathf.Max(0f, hit.distance - ShiftGap) / distance) : shift;
        }

        /// <summary>
        /// Puts the car at rest on <paramref name="road"/>, facing along it, as when the pits close round it (design
        /// doc §13). Unlike a respawn it keeps its damage, and its spawn point stays where it was.
        /// </summary>
        private void MoveOut(TrackSample road)
        {
            PutAtRest(road.Position);
            _state.Heading = Mathf.Atan2(road.Forward.X, road.Forward.Z);
        }

        /// <summary>Stands the car still on the ground at <paramref name="ground"/>, facing as it was.</summary>
        private void PutAtRest(Vec3 ground)
        {
            var position = ground.ToUnity() + Vector3.up * (SphereRadius + 0.1f);
            _body.position = position;
            transform.position = position;
            _body.linearVelocity = Vector3.zero;
        }

        private void Update()
        {
            UpdateVisual(Time.deltaTime);
            if (Smoke != null)
            {
                Smoke.Level = Damage.SmokeLevel;
            }

            if (Skids != null)
            {
                var at = transform.position.ToCore();
                float slide = SkidMarks.Trail(at, _state.Heading, _state.Velocity, _state.Drifting);
                Skids.Slide = Grounded ? slide : 0f;
            }

            if (Exhaust != null)
            {
                Exhaust.Burning = _state.BoostSecondsLeft > 0f;
            }
        }

        private void UpdateVisual(float dt)
        {
            if (_visual == null)
            {
                return;
            }

            // Kart-style drift: the body swings out into the slide. It also leans out of turns.
            float blend = dt > 0f ? 1f - Mathf.Exp(-VisualSharpness * dt) : 1f;
            float targetDriftYaw = _state.Drifting ? _state.DriftDirection * DriftVisualYawDegrees : 0f;
            float speedFraction = Mathf.Clamp01(Mathf.Abs(ForwardSpeed) / Tuning.MaxSpeed);
            // Reduced motion (design doc §6) keeps the drift swing, which shows the slide, but not the lean.
            float targetLean = Accessibility.ReducedMotion ? 0f : -LastInput.Steer * speedFraction * MaxLeanDegrees;
            _visualDriftYaw = Mathf.Lerp(_visualDriftYaw, targetDriftYaw, blend);
            _visualLean = Mathf.Lerp(_visualLean, targetLean, blend);

            float roll = _visualLean + FlatTyreLook.Roll(_state.FlatSide);
            float yaw = _state.Heading * Mathf.Rad2Deg + _visualDriftYaw;
            BoatLook.Pose(_visual, transform.position, yaw, roll, speedFraction, PlayerId);
            _visual.localScale = SquashLook.Scale(_state.Squashed, ref _flatness, dt);
        }
    }
}
