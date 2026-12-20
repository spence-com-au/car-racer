using System;
using System.Collections.Generic;
using System.Linq;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Art
{
    /// <summary>
    /// The water tracks' lighthouse (design doc §13), modelled in code like <see cref="SpaceModels"/> and coloured the
    /// same way, by its parts' materials from <see cref="Colours"/>: a tapering eight-sided tower in red and white
    /// bands on a rocky islet, with a dark gallery round its glowing lamp room and a red cap. The islet's foot is its
    /// lowest point, which <see cref="SceneryMesh"/> sets at the placement's height, so it is placed under the water.
    /// </summary>
    public static class LakeModels
    {
        public const string Lighthouse = "lighthouse";

        /// <summary>How far the islet reaches from the middle, at its foot.</summary>
        public const float LighthouseRadius = 5f;

        /// <summary>How deep the islet's foot is under the water.</summary>
        public const float IsletDepth = 2f;

        private const string Rock = "lake-rock";
        private const string Red = "lighthouse-red";
        private const string White = "lighthouse-white";
        private const string Iron = "lighthouse-iron";
        private const string Lamp = "lighthouse-lamp";
        private const int Sides = 8;

        public static readonly string[] All = { Lighthouse };

        public static readonly IReadOnlyDictionary<string, Vec3> Colours = new Dictionary<string, Vec3>
        {
            [Rock] = new Vec3(0.42f, 0.39f, 0.36f),
            [Red] = new Vec3(0.8f, 0.15f, 0.12f),
            [White] = new Vec3(0.92f, 0.92f, 0.88f),
            [Iron] = new Vec3(0.15f, 0.16f, 0.18f),
            [Lamp] = new Vec3(1f, 0.9f, 0.5f),
        };

        /// <summary>Builds <paramref name="name"/>, one of <see cref="All"/>; the same every time.</summary>
        public static ObjModel Build(string name)
        {
            if (name != Lighthouse)
            {
                throw new ArgumentException($"No lake model '{name}'.", nameof(name));
            }

            var model = new ObjModel();
            float foot = -IsletDepth;
            Frustum(model, Rock, foot, LighthouseRadius, 1.2f, 3f);
            for (int band = 0; band < 4; band++)
            {
                float bottom = 1f + 3f * band;
                Frustum(model, band % 2 == 0 ? Red : White, bottom, 2.2f - 0.2f * band, bottom + 3f, 2f - 0.2f * band);
            }

            Frustum(model, Iron, 13f, 2f, 13.3f, 2f);
            Frustum(model, Lamp, 13.3f, 1.1f, 15f, 1.1f);
            Frustum(model, Red, 15f, 1.4f, 16.8f, 0f);
            (model.Min, model.Max) = ObjModel.BoundsOf(model.Parts.SelectMany(part => part.Positions));
            return model;
        }

        /// <summary>
        /// An eight-sided, closed frustum standing on the y axis from <paramref name="bottom"/>, its corners
        /// <paramref name="bottomRadius"/> out, to <paramref name="top"/>, <paramref name="topRadius"/> out: a cone if
        /// that is 0.
        /// </summary>
        private static void Frustum(
            ObjModel model, string material, float bottom, float bottomRadius, float top, float topRadius)
        {
            var part = SpaceModels.Part(model, material);
            var inside = new Vec3(0f, (bottom + top) / 2f, 0f);
            var low = new Vec3(0f, bottom, 0f);
            var high = new Vec3(0f, top, 0f);
            for (int i = 0; i < Sides; i++)
            {
                float a = 2f * MathF.PI * i / Sides;
                float b = 2f * MathF.PI * (i + 1) / Sides;
                var outA = new Vec3(MathF.Sin(a), 0f, MathF.Cos(a));
                var outB = new Vec3(MathF.Sin(b), 0f, MathF.Cos(b));
                var lowA = low + outA * bottomRadius;
                var lowB = low + outB * bottomRadius;
                var highA = high + outA * topRadius;
                var highB = high + outB * topRadius;
                SpaceModels.AddTriangle(part, lowA, lowB, highB, inside);
                SpaceModels.AddTriangle(part, lowA, highB, highA, inside);
                SpaceModels.AddTriangle(part, low, lowA, lowB, inside);
                SpaceModels.AddTriangle(part, high, highA, highB, inside);
            }
        }
    }
}
