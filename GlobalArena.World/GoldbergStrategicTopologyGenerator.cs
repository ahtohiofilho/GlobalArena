namespace GlobalArena.World;

public static class GoldbergStrategicTopologyGenerator
{
    private static readonly CanonicalTriangle[] IcosahedronFaces =
        new CanonicalTriangle[]
        {
            new(1, 2, 3),
            new(1, 2, 6),
            new(1, 3, 4),
            new(1, 4, 5),
            new(1, 5, 6),
            new(2, 3, 7),
            new(2, 6, 11),
            new(2, 7, 11),
            new(3, 4, 8),
            new(3, 7, 8),
            new(4, 5, 9),
            new(4, 8, 9),
            new(5, 6, 10),
            new(5, 9, 10),
            new(6, 10, 11),
            new(7, 8, 12),
            new(7, 11, 12),
            new(8, 9, 12),
            new(9, 10, 12),
            new(10, 11, 12)
        };

    private static readonly CanonicalTriangle[] ClassIISeedFaces =
        CreateClassIISeedFaces();

    internal static int[] GetCanonicalIcosahedronFaceVertexIds(
        int faceIndex)
    {
        if (faceIndex < 0
            || faceIndex >= IcosahedronFaces.Length)
        {
            throw new ArgumentOutOfRangeException(
                nameof(faceIndex));
        }

        var face =
            IcosahedronFaces[faceIndex];

        return new[]
        {
            face.First,
            face.Second,
            face.Third
        };
    }

    public static StrategicTopology Generate(
        GoldbergParameters parameters)
        => GenerateForAudit(parameters,true);

    // Matched triangular-seed reference, with only the incidence
    // construction optimization disabled. Class III is untouched.
    public static StrategicTopology GenerateForAudit(GoldbergParameters parameters,bool optimize)
    {
        if (!parameters.IsValid)
        {
            throw new ArgumentException(
                "Goldberg parameters must be valid.",
                nameof(parameters));
        }

        if (parameters.M == 0 || parameters.N == 0)
        {
            var frequency =
                Math.Max(
                    parameters.M,
                    parameters.N);

            return GenerateFromTriangularSeed(
                parameters,
                IcosahedronFaces,
                frequency,optimize)
                .Topology;
        }

        if (parameters.M == parameters.N)
        {
            return GenerateFromTriangularSeed(
                parameters,
                ClassIISeedFaces,
                parameters.M,optimize)
                .Topology;
        }

        return ClassIIIGoldbergStrategicTopologyGenerator.Generate(
            parameters);
    }

