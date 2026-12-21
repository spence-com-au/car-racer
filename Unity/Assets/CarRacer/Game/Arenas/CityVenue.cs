using System.Collections.Generic;
using System.Linq;
using CarRacer.Core.Arena;
using CarRacer.Core.Art;
using CarRacer.Core.Numerics;
using CarRacer.Core.Track;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRacer.Game.Arenas
{
    /// <summary>
    /// One of Tag's cities (design doc §7.0), built from code beside the arenas: its flat ground
    /// (<see cref="CityMeshBuilder"/>), a barrier round the outer street as round a track, the plazas' fountains and
    /// Kenney City Kit buildings (<see cref="CityScenery"/>) baked a block, or a stretch of fronts, to a mesh. Cars
    /// collide with the ground, the barrier, the fountains and each building on a block as the box round it, so a car
    /// can squeeze through a gap between two; the fronts beyond the barrier are out of reach. Its streets, paving and
    /// buildings take the tints of its <see cref="CityLook"/>. It is drawn only while <see cref="Show"/> says so; its
    /// colliders stay, as another track's do. Unity doesn't free meshes and materials made in code with their
    /// objects, so it destroys its own.
    /// </summary>
    public sealed class CityVenue : MonoBehaviour
    {
        private const float BarrierHeight = 1.2f;
        private const float BarrierThickness = 0.6f;

        private const float BasinHeight = 0.5f;

        /// <summary>The water stands a little above the basin's stone, inside its rim.</summary>
        private const float WaterDepth = 0.06f;

        private const float RimWidth = 0.4f;

        private static readonly Color KerbColour = new Color(0.72f, 0.72f, 0.7f);
        private static readonly Color PaintColour = new Color(0.92f, 0.92f, 0.9f);
        private static readonly Color StoneColour = new Color(0.78f, 0.75f, 0.7f);
        private static readonly Color WaterColour = new Color(0.25f, 0.52f, 0.78f);
        private static readonly Dictionary<string, Vec3> NoColours = new Dictionary<string, Vec3>();

        private static Dictionary<string, ObjModel> _models;
        private static Texture2D _texture;

        private readonly List<Object> _owned = new List<Object>();
        private CityLayout _layout;
        private Renderer[] _renderers;

        /// <summary>Builds <paramref name="layout"/> under <paramref name="parent"/>, hidden.</summary>
        public static CityVenue Build(Transform parent, CityLayout layout)
        {
            var city = new GameObject($"City {layout.Name}").AddComponent<CityVenue>();
            city._layout = layout;
            city.transform.SetParent(parent, false);
            city.BuildGround();
            city.BuildBarrier();
            city.BuildFountains();
            city.BuildBuildings();
            city._renderers = city.GetComponentsInChildren<Renderer>();
            city.Show(false);
            return city;
        }

        /// <summary>Draws the city, or stops: outside Tag it would only cost frames where a track can see it.</summary>
        public void Show(bool shown)
        {
            foreach (var renderer in _renderers)
            {
                renderer.enabled = shown;
            }
        }

        private void BuildGround()
        {
            var ground = CityMeshBuilder.Build(_layout);
            var asphalt = Own(Surfaces.StreetAsphalt());
            asphalt.color = _layout.Look.Asphalt.ToColour();
            var paving = Own(Surfaces.Paving());
            paving.color = _layout.Look.Paving.ToColour();
            Surface("City streets", ground.Asphalt, asphalt, solid: true);
            Surface("City pavements", ground.Paving, paving, solid: true);
            Surface("City kerbs", ground.Kerbs, SimpleMaterials.Get(KerbColour), solid: true);

            // Painted just above the street, so it has nothing for a car to catch on.
            Surface("City markings", ground.Markings, SimpleMaterials.Get(PaintColour), solid: false);
        }

        /// <summary>
        /// A barrier along the outside edge of the outer street, painted as a track's walls are and colliding
        /// <see cref="RoadMeshBuilder.FenceHeight"/> higher than it stands, so no car is thrown over it.
        /// </summary>
        private void BuildBarrier()
        {
            var fenced = _layout.Fenced;
            var centre = _layout.Centre.ToUnity();
            for (int side = 0; side < 4; side++)
            {
                // The north and south sides run along X, the east and west along Z.
                bool alongX = side % 2 == 0;
                float length = (alongX ? fenced.Width : fenced.Depth) + 2f * BarrierThickness;
                float reach = (alongX ? fenced.Depth : fenced.Width) / 2f;
                var barrier = Own(new Material(Surfaces.Wall(TrackSetting.Earth)));
                barrier.mainTextureScale = new Vector2(length / RoadMeshBuilder.WallTileMetres, 1f);
                var rotation = Quaternion.Euler(0f, 90f * side, 0f);
                var offset = new Vector3(0f, BarrierHeight / 2f, reach + BarrierThickness / 2f);
                var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
                part.name = $"City barrier {side}";
                part.transform.SetParent(transform, false);
                part.transform.SetPositionAndRotation(centre + rotation * offset, rotation);
                part.transform.localScale = new Vector3(length, BarrierHeight, BarrierThickness);
                part.GetComponent<Renderer>().sharedMaterial = barrier;
                var collider = part.GetComponent<BoxCollider>();
                collider.size = new Vector3(1f, 1f + RoadMeshBuilder.FenceHeight / BarrierHeight, 1f);
                collider.center = new Vector3(0f, RoadMeshBuilder.FenceHeight / (2f * BarrierHeight), 0f);
            }
        }

        /// <summary>
        /// Each plaza's fountain: a stone basin brimming with water round a column with a bowl on top. Cars hit it as a
        /// drum <see cref="RoadMeshBuilder.FenceHeight"/> higher than the basin.
        /// </summary>
        private void BuildFountains()
        {
            float radius = CityLayout.FountainRadius;
            var stone = SimpleMaterials.Get(StoneColour);
            var water = SimpleMaterials.Get(WaterColour);
            foreach (var middle in _layout.Fountains)
            {
                var centre = middle.ToUnity();
                Drum("Fountain basin", centre, radius, 0f, BasinHeight, stone);
                Drum("Fountain water", centre, radius - RimWidth, BasinHeight, WaterDepth, water);
                Drum("Fountain column", centre, 0.45f, BasinHeight, 1.8f, stone);
                Drum("Fountain bowl", centre, 1.5f, BasinHeight + 1.4f, 0.3f, stone);

                var wall = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                wall.name = "Fountain wall";
                DestroyImmediate(wall.GetComponent<Collider>());
                DestroyImmediate(wall.GetComponent<Renderer>());
                wall.transform.SetParent(transform, false);
                float height = BasinHeight + RoadMeshBuilder.FenceHeight;
                wall.transform.position = centre + Vector3.up * (height / 2f);
                wall.transform.localScale = new Vector3(2f * radius, height / 2f, 2f * radius);
                wall.AddComponent<MeshCollider>().sharedMesh = wall.GetComponent<MeshFilter>().sharedMesh;
            }
        }

        /// <summary>
        /// The buildings, a mesh to each of <see cref="CityScenery.Chunks"/>, and each on a block solid as the box
        /// round it, if the kit loads.
        /// </summary>
        private void BuildBuildings()
        {
            if (!Load())
            {
                return;
            }

            var material = Own(SimpleMaterials.Textured(_texture));
            material.color = _layout.Look.Buildings.ToColour();
            Vec3 Size(string model) => _models.TryGetValue(model, out var m) ? m.Max - m.Min : Vec3.Zero;
            var chunks = CityScenery.Chunks(_layout, Size);
            for (int i = 0; i < chunks.Count; i++)
            {
                foreach (var (_, data) in SceneryMesh.Build(chunks[i], _models, NoColours))
                {
                    Surface($"City buildings {i}", data, material, solid: false, ShadowCastingMode.On);
                }

                // The fronts, after the blocks' lots, stand beyond the barrier.
                if (i >= _layout.Buildings.Count)
                {
                    continue;
                }

                foreach (var building in chunks[i])
                {
                    var size = Size(building.Model);
                    var footprint = CityScenery.Footprint(building, size);
                    float height = size.Y * building.Scale;
                    var box = new GameObject("City building").AddComponent<BoxCollider>();
                    box.transform.SetParent(transform, false);
                    box.transform.position = footprint.Middle.ToUnity() + Vector3.up * (height / 2f);
                    box.size = new Vector3(footprint.Width, height, footprint.Depth);
                }
            }
        }

        private void Surface(
            string name,
            MeshData data,
            Material material,
            bool solid,
            ShadowCastingMode shadows = ShadowCastingMode.Off)
        {
            var mesh = Own(data.ToUnityMesh(name));
            var part = new GameObject(name);
            part.transform.SetParent(transform, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = shadows;
            if (solid)
            {
                part.AddComponent<MeshCollider>().sharedMesh = mesh;
            }
        }

        /// <summary>
        /// A drawn cylinder, without a collider, standing on <paramref name="bottom"/> above <paramref name="centre"/>.
        /// </summary>
        private void Drum(string name, Vector3 centre, float radius, float bottom, float height, Material material)
        {
            var middle = centre + Vector3.up * (bottom + height / 2f);

            // Unity's cylinder is 2 m tall.
            var scale = new Vector3(2f * radius, height / 2f, 2f * radius);
            SimpleMaterials.Part(PrimitiveType.Cylinder, transform, middle, scale, material).name = name;
        }

        /// <summary>Reads the kit's models and texture from <c>Resources/Models/City</c> once.</summary>
        private static bool Load()
        {
            if (_models != null)
            {
                return _texture != null && _models.Count > 0;
            }

            _models = new Dictionary<string, ObjModel>();
            foreach (string model in CityScenery.Houses.Concat(CityScenery.Towers))
            {
                var obj = Resources.Load<TextAsset>($"Models/{CityScenery.Folder}/{model}.obj");
                if (obj == null)
                {
                    Debug.LogError($"City model '{model}' is missing; leaving it out.");
                    continue;
                }

                _models[model] = ObjModel.Parse(obj.text);
            }

            var image = Resources.Load<TextAsset>($"Models/{CityScenery.Folder}/{CityScenery.Texture}.png");
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                name = "City",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            if (image != null && texture.LoadImage(image.bytes, markNonReadable: true))
            {
                _texture = texture;
            }
            else
            {
                Debug.LogError("The city's texture is missing; leaving the buildings out.");
                Destroy(texture);
            }

            return _texture != null && _models.Count > 0;
        }

        /// <summary>Keeps <paramref name="owned"/> to destroy with the city.</summary>
        private T Own<T>(T owned) where T : Object
        {
            _owned.Add(owned);
            return owned;
        }

        private void OnDestroy()
        {
            foreach (var owned in _owned)
            {
                Destroy(owned);
            }
        }
    }
}
