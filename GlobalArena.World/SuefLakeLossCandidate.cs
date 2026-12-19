namespace GlobalArena.World;

public readonly record struct SuefLakeTileLossReading(PhysicalTacticalTileId Tile,
    SuefTerrainKind Terrain, long TemperatureRaw, long RequestedLossRaw);

/// <summary>LAB-03H: compare climate-sensitive lake-surface loss requests on
/// a fixed LAB-03E footprint. This is not a calibrated evaporation law or
/// a self-consistent lake-level equilibrium. Never changes original terrain.</summary>
public sealed class SuefLakeLossCandidate
{
    public long CoefficientRaw { get; }
    public IReadOnlyList<SuefLakeTileLossReading> Tiles { get; }
    public IReadOnlyDictionary<StrategicVertexId, long> Requests { get; }
    public SuefConservativeFlowCandidate Flow { get; }
    public long TotalRequestedLossRaw { get; }

    internal SuefLakeLossCandidate(long coefficient, SuefLakeTileLossReading[] tiles,
        Dictionary<StrategicVertexId, long> requests, SuefConservativeFlowCandidate flow)
    {
        CoefficientRaw = coefficient;
        Tiles = Array.AsReadOnly(tiles);
        Requests = new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicVertexId, long>(requests);
        Flow = flow;
        TotalRequestedLossRaw = tiles.Sum(t => t.RequestedLossRaw);
        if (TotalRequestedLossRaw != requests.Values.Sum() ||
            Flow.TotalAppliedLossRaw > TotalRequestedLossRaw)
            throw new InvalidOperationException("Lake loss request allocation mismatch.");
    }

    // Use the existing thermal response at full moisture as a dimensionless
    // thermal availability proxy, not a physical evaporation or moisture law.
    // A coefficient of Scale requests at most Scale runoff units per tile.
    // Frozen-water loss is excluded provisionally; sublimation is not modeled.
    public static long TileDemand(SuefTerrainKind terrain, long temperatureRaw, long coefficientRaw)
    {
        if (coefficientRaw < 0) throw new ArgumentOutOfRangeException(nameof(coefficientRaw));
        if (temperatureRaw < -FoundationThermalRunoff.Scale ||
            temperatureRaw > FoundationThermalRunoff.Scale)
            throw new ArgumentOutOfRangeException(nameof(temperatureRaw));
        if (terrain != SuefTerrainKind.OpenWater) return 0;
        long thermal = FoundationThermalRunoff.LiquidRaw(FoundationThermalRunoff.Scale,
            temperatureRaw, FoundationThermalRunoffProfile.R243Q);
        return checked((long)((Int128)coefficientRaw * thermal / FoundationThermalRunoff.Scale));
    }

    public static IReadOnlyList<SuefLakeLossCandidate> Generate(SuefEdgeDrainageCandidate drainage,
        SuefRetentionProjectionProfile geometryProfile, IReadOnlyList<long> coefficients)
    {
        ArgumentNullException.ThrowIfNull(drainage);
        ArgumentNullException.ThrowIfNull(coefficients);
        if (coefficients.Any(c => c < 0))
            throw new ArgumentOutOfRangeException(nameof(coefficients));
        return GenerateForGeometry(drainage,SuefRetentionTopologyAudit.Generate(drainage,geometryProfile),coefficients,false);
    }

    internal static IReadOnlyList<SuefLakeLossCandidate> GenerateForGeometry(SuefEdgeDrainageCandidate drainage,
        SuefRetentionTopologyAudit audit,IReadOnlyList<long> coefficients,bool atBasinOutlet)
    {
        if(coefficients.Any(c=>c<0))throw new ArgumentOutOfRangeException(nameof(coefficients));
        var world=drainage.World;
        var topology=world.PhysicalTopology;
        var outlets=atBasinOutlet?drainage.Basins.ToDictionary(b=>b.Id,b=>b.OutletFrom):null;
        var footprint = audit.Geometry.Where(g => SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain))
            .ToArray();
        var results = new List<SuefLakeLossCandidate>(coefficients.Count);
        foreach (long coefficient in coefficients)
        {
            var tiles = new List<SuefLakeTileLossReading>(footprint.Length);
            var requests = new Dictionary<StrategicVertexId, long>();
            foreach (var g in footprint)
            {
                var id = g.Previous.Tile;
                int index = checked((int)id.FineStrategicCellId.Value - 1);
                var tile = world.Tiles[index];
                long demand = TileDemand(g.RefinedTerrain, tile.TemperatureRaw, coefficient);
                tiles.Add(new(id, g.RefinedTerrain, tile.TemperatureRaw, demand));

                if(outlets is not null)
                {
                    // Aggregate lake loss once at its basin exit, after
                    // all internal water and upstream contributions arrive.
                    // This does not create a second discharge path.
                    var outlet=outlets[g.Previous.Basin];
                    if(demand>0)requests[outlet]=checked(requests.GetValueOrDefault(outlet)+demand);
                    continue;
                }

                // Allocate each tile's demand exactly once. Canonical
                // corner order and remainder preserve integer totals.
                var corners = topology.Cells[index].IncidentVertexIds.OrderBy(v => v.Value).ToArray();
                long quotient = demand / corners.Length, remainder = demand % corners.Length;
                for (int j = 0; j < corners.Length; j++)
                {
                    long share = quotient + (j < remainder ? 1L : 0L);
                    if (share == 0) continue;
                    var v = corners[j];
                    requests[v] = checked(requests.GetValueOrDefault(v) + share);
                }
            }
            var flow = SuefConservativeFlowCandidate.Generate(drainage, requests);
            results.Add(new(coefficient, tiles.ToArray(), requests, flow));
        }
        return Array.AsReadOnly(results.ToArray());
    }
}
