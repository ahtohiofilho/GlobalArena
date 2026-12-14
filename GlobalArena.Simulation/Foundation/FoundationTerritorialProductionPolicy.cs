using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Explicit candidate pressure-pool mapping, distinct from economic prices
// and capital title. Contribution and exposure may differ. No default host
// selection or hidden geography inspection.
internal sealed record FoundationTerritorialActivityProfile(CommodityId Item,
    uint ContributionMicro,uint ExposureMicro);

internal sealed class FoundationTerritorialProductionPolicy
{
    private readonly IReadOnlyDictionary<CommodityId,FoundationTerritorialActivityProfile> _profiles;

    internal FoundationTerritorialProductionPolicy(IEnumerable<FoundationTerritorialActivityProfile> profiles)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        var rows=profiles.ToArray();
        if(rows.Length!=20 || rows.Any(p=>p is null || !p.Item.IsValid ||
            p.ContributionMicro>1_000_000U || p.ExposureMicro>1_000_000U) ||
            !rows.Select(p=>p.Item.Value).OrderBy(v=>v).SequenceEqual(Enumerable.Range(1,20).Select(v=>(uint)v)))
            throw new ArgumentException("Require every canonical primary commodity and explicit contribution/exposure fractions.");
        _profiles=rows.ToDictionary(p=>p.Item);
    }

    // Explicit laboratory hypothesis, not the default policy of any recipe.
    // Stone is surface-intensive; all mineral extraction retains some
    // surface footprint. No distinction by mining method until justified.
    internal static FoundationTerritorialProductionPolicy SurfaceCandidate()=>
        new(Enumerable.Range(1,20).Select(i=>new FoundationTerritorialActivityProfile(
            new CommodityId((uint)i),i<=8?1_000_000U:250_000U,i<=8?1_000_000U:250_000U)));

    internal FoundationTerritorialActivityProfile For(CommodityId item)=>_profiles.TryGetValue(item,out var profile)?
        profile:throw new ArgumentException("Unknown territorial production commodity.",nameof(item));

    internal static FoundationProductiveTarget Target(PhysicalTacticalTileId node,PhysicalWorkerOccupation occupation,CommodityId item)
    {
        if(!node.IsValid || !item.IsValid)throw new ArgumentException("Require typed productive node and commodity.");
        return item.Value switch
        {
            1U when occupation==PhysicalWorkerOccupation.Forestry=>new(node,FoundationProductiveActivity.Forestry),
            2U when occupation==PhysicalWorkerOccupation.Mining=>new(node,FoundationProductiveActivity.Mining),
            >=3U and <=8U when occupation==PhysicalWorkerOccupation.Agriculture=>new(node,FoundationProductiveActivity.Agriculture),
            >=9U and <=20U when occupation==PhysicalWorkerOccupation.Mining &&
                FoundationMineralCommodityCatalog.TryGetMineral(item,out var mineral)=>new(node,FoundationProductiveActivity.Mining,mineral),
            _=>throw new ArgumentException("Commodity and productive occupation must match canonical primary activity.")
        };
    }
}
