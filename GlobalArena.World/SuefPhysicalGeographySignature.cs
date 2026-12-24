using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GlobalArena.World;

/// <summary>Detached physical identity only, independent of regional
/// aggregation. Not RuntimeWorldBinding, a save version or a signed
/// economic snapshot. Version 1 binds the actual LAB terrain and runoff
/// fields, topology, retention profile and final surface.</summary>
public sealed record SuefPhysicalGeographyIdentity(
    int FormatVersion, string Sha256Hex, GoldbergParameters PhysicalParameters,
    ulong Seed, int TileCount);

public static class SuefPhysicalGeographySignature
{
    public const int CurrentFormatVersion = 1;
    public const int VolcanicFormatVersion = 2;
    public const int ContinuousFormatVersion = 3;

    /// <summary>Compute once per immutable physical surface. Do not call
    /// per seller, route or economic close. Regional membership, dynamic
    /// knowledge, capital, mineral projection and logistics policy need
    /// separate binding; they are not implied by this digest.</summary>
    public static SuefPhysicalGeographyIdentity Compute(SuefRetentionIntegratedCandidate surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        var drainage = surface.Source;
        var world = drainage.World;
        var topology = world.PhysicalTopology;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void U(ulong value)
        {
            Span<byte> bytes = stackalloc byte[8];
            BinaryPrimitives.WriteUInt64BigEndian(bytes, value);
            hash.AppendData(bytes);
        }
        void S(long value) => U(unchecked((ulong)value));
        // Distinct domain from every existing worldgen/runtime format.
        U(0x5355454650485931UL); // SUEFPHY1
        int version=drainage.UsesSampledBoundaries?ContinuousFormatVersion:
            world.Volcanism is null?CurrentFormatVersion:VolcanicFormatVersion;
        U((ulong)version);
        U(world.Seed);
        S(topology.Parameters.M); S(topology.Parameters.N);
        S(world.SeaLevelRaw);
        S(surface.GeometryProfile.BaseLossPerTileRaw);
        S(surface.GeometryProfile.MinimumLakeDepthSumRaw);
        S(surface.Loss.CoefficientRaw);
        S(topology.Cells.Count); S(topology.Edges.Count); S(topology.Vertices.Count);
        if (world.Tiles.Count != topology.Cells.Count)
            throw new InvalidOperationException("Incomplete physical field.");
        for (int i = 0; i < topology.Cells.Count; i++)
        {
            var cell = topology.Cells[i];
            var tile = world.Tiles[i];
            if (cell.Id.Value != (ulong)i + 1UL ||
                tile.Id != new PhysicalTacticalTileId(topology.Parameters, cell.Id))
                throw new InvalidOperationException("Noncanonical physical tile identity.");
            U(cell.Id.Value);
            // Preserve actual incidence ordering: integer runoff remainders
            // may depend on the order, not just the unordered membership.
            S(cell.AdjacentCellIds.Count);
            foreach (var id in cell.AdjacentCellIds) U(id.Value);
            S(cell.IncidentEdgeIds.Count);
            foreach (var id in cell.IncidentEdgeIds) U(id.Value);
            S(cell.IncidentVertexIds.Count);
            foreach (var id in cell.IncidentVertexIds) U(id.Value);
            S(tile.ElevationRaw); S(tile.MoistureRaw);
            S(tile.TemperatureRaw); S(tile.ReliefRaw);
            U((ulong)tile.TerrainCandidate); U((ulong)tile.SurfaceCandidate);
            U((ulong)surface.TerrainAt(cell.Id)); U((ulong)surface.SurfaceAt(cell.Id));
        }
        foreach (var edge in topology.Edges)
        {
            U(edge.Id.Value);
            S(edge.IncidentCellIds.Count);
            foreach (var id in edge.IncidentCellIds) U(id.Value);
            S(edge.IncidentVertexIds.Count);
            foreach (var id in edge.IncidentVertexIds) U(id.Value);
        }
        foreach (var vertex in topology.Vertices)
        {
            U(vertex.Id.Value);
            S(vertex.IncidentCellIds.Count);
            foreach (var id in vertex.IncidentCellIds) U(id.Value);
        }
        S(drainage.SpillLevelsSumRaw.Count);
        foreach (var row in drainage.SpillLevelsSumRaw.OrderBy(p => p.Key.Value))
        {
            U(row.Key.Value); S(row.Value);
        }
        S(drainage.Edges.Count);
        foreach (var row in drainage.Edges.OrderBy(e => e.Flow.Edge.Value))
        {
            U(row.Flow.Edge.Value); U(row.Flow.From.Value);
            U(row.Flow.To.Value); S(row.Flow.FlowRaw);
        }
        S(surface.Edges.Count);
        foreach (var row in surface.Edges.OrderBy(e => e.Residual.Edge.Value))
        {
            U(row.Residual.Edge.Value); U(row.Residual.From.Value);
            U(row.Residual.To.Value); S(row.Residual.FlowRaw); U((ulong)row.Role);
        }
        S(drainage.TotalLiquidRunoffRaw); S(drainage.CoastalRunoffRaw);
        S(surface.Loss.TotalRequestedLossRaw); S(surface.Loss.Flow.TotalAppliedLossRaw);
        S(surface.Loss.Flow.CoastalRunoffRaw);
        if(world.Volcanism is { } volcanic)
        {
            U(0x564F4C43414E4F31UL); // VOLCANO1
            S(FoundationPlanetaryVolcanism.AlgorithmVersion);
            if(volcanic.Field.UsesGeologicalHistory)U(0x47454F4849535431UL); // GEOHIST1, opt-in only
            S(volcanic.Field.Foci.Count);
            foreach(var f in volcanic.Field.Foci)
            {
                U((ulong)f.Origin);S(f.Chain);S(f.Ordinal);S(f.X);S(f.Y);S(f.Z);
                S(f.AgeMicro);S(f.RadiusMicro);S(f.PeakUpliftRaw);S(f.HeatMicro);S(f.SubsidenceRaw);
            }
            S(volcanic.UpliftRaw.Count);
            for(int i=0;i<volcanic.UpliftRaw.Count;i++)
            {S(volcanic.UpliftRaw[i]);S(volcanic.DepressionRaw[i]);S(volcanic.GeothermalMicro[i]);}
        }
        if(drainage.SharedRelief is { } shared)
        {
            U(0x434F4E5447454F31UL); // CONTGEO1
            if(world.UsesConnectedOcean)U(0x4F4345414E434F31UL); // OCEANCO1
            if(world.CalibratedRelief)U(0x43414C52454C4631UL); // CALRELF1
            U((ulong)drainage.ThermalProfile);
            foreach(long h in drainage.TileLiquidRunoffRaw)S(h);
            // Only the new audit arm extends the format-3 stream; all
            // previously supported identity streams stay byte-identical.
            if(drainage.UsesGradientRunoff)
            {
                U(0x4752414452554E31UL); // GRADRUN1
                foreach(long h in drainage.VertexLocalRunoffRaw)S(h);
            }
            if(drainage.PrefersDownhill)U(0x444F574E48494C4CUL); // DOWNHILL
            if(surface.GameplayRiverCutoffRaw is long cutoff)
            {
                U(0x52495643414E4F4EUL); // RIVCANON
                S(cutoff);
                if(surface.GameplayMouthCutoffRaw is long mouth)
                {U(0x4D4F555448435554UL);S(mouth);} // MOUTHCUT
                if(surface.GameplayTributaryCutoffRaw is long tributary)
                {U(0x5452494243555431UL);S(tributary);} // TRIBCUT1
                if(surface.UsesLakeMouthAttribution)
                {
                    U(0x4C414B454D4F5531UL); // LAKEMOU1
                    S(surface.LakeMouthConnections.Count);
                    foreach(var row in surface.LakeMouthConnections.OrderBy(p=>p.Key.Value))
                    {U(row.Key.Value);U(row.Value.Lake.Value);U(row.Value.Outlet.Value);U(row.Value.MainInlet?1UL:0UL);}
                }
                if(surface.LakeCourseBoundaries is { } boundaries)
                {
                    U(0x4C414B454D4F5532UL); // LAKEMOU2
                    S(boundaries.Inlets.Count);
                    foreach(var id in boundaries.Inlets.OrderBy(id=>id.Value))U(id.Value);
                    S(boundaries.SameLakeReturns.Count);
                    foreach(var id in boundaries.SameLakeReturns.OrderBy(id=>id.Value))U(id.Value);
                }
                if(surface.LakeOceanConnection is { } connection)
                {
                    U(0x4C414B454D4F5533UL); // LAKEMOU3
                    S(connection.ConnectedLakes.Count);
                    foreach(var id in connection.ConnectedLakes.OrderBy(id=>id.Value))U(id.Value);
                    S(connection.ConnectedInlets.Count);
                    foreach(var id in connection.ConnectedInlets.OrderBy(id=>id.Value))U(id.Value);
                }
                S(surface.GameplayRivers.Count);
                foreach(var river in surface.GameplayRivers)U(river.Residual.Edge.Value);
            }
            if(surface.OverflowAtSpill)
            {
                U(0x4C414B455350494CUL); // LAKESPIL
                S(surface.OverflowLakes.Count);
                foreach(var lake in surface.OverflowLakes)
                {U(lake.Basin.Value);S(lake.LevelSumRaw);U(lake.OutletEdge.Value);U(lake.OutletFrom.Value);U(lake.OutletTo.Value);S(lake.OutletFlowRaw);}
            }
            if(surface.Equilibrium is { } equilibrium)
            {
                U(0x4C414B4551424C31UL); // LAKEQBL1
                S(equilibrium.Basins.Count);
                foreach(var r in equilibrium.Basins)
                {
                    U(r.Basin.Value);U(r.OutletEdge.Value);S(r.SpillLevelSumRaw);
                    var b=r.Balance;
                    S(b.LevelSumRaw);S(b.SupplyRaw);S(b.LossRaw);S(b.OutletRaw);
                    S(b.AreaMicro);S(b.StorageSumRaw);S(b.PotentialLossRaw);
                }
            }
            if(shared.OutletIncisions is { } cuts)
            {
                U(0x45524F53494F4E31UL); // EROSION1
                S(SuefHydrographicMaturation.ErosionScaleRaw);S(cuts.Count);
                foreach(var cut in cuts)
                {U(cut.Basin.Value);U(cut.System.Value);U(cut.Edge.Value);S(cut.MaturityMicro);S(cut.OutletFlowRaw);S(cut.CrestRaw);S(cut.BaseRaw);S(cut.DepthRaw);}
            }
            if(surface.EffectiveSoilMoisture is { } moisture)
            {
                U(0x534F494C4D4F4932UL); // SOILMOI2
                S(moisture.Count);foreach(long value in moisture)S(value);
            }
            foreach(long h in shared.VertexElevationRaw)S(h);
            foreach(var e in shared.Boundaries)
            {U(e.Id.Value);S(e.MinimumSampleRaw);S(e.MaximumSampleRaw);S(e.Quarter.HeightRaw);S(e.Midpoint.HeightRaw);S(e.ThreeQuarter.HeightRaw);}
        }
        string digest = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
        return new(version, digest, topology.Parameters, world.Seed, world.Tiles.Count);
    }

    /// <summary>Explicit verification boundary, not a per-query check.
    /// Does not confer runtime or replay authority.</summary>
    public static void RequireExact(SuefPhysicalGeographyIdentity proposed,
        SuefRetentionIntegratedCandidate surface)
    {
        ArgumentNullException.ThrowIfNull(proposed);
        if (proposed != Compute(surface))
            throw new InvalidOperationException("Foreign or altered SUEF physical identity.");
    }
}