    internal static TriangularSeedGenerationResult GenerateWithSeedVertexProvenance(
        GoldbergParameters parameters)
    {
        if (!parameters.IsValid)
        {
            throw new ArgumentException(
                "Goldberg parameters must be valid.",
                nameof(parameters));
        }

        if (parameters.M == 0 || parameters.N == 0)
        {
            var frequency =
                Math.Max(
                    parameters.M,
                    parameters.N);

            return GenerateFromTriangularSeed(
                parameters,
                IcosahedronFaces,
                frequency);
        }

        if (parameters.M == parameters.N)
        {
            return GenerateFromTriangularSeed(
                parameters,
                ClassIISeedFaces,
                parameters.M);
        }

        throw new NotSupportedException(
            "Canonical seed-vertex provenance is not exposed for Class III generation.");
    }
internal static ClassIScaledRefinementGenerationResult GenerateClassIScaledRefinementLineage(
    GoldbergScaledRefinement refinement)
{
    ArgumentNullException.ThrowIfNull(refinement);

    if (!IsClassI(
        refinement.CoarseParameters)
        || !IsClassI(
            refinement.FineParameters))
    {
        throw new NotSupportedException(
            "Class I scaled refinement lineage supports only G(k,0) or G(0,k) coarse and fine topologies.");
    }

    var coarseFrequency =
        Math.Max(
            refinement.CoarseParameters.M,
            refinement.CoarseParameters.N);

    var fineFrequency =
        Math.Max(
            refinement.FineParameters.M,
            refinement.FineParameters.N);

    if (checked(coarseFrequency * refinement.Scale)
        != fineFrequency)
    {
        throw new InvalidOperationException(
            "Class I scaled refinement frequency must preserve the refinement scale.");
    }

    var coarse =
        GenerateFromTriangularSeed(
            refinement.CoarseParameters,
            IcosahedronFaces,
            coarseFrequency);

    var fine =
        GenerateFromTriangularSeed(
            refinement.FineParameters,
            IcosahedronFaces,
            fineFrequency);

    var coarseKeys =
        CreateOrderedSubdivisionVertexKeys(
            IcosahedronFaces,
            coarseFrequency);

    var fineKeys =
        CreateOrderedSubdivisionVertexKeys(
            IcosahedronFaces,
            fineFrequency);

    if (coarseKeys.Length
        != coarse.Topology.Cells.Count
        || fineKeys.Length
        != fine.Topology.Cells.Count)
    {
        throw new InvalidOperationException(
            "Class I construction lineage keys must cover both authoritative topologies.");
    }

    var fineCellIdsByKey =
        new Dictionary<
            SubdivisionLatticeVertexKey,
            StrategicCellId>(
            fineKeys.Length);

    for (var index = 0;
         index < fineKeys.Length;
         index++)
    {
        fineCellIdsByKey.Add(
            fineKeys[index],
            new StrategicCellId(
                (ulong)index + 1UL));
    }

    var fineAnchorByCoarseCellId =
        new Dictionary<
            StrategicCellId,
            StrategicCellId>(
            coarseKeys.Length);

    for (var index = 0;
         index < coarseKeys.Length;
         index++)
    {
        var coarseCellId =
            new StrategicCellId(
                (ulong)index + 1UL);

        var scaledKey =
            coarseKeys[index]
                .Scale(
                    refinement.Scale);

        if (!fineCellIdsByKey.TryGetValue(
            scaledKey,
            out var fineCellId))
        {
            throw new InvalidOperationException(
                "Scaled Class I construction key is missing from the authoritative fine topology.");
        }

        fineAnchorByCoarseCellId.Add(
            coarseCellId,
            fineCellId);
    }

    return new ClassIScaledRefinementGenerationResult(
        coarse.Topology,
        fine.Topology,
        fineAnchorByCoarseCellId);
}

private static bool IsClassI(
    GoldbergParameters parameters)
{
    return parameters.IsValid
        && ((parameters.M == 0) != (parameters.N == 0));
}
    private static TriangularSeedGenerationResult GenerateFromTriangularSeed(
        GoldbergParameters parameters,
        IReadOnlyList<CanonicalTriangle> seedFaces,
        int frequency,bool optimize=true)
    {
        EnsureMaterializable(parameters);

        var orderedVertexKeys =
            CreateOrderedSubdivisionVertexKeys(
                seedFaces,
                frequency);

        if ((ulong)orderedVertexKeys.Length
            != parameters.StrategicCellCount)
        {
            throw new InvalidOperationException(
                "Triangular seed subdivision produced an unexpected strategic cell count.");
        }

        var cellIdsByVertexKey =
            new Dictionary<SubdivisionLatticeVertexKey, StrategicCellId>(
                orderedVertexKeys.Length);

        for (var index = 0; index < orderedVertexKeys.Length; index++)
        {
            cellIdsByVertexKey.Add(
                orderedVertexKeys[index],
                new StrategicCellId(
                    (ulong)index + 1UL));
        }

        var triangleKeys =
            new HashSet<CanonicalCellTriple>();

        foreach (var face in seedFaces)
        {
            for (var i = 0; i < frequency; i++)
            {
                for (var j = 0; j < frequency - i; j++)
                {
                    triangleKeys.Add(
                        CanonicalCellTriple.Create(
                            GetCellId(
                                face,
                                frequency,
                                i,
                                j,
                                cellIdsByVertexKey),
                            GetCellId(
                                face,
                                frequency,
                                i + 1,
                                j,
                                cellIdsByVertexKey),
                            GetCellId(
                                face,
                                frequency,
                                i,
                                j + 1,
                                cellIdsByVertexKey),optimize));

                    if (i + j <= frequency - 2)
                    {
                        triangleKeys.Add(
                            CanonicalCellTriple.Create(
                                GetCellId(
                                    face,
                                    frequency,
                                    i + 1,
                                    j,
                                    cellIdsByVertexKey),
                                GetCellId(
                                    face,
                                    frequency,
                                    i + 1,
                                    j + 1,
                                    cellIdsByVertexKey),
                                GetCellId(
                                    face,
                                    frequency,
                                    i,
                                    j + 1,
                                    cellIdsByVertexKey),optimize));
                    }
                }
            }
        }

        var orderedTriangleKeys =
            triangleKeys
                .Order()
                .ToArray();

        if ((ulong)orderedTriangleKeys.Length
            != parameters.StrategicVertexCount)
        {
            throw new InvalidOperationException(
                "Triangular seed subdivision produced an unexpected strategic vertex count.");
        }

        CanonicalCellPair[] orderedEdgeKeys;
        if(optimize)
        {
            // Each canonical triple is already sorted and distinct.
            // Avoid one temporary pair array per triangle.
            var unique=new HashSet<CanonicalCellPair>();
            foreach(var triangle in orderedTriangleKeys)
            {
                unique.Add(new(triangle.First,triangle.Second));
                unique.Add(new(triangle.First,triangle.Third));
                unique.Add(new(triangle.Second,triangle.Third));
            }
            orderedEdgeKeys=unique.Order().ToArray();
        }
        else
            orderedEdgeKeys=orderedTriangleKeys.SelectMany(GetPairs).Distinct().Order().ToArray();

        if ((ulong)orderedEdgeKeys.Length
            != parameters.StrategicEdgeCount)
        {
            throw new InvalidOperationException(
                "Triangular seed subdivision produced an unexpected strategic edge count.");
        }

        var edgeIdsByPair =
            new Dictionary<CanonicalCellPair, StrategicEdgeId>(
                orderedEdgeKeys.Length);

        var incidentVertexIdsByEdge = optimize?null:
            new Dictionary<CanonicalCellPair, List<StrategicVertexId>>(orderedEdgeKeys.Length);
        // Every closed spherical edge has exactly two incident vertices.
        // Use its already assigned canonical ordinal, not a second
        // dictionary and a heap-allocated list for each edge.
        var firstVertex=optimize?new StrategicVertexId[orderedEdgeKeys.Length]:null;
        var secondVertex=optimize?new StrategicVertexId[orderedEdgeKeys.Length]:null;

        for (var index = 0; index < orderedEdgeKeys.Length; index++)
        {
            edgeIdsByPair.Add(
                orderedEdgeKeys[index],
                new StrategicEdgeId(
                    (ulong)index + 1UL));

            if(!optimize)
                incidentVertexIdsByEdge!.Add(orderedEdgeKeys[index],new List<StrategicVertexId>(2));
        }

        var cellCount = orderedVertexKeys.Length;
        var adjacentCellIds =
            CreateSetArray<StrategicCellId>(cellCount);
        var incidentEdgeIdsByCell =
            CreateSetArray<StrategicEdgeId>(cellCount);
        var incidentVertexIdsByCell =
            CreateSetArray<StrategicVertexId>(cellCount);

        var vertices =
            new StrategicVertex[orderedTriangleKeys.Length];

        for (var index = 0; index < orderedTriangleKeys.Length; index++)
        {
            var triangle = orderedTriangleKeys[index];
            var vertexId =
                new StrategicVertexId(
                    (ulong)index + 1UL);
            if(optimize)
            {
                var incidentEdgeIds=new[]{
                    edgeIdsByPair[new(triangle.First,triangle.Second)],
                    edgeIdsByPair[new(triangle.First,triangle.Third)],
                    edgeIdsByPair[new(triangle.Second,triangle.Third)]};
                var triangleCells=triangle.ToArray();
                // StrategicVertex retains its existing sorting and validation.
                vertices[index]=new StrategicVertex(vertexId,triangleCells,incidentEdgeIds);
                foreach(var cellId in triangleCells)
                    incidentVertexIdsByCell[checked((int)cellId.Value-1)].Add(vertexId);
                foreach(var id in incidentEdgeIds)
                {
                    int edgeIndex=checked((int)id.Value-1);
                    if(!firstVertex![edgeIndex].IsValid)firstVertex[edgeIndex]=vertexId;
                    else if(!secondVertex![edgeIndex].IsValid)secondVertex[edgeIndex]=vertexId;
                    else throw new InvalidOperationException("Every strategic edge must have exactly two incident strategic vertices.");
                }
            }
            else
            {
                var pairs=GetPairs(triangle);
                var incidentEdgeIds=pairs.Select(pair=>edgeIdsByPair[pair]).OrderBy(id=>id.Value).ToArray();
                vertices[index]=new StrategicVertex(vertexId,triangle.ToArray(),incidentEdgeIds);
                foreach(var cellId in triangle.ToArray())
                    incidentVertexIdsByCell[checked((int)cellId.Value-1)].Add(vertexId);
                foreach(var pair in pairs)incidentVertexIdsByEdge![pair].Add(vertexId);
            }
        }

        var edges =
            new StrategicEdge[orderedEdgeKeys.Length];

        for (var index = 0; index < orderedEdgeKeys.Length; index++)
        {
            var pair = orderedEdgeKeys[index];
            StrategicVertexId first,second;
            if(optimize)
            {
                // Vertices were visited in increasing canonical order.
                first=firstVertex![index];second=secondVertex![index];
                if(!first.IsValid||!second.IsValid)
                    throw new InvalidOperationException("Every strategic edge must have exactly two incident strategic vertices.");
            }
            else
            {
                var incidentVertexIds=incidentVertexIdsByEdge![pair].OrderBy(id=>id.Value).ToArray();
                if(incidentVertexIds.Length!=2)
                    throw new InvalidOperationException("Every strategic edge must have exactly two incident strategic vertices.");
                first=incidentVertexIds[0];second=incidentVertexIds[1];
            }

            var edgeId =
                new StrategicEdgeId(
                    (ulong)index + 1UL);

            edges[index] =
                new StrategicEdge(
                    edgeId,
                    pair.First,
                    pair.Second,
                    first,
                    second);

            var firstIndex =
                checked((int)pair.First.Value - 1);
            var secondIndex =
                checked((int)pair.Second.Value - 1);

            adjacentCellIds[firstIndex]
                .Add(pair.Second);
            adjacentCellIds[secondIndex]
                .Add(pair.First);

            incidentEdgeIdsByCell[firstIndex]
                .Add(edgeId);
            incidentEdgeIdsByCell[secondIndex]
                .Add(edgeId);
        }

        var cells =
            new StrategicCell[cellCount];

        var pentagonCount = 0;
        var hexagonCount = 0;

        for (var index = 0; index < cellCount; index++)
        {
            var degree =
                adjacentCellIds[index].Count;

            var kind =
                degree switch
                {
                    5 => StrategicCellKind.Pentagon,
                    6 => StrategicCellKind.Hexagon,
                    _ => throw new InvalidOperationException(
                        $"Strategic cell degree must be 5 or 6, but was {degree}.")
                };

            if (kind == StrategicCellKind.Pentagon)
            {
                pentagonCount++;
            }
            else
            {
                hexagonCount++;
            }

            cells[index] =
                new StrategicCell(
                    new StrategicCellId(
                        (ulong)index + 1UL),
                    kind,
                    adjacentCellIds[index],
                    incidentEdgeIdsByCell[index],
                    incidentVertexIdsByCell[index]);
        }

        if ((ulong)pentagonCount != parameters.PentagonCount
            || (ulong)hexagonCount != parameters.HexagonCount)
        {
            throw new InvalidOperationException(
                "Triangular seed subdivision produced unexpected pentagon or hexagon counts.");
        }

        var constructionProvenance =
            orderedVertexKeys
                .Select(
                    key =>
                        key.ToConstructionProvenance())
                .ToArray();

        var topology =
            new StrategicTopology(
                parameters,
                cells,
                edges,
                vertices,
                constructionProvenance);

        var seedVertexCellIds =
            new Dictionary<int, StrategicCellId>(
                12);

        for (var index = 0;
             index < orderedVertexKeys.Length;
             index++)
        {
            if (!orderedVertexKeys[index]
                .TryGetCanonicalIcosahedronSeedVertex(
                    frequency,
                    out var seedVertexId))
            {
                continue;
            }

            seedVertexCellIds.Add(
                seedVertexId,
                new StrategicCellId(
                    (ulong)index + 1UL));
        }

        if (seedVertexCellIds.Count != 12)
        {
            throw new InvalidOperationException(
                "Triangular seed generation must expose exactly 12 canonical icosahedron seed vertices.");
        }

        var dominantSeedVertexIdsByCell =
            new Dictionary<StrategicCellId, IReadOnlyList<int>>(
                orderedVertexKeys.Length);

        for (var index = 0;
             index < orderedVertexKeys.Length;
             index++)
        {
            var cellId =
                new StrategicCellId(
                    (ulong)index + 1UL);

            dominantSeedVertexIdsByCell.Add(
                cellId,
                Array.AsReadOnly(
                    orderedVertexKeys[index]
                        .GetDominantSeedVertexIds()));
        }

        return new TriangularSeedGenerationResult(
            topology,
            seedVertexCellIds,
            dominantSeedVertexIdsByCell);
    }

private static SubdivisionLatticeVertexKey[] CreateOrderedSubdivisionVertexKeys(
    IReadOnlyList<CanonicalTriangle> seedFaces,
    int frequency)
{
    var vertexKeys =
        new HashSet<SubdivisionLatticeVertexKey>();

    foreach (var face in seedFaces)
    {
        for (var i = 0; i <= frequency; i++)
        {
            for (var j = 0; j <= frequency - i; j++)
            {
                vertexKeys.Add(
                    CreateSubdivisionVertexKey(
                        face,
                        frequency,
                        i,
                        j));
            }
        }
    }

    return vertexKeys
        .Order()
        .ToArray();
}    private static CanonicalTriangle[] CreateClassIISeedFaces()
    {
        var incidentFaceCentersBySeedEdge =
            new Dictionary<CanonicalSeedPair, List<int>>();

        for (var faceIndex = 0; faceIndex < IcosahedronFaces.Length; faceIndex++)
        {
            var face =
                IcosahedronFaces[faceIndex];
            var faceCenterId =
                13 + faceIndex;

            foreach (var pair in GetSeedPairs(face))
            {
                if (!incidentFaceCentersBySeedEdge.TryGetValue(
                    pair,
                    out var faceCenters))
                {
                    faceCenters =
                        new List<int>(2);

                    incidentFaceCentersBySeedEdge.Add(
                        pair,
                        faceCenters);
                }

                faceCenters.Add(
                    faceCenterId);
            }
        }

        var triangles =
            new List<CanonicalTriangle>(60);

        foreach (var item in incidentFaceCentersBySeedEdge.OrderBy(item => item.Key))
        {
            var faceCenters =
                item.Value
                    .Order()
                    .ToArray();

            if (faceCenters.Length != 2)
            {
                throw new InvalidOperationException(
                    "Every icosahedral seed edge must have exactly two incident faces.");
            }

            triangles.Add(
                CanonicalTriangle.Create(
                    item.Key.First,
                    faceCenters[0],
                    faceCenters[1]));

            triangles.Add(
                CanonicalTriangle.Create(
                    item.Key.Second,
                    faceCenters[0],
                    faceCenters[1]));
        }

        var orderedTriangles =
            triangles
                .Distinct()
                .Order()
                .ToArray();

        if (orderedTriangles.Length != 60)
        {
            throw new InvalidOperationException(
                "Canonical Class II seed must contain exactly 60 triangles.");
        }

        return orderedTriangles;
    }

