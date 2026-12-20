using CarRacer.Core.Driving;
using CarRacer.Core.Numerics;
using CarRacer.Core.Physics;
using CarRacer.Core.Track;
using CarRacer.Game.Arenas;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRacer.Game.Driving
{
    /// <summary>
    /// The tyre marks a car leaves where it slides (design doc §13): <see cref="SkidMarks"/> lays them on the ground
    /// under its rear wheels, and they are drawn as one mesh that darkens whatever is under it, or on the water foams
    /// it white as a boat's wake. The mesh belongs to the world rather than the car, so the marks stay put as the car
    /// drives on; whoever owns the car sets <see cref="Slide"/> each frame, as with <see cref="CarSmoke"/>.
    /// </summary>
    public sealed class CarSkids : MonoBehaviour
    {
        /// <summary>The most quads a car's marks keep: several seconds of sliding on both wheels.</summary>
        private const int Quads = 320;

        /// <summary>How far above the ground the marks are drawn, so they don't flicker in and out of it.</summary>
        private const float Lift = 0.03f;

        /// <summary>How far above and below a wheel the ground is looked for: any lower, it is in the air.</summary>
        private const float Reach = 0.4f;

        private static readonly Color32 Rubber = new Color32(40, 38, 36, 0);
        private static readonly Color32 Foam = new Color32(235, 245, 250, 0);

        private readonly SkidMarks _marks = new SkidMarks(Quads, 2);
        private Transform _visual;
        private Mesh _mesh;
        private MeshRenderer _renderer;
        private Vector3[] _vertices;
        private Vector2[] _uvs;
        private Color32[] _colours;
        private int _sent;

        /// <summary>How hard the car slides, 0 to 1 (<see cref="SkidMarks.Slide"/>).</summary>
        public float Slide { get; set; }

        /// <summary>The outline of the car's body, which places its rear wheels.</summary>
        public Footprint Footprint { get; set; } = Footprint.Car;

        /// <param name="visual">The car's body, whose underside and swing into a drift place its rear wheels.</param>
        public static CarSkids Build(Transform car, Transform visual, Footprint footprint)
        {
            var skids = car.gameObject.AddComponent<CarSkids>();
            skids._visual = visual;
            skids.Footprint = footprint;
            return skids;
        }

        private void LateUpdate()
        {
            float now = Time.time;
            float yaw = _visual.eulerAngles.y * Mathf.Deg2Rad;
            var (left, right) = SkidMarks.RearWheels(_visual.position.ToCore(), yaw, Footprint);
            Roll(0, left, now);
            Roll(1, right, now);
            Draw(now, WaterRules.Contains(_visual.position.ToCore()));
        }

        private void Roll(int wheel, Vec3 at, float now)
        {
            var ray = new Ray(at.ToUnity() + Vector3.up * Reach, Vector3.down);
            var triggers = QueryTriggerInteraction.Ignore;
            if (Slide > 0f && Physics.Raycast(ray, out var hit, 2f * Reach, CarController.GroundLayers, triggers))
            {
                _marks.Roll(wheel, (hit.point + hit.normal * Lift).ToCore(), Slide, now);
            }
            else
            {
                _marks.Roll(wheel, at, 0f, now);
            }
        }

        private void Draw(float now, bool afloat)
        {
            bool showing = _marks.Showing(now);
            if (_renderer == null && showing)
            {
                Create();
            }

            if (_renderer == null)
            {
                return;
            }

            _renderer.enabled = showing;
            if (!showing)
            {
                return;
            }

            if (_sent != _marks.Version)
            {
                for (int i = 0; i < _vertices.Length; i++)
                {
                    _vertices[i] = _marks.Positions[i].ToUnity();
                    _uvs[i] = _marks.Uvs[i].ToUnity();
                }

                _mesh.vertices = _vertices;
                _mesh.uv = _uvs;

                // Only assigning triangles recomputes the bounds, and they were assigned before any mark was laid.
                _mesh.RecalculateBounds();
                _sent = _marks.Version;
            }

            var colour = afloat ? Foam : Rubber;
            for (int i = 0; i < _colours.Length; i++)
            {
                colour.a = (byte)(255f * _marks.Opacity(i, now));
                _colours[i] = colour;
            }

            _mesh.colors32 = _colours;
            _renderer.sharedMaterial = afloat ? Surfaces.Wake() : Surfaces.SkidMark();
        }

        private void Create()
        {
            int count = _marks.Positions.Length;
            _vertices = new Vector3[count];
            _uvs = new Vector2[count];
            _colours = new Color32[count];

            _mesh = new Mesh { name = name + " skid marks" };
            _mesh.MarkDynamic();
            _mesh.vertices = _vertices;
            _mesh.uv = _uvs;
            _mesh.colors32 = _colours;
            _mesh.triangles = _marks.Triangles;

            var drawn = new GameObject(_mesh.name);
            drawn.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = drawn.AddComponent<MeshRenderer>();
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
        }

        private void OnDestroy()
        {
            if (_renderer != null)
            {
                Destroy(_renderer.gameObject);
                Destroy(_mesh);
            }
        }
    }
}
