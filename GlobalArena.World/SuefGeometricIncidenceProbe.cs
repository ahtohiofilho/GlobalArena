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

    public sealed record OverlayAudit(
        Observation Summary, int EmptyBoards, int DisconnectedBoards,
        int MinBoardTiles, int MaxBoardTiles, long BoardReferences,
        int InteriorVertices, int BoundaryVertices, int UnclassifiedVertices,
        int MissingTripleAtInterior, int MissingTripleAtBoundary,
        int InteriorMembershipMismatch, int VertexCoverageMismatch);

    public static Observation Compare(StrategicTopology physical, StrategicTopology regions) =>
        Analyze(physical, regions, false).Summary;

    public static OverlayAudit Audit(StrategicTopology physical, StrategicTopology regions) =>
        Analyze(physical, regions, true).Audit!;

    /// <summary>LAB-04 board references for selected regions, using the same
    /// positive-area overlap predicate as the LAB-01 audit. No ownership
    /// assignment, state duplication or movement rule is introduced.</summary>
    public static IReadOnlyDictionary<StrategicCellId, IReadOnlyList<StrategicCellId>> BoardTiles(
        StrategicTopology physical, StrategicTopology regions, IReadOnlyList<StrategicCellId> selected)
    {
        ArgumentNullException.ThrowIfNull(physical);
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(selected);
        if (physical.Cells.Count <= regions.Cells.Count)
            throw new ArgumentException("The physical mesh must be finer than the regional mesh.");
        var fine = Polygons(StrategicSphericalGeometryGenerator.Generate(physical));
        var coarse = Polygons(StrategicSphericalGeometryGenerator.Generate(regions));
        double maxFineRadius = fine.Max(p => p.ChordRadius);
        var boards = new Dictionary<StrategicCellId, IReadOnlyList<StrategicCellId>>();
        foreach (var id in selected.Distinct().OrderBy(id => id.Value))
        {
            if (!id.IsValid || id.Value > (ulong)coarse.Length)
                throw new ArgumentOutOfRangeException(nameof(selected));
            var region = coarse[checked((int)id.Value - 1)];
            double maxDistance = region.ChordRadius + maxFineRadius + Epsilon;
            var members = new List<StrategicCellId>();
            for (int t = 0; t < fine.Length; t++)
            {
                if (DistanceSquared(region.Center, fine[t].Center) > maxDistance * maxDistance ||
                    !PositiveOverlap(region, fine[t])) continue;
                members.Add(physical.Cells[t].Id);
            }
            boards.Add(id, Array.AsReadOnly(members.ToArray()));
        }
        return new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicCellId, IReadOnlyList<StrategicCellId>>(boards);
    }

    /// <summary>Diagnostic center-to-center control. Select the nearest
    /// fine-cell center among each supplied board's physical references.
    /// Does not inspect terrain, move aquatic centers or assign ownership.</summary>
    public static IReadOnlyDictionary<StrategicCellId, StrategicCellId> BoardCenterTiles(
        StrategicTopology physical, StrategicTopology regions,
        IReadOnlyDictionary<StrategicCellId, IReadOnlyList<StrategicCellId>> boards)
    {
        ArgumentNullException.ThrowIfNull(physical);
        ArgumentNullException.ThrowIfNull(regions);
        ArgumentNullException.ThrowIfNull(boards);
        var fine = StrategicSphericalGeometryGenerator.Generate(physical);
        var coarse = StrategicSphericalGeometryGenerator.Generate(regions);
        var centers = boards.OrderBy(p => p.Key.Value).ToDictionary(p => p.Key, p =>
        {
            var center = coarse.GetCell(p.Key).Center;
            return p.Value.OrderBy(tile => DistanceSquared(center, fine.GetCell(tile).Center))
                .ThenBy(tile => tile.Value).First();
        });
        return new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicCellId, StrategicCellId>(centers);
    }

    private static (Observation Summary, OverlayAudit? Audit) Analyze(
        StrategicTopology physical, StrategicTopology regions, bool audit)
    {
        ArgumentNullException.ThrowIfNull(physical);
        ArgumentNullException.ThrowIfNull(regions);
        if (physical.Cells.Count <= regions.Cells.Count)
            throw new ArgumentException("The physical mesh must be finer than the regional mesh.");

        var fine = Polygons(StrategicSphericalGeometryGenerator.Generate(physical));
        var regionalGeometry = StrategicSphericalGeometryGenerator.Generate(regions);
        var coarse = Polygons(regionalGeometry);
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

        var summary = new Observation(coarse.Length, fine.Length, exclusive, twice, thrice,
            uncovered, other, pairs.Count(expectedPairs.Contains), expectedPairs.Count,
            triples.Count(expectedTriples.Contains), expectedTriples.Count,
            pairs.Count(p => !expectedPairs.Contains(p)),
            triples.Count(t => !expectedTriples.Contains(t)), candidatePairs);
        return (summary, audit ? AuditMemberships(summary, physical, regions,
            regionalGeometry, fine, memberships, triples) : null);
    }

    private static OverlayAudit AuditMemberships(Observation summary,
        StrategicTopology physical, StrategicTopology regions,
        StrategicSphericalGeometry regionalGeometry, Polygon[] fine,
        List<ulong>?[] memberships, HashSet<(ulong, ulong, ulong)> triples)
    {
        // Board membership is an ephemeral set of references to the ONE
        // physical graph. No per-board terrain or mutable state is created.
        var boards = Enumerable.Range(0, regions.Cells.Count)
            .Select(_ => new HashSet<int>()).ToArray();
        for (int t = 0; t < memberships.Length; t++)
            if (memberships[t] is { } ids)
                foreach (ulong id in ids)
                    boards[checked((int)id - 1)].Add(t);
        int empty = 0, disconnected = 0;
        foreach (var board in boards)
        {
            if (board.Count == 0) { empty++; continue; }
            int start = board.Min();
            var seen = new HashSet<int> { start };
            var queue = new Queue<int>();
            queue.Enqueue(start);
            while (queue.Count > 0)
                foreach (var adjacent in physical.Cells[queue.Dequeue()].AdjacentCellIds)
                {
                    int next = checked((int)adjacent.Value - 1);
                    if (board.Contains(next) && seen.Add(next)) queue.Enqueue(next);
                }
            if (seen.Count != board.Count) disconnected++;
        }

        // Independent point-location witness: for EACH coarse vertex, find
        // all fine polygons containing that spherical point in their closure,
        // using only fine geometry, not the computed region memberships.
        // Boundary cases must be distinguished from strict interiors.
        int interior = 0, boundary = 0, unknown = 0;
        int missingInterior = 0, missingBoundary = 0;
        int interiorMismatch = 0, coverageMismatch = 0;
        double radius = fine.Max(p => p.ChordRadius) + Epsilon;
        double radiusSquared = radius * radius;
        foreach (var vertex in regions.Vertices)
        {
            var point = regionalGeometry.GetVertex(vertex.Id).Position;
            var expected = vertex.IncidentCellIds.Select(x => x.Value).Order().ToArray();
            var signature = (expected[0], expected[1], expected[2]);
            var touching = new List<int>(3);
            var strict = new List<int>(1);
            for (int t = 0; t < fine.Length; t++)
            {
                var polygon = fine[t];
                if (DistanceSquared(point, polygon.Center) > radiusSquared) continue;
                double min = double.PositiveInfinity;
                foreach (var normal in polygon.InwardNormals)
                    min = Math.Min(min, Dot(normal, point));
                if (min < -Epsilon) continue;
                touching.Add(t);
                if (min > Epsilon) strict.Add(t);
            }
            if (strict.Count == 1 && touching.Count == 1)
            {
                interior++;
                if (!triples.Contains(signature)) missingInterior++;
                var ids = memberships[strict[0]];
                if (ids is null || !expected.All(ids.Contains)) interiorMismatch++;
            }
            else if (strict.Count == 0 && touching.Count >= 1)
            {
                boundary++;
                if (!triples.Contains(signature)) missingBoundary++;
            }
            else unknown++;

            var observed = new HashSet<ulong>();
            foreach (int t in touching)
                if (memberships[t] is { } ids) observed.UnionWith(ids);
            if (!expected.All(observed.Contains)) coverageMismatch++;
        }

        return new OverlayAudit(summary, empty, disconnected,
            boards.Min(b => b.Count), boards.Max(b => b.Count),
            boards.Sum(b => (long)b.Count), interior, boundary, unknown,
            missingInterior, missingBoundary, interiorMismatch, coverageMismatch);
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