    private static CanonicalSeedPair[] GetSeedPairs(
        CanonicalTriangle triangle)
    {
        return new[]
        {
            CanonicalSeedPair.Create(
                triangle.First,
                triangle.Second),
            CanonicalSeedPair.Create(
                triangle.First,
                triangle.Third),
            CanonicalSeedPair.Create(
                triangle.Second,
                triangle.Third)
        };
    }

    private static StrategicCellId GetCellId(
        CanonicalTriangle face,
        int frequency,
        int i,
        int j,
        IReadOnlyDictionary<SubdivisionLatticeVertexKey, StrategicCellId> cellIdsByVertexKey)
    {
        return cellIdsByVertexKey[
            CreateSubdivisionVertexKey(
                face,
                frequency,
                i,
                j)];
    }

    private static SubdivisionLatticeVertexKey CreateSubdivisionVertexKey(
        CanonicalTriangle face,
        int frequency,
        int i,
        int j)
    {
        if (i < 0
            || j < 0
            || i + j > frequency)
        {
            throw new ArgumentOutOfRangeException(
                nameof(i),
                "Subdivision barycentric coordinates must lie inside the seed face.");
        }

        return SubdivisionLatticeVertexKey.Create(
            face.First,
            frequency - i - j,
            face.Second,
            i,
            face.Third,
            j);
    }

