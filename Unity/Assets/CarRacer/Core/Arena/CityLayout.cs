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

        /// <summary>No two nodes are nearer than this, so a bot is never at two at once.</summary>
        public const float NodeSpacing = 10f;

        /// <summary>The room a bot wants either side of a car's width to drive a gap.</summary>
        public const float GapClearance = 0.3f;

        private readonly int[,] _alongXMiddles;
        private readonly int[,] _alongZMiddles;
        private readonly List<int>[,] _alongXStops;
        private readonly List<int>[,] _alongZStops;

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
            Scenery = CityScenery.Chunks(this);
            var solids = new List<GroundRect>[Buildings.Count];
            for (int i = 0; i < solids.Length; i++)
            {
                solids[i] = Scenery[i].ConvertAll(CityScenery.Footprint);
            }

            Solids = solids;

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

            // The nodes along each stretch of street between junctions, its ends first.
            _alongXStops = new List<int>[columns, rows + 1];
            for (int row = 0; row <= rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    _alongXStops[column, row] = Stops(
                        Junction(column, row), Junction(column + 1, row), _alongXMiddles[column, row]);
                }
            }

            _alongZStops = new List<int>[columns + 1, rows];
            for (int column = 0; column <= columns; column++)
            {
                for (int row = 0; row < rows; row++)
                {
                    _alongZStops[column, row] = Stops(
                        Junction(column, row), Junction(column, row + 1), _alongZMiddles[column, row]);
                }
            }

            var roads = new List<CityRoad>();
            AddGaps(nodes, roads);
            foreach (var stops in _alongXStops)
            {
                AddAlong(nodes, roads, stops, StreetWidth);
            }

            foreach (var stops in _alongZStops)
            {
                AddAlong(nodes, roads, stops, StreetWidth);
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

        /// <summary>
        /// The buildings (<see cref="CityScenery.Chunks"/>): a chunk for each of <see cref="Buildings"/>, then the
        /// fronts round the outer street a stretch at a time.
        /// </summary>
        public IReadOnlyList<List<PropPlacement>> Scenery { get; }

        /// <summary>The ground each building on each of <see cref="Buildings"/> stands on, in the same order.</summary>
        public IReadOnlyList<List<GroundRect>> Solids { get; }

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
        /// Whether a car can be at <paramref name="point"/>: inside the fence, clear of the fountains and the
        /// buildings, but not of the gaps between them and the courtyards behind.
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

            for (int i = 0; i < Buildings.Count; i++)
            {
                if (!Buildings[i].Contains(point))
                {
                    continue;
                }

                foreach (var building in Solids[i])
                {
                    if (building.Contains(point))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        /// Whether a car could drive straight from <paramref name="a"/> to <paramref name="b"/>: open ground all the
        /// way, <paramref name="halfWidth"/> either side.
        /// </summary>
        public bool ClearBetween(Vec3 a, Vec3 b, float halfWidth)
        {
            var line = (b - a).Flattened;
            float length = line.Length;
            var side = length < 1e-3f ? Vec3.Zero : Vec3.Cross(Vec3.Up, line / length) * halfWidth;
            int steps = Math.Max(1, (int)MathF.Ceiling(length / 2f));
            for (int i = 0; i <= steps; i++)
            {
                var spot = Vec3.Lerp(a, b, (float)i / steps);
                if (!IsOpen(spot) || !IsOpen(spot - side) || !IsOpen(spot + side))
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

        /// <summary>
        /// The nodes along a street or alley from <paramref name="from"/> to <paramref name="to"/>, through
        /// <paramref name="via"/> if it is one.
        /// </summary>
        private static List<int> Stops(int from, int to, int via) =>
            via < 0 ? new List<int> { from, to } : new List<int> { from, to, via };

        /// <summary>
        /// The roads along a street or alley, <paramref name="width"/> wide, from node to node of
        /// <paramref name="stops"/> in order along it.
        /// </summary>
        private static void AddAlong(List<Vec3> nodes, List<CityRoad> roads, List<int> stops, float width)
        {
            var start = nodes[stops[0]];
            stops.Sort((a, b) => (nodes[a] - start).Flattened.Length.CompareTo((nodes[b] - start).Flattened.Length));
            for (int i = 1; i < stops.Count; i++)
            {
                roads.Add(new CityRoad(stops[i - 1], stops[i], width));
            }
        }

        /// <summary>A new node at <paramref name="point"/>, one of <paramref name="stops"/> if given.</summary>
        private static int AddNode(List<Vec3> nodes, Vec3 point, List<int> stops = null)
        {
            nodes.Add(point);
            stops?.Add(nodes.Count - 1);
            return nodes.Count - 1;
        }

        /// <summary>
        /// A way into each gap between two buildings wide enough for a bot (<see cref="Gaps"/>), from the middle of the
        /// street it opens onto to the buildings' backs: just short of the alley behind, or in the courtyard. It ends
        /// there, the turn out of the gap too tight for a bot, so bots take it only after a car in it, and back out. A
        /// gap that leads into the back of another building, or whose ends would crowd another node, is left off the
        /// map.
        /// </summary>
        private void AddGaps(List<Vec3> nodes, List<CityRoad> roads)
        {
            float halfCar = Physics.Footprint.Car.HalfWidth + GapClearance;
            for (int i = 0; i < Buildings.Count; i++)
            {
                var lot = Buildings[i];
                bool courtyard = Math.Min(lot.Width, lot.Depth) >= 2f * CityScenery.BlockRowDepth;
                foreach (var (front, facing, width) in Gaps(i))
                {
                    var mouth = front + facing * (PavementWidth + StreetWidth / 2f);
                    float behind = courtyard
                        ? CityScenery.BlockRowDepth
                        : Math.Abs(Vec3.Dot(new Vec3(lot.Width, 0f, lot.Depth), facing)) - 1f;
                    var inner = front - facing * behind;
                    if (!ClearBetween(front, inner, halfCar) || !Spaced(nodes, mouth) || !Spaced(nodes, inner))
                    {
                        continue;
                    }

                    int from = AddNode(nodes, mouth, StreetStops(mouth, alongX: Math.Abs(facing.Z) > 0.5f));
                    int to = AddNode(nodes, inner);
                    roads.Add(new CityRoad(from, to, width));
                }
            }
        }

        /// <summary>Whether <paramref name="point"/> is far enough from every node for a node of its own.</summary>
        private static bool Spaced(List<Vec3> nodes, Vec3 point)
        {
            foreach (var node in nodes)
            {
                if (Vec3.WithinFlat(node, point, NodeSpacing))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Each gap a car can squeeze through between neighbours in a row on lot <paramref name="lot"/>: the middle of
        /// its mouth, on the line of the row's fronts, the way the row faces, and how wide it is.
        /// </summary>
        public IEnumerable<(Vec3 Front, Vec3 Facing, float Width)> Gaps(int lot)
        {
            var chunk = Scenery[lot];
            for (int a = 0; a < chunk.Count; a++)
            {
                var facing = CityScenery.Facing(chunk[a]);
                bool alongX = Math.Abs(facing.Z) > 0.5f;
                var fa = Solids[lot][a];
                float aEnd = alongX ? fa.MaxX : fa.MaxZ;
                int next = -1;
                float nextStart = float.MaxValue;
                for (int b = 0; b < chunk.Count; b++)
                {
                    var fb = Solids[lot][b];
                    float bStart = alongX ? fb.MinX : fb.MinZ;
                    bool sameRow = Vec3.Dot(facing, CityScenery.Facing(chunk[b])) > 0.99f;
                    if (sameRow && bStart >= aEnd - 0.01f && bStart < nextStart)
                    {
                        next = b;
                        nextStart = bStart;
                    }
                }

                float width = nextStart - aEnd;
                if (next < 0 || width < 2f * (Physics.Footprint.Car.HalfWidth + GapClearance))
                {
                    continue;
                }

                // The fronts' line: the side of the building the row faces.
                float along = (aEnd + nextStart) / 2f;
                float depth = Math.Abs(Vec3.Dot(new Vec3(fa.Width, 0f, fa.Depth), facing));
                float line = Vec3.Dot(fa.Middle, facing) + depth / 2f;
                var front = alongX
                    ? new Vec3(along, Centre.Y, facing.Z * line)
                    : new Vec3(facing.X * line, Centre.Y, along);
                yield return (front, facing, width);
            }
        }

        /// <summary>The nodes along the stretch of street <paramref name="point"/> is on, along X or along Z.</summary>
        private List<int> StreetStops(Vec3 point, bool alongX)
        {
            float x = (point.X - Centre.X) / (BlockWidth + StreetWidth) + Columns / 2f;
            float z = (point.Z - Centre.Z) / (BlockDepth + StreetWidth) + Rows / 2f;
            return alongX
                ? _alongXStops[(int)MathF.Floor(x), (int)MathF.Round(z)]
                : _alongZStops[(int)MathF.Round(x), (int)MathF.Floor(z)];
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
