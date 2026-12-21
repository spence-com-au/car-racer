using System.Collections.Generic;
using CarRacer.Core.Arena;
using CarRacer.Core.Art;
using CarRacer.Core.Driving;
using CarRacer.Core.Numerics;
using CarRacer.Core.Race;
using CarRacer.Core.Track;
using CarRacer.Game.Arenas;
using CarRacer.Game.Audio;
using CarRacer.Game.Driving;
using CarRacer.Game.Net;
using CarRacer.Game.Platform;
using UnityEngine;
using ShadowCastingMode = UnityEngine.Rendering.ShadowCastingMode;
using CarModel = CarRacer.Core.Art.CarModel;

namespace CarRacer.Game.Screens
{
    /// <summary>
    /// The driving screen, for practice and for every event: all the built-in tracks (cars are on
    /// one at a time; only that one is drawn), the Battle and Monster Jam arenas in a session, the chase
    /// camera, touch/keyboard/gamepad controls and the HUD. Alone it holds one car for practice;
    /// given a <see cref="NetworkSession"/> it holds everyone in the session (see
    /// <see cref="NetworkedCars"/>), whose race flow runs the lobby, events and results on it.
    /// The demo holds an offline session of bots, with the camera on them and no controls.
    /// Everything is built from code under one root object, so destroying it cleans up the whole
    /// scene; it also destroys the session, which NGO needs on a root object of its own.
    /// </summary>
    public sealed class TrackScreen : MonoBehaviour
    {
        /// <summary>Who the screen is for.</summary>
        private enum Use
        {
            /// <summary>A player, in practice or a session.</summary>
            Driving,

            /// <summary>A dedicated host (design doc §2.3), which draws nothing.</summary>
            Server,

            /// <summary>Someone watching the demo (design doc §7.3).</summary>
            Demo,
        }

        /// <summary>How high the grass is: just below the road, so it never shows through.</summary>
        private const float GrassHeight = -0.05f;

        private static readonly Color PitBoxColour = new Color(0.95f, 0.8f, 0.15f);

        private readonly List<Object> _owned = new List<Object>();

        /// <summary>Each track's road, walls and scenery, by catalog index; only the current track's are drawn.</summary>
        private readonly List<Renderer[]> _trackRenderers = new List<Renderer[]>();

        /// <summary>
        /// Each track's wall across its pit lane's mouths, up while the lane is closed; null for one without.
        /// </summary>
        private readonly List<GameObject> _pitMouths = new List<GameObject>();

        private ICarInputSource _inputSource;
        private PlayerCarInput _playerInput;
        private NetworkSession _session;
        private ArenaVenues _venues;
        private RampsAndBoostsView _rampsAndBoosts;
        private GorillasView _gorillas;

        /// <summary>The index of the city showing, or -1 for none.</summary>
        private int _shownCity = -1;

        public CarController Car { get; private set; }
        public Color CarColour { get; private set; }
        public ChaseCamera CameraRig { get; private set; }

        /// <summary>The track cars are on: one of <see cref="TrackCatalog.Layouts"/>, all of which are built.</summary>
        public TrackLayout Track => TrackCatalog.Layouts[TrackIndex];

        public int TrackIndex { get; private set; }

        /// <summary>The city of the Tag event under way, as its countdown set it.</summary>
        public CityLayout EventCity =>
            CityCatalog.Layouts[_session != null && _session.Race != null ? CityCatalog.Clamp(_session.Race.City) : 0];

        /// <summary>The city cars must stay in: <see cref="EventCity"/> while Tag is being played, or null.</summary>
        public CityLayout FencedCity
        {
            get
            {
                var race = _session != null ? _session.Race : null;
                return race != null && race.Phase == RacePhase.Racing && TagRules.IsTag(race.Mode) ? EventCity : null;
            }
        }

        /// <summary>The hosted or joined session, if any.</summary>
        public NetworkSession Session => _session;

        /// <summary>The current track's ramps and boost pads while they are out (design doc §13), or null.</summary>
        public RampsAndBoosts RampsAndBoosts { get; private set; }

        /// <summary>The current track's gorillas while they are out (design doc §13), or null.</summary>
        public Gorillas Gorillas { get; private set; }

        /// <summary>
        /// The current track's pit lane while it is open (design doc §13), or null while it is walled off.
        /// </summary>
        public PitLane PitLane { get; private set; }