    private static HashSet<T>[] CreateSetArray<T>(
        int count)
        where T : notnull
    {
        var result =
            new HashSet<T>[count];

        for (var index = 0; index < count; index++)
        {
            result[index] =
                new HashSet<T>();
        }

        return result;
    }

    private static CanonicalCellPair[] GetPairs(
        CanonicalCellTriple triangle)
    {
        return new[]
        {
            CanonicalCellPair.Create(
                triangle.First,
                triangle.Second),
            CanonicalCellPair.Create(
                triangle.First,
                triangle.Third),
            CanonicalCellPair.Create(
                triangle.Second,
                triangle.Third)
        };
    }

    private static void EnsureMaterializable(
        GoldbergParameters parameters)
    {
        if (parameters.StrategicCellCount > int.MaxValue
            || parameters.StrategicEdgeCount > int.MaxValue
            || parameters.StrategicVertexCount > int.MaxValue)
        {
            throw new NotSupportedException(
                "Requested Goldberg topology exceeds the current in-memory implementation limit.");
        }
    }

internal sealed class ClassIScaledRefinementGenerationResult
{
    public StrategicTopology CoarseTopology { get; }

    public StrategicTopology FineTopology { get; }

    public IReadOnlyDictionary<StrategicCellId, StrategicCellId>
        FineAnchorByCoarseCellId { get; }

