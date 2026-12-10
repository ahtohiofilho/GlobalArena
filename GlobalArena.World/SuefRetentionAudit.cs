namespace GlobalArena.World;

/// <summary>Geometric exposure to a retention component at potential spill level,
/// not a measured inundated area, water balance or terrain conversion.</summary>
public readonly record struct SuefRetentionTileReading(
    PhysicalTacticalTileId Tile, SuefTerrainKind OriginalTerrain,
    StrategicVertexId Basin, int CoveredCorners, int TotalCorners,
    long PotentialDepthSumRaw, long BasinOutletFlowRaw)
{
    public bool WholeTile => CoveredCorners == TotalCorners;
    public bool AtLeastHalfCorners => 2 * CoveredCorners >= TotalCorners;
}

/// <summary>Read-only LAB-03C diagnostic. Counts each physical tile at most once,
/// even when it touches several retention components. No quotas, wetland or
/// lake activation, flow diversion, or changes to the tactical catalogue.</summary>
public static class SuefRetentionAudit
{
    public static IReadOnlyList<SuefRetentionTileReading> Generate(SuefEdgeDrainageCandidate drainage)
    {
        ArgumentNullException.ThrowIfNull(drainage);
        var world = drainage.World;
        var topology = world.PhysicalTopology;
        var outletFlows = drainage.Edges.ToDictionary(e => e.Flow.Edge, e => e.Flow.FlowRaw);
        var best = new Dictionary<PhysicalTacticalTileId, SuefRetentionTileReading>();
        foreach (var basin in drainage.Basins)
        {
            var members = basin.Vertices.ToHashSet();
            var touched = basin.Vertices
                .SelectMany(v => topology.Vertices[checked((int)v.Value - 1)].IncidentCellIds)
                .Distinct();
            foreach (var id in touched)
            {
                int i = checked((int)id.Value - 1);
                var tile = world.Tiles[i];
                if (tile.SurfaceCandidate != FoundationFineSurfaceKind.Land) continue;
                long depth = checked(basin.SpillLevelSumRaw - 2L * tile.ElevationRaw);
                if (depth <= 0) continue;
                var corners = topology.Cells[i].IncidentVertexIds;
                int covered = corners.Count(members.Contains);
                if (covered == 0) continue;
                var reading = new SuefRetentionTileReading(tile.Id, tile.TerrainCandidate,
                    basin.Id, covered, corners.Count, depth, outletFlows[basin.OutletEdge]);
                // Keep the strongest corner coverage, then depth, then stable
                // ID. Never combine corners belonging to different components.
                if (!best.TryGetValue(tile.Id, out var prior) ||
                    reading.CoveredCorners > prior.CoveredCorners ||
                    (reading.CoveredCorners == prior.CoveredCorners &&
                        (reading.PotentialDepthSumRaw > prior.PotentialDepthSumRaw ||
                         (reading.PotentialDepthSumRaw == prior.PotentialDepthSumRaw &&
                          reading.Basin.Value < prior.Basin.Value))))
                    best[tile.Id] = reading;
            }
        }
        return Array.AsReadOnly(best.Values.OrderBy(r => r.Tile.FineStrategicCellId.Value).ToArray());
    }
}
