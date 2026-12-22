namespace GlobalArena.World;

/// <summary>Geological area is a sum of mineralized focus footprints, not a
/// unique union of overlapping deposits. A unit is 10^-12 of the sphere.
/// Extractive grade is independent of tile area.</summary>
public readonly record struct FoundationMineralTilePotential(long AreaPico, int PeakGradeMicro);

public readonly record struct FoundationMineralFocusTileContribution(
    FoundationMineralId Mineral, int FocusOrdinal, int NodeIndex, long AreaPico, int PeakGradeMicro);

/// <summary>V2 candidate numerical projection. A seed-stable, equal-area
/// cap quadrature is assigned to the actual spherical polygon boundaries.
/// The same sample field is projected onto every resolution. Area is
/// conserved exactly in integer units; grazing intersections smaller than
/// the quadrature spacing may not be represented. No world or UI activation.</summary>
public sealed class FoundationPlanetaryMineralTileProjection
{
    public const long PlanetAreaPico = 1_000_000_000_000L;
    public const int SamplesPerFocus = 512;
    public const int ProjectionVersion = 1;
    private const int MineralCount = 12;
    private readonly FoundationMineralTilePotential[] _potential;
    private readonly bool[]? _land;

    public ulong Seed { get; }
    public GoldbergParameters Parameters { get; }
    public int NodeCount { get; }
    public IReadOnlyList<FoundationMineralFocusTileContribution> Contributions { get; }

    private FoundationPlanetaryMineralTileProjection(ulong seed, GoldbergParameters parameters,
        int count, FoundationMineralTilePotential[] potential,
        FoundationMineralFocusTileContribution[] contributions, bool[]? land)
    {
        Seed = seed;
        Parameters = parameters;
        NodeCount = count;
        _potential = potential;
        _land = land;
        Contributions = Array.AsReadOnly(contributions);
    }