    public ClassIScaledRefinementGenerationResult(
        StrategicTopology coarseTopology,
        StrategicTopology fineTopology,
        IReadOnlyDictionary<StrategicCellId, StrategicCellId>
            fineAnchorByCoarseCellId)
    {
        ArgumentNullException.ThrowIfNull(
            coarseTopology);
        ArgumentNullException.ThrowIfNull(
            fineTopology);
        ArgumentNullException.ThrowIfNull(
            fineAnchorByCoarseCellId);

        if (fineAnchorByCoarseCellId.Count
            != coarseTopology.Cells.Count)
        {
            throw new ArgumentException(
                "Class I scaled refinement lineage must contain exactly one fine anchor for every coarse strategic cell.",
                nameof(fineAnchorByCoarseCellId));
        }

        var expectedCoarseCellIds =
            coarseTopology.Cells
                .Select(cell => cell.Id)
                .OrderBy(id => id.Value)
                .ToArray();

        var actualCoarseCellIds =
            fineAnchorByCoarseCellId.Keys
                .OrderBy(id => id.Value)
                .ToArray();

        if (!actualCoarseCellIds.SequenceEqual(
            expectedCoarseCellIds))
        {
            throw new ArgumentException(
                "Class I scaled refinement lineage must cover every coarse strategic cell exactly once.",
                nameof(fineAnchorByCoarseCellId));
        }

        var fineCellIds =
            fineAnchorByCoarseCellId.Values
                .OrderBy(id => id.Value)
                .ToArray();

        if (fineCellIds.Distinct().Count()
            != fineCellIds.Length
            || fineCellIds.Any(
                id =>
                    !id.IsValid
                    || id.Value
                        > (ulong)fineTopology.Cells.Count))
        {
            throw new ArgumentException(
                "Class I scaled refinement lineage must reference distinct existing fine strategic cells.",
                nameof(fineAnchorByCoarseCellId));
        }

        CoarseTopology =
            coarseTopology;

        FineTopology =
            fineTopology;

        FineAnchorByCoarseCellId =
            new System.Collections.ObjectModel.ReadOnlyDictionary<
                StrategicCellId,
                StrategicCellId>(
                new Dictionary<
                    StrategicCellId,
                    StrategicCellId>(
                    fineAnchorByCoarseCellId));
    }
}    internal sealed class TriangularSeedGenerationResult
    {
        public StrategicTopology Topology { get; }

        public IReadOnlyDictionary<int, StrategicCellId> SeedVertexCellIds { get; }

        public IReadOnlyDictionary<StrategicCellId, IReadOnlyList<int>>
            DominantSeedVertexIdsByCell { get; }

        public TriangularSeedGenerationResult(
            StrategicTopology topology,
            IReadOnlyDictionary<int, StrategicCellId> seedVertexCellIds,
            IReadOnlyDictionary<StrategicCellId, IReadOnlyList<int>>
                dominantSeedVertexIdsByCell)
        {
            ArgumentNullException.ThrowIfNull(topology);
            ArgumentNullException.ThrowIfNull(seedVertexCellIds);
            ArgumentNullException.ThrowIfNull(dominantSeedVertexIdsByCell);

            if (seedVertexCellIds.Count != 12)
            {
                throw new ArgumentException(
                    "Triangular seed provenance must contain exactly 12 canonical seed vertices.",
                    nameof(seedVertexCellIds));
            }

            if (
                seedVertexCellIds.Keys.Any(
                    seedVertex =>
                        seedVertex is < 1 or > 12)
                || seedVertexCellIds.Values.Any(
                    cellId =>
                        !cellId.IsValid))
            {
                throw new ArgumentException(
                    "Triangular seed provenance contains invalid identity values.",
                    nameof(seedVertexCellIds));
            }

            if (dominantSeedVertexIdsByCell.Count != topology.Cells.Count)
            {
                throw new ArgumentException(
                    "Dominant seed provenance must contain exactly one entry for every generated strategic cell.",
                    nameof(dominantSeedVertexIdsByCell));
            }

            var expectedCellIds =
                topology.Cells
                    .Select(cell => cell.Id)
                    .OrderBy(id => id.Value)
                    .ToArray();

            var actualCellIds =
                dominantSeedVertexIdsByCell.Keys
                    .OrderBy(id => id.Value)
                    .ToArray();

            if (!actualCellIds.SequenceEqual(expectedCellIds))
            {
                throw new ArgumentException(
                    "Dominant seed provenance keys must cover every generated strategic cell exactly once.",
                    nameof(dominantSeedVertexIdsByCell));
            }

            var provenanceCopy =
                new Dictionary<StrategicCellId, IReadOnlyList<int>>(
                    dominantSeedVertexIdsByCell.Count);

            foreach (var pair in dominantSeedVertexIdsByCell)
            {
                if (pair.Value is null)
                {
                    throw new ArgumentException(
                        "Dominant seed provenance cannot contain null value collections.",
                        nameof(dominantSeedVertexIdsByCell));
                }

                var seedVertexIds =
                    pair.Value
                        .Order()
                        .ToArray();

                if (seedVertexIds.Length is < 1 or > 3
                    || seedVertexIds.Any(seedVertexId => seedVertexId <= 0)
                    || seedVertexIds.Distinct().Count() != seedVertexIds.Length)
                {
                    throw new ArgumentException(
                        "Dominant seed provenance must contain one, two, or three unique positive seed vertex IDs per generated cell.",
                        nameof(dominantSeedVertexIdsByCell));
                }

                provenanceCopy.Add(
                    pair.Key,
                    Array.AsReadOnly(
                        seedVertexIds));
            }

            Topology =
                topology;

            SeedVertexCellIds =
                new System.Collections.ObjectModel.ReadOnlyDictionary<int, StrategicCellId>(
                    new Dictionary<int, StrategicCellId>(
                        seedVertexCellIds));

            DominantSeedVertexIdsByCell =
                new System.Collections.ObjectModel.ReadOnlyDictionary<
                    StrategicCellId,
                    IReadOnlyList<int>>(
                    provenanceCopy);
        }
    }

