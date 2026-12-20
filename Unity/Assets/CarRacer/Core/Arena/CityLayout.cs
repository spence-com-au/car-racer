using System.Collections.Generic;
using CarRacer.Core.Numerics;

namespace CarRacer.Core.Arena
{
    /// <summary>A rectangle on the ground, square to the world's axes.</summary>
    public readonly struct GroundRect
    {
        public readonly float MinX;
        public readonly float MaxX;
        public readonly float MinZ;
        public readonly float MaxZ;

        public GroundRect(float minX, float maxX, float minZ, float maxZ)
        {
            MinX = minX;
            MaxX = maxX;
            MinZ = minZ;
            MaxZ = maxZ;
        }

        /// <summary>Along X.</summary>
        public float Width => MaxX - MinX;

        /// <summary>Along Z.</summary>
        public float Depth => MaxZ - MinZ;

        public Vec3 Middle => new Vec3((MinX + MaxX) / 2f, 0f, (MinZ + MaxZ) / 2f);

        public bool Contains(Vec3 point) => point.X >= MinX && point.X <= MaxX && point.Z >= MinZ && point.Z <= MaxZ;

        /// <summary>Whether this and <paramref name="other"/> share more than an edge.</summary>
        public bool Overlaps(GroundRect other) => MinX < other.MaxX && other.MinX < MaxX && MinZ < other.MaxZ && other.MinZ < MaxZ;

        /// <summary>This rectangle moved along X and Z by <paramref name="offset"/>'s.</summary>
        public GroundRect Moved(Vec3 offset) => new GroundRect(MinX + offset.X, MaxX + offset.X, MinZ + offset.Z, MaxZ + offset.Z);

        /// <summary>This rectangle with <paramref name="by"/> taken off every side, or added to it if negative.</summary>
        public GroundRect Inset(float by) => new GroundRect(MinX + by, MaxX - by, MinZ + by, MaxZ - by);

        public override string ToString() => $"x {MinX:0.##}..{MaxX:0.##}, z {MinZ:0.##}..{MaxZ:0.##}";
    }

    /// <summary>A stretch of street, alley or plaza between two of <see cref="CityLayout.Nodes"/>, driven either way.</summary>
    public readonly struct CityRoad
    {
        public readonly int From;
        public readonly int To;

        /// <summary>How wide it is clear to drive along its whole length.</summary>
        public readonly float Width;

        public CityRoad(int from, int to, float width)
        {
            From = from;
            To = to;
            Width = width;
        }
    }

    /// <summary>
    /// Tag's city (design doc §7.0), generated rather than placed by hand (§13): a grid of 3×3 blocks with streets
    /// between and round them, the middle block a plaza with a fountain. An alley runs through each block either side
    /// of it, on the fountain's line. A pavement, kerbed and flush with the street, rings every block, and buildings
    /// stand on the rest of it; the plaza is paved all over. A fence keeps cars to the outer street, and a row of
    /// building fronts lines it from outside. Columns run west to east along X and rows south to north along Z, both
    /// from 0.
    /// </summary>
    public static class CityLayout
    {
        /// <summary>The fountain's spot in the middle of the city, south of the track scene.</summary>
        public static readonly Vec3 Centre = new Vec3(350f, 0f, -380f);

        public const int BlocksAcross = 3;
        public const int StreetsAcross = BlocksAcross + 1;
        public const float BlockSize = 30f;
        public const float StreetWidth = 14f;
        public const float AlleyWidth = 6f;
        public const float FountainRadius = 4f;

        /// <summary>The pavement round each block, its kerb included.</summary>
        public const float PavementWidth = 3f;

        /// <summary>The kerb along a pavement's street side.</summary>
        public const float KerbWidth = 0.4f;

        /// <summary>The depth of the row of building fronts outside the outer street's pavement.</summary>
        public const float FrontsDepth = 12f;

        /// <summary>From one street's centre line to the next.</summary>
        public const float StreetPitch = BlockSize + StreetWidth;

        /// <summary>The fence's distance from the centre along X and Z: the outer street's outside edge.</summary>
        public const float FenceReach = (BlocksAcross * BlockSize + StreetsAcross * StreetWidth) / 2f;

        /// <summary>How far the city's ground reaches from the centre along X and Z, a little past the fronts.</summary>
        public const float GroundReach = FenceReach + PavementWidth + FrontsDepth + 2f;

        /// <summary>The plaza's column and row.</summary>
        public const int PlazaBlock = BlocksAcross / 2;

        /// <summary>How wide a way past the fountain, across a corner of the plaza, is clear to drive.</summary>
        public const float PlazaPathWidth = 10f;

