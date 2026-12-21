using System;
using CarRacer.Core.Track;

namespace CarRacer.Core.Arena
{
    /// <summary>A city's ground, a mesh for each material, from <see cref="CityMeshBuilder"/>.</summary>
    public sealed class CityMesh
    {
        /// <summary>The streets and alleys.</summary>
        public MeshData Asphalt;

        /// <summary>The pavements, the plaza, the ground the buildings stand on and the fronts' row.</summary>
        public MeshData Paving;

        /// <summary>The kerbs along the pavements' street sides.</summary>
        public MeshData Kerbs;

        /// <summary>The white paint on the streets, just above them: a dashed centre line and a zebra crossing at each end.</summary>
        public MeshData Markings;
    }

    /// <summary>
    /// Builds a city's ground (<see cref="CityLayout"/>) for the Unity layer to copy with `ToUnityMesh`. It is all flat
    /// and flush, so a car drives over a kerb and onto a pavement without a bump; the asphalt, paving and kerbs meet
    /// edge to edge without overlapping, from the fence out to past the fronts. Like the grass's, their u and v are
    /// metres along X and Z, and they are cut into cells no bigger than <see cref="GroundMeshBuilder.CellMetres"/>.
    /// </summary>
    public static class CityMeshBuilder
    {
        /// <summary>How far the markings are above the asphalt, so they draw over it.</summary>
        public const float MarkingLift = 0.03f;

        public const float LineWidth = 0.15f;
        public const float DashLength = 3f;
        public const float DashGap = 3f;

        /// <summary>A zebra crossing's depth along the street.</summary>
        public const float CrossingDepth = 3f;

        /// <summary>How far a zebra crossing is back from the junction.</summary>
        public const float CrossingSetback = 1f;

        public const float StripeWidth = 0.6f;
        public const float StripePitch = 1.2f;

        /// <summary>The space left between a zebra crossing's outer stripes and the kerbs.</summary>
        public const float StripeMargin = 1.5f;

        public static CityMesh Build(CityLayout city)
        {
            var mesh = new CityMesh
            {
                Asphalt = new MeshData(),
                Paving = new MeshData(),
                Kerbs = new MeshData(),
                Markings = new MeshData(),
            };
            float ground = city.Centre.Y;
            float paint = ground + MarkingLift;
            var fenced = city.Fenced;
            var centre = city.Centre;
            float half = CityLayout.StreetWidth / 2f;

            // The streets along X run the city's width, through the junctions; those along Z run between them.
            for (int row = 0; row <= city.Rows; row++)
            {
                float alongXAtZ = centre.Z + city.StreetLineZ(row);
                var street = new GroundRect(fenced.MinX, fenced.MaxX, alongXAtZ - half, alongXAtZ + half);
                AddRect(mesh.Asphalt, street, ground);
                for (int column = 0; column < city.Columns; column++)
                {
                    float fromX = centre.X + city.StreetLineX(column) + half;
                    float toX = centre.X + city.StreetLineX(column + 1) - half;
                    AddStreetPaint(mesh.Markings, true, alongXAtZ, fromX, toX, paint);
                }
            }

            for (int column = 0; column <= city.Columns; column++)
            {
                float alongZAtX = centre.X + city.StreetLineX(column);
                for (int row = 0; row < city.Rows; row++)
                {
                    float fromZ = centre.Z + city.StreetLineZ(row) + half;
                    float toZ = centre.Z + city.StreetLineZ(row + 1) - half;
                    AddRect(mesh.Asphalt, new GroundRect(alongZAtX - half, alongZAtX + half, fromZ, toZ), ground);
                    AddStreetPaint(mesh.Markings, false, alongZAtX, fromZ, toZ, paint);
                }
            }

            for (int row = 0; row < city.Rows; row++)
            {
                for (int column = 0; column < city.Columns; column++)
                {
                    var block = city.Block(column, row);
                    GroundRect? alley =
                        city.TryGetAlley(column, row, out var through) ? city.Ground(through) : (GroundRect?)null;
                    if (alley != null)
                    {
                        AddRect(mesh.Asphalt, alley.Value, ground);
                    }

                    AddRing(mesh.Kerbs, block, block.Inset(CityLayout.KerbWidth), ground, alley);
                    AddCut(mesh.Paving, block.Inset(CityLayout.KerbWidth), ground, alley);
                }
            }

            AddRing(mesh.Kerbs, fenced.Inset(-CityLayout.KerbWidth), fenced, ground, null);
            float paved = CityLayout.PavementWidth + CityLayout.FrontsDepth;
            AddRing(mesh.Paving, fenced.Inset(-paved), fenced.Inset(-CityLayout.KerbWidth), ground, null);
            return mesh;
        }

