using CarRacer.Game.Arenas;
using CarRacer.Game.Driving;
using UnityEngine;

namespace CarRacer.Game.Items
{
    /// <summary>
    /// The Shield item's look (design doc §13): a see-through bubble over a car, sitting on the ground round it. Like a
    /// soap bubble, it is clear where it faces the camera and glows where it curves away, so the car shows through and
    /// the bubble's outline stands out. It glows brightest where it meets the ground, and faint bands ripple up it. It
    /// swells into place when raised, and bursts outwards and fades when it goes.
    /// </summary>
    public sealed class ShieldBubble : MonoBehaviour
    {
        /// <summary>
        /// Its radius across the ground and its height above it, in metres, and how far into the ground it goes, as a
        /// share of its height, so it still meets the ground on a slope.
        /// </summary>
        private const float Radius = 2.1f;

        private const float Height = 1.7f;
        private const float Sunk = 0.15f;

        /// <summary>Rings up from the ground and segments round: enough for its glow to shade smoothly.</summary>
        private const int Rings = 10;

        private const int Segments = 32;

        /// <summary>
        /// How much it glows facing the camera, more at its outline, and more again where it meets the ground.
        /// </summary>
        private const float Clear = 0.05f;

        private const float Outline = 0.9f;
        private const float Ground = 0.5f;

        /// <summary>
        /// How many bands ripple up it at once, how many rise a second, and how much they brighten it.
        /// </summary>
        private const float Bands = 3f;

        private const float BandsPerSecond = 0.6f;
        private const float BandDepth = 0.3f;

        /// <summary>How long it takes to swell into place, and to burst and fade, in seconds.</summary>
        private const float RiseSeconds = 0.2f;

        private const float BurstSeconds = 0.25f;

        private static readonly Color32 Colour = new Color32(77, 217, 255, 255);

        private Mesh _mesh;
        private Vector3[] _vertices;
        private Vector3[] _normals;
        private Color32[] _colours;
        private bool _up;
        private float _since;

        /// <summary>Whether the Shield is up: setting it raises or bursts the bubble.</summary>
        public bool Up
        {
            get => _up;
            set
            {
                if (value == _up)
                {
                    return;
                }

                _up = value;
                _since = 0f;
                if (value)
                {
                    gameObject.SetActive(true);
                }
            }
        }

        /// <summary>Adds a hidden bubble round <paramref name="car"/> (the physics sphere's centre).</summary>
        public static ShieldBubble Build(Transform car)
        {
            var shield = new GameObject("Shield");
            shield.transform.SetParent(car, false);
            shield.transform.localPosition = new Vector3(0f, -CarController.SphereRadius, 0f);
            var bubble = shield.AddComponent<ShieldBubble>();
            bubble._mesh = Dome(out bubble._vertices, out bubble._normals);
            bubble._colours = new Color32[bubble._vertices.Length];
            shield.AddComponent<MeshFilter>().sharedMesh = bubble._mesh;
            var renderer = shield.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Surfaces.Shield();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            shield.SetActive(false);
            return bubble;
        }

        private void LateUpdate()
        {
            _since += Time.deltaTime;
            float strength;
            float scale;
            if (_up)
            {
                float rise = Mathf.Clamp01(_since / RiseSeconds);
                strength = 1f - (1f - rise) * (1f - rise) * (1f - rise);
                scale = Mathf.Lerp(0.4f, 1f, strength);
            }
            else
            {
                float burst = Mathf.Clamp01(_since / BurstSeconds);
                if (burst >= 1f)
                {
                    gameObject.SetActive(false);
                    return;
                }

                strength = 1f - burst;
                scale = 1f + 0.3f * burst;
            }

            transform.localScale = new Vector3(scale, scale, scale);
            Shade(strength);
        }

        private void OnDestroy() => Destroy(_mesh);

        /// <summary>
        /// Lights each vertex by how far it faces away from the camera: the bubble's front and back both add their
        /// glow, so how it faces matters, not which way.
        /// </summary>
        private void Shade(float strength)
        {
            var camera = Camera.main;
            var eye = camera != null ? transform.InverseTransformPoint(camera.transform.position) : Vector3.up * 100f;
            float rising = BandsPerSecond * Time.time;
            for (int i = 0; i < _vertices.Length; i++)
            {
                var vertex = _vertices[i];
                float facing = Mathf.Abs(Vector3.Dot(_normals[i], (eye - vertex).normalized));
                float up = Mathf.Clamp01(vertex.y / Height);
                float band = 0.5f + 0.5f * Mathf.Sin(2f * Mathf.PI * (Bands * up - rising));
                float glow = Clear + Outline * Mathf.Pow(1f - facing, 3f) + Ground * Mathf.Pow(1f - up, 6f);
                glow *= strength * (1f - BandDepth + BandDepth * band);
                _colours[i] = new Color32(Colour.r, Colour.g, Colour.b, (byte)(255f * Mathf.Clamp01(glow)));
            }

            _mesh.colors32 = _colours;
        }

        /// <summary>
        /// The bubble: the top of a squashed sphere, <see cref="Radius"/> across and <see cref="Height"/> high, sunk
        /// <see cref="Sunk"/> into the ground, with each vertex's outward normal.
        /// </summary>
        private static Mesh Dome(out Vector3[] vertices, out Vector3[] normals)
        {
            vertices = new Vector3[(Rings + 1) * (Segments + 1)];
            normals = new Vector3[vertices.Length];
            float lowest = -Mathf.Asin(Sunk);
            for (int ring = 0; ring <= Rings; ring++)
            {
                float latitude = Mathf.Lerp(lowest, 0.5f * Mathf.PI, (float)ring / Rings);
                float across = Mathf.Cos(latitude);
                float up = Mathf.Sin(latitude);
                for (int segment = 0; segment <= Segments; segment++)
                {
                    float round = 2f * Mathf.PI * segment / Segments;
                    int i = ring * (Segments + 1) + segment;
                    var direction = new Vector3(across * Mathf.Sin(round), up, across * Mathf.Cos(round));
                    vertices[i] = new Vector3(Radius * direction.x, Height * direction.y, Radius * direction.z);
                    var outward = new Vector3(direction.x / Radius, direction.y / Height, direction.z / Radius);
                    normals[i] = outward.normalized;
                }
            }

            var triangles = new int[Rings * Segments * 6];
            int t = 0;
            for (int ring = 0; ring < Rings; ring++)
            {
                for (int segment = 0; segment < Segments; segment++)
                {
                    int below = ring * (Segments + 1) + segment;
                    int above = below + Segments + 1;
                    triangles[t++] = below;
                    triangles[t++] = above;
                    triangles[t++] = below + 1;
                    triangles[t++] = below + 1;
                    triangles[t++] = above;
                    triangles[t++] = above + 1;
                }
            }

            var mesh = new Mesh { name = "Shield bubble", vertices = vertices, normals = normals };
            mesh.triangles = triangles;
            mesh.colors32 = new Color32[vertices.Length];
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