        /// <summary>It starts this far south of the fountain's middle, facing the street.</summary>
        public const float ItStartDistance = FountainRadius + 5f;

        /// <summary>Where buildings stand: every block but the plaza, inside its pavement and either side of any alley.</summary>
        public static readonly IReadOnlyList<GroundRect> Buildings = BuildingFootprints();

        /// <summary>The row of building fronts outside the outer street's pavement, as one strip along each side.</summary>
        public static readonly IReadOnlyList<GroundRect> Fronts = FrontStrips();

        /// <summary>
        /// The map bots drive by: a node at every <see cref="Junction"/>, at the middle of each street beside the plaza
        /// and where each alley meets a street; and the <see cref="Roads"/> between them: the streets, the alleys and a
        /// way across each of the plaza's corners, round the fountain.
        /// </summary>
        public static readonly IReadOnlyList<Vec3> Nodes;

        public static readonly IReadOnlyList<CityRoad> Roads;

        /// <summary>The junctions round the city's edge in clockwise order from the south-west corner.</summary>
        public static readonly IReadOnlyList<int> EdgeJunctions = EdgeRing();

        static CityLayout()
        {
            var nodes = new List<Vec3>();
            for (int row = 0; row < StreetsAcross; row++)
            {
                for (int column = 0; column < StreetsAcross; column++)
                {
                    nodes.Add(At(StreetLine(column), StreetLine(row)));
                }
            }

            // The middle of each street along Z beside the middle row of blocks: where an alley meets it, or the
            // middle of a side of the plaza; and the middles of the plaza's other two sides.
            var middles = new int[StreetsAcross];
            for (int column = 0; column < StreetsAcross; column++)
            {
                middles[column] = nodes.Count;
                nodes.Add(At(StreetLine(column), 0f));
            }

            int plazaSouth = nodes.Count;
            nodes.Add(At(0f, StreetLine(PlazaBlock)));
            int plazaNorth = nodes.Count;
            nodes.Add(At(0f, StreetLine(PlazaBlock + 1)));

            var roads = new List<CityRoad>();
            for (int row = 0; row < StreetsAcross; row++)
            {
                for (int column = 0; column < BlocksAcross; column++)
                {
                    int via = -1;
                    if (column == PlazaBlock)
                    {
                        via = row == PlazaBlock ? plazaSouth : row == PlazaBlock + 1 ? plazaNorth : -1;
                    }

                    AddStreet(roads, Junction(column, row), Junction(column + 1, row), via);
                }
            }

            for (int column = 0; column < StreetsAcross; column++)
            {
                for (int row = 0; row < BlocksAcross; row++)
                {
                    AddStreet(roads, Junction(column, row), Junction(column, row + 1), row == PlazaBlock ? middles[column] : -1);
                }
            }

            for (int column = 0; column < BlocksAcross; column++)
            {
                if (HasAlley(column, PlazaBlock))
                {
                    roads.Add(new CityRoad(middles[column], middles[column + 1], AlleyWidth));
                }
            }

            int plazaWest = middles[PlazaBlock];
            int plazaEast = middles[PlazaBlock + 1];
            roads.Add(new CityRoad(plazaWest, plazaSouth, PlazaPathWidth));
            roads.Add(new CityRoad(plazaSouth, plazaEast, PlazaPathWidth));
            roads.Add(new CityRoad(plazaEast, plazaNorth, PlazaPathWidth));
            roads.Add(new CityRoad(plazaNorth, plazaWest, PlazaPathWidth));

            Nodes = nodes;
            Roads = roads;
        }

        /// <summary>The fenced square cars drive in.</summary>
        public static GroundRect Fenced => new GroundRect(-FenceReach, FenceReach, -FenceReach, FenceReach).Moved(Centre);

        /// <summary>
        /// The centre line of street <paramref name="index"/>, from 0 to <see cref="StreetsAcross"/> - 1 west to east
        /// (along Z) or south to north (along X), as an offset from <see cref="Centre"/>.
        /// </summary>
        public static float StreetLine(int index) => (index - BlocksAcross / 2f) * StreetPitch;

        /// <summary>The node of the junction of street <paramref name="column"/> along Z and street <paramref name="row"/> along X.</summary>
        public static int Junction(int column, int row) => row * StreetsAcross + column;

        /// <summary>A block from kerb to kerb.</summary>
        public static GroundRect Block(int column, int row) => new GroundRect(
            StreetLine(column) + StreetWidth / 2f,
            StreetLine(column + 1) - StreetWidth / 2f,
            StreetLine(row) + StreetWidth / 2f,
            StreetLine(row + 1) - StreetWidth / 2f).Moved(Centre);

