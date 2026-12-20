using System.Collections.Generic;
using CarRacer.Game.Audio;
using CarRacer.Game.Platform;
using UnityEngine;

namespace CarRacer.Game.Arenas
{
    /// <summary>
    /// Marks Tag's It on every phone (design doc §7.0): a light bar on its roof flashing red and blue, each light with
    /// a glow round it, dark until It can tag, a red beam of light straight up from it that shows over the buildings,
    /// and a siren. There is one, which moves to whichever car is It, riding on its body so it leans and turns with it.
    /// </summary>
    public sealed class TagBeacon : MonoBehaviour
    {
        /// <summary>How many times a second the light bar goes from red to blue and back.</summary>
        private const float FlashesPerSecond = 2.5f;

        private const float BarLength = 0.9f;
        private const float BarDepth = 0.25f;
        private const float LightHeight = 0.12f;
        private const float FlareSize = 1.6f;

        /// <summary>
        /// The beam's width, and the heights it fades from bright at the roof, through half, to nothing.
        /// </summary>
        private const float BeamWidth = 2.4f;

        private const float BeamMiddle = 18f;
        private const float BeamTop = 70f;

        /// <summary>
        /// The siren's volume, as a share of the sound-effects volume, for this phone's own car and the others.
        /// </summary>
        private const float OwnSirenVolume = 0.25f;

        private const float SirenVolume = 0.6f;

        private static readonly Color Red = new Color(1f, 0.1f, 0.08f);
        private static readonly Color Blue = new Color(0.12f, 0.3f, 1f);
        private static readonly Color Dark = new Color(0.12f, 0.12f, 0.14f);

        private readonly List<Renderer> _bodyParts = new List<Renderer>();
        private readonly List<Mesh> _meshes = new List<Mesh>();
        private Transform _body;
        private Renderer _redLight;
        private Renderer _blueLight;
        private GameObject _redFlare;
        private GameObject _blueFlare;
        private AudioSource _siren;
        private bool _own;

        /// <summary>Whether It can tag yet: the light bar stays dark until it can.</summary>
        public bool Ready { get; set; }

        /// <summary>
        /// Builds the beacon under <paramref name="parent"/>, on nobody's car until <see cref="Follow"/> puts it on
        /// one.
        /// </summary>
        public static TagBeacon Build(Transform parent)
        {
            var root = new GameObject("Tag beacon");
            root.transform.SetParent(parent, false);
            var beacon = root.AddComponent<TagBeacon>();
            var bar = root.transform;
            SimpleMaterials.Part(
                PrimitiveType.Cube,
                bar,
                new Vector3(0f, 0.03f, 0f),
                new Vector3(BarLength, 0.06f, BarDepth),
                SimpleMaterials.Get(Dark));
            var lightSize = new Vector3(BarLength / 2f - 0.04f, LightHeight, BarDepth - 0.04f);
            float lightX = BarLength / 4f;
            float lightY = 0.06f + LightHeight / 2f;
            beacon._redLight = SimpleMaterials
                .Part(PrimitiveType.Cube, bar, new Vector3(-lightX, lightY, 0f), lightSize, SimpleMaterials.Get(Red))
                .GetComponent<Renderer>();
            beacon._blueLight = SimpleMaterials
                .Part(PrimitiveType.Cube, bar, new Vector3(lightX, lightY, 0f), lightSize, SimpleMaterials.Get(Blue))
                .GetComponent<Renderer>();

            beacon._redFlare = beacon.Glow(
                "Red flare",
                new Vector3(-lightX, lightY, 0f),
                Crossed(FlareSize, new[] { -FlareSize / 2f, FlareSize / 2f }, new[] { 0f, 1f }, new[] { Red, Red }));
            beacon._blueFlare = beacon.Glow(
                "Blue flare",
                new Vector3(lightX, lightY, 0f),
                Crossed(FlareSize, new[] { -FlareSize / 2f, FlareSize / 2f }, new[] { 0f, 1f }, new[] { Blue, Blue }));
            var bright = new Color(Red.r, Red.g, Red.b, 0.8f);
            var half = new Color(Red.r, Red.g, Red.b, 0.4f);
            var none = new Color(Red.r, Red.g, Red.b, 0f);
            beacon.Glow(
                "Beam",
                Vector3.zero,
                Crossed(
                    BeamWidth,
                    new[] { 0f, BeamMiddle, BeamTop },
                    new[] { 0.5f, 0.5f, 0.5f },
                    new[] { bright, half, none }));

            foreach (var renderer in root.GetComponentsInChildren<Renderer>())
            {
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }

            beacon._siren = root.AddComponent<AudioSource>();
            beacon._siren.clip = GameAudio.SirenClip();
            beacon._siren.loop = true;
            beacon._siren.playOnAwake = false;
            beacon._siren.rolloffMode = AudioRolloffMode.Linear;
            beacon._siren.minDistance = 10f;
            beacon._siren.maxDistance = 120f;
            beacon._siren.dopplerLevel = 0f;
            root.SetActive(false);
            return beacon;
        }

