using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Candidate ordinary entry: select among actually viable installed uses,
// not among primitive quotes. Historic admitted selection takes priority.
// Compare existing ordinary gross proxy for eligible title holders only.
internal static class SuefInstalledOrdinarySelection
{
    internal static FoundationTileSpecialization? Choose(WorldState opening,SuefPrimaryProduction primary,
        FoundationActivityCommodityDemandPolicy demand,PhysicalTacticalTileId node,
        IReadOnlyList<PhysicalWorkerRuntimeRecord> people,IReadOnlyList<SuefTileAvailableLabor> labor,
        IEnumerable<FoundationPhysicalPresenceDemand> installed,FoundationTileSpecialization? historical)
    {
        if(labor.Count==0||!opening.ProductiveInfrastructure.IsInitialized)return null;
        SuefTileAvailableLabor[] Eligible(PhysicalWorkerOccupation role,CommodityId item)
            =>labor.Where(l=>SuefProductiveInfrastructureAdmission.Allows(opening,primary,l.Worker.Owner,node,role,item)).ToArray();
        if(historical is not null&&Eligible(historical.Occupation,historical.Item).Length>0)return historical;
        var needs=SuefTileOrdinaryAllocation.Need(demand,people,installed);
        FoundationTileSpecialization? best=null;BigInteger score=0;
        foreach(var option in SuefTileOrdinaryAllocation.PrimaryOptions(primary).OrderBy(o=>o.Role).ThenBy(o=>o.Item.Value))
        {
            var eligible=Eligible(option.Role,option.Item);
            if(eligible.Length==0)continue;
            var candidate=SuefTileOrdinaryAllocation.Choose(opening,primary,node,eligible,needs,
                allowed:new HashSet<CommodityId>{option.Item});
            if(candidate.Selection is not null&&candidate.EstimatedRevenue is { } value&&(best is null||value>score))
            {best=candidate.Selection;score=value;}
        }
        return best;
    }
}
