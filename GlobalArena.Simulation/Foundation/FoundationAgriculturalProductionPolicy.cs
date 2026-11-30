using GlobalArena.Foundation.Agriculture;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Explicit experimental whole-effort output and distinct market identities for universal land resources.</summary>
public sealed record FoundationBasicResourceProductionPolicy(CommodityId Wood, CommodityId Stone,
    ulong WoodWholeTurnOutput, ulong StoneWholeTurnOutput);

/// <summary>Immutable experimental crop output policy. One projection per signed
/// geography, explicit commodity mapping and whole-turn base yield.</summary>
public sealed class FoundationAgriculturalProductionPolicy
{
    private readonly AgriculturalGeographyProjection _projection;
    private readonly IReadOnlyDictionary<CropId, CommodityId> _items;
    private readonly GoldbergParameters _fine;
    private readonly ulong _baseYield;
    private readonly long _maxLandElevation;
    internal FoundationFineFirstPhysicalGeography Geography { get; }
    public FoundationBasicResourceProductionPolicy? BasicResources { get; }

    public FoundationAgriculturalProductionPolicy(FoundationFineFirstPhysicalGeography geography,
        PhysicalTacticalIncidenceMap incidence, IReadOnlyDictionary<CropId, CommodityId> items,
        ulong baseYieldMicro, FoundationBasicResourceProductionPolicy? basicResources = null)
    {
        ArgumentNullException.ThrowIfNull(geography);
        ArgumentNullException.ThrowIfNull(incidence);
        ArgumentNullException.ThrowIfNull(items);
        if (baseYieldMicro == 0 || geography.FineParameters != incidence.Refinement.FineParameters ||
            items.Count != CropCatalog.Count || CropCatalog.All.Any(c => !items.TryGetValue(c.Id, out var id) || !id.IsValid) ||
            items.Values.Distinct().Count() != CropCatalog.Count)
            throw new ArgumentException("Explicit distinct six-crop market mapping and compatible fine geography required.");
        _items = new System.Collections.ObjectModel.ReadOnlyDictionary<CropId, CommodityId>(new Dictionary<CropId, CommodityId>(items));
        if (basicResources is { } basic && (!basic.Wood.IsValid || !basic.Stone.IsValid ||
            basic.Wood == basic.Stone || items.Values.Contains(basic.Wood) || items.Values.Contains(basic.Stone) ||
            basic.WoodWholeTurnOutput == 0 || basic.StoneWholeTurnOutput == 0))
            throw new ArgumentException("Distinct wood and stone market identities and positive yields required.", nameof(basicResources));
        BasicResources = basicResources;
        Geography = geography;
        _baseYield = baseYieldMicro;
        _fine = geography.FineParameters;
        _maxLandElevation = geography.FineElevationRaw.Max();
        int count = geography.FineElevationRaw.Count;
        var adjacent = Enumerable.Range(0, count).Select(_ => new List<int>()).ToArray();
        foreach (var edge in incidence.FineTopology.Edges)
        {
            int a = checked((int)edge.IncidentCellIds[0].Value - 1);
            int b = checked((int)edge.IncidentCellIds[1].Value - 1);
            adjacent[a].Add(b); adjacent[b].Add(a);
        }
        var nodes = Enumerable.Range(0, count).Select(i => new AgriculturalGeographicNode(
            i + 1L, checked((int)geography.FineElevationRaw[i]), checked((int)geography.FineTemperatureRaw[i]),
            checked((int)geography.FineMoistureRaw[i]),
            geography.SurfaceAtIndex(i) == FoundationFineSurfaceKind.Land)).ToArray();
        var offsets = new int[count + 1];
        var flat = new List<int>();
        for (int i = 0; i < count; i++)
        {
            flat.AddRange(adjacent[i].OrderBy(n => n));
            offsets[i + 1] = flat.Count;
        }
        _projection = AgriculturalGeographyProjection.Build(new AgriculturalLogicalGeography(nodes, offsets, flat));
    }

    // Food attribution uses only the six crop commodities.
    public IReadOnlyCollection<CommodityId> Commodities => _items.Values.ToArray();
    internal IReadOnlyCollection<CommodityId> BasicResourceCommodities => BasicResources is { } basic
        ? new[] { basic.Wood, basic.Stone } : Array.Empty<CommodityId>();