        /// <summary>
        /// Puts the beacon on <paramref name="body"/>, the body of It's car, or takes it away with null.
        /// <paramref name="own"/>: it is this phone's own car, whose siren plays close rather than from out in the
        /// city.
        /// </summary>
        public void Follow(Transform body, bool own)
        {
            if (body == _body && own == _own && gameObject.activeSelf == (body != null))
            {
                return;
            }

            _body = body;
            _own = own;
            _siren.spatialBlend = own ? 0f : 1f;
            gameObject.SetActive(body != null);
            if (body != null)
            {
                LateUpdate();
                _siren.Play();
            }
        }

        private void LateUpdate()
        {
            if (_body == null)
            {
                gameObject.SetActive(false);
                return;
            }

            // On the roof, however tall the car: the top of its body, which the event may have swapped for another.
            float roof = 0f;
            _body.GetComponentsInChildren(false, _bodyParts);
            foreach (var part in _bodyParts)
            {
                roof = Mathf.Max(roof, part.bounds.max.y - _body.position.y);
            }

            transform.SetPositionAndRotation(_body.position + Vector3.up * roof, _body.rotation);

            // Reduced motion (design doc §6) keeps both lights on rather than flashing them.
            bool flash = Mathf.Repeat(Time.time * FlashesPerSecond, 1f) < 0.5f;
            bool steady = Accessibility.ReducedMotion;
            bool red = Ready && (flash || steady);
            bool blue = Ready && (!flash || steady);
            _redLight.sharedMaterial = SimpleMaterials.Get(red ? Red : Dark);
            _blueLight.sharedMaterial = SimpleMaterials.Get(blue ? Blue : Dark);
            _redFlare.SetActive(red);
            _blueFlare.SetActive(blue);
            _siren.volume = GameAudio.Volume * (_own ? OwnSirenVolume : SirenVolume);
        }

        private void OnDestroy()
        {
            foreach (var mesh in _meshes)
            {
                Destroy(mesh);
            }
        }

        /// <summary>A glowing part, its light added to what is behind it.</summary>
        private GameObject Glow(string name, Vector3 at, Mesh mesh)
        {
            _meshes.Add(mesh);
            var part = new GameObject(name);
            part.transform.SetParent(transform, false);
            part.transform.localPosition = at;
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>().sharedMaterial = Surfaces.Glow();
            return part;
        }

        /// <summary>
        /// Two upright quads crossed at right angles, so they look the same from every side, <paramref name="width"/>
        /// across and in rows at <paramref name="heights"/>, each row its <paramref name="colours"/>' and at
        /// <paramref name="glowV"/> up the glow texture, which is brightest in its middle.
        /// </summary>
        private static Mesh Crossed(float width, float[] heights, float[] glowV, Color[] colours)
        {
            int rows = heights.Length;
            var vertices = new Vector3[4 * rows];
            var uv = new Vector2[vertices.Length];
            var vertexColours = new Color[vertices.Length];
            var triangles = new List<int>();
            for (int quad = 0; quad < 2; quad++)
            {
                var across = quad == 0 ? Vector3.right : Vector3.forward;
                for (int row = 0; row < rows; row++)
                {
                    for (int side = 0; side < 2; side++)
                    {
                        int i = (quad * rows + row) * 2 + side;
                        vertices[i] = across * (side - 0.5f) * width + Vector3.up * heights[row];
                        uv[i] = new Vector2(side, glowV[row]);
                        vertexColours[i] = colours[row];
                    }

                    if (row > 0)
                    {
                        int below = (quad * rows + row - 1) * 2;
                        int above = below + 2;
                        triangles.AddRange(new[] { below, above, below + 1, below + 1, above, above + 1 });
                    }
                }
            }

            var mesh = new Mesh { name = "Tag beacon glow", vertices = vertices, uv = uv, colors = vertexColours };
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