        public static bool IsPlaza(int column, int row) => column == PlazaBlock && row == PlazaBlock;

        /// <summary>Whether an alley runs west to east through the block, on the fountain's line: either side of the plaza.</summary>
        public static bool HasAlley(int column, int row) => row == PlazaBlock && column != PlazaBlock;

        /// <summary>The alley through the block in <paramref name="column"/> of the middle row, from street to street.</summary>
        public static GroundRect Alley(int column)
        {
            var block = Block(column, PlazaBlock);
            return new GroundRect(block.MinX, block.MaxX, Centre.Z - AlleyWidth / 2f, Centre.Z + AlleyWidth / 2f);
        }

        /// <summary>Whether a car can be at <paramref name="point"/>: inside the fence, clear of the buildings and the fountain.</summary>
        public static bool IsOpen(Vec3 point)
        {
            if (!Fenced.Contains(point) || Vec3.WithinFlat(point, Centre, FountainRadius))
            {
                return false;
            }

            foreach (var building in Buildings)
            {
                if (building.Contains(point))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// The starting spot of the car on grid slot <paramref name="slot"/>. Slot 0 is It's, as It starts on pole: in
        /// the plaza south of the fountain, facing the street. The runners start at <see cref="EdgeJunctions"/>, the
        /// corners first and then spread round between them, each facing clockwise along the outer street.
        /// </summary>
        public static ArenaSlot StartSlot(int slot)
        {
            if (slot <= 0)
            {
                return new ArenaSlot { Position = Centre - Vec3.Forward * ItStartDistance, Forward = -Vec3.Forward };
            }

            int side = StreetsAcross - 1;
            int runner = (slot - 1) % EdgeJunctions.Count;
            int[] corners = { 0, 2 * side, side, 3 * side };
            int index = (corners[runner % 4] + runner / 4) % EdgeJunctions.Count;
            var here = Nodes[EdgeJunctions[index]];
            var next = Nodes[EdgeJunctions[(index + 1) % EdgeJunctions.Count]];
            return new ArenaSlot { Position = here, Forward = (next - here).Normalized };
        }

        private static Vec3 At(float x, float z) => Centre + new Vec3(x, 0f, z);

        /// <summary>A street from node <paramref name="from"/> to <paramref name="to"/>, through node <paramref name="via"/> if it is one.</summary>
        private static void AddStreet(List<CityRoad> roads, int from, int to, int via)
        {
            if (via < 0)
            {
                roads.Add(new CityRoad(from, to, StreetWidth));
                return;
            }

            roads.Add(new CityRoad(from, via, StreetWidth));
            roads.Add(new CityRoad(via, to, StreetWidth));
        }

        private static List<GroundRect> BuildingFootprints()
        {
            var footprints = new List<GroundRect>();
            for (int row = 0; row < BlocksAcross; row++)
            {
                for (int column = 0; column < BlocksAcross; column++)
                {
                    if (IsPlaza(column, row))
                    {
                        continue;
                    }

                    var lot = Block(column, row).Inset(PavementWidth);
                    if (!HasAlley(column, row))
                    {
                        footprints.Add(lot);
                        continue;
                    }

                    var alley = Alley(column);
                    footprints.Add(new GroundRect(lot.MinX, lot.MaxX, lot.MinZ, alley.MinZ));
                    footprints.Add(new GroundRect(lot.MinX, lot.MaxX, alley.MaxZ, lot.MaxZ));
                }
            }

            return footprints;
        }

        private static List<GroundRect> FrontStrips()
        {
            float inner = FenceReach + PavementWidth;
            float outer = inner + FrontsDepth;
            return new List<GroundRect>
            {
                new GroundRect(-outer, outer, -outer, -inner).Moved(Centre),
                new GroundRect(-outer, outer, inner, outer).Moved(Centre),
                new GroundRect(-outer, -inner, -inner, inner).Moved(Centre),
                new GroundRect(inner, outer, -inner, inner).Moved(Centre),
            };
        }

        private static List<int> EdgeRing()
        {
            int last = StreetsAcross - 1;
            var ring = new List<int>();
            for (int row = 0; row < last; row++)
            {
                ring.Add(Junction(0, row));
            }

            for (int column = 0; column < last; column++)
            {
                ring.Add(Junction(column, last));
            }

            for (int row = last; row > 0; row--)
            {
                ring.Add(Junction(last, row));
            }

            for (int column = last; column > 0; column--)
            {
                ring.Add(Junction(column, 0));
            }

            return ring;
        }
    }
}
