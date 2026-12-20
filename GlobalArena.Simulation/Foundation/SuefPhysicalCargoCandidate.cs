using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Experimental relative load per unit of economic quantity, not SI
// density, commodity value or a price multiplier. The existing common
// cargo unit is retained across all physical transportation modalities.
internal static class SuefPhysicalCargoCandidate
{
    internal const string UnitCode="suef-physical-cargo-v1";
    internal static ulong LoadMicro(CommodityId item)
    {
        if(FoundationMineralCommodityCatalog.TryGetMineral(item,out var mineral))
            return mineral switch
            {
                FoundationMineralId.Gold=>100_000UL,
                FoundationMineralId.Silver=>250_000UL,
                FoundationMineralId.Copper or FoundationMineralId.Tin or FoundationMineralId.Aluminum or
                    FoundationMineralId.Lithium or FoundationMineralId.Nickel or FoundationMineralId.Uranium=>500_000UL,
                FoundationMineralId.Iron or FoundationMineralId.Coal or FoundationMineralId.PetroleumGas or
                    FoundationMineralId.Phosphate=>1_500_000UL,
                _=>throw new ArgumentOutOfRangeException(nameof(item))
            };
        return item.Value switch
        {
            1U=>1_500_000UL, // wood
            2U=>2_000_000UL, // stone
            >=3U and <=8U=>1_000_000UL, // food reference
            _=>throw new ArgumentOutOfRangeException(nameof(item))
        };
    }

    internal static FoundationCommodityCargoConversionPolicy Create(IEnumerable<CommodityId> items)
        =>new(UnitCode,items.Select(i=>new FoundationCommodityCargoConversion(i,LoadMicro(i))));
}
