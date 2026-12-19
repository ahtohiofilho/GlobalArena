namespace GlobalArena.World;

public readonly record struct SuefRetentionProjectionProfile(long BaseLossPerTileRaw,
    long MinimumLakeDepthSumRaw);

public readonly record struct SuefRetentionBasinProjection(StrategicVertexId Basin,
    long LocalSupplyRaw, long LossProxyRaw, long FloorSumRaw, long SpillLevelSumRaw,
    long CandidateLevelSumRaw);

public readonly record struct SuefRetentionTerrainProposal(PhysicalTacticalTileId Tile,
    StrategicVertexId Basin, SuefTerrainKind OriginalTerrain, SuefTerrainKind ProposedTerrain,
    long CandidateDepthSumRaw);

/// <summary>LAB-03D: hypothetical, discrete terrain replacements for calibration.
/// Not an activated physical surface, actual water balance, or revised river graph.
/// </summary>
public sealed class SuefRetentionProjection
{
    public IReadOnlyList<SuefRetentionBasinProjection> Basins { get; }
    public IReadOnlyList<SuefRetentionTerrainProposal> Proposals { get; }

    private SuefRetentionProjection(SuefRetentionBasinProjection[] basins,
        SuefRetentionTerrainProposal[] proposals)
    {
        Basins = Array.AsReadOnly(basins);
        Proposals = Array.AsReadOnly(proposals);
    }

    // Conservative local contribution only: remove all upstream inflow from
    // each B.2 outlet flow. This avoids repeatedly using the same water in
    // downstream components. It deliberately ignores imported water for now.
    public static SuefRetentionProjection Generate(SuefEdgeDrainageCandidate drainage,
        SuefRetentionProjectionProfile profile, bool atSpill=false,IReadOnlyDictionary<StrategicVertexId,long>? equilibriumLevels=null)
    {
        ArgumentNullException.ThrowIfNull(drainage);
        if (profile.BaseLossPerTileRaw <= 0 || profile.MinimumLakeDepthSumRaw <= 0)
            throw new ArgumentOutOfRangeException(nameof(profile));
        var world = drainage.World;
        var basinByVertex = drainage.Basins.SelectMany(b => b.Vertices.Select(v => (Vertex: v, Basin: b.Id)))
            .ToDictionary(x => x.Vertex, x => x.Basin);
        var incoming = new Dictionary<StrategicVertexId, long>();
        foreach (var edge in drainage.Edges)
        {
            var f = edge.Flow;
            if (!basinByVertex.TryGetValue(f.To, out var target)) continue;
            if (basinByVertex.TryGetValue(f.From, out var source) && source == target) continue;
            incoming[target] = checked(incoming.GetValueOrDefault(target) + f.FlowRaw);
        }
        var outlet = drainage.Edges.ToDictionary(e => e.Flow.Edge, e => e.Flow.FlowRaw);
        var eligible = SuefRetentionAudit.Generate(drainage)
            .Where(r => r.AtLeastHalfCorners).ToLookup(r => r.Basin);
        var basins = new List<SuefRetentionBasinProjection>();
        var proposals = new List<SuefRetentionTerrainProposal>();
        foreach (var basin in drainage.Basins.OrderBy(b => b.Id.Value))
        {
            long supply = checked(outlet[basin.OutletEdge] - incoming.GetValueOrDefault(basin.Id));
            if (supply < 0) throw new InvalidOperationException("Negative local basin supply.");
            var rows = eligible[basin.Id].ToArray();
            if (rows.Length == 0) continue;
            long floor = checked(basin.SpillLevelSumRaw - rows.Max(r => r.PotentialDepthSumRaw));
            long loss = 0;
            foreach (var r in rows)
            {
                var t = world.Tiles[checked((int)r.Tile.FineStrategicCellId.Value - 1)];
                // One common baseline dissipation proxy, higher in warm
                // climates; no terrain-family quota or real evaporation units.
                loss = checked(loss + profile.BaseLossPerTileRaw +
                    (long)((Int128)profile.BaseLossPerTileRaw * Math.Max(0L, t.TemperatureRaw) /
                        FoundationThermalRunoff.Scale));
            }
            long level = equilibriumLevels is not null?equilibriumLevels.GetValueOrDefault(basin.Id,floor):atSpill?basin.SpillLevelSumRaw:checked(floor + (long)(((Int128)basin.SpillLevelSumRaw - floor) * supply /
                ((Int128)supply + loss)));
            basins.Add(new(basin.Id, supply, loss, floor, basin.SpillLevelSumRaw, level));
            foreach (var r in rows)
            {
                var t = world.Tiles[checked((int)r.Tile.FineStrategicCellId.Value - 1)];
                long depth = checked(level - 2L * t.ElevationRaw);
                var proposed = Classify(r, t.TemperatureRaw, depth, profile.MinimumLakeDepthSumRaw);
                if (proposed != r.OriginalTerrain)
                    proposals.Add(new(r.Tile, basin.Id, r.OriginalTerrain, proposed, depth));
            }
        }
        return new(basins.ToArray(), proposals.OrderBy(p => p.Tile.FineStrategicCellId.Value).ToArray());
    }

    // Only generation-time projection. Partial coverage never creates a lake.
    // Existing frozen-land and mountain precedence is preserved for wetlands.
    public static SuefTerrainKind Classify(SuefRetentionTileReading reading, long temperatureRaw,
        long depthSumRaw, long minimumLakeDepthSumRaw)
    {
        if (minimumLakeDepthSumRaw <= 0) throw new ArgumentOutOfRangeException(nameof(minimumLakeDepthSumRaw));
        if (!reading.AtLeastHalfCorners || depthSumRaw <= 0 ||
            SuefTerrainClassifier.Surface(reading.OriginalTerrain) != FoundationFineSurfaceKind.Land)
            return reading.OriginalTerrain;
        if (reading.WholeTile && depthSumRaw >= minimumLakeDepthSumRaw)
            return temperatureRaw <= FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw
                ? SuefTerrainKind.FrozenWater : SuefTerrainKind.OpenWater;
        if (temperatureRaw <= SuefTerrainClassifier.FrozenLandTemperatureRaw ||
            reading.OriginalTerrain is SuefTerrainKind.RockyMountain or SuefTerrainKind.FrozenMountain)
            return reading.OriginalTerrain;
        return SuefTerrainKind.Wetland;
    }
}
