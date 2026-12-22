using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTileNetworkCase(SuefTileOccupationOption? Choice,
    IReadOnlyList<SuefNetworkCommodityEstimate> Goods)
{
    internal BigInteger OperatingResultScaled=>Goods.Aggregate(BigInteger.Zero,(sum,g)=>sum+g.OperatingResultScaled);
}

/// <summary>Single-owner stationary next-close estimate under frozen
/// native paths. Reuse the existing sequential market; do not solve the
/// world or recapture routes for each option. Unchanged commodity markets
/// reuse their baseline result. No automatic order or two-close forecast.</summary>
internal sealed class SuefTileNetworkPreview
{
    private readonly SuefConsecutiveEconomicSession _session;
    private readonly WorldState _opening;
    internal SuefTileNetworkCase Baseline {get;}
    internal IReadOnlyList<SuefTileNetworkCase> Options {get;}
    internal IReadOnlyList<CommodityId> UnpricedOptions {get;}
    internal SuefTileNetworkCase? Improvement {get;}
    internal int QuoteCount {get;}
    internal long BuyerChecks {get;}
    internal long BuyerCheckBound {get;}
    internal bool IsCurrent=>ReferenceEquals(_session.Current,_opening);

    private SuefTileNetworkPreview(SuefConsecutiveEconomicSession session,WorldState opening,
        SuefTileNetworkCase baseline,SuefTileNetworkCase[] options,CommodityId[] unpriced,
        int quotes,long checks,long bound)
    {
        _session=session;_opening=opening;Baseline=baseline;Options=Array.AsReadOnly(options);
        UnpricedOptions=Array.AsReadOnly(unpriced);QuoteCount=quotes;BuyerChecks=checks;BuyerCheckBound=bound;
        Improvement=options.Where(o=>o.Choice!.Orders.Count>0&&o.OperatingResultScaled>baseline.OperatingResultScaled)
            .OrderByDescending(o=>o.OperatingResultScaled).ThenBy(o=>o.Choice!.Item.Value).FirstOrDefault();
    }

    internal void RequireMatches(SuefConsecutiveEconomicSession session)
    {
        if(!ReferenceEquals(session,_session)||!IsCurrent)
            throw new InvalidOperationException("Foreign or stale network preview.");
    }

