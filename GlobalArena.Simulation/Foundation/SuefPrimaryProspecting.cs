using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Natural whole-turn reference only: not realized yield, price, admission,
// construction quote or a guarantee of income. Use the bound projection,
// never a second geography model or a hypothetical market.
internal sealed record SuefPrimaryProspect(PhysicalTacticalTileId Tile,CommodityId BestCrop,
    ulong CropMicro,ulong WoodMicro,ulong StoneMicro);

internal static class SuefPrimaryProspecting
{
    internal static IReadOnlyList<SuefPrimaryProspect> Read(WorldState opening,
        SuefPrimaryProduction primary,CivilizationId owner,PhysicalWorkerId worker,
        IReadOnlyList<PhysicalTacticalTileId> admittedMoves)
    {
        var person=opening.Workers.Workers.SingleOrDefault(w=>w.Id==worker&&w.Owner==owner);
        if(person?.TacticalTileId is not { } local)return Array.Empty<SuefPrimaryProspect>();
        // Caller is the owner-scoped session and supplies only its current
        // native move choices. No arbitrary target parameter is exposed.
        var known=opening.SuefExploration!.KnownByOwner(owner).ToHashSet();
        var sites=admittedMoves.Append(local).Distinct().Where(known.Contains)
            .OrderBy(t=>t.FineStrategicCellId.Value);
        var rows=new List<SuefPrimaryProspect>();
        foreach(var site in sites)rows.Add(ReadSite(primary,site));
        return rows.AsReadOnly();
    }

    // Caller must authorize the disclosed site before reading. Reuse the
    // same geographic reference as worker prospecting; no market forecast.
    internal static SuefPrimaryProspect ReadSite(SuefPrimaryProduction primary,PhysicalTacticalTileId site)
    {
        var crop=primary.Crops.Values.Select(item=>primary.Quote(site,PhysicalWorkerOccupation.Agriculture,item))
            .OrderByDescending(q=>q.WholeTurnOutput).ThenBy(q=>q.Commodity.Value).First();
        return new(site,crop.Commodity,crop.WholeTurnOutput,
            primary.Quote(site,PhysicalWorkerOccupation.Forestry,primary.Wood).WholeTurnOutput,
            primary.Quote(site,PhysicalWorkerOccupation.Mining,primary.Stone).WholeTurnOutput);
    }
}
