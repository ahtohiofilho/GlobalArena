using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTerritorialMarginalWorker(PhysicalWorkerId Worker,CommodityId Item,ulong GoodsMicro,ulong TechnicalOutputMicro);
internal sealed record SuefTerritorialMarginalItem(CommodityId Item,ulong DemandMicro,ulong BeforeSupplyMicro,
    ulong AfterSupplyMicro,BigInteger GrossDeltaMicroSquared);
internal sealed record SuefTerritorialMarginalReading(IReadOnlyList<SuefTerritorialMarginalWorker> Before,
    IReadOnlyList<SuefTerritorialMarginalWorker> After,IReadOnlyList<SuefTerritorialMarginalItem> Items,int QuoteCount)
{
    internal BigInteger GrossDeltaMicroSquared=>Items.Aggregate(BigInteger.Zero,(sum,row)=>sum+row.GrossDeltaMicroSquared);
}

internal sealed record SuefTerritorialActivityAlternative(PhysicalWorkerOccupation Role,CommodityId Item,
    SuefTerritorialMarginalReading Reading)
{
    internal bool IsAdmissible(PhysicalWorkerId worker)=>Reading.After.Any(w=>w.Worker==worker && w.GoodsMicro>0UL);
}
internal sealed record SuefTerritorialActivityRanking(IReadOnlyList<SuefTerritorialActivityAlternative> Alternatives,
    SuefTerritorialActivityAlternative? Improvement,int QuoteCount);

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
        if(!demand.Commodities.Contains(item))throw new ArgumentException("Unconfigured commodity.");
        FoundationTerritorialProductionPolicy.Target(node,role,item);
        var prepared=Prepare(opening,primary,projection,demand,owner,node,worker,maxQuotes,installed);
        var candidate=prepared.Candidate(role,item);
        int work=checked(prepared.Incumbent.Length+candidate.Length);
        if(work>maxQuotes)throw new InvalidOperationException("Territorial quote budget exceeded.");
        return prepared.Read(prepared.Project(prepared.Incumbent),prepared.Project(candidate),work);
    }

    // One stationary baseline, including an entirely idle market.
    // No synthetic occupation or duplicate technical quote is needed.
    internal static SuefTerritorialMarginalReading Baseline(WorldState opening,SuefPrimaryProduction primary,
        FoundationTerritorialProjection projection,FoundationActivityCommodityDemandPolicy demand,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerId worker,int maxQuotes,
        IReadOnlyDictionary<PhysicalWorkerId,CommodityId>? planned=null,
        IReadOnlyList<FoundationPhysicalPresenceDemand>? installed=null,
        IReadOnlyDictionary<PhysicalWorkerId,BigInteger>? forecastH=null)
    {
        var prepared=Prepare(opening,primary,projection,demand,owner,node,worker,maxQuotes,installed,planned,forecastH:forecastH);
        int work=prepared.Incumbent.Length;
        if(work>maxQuotes)throw new InvalidOperationException("Territorial quote budget exceeded.");
        var current=prepared.Project(prepared.Incumbent);
        return prepared.Read(current,current,work);
    }

    // One shared baseline, full explicit alternative catalog, strict
    // improvement over the unchanged assignment. Never force a switch.
    internal static SuefTerritorialActivityRanking Rank(WorldState opening,SuefPrimaryProduction primary,
        FoundationTerritorialProjection projection,FoundationActivityCommodityDemandPolicy demand,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerId worker,int maxQuotes,
        IReadOnlyList<FoundationPhysicalPresenceDemand>? installed=null,
        IReadOnlyDictionary<PhysicalWorkerId,CommodityId>? planned=null,
        PhysicalWorkerRuntimeRecord? hypothetical=null,IReadOnlyDictionary<PhysicalWorkerId,BigInteger>? forecastH=null)
    {
        var prepared=Prepare(opening,primary,projection,demand,owner,node,worker,maxQuotes,installed,planned,hypothetical,forecastH);
        var choices=primary.Crops.Values.Select(c=>(Role:PhysicalWorkerOccupation.Agriculture,Item:c))
            .Append((Role:PhysicalWorkerOccupation.Forestry,Item:primary.Wood))
            .Append((Role:PhysicalWorkerOccupation.Mining,Item:primary.Stone));
        if(primary.Minerals is not null)
            choices=choices.Concat(FoundationMineralCommodityCatalog.Commodities.Select(c=>(Role:PhysicalWorkerOccupation.Mining,Item:c)));
        var incumbent=prepared.Incumbent.SingleOrDefault(u=>u.Worker==worker);
        var alternatives=choices.Where(c=>incumbent is null || c.Role!=incumbent.Occupation || c.Item!=incumbent.Item)
            .OrderBy(c=>c.Role).ThenBy(c=>c.Item.Value).ToArray();
        int candidateCount=checked(prepared.Incumbent.Length+(incumbent is null?1:0));
        int work=checked(prepared.Incumbent.Length+alternatives.Length*candidateCount);
        if(work>maxQuotes)throw new InvalidOperationException("Territorial quote budget exceeded.");
        var before=prepared.Project(prepared.Incumbent);
        var results=new List<SuefTerritorialActivityAlternative>();
        SuefTerritorialActivityAlternative? best=null;
        foreach(var choice in alternatives)
        {
            var reading=prepared.Read(before,prepared.Project(prepared.Candidate(choice.Role,choice.Item)),candidateCount);
            var alternative=new SuefTerritorialActivityAlternative(choice.Role,choice.Item,reading);
            results.Add(alternative);
            if(alternative.IsAdmissible(worker) && reading.GrossDeltaMicroSquared.Sign>0 &&
                (best is null || reading.GrossDeltaMicroSquared>best.Reading.GrossDeltaMicroSquared))
                best=alternative;
        }
        return new(Array.AsReadOnly(results.ToArray()),best,work);
    }

    private static Prepared Prepare(WorldState opening,SuefPrimaryProduction primary,
        FoundationTerritorialProjection projection,FoundationActivityCommodityDemandPolicy demand,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerId worker,int maxQuotes,
        IReadOnlyList<FoundationPhysicalPresenceDemand>? installed,
        IReadOnlyDictionary<PhysicalWorkerId,CommodityId>? planned=null,
        PhysicalWorkerRuntimeRecord? hypothetical=null,IReadOnlyDictionary<PhysicalWorkerId,BigInteger>? forecastH=null)
    {
        primary.Require(opening,demand);
        projection.Require(node);
        if(maxQuotes<=0 || !owner.IsValid || !worker.IsValid)
            throw new ArgumentException("Require explicit owner, worker, configured commodity and positive quote budget.");
        // Full census inspection is trusted laboratory evidence only.
        var people=opening.Workers.Workers.Where(w=>w.TacticalTileId==node).ToArray();
        if(hypothetical is not null)
        {
            if(hypothetical.TacticalTileId!=node || hypothetical.Id!=worker || hypothetical.Owner!=owner ||
                hypothetical.Activity!=PhysicalWorkerActivity.Other || forecastH is null || !forecastH.ContainsKey(worker) ||
                opening.Workers.Workers.Any(w=>w.Id==worker))
                throw new ArgumentException("Require a detached idle hypothetical resident with explicit H.");
            people=people.Append(hypothetical).ToArray();
        }
        people=people.OrderBy(w=>w.Id.Value).ToArray();
        if(forecastH is not null && people.Any(w=>!forecastH.TryGetValue(w.Id,out var h) || h.Sign<0))
            throw new ArgumentException("Require nonnegative forecast H for every resident.");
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
            // Native temporal demand retains full precision across slices
            // of each worker/node/item, then rounds before summing workers.
            fixedDemand[commodity]=people.Aggregate(0UL,(sum,w)=>checked(sum+
                (ulong)((UInt128)w.DemandMultiplierMicro*values[0]/1_000_000UL)));
        }
        var installedRows=(installed??Array.Empty<FoundationPhysicalPresenceDemand>()).Where(r=>r.Node==node).ToArray();
        if(installedRows.Any(r=>r.Owner!=owner || !fixedDemand.ContainsKey(r.Commodity)) ||
            installedRows.Select(r=>(r.Owner,r.Commodity)).Distinct().Count()!=installedRows.Length)
            throw new ArgumentException("Require unique own installed demand at node.");
        foreach(var row in installedRows)
            fixedDemand[row.Commodity]=checked(fixedDemand[row.Commodity]+row.DemandMicro);

        var incumbent=people.Where(w=>w.Activity==PhysicalWorkerActivity.Producing || planned?.ContainsKey(w.Id)==true)
            .Select(w=>
            {
                if(planned is not null && planned.TryGetValue(w.Id,out var item))
                {
                    if(!fixedDemand.ContainsKey(item))throw new ArgumentException("Unconfigured planned commodity.");
                    var role=SuefLocalGrowthSurplus.Role(item);
                    FoundationTerritorialProductionPolicy.Target(node,role,item);
                    return new FoundationTerritorialProductiveUse(w.Id,owner,node,role,item,1_000_000UL);
                }
                return new FoundationTerritorialProductiveUse(w.Id,owner,node,w.Occupation!.Value,w.Commodity,1_000_000UL);
            }).ToArray();
        return new(opening,primary,projection,owner,node,worker,people.ToDictionary(w=>w.Id),fixedDemand,incumbent,forecastH);
    }

    private sealed record Prepared(WorldState Opening,SuefPrimaryProduction Primary,FoundationTerritorialProjection Projection,
        CivilizationId Owner,PhysicalTacticalTileId Node,PhysicalWorkerId Worker,
        IReadOnlyDictionary<PhysicalWorkerId,PhysicalWorkerRuntimeRecord> People,
        IReadOnlyDictionary<CommodityId,ulong> FixedDemand,FoundationTerritorialProductiveUse[] Incumbent,
        IReadOnlyDictionary<PhysicalWorkerId,BigInteger>? ForecastH)
    {
        internal FoundationTerritorialProductiveUse[] Candidate(PhysicalWorkerOccupation role,CommodityId item)=>
            Incumbent.Where(u=>u.Worker!=Worker)
                .Append(new FoundationTerritorialProductiveUse(Worker,Owner,Node,role,item,1_000_000UL))
                .OrderBy(u=>u.Worker.Value).ToArray();

        internal SuefTerritorialMarginalWorker[] Project(FoundationTerritorialProductiveUse[] uses)
        {
            var loads=FoundationTerritorialProductionLoads.FromUses(Projection.Policy,uses);
            return uses.Select(u=>
            {
                var quote=Primary.QuoteTerritorial(Opening,Owner,Node,u.Occupation,u.Item,Projection,loads);
                ulong goods=ForecastH is null
                    ? FoundationTemporalEconomicTurnProjector.ResolveProducedGoods(Opening,People[u.Worker],quote.WholeTurnOutput,u.EffortMicro)
                    : checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(quote.WholeTurnOutput,u.EffortMicro,ForecastH[u.Worker]));
                return new SuefTerritorialMarginalWorker(u.Worker,u.Item,goods,quote.WholeTurnOutput);
            }).ToArray();
        }

        internal SuefTerritorialMarginalReading Read(SuefTerritorialMarginalWorker[] before,
            SuefTerritorialMarginalWorker[] after,int work)
        {
            var oldSupply=before.GroupBy(r=>r.Item).ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,r)=>checked(sum+r.GoodsMicro)));
            var newSupply=after.GroupBy(r=>r.Item).ToDictionary(g=>g.Key,g=>g.Aggregate(0UL,(sum,r)=>checked(sum+r.GoodsMicro)));
            var items=FixedDemand.OrderBy(p=>p.Key.Value).Select(p=>
            {
                ulong old=oldSupply.GetValueOrDefault(p.Key),next=newSupply.GetValueOrDefault(p.Key);
                BigInteger Gross(ulong supply)=>FoundationLocalBaseCalendarPlanner.LocalMarginalGross(p.Value,0UL,0UL,supply);
                return new SuefTerritorialMarginalItem(p.Key,p.Value,old,next,Gross(next)-Gross(old));
            }).ToArray();
            return new(Array.AsReadOnly(before),Array.AsReadOnly(after),Array.AsReadOnly(items),work);
        }
    }
}