    private readonly record struct SubdivisionLatticeVertexKey(
        int FirstVertex,
        int FirstWeight,
        int SecondVertex,
        int SecondWeight,
        int ThirdVertex,
        int ThirdWeight)
        : IComparable<SubdivisionLatticeVertexKey>
    {
        public static SubdivisionLatticeVertexKey Create(
            int firstVertex,
            int firstWeight,
            int secondVertex,
            int secondWeight,
            int thirdVertex,
            int thirdWeight)
        {
            var weightedVertices =
                new[]
                {
                    new WeightedSeedVertex(
                        firstVertex,
                        firstWeight),
                    new WeightedSeedVertex(
                        secondVertex,
                        secondWeight),
                    new WeightedSeedVertex(
                        thirdVertex,
                        thirdWeight)
                }
                .Where(item => item.Weight > 0)
                .OrderBy(item => item.Vertex)
                .ToArray();

            return new SubdivisionLatticeVertexKey(
                weightedVertices.ElementAtOrDefault(0).Vertex,
                weightedVertices.ElementAtOrDefault(0).Weight,
                weightedVertices.ElementAtOrDefault(1).Vertex,
                weightedVertices.ElementAtOrDefault(1).Weight,
                weightedVertices.ElementAtOrDefault(2).Vertex,
                weightedVertices.ElementAtOrDefault(2).Weight);
        }

        public StrategicCellConstructionProvenance
            ToConstructionProvenance()
        {
            return StrategicCellConstructionProvenance.Create(
                FirstVertex,
                FirstWeight,
                SecondVertex,
                SecondWeight,
                ThirdVertex,
                ThirdWeight);
        }

        public bool TryGetCanonicalIcosahedronSeedVertex(
            int frequency,
            out int seedVertexId)
        {
            if (
                FirstVertex is >= 1 and <= 12
                && FirstWeight == frequency
                && SecondVertex == 0
                && SecondWeight == 0
                && ThirdVertex == 0
                && ThirdWeight == 0)
            {
                seedVertexId =
                    FirstVertex;

                return true;
            }

            seedVertexId =
                0;

            return false;
        }

    public SubdivisionLatticeVertexKey Scale(
        int scale)
    {
        if (scale <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(scale),
                "Subdivision lattice scale must be positive.");
        }

        return new SubdivisionLatticeVertexKey(
            FirstVertex,
            checked(FirstWeight * scale),
            SecondVertex,
            checked(SecondWeight * scale),
            ThirdVertex,
            checked(ThirdWeight * scale));
    }        public int[] GetDominantSeedVertexIds()
        {
            var weightedVertices =
                new[]
                {
                    new WeightedSeedVertex(
                        FirstVertex,
                        FirstWeight),
                    new WeightedSeedVertex(
                        SecondVertex,
                        SecondWeight),
                    new WeightedSeedVertex(
                        ThirdVertex,
                        ThirdWeight)
                }
                .Where(
                    item =>
                        item.Vertex > 0
                        && item.Weight > 0)
                .ToArray();

            if (weightedVertices.Length == 0)
            {
                throw new InvalidOperationException(
                    "Subdivision lattice key must contain at least one weighted seed vertex.");
            }

            var maximumWeight =
                weightedVertices.Max(
                    item =>
                        item.Weight);

            return weightedVertices
                .Where(
                    item =>
                        item.Weight == maximumWeight)
                .Select(
                    item =>
                        item.Vertex)
                .Order()
                .ToArray();
        }