        /// <summary>
        /// A street's paint between the junctions at <paramref name="from"/> and <paramref name="to"/> along it: a zebra
        /// crossing at each end and a dashed line down its middle, on <paramref name="line"/> across it. It runs along X
        /// if <paramref name="alongX"/>, else along Z.
        /// </summary>
        private static void AddStreetPaint(MeshData mesh, bool alongX, float line, float from, float to, float height)
        {
            float span = CityLayout.StreetWidth - 2f * StripeMargin - StripeWidth;
            int stripes = (int)MathF.Floor(span / StripePitch) + 1;
            float first = line - (stripes - 1) * StripePitch / 2f;
            foreach (float start in new[] { from + CrossingSetback, to - CrossingSetback - CrossingDepth })
            {
                for (int i = 0; i < stripes; i++)
                {
                    float middle = first + i * StripePitch;
                    AddPaint(mesh, alongX, start, start + CrossingDepth, middle - StripeWidth / 2f, middle + StripeWidth / 2f, height);
                }
            }

            float dashesFrom = from + CrossingSetback + CrossingDepth + DashGap;
            float dashesTo = to - CrossingSetback - CrossingDepth - DashGap;
            int dashes = (int)MathF.Floor((dashesTo - dashesFrom + DashGap) / (DashLength + DashGap));
            float used = dashes * DashLength + (dashes - 1) * DashGap;
            float dash = (dashesFrom + dashesTo - used) / 2f;
            for (int i = 0; i < dashes; i++, dash += DashLength + DashGap)
            {
                AddPaint(mesh, alongX, dash, dash + DashLength, line - LineWidth / 2f, line + LineWidth / 2f, height);
            }
        }

        private static void AddPaint(MeshData mesh, bool alongX, float alongMin, float alongMax, float acrossMin, float acrossMax, float height) =>
            AddRect(mesh, alongX ? new GroundRect(alongMin, alongMax, acrossMin, acrossMax) : new GroundRect(acrossMin, acrossMax, alongMin, alongMax), height);

        /// <summary>The ring between <paramref name="outer"/> and <paramref name="inner"/>, but where <paramref name="alley"/> crosses it.</summary>
        private static void AddRing(MeshData mesh, GroundRect outer, GroundRect inner, float height, GroundRect? alley)
        {
            AddCut(mesh, new GroundRect(outer.MinX, outer.MaxX, outer.MinZ, inner.MinZ), height, alley);
            AddCut(mesh, new GroundRect(outer.MinX, outer.MaxX, inner.MaxZ, outer.MaxZ), height, alley);
            AddCut(mesh, new GroundRect(outer.MinX, inner.MinX, inner.MinZ, inner.MaxZ), height, alley);
            AddCut(mesh, new GroundRect(inner.MaxX, outer.MaxX, inner.MinZ, inner.MaxZ), height, alley);
        }

        /// <summary>
        /// <paramref name="rect"/> but where <paramref name="alley"/> crosses it from side to side: along X, it takes a
        /// band of Z out of it, and along Z a band of X.
        /// </summary>
        private static void AddCut(MeshData mesh, GroundRect rect, float height, GroundRect? alley)
        {
            if (!(alley is GroundRect band) || !band.Overlaps(rect))
            {
                AddRect(mesh, rect, height);
            }
            else if (band.MinX <= rect.MinX && band.MaxX >= rect.MaxX)
            {
                AddRect(mesh, new GroundRect(rect.MinX, rect.MaxX, rect.MinZ, band.MinZ), height);
                AddRect(mesh, new GroundRect(rect.MinX, rect.MaxX, band.MaxZ, rect.MaxZ), height);
            }
            else
            {
                AddRect(mesh, new GroundRect(rect.MinX, band.MinX, rect.MinZ, rect.MaxZ), height);
                AddRect(mesh, new GroundRect(band.MaxX, rect.MaxX, rect.MinZ, rect.MaxZ), height);
            }
        }

        private static void AddRect(MeshData mesh, GroundRect rect, float height)
        {
            if (rect.Width > 0f && rect.Depth > 0f)
            {
                GroundMeshBuilder.AddGrid(mesh, rect.MinX, rect.MaxX, rect.MinZ, rect.MaxZ, height);
            }
        }
    }
}
