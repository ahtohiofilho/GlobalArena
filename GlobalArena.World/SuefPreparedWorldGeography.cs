using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GlobalArena.World;

/// <summary>Prepare one SUEF genesis geography with explicit regional
/// resolution and its actual positive-area board references. The physical
/// digest remains independent of regional resolution. This separate session
/// digest binds both domains without treating overlapping boards as owners.
/// No legacy migration, workforce deployment or runtime mutation.</summary>
public sealed class SuefPreparedWorldGeography
{
    public const int SignatureFormatVersion=2001;
    public SuefRetentionIntegratedCandidate Surface { get; }
    public SuefPhysicalGeographyIdentity PhysicalIdentity { get; }
    public StrategicTopology RegionalTopology { get; }
    public IReadOnlyDictionary<StrategicCellId,IReadOnlyList<StrategicCellId>> Boards { get; }
    public string Sha256Hex { get; }

    // Pure spherical geometry derived from the same canonical topology.
    // Lazy, shared by presentation consumers; never rebuild per turn.
    private readonly Lazy<StrategicSphericalGeometry> _physicalGeometry;
    private readonly Lazy<StrategicSphericalGeometry> _regionalGeometry;
    public StrategicSphericalGeometry PhysicalGeometry=>_physicalGeometry.Value;
    public StrategicSphericalGeometry RegionalGeometry=>_regionalGeometry.Value;
    private readonly Lazy<SuefNaturalEnergyGeography> _naturalEnergy;
    public SuefNaturalEnergyGeography NaturalEnergy=>_naturalEnergy.Value;

    private SuefPreparedWorldGeography(SuefRetentionIntegratedCandidate surface,
        SuefPhysicalGeographyIdentity physical,StrategicTopology regions,
        IReadOnlyDictionary<StrategicCellId,IReadOnlyList<StrategicCellId>> boards,string digest)
    {
        Surface=surface; PhysicalIdentity=physical; RegionalTopology=regions;
        Boards=boards; Sha256Hex=digest;
        _physicalGeometry=new(()=>{using var timing=SuefPreparationProfiler.Measure("lazy.physical_geometry");return StrategicSphericalGeometryGenerator.Generate(surface.Source.World.PhysicalTopology);});
        _regionalGeometry=new(()=>StrategicSphericalGeometryGenerator.Generate(regions));
        _naturalEnergy=new(()=>SuefNaturalEnergyGeography.Generate(Surface,PhysicalGeometry));
    }

    /// <summary>Compute from the actual surface and canonical regional
    /// topology, never from caller-selected membership rows or digest.
    /// Execute once per prepared session, not per seller or turn.</summary>
    public static SuefPreparedWorldGeography Prepare(SuefRetentionIntegratedCandidate surface,
        GoldbergParameters regionalParameters)
    {
        ArgumentNullException.ThrowIfNull(surface);
        var fine=surface.Source.World.PhysicalTopology;
        if (!regionalParameters.IsValid ||
            regionalParameters.StrategicCellCount>=fine.Parameters.StrategicCellCount)
            throw new ArgumentException("SUEF regions must be coarser than physical geography.",nameof(regionalParameters));
        SuefPhysicalGeographyIdentity physical;
        using(SuefPreparationProfiler.Measure("donor.physical_signature"))
            physical=SuefPhysicalGeographySignature.Compute(surface);
        StrategicTopology regions;
        using(SuefPreparationProfiler.Measure("donor.regional_topology"))
            regions=GoldbergStrategicTopologyGenerator.Generate(regionalParameters);
        IReadOnlyDictionary<StrategicCellId,IReadOnlyList<StrategicCellId>> boards;
        using(SuefPreparationProfiler.Measure("donor.regional_boards"))
            boards=SuefGeometricIncidenceProbe.BoardTiles(fine,regions,regions.Cells.Select(c=>c.Id).ToArray());
        if (boards.Count!=regions.Cells.Count || boards.Values.Any(b=>b.Count==0) ||
            boards.Values.SelectMany(b=>b).Distinct().Count()!=fine.Cells.Count)
            throw new InvalidOperationException("Incomplete positive-area regional coverage.");

        using var digestTiming=SuefPreparationProfiler.Measure("donor.regional_signature");
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void U(ulong value)
        {
            Span<byte> bytes=stackalloc byte[8];
            BinaryPrimitives.WriteUInt64BigEndian(bytes,value);
            hash.AppendData(bytes);
        }
        U(0x53554546574C4431UL); // SUEFWLD1
        U(SignatureFormatVersion);
        U((ulong)physical.FormatVersion);
        hash.AppendData(Convert.FromHexString(physical.Sha256Hex));
        U((ulong)regionalParameters.M); U((ulong)regionalParameters.N);
        U((ulong)regions.Cells.Count); U((ulong)regions.Edges.Count); U((ulong)regions.Vertices.Count);
        foreach(var region in regions.Cells)
        {
            U(region.Id.Value);
            U((ulong)region.AdjacentCellIds.Count);
            foreach(var id in region.AdjacentCellIds) U(id.Value);
            U((ulong)region.IncidentEdgeIds.Count);
            foreach(var id in region.IncidentEdgeIds) U(id.Value);
            U((ulong)region.IncidentVertexIds.Count);
            foreach(var id in region.IncidentVertexIds) U(id.Value);
            var members=boards[region.Id];
            U((ulong)members.Count);
            foreach(var tile in members.OrderBy(id=>id.Value)) U(tile.Value);
        }
        foreach(var edge in regions.Edges)
        {
            U(edge.Id.Value);
            U((ulong)edge.IncidentCellIds.Count);
            foreach(var id in edge.IncidentCellIds) U(id.Value);
            U((ulong)edge.IncidentVertexIds.Count);
            foreach(var id in edge.IncidentVertexIds) U(id.Value);
        }
        foreach(var vertex in regions.Vertices)
        {
            U(vertex.Id.Value);
            U((ulong)vertex.IncidentCellIds.Count);
            foreach(var id in vertex.IncidentCellIds) U(id.Value);
        }
        return new(surface,physical,regions,boards,Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant());
    }
}