    /// <summary>Raw geology for any supported spherical resolution, including
    /// tiny maps. The legacy strategic terrain is not an access authority.</summary>
    public static FoundationPlanetaryMineralTileProjection BuildGeology(
        FoundationPlanetaryMineralField field, WorldGenerationResult world)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(world);
        if (field.Seed != world.Request.Seed.Value)
            throw new ArgumentException("Mineral field and world seed differ.", nameof(field));
        return BuildCore(field, world.StrategicTopology, world.StrategicSphericalGeometry, null);
    }

    /// <summary>Geology plus the canonical fine land mask. All marine and
    /// firm sea ice contributions are retained but inaccessible for mining.</summary>
    public static FoundationPlanetaryMineralTileProjection Build(
        FoundationPlanetaryMineralField field, FoundationFineFirstPhysicalGeography geography,
        PhysicalTacticalIncidenceMap incidence)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(geography);
        ArgumentNullException.ThrowIfNull(incidence);
        if (field.Seed != geography.Seed.Value ||
            geography.FineParameters != incidence.Refinement.FineParameters ||
            geography.CoarseParameters != incidence.Refinement.CoarseParameters ||
            geography.FineElevationRaw.Count != incidence.FineTopology.Cells.Count)
            throw new ArgumentException("Incompatible mineral field, fine geography or incidence.");
        var world = new DeterministicWorldGenerator().Generate(new WorldGenerationRequest(
            geography.Seed, WorldGenerationVersion.Initial, geography.FineParameters));
        if (world.StrategicTopology.Cells.Count != geography.FineElevationRaw.Count)
            throw new InvalidOperationException("Canonical fine mineral geometry differs.");
        return BuildForFineWorld(field, geography, world.StrategicTopology, world.StrategicSphericalGeometry);
    }

    internal static FoundationPlanetaryMineralTileProjection BuildForFineWorld(
        FoundationPlanetaryMineralField field, FoundationFineFirstPhysicalGeography geography,
        StrategicTopology topology, StrategicSphericalGeometry geometry)
    {
        if (field.Seed != geography.Seed.Value || topology.Parameters != geography.FineParameters ||
            topology.Cells.Count != geography.FineElevationRaw.Count || geometry.Cells.Count != topology.Cells.Count)
            throw new ArgumentException("Incompatible canonical fine mineral geometry.");
        bool[] land = Enumerable.Range(0, geography.FineElevationRaw.Count)
            .Select(i => geography.SurfaceAtIndex(i) == FoundationFineSurfaceKind.Land).ToArray();
        return BuildCore(field, topology, geometry, land);
    }

    /// <summary>Project the established field onto the existing SUEF fine
    /// polygons. Only the final integrated surface determines terrestrial
    /// access, including retained lakes. No second world generation.</summary>
    public static FoundationPlanetaryMineralTileProjection BuildForSuef(
        FoundationPlanetaryMineralField field,SuefPreparedWorldGeography geography)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(geography);
        var surface=geography.Surface;
        var world=surface.Source.World;
        if(field.Seed!=world.Seed) throw new ArgumentException("Foreign SUEF mineral seed.",nameof(field));
        var topology=world.PhysicalTopology;
        var geometry=StrategicSphericalGeometryGenerator.Generate(topology);
        bool[] land=topology.Cells.Select(c=>surface.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land).ToArray();
        return BuildCore(field,topology,geometry,land);
    }

    // Same seed-stable horizontal geology, but terrestrial access is
    // determined exclusively by the recomposed final surface. Reuse
    // the already prepared spherical geometry, not another generation.
    public static FoundationPlanetaryMineralTileProjection BuildForRecomposedSuef(
        FoundationPlanetaryMineralField field,SuefPreparedFaultWorld world)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(world);
        if(field.Seed!=world.Donor.PhysicalIdentity.Seed)
            throw new ArgumentException("Foreign recomposed mineral seed.",nameof(field));
        bool[] land=world.Topology.Cells.Select(c=>world.SurfaceAt(c.Id)==FoundationFineSurfaceKind.Land).ToArray();
        return BuildCore(field,world.Topology,world.Geometry,land);
    }

    public FoundationMineralTilePotential GetGeological(int nodeIndex, FoundationMineralId mineral) =>
        _potential[Offset(nodeIndex, mineral)];

    public FoundationMineralTilePotential GetTerrestrial(int nodeIndex, FoundationMineralId mineral)
    {
        int offset = Offset(nodeIndex, mineral);
        if (_land is null) throw new InvalidOperationException("Signed fine access mask required.");
        return _land[nodeIndex] ? _potential[offset] : default;
    }

    private int Offset(int nodeIndex, FoundationMineralId mineral)
    {
        if ((uint)nodeIndex >= (uint)NodeCount)
            throw new ArgumentOutOfRangeException(nameof(nodeIndex));
        int column = (int)mineral - 1;
        if ((uint)column >= MineralCount) throw new ArgumentOutOfRangeException(nameof(mineral));
        return checked(nodeIndex * MineralCount + column);
    }

    private static FoundationPlanetaryMineralTileProjection BuildCore(
        FoundationPlanetaryMineralField field, StrategicTopology topology, StrategicSphericalGeometry geometry, bool[]? land)
    {
        var locator = new PolygonLocator(topology, geometry);
        int count = topology.Cells.Count;
        var potential = new FoundationMineralTilePotential[checked(count * MineralCount)];
        var contributions = new List<FoundationMineralFocusTileContribution>();
        var profiles = FoundationPlanetaryMineralField.Profiles.ToDictionary(p => p.Id);

        foreach (var focus in field.Foci)
        {
            var profile = profiles[focus.Mineral];
            // Retain a deterministic spatial subset of the equal-area
            // quadrature. This is a discretized fill model, not a grade penalty.
            int retained = SamplesPerFocus * profile.SpatialFillPermille / 1000;
            int[] selected = Enumerable.Range(0, SamplesPerFocus)
                .OrderBy(i => Mix(focus.ShapeSeed ^ (ulong)i ^ 0x4C957F2D7351AA11UL))
                .ThenBy(i => i).Take(retained).OrderBy(i => i).ToArray();
            long total = checked((long)focus.EnvelopeAreaMicro * profile.SpatialFillPermille * 1000L);
            long unit = total / retained;
            long remainder = total % retained;
            var direction = Unit(new Vec(focus.X, focus.Y, focus.Z));
            var axis = Math.Abs(direction.Z) < 0.9 ? new Vec(0, 0, 1) : new Vec(1, 0, 0);
            var east = Unit(Cross(axis, direction));
            var north = Cross(direction, east);
            double phase = (Mix(focus.ShapeSeed ^ 0xA6C20FE7B3D14021UL) >> 11) *
                (2.0 * Math.PI / 9007199254740992.0);
            double capFraction = focus.EnvelopeAreaMicro / 1_000_000.0;
            int nearest = locator.Nearest(direction);
            var byTile = new Dictionary<int, FoundationMineralTilePotential>();
            for (int k = 0; k < selected.Length; k++)
            {
                int sample = selected[k];
                // Uniform area rings on a sphere; the golden-angle azimuth
                // avoids polar clustering. No tile ID participates in sampling.
                double u = (sample + 0.5) / SamplesPerFocus;
                double z = 1.0 - 2.0 * capFraction * u;
                double r = Math.Sqrt(1.0 - z * z);
                double phi = phase + sample * 2.39996322972865332;
                var point = Quantize(Add(Scale(direction, z),
                    Add(Scale(east, r * Math.Cos(phi)), Scale(north, r * Math.Sin(phi)))));
                int tile = locator.Locate(point, nearest);
                long area = unit + (k < remainder ? 1L : 0L);
                // Identical radial response for every mineral, evaluated on
                // the geological field rather than averaged across a tile.
                int grade = checked((int)((long)focus.PeakGradeMicro *
                    (4L * SamplesPerFocus - 2L * sample - 1L) / (4L * SamplesPerFocus)));
                var old = byTile.GetValueOrDefault(tile);
                byTile[tile] = new(checked(old.AreaPico + area), Math.Max(old.PeakGradeMicro, grade));
            }
            foreach (var pair in byTile.OrderBy(p => p.Key))
            {
                int offset = checked(pair.Key * MineralCount + (int)focus.Mineral - 1);
                var old = potential[offset];
                var value = pair.Value;
                potential[offset] = new(checked(old.AreaPico + value.AreaPico),
                    Math.Max(old.PeakGradeMicro, value.PeakGradeMicro));
                contributions.Add(new(focus.Mineral, focus.Ordinal, pair.Key, value.AreaPico, value.PeakGradeMicro));
            }
        }
        return new(field.Seed, topology.Parameters, count, potential,
            contributions.ToArray(), land);
    }

    private readonly record struct Vec(double X, double Y, double Z);
    private static Vec ToVec(SphericalPoint3 p) => new(p.X, p.Y, p.Z);
    private static double Dot(Vec a, Vec b) => a.X*b.X + a.Y*b.Y + a.Z*b.Z;
    private static Vec Cross(Vec a, Vec b) => new(a.Y*b.Z-a.Z*b.Y, a.Z*b.X-a.X*b.Z, a.X*b.Y-a.Y*b.X);
    private static Vec Add(Vec a, Vec b) => new(a.X+b.X, a.Y+b.Y, a.Z+b.Z);
    private static Vec Scale(Vec a, double k) => new(a.X*k, a.Y*k, a.Z*k);
    private static Vec Unit(Vec a) => Scale(a, 1.0 / Math.Sqrt(Dot(a,a)));
    private static Vec Quantize(Vec a) => new(Math.Round(a.X, 10), Math.Round(a.Y, 10), Math.Round(a.Z, 10));

    private sealed class PolygonLocator
    {
        private readonly Vec[] _centers;
        private readonly Vec[][] _normals;
        private readonly int[][] _neighbors;
        private const double BoundaryTolerance = 1e-12;

        public PolygonLocator(StrategicTopology topology, StrategicSphericalGeometry geometry)
        {
            _centers = geometry.Cells.Select(c => ToVec(c.Center)).ToArray();
            _neighbors = topology.Cells.Select(c => c.AdjacentCellIds
                .Select(id => checked((int)id.Value - 1)).ToArray()).ToArray();
            _normals = new Vec[_centers.Length][];
            foreach (var cell in geometry.Cells)
            {
                int index = checked((int)cell.CellId.Value - 1);
                var vertices = cell.BoundaryVertexIds.Select(id => ToVec(geometry.GetVertex(id).Position)).ToArray();
                _normals[index] = Enumerable.Range(0, vertices.Length).Select(i =>
                {
                    var normal = Unit(Cross(vertices[i], vertices[(i + 1) % vertices.Length]));
                    return Dot(normal, _centers[index]) >= 0 ? normal : Scale(normal, -1);
                }).ToArray();
            }
        }

        public int Nearest(Vec p)
        {
            int best = 0;
            double value = Dot(p, _centers[0]);
            for (int i = 1; i < _centers.Length; i++)
            {
                double next = Dot(p, _centers[i]);
                if (next > value) { best = i; value = next; }
            }
            return best;
        }

        private bool Contains(int tile, Vec p)
        {
            foreach (var normal in _normals[tile])
                if (Dot(normal, p) < -BoundaryTolerance) return false;
            return true;
        }

        public int Locate(Vec p, int start)
        {
            int at = start;
            // Walk toward the nearest center, then check the actual polygon
            // rather than assuming that the dual is an exact Voronoi tessellation.
            while (true)
            {
                int best = at;
                double value = Dot(p, _centers[at]);
                foreach (int next in _neighbors[at])
                {
                    double d = Dot(p, _centers[next]);
                    if (d > value) { value = d; best = next; }
                }
                if (best == at) break;
                at = best;
            }
            int match = Contains(at, p) ? at : int.MaxValue;
            foreach (int next in _neighbors[at])
                if (next < match && Contains(next, p)) match = next;
            if (match != int.MaxValue) return match;
            // Rare boundary/dual mismatch: deterministic exhaustive check.
            for (int i = 0; i < _centers.Length; i++)
                if (Contains(i, p)) return i;
            throw new InvalidOperationException("Mineral sample not contained by any canonical spherical tile.");
        }
    }

    private static ulong Mix(ulong value)
    {
        unchecked
        {
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
            return value ^ (value >> 31);
        }
    }
}
