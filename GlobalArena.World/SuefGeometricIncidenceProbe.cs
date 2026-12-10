namespace GlobalArena.World;

/// <summary>
/// LAB-01B read-only geometry probe. Tests positive-area intersection of
/// convex spherical polygons (great-circle sides), not graph-distance ties.
/// No membership, ownership, world state or gameplay policy is materialized.
/// </summary>
public static class SuefGeometricIncidenceProbe
{
    private const double Epsilon = 1e-10;

    public sealed record Observation(
        int Regions, int Tiles, int Exclusive, int Double, int Triple,
        int Uncovered, int Other, int MatchedEdges, int ExpectedEdges,
        int MatchedVertices, int ExpectedVertices,
        int UnexpectedPairs, int UnexpectedTriples, long CandidatePairs);

    private sealed record Polygon(
        SphericalPoint3 Center, SphericalPoint3[] Corners,
        SphericalPoint3[] InwardNormals, double ChordRadius);

    public static Observation Compare(StrategicTopology physical, StrategicTopology regions)
    {
        ArgumentNullException.ThrowIfNull(physical);
        ArgumentNullException.ThrowIfNull(regions);
        if (physical.Cells.Count <= regions.Cells.Count)
            throw new ArgumentException("The physical mesh must be finer than the regional mesh.");

        var fine = Polygons(StrategicSphericalGeometryGenerator.Generate(physical));
        var coarse = Polygons(StrategicSphericalGeometryGenerator.Generate(regions));
        var memberships = new List<ulong>?[fine.Length];
        double maxFineRadius = fine.Max(p => p.ChordRadius);
        long candidatePairs = 0;
        for (int r = 0; r < coarse.Length; r++)
        {
            var region = coarse[r];
            // Conservative spherical cap broad phase. Chord distance obeys
            // the Euclidean triangle inequality. Convex polygons lie in
            // their caps, which have angular radii below a hemisphere.
            double maxDistance = region.ChordRadius + maxFineRadius + Epsilon;
            double maxDistanceSquared = maxDistance * maxDistance;
            for (int t = 0; t < fine.Length; t++)
            {
                var tile = fine[t];
                if (DistanceSquared(region.Center, tile.Center) > maxDistanceSquared)
                    continue;
                candidatePairs++;
                if (!PositiveOverlap(region, tile)) continue;
                (memberships[t] ??= new List<ulong>(3)).Add(regions.Cells[r].Id.Value);
            }
        }

        var expectedPairs = regions.Edges.Select(e =>
        {
            var ids = e.IncidentCellIds.Select(x => x.Value).Order().ToArray();
            return (ids[0], ids[1]);
        }).ToHashSet();
        var expectedTriples = regions.Vertices.Select(v =>
        {
            var ids = v.IncidentCellIds.Select(x => x.Value).Order().ToArray();
            return (ids[0], ids[1], ids[2]);
        }).ToHashSet();
        var pairs = new HashSet<(ulong, ulong)>();
        var triples = new HashSet<(ulong, ulong, ulong)>();
        int exclusive = 0, twice = 0, thrice = 0, uncovered = 0, other = 0;
        foreach (var ids in memberships)
        {
            if (ids is null) { uncovered++; continue; }
            switch (ids.Count)
            {
                case 1: exclusive++; break;
                case 2: twice++; break;
                case 3: thrice++; triples.Add((ids[0], ids[1], ids[2])); break;
                default: other++; break;
            }
            // Triple memberships also witness each participating pair.
            for (int a = 0; a < ids.Count; a++)
                for (int b = a + 1; b < ids.Count; b++)
                    pairs.Add((ids[a], ids[b]));
        }

        return new Observation(coarse.Length, fine.Length, exclusive, twice, thrice,
            uncovered, other, pairs.Count(expectedPairs.Contains), expectedPairs.Count,
            triples.Count(expectedTriples.Contains), expectedTriples.Count,
            pairs.Count(p => !expectedPairs.Contains(p)),
            triples.Count(t => !expectedTriples.Contains(t)), candidatePairs);
    }

    private static Polygon[] Polygons(StrategicSphericalGeometry geometry) =>
        geometry.Cells.Select(cell =>
        {
            var corners = cell.BoundaryVertexIds.Select(id => geometry.GetVertex(id).Position).ToArray();
            var normals = new SphericalPoint3[corners.Length];
            for (int i = 0; i < corners.Length; i++)
            {
                var a = corners[i];
                var b = corners[(i + 1) % corners.Length];
                var n = new SphericalPoint3(a.Y * b.Z - a.Z * b.Y,
                    a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
                if (Dot(n, cell.Center) < 0)
                    n = new SphericalPoint3(-n.X, -n.Y, -n.Z);
                if (Dot(n, cell.Center) <= Epsilon ||
                    corners.Any(p => Dot(n, p) < -Epsilon))
                    throw new InvalidOperationException("Probe requires convex spherical polygons with an interior center.");
                normals[i] = n;
            }
            double radius = Math.Sqrt(corners.Max(p => DistanceSquared(cell.Center, p)));
            if (radius >= Math.Sqrt(2))
                throw new InvalidOperationException("Probe requires polygons smaller than a hemisphere.");
            return new Polygon(cell.Center, corners, normals, radius);
        }).ToArray();

    // For nearby convex polygons in a common open hemisphere, a gnomonic
    // projection maps great-circle sides to straight lines. Separation by
    // either polygon's side excludes positive-area intersection. Pure
    // edge/point contact and slivers below the diagnostic tolerance do not
    // create memberships in this candidate.
    private static bool PositiveOverlap(Polygon a, Polygon b) =>
        !Separated(a, b) && !Separated(b, a);

    private static bool Separated(Polygon a, Polygon b)
    {
        foreach (var normal in a.InwardNormals)
        {
            bool anyInside = false;
            foreach (var corner in b.Corners)
                if (Dot(normal, corner) > Epsilon) { anyInside = true; break; }
            if (!anyInside) return true;
        }
        return false;
    }

    private static double Dot(SphericalPoint3 a, SphericalPoint3 b) =>
        a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    private static double DistanceSquared(SphericalPoint3 a, SphericalPoint3 b)
    {
        double x = a.X - b.X, y = a.Y - b.Y, z = a.Z - b.Z;
        return x * x + y * y + z * z;
    }
}
