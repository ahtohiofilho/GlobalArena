using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTerritorialMarginalWorker(PhysicalWorkerId Worker,CommodityId Item,ulong GoodsMicro);
internal sealed record SuefTerritorialMarginalItem(CommodityId Item,ulong DemandMicro,ulong BeforeSupplyMicro,
    ulong AfterSupplyMicro,BigInteger GrossDeltaMicroSquared);
internal sealed record SuefTerritorialMarginalReading(IReadOnlyList<SuefTerritorialMarginalWorker> Before,
    IReadOnlyList<SuefTerritorialMarginalWorker> After,IReadOnlyList<SuefTerritorialMarginalItem> Items,int QuoteCount)
{
    internal BigInteger GrossDeltaMicroSquared=>Items.Aggregate(BigInteger.Zero,(sum,row)=>sum+row.GrossDeltaMicroSquared);
}

// Detached single-node conditional comparison. No global market solution,
// hidden-information admission, automatic orders, or financial forecast.
internal static class SuefTerritorialLocalMarginal
{
    internal static SuefTerritorialMarginalReading Compare(WorldState opening,SuefPrimaryProduction primary,
        FoundationTerritorialProjection projection,FoundationActivityCommodityDemandPolicy demand,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerId worker,
        PhysicalWorkerOccupation role,CommodityId item,int maxQuotes,
        IReadOnlyList<FoundationPhysicalPresenceDemand>? installed=null)
    {
        primary.Require(opening,demand);
        projection.Require(node);
        if(maxQuotes<=0 || !owner.IsValid || !worker.IsValid || !demand.Commodities.Contains(item))
            throw new ArgumentException("Require explicit owner, worker, configured commodity and positive quote budget.");
        FoundationTerritorialProductionPolicy.Target(node,role,item);
        // Full census inspection is trusted laboratory evidence only.
        var people=opening.Workers.Workers.Where(w=>w.TacticalTileId==node).OrderBy(w=>w.Id.Value).ToArray();
        if(people.Length==0 || people.Any(w=>w.Owner!=owner ||
            w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)) ||
            opening.EdgeTravels.Pending.Count!=0 || !people.Any(w=>w.Id==worker))
            throw new InvalidOperationException("Require an own stationary single-owner node without carried journeys.");
        var fixedDemand=new Dictionary<CommodityId,ulong>();
        foreach(var commodity in demand.Commodities)
        {
            var values=Enum.GetValues<FoundationPhysicalDemandProfile>()
                .Select(p=>demand.IntensityMicroPerWorker(p,commodity)).Distinct().ToArray();
            if(values.Length!=1 || values[0]==0UL)
                throw new InvalidOperationException("Require positive occupation-independent demand.");
            fixedDemand[commodity]=people.Aggregate(0UL,(sum,w)=>checked(sum+
                (ulong)((UInt128)w.DemandMultiplierMicro*values[0]/1_000_000UL)));
        }
        var installedRows=(installed??Array.Empty<FoundationPhysicalPresenceDemand>()).Where(r=>r.Node==node).ToArray();
        if(installedRows.Any(r=>r.Owner!=owner || !fixedDemand.ContainsKey(r.Commodity)) ||
            installedRows.Select(r=>(r.Owner,r.Commodity)).Distinct().Count()!=installedRows.Length)
            throw new ArgumentException("Require unique own installed demand at node.");
        foreach(var row in installedRows)
            fixedDemand[row.Commodity]=checked(fixedDemand[row.Commodity]+row.DemandMicro);

        var incumbent=people.Where(w=>w.Activity==PhysicalWorkerActivity.Producing)
            .Select(w=>new FoundationTerritorialProductiveUse(w.Id,owner,node,w.Occupation!.Value,w.Commodity,1_000_000UL)).ToArray();
        var candidate=incumbent.Where(u=>u.Worker!=worker)
            .Append(new FoundationTerritorialProductiveUse(worker,owner,node,role,item,1_000_000UL))
            .OrderBy(u=>u.Worker.Value).ToArray();
        int work=checked(incumbent.Length+candidate.Length);
        if(work>maxQuotes)throw new InvalidOperationException("Territorial quote budget exceeded.");
        var byId=people.ToDictionary(w=>w.Id);
        SuefTerritorialMarginalWorker[] Project(FoundationTerritorialProductiveUse[] uses)
        {
            var loads=FoundationTerritorialProductionLoads.FromUses(projection.Policy,uses);
            return uses.Select(u=>
            {
                var quote=primary.QuoteTerritorial(opening,owner,node,u.Occupation,u.Item,projection,loads);
                ulong goods=FoundationTemporalEconomicTurnProjector.ResolveProducedGoods(opening,byId[u.Worker],
                    quote.WholeTurnOutput,u.EffortMicro);
                return new SuefTerritorialMarginalWorker(u.Worker,u.Item,goods);
            }).ToArray();
        }
        var before=Project(incumbent);
        var after=Project(candidate);
        ulong Sum(IEnumerable<SuefTerritorialMarginalWorker> rows,CommodityId commodity)=>
            rows.Where(r=>r.Item==commodity).Aggregate(0UL,(sum,r)=>checked(sum+r.GoodsMicro));
        var items=fixedDemand.OrderBy(p=>p.Key.Value).Select(p=>
        {
            ulong old=Sum(before,p.Key),next=Sum(after,p.Key);
            BigInteger Gross(ulong supply)=>FoundationLocalBaseCalendarPlanner.LocalMarginalGross(p.Value,0UL,0UL,supply);
            return new SuefTerritorialMarginalItem(p.Key,p.Value,old,next,Gross(next)-Gross(old));
        }).ToArray();
        return new(Array.AsReadOnly(before),Array.AsReadOnly(after),Array.AsReadOnly(items),work);
    }
}