        /// <summary>The host's clock in a session, which the gorillas swing by, or this phone's in practice.</summary>
        public long ClockMs => _session != null ? _session.HostNowMs : NetworkSession.NowMs;

        /// <summary>The player's own controls; null when a test drives the car.</summary>
        public PlayerCarInput PlayerInput => _playerInput;

        /// <summary>Shows the Item button (in a race), labelled with the item held, and lets touches press it.</summary>
        public bool ShowItemButton
        {
            get => _playerInput != null && _playerInput.ShowItem;
            set
            {
                if (_playerInput != null)
                {
                    _playerInput.ShowItem = value;
                }
            }
        }

        public string ItemButtonLabel { get; set; } = string.Empty;

        /// <summary>
        /// Builds the screen. Pass <paramref name="inputOverride"/> to drive the car from a test instead
        /// of the player's devices, and <paramref name="startSession"/> to start a hosted or joined
        /// session (destroyed with the screen).
        /// </summary>
        public static TrackScreen Create(ICarInputSource inputOverride = null, System.Func<NetworkSession> startSession = null)
        {
            var screen = new GameObject("Track screen").AddComponent<TrackScreen>();
            screen.Build(inputOverride, startSession, Use.Driving);
            return screen;
        }

        /// <summary>
        /// Builds the screen for a dedicated host (a server, design doc §2.3): the tracks, arenas and
        /// everyone's cars, which the host needs for bots, item hits and standings, but no car,
        /// camera, controls or HUD of its own.
        /// </summary>
        public static TrackScreen CreateServer(System.Func<NetworkSession> startSession)
        {
            var screen = new GameObject("Track screen").AddComponent<TrackScreen>();
            screen.Build(null, startSession, Use.Server);
            return screen;
        }

        /// <summary>
        /// Builds the screen for the demo (design doc §7.3): an offline session whose every car is a bot, with the
        /// camera following them and no controls, driving HUD or tips.
        /// </summary>
        public static TrackScreen CreateDemo()
        {
            var screen = new GameObject("Track screen").AddComponent<TrackScreen>();
            screen.Build(null, NetworkSession.StartDemo, Use.Demo);
            return screen;
        }

        private void Build(ICarInputSource inputOverride, System.Func<NetworkSession> startSession, Use use)
        {
            // Fixed 50 Hz physics on every device (design doc §4).
            Time.fixedDeltaTime = 0.02f;

            Daylight.Set(transform);
            foreach (var layout in TrackCatalog.Layouts)
            {
                BuildTrack(layout);
            }

            BuildWorldGround();
            DrawOnlyCurrentTrack();
            _rampsAndBoosts = RampsAndBoostsView.Build(transform);
            _gorillas = GorillasView.Build(transform);
            if (use == Use.Server)
            {
                StartSession(startSession);
                return;
            }

            if (inputOverride != null)
            {
                _inputSource = inputOverride;
            }
            else if (use == Use.Driving)
            {
                _playerInput = gameObject.AddComponent<PlayerCarInput>();
                _inputSource = _playerInput;
            }

            var cameraObject = new GameObject("Chase camera");
            cameraObject.transform.SetParent(transform, false);
            var unityCamera = cameraObject.AddComponent<Camera>();
            unityCamera.tag = "MainCamera";
            Daylight.Show(unityCamera);
            unityCamera.nearClipPlane = 0.3f;
            unityCamera.farClipPlane = TrackCatalog.ViewDistance;
            cameraObject.AddComponent<AudioListener>();
            CameraRig = cameraObject.AddComponent<ChaseCamera>();
            CameraRig.LookBackInput = _playerInput;

            // Until this phone's car exists (a guest waiting to join), look over the track.
            cameraObject.transform.position = new Vector3(45f, 70f, -70f);
            cameraObject.transform.LookAt(new Vector3(45f, 0f, 30f));

            gameObject.AddComponent<MusicDirector>().Initialise(this);
            if (use == Use.Demo)
            {
                StartSession(startSession);
                gameObject.AddComponent<DemoDirector>().Initialise(this);
                return;
            }

            gameObject.AddComponent<RaceHud>().Initialise(this);
            DrivingTipsPanel.ShowIfNew(this, _playerInput);
            if (startSession == null)
            {
                // Practice: the car from the garage, which takes damage as in a race (design doc §4).
                SpawnLocalCar(0, CarColours.ForIndex(Garage.Colour), Garage.Model);
                Car.DamageEnabled = true;
            }
            else
            {
                StartSession(startSession);
            }
        }

