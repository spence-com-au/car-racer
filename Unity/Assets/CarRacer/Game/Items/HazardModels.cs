using CarRacer.Core.Items;
using CarRacer.Game.Arenas;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarRacer.Game.Items
{
    /// <summary>
    /// What an oil slick and Nails look like on the track (design doc §8): a puddle of oil, near black and glinting
    /// with a rainbow sheen, and a scatter of steel nails, each laid on the ground under where it was dropped and
    /// tilted with it. Each one's shape comes from its effect id, so every phone draws the same.
    /// </summary>
    public static class HazardModels
    {
        /// <summary>How far above the ground each lies, so the ground doesn't show through it.</summary>
        private const float Lift = 0.02f;

        /// <summary>How far out <see cref="Surfaces.Oil"/>'s puddle reaches, as a share of half its texture.</summary>
        private const float PuddleReach = 0.75f;

        /// <summary>A few scatters of nails to choose from, as each is a mesh of its own.</summary>
        private const int Scatters = 4;

        private const int NailCount = 24;
        private const float NailLength = 0.4f;
        private const float ShankWidth = 0.045f;
        private const float HeadWidth = 0.13f;
        private const float HeadThickness = 0.025f;

        /// <summary>Bright steel, so the nails glint against the dark road.</summary>
        private static readonly Color Steel = new Color(0.82f, 0.84f, 0.88f);

        private static readonly Mesh[] NailScatters = new Mesh[Scatters];
        private static Mesh _square;

        /// <summary>A puddle about as big as the patch that catches a car, stretched and turned its own way.</summary>
        public static Transform OilSlick(Transform parent, Hazard hazard)
        {
            var shape = new System.Random(hazard.EffectId);
            var slick = OnGround($"Oil slick {hazard.EffectId}", parent, hazard, shape);
            float across = 2f * ItemEffects.OilRadius / PuddleReach;
            float stretch = 0.85f + 0.3f * (float)shape.NextDouble();
            slick.localScale = new Vector3(across * stretch, 1f, across / stretch);
            slick.gameObject.AddComponent<MeshFilter>().sharedMesh = Square();

            // Two passes over the one square, as a renderer with more materials than its mesh has parts draws the
            // last part again with each: the oil darkens the road, then its sheen adds over it.
            var renderer = slick.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = new[] { Surfaces.Oil(), Surfaces.OilSheen() };
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return slick;
        }

        /// <summary>Nails strewn over the patch that catches a car.</summary>
        public static Transform Nails(Transform parent, Hazard hazard)
        {
            var turn = new System.Random(hazard.EffectId);
            var patch = OnGround($"Nails {hazard.EffectId}", parent, hazard, turn);
            patch.gameObject.AddComponent<MeshFilter>().sharedMesh = NailScatter(hazard.EffectId % Scatters);
            var renderer = patch.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = SimpleMaterials.Get(Steel);
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return patch;
        }

        /// <summary>
        /// A new object called <paramref name="name"/> on the ground under <paramref name="hazard"/>, which floats at a
        /// car's height, tilted with the ground and turned a random way about its upright.
        /// </summary>
        private static Transform OnGround(string name, Transform parent, Hazard hazard, System.Random random)
        {
            ItemParticles.FindGround(hazard.Position.ToUnity(), out var ground, out var normal);
            var placed = new GameObject(name).transform;
            placed.SetParent(parent, false);
            var yaw = Quaternion.Euler(0f, 360f * (float)random.NextDouble(), 0f);
            placed.SetPositionAndRotation(ground + normal * Lift, Quaternion.FromToRotation(Vector3.up, normal) * yaw);
            return placed;
        }

        /// <summary>A square a metre across, flat and facing up, mapped once with its texture.</summary>
        private static Mesh Square()
        {
            if (_square == null)
            {
                _square = new Mesh
                {
                    name = "Square",
                    vertices = new[]
                    {
                        new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f),
                        new Vector3(0.5f, 0f, 0.5f), new Vector3(-0.5f, 0f, 0.5f),
                    },
                    uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) },
                    colors = new[] { Color.white, Color.white, Color.white, Color.white },
                    normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up },
                    triangles = new[] { 0, 2, 1, 0, 3, 2 },
                };
            }

            return _square;
        }

        /// <summary>
        /// Scatter number <paramref name="scatter"/>: nails lying every which way over a disc as wide as the patch, one
        /// mesh for them all. Each rests on its point and the rim of its head, so it slopes up from point to head; a
        /// few are propped up higher on the others.
        /// </summary>
        private static Mesh NailScatter(int scatter)
        {
            if (NailScatters[scatter] != null)
            {
                return NailScatters[scatter];
            }

            var cylinder = Cylinder();
            var random = new System.Random(scatter);
            var parts = new CombineInstance[2 * NailCount];
            float resting = Mathf.Asin((HeadWidth - ShankWidth) / 2f / NailLength) * Mathf.Rad2Deg;
            for (int i = 0; i < NailCount; i++)
            {
                float angle = 2f * Mathf.PI * (float)random.NextDouble();
                float distance = ItemEffects.OilRadius * Mathf.Sqrt((float)random.NextDouble());
                var point = new Vector3(Mathf.Sin(angle) * distance, ShankWidth / 2f, Mathf.Cos(angle) * distance);

                float propped = random.NextDouble() < 0.25 ? 20f * (float)random.NextDouble() : 0f;
                var lie = Quaternion.Euler(-(resting + propped), 360f * (float)random.NextDouble(), 0f);
                var along = lie * Vector3.forward;

                // A Unity cylinder stands 2 m tall along its upright and 1 m across.
                var upright = lie * Quaternion.Euler(90f, 0f, 0f);
                var shank = new Vector3(ShankWidth, NailLength / 2f, ShankWidth);
                var head = new Vector3(HeadWidth, HeadThickness / 2f, HeadWidth);
                parts[2 * i] = Part(cylinder, point + along * (NailLength / 2f), upright, shank);
                parts[2 * i + 1] = Part(cylinder, point + along * NailLength, upright, head);
            }

            var mesh = new Mesh { name = $"Nails {scatter}" };
            mesh.CombineMeshes(parts, mergeSubMeshes: true, useMatrices: true);
            NailScatters[scatter] = mesh;
            return mesh;
        }

        private static CombineInstance Part(Mesh mesh, Vector3 position, Quaternion rotation, Vector3 scale) =>
            new CombineInstance { mesh = mesh, transform = Matrix4x4.TRS(position, rotation, scale) };

        private static Mesh Cylinder()
        {
            var probe = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            var mesh = probe.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(probe);
            return mesh;
        }
    }
}
