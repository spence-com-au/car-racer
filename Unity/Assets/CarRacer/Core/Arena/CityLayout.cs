using System;
using System.Collections.Generic;
using CarRacer.Core.Art;
using CarRacer.Core.Bots;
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

    /// <summary>An alley through a block's middle, from the street on one side to the street on the other.</summary>
    public readonly struct CityAlley
    {
        public readonly int Column;
        public readonly int Row;

        /// <summary>Whether it runs along X, west to east, rather than along Z, south to north.</summary>
        public readonly bool AlongX;

        public CityAlley(int column, int row, bool alongX)
        {
            Column = column;
            Row = row;
            AlongX = alongX;
        }
    }

    /// <summary>
    /// One of Tag's cities (design doc §7.0), generated rather than placed by hand (§13): a grid of blocks with streets
    /// between and round them. Some blocks are plazas with a fountain in the middle, and an alley runs through the
    /// middle of some others, along X or along Z. A pavement, kerbed and flush with the street, rings every block, and
    /// buildings stand on the rest of it; a plaza is paved all over. A fence keeps cars to the outer street, and a row
    /// of building fronts lines it from outside. Columns run west to east along X and rows south to north along Z,
    /// both from 0; the streets are numbered the same way, the first on the west or south side of block 0.
    /// </summary>
    public sealed class CityLayout
    {
        public const float StreetWidth = 14f;
        public const float AlleyWidth = 6f;
        public const float FountainRadius = 4f;

        /// <summary>The pavement round each block, its kerb included.</summary>
        public const float PavementWidth = 3f;

        /// <summary>The kerb along a pavement's street side.</summary>
        public const float KerbWidth = 0.4f;

        /// <summary>The depth of the row of building fronts outside the outer street's pavement.</summary>
        public const float FrontsDepth = 12f;

        /// <summary>How wide a way past a fountain, across a corner of its plaza, is clear to drive.</summary>
        public const float PlazaPathWidth = 10f;

        /// <summary>It starts this far south of the first plaza's fountain, facing the street.</summary>
        public const float ItStartDistance = FountainRadius + 5f;

        private readonly int[,] _alongXMiddles;
        private readonly int[,] _alongZMiddles;

        /// <summary>The order the runners take <see cref="EdgeJunctions"/> in, by their place in it.</summary>
        private readonly List<int> _runnerSpots;

        /// <summary>
        /// A city of <paramref name="columns"/> by <paramref name="rows"/> blocks, each <paramref name="blockWidth"/>
        /// along X and <paramref name="blockDepth"/> along Z, round <paramref name="centre"/>. A block is a plaza or
        /// has an alley through it, not both, and there is at least one plaza for It to start in. About
        /// <paramref name="towerShare"/> of its buildings are towers, and it looks as <paramref name="look"/> says, or
        /// as the tracks' afternoon.
        /// </summary>
        /// <exception cref="ArgumentException">A plaza or alley is off the grid or shares its block.</exception>
        public CityLayout(
            string name,
            Vec3 centre,
            int columns,
            int rows,
            float blockWidth,
            float blockDepth,
            IReadOnlyList<(int Column, int Row)> plazas,
            IReadOnlyList<CityAlley> alleys,
            float towerShare,
            CityLook look = null)
        {
            Name = name;
            Centre = centre;
            Columns = columns;
            Rows = rows;
            BlockWidth = blockWidth;
            BlockDepth = blockDepth;
            Plazas = plazas;
            Alleys = alleys;
            TowerShare = towerShare;
            Look = look ?? CityLook.Afternoon;
            CheckBlocks();
            Fenced = new GroundRect(
                StreetLineX(0) - StreetWidth / 2f,
                StreetLineX(columns) + StreetWidth / 2f,
                StreetLineZ(0) - StreetWidth / 2f,
                StreetLineZ(rows) + StreetWidth / 2f).Moved(centre);

            var fountains = new List<Vec3>();
            foreach (var (column, row) in plazas)
            {
                fountains.Add(Block(column, row).Middle);
            }

            Fountains = fountains;
            Buildings = BuildingFootprints();
            Fronts = FrontStrips();

            var nodes = new List<Vec3>();
            for (int row = 0; row <= rows; row++)
            {
                for (int column = 0; column <= columns; column++)
                {
                    nodes.Add(At(StreetLineX(column), StreetLineZ(row)));
                }
            }

            // A node halfway along each stretch of street that an alley meets or that runs along a plaza: first those
            // along Z, then those along X.
            _alongZMiddles = new int[columns + 1, rows];
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column <= columns; column++)
                {
                    bool met = MeetsStreet(column - 1, row, alongX: true) || MeetsStreet(column, row, alongX: true);
                    _alongZMiddles[column, row] = met ? nodes.Count : -1;
                    if (met)
                    {
                        nodes.Add(At(StreetLineX(column), (StreetLineZ(row) + StreetLineZ(row + 1)) / 2f));
                    }
                }
            }

            _alongXMiddles = new int[columns, rows + 1];
            for (int row = 0; row <= rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    bool met = MeetsStreet(column, row - 1, alongX: false) || MeetsStreet(column, row, alongX: false);
                    _alongXMiddles[column, row] = met ? nodes.Count : -1;
                    if (met)
                    {
                        nodes.Add(At((StreetLineX(column) + StreetLineX(column + 1)) / 2f, StreetLineZ(row)));
                    }
                }
            }

            var roads = new List<CityRoad>();
            for (int row = 0; row <= rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    AddStreet(roads, Junction(column, row), Junction(column + 1, row), _alongXMiddles[column, row]);
                }
            }

            for (int column = 0; column <= columns; column++)
            {
                for (int row = 0; row < rows; row++)
                {
                    AddStreet(roads, Junction(column, row), Junction(column, row + 1), _alongZMiddles[column, row]);
                }
            }

            foreach (var alley in alleys)
            {
                var (from, to) = alley.AlongX
                    ? (_alongZMiddles[alley.Column, alley.Row], _alongZMiddles[alley.Column + 1, alley.Row])
                    : (_alongXMiddles[alley.Column, alley.Row], _alongXMiddles[alley.Column, alley.Row + 1]);
                roads.Add(new CityRoad(from, to, AlleyWidth));
            }

            foreach (var (column, row) in plazas)
            {
                int west = _alongZMiddles[column, row];
                int east = _alongZMiddles[column + 1, row];
                int south = _alongXMiddles[column, row];
                int north = _alongXMiddles[column, row + 1];
                roads.Add(new CityRoad(west, south, PlazaPathWidth));
                roads.Add(new CityRoad(south, east, PlazaPathWidth));
                roads.Add(new CityRoad(east, north, PlazaPathWidth));
                roads.Add(new CityRoad(north, west, PlazaPathWidth));
            }

            Nodes = nodes;
            Roads = roads;
            EdgeJunctions = EdgeRing();
            _runnerSpots = RunnerSpots();
            Routes = new CityRoutes(this);
        }

        /// <summary>What the lobby calls it.</summary>
        public string Name { get; }

        /// <summary>The middle of the city.</summary>
        public Vec3 Centre { get; }

        /// <summary>How many blocks there are along X.</summary>
        public int Columns { get; }

        /// <summary>How many blocks there are along Z.</summary>
        public int Rows { get; }

        /// <summary>A block's size along X, from kerb to kerb.</summary>
        public float BlockWidth { get; }

        /// <summary>A block's size along Z, from kerb to kerb.</summary>
        public float BlockDepth { get; }

        /// <summary>The blocks that are plazas, the first where It starts.</summary>
        public IReadOnlyList<(int Column, int Row)> Plazas { get; }

        public IReadOnlyList<CityAlley> Alleys { get; }

        /// <summary>The share of its buildings that are towers rather than shops and offices.</summary>
        public float TowerShare { get; }

        public CityLook Look { get; }

        /// <summary>Where each plaza's fountain stands, in the same order: in its middle.</summary>
        public IReadOnlyList<Vec3> Fountains { get; }

        /// <summary>The fenced rectangle cars drive in.</summary>
        public GroundRect Fenced { get; }

        /// <summary>How far the city's ground reaches from the centre along X and Z, a little past the fronts.</summary>
        public float GroundReach =>
            Math.Max(Fenced.Width, Fenced.Depth) / 2f + PavementWidth + FrontsDepth + 2f;

        /// <summary>
        /// Where buildings stand: every block but the plazas, inside its pavement and either side of any alley.
        /// </summary>
        public IReadOnlyList<GroundRect> Buildings { get; }

        /// <summary>The row of building fronts outside the outer street's pavement, as one strip along each side.</summary>
        public IReadOnlyList<GroundRect> Fronts { get; }

        /// <summary>
        /// The map bots drive by: a node at every <see cref="Junction"/>, halfway along each stretch of street that an
        /// alley meets or that runs along a plaza; and the <see cref="Roads"/> between them: the streets, the alleys
        /// and a way across each corner of a plaza, round its fountain.
        /// </summary>
        public IReadOnlyList<Vec3> Nodes { get; }

        public IReadOnlyList<CityRoad> Roads { get; }

        /// <summary>The junctions round the city's edge in clockwise order from the south-west corner.</summary>
        public IReadOnlyList<int> EdgeJunctions { get; }

        /// <summary>The shortest ways round the city by road, for its bots.</summary>
        public CityRoutes Routes { get; }

        /// <summary>
        /// The centre line of the street along Z numbered <paramref name="column"/>, as an offset along X from
        /// <see cref="Centre"/>.
        /// </summary>
        public float StreetLineX(int column) => (column - Columns / 2f) * (BlockWidth + StreetWidth);

        /// <summary>
        /// The centre line of the street along X numbered <paramref name="row"/>, as an offset along Z from
        /// <see cref="Centre"/>.
        /// </summary>
        public float StreetLineZ(int row) => (row - Rows / 2f) * (BlockDepth + StreetWidth);

        /// <summary>The node of the junction of street <paramref name="column"/> along Z and street <paramref name="row"/> along X.</summary>
        public int Junction(int column, int row) => row * (Columns + 1) + column;

        /// <summary>A block from kerb to kerb.</summary>
        public GroundRect Block(int column, int row) => new GroundRect(
            StreetLineX(column) + StreetWidth / 2f,
            StreetLineX(column + 1) - StreetWidth / 2f,
            StreetLineZ(row) + StreetWidth / 2f,
            StreetLineZ(row + 1) - StreetWidth / 2f).Moved(Centre);

        public bool IsPlaza(int column, int row)
        {
            foreach (var plaza in Plazas)
            {
                if (plaza.Column == column && plaza.Row == row)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The alley through the block, if it has one.</summary>
        public bool TryGetAlley(int column, int row, out CityAlley alley)
        {
            foreach (var each in Alleys)
            {
                if (each.Column == column && each.Row == row)
                {
                    alley = each;
                    return true;
                }
            }

            alley = default;
            return false;
        }

        /// <summary>
        /// The ground <paramref name="alley"/> takes, through its block's middle from street to street.
        /// </summary>
        public GroundRect Ground(CityAlley alley)
        {
            var block = Block(alley.Column, alley.Row);
            var middle = block.Middle;
            float half = AlleyWidth / 2f;
            return alley.AlongX
                ? new GroundRect(block.MinX, block.MaxX, middle.Z - half, middle.Z + half)
                : new GroundRect(middle.X - half, middle.X + half, block.MinZ, block.MaxZ);
        }

        /// <summary>
        /// Whether <paramref name="point"/> is on the streets, alleys and plazas that bots keep to: inside the fence,
        /// clear of the lots the buildings stand on and the fountains. A car can also squeeze between two buildings
        /// onto a lot.
        /// </summary>
        public bool IsOpen(Vec3 point)
        {
            if (!Fenced.Contains(point))
            {
                return false;
            }

            foreach (var fountain in Fountains)
            {
                if (Vec3.WithinFlat(point, fountain, FountainRadius))
                {
                    return false;
                }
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
        /// the first plaza south of its fountain, facing the street. The runners start at <see cref="EdgeJunctions"/>,
        /// the corners first and then spread round between them, each facing clockwise along the outer street.
        /// </summary>
        public ArenaSlot StartSlot(int slot)
        {
            if (slot <= 0)
            {
                return new ArenaSlot
                {
                    Position = Fountains[0] - Vec3.Forward * ItStartDistance,
                    Forward = -Vec3.Forward,
                };
            }

            int index = _runnerSpots[(slot - 1) % _runnerSpots.Count];
            var here = Nodes[EdgeJunctions[index]];
            var next = Nodes[EdgeJunctions[(index + 1) % EdgeJunctions.Count]];
            return new ArenaSlot { Position = here, Forward = (next - here).Normalized };
        }

        private Vec3 At(float x, float z) => Centre + new Vec3(x, 0f, z);

        private void CheckBlocks()
        {
            if (Plazas.Count == 0)
            {
                throw new ArgumentException($"{Name} has no plaza for It to start in.");
            }

            var taken = new HashSet<(int, int)>();
            var blocks = new List<(int Column, int Row)>(Plazas);
            foreach (var alley in Alleys)
            {
                blocks.Add((alley.Column, alley.Row));
            }

            foreach (var (column, row) in blocks)
            {
                if (column < 0 || column >= Columns || row < 0 || row >= Rows)
                {
                    throw new ArgumentException($"Block ({column}, {row}) is off {Name}'s {Columns}×{Rows} grid.");
                }

                if (!taken.Add((column, row)))
                {
                    throw new ArgumentException($"Block ({column}, {row}) of {Name} is both a plaza and an alley's.");
                }
            }
        }

        /// <summary>
        /// Whether block <paramref name="column"/>, <paramref name="row"/> opens onto the streets either side of it
        /// along <paramref name="alongX"/>: it is a plaza, or an alley runs through it that way. A block off the grid
        /// opens onto none.
        /// </summary>
        private bool MeetsStreet(int column, int row, bool alongX) =>
            IsPlaza(column, row) || (TryGetAlley(column, row, out var alley) && alley.AlongX == alongX);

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

        private List<GroundRect> BuildingFootprints()
        {
            var footprints = new List<GroundRect>();
            for (int row = 0; row < Rows; row++)
            {
                for (int column = 0; column < Columns; column++)
                {
                    if (IsPlaza(column, row))
                    {
                        continue;
                    }

                    var lot = Block(column, row).Inset(PavementWidth);
                    if (!TryGetAlley(column, row, out var alley))
                    {
                        footprints.Add(lot);
                        continue;
                    }

                    var ground = Ground(alley);
                    if (alley.AlongX)
                    {
                        footprints.Add(new GroundRect(lot.MinX, lot.MaxX, lot.MinZ, ground.MinZ));
                        footprints.Add(new GroundRect(lot.MinX, lot.MaxX, ground.MaxZ, lot.MaxZ));
                    }
                    else
                    {
                        footprints.Add(new GroundRect(lot.MinX, ground.MinX, lot.MinZ, lot.MaxZ));
                        footprints.Add(new GroundRect(ground.MaxX, lot.MaxX, lot.MinZ, lot.MaxZ));
                    }
                }
            }

            return footprints;
        }

        private List<GroundRect> FrontStrips()
        {
            var inner = Fenced.Inset(-PavementWidth);
            var outer = inner.Inset(-FrontsDepth);
            return new List<GroundRect>
            {
                new GroundRect(outer.MinX, outer.MaxX, outer.MinZ, inner.MinZ),
                new GroundRect(outer.MinX, outer.MaxX, inner.MaxZ, outer.MaxZ),
                new GroundRect(outer.MinX, inner.MinX, inner.MinZ, inner.MaxZ),
                new GroundRect(inner.MaxX, outer.MaxX, inner.MinZ, inner.MaxZ),
            };
        }

        /// <summary>
        /// The corners round <see cref="EdgeJunctions"/>, the south-west and north-east first, then the junctions one
        /// clockwise of each, two of each and so on until each side is taken.
        /// </summary>
        private List<int> RunnerSpots()
        {
            var corners = new[] { (0, Rows), (Rows + Columns, Rows), (Rows, Columns), (2 * Rows + Columns, Columns) };
            var spots = new List<int>();
            for (int along = 0; spots.Count < EdgeJunctions.Count; along++)
            {
                foreach (var (corner, side) in corners)
                {
                    if (along < side)
                    {
                        spots.Add(corner + along);
                    }
                }
            }

            return spots;
        }

        private List<int> EdgeRing()
        {
            var ring = new List<int>();
            for (int row = 0; row < Rows; row++)
            {
                ring.Add(Junction(0, row));
            }

            for (int column = 0; column < Columns; column++)
            {
                ring.Add(Junction(column, Rows));
            }

            for (int row = Rows; row > 0; row--)
            {
                ring.Add(Junction(Columns, row));
            }

            for (int column = Columns; column > 0; column--)
            {
                ring.Add(Junction(column, 0));
            }

            return ring;
        }
    }
}