        public int CompareTo(
            SubdivisionLatticeVertexKey other)
        {
            var comparison =
                FirstVertex.CompareTo(
                    other.FirstVertex);

            if (comparison != 0)
            {
                return comparison;
            }

            comparison =
                FirstWeight.CompareTo(
                    other.FirstWeight);

            if (comparison != 0)
            {
                return comparison;
            }

            comparison =
                SecondVertex.CompareTo(
                    other.SecondVertex);

            if (comparison != 0)
            {
                return comparison;
            }

            comparison =
                SecondWeight.CompareTo(
                    other.SecondWeight);

            if (comparison != 0)
            {
                return comparison;
            }

            comparison =
                ThirdVertex.CompareTo(
                    other.ThirdVertex);

            return comparison != 0
                ? comparison
                : ThirdWeight.CompareTo(
                    other.ThirdWeight);
        }
    }

    private readonly record struct WeightedSeedVertex(
        int Vertex,
        int Weight);

    private readonly record struct CanonicalCellPair(
        StrategicCellId First,
        StrategicCellId Second)
        : IComparable<CanonicalCellPair>
    {
        public static CanonicalCellPair Create(
            StrategicCellId first,
            StrategicCellId second)
        {
            if (first == second)
            {
                throw new ArgumentException(
                    "Canonical strategic edge endpoints must be distinct.");
            }

            return first.Value < second.Value
                ? new CanonicalCellPair(
                    first,
                    second)
                : new CanonicalCellPair(
                    second,
                    first);
        }

        public int CompareTo(
            CanonicalCellPair other)
        {
            var comparison =
                First.Value.CompareTo(
                    other.First.Value);

            return comparison != 0
                ? comparison
                : Second.Value.CompareTo(
                    other.Second.Value);
        }
    }

    private readonly record struct CanonicalCellTriple(
        StrategicCellId First,
        StrategicCellId Second,
        StrategicCellId Third)
        : IComparable<CanonicalCellTriple>
    {
        public static CanonicalCellTriple Create(
            StrategicCellId first,
            StrategicCellId second,
            StrategicCellId third,bool optimize=true)
        {
            if(optimize)
            {
                if(first.Value>second.Value)(first,second)=(second,first);
                if(second.Value>third.Value)(second,third)=(third,second);
                if(first.Value>second.Value)(first,second)=(second,first);
                if(first==second||second==third)
                    throw new ArgumentException("Canonical strategic triangle must contain three distinct cells.");
                return new(first,second,third);
            }
            var values =
                new[]
                {
                    first,
                    second,
                    third
                }
                .OrderBy(id => id.Value)
                .ToArray();

            if (values.Distinct().Count() != 3)
            {
                throw new ArgumentException(
                    "Canonical strategic triangle must contain three distinct cells.");
            }

            return new CanonicalCellTriple(
                values[0],
                values[1],
                values[2]);
        }

        public StrategicCellId[] ToArray()
        {
            return new[]
            {
                First,
                Second,
                Third
            };
        }

        public int CompareTo(
            CanonicalCellTriple other)
        {
            var comparison =
                First.Value.CompareTo(
                    other.First.Value);

            if (comparison != 0)
            {
                return comparison;
            }

            comparison =
                Second.Value.CompareTo(
                    other.Second.Value);

            return comparison != 0
                ? comparison
                : Third.Value.CompareTo(
                    other.Third.Value);
        }
    }

    private readonly record struct CanonicalSeedPair(
        int First,
        int Second)
        : IComparable<CanonicalSeedPair>
    {
        public static CanonicalSeedPair Create(
            int first,
            int second)
        {
            if (first == second)
            {
                throw new ArgumentException(
                    "Canonical seed edge endpoints must be distinct.");
            }

            return first < second
                ? new CanonicalSeedPair(
                    first,
                    second)
                : new CanonicalSeedPair(
                    second,
                    first);
        }

        public int CompareTo(
            CanonicalSeedPair other)
        {
            var comparison =
                First.CompareTo(
                    other.First);

            return comparison != 0
                ? comparison
                : Second.CompareTo(
                    other.Second);
        }
    }

    private readonly record struct CanonicalTriangle(
        int First,
        int Second,
        int Third)
        : IComparable<CanonicalTriangle>
    {
        public static CanonicalTriangle Create(
            int first,
            int second,
            int third)
        {
            var values =
                new[]
                {
                    first,
                    second,
                    third
                }
                .Order()
                .ToArray();

            if (values.Distinct().Count() != 3)
            {
                throw new ArgumentException(
                    "Canonical seed triangle must contain three distinct vertices.");
            }

            return new CanonicalTriangle(
                values[0],
                values[1],
                values[2]);
        }

        public int CompareTo(
            CanonicalTriangle other)
        {
            var comparison =
                First.CompareTo(
                    other.First);

            if (comparison != 0)
            {
                return comparison;
            }

            comparison =
                Second.CompareTo(
                    other.Second);

            return comparison != 0
                ? comparison
                : Third.CompareTo(
                    other.Third);
        }
    }
}