        private void StartSession(System.Func<NetworkSession> startSession)
        {
            _session = startSession();
            _venues = ArenaVenues.Build(transform);
            gameObject.AddComponent<NetworkedCars>().Initialise(this, _session);
        }

        /// <summary>
        /// Builds a track's road, fenced walls, pit lane (walled off until <see cref="ShowPits"/> opens it) and, on
        /// Earth or the water, its own patch of ground (<see cref="TrackCatalog.Ground"/>) to land on, which
        /// <see cref="BuildWorldGround"/>'s grass or lake covers. In space there is nothing under the road to land on.
        /// </summary>
        private void BuildTrack(TrackLayout layout)
        {
            string name = layout.Definition.DisplayName;
            var setting = layout.Definition.Setting;
            if (setting != TrackSetting.Space)
            {
                var (minX, maxX, minZ, maxZ) = TrackCatalog.Ground(layout);

                // Unity's plane is 10 m square.
                var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
                ground.name = name + " ground";
                ground.transform.SetParent(transform, false);
                ground.transform.localPosition = new Vector3((minX + maxX) / 2f, GrassHeight, (minZ + maxZ) / 2f);
                ground.transform.localScale = new Vector3((maxX - minX) / 10f, 1f, (maxZ - minZ) / 10f);
                ground.GetComponent<Renderer>().enabled = false;
            }

            // The road, walls and scenery go under one object so they can be hidden together.
            var drawn = new GameObject(name).transform;
            drawn.SetParent(transform, false);
            var meshes = RoadMeshBuilder.Build(layout.Spline, layout.Definition.WallHeight, pit: layout.PitLane);
            var road = Surfaces.Road(setting);
            var wall = Surfaces.Wall(setting);
            AddSurface(drawn, name + " road", meshes.Road, road, ShadowCastingMode.Off);

            // Each wall is one-sided, facing the road; it shades the road only if its back casts too.
            AddSurface(drawn, name + " left wall", meshes.LeftWall, wall, ShadowCastingMode.TwoSided);
            AddSurface(drawn, name + " right wall", meshes.RightWall, wall, ShadowCastingMode.TwoSided);
            AddFence(drawn, name + " fences", meshes.Fences);
            GameObject mouths = null;
            if (meshes.PitRoad != null)
            {
                AddSurface(drawn, name + " pit lane", meshes.PitRoad, road, ShadowCastingMode.Off);
                AddSurface(drawn, name + " pit walls", meshes.PitWalls, wall, ShadowCastingMode.TwoSided);
                mouths = AddSurface(drawn, name + " pit mouths", meshes.PitMouths, wall, ShadowCastingMode.TwoSided);
                AddFence(mouths.transform, name + " pit mouth fences", meshes.PitMouthFences);

                // Painted just above the lane, so it has nothing for a car to catch on.
                var box = SimpleMaterials.Get(PitBoxColour);
                AddSurface(drawn, name + " pit box", meshes.PitBox, box, ShadowCastingMode.Off, solid: false);
            }

            _pitMouths.Add(mouths);
            var scenery = new List<Mesh>();
            TrackDressing.Build(drawn, layout, name, scenery);
            _owned.AddRange(scenery);
            _trackRenderers.Add(drawn.GetComponentsInChildren<Renderer>());
        }

        /// <summary>
        /// Every track is built, but with a 600 m view the others would all be drawn too (design doc
        /// §14). Only the track cars are on is drawn; the others keep their colliders, so nothing that
        /// is still on one falls through.
        /// </summary>
        private void DrawOnlyCurrentTrack()
        {
            for (int i = 0; i < _trackRenderers.Count; i++)
            {
                foreach (var renderer in _trackRenderers[i])
                {
                    renderer.enabled = i == TrackIndex;
                }
            }
        }

        /// <summary>
        /// Moves racing to track <paramref name="index"/> (clamped to the catalog). Cars aren't moved
        /// here; they go to the new track's grid when they line up. Returns true if the track changed.
        /// </summary>
        public bool UseTrack(int index)
        {
            index = TrackCatalog.Clamp(index);
            if (index == TrackIndex)
            {
                return false;
            }

            TrackIndex = index;
            DrawOnlyCurrentTrack();
            ShowRampsAndBoosts(RampsAndBoosts != null);
            ShowGorillas(Gorillas != null);
            ShowPits(PitLane != null);
            return true;
        }

