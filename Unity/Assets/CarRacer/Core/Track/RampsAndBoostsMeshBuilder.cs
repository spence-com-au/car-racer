using System.Collections.Generic;
using CarRacer.Core.Arena;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Track
{
    /// <summary>
    /// Builds a track's <see cref="RampsAndBoosts"/> meshes, each in the road's frame so it lies flush on a banked or
    /// sloping road: the ramps as one mesh (one draw call and one collider), and the pads as a strip just above the
    /// road with three chevrons on it pointing the way to go, each in one mesh for all the pads.
    /// </summary>
    public static class RampsAndBoostsMeshBuilder
    {
        /// <summary>
        /// How far above the road a pad's strip and its chevrons sit, so neither flickers into the surface below.
        /// </summary>
        public const float StripLift = 0.03f;

        public const float ChevronLift = 0.05f;

        /// <summary>How far a ramp's leading edge is sunk into the road, so nothing catches on it.</summary>
        public const float RampSink = 0.03f;

        private const int Chevrons = 3;

        /// <summary>
        /// A chevron's arms reach this far across the strip, rise this far along it, and are this thick.
        /// </summary>
        private const float ChevronHalfWidth = 1.4f;

        private const float ChevronRise = 1f;
        private const float ChevronThickness = 0.45f;

        /// <summary>
        /// Each ramp a wedge: the slope up to the lip, a back square to the road and two triangular sides; flat-shaded.
        /// </summary>
        public static MeshData Ramps(IEnumerable<RoadSpot> ramps)
        {
            var mesh = new MeshData();
            foreach (var ramp in ramps)
            {
                Vec3 side = ramp.Right * (RampsAndBoosts.RampWidth / 2f);
                Vec3 foot = ramp.Centre - ramp.Up * RampSink;
                Vec3 back = ramp.Centre + ramp.Forward * RampsAndBoosts.RampLength - ramp.Up * RampSink;
                Vec3 lip = RampsAndBoosts.Lip(ramp);
                RampMeshBuilder.AddFace(mesh, foot - side, lip - side, lip + side, foot + side);
                RampMeshBuilder.AddFace(mesh, back - side, back + side, lip + side, lip - side);
                RampMeshBuilder.AddFace(mesh, foot - side, back - side, lip - side);
                RampMeshBuilder.AddFace(mesh, foot + side, lip + side, back + side);
            }

            return mesh;
        }

        public static (MeshData Strip, MeshData Chevrons) Pads(IEnumerable<RoadSpot> pads)
        {
            var strip = new MeshData();
            var chevrons = new MeshData();
            foreach (var pad in pads)
            {
                Vec3 At(float across, float along, float lift) =>
                    pad.Centre + pad.Right * across + pad.Forward * along + pad.Up * lift;

                float halfLength = RampsAndBoosts.PadLength / 2f;
                float halfWidth = RampsAndBoosts.PadWidth / 2f;
                RampMeshBuilder.AddFace(
                    strip,
                    At(-halfWidth, -halfLength, StripLift),
                    At(-halfWidth, halfLength, StripLift),
                    At(halfWidth, halfLength, StripLift),
                    At(halfWidth, -halfLength, StripLift));

                // Evenly spaced along the strip, each arm a parallelogram from the side up to the point in the middle.
                float span = RampsAndBoosts.PadLength - ChevronRise - ChevronThickness;
                for (int i = 0; i < Chevrons; i++)
                {
                    float back = -halfLength + span * (i + 0.5f) / Chevrons;
                    float tip = back + ChevronRise;
                    RampMeshBuilder.AddFace(
                        chevrons,
                        At(-ChevronHalfWidth, back, ChevronLift),
                        At(-ChevronHalfWidth, back + ChevronThickness, ChevronLift),
                        At(0f, tip + ChevronThickness, ChevronLift),
                        At(0f, tip, ChevronLift));
                    RampMeshBuilder.AddFace(
                        chevrons,
                        At(0f, tip, ChevronLift),
                        At(0f, tip + ChevronThickness, ChevronLift),
                        At(ChevronHalfWidth, back + ChevronThickness, ChevronLift),
                        At(ChevronHalfWidth, back, ChevronLift));
                }
            }

            return (strip, chevrons);
        }
    }
}