    internal static SuefTileNetworkPreview Prepare(SuefConsecutiveEconomicSession session,
        SuefTerritorialPathMatrix paths,FoundationActivityCommodityDemandPolicy demand,
        CivilizationId owner,PhysicalTacticalTileId node,PhysicalWorkerId worker,int maxQuotes,long maxBuyerChecks)
    {
        var rates=paths.Read(session,owner);
        var opening=session.Current;var prior=session.LatestAccepted!;
        var provider=session.CurrentProvider;var primary=provider.PrimaryProduction!;
        if(opening.Civilizations.Civilizations.Count!=1||!opening.Civilizations.Civilizations.Contains(owner)||
            prior.Maintenance is null||!provider.SettleExperimentalMaintenance||provider.MilitaryUnits is not null||
            provider.IndustrialWorkMoneyMicro.HasValue||provider.Electrical is not null||
            opening.Constructions.Projects.Any(p=>!p.IsActivated)||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated)||opening.EdgeTravels.Pending.Count!=0)
            throw new InvalidOperationException("Require stationary settled single-owner primary economy.");
        var people=opening.Workers.Workers.ToArray();
        if(people.Any(w=>w.Owner!=owner||!w.TacticalTileId.HasValue||
            w.Activity is not (PhysicalWorkerActivity.Producing or PhysicalWorkerActivity.Other)))
            throw new InvalidOperationException("Require own stationary residents.");
        var items=demand.Commodities.OrderBy(i=>i.Value).ToArray();
        var residents=people.ToLookup(w=>w.TacticalTileId!.Value);
        var installed=provider.InventoryDemand is { } inventory?
            SuefInstalledDemand.Project(opening,provider,inventory).Demand:Array.Empty<FoundationPhysicalPresenceDemand>();
        if(installed.Any(r=>r.Owner!=owner)||!paths.Nodes.ToHashSet().SetEquals(
            residents.Select(g=>g.Key).Concat(installed.Select(r=>r.Node))))
            throw new InvalidOperationException("Require complete resident and installed-demand markets.");
        var remoteResidents=people.Where(w=>w.TacticalTileId!=node).ToArray();
        int remoteQuotes=checked(remoteResidents.Select(w=>w.TacticalTileId).Distinct().Count()+
            SuefTileOrdinaryAllocation.StationaryQuoteBound(remoteResidents,items.Length));
        if(maxQuotes<=remoteQuotes)throw new InvalidOperationException("Network quote budget exceeded.");
        // Reserve for baseline all goods and at most two changed goods
        // per option. Budget before starting the market comparisons.
        long bound=checked(((long)items.Length+2L*items.Length)*paths.Nodes.Count*paths.Nodes.Count);
        if(maxBuyerChecks<bound)throw new InvalidOperationException("Network buyer-check budget exceeded.");
        var local=session.PreviewTileOccupation(owner,node,worker,maxQuotes-remoteQuotes);
        var remote=SuefTileOrdinaryAllocation.Stationary(opening,primary,demand,remoteResidents,installed,
            SuefTileOrdinaryAllocation.Signals(session),out _).Where(w=>w.Activity==PhysicalWorkerActivity.Producing).ToArray();
        var stationary=remote.Select(w=>new FoundationPersistentWorkerSlice(w.Id,w.TacticalTileId!.Value,
            0U,1_000_000U,PhysicalWorkerActivity.Producing,w.Occupation!.Value,null)).ToArray();
        var remoteProduction=SuefTileProductivityProjection.Project(opening,primary,remote.ToDictionary(w=>w.Id),stationary);
        var fixedSupply=remoteProduction.GroupBy(r=>(r.Node,r.Commodity)).ToDictionary(g=>g.Key,
            g=>g.Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro)));
        var fixedDemand=new Dictionary<(PhysicalTacticalTileId,CommodityId),ulong>();
        foreach(var item in items)
        {
            var coefficients=Enum.GetValues<FoundationPhysicalDemandProfile>()
                .Select(p=>demand.IntensityMicroPerWorker(p,item)).Distinct().ToArray();
            if(coefficients.Length!=1)throw new InvalidOperationException("Require occupation-independent demand.");
            foreach(var n in paths.Nodes)
                fixedDemand[(n,item)]=residents[n].Aggregate(0UL,(sum,w)=>checked(sum+
                    (ulong)((UInt128)w.DemandMultiplierMicro*coefficients[0]/1_000_000UL)));
        }
        foreach(var r in installed)fixedDemand[(r.Node,r.Commodity)]=checked(fixedDemand[(r.Node,r.Commodity)]+r.DemandMicro);
        var cargo=prior.Witness.CyclePolicy.Cargo;
        if(items.Any(i=>cargo.CargoMicro(i,1_000_000UL)==0UL||cargo.CargoMicro(i,1_000_000UL)%1_000_000UL!=0UL))
            throw new InvalidOperationException("Require integer cargo multiples.");
        uint tax=prior.Witness.Settlement.TaxRates.Single(t=>t.Civilization==owner).GrossRevenueBasisPoints;
        long checks=0;
        ulong Supply(IEnumerable<FoundationTemporalPhysicalProduction> rows,CommodityId item)=>
            rows.Where(r=>r.Commodity==item).Aggregate(0UL,(sum,r)=>checked(sum+r.ProducedMicro));
        SuefNetworkCommodityEstimate? Market(CommodityId item,ulong localSupply)
        {
            var input=paths.Nodes.Select(n=>new SuefNetworkCommodityNode(n,fixedDemand[(n,item)],
                n==node?localSupply:fixedSupply.GetValueOrDefault((n,item)))).ToArray();
            if(input.Any(n=>n.SupplyMicro>0UL&&n.DemandMicro==0UL))return null;
            long work=checked((long)input.Count(n=>n.SupplyMicro>0UL)*input.Length);
            var result=SuefNetworkSequentialMarket.Evaluate(item,owner,input,rates,tax,
                maxBuyerChecks-checks,cargo.CargoMicro(item,1_000_000UL)/1_000_000UL);
            // Failed capacity arms may have used their full budget.
            checks=checked(checks+work);
            return result;
        }
        var baseline=items.Select(i=>Market(i,Supply(local.Baseline,i))??
            throw new InvalidOperationException("Unpriced baseline market.")).ToArray();
        var options=new List<SuefTileNetworkCase>();
        var unpriced=new List<CommodityId>();
        foreach(var option in local.Options)
        {
            var goods=new List<SuefNetworkCommodityEstimate>();
            foreach(var b in baseline)
            {
                ulong before=Supply(local.Baseline,b.Item),after=Supply(option.Production,b.Item);
                var market=before==after?b:Market(b.Item,after);
                if(market is null)break;
                goods.Add(market);
            }
            if(goods.Count!=items.Length){unpriced.Add(option.Item);continue;}
            options.Add(new(option,goods.AsReadOnly()));
        }
        if(checks>bound||!ReferenceEquals(opening,session.Current))
            throw new InvalidOperationException("Network preview budget or opening mismatch.");
        return new(session,opening,new(null,Array.AsReadOnly(baseline)),options.ToArray(),
            unpriced.ToArray(),checked(local.QuoteCount+remoteQuotes),checks,bound);
    }
}