    internal (CommodityId Commodity, ulong WholeTurnOutput) ResolveActivity(PhysicalWorkerRuntimeRecord worker,
        PhysicalTacticalTileId node, PhysicalWorkerOccupation occupation, byte? crop)
    {
        if (crop.HasValue) return Resolve(node, (CropId)crop.Value);
        if (BasicResources is { } basic && occupation is (PhysicalWorkerOccupation.Forestry or PhysicalWorkerOccupation.Mining))
        {
            if (!node.IsValid || node.FineGoldbergParameters != _fine) throw new ArgumentException("Foreign resource node.");
             return occupation == PhysicalWorkerOccupation.Forestry
                ? (basic.Wood, LimitForestryByClimate(node, basic.WoodWholeTurnOutput))
                : (basic.Stone, LimitStoneByRelief(node, basic.StoneWholeTurnOutput));
        }
        if (occupation == PhysicalWorkerOccupation.Mining)
            return (worker.Commodity, LimitStoneByRelief(node, worker.OutputMicroPerTurn));
        if (occupation == PhysicalWorkerOccupation.Forestry)
            return (worker.Commodity, LimitForestryByClimate(node, worker.OutputMicroPerTurn));
        if (occupation == PhysicalWorkerOccupation.Agriculture)
            return (worker.Commodity, LimitByClimate(node, worker.OutputMicroPerTurn));
        return (worker.Commodity, worker.OutputMicroPerTurn);
    }
    public ulong LimitStoneByRelief(PhysicalTacticalTileId node, ulong unconstrainedOutput)
    {
        if (!node.IsValid || node.FineGoldbergParameters != _fine)
            throw new ArgumentException("Foreign stone node.", nameof(node));
        int index = checked((int)node.FineStrategicCellId.Value - 1);
        if (Geography.SurfaceAtIndex(index) != FoundationFineSurfaceKind.Land) return 0UL;
        long span = _maxLandElevation - Geography.SeaLevelRaw;
        int altitude = checked((int)((Geography.FineElevationRaw[index] - Geography.SeaLevelRaw) *
            FoundationLandClimateResponse.Scale / span));
        return FoundationLandClimateResponse.LimitStoneOutput(unconstrainedOutput, altitude,
            _projection.GetSlope(index), Geography.FineTemperatureRaw[index]);
    }

    public ulong LimitForestryByClimate(PhysicalTacticalTileId node, ulong unconstrainedOutput)
    {
        if (!node.IsValid || node.FineGoldbergParameters != _fine)
            throw new ArgumentException("Foreign forestry node.", nameof(node));
        int index = checked((int)node.FineStrategicCellId.Value - 1);
        return Geography.SurfaceAtIndex(index) != FoundationFineSurfaceKind.Land ? 0UL :
            FoundationLandClimateResponse.LimitForestryOutput(unconstrainedOutput,
                Geography.FineTemperatureRaw[index], Geography.FineMoistureRaw[index]);
    }

    public ulong LimitByClimate(PhysicalTacticalTileId node, ulong unconstrainedOutput)
    {
        if (!node.IsValid || node.FineGoldbergParameters != _fine)
            throw new ArgumentException("Foreign agricultural node.", nameof(node));
        int index = checked((int)node.FineStrategicCellId.Value - 1);
        return Geography.SurfaceAtIndex(index) != FoundationFineSurfaceKind.Land ? 0UL :
            FoundationLandClimateResponse.LimitAgriculturalOutput(unconstrainedOutput, Geography.FineTemperatureRaw[index]);
    }

    public (CommodityId Commodity, ulong WholeTurnOutput) Resolve(PhysicalTacticalTileId node, CropId crop)
    {
        if (!node.IsValid || node.FineGoldbergParameters != _fine) throw new ArgumentException("Foreign crop node.");
        int index = checked((int)node.FineStrategicCellId.Value - 1);
        int score = _projection.GetSuitability(index, crop);
        ulong unconstrained = checked((ulong)((UInt128)_baseYield * (uint)score / AgriculturalSuitability.Scale));
        return (_items[crop], LimitByClimate(node, unconstrained));
    }
}