        /// <summary>
        /// Puts the current track's ramps and boost pads out, or takes them in. In a session they follow the rules
        /// (<see cref="EventCars.RampsAndBoostsOut"/>) each frame; practice has none unless a test puts them out.
        /// </summary>
        public void ShowRampsAndBoosts(bool on)
        {
            _rampsAndBoosts.Show(on ? TrackIndex : -1);
            RampsAndBoosts = on ? Track.RampsAndBoosts : null;
        }

        /// <summary>
        /// Puts the current track's gorillas out, or takes them in, as <see cref="ShowRampsAndBoosts"/> does the ramps.
        /// </summary>
        public void ShowGorillas(bool on)
        {
            _gorillas.Show(on ? TrackIndex : -1);
            Gorillas = on ? Track.Gorillas : null;
        }

        /// <summary>
        /// Opens the current track's pit lane, or walls its mouths off again, as <see cref="ShowRampsAndBoosts"/> puts
        /// the ramps out. Every other track's stays walled off.
        /// </summary>
        public void ShowPits(bool open)
        {
            PitLane = open ? Track.PitLane : null;
            for (int i = 0; i < _pitMouths.Count; i++)
            {
                bool closed = PitLane == null || i != TrackIndex;
                if (_pitMouths[i] != null && _pitMouths[i].activeSelf != closed)
                {
                    _pitMouths[i].SetActive(closed);
                }
            }
        }

        private void Update()
        {
            var race = _session != null ? _session.Race : null;
            if (race != null)
            {
                var next = _session.Settings.Rules;
                ShowRampsAndBoosts(EventCars.RampsAndBoostsOut(race.Mode, race.Phase, race.Rules, next));
                ShowGorillas(EventCars.GorillasOut(race.Mode, race.Phase, race.Rules, next));
                ShowPits(EventCars.PitsOpen(race.Mode, race.Phase, race.Rules, next));
                int city = EventCars.InCity(race.Mode, race.Phase) ? CityCatalog.Clamp(race.City) : -1;
                if (city != _shownCity)
                {
                    if (_shownCity >= 0)
                    {
                        _venues.Cities[_shownCity].Show(false);
                    }

                    if (city >= 0)
                    {
                        _venues.Cities[city].Show(true);
                    }

                    _shownCity = city;
                    Daylight.InCity(city >= 0 ? CityCatalog.Layouts[city].Look : null);
                }
            }

            _gorillas.Pose(ClockMs);
            if (!Accessibility.ReducedMotion)
            {
                Surfaces.DriftWater(Time.time);
            }

            if (CameraRig != null)
            {
                Daylight.Follow(CameraRig.transform.position);
            }
        }

        /// <summary>
        /// This phone's own car takes a boost from any pad it is on, is squashed by any hammer that lands on it and
        /// stops in the pits if they are open; the host's bots do the same in <c>BotCars</c>.
        /// </summary>
        private void FixedUpdate()
        {
            if (Car != null)
            {
                Car.PitLane = PitLane;
                Car.City = FencedCity;
                Car.RideBoostPads(RampsAndBoosts);
                Car.FaceGorillas(Gorillas, ClockMs);
            }
        }

        /// <summary>Switches to the track of the race under way, if any; called by everything that lines cars up, so whichever runs first wins.</summary>
        public void FollowEventTrack(IRaceView race)
        {
            if (race != null && race.Phase != RacePhase.Lobby && race.Mode == GameMode.Race)
            {
                UseTrack(race.TrackIndex);
            }
        }

        /// <summary>Creates this phone's car (<paramref name="body"/>, or the race car) on grid slot <paramref name="slot"/> and points the camera at it.</summary>
        public void SpawnLocalCar(int slot, Color colour, CarModel body = null)
        {
            if (Car != null)
            {
                Destroy(Car.gameObject);
            }

            Car = CarFactory.Build("Car", colour, transform, body: body);
            CarColour = colour;
            Car.InputSource = _inputSource;
            CameraRig.Target = Car;
            PlaceLocalCarOnGrid(slot);
        }

        /// <summary>
        /// Gives this phone's car another body or colour where it stands (picking a car in the lobby), or makes it a
        /// monster truck (Monster Jam) or a boat (on the water).
        /// </summary>
        public void ReplaceLocalCarBody(Color colour, CarModel body, BodyStyle style = BodyStyle.Car)
        {
            if (Car == null)
            {
                return;
            }

            CarFactory.ReplaceBody(Car.gameObject, colour, body, style);
            CarColour = colour;
        }

