using CarRacer.Core.Art;
using CarRacer.Game.Driving;
using CarRacer.Game.Ui;
using UnityEngine;

namespace CarRacer.Game.Menu
{
    /// <summary>
    /// The garage's turntable (design doc §11): the chosen body, or a silly vehicle, in the chosen
    /// colour, turning slowly, filmed by its own camera into a texture the menu draws. It sits far
    /// below the menu so nothing else is in shot, and lights itself. The camera stands back for a
    /// vehicle longer than a garage car (<see cref="Turntable"/>).
    /// </summary>
    public sealed class GaragePreview : MonoBehaviour
    {
        private const float TurnDegreesPerSecond = 30f;

        private static readonly Vector3 Stage = new Vector3(0f, -1000f, 0f);

        // What the camera looks at over the turntable, and where it stands from there for a garage car.
        private static readonly Vector3 Target = new Vector3(0f, 0.5f, 0f);
        private static readonly Vector3 CameraOffset = new Vector3(0f, 1.3f, -4.6f);

        private Transform _turntable;
        private Transform _car;
        private Camera _camera;
        private CarModel _model;
        private Color _colour;

        /// <summary>What the preview camera sees, shown in the garage page's <c>Image</c>.</summary>
        public RenderTexture Texture { get; private set; }

        private void Awake()
        {
            Texture = new RenderTexture(512, 384, 16) { name = "Garage preview" };

            _turntable = new GameObject("Turntable").transform;
            _turntable.SetParent(transform, false);
            _turntable.position = Stage;

            var cameraObject = new GameObject("Garage camera");
            cameraObject.transform.SetParent(transform, false);
            cameraObject.transform.position = Stage + Target + CameraOffset;
            cameraObject.transform.LookAt(Stage + Target);
            _camera = cameraObject.AddComponent<Camera>();
            _camera.targetTexture = Texture;
            _camera.clearFlags = CameraClearFlags.SolidColor;
            _camera.backgroundColor = UiKit.Background;
            _camera.fieldOfView = 35f;
            _camera.nearClipPlane = 0.3f;
            _camera.farClipPlane = 20f;

            var light = new GameObject("Garage light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.None;
            light.transform.SetParent(transform, false);
            light.transform.rotation = Quaternion.Euler(45f, -35f, 0f);
        }

        /// <summary>Shows <paramref name="model"/> in <paramref name="colour"/>, rebuilding the car only when either changes.</summary>
        public void Show(CarModel model, Color colour)
        {
            if (_car != null && model == _model && colour == _colour)
            {
                return;
            }

            if (_car != null)
            {
                Destroy(_car.gameObject);
            }

            _model = model;
            _colour = colour;
            _car = new GameObject("Car").transform;
            _car.SetParent(_turntable, false);
            float distance = 1f;
            if (CarBodies.TryBuild(_car, colour, model))
            {
                var bounds = _car.GetComponentInChildren<MeshFilter>().sharedMesh.bounds;
                distance = Turntable.CameraDistance(bounds.min.ToCore(), bounds.max.ToCore(), model.Scale);
            }
            else
            {
                SimpleMaterials.Part(PrimitiveType.Cube, _car, new Vector3(0f, 0.45f, 0f), new Vector3(1.3f, 0.6f, 2.3f), SimpleMaterials.Get(colour));
            }

            _camera.transform.position = Stage + Target + CameraOffset * distance;
        }

        private void Update()
        {
            _turntable.Rotate(0f, TurnDegreesPerSecond * Time.unscaledDeltaTime, 0f);
        }

        private void OnDestroy()
        {
            if (_camera != null)
            {
                _camera.targetTexture = null;
            }

            if (Texture != null)
            {
                Texture.Release();
                Destroy(Texture);
            }
        }
    }
}