        /// <summary>Puts this phone's car back at rest on grid slot <paramref name="slot"/>, e.g. for a race start.</summary>
        public void PlaceLocalCarOnGrid(int slot) => PlaceLocalCarAtStart(slot, GameMode.Race);

        /// <summary>
        /// Puts this phone's car at rest on its starting spot for <paramref name="mode"/>: grid slot
        /// <paramref name="slot"/> on the track, or spot <paramref name="slot"/> round an arena, and
        /// switches to the overhead camera in Battle (design doc §6). Monster Jam keeps the
        /// chase camera, to see the jumps, and Tag, to see down the streets.
        /// </summary>
        public void PlaceLocalCarAtStart(int slot, GameMode mode)
        {
            PlaceAtStart(Car, slot, mode);
            CameraRig.ArenaCentre = mode == GameMode.Battle ? ArenaLayout.CentreFor(mode).ToUnity() : (Vector3?)null;
            CameraRig.Snap();
        }

        /// <summary>
        /// Puts <paramref name="car"/> at rest on starting spot <paramref name="slot"/> for <paramref name="mode"/>: in
        /// Tag, in the city the event's countdown named.
        /// </summary>
        public void PlaceAtStart(CarController car, int slot, GameMode mode)
        {
            Vec3 position;
            Vec3 forward;
            if (mode == GameMode.Race)
            {
                var grid = Track.StartGrid(slot + 1)[slot];
                position = grid.Position;
                forward = grid.Forward;
            }
            else
            {
                var spot = TagRules.IsTag(mode) ? EventCity.StartSlot(slot) : ArenaLayout.StartSlotFor(mode, slot);
                position = spot.Position;
                forward = spot.Forward;
            }

            car.Place(position.ToUnity() + Vector3.up * (CarController.SphereRadius + 0.1f), Mathf.Atan2(forward.X, forward.Z));
        }

        /// <summary>
        /// Lays grass under the whole scene, out of sight past every track and arena
        /// (<see cref="TrackCatalog.WorldGround"/>), so the world never ends at the edge of one's own ground, and the
        /// lake round the water tracks (<see cref="TrackCatalog.Lake"/>) the same way. They are only drawn: cars land
        /// on their track's ground or their arena's floor.
        /// </summary>
        private void BuildWorldGround()
        {
            // The grid's u and v are metres, so each takes the texture a 1 m patch would.
            LayGround("World ground", TrackCatalog.WorldGround(), Surfaces.Grass(1f, 1f));
            LayGround("Lake", TrackCatalog.Lake(), Surfaces.Water(1f, 1f));
        }

        private void LayGround(string name, (float MinX, float MaxX, float MinZ, float MaxZ) extent, Material material)
        {
            var mesh = GroundMeshBuilder.Build(extent.MinX, extent.MaxX, extent.MinZ, extent.MaxZ, GrassHeight);
            _owned.Add(material);
            AddSurface(transform, name, mesh, material, ShadowCastingMode.Off, solid: false);
        }

        private GameObject AddSurface(
            Transform parent, string name, MeshData data, Material material, ShadowCastingMode shadows, bool solid = true)
        {
            var mesh = data.ToUnityMesh(name);
            if (Surfaces.IsWater(material))
            {
                mesh.RecalculateTangents();
            }

            _owned.Add(mesh);
            var surface = new GameObject(name);
            surface.transform.SetParent(parent, false);
            surface.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = surface.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadows;
            if (solid)
            {
                surface.AddComponent<MeshCollider>().sharedMesh = mesh;
            }

            return surface;
        }

        /// <summary>An invisible fence on top of walls (design doc §13), there only to collide with.</summary>
        private void AddFence(Transform parent, string name, MeshData data)
        {
            var mesh = data.ToUnityMesh(name);
            _owned.Add(mesh);
            var fence = new GameObject(name);
            fence.transform.SetParent(parent, false);
            fence.AddComponent<MeshCollider>().sharedMesh = mesh;
        }

        private void OnDestroy()
        {
            foreach (var owned in _owned)
            {
                Destroy(owned);
            }

            if (_session != null)
            {
                Destroy(_session.gameObject);
            }
        }
    }
}
